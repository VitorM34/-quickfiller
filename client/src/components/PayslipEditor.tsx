import type { PayslipValue, Field, Base } from "../types";
import { isMonthOutOfSequence, isPageEmpty, parseMonthCompetency } from "../warnings";

interface Props {
  value: PayslipValue;
  onChange: (value: PayslipValue) => void;
}

export function PayslipEditor({ value, onChange }: Props) {
  let previousCompetency: ReturnType<typeof parseMonthCompetency> | null = null;

  function updateField(pageIndex: number, fieldIndex: number, updater: (field: Field) => Field) {
    const pages = value.pages.map((page, pi) => {
      if (pi !== pageIndex) return page;
      return { ...page, fields: page.fields.map((f, fi) => (fi === fieldIndex ? updater(f) : f)) };
    });
    onChange({ ...value, pages });
  }

  function updateBase(pageIndex: number, baseIndex: number, updater: (base: Base) => Base) {
    const pages = value.pages.map((page, pi) => {
      if (pi !== pageIndex) return page;
      return { ...page, bases: page.bases.map((b, bi) => (bi === baseIndex ? updater(b) : b)) };
    });
    onChange({ ...value, pages });
  }

  if (value.pages.length === 0) {
    return (
      <p className="pdf-preview-missing">
        Não foi possível extrair dados deste holerite automaticamente (provavelmente um documento
        escaneado sem camada de texto reconhecível). Esta é uma limitação conhecida do extrator
        para este tipo de documento — o PDF original continua disponível ao lado para conferência
        manual.
      </p>
    );
  }

  return (
    <>
      {value.pages.map((page, pageIndex) => {
        const competency = parseMonthCompetency(page.year, page.month);
        const empty = isPageEmpty(page.fields.length, page.bases.length);
        const outOfSequence = isMonthOutOfSequence(previousCompetency, competency);
        if (competency.isValid) {
          previousCompetency = competency;
        }
        const hasWarning = empty || outOfSequence;

        return (
          <div className={`payslip-page ${hasWarning ? "row-warning" : ""}`} key={pageIndex}>
            <h3>
              Página {page.page} — {page.month}/{page.year}
              {empty && <span className="warning-tag">página vazia</span>}
              {outOfSequence && <span className="warning-tag">mês fora de sequência</span>}
            </h3>

            <table className="editor-table">
              <thead>
                <tr>
                  <th>Código</th>
                  <th>Nome</th>
                  <th>Referência</th>
                  <th>Valor</th>
                </tr>
              </thead>
              <tbody>
                {page.fields.map((field, fieldIndex) => (
                  <tr key={fieldIndex}>
                    <td>
                      <input
                        value={field.code}
                        onChange={(e) =>
                          updateField(pageIndex, fieldIndex, (f) => ({ ...f, code: e.target.value }))
                        }
                      />
                    </td>
                    <td>
                      <input
                        value={field.label}
                        onChange={(e) =>
                          updateField(pageIndex, fieldIndex, (f) => ({ ...f, label: e.target.value }))
                        }
                      />
                    </td>
                    <td>
                      <input
                        value={field.reference}
                        onChange={(e) =>
                          updateField(pageIndex, fieldIndex, (f) => ({ ...f, reference: e.target.value }))
                        }
                      />
                    </td>
                    <td>
                      <input
                        value={field.value}
                        onChange={(e) =>
                          updateField(pageIndex, fieldIndex, (f) => ({ ...f, value: e.target.value }))
                        }
                      />
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>

            {page.bases.length > 0 && (
              <table className="editor-table bases-table">
                <thead>
                  <tr>
                    <th>Base</th>
                    <th>Valor</th>
                  </tr>
                </thead>
                <tbody>
                  {page.bases.map((base, baseIndex) => (
                    <tr key={baseIndex}>
                      <td>
                        <input
                          value={base.label}
                          onChange={(e) =>
                            updateBase(pageIndex, baseIndex, (b) => ({ ...b, label: e.target.value }))
                          }
                        />
                      </td>
                      <td>
                        <input
                          value={base.value}
                          onChange={(e) =>
                            updateBase(pageIndex, baseIndex, (b) => ({ ...b, value: e.target.value }))
                          }
                        />
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </div>
        );
      })}
    </>
  );
}
