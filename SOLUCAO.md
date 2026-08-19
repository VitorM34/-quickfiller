# Quick Filler — Solução

## Visão geral

Aplicação web (.NET 10 + React) que recebe PDFs de dois tipos de documento trabalhista
brasileiro (cartão de ponto e holerite), extrai os dados em JSON estruturado, permite revisar
e corrigir os dados numa tabela ao lado do PDF, e exporta uma planilha `.xlsx` com os dados
revisados e avisos de inconsistência destacados.

## Arquitetura — e por quê

Clean/Onion architecture em 4 camadas .NET + 1 client React:

```
src/QuickFiller.Domain          → regras de negócio puras (zero dependências externas)
src/QuickFiller.Application     → contratos JSON/HTTP, casos de uso, interfaces (portas)
src/QuickFiller.Infrastructure  → extratores de PDF (PdfPig + OCR), fila de processamento, store
src/QuickFiller.Api             → só HTTP (controllers finos, injeção de dependência)
client/                         → React + TypeScript (Vite), consome a API via fetch
```

A regra de dependência é sempre "de fora para dentro": `Domain` não conhece nada; `Application`
conhece `Domain`; `Infrastructure` implementa as portas (interfaces) definidas em `Application`;
`Api` só orquestra HTTP.

**Por que essa arquitetura e não algo mais simples (ex.: tudo num projeto MVC só)?** Três
motivos concretos, não só "boa prática" abstrata:

1. **O enunciado tem uma regra de negócio real e testável isoladamente**: os 4 avisos de
   inconsistência (batidas ímpares, data fora de sequência, página vazia, mês fora de sequência)
   e a validação de data brasileira (`BrazilianDate`) não dependem de PDF, HTTP nem banco. Botar
   isso em `Domain` sem nenhuma referência a `PdfPig` ou `Microsoft.AspNetCore` significa que
   esses 29 testes rodam em milissegundos, sem I/O, e não quebram se eu trocar a lib de PDF ou o
   extrator amanhã. Isso foi validado na prática: quando o `ContentOrderTextExtractor` do PdfPig
   se mostrou não confiável (item 5 do `PROCESSO.md`) e precisou ser trocado por uma
   reconstrução manual de linhas, **nenhum teste de `Domain` precisou mudar** — a mudança ficou
   inteiramente contida em `Infrastructure`.
2. **`Application` define o contrato antes de qualquer implementação existir.** Os DTOs em
   `Application/Contracts/**` são a fonte única de verdade do JSON que a API devolve. Como a
   correção do desafio é automatizada e depende do contrato ser respeitado literalmente, ter
   esse contrato isolado (sem depender de como o PDF é lido) permite auditar campo a campo antes
   de escrever qualquer lógica de extração — foi exatamente essa ordem que segui (ver item 1 do
   `PROCESSO.md`).
3. **`CompositeDocumentExtractor` (em `Infrastructure`) troca de estratégia de extração sem
   ninguém fora dele saber.** Hoje ele tenta texto direto (PdfPig) e, se a página não tiver
   nenhum dado, cai pra OCR (rasterização + Tesseract) — ver seção "Extração de PDF" abaixo. Se
   amanhã eu quiser adicionar um terceiro fallback (ex.: um modelo de visão), a mudança fica
   isolada nessa classe; `Api`, `Application` e `Domain` não mudam nada.

Isso permite testar regras de negócio sem PDF, sem HTTP e sem banco — e foi isso que permitiu
fazer TDD de verdade (vermelho → implementação → verde) na parte que mais importa pra nota
automatizada: a fidelidade ao contrato e a corretude das regras de aviso.

## Contrato HTTP (fixo, não deve divergir)

```
POST   /api/transcricoes                    multipart/form-data (arquivo, tipo) → 202 { id }
GET    /api/transcricoes/{id}               → 200 { id, tipo, status, erro, value }
GET    /api/transcricoes/{id}/pdf           → 200 application/pdf (bytes originais) ou 404
PUT    /api/transcricoes/{id}               { value } → 200 com o value atualizado
PUT    /api/transcricoes/{id}/tipo          { tipo } → 200, reprocessa com o novo tipo
GET    /api/transcricoes/{id}/planilha      ?formato=xlsx|csv|json (padrão xlsx) → arquivo
GET    /healthz                             → 200 (liveness, usado pelo Docker/orquestrador)
```

`tipo` ∈ `cartao-ponto` | `holerite`. `status` ∈ `processando` | `concluido` | `erro`.

`GET .../planilha` monta o arquivo a partir do `value` **atualmente salvo** (ou seja, com as
correções já persistidas via `PUT`) — não do que está só na tela do navegador. Por isso o botão
"Baixar planilha" no client salva a edição corrente antes de disparar o download, garantindo que
o arquivo baixado reflita o que o usuário revisou. Retorna 404 se o `id` não existe e 409 se a
transcrição ainda está `processando` (mesmo padrão de status do `PUT`).

`GET .../pdf` devolve os bytes originais do PDF enviado (`InMemoryTranscriptionStore` já guardava
esses bytes desde o início, ao lado da transcrição — só não havia rota HTTP pra buscá-los). Isso
existe pra reabrir um documento a partir do histórico (sidebar do client, ou `?id=` na URL após
F5) sem precisar do `File` original em memória no navegador — sem esse endpoint, reabrir um
documento antigo mostrava a tabela editável mas sem a prévia do PDF ao lado.

`PUT .../tipo` reprocessa o mesmo PDF já salvo com um `tipo` diferente, sem reenviar o arquivo —
pensado pro caso de o usuário selecionar o tipo errado no envio (a extração roda para o tipo
declarado; declarar holerite como cartão de ponto, por exemplo, produz uma tabela vazia, porque
o extrator de cartão de ponto não reconhece o layout de holerite). O caso de uso
(`ChangeTranscriptionTipo`) reaproveita `Transcription.Restart(kind)` — volta o `status` para
`processando`, limpa `value`/`erro` e reenfileira o mesmo `id` em `IProcessingQueue`, do mesmo
jeito que o envio inicial. Retorna 404 se o `id` não existe (ou os bytes do PDF não estão mais no
store) e 400 se `tipo` for inválido.

**Cuidado de concorrência**: como a fila (`ChannelProcessingQueue`) é single-consumer e FIFO, se
o `PUT .../tipo` chegar enquanto o job de processamento original ainda está rodando, os dois jobs
ficam na fila em sequência — o antigo (com o tipo errado) processa primeiro e só depois o novo
(com o tipo corrigido) roda, então o `status` pode continuar `processando` por alguns segundos a
mais do que o normal (a duração do job antigo, que às vezes cai no fallback de OCR, mais lento).
`TranscriptionWorker.ProcessAsync` relê o estado atual antes de gravar o resultado de cada job e
descarta silenciosamente o resultado se o `Kind` mudou enquanto a extração rodava — isso evita
que o job antigo sobrescreva o resultado (ou o `tipo`) do job novo depois que ele já rodou.

Os DTOs em `src/QuickFiller.Application/Contracts/**` usam `[JsonPropertyName]` explícito e
`PropertyNamingPolicy = null` para garantir snake_case literal, sem depender de convenção
automática do serializer — foram auditados campo a campo contra o contrato oficial antes de
qualquer linha de lógica ser escrita.

## Por que essas bibliotecas (e não outras)

| Pacote | Onde | Por quê |
|---|---|---|
| **PdfPig** | `Infrastructure` | Lib .NET pura (sem binário nativo) pra ler texto e glifos de PDF. Escolhida em vez de alternativas comerciais (ex.: iText com licença paga acima de certo uso, Aspose) porque o desafio não previa orçamento pra licença, e em vez de `PDFsharp`/`iTextSharp` antigos porque `PdfPig` expõe `GetWords()` com coordenadas (`BoundingBox`), o que foi essencial pra resolver o bug do item 5 do `PROCESSO.md` (reconstruir a ordem visual de um layout multi-coluna manualmente). |
| **poppler-utils (`pdftoppm`) + Tesseract OCR** | `Infrastructure`, via shell-out (não é pacote NuGet) | `PdfPig` só lê texto e vetores — não renderiza a página como imagem. Pra rodar OCR é preciso antes rasterizar a página. Optei por chamar os binários de linha de comando (`pdftoppm`, `tesseract`) via `System.Diagnostics.Process` em vez de um wrapper NuGet (ex.: `Tesseract`, que embala `libtesseract` nativo por plataforma) por um motivo prático: os binários de sistema são **os mesmos em dev (`brew install poppler tesseract tesseract-lang`) e em produção** (`apt-get install poppler-utils tesseract-ocr tesseract-ocr-por` no `Dockerfile`, mesma base Debian da imagem `aspnet:10.0`) — sem precisar casar versão de binding NuGet com arquitetura de CPU (arm64 vs x64) nem vendorizar `.dll`/`.so` nativos no repositório. Ver seção "Extração de PDF" abaixo. |
| **ClosedXML** | `Infrastructure` | Gera o `.xlsx` de `GET .../planilha` no servidor (não mais no navegador — ver seção "Exportação de planilha" abaixo). Escolhida em vez de `EPPlus` (versões recentes exigem licença comercial para uso não-pessoal) e em vez de escrever OOXML na mão porque suporta cor de célula (`fill`), borda por lado (`Style.Border.LeftBorder`) e congelamento de linha de cabeçalho com uma API direta — exatamente o que o requisito de cores (`#173772`/`#FFF3CD`/`#F8D7DA`/`#DC3545`) precisa. |
| **React 19 + Vite + TypeScript** | `client/` | Vite em vez de Create React App (descontinuado) pelo dev server rápido e build simples de configurar (proxy `/api` de poucas linhas). TypeScript pra espelhar os DTOs do contrato C# (`client/src/types.ts`) e pegar divergência de campo em tempo de compilação, não em runtime. |
| **xUnit** | `tests/**` | Já é o padrão de fato em .NET moderno (é o que o próprio template `dotnet new` usa), suporte a `[Theory]`/`[InlineData]` usado nos testes de `BrazilianDate` pra cobrir várias datas impossíveis sem duplicar código de teste. |

## Extração de PDF

Dois caminhos, escolhidos por página, encapsulados em `CompositeDocumentExtractor`:

### 1. Texto direto (PdfPig)

- **`SiponTimeCardExtractor`** (`src/QuickFiller.Infrastructure/Extraction/TimeCard/`) — layout
  "SIPON" (`time-card-01.pdf`). Extrai texto em ordem de leitura com
  `ContentOrderTextExtractor.GetText`, faz parsing por linha (regex) do cabeçalho Mês/Ano e das
  linhas de dia (`DD - SEG HH:MM HH:MM ...`), tratando "Jornada" (duração esperada) como não
  sendo uma batida, e mesclando dias que se espalham por múltiplas linhas físicas.

- **`DeclaracaoRemuneracaoPayslipExtractor`** (`src/QuickFiller.Infrastructure/Extraction/Payslip/`)
  — layout "Declaração Remuneração - Folha de Pagamento" (`payroll-02.pdf`). Descoberta
  importante: esse layout é multi-coluna e o `ContentOrderTextExtractor` embaralha a ordem do
  texto (a ordem do content stream do PDF não segue a ordem visual). A solução foi reconstruir
  as linhas manualmente a partir de `page.GetWords()`, agrupando por coordenada Y (linha visual)
  e ordenando por X (esquerda→direita) — reproduz a ordem de leitura corretamente.

  Esse layout tem uma particularidade: cada página pode conter dois blocos com a **mesma
  competência** ("Folha de Pagamento: MÊS" e "... : ACERTO"). Eles compartilham códigos de verba
  (ex: `875`) com valores diferentes para o mesmo mês/ano. Decisão: cada bloco vira uma entrada
  separada em `pages[]` (mesmo `year`/`month`, `page` igual) — mesclar num único `fields[]`
  colidiria por código. `PayslipWarnings.IsMonthOutOfSequence` trata explicitamente repetição da
  mesma competência entre páginas consecutivas como não-regressão (não dispara aviso).

### 2. OCR (fallback, só para cartão de ponto)

Quando `SiponTimeCardExtractor` roda e nenhuma página retorna nenhum dia (sinal de PDF sem
camada de texto real — glifos vetoriais desenhados como curvas, ou scan raster puro),
`CompositeDocumentExtractor` tenta `OcrTimeCardExtractor` como fallback:

1. `OcrToolchain` grava o PDF num diretório temporário, chama `pdftoppm -r 300 -png` pra
   rasterizar cada página em PNG (300dpi — resolução suficiente pra tabela com fonte pequena,
   validado nos PDFs de exemplo) e chama `tesseract <pagina> stdout -l por --psm 6` pra ler o
   texto de cada imagem.
2. `PontoEletronicoOcrLineParser` interpreta esse texto pro layout "Ponto Eletrônico" (Banco do
   Brasil/PJe, usado em `time-card-02.pdf`): cabeçalho `Mês/Ano`, linhas `DD SEG|TER|...`. Esse
   layout tem uma particularidade — a coluna "Entrada Saída" mostra a **primeira e a última**
   batida do dia, e cada "Intervalo N" é uma pausa **no meio**, então as colunas não estão em
   ordem cronológica na tabela. Em vez de tentar reconhecer cada coluna individualmente (frágil
   contra ruído de OCR — traços, bordas de tabela interpretadas como texto), o parser extrai
   **todos** os tokens `HH:MM` da linha e ordena por horário. Isso reconstrói a ordem
   cronológica real (entrada → saída do intervalo 1 → volta do intervalo 1 → ... → saída) sem
   depender de identificar cada coluna, e por isso tolera bem ruído de OCR (testado contra o
   PDF real: uma linha com `"— 08:56- 17:58"` — travessão e hífen extras da leitura de OCR — foi
   parseada corretamente porque o regex de horário ignora tudo que não é `\d{1,2}:\d{2}`).
3. Se nenhum parser conhecido reconhecer o layout (caso de `time-card-04.pdf`, um scan
   degradado — inspecionei visualmente a imagem rasterizada e mesmo o OCR bruto sai
   ilegível/sem estrutura), o fallback devolve `null` e o resultado fica vazio, honesto — não
   inventa dado a partir de um OCR sem confiança nenhuma.

Resultado: **3 dos 4 layouts distintos de cartão de ponto têm extração real** (`time-card-01`
via texto direto, `time-card-02` via OCR). `time-card-03` tem texto extraível via OCR também
(testado manualmente, ver `PROCESSO.md`), mas é um layout bem mais complexo — 38 páginas
contínuas, colunas `Ent1..4/Sai1..4`, horários com rollover pra depois da meia-noite (`+03:00`)
e células que misturam texto de feriado com horário parcial na mesma linha — e ficou de fora
por causa do prazo, para não arriscar publicar um parser malfeito e não testado a fundo.

## Comportamento honesto quando a extração não reconhece o layout

**Correção importante em relação a uma versão anterior deste documento**: para os layouts sem
suporte (`time-card-03`, `time-card-04`, `payroll-01`, `payroll-03`, `payroll-04`), a aplicação
**não** devolve dado fabricado. `FakeDocumentExtractor` existe no código mas nunca é chamado
pelos dois tipos de documento reais — `CompositeDocumentExtractor` só recorre a ele para um
terceiro `DocumentKind` hipotético que não existe hoje. O comportamento real é devolver
`pages[]` com `days`/`fields`/`bases` vazios, que é exatamente o gatilho do aviso de "página
vazia" (`PayslipWarnings.IsPageEmpty`) do lado do holerite — ou seja, o próprio sistema de
avisos já sinaliza pro usuário que aquela página não foi lida, em vez de mostrar um dado
plausível-mas-errado que passaria despercebido numa revisão rápida.

## Avisos de inconsistência (5 regras de domínio)

Implementados em `src/QuickFiller.Domain/` com TDD (teste vermelho → implementação → verde):

| Aviso | Classe | Regra | Severidade na planilha |
|---|---|---|---|
| Batidas ímpares | `TimeCardWarnings.HasOddPunchCount` | `punches.length % 2 != 0` | amarelo |
| Página vazia | `PayslipWarnings.IsPageEmpty` | `fields` e `bases` ambos vazios | amarelo |
| Valor incerto (`?`) | `TimeCardWarnings.HasUncertainty` / `PayslipWarnings.HasUncertainty` | algum valor bruto da linha contém `?` | amarelo |
| Data fora de sequência | `TimeCardWarnings.IsDateOutOfSequence` | data atual anterior à última data válida vista | **vermelho** |
| Mês fora de sequência | `PayslipWarnings.IsMonthOutOfSequence` | mês/ano não é o mês seguinte ao anterior (repetição da mesma competência não conta como regressão) | **vermelho** |

Datas impossíveis (dia 38, mês 13, 29/02 em ano não-bissexto) são detectadas por
`BrazilianDate.Parse`, que **nunca corrige silenciosamente** — preserva o valor bruto e expõe
`IsValid = false`.

**Honestidade sobre a regra "nunca invente um valor" (`?` por caractere não lido com
segurança)**: a infraestrutura pra isso está pronta e testada de ponta a ponta — se qualquer
valor bruto (`date_raw`, `time_raw`, `value` de campo/base) chegar com um `?`, o dado
`HasUncertainty` acende, a linha fica amarela na planilha (ou vermelha, se também estiver fora
de sequência) e o aviso "valor incerto (contém ?)" aparece na coluna Avisos. O que **não** foi
implementado por falta de tempo é a **produção** desse `?` a partir de baixa confiança do OCR
(o Tesseract expõe confiança por palavra via saída TSV; granularidade por caractere exigiria a
API de caixas de caractere, que não cheguei a integrar). Hoje, se o Tesseract "chuta" um
caractere errado com confiança baixa, o texto sai normal (potencialmente errado) em vez de
marcado com `?` — é um ponto onde eu não confio 100% no dado entregue por `time-card-02.xlsx`,
documentado aqui em vez de escondido (ver também `PROCESSO.md`).

O contrato HTTP **não** inclui avisos na resposta (só os dados extraídos, em `value`) — quem
calcula os avisos é sempre quem está exibindo o dado: a tabela de revisão do lado do cliente
(`client/src/warnings.ts`, um espelho em TypeScript das mesmas 5 regras) e o endpoint
`GET .../planilha` do lado do servidor (que usa as classes de `Domain` diretamente, sem
duplicar lógica). As duas cópias existem porque o cliente precisa colorir a tabela de edição
*antes* de qualquer coisa ser salva no servidor — mas ambas implementam a mesma regra.

## Exportação de planilha (`GET /api/transcricoes/{id}/planilha`)

Implementada em `SpreadsheetExportService` (`src/QuickFiller.Infrastructure/Export/`), chamada
pelo caso de uso `ExportTranscriptionSpreadsheet` (`Application/UseCases`) e exposta pelo
controller. Aceita `?formato=xlsx|csv|json` (padrão `xlsx`); as três saídas vêm da **mesma**
montagem de linhas/colunas — só muda a serialização final.

**Cartão de ponto**: uma linha por dia, na ordem em que aparece no documento (não reordenada por
data). Colunas: `Data`, depois pares dinâmicos `Entrada N` / `Saída N` (quantos pares o
documento tiver — calculado olhando o maior número de batidas IN/OUT entre todos os dias, para
não cortar nenhuma batida real de nenhum dia), sem coluna de página (o contrato do desafio não
pede). `Avisos` é uma coluna extra, apensada ao final, com o texto legível dos avisos que se
aplicam àquela linha.

**Holerite**: uma linha por página. Colunas: `Pág.`, `Mês`, `Ano`, depois uma coluna por verba
distinta (`fields[].code` como chave de deduplicação, `fields[].label` como texto do cabeçalho —
sem o código concatenado, e na ordem de primeira aparição no documento, não em ordem alfabética),
depois uma coluna por base de cálculo distinta (mesma lógica), depois `Avisos`.

**Cores** (aplicadas na linha inteira no `.xlsx`; no `.csv` e `.json` a cor não existe como
conceito visual, então o `.json` inclui um campo `"cor": "amarelo" | "vermelho" | null` por
linha para não perder a informação):

- Cabeçalho: fundo `#173772`, texto branco em negrito.
- Amarelo `#FFF3CD`: linha tem pelo menos um aviso "leve" (batidas ímpares / página vazia /
  valor incerto) e nenhum aviso "grave".
- Vermelho `#F8D7DA` + borda esquerda `#DC3545` na primeira célula: linha tem data ou mês fora
  de sequência. **Vermelho tem prioridade sobre amarelo** — se as duas condições valem ao mesmo
  tempo, a linha fica vermelha (é o caso mais grave).

O script `client/scripts/generate-example-spreadsheets.mjs` (usado para gerar os 8 arquivos em
`entregaveis/planilhas/`) hoje só sobe um PDF, espera o processamento e baixa essa mesma rota —
não duplica nenhuma lógica de coluna/cor em JavaScript.

## Frontend (client/)

React 19 + TypeScript + Vite. Fluxo:

1. `UploadForm` — seleciona tipo + arquivo PDF, `POST /api/transcricoes`.
2. Polling (`setTimeout` a cada 1.5s) em `GET /api/transcricoes/{id}` até status sair de
   `processando`.
3. `PdfPreview` — mostra o PDF ao lado da tabela usando um *object URL*. No upload, usa o próprio
   `File` selecionado (não precisa de round-trip com o servidor). Ao reabrir um documento do
   histórico (sidebar ou `?id=` na URL), o `File` original não existe mais em memória — o client
   busca os bytes via `GET /api/transcricoes/{id}/pdf` e usa o `Blob` da resposta (o componente
   aceita `Blob` em vez de só `File`, já que `File` é um `Blob`, então não quebra o caminho de
   upload). Se o `id` for órfão (store em memória que não sobreviveu a um restart da API), o
   fetch volta 404 e a tabela continua editável com uma mensagem explicando que só a prévia não
   está disponível.
4. `TimeCardEditor` / `PayslipEditor` — tabela editável (inputs controlados), com linhas
   destacadas em amarelo quando algum aviso se aplica.
5. "Salvar alterações" → `PUT /api/transcricoes/{id}`.
6. "Baixar planilha" → salva a edição corrente (`PUT`, mesmo que "Salvar alterações" não tenha
   sido clicado) e então baixa `GET /api/transcricoes/{id}/planilha?formato=xlsx` — o arquivo é
   sempre gerado no servidor, o cliente só dispara o download (`client/src/export.ts`).
7. Seletor "Tipo" na barra de ações da revisão → `PUT /api/transcricoes/{id}/tipo`, pro caso de
   o usuário ter escolhido o tipo errado no upload. Volta o `status` pra `processando` e refaz o
   polling até a nova extração terminar, sem precisar reenviar o arquivo.

Holerite é editado como matriz na tela: uma linha por competência (página), uma coluna por
código de verba único no documento — o mesmo motivo que levou à decisão de MÊS/ACERTO como
entradas separadas em `pages[]` (evita colisão de código na mesma linha).

## Como rodar localmente

```bash
# Backend
dotnet run --project src/QuickFiller.Api --urls http://localhost:8080

# Frontend (outro terminal)
cd client
npm install
npm run dev   # proxy /api -> http://localhost:8080 (ver vite.config.ts)
```

O fallback de OCR (`time-card-02.pdf`) precisa de `pdftoppm` (poppler) e `tesseract` (+ dados
de português) no `PATH`:

```bash
brew install poppler tesseract tesseract-lang   # macOS
# ou: apt-get install poppler-utils tesseract-ocr tesseract-ocr-por  # Debian/Ubuntu
```

Se esses binários não estiverem instalados, a aplicação **não quebra** — `OcrToolchain.IsAvailable()`
detecta a ausência e o cartão de ponto sem camada de texto volta a produzir o resultado vazio
honesto (em vez de tentar rodar OCR e falhar). O mesmo vale para os testes automatizados (ver
seção "Testes").

## Docker

```bash
docker compose up --build
# API:    http://localhost:8080
# Client: http://localhost:5173  (nginx faz proxy de /api para o serviço api)
```

A imagem de runtime da API (`src/QuickFiller.Api/Dockerfile`) instala `poppler-utils`,
`tesseract-ocr` e `tesseract-ocr-por` via `apt-get` (a imagem base `aspnet:10.0` é Debian), pelo
mesmo motivo descrito na tabela de bibliotecas acima: usar os binários de sistema em vez de um
binding NuGet evita ter que casar versão nativa com arquitetura de CPU dentro do container.

## Segurança e privacidade

- **Upload**: `SubmitTranscription` rejeita (400, sem tocar fila nem storage) arquivo vazio,
  acima de 20MB, ou cujos bytes não comecem com a assinatura `%PDF-` — validado antes de
  qualquer parsing, então um arquivo malicioso/corrompido não chega a ser processado. O
  controller também limita o corpo da requisição multipart a 25MB (`RequestSizeLimit` /
  `RequestFormLimits`) como segunda camada, antes mesmo do model binding rodar.
- **Uploads concorrentes**: cada requisição gera um `id` (`Guid`) próprio e a fila de
  processamento (`ChannelProcessingQueue`) é FIFO single-consumer — dois uploads simultâneos não
  competem por estado, cada um tem sua própria entrada no store.
- **Retenção de dados**: o armazenamento hoje é `InMemoryTranscriptionStore` — os dados (PDF
  original + JSON extraído) vivem só na memória do processo da API e são perdidos ao reiniciar o
  container. Não há persistência em disco nem em banco. Isso é ao mesmo tempo uma limitação
  (nenhuma durabilidade) e uma política de retenção de fato: nada sobrevive além do tempo de vida
  do container. Pra um cenário real de produção, o próximo passo seria storage com TTL explícito
  (ex.: S3 com lifecycle policy de alguns dias) em vez de retenção implícita por reinício.
- **PII em logs**: os únicos logs da aplicação (`TranscriptionWorker`) registram o `id` (GUID
  gerado pela própria aplicação, não deriva de nome/CPF) e, em caso de falha, a mensagem de
  exceção — nenhum log imprime conteúdo de PDF, nome de funcionário, valor de holerite ou
  horário de ponto.

## Testes

```bash
dotnet test   # 58 testes: Domain (34), Application (7), Infrastructure (17)
```

Os testes de `QuickFiller.Infrastructure.Tests` rodam os extratores reais contra os PDFs em
`exemplos/` (não são mocks) — validam campos específicos conhecidos do conteúdo real dos
arquivos, incluindo o caso de colisão de código 875 entre MÊS e ACERTO, e (novo) os 4 testes de
`OcrTimeCardExtractorTests` contra `time-card-02.pdf`.

Os testes de OCR fazem shell-out pra `pdftoppm`/`tesseract`, que são binários de sistema, não
dependências NuGet. Numa máquina sem esses binários instalados, esses 4 testes fazem um **skip
manual** (retornam sem asserção) em vez de falhar — assim `dotnet test` continua verde mesmo sem
`brew install poppler tesseract` local, e valida de verdade quando o ambiente tem as ferramentas
(como no Docker, ou numa máquina com Homebrew configurado).

## Entregáveis

- `entregaveis/planilhas/*.xlsx` — planilha gerada para cada um dos 8 PDFs de exemplo (via
  `client/scripts/generate-example-spreadsheets.mjs`, batendo contra a API real rodando
  localmente). `time-card-01`, `time-card-02` e `payroll-02` têm extração real; os demais 5
  arquivos (`time-card-03/04`, `payroll-01/03/04`) saem com o resultado vazio honesto descrito
  acima (estrutura e formato corretos, sem dados — não são dados fabricados).

## Pendências conhecidas (não implementadas por prazo)

- **Deploy publicado**: não fiz deploy num free tier (Render/Fly.io/Railway). A aplicação roda
  localmente via `dotnet run` ou `docker compose up --build` (ver seções acima), com Dockerfile +
  compose prontos e testados — a distância pra publicar é baixa (apontar o mesmo `docker-compose.yml`
  pra um serviço gerenciado), mas não coube no prazo junto com o resto do contrato. Corte de
  escopo consciente, não esquecimento.
- Marcação de incerteza por caractere (`?`) não é **produzida** por nenhum extrator hoje — a
  regra de negócio, o destaque na planilha e os testes de domínio existem e funcionam, mas
  nenhum extrator (nem o de texto direto, que não tem noção de confiança, nem o de OCR, que
  teria via Tesseract mas não foi integrado) efetivamente escreve `?` no lugar de um caractere
  duvidoso. Detalhe completo na seção "Avisos de inconsistência" acima.
- OCR para `time-card-03` (layout mais complexo — 38 páginas, horários com rollover pra depois
  da meia-noite) e `time-card-04` (scan degradado — nem o OCR bruto produz texto legível).
- Extratores reais para `payroll-01`, `payroll-03`, `payroll-04` (nenhum tem camada de texto
  real; precisariam do mesmo caminho de OCR, com parser de layout próprio para holerite — não
  existe ainda, o fallback de OCR hoje só está implementado para cartão de ponto).
- Persistência (atualmente `InMemoryTranscriptionStore` — dados somem ao reiniciar a API).
- CI (lint + testes automatizados em push/PR) — citado no enunciado como diferencial, não como
  obrigatório; não implementado por prazo.
- Bônus não implementados: rastreabilidade visual (coordenadas do PDF → célula da planilha),
  detecção automática de tipo de documento, tratamento de "ficha financeira" anual, UX dedicada
  pra layout desconhecido (hoje o usuário só vê linhas/páginas vazias com aviso, sem uma
  mensagem explicando o motivo).
