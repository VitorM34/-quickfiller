# Quick Filler

![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![React](https://img.shields.io/badge/React-19-61DAFB?logo=react&logoColor=black)
![TypeScript](https://img.shields.io/badge/TypeScript-5-3178C6?logo=typescript&logoColor=white)
![Docker](https://img.shields.io/badge/Docker-Compose-2496ED?logo=docker&logoColor=white)
![Tests](https://img.shields.io/badge/testes-58%20passing-brightgreen)
![OCR](https://img.shields.io/badge/OCR-Tesseract-orange)

Aplicação web que recebe PDFs de **cartão de ponto** e **holerite**, extrai os dados em JSON
estruturado, permite revisar/corrigir num editor lado a lado com o PDF original, e exporta uma
planilha (`.xlsx`, `.csv` ou `.json`) com os dados revisados e avisos de inconsistência
destacados por cor.

Desenvolvido como desafio técnico para a vaga de Desenvolvedor Júnior .NET/React na Quick Filler.

## Índice

- [Como rodar](#como-rodar)
- [Arquitetura](#arquitetura)
- [Contrato HTTP](#contrato-http)
- [O fluxo, passo a passo](#o-fluxo-passo-a-passo)
- [Extração de PDF](#extração-de-pdf-texto-direto--ocr)
- [Regras de negócio (avisos de inconsistência)](#regras-de-negócio-avisos-de-inconsistência)
- [Exportação de planilha](#exportação-de-planilha)
- [Segurança e privacidade](#segurança-e-privacidade)
- [Testes](#testes)
- [Estrutura do repositório](#estrutura-do-repositório)
- [Pendências conhecidas](#pendências-conhecidas)
- [Documentação completa](#documentação-completa)

## Como rodar

```bash
docker compose up --build
# API:    http://localhost:8080
# Client: http://localhost:5173
```

Alternativa sem Docker (backend e frontend em terminais separados):

```bash
# Backend
dotnet run --project src/QuickFiller.Api --urls http://localhost:8080

# Frontend (outro terminal)
cd client
npm install
npm run dev   # proxy /api -> http://localhost:8080
```

O fallback de OCR (usado quando o PDF não tem camada de texto real) depende dos binários
`pdftoppm` (poppler) e `tesseract` no `PATH`. Se rodar via Docker, a imagem da API já instala
tudo. Rodando local sem eles instalados, a aplicação **não quebra**: o cartão de ponto sem texto
extraível simplesmente volta um resultado vazio (honesto, não inventado) em vez de tentar OCR e
falhar. Para ter OCR local:

```bash
brew install poppler tesseract tesseract-lang        # macOS
# ou
apt-get install poppler-utils tesseract-ocr tesseract-ocr-por   # Debian/Ubuntu
```

Mais detalhes (por que cada biblioteca, cada decisão) em [`SOLUCAO.md`](./SOLUCAO.md).

## Arquitetura

Clean/Onion architecture em 4 camadas .NET + 1 client React, com a regra de dependência sempre
"de fora para dentro":

```
                 ┌──────────────────────┐
                 │   client/ (React)    │  fetch → contrato JSON
                 └──────────┬───────────┘
                            │ HTTP
                 ┌──────────▼───────────┐
                 │ QuickFiller.Api      │  controllers finos, só HTTP
                 └──────────┬───────────┘
                            │
                 ┌──────────▼───────────┐
                 │ QuickFiller.Application │ casos de uso, DTOs/contrato, interfaces (portas)
                 └──────────┬───────────┘
                            │ implementa as portas
                 ┌──────────▼───────────┐
                 │ QuickFiller.Infrastructure │ extratores PDF (PdfPig+OCR), fila, store, export
                 └──────────┬───────────┘
                            │ usa
                 ┌──────────▼───────────┐
                 │ QuickFiller.Domain    │ regras de negócio puras, zero dependência externa
                 └───────────────────────┘
```

`Domain` não conhece nada de fora; `Application` só conhece `Domain`; `Infrastructure` implementa
as interfaces definidas em `Application`; `Api` só orquestra HTTP. Isso permite testar as 5 regras
de negócio (avisos de inconsistência) **sem PDF, sem HTTP e sem banco** — os 34 testes de
`Domain` rodam em milissegundos. O racional completo (por que essa arquitetura, com exemplos
concretos de onde ela evitou retrabalho) está em [`SOLUCAO.md`](./SOLUCAO.md#arquitetura--e-por-quê).

## Contrato HTTP

```
POST   /api/transcricoes                    multipart/form-data (arquivo, tipo) → 202 { id }
GET    /api/transcricoes/{id}               → 200 { id, tipo, status, erro, value }
GET    /api/transcricoes/{id}/pdf           → 200 application/pdf (bytes originais) ou 404
PUT    /api/transcricoes/{id}                { value } → 200 com o value atualizado
PUT    /api/transcricoes/{id}/tipo           { tipo } → 200, reprocessa com o novo tipo
GET    /api/transcricoes/{id}/planilha      ?formato=xlsx|csv|json (padrão xlsx) → arquivo
GET    /healthz                             → 200 (liveness)
```

`tipo` ∈ `cartao-ponto` \| `holerite`. `status` ∈ `processando` \| `concluido` \| `erro`. O JSON é
sempre `snake_case`, com nomes de campo explícitos (`[JsonPropertyName]`), auditados campo a campo
contra o enunciado do desafio antes de qualquer lógica de extração ser escrita — porque a
correção é automatizada e diverge de contrato zera a nota de precisão, independente da extração
estar certa.

## O fluxo, passo a passo

```
enviar PDF  →  processar (assíncrono)  →  revisar a transcrição  →  baixar a planilha
```

### 1. Envio

Na tela inicial, escolhe o tipo de documento (cartão de ponto ou holerite) e arrasta/seleciona o
PDF.

```
POST /api/transcricoes
Content-Type: multipart/form-data; arquivo=<PDF>, tipo=cartao-ponto

→ 202 Accepted
{ "id": "3f9c2e10-..." }
```

O `202` volta na hora — o processamento **não** roda dentro do request HTTP. Isso evita timeout
de proxy em produção com PDFs grandes/OCR lento, um erro comum listado no próprio enunciado do
desafio ("processar dentro do request").

### 2. Processamento (assíncrono)

O `id` entra numa fila (`ChannelProcessingQueue`, baseada em `System.Threading.Channels`)
consumida por um único `BackgroundService` (`TranscriptionWorker`). Para cada página do PDF, ele
decide entre dois caminhos de extração:

- **Texto direto (PdfPig)** — quando a página tem camada de texto real (a maioria dos PDFs
  gerados digitalmente).
- **OCR (`pdftoppm` + Tesseract)** — fallback automático quando a página não retorna nenhum
  caractere extraível (scan puro ou glifos vetoriais desenhados como curvas).

Enquanto isso, o client consulta `GET /api/transcricoes/{id}` a cada 1.5s até o `status` sair de
`processando`, mostrando um spinner:

```json
{ "id": "3f9c2e10-...", "tipo": "cartao-ponto", "status": "processando", "erro": null, "value": null }
```

até virar:

```json
{ "id": "3f9c2e10-...", "tipo": "cartao-ponto", "status": "concluido", "erro": null, "value": { "pages": [...] } }
```

### 3. Revisão

A transcrição aparece numa tabela editável ao lado do PDF original. Na hora do envio, a prévia
usa o próprio `File` selecionado; a API também guarda os bytes originais do PDF
(`GET /api/transcricoes/{id}/pdf`), então reabrir um documento a partir do histórico (sidebar ou
`?id=` na URL após F5) continua mostrando o PDF ao lado da tabela, sem precisar reenviar o
arquivo. Linhas com problema (batidas ímpares, data/mês fora de sequência, página vazia, valor
incerto) ficam destacadas em amarelo ou vermelho, com o motivo legível — as mesmas cores e regras
que valem na planilha final (a lógica é espelhada em `client/src/warnings.ts`, mesma regra que
roda no servidor via `Domain`). Qualquer campo pode ser corrigido na hora diretamente na tabela.

```
PUT /api/transcricoes/{id}
{ "value": { "pages": [ ...campos corrigidos... ] } }

→ 200 com o value atualizado
```

Se o tipo (cartão de ponto/holerite) foi escolhido errado no envio, dá pra trocar depois sem
reenviar o arquivo — o seletor "Tipo" na barra de ações reprocessa o mesmo PDF já salvo com o
tipo correto:

```
PUT /api/transcricoes/{id}/tipo
{ "tipo": "holerite" }

→ 200, volta pro status "processando" até a nova extração terminar
```

### 4. Download

O botão "Baixar planilha" dispara:

```
GET /api/transcricoes/{id}/planilha?formato=xlsx   (ou csv | json)
```

sempre montada no servidor a partir do que está **salvo**, não do que está só na tela — por isso
o client dá um `PUT` silencioso com a edição pendente antes de disparar o download, garantindo
que a planilha nunca saia desatualizada em relação à revisão feita na tela.

Cartão de ponto e holerite **compartilham** envio, fila, revisão e download — só a leitura do PDF
e o formato da planilha mudam entre os dois (via as interfaces `IDocumentExtractor` /
`ISpreadsheetExportService`, com implementação por tipo de documento).

## Extração de PDF (texto direto + OCR)

Dois caminhos, escolhidos por página, dentro de `CompositeDocumentExtractor`:

- **`SiponTimeCardExtractor`** — layout de cartão de ponto com texto real, parsing por linha
  (regex) do cabeçalho Mês/Ano e das batidas do dia.
- **`DeclaracaoRemuneracaoPayslipExtractor`** — layout de holerite multi-coluna; a ordem "de
  leitura" do PDF embaralhava colunas, então as linhas são reconstruídas manualmente a partir das
  coordenadas de cada palavra (`GetWords()`, agrupado por Y, ordenado por X).
- **`OcrTimeCardExtractor`** (fallback) — rasteriza a página com `pdftoppm` (300dpi) e lê o texto
  com `tesseract -l por`. Como a ordem das colunas na tabela original não é cronológica (a coluna
  "Entrada Saída" mostra só a primeira/última batida, e cada intervalo aparece separado), o
  parser extrai **todos** os horários `HH:MM` da linha via regex e ordena por horário — isso
  tolera bem ruído de OCR (testado contra casos reais como `"— 08:56- 17:58"`, travessão e hífen
  espúrios inclusos).

Quando nenhum extrator reconhece o layout, o resultado volta **vazio e honesto** (nunca um dado
inventado) — o próprio sistema de avisos ("página vazia") já sinaliza isso na revisão. Detalhe
completo, incluindo os layouts que ficaram sem suporte e por quê, em
[`SOLUCAO.md`](./SOLUCAO.md#extração-de-pdf).

## Regras de negócio (avisos de inconsistência)

Implementadas em `QuickFiller.Domain` com TDD (teste vermelho → implementação → verde), sem
depender de PDF, HTTP ou banco:

| Aviso | Regra | Severidade |
|---|---|---|
| Batidas ímpares | número de batidas do dia é ímpar | amarelo |
| Página vazia | nenhum campo/base extraído na página | amarelo |
| Valor incerto (`?`) | algum valor bruto contém `?` | amarelo |
| Data fora de sequência | data atual anterior à última data válida vista | **vermelho** |
| Mês fora de sequência | mês/ano não é o mês seguinte ao anterior | **vermelho** |

Datas impossíveis (dia 38, mês 13, 29/02 em ano não bissexto) nunca são corrigidas
silenciosamente — o valor bruto é preservado e a linha é marcada como inválida.

## Exportação de planilha

`GET /api/transcricoes/{id}/planilha?formato=xlsx|csv|json` monta as três saídas a partir da
**mesma** lógica de linhas/colunas — só muda a serialização final. Cores (linha inteira no
`.xlsx`; no `.json` viram um campo `"cor"` por linha, já que `.csv`/`.json` não têm conceito
visual):

| Cor | Hex | Quando |
|---|---|---|
| Cabeçalho | `#173772` (fundo), branco (texto) | sempre |
| Amarelo | `#FFF3CD` | pelo menos um aviso leve, nenhum grave |
| Vermelho | `#F8D7DA` + borda esquerda `#DC3545` | data ou mês fora de sequência (tem prioridade sobre amarelo) |

## Segurança e privacidade

- Upload rejeitado (400, antes de tocar fila/storage) se vazio, > 20MB, ou sem assinatura
  `%PDF-` válida.
- Armazenamento em memória (`InMemoryTranscriptionStore`) — dados somem ao reiniciar o container;
  não há persistência em disco/banco (limitação conhecida, ver abaixo).
- Logs registram apenas o `id` (GUID gerado pela aplicação, não deriva de CPF/nome) — nenhum log
  imprime conteúdo de PDF, nome de funcionário ou valor de holerite.

Detalhe completo em [`SOLUCAO.md`](./SOLUCAO.md#segurança-e-privacidade).

## Testes

```bash
dotnet test   # 58 testes: Domain (34), Application (7), Infrastructure (17)
```

Os testes de `Infrastructure` rodam os extratores contra os PDFs reais de `exemplos/` (não
fixtures sintéticas) — incluindo os 4 testes de OCR contra `time-card-02.pdf`, que fazem skip
manual (não falham) numa máquina sem `pdftoppm`/`tesseract` instalados, e rodam de verdade no
Docker.

## Estrutura do repositório

```
src/QuickFiller.Domain          → regras de negócio puras
src/QuickFiller.Application     → contratos JSON/HTTP, casos de uso, interfaces
src/QuickFiller.Infrastructure  → extratores de PDF, fila de processamento, store, export
src/QuickFiller.Api             → HTTP (controllers finos)
client/                         → React + TypeScript (Vite)
tests/                          → xUnit (Domain, Application, Infrastructure)
exemplos/                       → PDFs de exemplo usados nos testes e na validação manual
entregaveis/planilhas/          → planilha gerada para cada PDF de exemplo
```

## Pendências conhecidas

Cortes de escopo conscientes por causa do prazo, não esquecimentos — lista completa com o porquê
de cada um em [`SOLUCAO.md`](./SOLUCAO.md#pendências-conhecidas-não-implementadas-por-prazo):

- Deploy publicado (aplicação roda local via Docker Compose ou `dotnet run`/`npm run dev`).
- Marcação de incerteza (`?`) por caractere não é produzida por nenhum extrator ainda (a regra e
  o destaque na planilha existem e funcionam — só ninguém escreve `?` na prática hoje).
- OCR para os layouts mais complexos de cartão de ponto (`time-card-03`, 38 páginas com rollover
  de horário; `time-card-04`, scan degradado sem texto legível nem no OCR bruto) e extratores
  reais para holerites sem camada de texto (`payroll-01/03/04`).
- Persistência (dados somem ao reiniciar a API) e CI.

## Documentação completa

- **[`SOLUCAO.md`](./SOLUCAO.md)** — arquitetura, decisões técnicas e o porquê de cada uma,
  contrato HTTP, bibliotecas escolhidas, extração de PDF (texto direto + OCR), regras de negócio,
  exportação de planilha, segurança e privacidade, pendências conhecidas.
- **[`PROCESSO.md`](./PROCESSO.md)** — registro cronológico do processo de desenvolvimento:
  descobertas, pivôs de rota e correções de rumo, incluindo o uso de IA no desenvolvimento.
