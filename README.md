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

## Como rodar

```bash
docker compose up --build
# API:    http://localhost:8080
# Client: http://localhost:5173
```

Alternativa sem Docker (backend e frontend em terminais separados) e detalhes sobre a dependência
opcional de OCR (`poppler` + `tesseract`) estão em [`SOLUCAO.md`](./SOLUCAO.md#como-rodar-localmente).

## O fluxo, passo a passo

```
enviar PDF  →  processar (assíncrono)  →  revisar a transcrição  →  baixar a planilha
```

1. **Envio** — na tela inicial, escolhe o tipo de documento (cartão de ponto ou holerite) e
   arrasta/seleciona o PDF. `POST /api/transcricoes` devolve `202 Accepted` com um `id` na hora —
   o processamento não roda dentro do request HTTP (evita timeout de proxy em produção).
2. **Processamento** — o `id` entra numa fila (`ChannelProcessingQueue`) consumida por um
   `BackgroundService` (`TranscriptionWorker`). Ele decide, por página, entre dois caminhos de
   extração:
   - **Texto direto (PdfPig)**, quando o PDF tem camada de texto real;
   - **OCR (`pdftoppm` + Tesseract)**, como fallback automático, quando a página não tem nenhum
     caractere extraível (scan puro ou glifos vetoriais).
   A interface consulta `GET /api/transcricoes/{id}` a cada 1.5s até o `status` sair de
   `processando`, com um indicador visual de progresso.
3. **Revisão** — a transcrição aparece numa tabela editável ao lado do PDF original. Linhas com
   problema (batidas ímpares, data/mês fora de sequência, página vazia, valor incerto) ficam
   destacadas em amarelo ou vermelho, com o motivo legível — mesmas cores da planilha final.
   Qualquer campo pode ser corrigido na hora; "Salvar alterações" persiste via
   `PUT /api/transcricoes/{id}`.
4. **Download** — o botão baixa `GET /api/transcricoes/{id}/planilha?formato=xlsx|csv|json`,
   sempre montada no servidor a partir do que está salvo (salva a edição pendente antes de
   disparar o download, então a planilha nunca sai desatualizada em relação à tela).

Cartão de ponto e holerite **compartilham** envio, fila, revisão e download — só a leitura do PDF
e a forma da planilha mudam entre os dois (`IDocumentExtractor` / `ISpreadsheetExportService`).

## Como foi construído (resumo)

1. Contrato HTTP e formatos JSON auditados campo a campo contra o enunciado, antes de qualquer
   lógica — divergência de contrato zera a nota de precisão independente da extração.
2. Regras de negócio (datas impossíveis, os 4 avisos de inconsistência) em TDD, isoladas em
   `Domain`, sem depender de PDF/HTTP — testes rodam em milissegundos.
3. Extração real, validada contra os PDFs de `exemplos/` (não mocks): texto direto para os
   layouts com camada de texto, OCR real (Tesseract) como fallback para os escaneados.
4. API assíncrona (fila + worker em background) desde o início — processar dentro do request é
   um erro comum listado no próprio enunciado.
5. Frontend React consumindo o mesmo contrato, com `types.ts` espelhando os DTOs em C#.
6. Docker Compose cobrindo API (com toolchain de OCR instalado na imagem) + client.

O histórico completo de decisões, pivôs, descobertas e pontos em que a IA usada no
desenvolvimento errou o caminho está em [`PROCESSO.md`](./PROCESSO.md) — inclui as respostas às
perguntas obrigatórias do enunciado sobre uso de IA.

## Testes

```bash
dotnet test   # 58 testes: Domain (34), Application (7), Infrastructure (17)
```

Os testes de `Infrastructure` rodam os extratores contra os PDFs reais de `exemplos/`, não
fixtures sintéticas.

## Documentação

- **[`SOLUCAO.md`](./SOLUCAO.md)** — arquitetura, decisões técnicas e o porquê de cada uma,
  contrato HTTP, bibliotecas escolhidas, extração de PDF (texto direto + OCR), regras de negócio,
  exportação de planilha, segurança e privacidade, pendências conhecidas.
- **[`PROCESSO.md`](./PROCESSO.md)** — registro cronológico do processo de desenvolvimento:
  descobertas, pivôs de rota e correções de rumo.

## Estrutura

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
