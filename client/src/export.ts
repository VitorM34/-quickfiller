import { saveAs } from "file-saver";
import { downloadSpreadsheet } from "./api";

// A planilha final e gerada no servidor (GET /api/transcricoes/:id/planilha), que e a mesma
// fonte usada pelo script de entregaveis (client/scripts/generate-example-spreadsheets.mjs) e
// pela correcao automatizada do desafio. O cliente so pede o arquivo e dispara o download -
// nao ha mais logica de colunas/cores duplicada aqui.
export async function exportSpreadsheet(id: string, fileName: string, formato: "xlsx" | "csv" | "json" = "xlsx") {
  const blob = await downloadSpreadsheet(id, formato);
  saveAs(blob, fileName);
}
