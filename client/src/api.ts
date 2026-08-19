import type {
  DocumentTipo,
  SubmitTranscriptionResponse,
  TranscriptionResponse,
  TimeCardValue,
  PayslipValue,
} from "./types";

// Em dev, o vite.config.ts faz proxy de /api para a API .NET (http://localhost:8080).
// Em producao (Docker), o Nginx do container do client faz o mesmo proxy.
const BASE_URL = "/api/transcricoes";

export async function submitTranscription(
  file: File,
  tipo: DocumentTipo,
): Promise<SubmitTranscriptionResponse> {
  const form = new FormData();
  form.append("arquivo", file);
  form.append("tipo", tipo);

  const response = await fetch(BASE_URL, {
    method: "POST",
    body: form,
  });

  if (!response.ok) {
    const body = await safeJson(response);
    throw new Error(body?.erro ?? `Falha ao enviar arquivo (HTTP ${response.status}).`);
  }

  return (await response.json()) as SubmitTranscriptionResponse;
}

export async function getTranscription(id: string): Promise<TranscriptionResponse> {
  const response = await fetch(`${BASE_URL}/${id}`);

  if (!response.ok) {
    throw new Error(`Falha ao consultar transcricao (HTTP ${response.status}).`);
  }

  return (await response.json()) as TranscriptionResponse;
}

export async function updateTranscription(
  id: string,
  value: TimeCardValue | PayslipValue,
): Promise<TranscriptionResponse> {
  const response = await fetch(`${BASE_URL}/${id}`, {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ value }),
  });

  if (!response.ok) {
    const body = await safeJson(response);
    throw new Error(body?.erro ?? `Falha ao salvar alteracoes (HTTP ${response.status}).`);
  }

  return (await response.json()) as TranscriptionResponse;
}

export async function downloadSpreadsheet(
  id: string,
  formato: "xlsx" | "csv" | "json" = "xlsx",
): Promise<Blob> {
  const response = await fetch(`${BASE_URL}/${id}/planilha?formato=${formato}`);

  if (!response.ok) {
    throw new Error(`Falha ao gerar planilha (HTTP ${response.status}).`);
  }

  return await response.blob();
}

async function safeJson(response: Response): Promise<{ erro?: string } | null> {
  try {
    return await response.json();
  } catch {
    return null;
  }
}
