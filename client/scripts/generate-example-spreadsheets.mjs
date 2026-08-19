// Script utilitario (nao faz parte do app) para gerar as planilhas dos 8 PDFs de exemplo como
// entregavel do desafio. Sobe contra uma instancia real da API (respeitando o mesmo contrato
// HTTP fixo que o frontend usa): envia o PDF, espera o processamento e baixa a planilha ja
// pronta via GET /api/transcricoes/:id/planilha?formato=xlsx - a mesma rota que o botao
// "Baixar planilha" da tela de revisao usa. Isso garante que o entregavel e gerado pela mesma
// logica de colunas/cores/avisos que roda em producao, sem duplicar nada aqui.
import { readdirSync } from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(__dirname, "..", "..");
const examplesDir = path.join(repoRoot, "exemplos");
const outDir = path.join(repoRoot, "entregaveis", "planilhas");

const API_BASE = process.env.QUICKFILLER_API ?? "http://localhost:8080";

function tipoFor(fileName) {
  return fileName.startsWith("time-card") ? "cartao-ponto" : "holerite";
}

async function submit(filePath, tipo) {
  const bytes = await import("node:fs/promises").then((fs) => fs.readFile(filePath));
  const form = new FormData();
  form.append("arquivo", new Blob([bytes], { type: "application/pdf" }), path.basename(filePath));
  form.append("tipo", tipo);

  const res = await fetch(`${API_BASE}/api/transcricoes`, { method: "POST", body: form });
  if (!res.ok) {
    throw new Error(`POST falhou (${res.status}): ${await res.text()}`);
  }
  const { id } = await res.json();
  return id;
}

async function pollUntilDone(id) {
  // Ate 180s: cartoes de ponto sem camada de texto caem no fallback de OCR (rasterizacao +
  // tesseract por pagina), que e bem mais lento que a extracao direta via PdfPig - PDFs com
  // dezenas de paginas (ex.: time-card-03) podem levar mais de 1 minuto so no OCR.
  for (let i = 0; i < 360; i++) {
    const res = await fetch(`${API_BASE}/api/transcricoes/${id}`);
    const body = await res.json();
    if (body.status !== "processando") return body;
    await new Promise((r) => setTimeout(r, 500));
  }
  throw new Error(`Timeout aguardando transcricao ${id}`);
}

async function downloadPlanilha(id) {
  const res = await fetch(`${API_BASE}/api/transcricoes/${id}/planilha?formato=xlsx`);
  if (!res.ok) {
    throw new Error(`GET planilha falhou (${res.status}): ${await res.text()}`);
  }
  return Buffer.from(await res.arrayBuffer());
}

async function main() {
  const { mkdir, writeFile } = await import("node:fs/promises");
  await mkdir(outDir, { recursive: true });

  const files = readdirSync(examplesDir).filter((f) => f.endsWith(".pdf")).sort();
  for (const fileName of files) {
    const tipo = tipoFor(fileName);
    const filePath = path.join(examplesDir, fileName);
    process.stdout.write(`Processando ${fileName} (${tipo})... `);
    try {
      const id = await submit(filePath, tipo);
      const result = await pollUntilDone(id);
      if (result.status !== "concluido") {
        console.log(`ERRO: ${result.erro}`);
        continue;
      }
      const xlsx = await downloadPlanilha(id);
      const outPath = path.join(outDir, fileName.replace(/\.pdf$/, ".xlsx"));
      await writeFile(outPath, xlsx);
      console.log(`OK -> ${path.relative(repoRoot, outPath)}`);
    } catch (err) {
      console.log(`ERRO: ${err.message}`);
    }
  }
}

main();
