import { useRef, useState } from "react";
import type { DocumentTipo } from "../types";

interface Props {
  disabled: boolean;
  onSubmit: (file: File, tipo: DocumentTipo) => void;
}

export function UploadForm({ disabled, onSubmit }: Props) {
  const [file, setFile] = useState<File | null>(null);
  const [tipo, setTipo] = useState<DocumentTipo>("cartao-ponto");
  const [isDragOver, setIsDragOver] = useState(false);
  const inputRef = useRef<HTMLInputElement>(null);

  function handleSubmit(e: React.FormEvent) {
    e.preventDefault();
    if (!file) return;
    onSubmit(file, tipo);
  }

  function pickFile(candidate: File | undefined | null) {
    if (candidate && candidate.type === "application/pdf") {
      setFile(candidate);
    }
  }

  function handleDrop(e: React.DragEvent<HTMLLabelElement>) {
    e.preventDefault();
    setIsDragOver(false);
    if (disabled) return;
    pickFile(e.dataTransfer.files?.[0]);
  }

  return (
    <form className="upload-form" onSubmit={handleSubmit}>
      <label className="field">
        <span className="field-label">Tipo de documento</span>
        <select value={tipo} onChange={(e) => setTipo(e.target.value as DocumentTipo)} disabled={disabled}>
          <option value="cartao-ponto">Cartão de ponto</option>
          <option value="holerite">Holerite</option>
        </select>
      </label>

      <label
        className={`dropzone ${isDragOver ? "dropzone-active" : ""} ${file ? "dropzone-filled" : ""}`}
        onDragOver={(e) => {
          e.preventDefault();
          if (!disabled) setIsDragOver(true);
        }}
        onDragLeave={() => setIsDragOver(false)}
        onDrop={handleDrop}
      >
        <input
          ref={inputRef}
          type="file"
          accept="application/pdf"
          disabled={disabled}
          onChange={(e) => pickFile(e.target.files?.[0])}
        />
        <span className="dropzone-icon" aria-hidden>
          📄
        </span>
        <span className="dropzone-text">
          {file ? (
            <strong>{file.name}</strong>
          ) : (
            <>
              <strong>Clique para escolher</strong> ou arraste um PDF aqui
            </>
          )}
        </span>
      </label>

      <button type="submit" disabled={disabled || !file}>
        {disabled ? "Enviando…" : "Enviar"}
      </button>
    </form>
  );
}
