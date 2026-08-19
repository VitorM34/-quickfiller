import { useEffect, useState } from "react";

interface Props {
  file: File;
}

// O backend nao expoe um endpoint HTTP para reler os bytes do PDF (o contrato fixo so define
// POST/GET/PUT de transcricoes) - entao a previa usa o proprio File que o usuario selecionou
// no upload, mantido em memoria no navegador via object URL.
export function PdfPreview({ file }: Props) {
  const [url, setUrl] = useState<string | null>(null);

  useEffect(() => {
    const objectUrl = URL.createObjectURL(file);
    setUrl(objectUrl);
    return () => URL.revokeObjectURL(objectUrl);
  }, [file]);

  if (!url) {
    return null;
  }

  return <iframe className="pdf-preview" title="Pré-visualização do PDF" src={url} />;
}
