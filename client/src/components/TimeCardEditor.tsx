import type { TimeCardValue, Day, Punch, PunchKind } from "../types";
import { hasOddPunchCount, isDateOutOfSequence, parseBrazilianDate } from "../warnings";

interface Props {
  value: TimeCardValue;
  onChange: (value: TimeCardValue) => void;
}

export function TimeCardEditor({ value, onChange }: Props) {
  let previousDate: ReturnType<typeof parseBrazilianDate> | null = null;

  function updateDay(pageIndex: number, dayIndex: number, updater: (day: Day) => Day) {
    const pages = value.pages.map((page, pi) => {
      if (pi !== pageIndex) return page;
      const days = page.days.map((day, di) => (di === dayIndex ? updater(day) : day));
      return { ...page, days };
    });
    onChange({ ...value, pages });
  }

  function updatePunch(
    pageIndex: number,
    dayIndex: number,
    punchIndex: number,
    updater: (punch: Punch) => Punch,
  ) {
    updateDay(pageIndex, dayIndex, (day) => ({
      ...day,
      punches: day.punches.map((p, i) => (i === punchIndex ? updater(p) : p)),
    }));
  }

  function addPunch(pageIndex: number, dayIndex: number) {
    updateDay(pageIndex, dayIndex, (day) => {
      const nextKind: PunchKind = day.punches.length % 2 === 0 ? "IN" : "OUT";
      return { ...day, punches: [...day.punches, { kind: nextKind, time_raw: "", time_hhmm: "" }] };
    });
  }

  function removePunch(pageIndex: number, dayIndex: number, punchIndex: number) {
    updateDay(pageIndex, dayIndex, (day) => ({
      ...day,
      punches: day.punches.filter((_, i) => i !== punchIndex),
    }));
  }

  const hasAnyDay = value.pages.some((page) => page.days.length > 0);

  if (!hasAnyDay) {
    return (
      <p className="pdf-preview-missing">
        Nenhum registro de ponto foi encontrado neste documento. Isso costuma acontecer quando o
        tipo selecionado não corresponde ao conteúdo do PDF (ex: um holerite marcado como "Cartão
        de ponto"). Troque o tipo acima para reprocessar, ou confira o PDF ao lado.
      </p>
    );
  }

  return (
    <table className="editor-table">
      <thead>
        <tr>
          <th>Página</th>
          <th>Data</th>
          <th>Batidas</th>
          <th>Avisos</th>
        </tr>
      </thead>
      <tbody>
        {value.pages.map((page, pageIndex) =>
          page.days.map((day, dayIndex) => {
            const currentDate = parseBrazilianDate(day.date_raw);
            const odd = hasOddPunchCount(day.punches.length);
            const outOfSequence = isDateOutOfSequence(previousDate, currentDate);
            if (currentDate.isValid) {
              previousDate = currentDate;
            }
            const hasWarning = odd || outOfSequence;

            return (
              <tr key={`${pageIndex}-${dayIndex}`} className={hasWarning ? "row-warning" : undefined}>
                <td>{page.page}</td>
                <td>
                  <input
                    className="date-input"
                    value={day.date_raw}
                    onChange={(e) =>
                      updateDay(pageIndex, dayIndex, (d) => ({ ...d, date_raw: e.target.value }))
                    }
                  />
                </td>
                <td>
                  <div className="punch-list">
                    {day.punches.map((punch, punchIndex) => (
                      <div className="punch-row" key={punchIndex}>
                        <select
                          value={punch.kind}
                          onChange={(e) =>
                            updatePunch(pageIndex, dayIndex, punchIndex, (p) => ({
                              ...p,
                              kind: e.target.value as PunchKind,
                            }))
                          }
                        >
                          <option value="IN">Entrada</option>
                          <option value="OUT">Saída</option>
                        </select>
                        <input
                          type="time"
                          className="time-input"
                          value={punch.time_hhmm}
                          onChange={(e) =>
                            updatePunch(pageIndex, dayIndex, punchIndex, (p) => ({
                              ...p,
                              time_raw: e.target.value,
                              time_hhmm: e.target.value,
                            }))
                          }
                        />
                        <button type="button" onClick={() => removePunch(pageIndex, dayIndex, punchIndex)}>
                          remover
                        </button>
                      </div>
                    ))}
                    <button type="button" onClick={() => addPunch(pageIndex, dayIndex)}>
                      + batida
                    </button>
                  </div>
                </td>
                <td className="warnings-cell">
                  {odd && <span className="warning-tag">batidas ímpares</span>}
                  {outOfSequence && <span className="warning-tag">data fora de sequência</span>}
                </td>
              </tr>
            );
          }),
        )}
      </tbody>
    </table>
  );
}
