import type {
  DocumentTipo,
  SubmitTranscriptionResponse,
  TranscriptionResponse,
  TimeCardValue,
  PayslipValue,
} from "./types";

// Proxied para a API .NET pelo vite.config.ts em dev e pelo Nginx do client em produção.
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

// Erro tipado pra distinguir "documento não existe mais" (404, id órfão) de outras falhas.
export class TranscriptionNotFoundError extends Error {
  constructor(id: string) {
    super(`Transcricao ${id} nao encontrada (HTTP 404).`);
    this.name = "TranscriptionNotFoundError";
  }
}

export async function getTranscription(id: string): Promise<TranscriptionResponse> {
  const response = await fetch(`${BASE_URL}/${id}`);

  if (response.status === 404) {
    throw new TranscriptionNotFoundError(id);
  }

  if (!response.ok) {
    throw new Error(`Falha ao consultar transcricao (HTTP ${response.status}).`);
  }

  return (await response.json()) as TranscriptionResponse;
}

export async function getTranscriptionPdf(id: string): Promise<Blob | null> {
  const response = await fetch(`${BASE_URL}/${id}/pdf`);

  if (response.status === 404) {
    return null;
  }

  if (!response.ok) {
    throw new Error(`Falha ao buscar PDF (HTTP ${response.status}).`);
  }

  return await response.blob();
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

export async function changeTranscriptionTipo(
  id: string,
  tipo: DocumentTipo,
): Promise<TranscriptionResponse> {
  const response = await fetch(`${BASE_URL}/${id}/tipo`, {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ tipo }),
  });

  if (!response.ok) {
    const body = await safeJson(response);
    throw new Error(body?.erro ?? `Falha ao trocar o tipo do documento (HTTP ${response.status}).`);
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
