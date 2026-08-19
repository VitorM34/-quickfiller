import { useCallback, useEffect, useRef, useState } from "react";
import "./App.css";
import { getTranscription, submitTranscription, updateTranscription } from "./api";
import { UploadForm } from "./components/UploadForm";
import { PdfPreview } from "./components/PdfPreview";
import { TimeCardEditor } from "./components/TimeCardEditor";
import { PayslipEditor } from "./components/PayslipEditor";
import { exportSpreadsheet } from "./export";
import { loadRecent, saveRecent, type RecentEntry } from "./history";
import type { DocumentTipo, PayslipValue, TimeCardValue, TranscriptionResponse } from "./types";

const POLL_INTERVAL_MS = 1500;

type Phase = "idle" | "uploading" | "processando" | "concluido" | "erro";

// Le/escreve o id da transcricao atual na URL (?id=...) so pra sobreviver a um F5 -
// nao e roteamento de verdade, e so um jeito barato de nao perder a referencia ao
// clicar sem querer em voltar/recarregar.
function setUrlId(id: string | null) {
  const url = new URL(window.location.href);
  if (id) {
    url.searchParams.set("id", id);
  } else {
    url.searchParams.delete("id");
  }
  window.history.replaceState(null, "", url);
}

function App() {
  const [file, setFile] = useState<File | null>(null);
  const [transcription, setTranscription] = useState<TranscriptionResponse | null>(null);
  const [editedValue, setEditedValue] = useState<TimeCardValue | PayslipValue | null>(null);
  const [phase, setPhase] = useState<Phase>("idle");
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [isSaving, setIsSaving] = useState(false);
  const [saveMessage, setSaveMessage] = useState<string | null>(null);
  const [recentes, setRecentes] = useState<RecentEntry[]>([]);
  const pollTimer = useRef<number | null>(null);

  const stopPolling = useCallback(() => {
    if (pollTimer.current !== null) {
      window.clearTimeout(pollTimer.current);
      pollTimer.current = null;
    }
  }, []);

  useEffect(() => stopPolling, [stopPolling]);

  useEffect(() => {
    setRecentes(loadRecent());

    // Reabre a transcricao se o link atual ja tinha ?id= (F5, "voltar" do navegador etc.).
    // A previa do PDF nao volta (o backend nao guarda os bytes originais no contrato),
    // mas os dados extraidos/editados e a exportacao continuam disponiveis.
    const existingId = new URLSearchParams(window.location.search).get("id");
    if (existingId) {
      void restoreFromId(existingId);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  async function restoreFromId(id: string) {
    setFile(null);
    setErrorMessage(null);
    setSaveMessage(null);
    setUrlId(id);
    try {
      const response = await getTranscription(id);
      setTranscription(response);

      if (response.status === "processando") {
        setPhase("processando");
        pollUntilDone(id);
        return;
      }

      if (response.status === "concluido") {
        setEditedValue(response.value);
        setPhase("concluido");
        return;
      }

      setPhase("erro");
      setErrorMessage(response.erro ?? "Falha ao processar o documento.");
    } catch (err) {
      setPhase("erro");
      setErrorMessage(err instanceof Error ? err.message : String(err));
    }
  }

  function pollUntilDone(id: string) {
    const tick = async () => {
      try {
        const response = await getTranscription(id);
        setTranscription(response);

        if (response.status === "processando") {
          pollTimer.current = window.setTimeout(tick, POLL_INTERVAL_MS);
          return;
        }

        if (response.status === "concluido") {
          setEditedValue(response.value);
          setPhase("concluido");
          return;
        }

        setPhase("erro");
        setErrorMessage(response.erro ?? "Falha ao processar o documento.");
      } catch (err) {
        setPhase("erro");
        setErrorMessage(err instanceof Error ? err.message : String(err));
      }
    };

    void tick();
  }

  async function handleUpload(selectedFile: File, tipo: DocumentTipo) {
    setFile(selectedFile);
    setPhase("uploading");
    setErrorMessage(null);
    setSaveMessage(null);
    setTranscription(null);
    setEditedValue(null);

    try {
      const { id } = await submitTranscription(selectedFile, tipo);
      setPhase("processando");
      setUrlId(id);
      saveRecent({ id, tipo, fileName: selectedFile.name, createdAt: Date.now() });
      setRecentes(loadRecent());
      pollUntilDone(id);
    } catch (err) {
      setPhase("erro");
      setErrorMessage(err instanceof Error ? err.message : String(err));
    }
  }

  async function handleSave() {
    if (!transcription || !editedValue) return;
    setIsSaving(true);
    setSaveMessage(null);
    try {
      const updated = await updateTranscription(transcription.id, editedValue);
      setTranscription(updated);
      setSaveMessage("Alterações salvas.");
    } catch (err) {
      setSaveMessage(err instanceof Error ? err.message : String(err));
    } finally {
      setIsSaving(false);
    }
  }

  async function handleExport() {
    if (!transcription || !editedValue) return;
    const baseName = file?.name.replace(/\.pdf$/i, "") ?? transcription.id;
    setIsSaving(true);
    setSaveMessage(null);
    try {
      // A planilha e gerada a partir do que esta salvo no servidor, entao qualquer edicao
      // pendente na tabela precisa ser persistida antes do download refletir ela.
      const updated = await updateTranscription(transcription.id, editedValue);
      setTranscription(updated);
      await exportSpreadsheet(transcription.id, `${baseName}.xlsx`);
    } catch (err) {
      setSaveMessage(err instanceof Error ? err.message : String(err));
    } finally {
      setIsSaving(false);
    }
  }

  function handleReset() {
    stopPolling();
    setFile(null);
    setTranscription(null);
    setEditedValue(null);
    setPhase("idle");
    setErrorMessage(null);
    setSaveMessage(null);
    setUrlId(null);
  }

  const isUploadView = phase === "idle" || phase === "uploading";

  return (
    <div className="app-shell">
      <aside className="sidebar">
        <div className="sidebar-brand">
          <span className="logo-mark">QF</span>
          <div>
            <h1>Quick Filler</h1>
            <p>Cartão de ponto e holerite</p>
          </div>
        </div>

        <nav className="sidebar-nav">
          <button type="button" className={`nav-item ${isUploadView ? "active" : ""}`} onClick={handleReset}>
            <span className="nav-icon" aria-hidden>
              ＋
            </span>
            Novo envio
          </button>
        </nav>

        <div className="sidebar-section">
          <h2>Documentos processados</h2>
          {recentes.length === 0 ? (
            <p className="sidebar-empty">Seus envios aparecem aqui depois de processados.</p>
          ) : (
            <ul className="recentes-list">
              {recentes.map((r) => (
                <li key={r.id}>
                  <button
                    type="button"
                    className={`recente-item ${transcription?.id === r.id ? "active" : ""}`}
                    onClick={() => restoreFromId(r.id)}
                  >
                    <span className={`recente-icon ${r.tipo}`} aria-hidden>
                      {r.tipo === "cartao-ponto" ? "🕒" : "💰"}
                    </span>
                    <span className="recente-info">
                      <span className="recente-nome">{r.fileName}</span>
                      <span className="recente-meta">
                        {r.tipo === "cartao-ponto" ? "Cartão de ponto" : "Holerite"} ·{" "}
                        {new Date(r.createdAt).toLocaleDateString("pt-BR")}
                      </span>
                    </span>
                  </button>
                </li>
              ))}
            </ul>
          )}
        </div>
      </aside>

      <main className="main-content">
        {isUploadView && (
          <div className="upload-view">
            <div className="card upload-card">
              <h2>Enviar documento</h2>
              <UploadForm disabled={phase === "uploading"} onSubmit={handleUpload} />
            </div>

            <ol className="steps">
              <li>
                <span className="step-index">1</span>
                <span>Envie o PDF do cartão de ponto ou holerite.</span>
              </li>
              <li>
                <span className="step-index">2</span>
                <span>Revise os dados extraídos lado a lado com o documento original.</span>
              </li>
              <li>
                <span className="step-index">3</span>
                <span>Baixe a planilha corrigida em .xlsx, .csv ou .json.</span>
              </li>
            </ol>
          </div>
        )}

        {phase === "processando" && (
          <p className="status-message">
            <span className="spinner" /> Processando documento…
          </p>
        )}

        {phase === "erro" && errorMessage && <p className="status-message error">{errorMessage}</p>}

        {phase === "concluido" && transcription && editedValue && (
          <div className="review-layout">
            <div className="review-pdf">
              {file ? (
                <PdfPreview file={file} />
              ) : (
                <p className="pdf-preview-missing">
                  Pré-visualização indisponível: este documento foi reaberto a partir do
                  histórico e o servidor não guarda os bytes originais do PDF. Os dados
                  extraídos abaixo continuam completos e editáveis.
                </p>
              )}
            </div>

            <div className="review-table">
              <div className="review-actions">
                <button type="button" onClick={handleSave} disabled={isSaving}>
                  {isSaving ? "Salvando…" : "Salvar alterações"}
                </button>
                <button type="button" className="secondary" onClick={handleExport}>
                  Baixar planilha
                </button>
                {saveMessage && <span className="save-message">{saveMessage}</span>}
              </div>

              {transcription.tipo === "cartao-ponto" ? (
                <TimeCardEditor
                  value={editedValue as TimeCardValue}
                  onChange={(v) => setEditedValue(v)}
                />
              ) : (
                <PayslipEditor value={editedValue as PayslipValue} onChange={(v) => setEditedValue(v)} />
              )}
            </div>
          </div>
        )}
      </main>
    </div>
  );
}

export default App;
