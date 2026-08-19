// Persistência client-side "de conveniência": o contrato HTTP fixo do desafio não define
// um endpoint de listagem (só POST/GET-por-id/PUT/GET-planilha), então não tem como o servidor
// devolver "todas as transcrições". Pra não perder o acesso a um documento já processado quando
// a pessoa atualiza a página ou clica em "Novo envio" sem querer, guardamos aqui, só no navegador,
// os últimos ids enviados. Isso nunca é fonte de verdade - é só um atalho de navegação.
import type { DocumentTipo } from "./types";

const STORAGE_KEY = "quickfiller.recentes";
const MAX_ITEMS = 8;

export interface RecentEntry {
  id: string;
  tipo: DocumentTipo;
  fileName: string;
  createdAt: number;
}

export function loadRecent(): RecentEntry[] {
  try {
    const raw = window.localStorage.getItem(STORAGE_KEY);
    if (!raw) return [];
    const parsed = JSON.parse(raw);
    return Array.isArray(parsed) ? parsed : [];
  } catch {
    return [];
  }
}

export function saveRecent(entry: RecentEntry): void {
  try {
    const current = loadRecent().filter((e) => e.id !== entry.id);
    const next = [entry, ...current].slice(0, MAX_ITEMS);
    window.localStorage.setItem(STORAGE_KEY, JSON.stringify(next));
  } catch {
    // localStorage indisponível (modo privado, quota etc.) - degrada silenciosamente,
    // já que isso é só conveniência de navegação, não funcionalidade essencial.
  }
}
