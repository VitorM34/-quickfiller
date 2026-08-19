import { saveAs } from "file-saver";
import { downloadSpreadsheet } from "./api";

// A planilha é gerada no servidor (GET /api/transcricoes/:id/planilha); o cliente só baixa.
export async function exportSpreadsheet(id: string, fileName: string, formato: "xlsx" | "csv" | "json" = "xlsx") {
  const blob = await downloadSpreadsheet(id, formato);
  saveAs(blob, fileName);
}
