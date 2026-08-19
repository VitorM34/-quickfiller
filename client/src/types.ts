// Espelha literalmente o contrato JSON do backend (snake_case, string vs number).
// Qualquer mudança aqui precisa ser espelhada nos DTOs em src/QuickFiller.Application/Contracts.

export type DocumentTipo = "cartao-ponto" | "holerite";

export type TranscriptionStatus = "processando" | "concluido" | "erro";

export interface TranscriptionResponse {
  id: string;
  tipo: DocumentTipo;
  status: TranscriptionStatus;
  erro: string | null;
  value: TimeCardValue | PayslipValue | null;
}

export interface SubmitTranscriptionResponse {
  id: string;
}

// ---- cartao-ponto ----

export type PunchKind = "IN" | "OUT";

export interface Punch {
  kind: PunchKind;
  time_raw: string;
  time_hhmm: string;
}

export interface Day {
  date_raw: string;
  punches: Punch[];
}

export interface PageResult {
  page: number;
  days: Day[];
}

export interface TimeCardValue {
  pages: PageResult[];
}

// ---- holerite ----

export interface Field {
  code: string;
  label: string;
  reference: string;
  value: string;
}

export interface Base {
  label: string;
  value: string;
}

export interface PageResultHolerite {
  page: number;
  year: string;
  month: string;
  fields: Field[];
  bases: Base[];
}

export interface PayslipValue {
  pages: PageResultHolerite[];
}
