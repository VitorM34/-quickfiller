import { useEffect, useState } from "react";

interface Props {
  file: Blob;
}

// Aceita File (upload) ou Blob (buscado do backend) - o iframe só se importa com os bytes.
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
