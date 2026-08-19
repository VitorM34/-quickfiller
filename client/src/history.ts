// Histórico client-side: o contrato HTTP não tem endpoint de listagem, então guardamos os
// últimos ids no navegador como atalho de navegação (nunca é fonte de verdade).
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
  
  }
}

// Remove um item órfão (servidor respondeu 404 pra um id que o navegador ainda lembra).
export function removeRecent(id: string): void {
  try {
    const next = loadRecent().filter((e) => e.id !== id);
    window.localStorage.setItem(STORAGE_KEY, JSON.stringify(next));
  } catch {
    // degrada silenciosamente
  }
}
