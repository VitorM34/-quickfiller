// Porta fiel da logica de avisos do backend (src/QuickFiller.Domain/BrazilianDate.cs e
// src/QuickFiller.Domain/Warnings/*.cs). O contrato HTTP nao inclui avisos na resposta (o
// campo "value" e so os dados extraidos), entao a mesma logica de dominio e reimplementada
// aqui e usada tanto para destacar linhas na tabela de revisao quanto para gerar a planilha
// exportada - uma unica fonte de verdade do lado do cliente.

export interface BrazilianDate {
  day: number;
  month: number;
  year: number;
  isValid: boolean;
}

const INVALID_DATE: BrazilianDate = { day: -1, month: -1, year: -1, isValid: false };

export function parseBrazilianDate(dateRaw: string): BrazilianDate {
  const parts = dateRaw.split("/");
  if (parts.length !== 3) {
    return INVALID_DATE;
  }

  const [dayStr, monthStr, yearStr] = parts;
  const day = parseDigitsOnly(dayStr);
  const month = parseDigitsOnly(monthStr);
  const year = parseDigitsOnly(yearStr);

  if (day === null || month === null || year === null) {
    return INVALID_DATE;
  }

  const isValid = isRealCalendarDate(day, month, year);
  return { day, month, year, isValid };
}

function parseDigitsOnly(value: string): number | null {
  if (value.length === 0 || !/^\d+$/.test(value)) {
    return null;
  }
  return Number.parseInt(value, 10);
}

function isRealCalendarDate(day: number, month: number, year: number): boolean {
  if (month < 1 || month > 12 || day < 1 || year < 1) {
    return false;
  }
  return day <= daysInMonth(year, month);
}

function daysInMonth(year: number, month: number): number {
  return new Date(year, month, 0).getDate();
}

// ---- cartao-ponto ----

export function hasOddPunchCount(punchCount: number): boolean {
  return punchCount % 2 !== 0;
}

export function isDateOutOfSequence(previous: BrazilianDate | null, current: BrazilianDate): boolean {
  if (!current.isValid) {
    return true;
  }
  if (previous === null || !previous.isValid) {
    return false;
  }
  return ordinal(current) < ordinal(previous);
}

function ordinal(date: BrazilianDate): number {
  return date.year * 10000 + date.month * 100 + date.day;
}

// ---- holerite ----

export interface MonthCompetency {
  year: number;
  month: number;
  isValid: boolean;
}

export function parseMonthCompetency(year: string, month: string): MonthCompetency {
  const y = parseDigitsOnly(year);
  const m = parseDigitsOnly(month);
  if (y === null || m === null || m < 1 || m > 12 || y < 1) {
    return { year: y ?? -1, month: m ?? -1, isValid: false };
  }
  return { year: y, month: m, isValid: true };
}

export function nextExpectedCompetency(competency: MonthCompetency): MonthCompetency {
  return competency.month === 12
    ? { year: competency.year + 1, month: 1, isValid: true }
    : { year: competency.year, month: competency.month + 1, isValid: true };
}

export function isPageEmpty(fieldsCount: number, basesCount: number): boolean {
  return fieldsCount === 0 && basesCount === 0;
}

export function isMonthOutOfSequence(
  previousValid: MonthCompetency | null,
  current: MonthCompetency,
): boolean {
  if (!current.isValid || previousValid === null) {
    return false;
  }
  if (current.year === previousValid.year && current.month === previousValid.month) {
    return false;
  }
  const expected = nextExpectedCompetency(previousValid);
  return current.year !== expected.year || current.month !== expected.month;
}
