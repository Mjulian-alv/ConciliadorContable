# Fecha: 07/12/2026 - TAREA: 00263 - Linea: 1 - La primera pasada mide el contenido para conservar el pie y los diálogos completos.
import html
import os
from pathlib import Path
import re
import struct
import subprocess

SOURCE = Path(__file__).resolve().parent
DOC = SOURCE.parent
CHROME = Path(r"C:\Program Files\Google\Chrome\Application\chrome.exe")
PROFILE = SOURCE / ".captura"
MERMAID = Path(r"C:\Program Files\Microsoft SQL Server Management Studio 22\Release\Common7\IDE\CommonExtensions\Microsoft\Markdown\Preview\Dependencies\mermaidJS\mermaid.min.js")
CDN = "https://cdn.jsdelivr.net/npm/mermaid@10.9.1/dist/mermaid.min.js"


def flow_html(diagram):
    fallback = html.escape(MERMAID.as_uri(), quote=True)
    return f"""<!doctype html>
<html lang="es-AR"><head><meta charset="utf-8"><title>Flujograma · Usuarios y permisos</title>
<style>
body{{margin:0;background:#f3f5f7;color:#153445;font:16px "Segoe UI",sans-serif}}
main{{padding:28px;width:max-content;min-width:100%;box-sizing:border-box}}
h1{{margin:0 0 18px;font-size:26px}}
#diagram{{margin:0;background:white;border:1px solid #dce3e7;border-radius:9px;padding:20px}}
#diagram svg{{display:block;margin:auto}}
</style></head><body><main><h1>Usuarios y permisos · Conciliador Contable</h1><div id="diagram"></div></main>
<pre id="source" hidden>{html.escape(diagram)}</pre>
<script>
async function renderFlow() {{
  const engine = window.mermaid?.default || window.mermaid;
  engine.initialize({{startOnLoad:false,theme:"base",flowchart:{{useMaxWidth:false,htmlLabels:true,curve:"basis"}},
    themeVariables:{{fontFamily:"Segoe UI, Arial",fontSize:"16px",primaryColor:"#e6f2f0",primaryBorderColor:"#007e79",primaryTextColor:"#153445",lineColor:"#647786",secondaryColor:"#fff1d7",tertiaryColor:"#f3f5f7"}}}});
  const result = await engine.render("usuarios-flow", document.querySelector("#source").textContent);
  document.querySelector("#diagram").innerHTML = result.svg;
  const main = document.querySelector("main");
  document.body.dataset.measure = [main.scrollWidth, main.scrollHeight].join("x");
}}
</script>
<script src="{fallback}" onload="renderFlow()" onerror="const script=document.createElement('script');script.src='{CDN}';script.onload=renderFlow;document.head.append(script)"></script>
</body></html>
"""


def chrome(source, width, height, option):
    command = [
        str(CHROME), "--headless", "--no-sandbox", "--disable-gpu", "--disable-software-rasterizer",
        "--no-first-run", "--disable-background-networking", "--disable-crash-reporter",
        f"--user-data-dir={PROFILE}", f"--window-size={width},{height}",
        "--hide-scrollbars", "--force-device-scale-factor=1", "--virtual-time-budget=3000",
        option, source.as_uri(),
    ]
    env = dict(os.environ, TEMP=str(PROFILE), TMP=str(PROFILE))
    PROFILE.mkdir(exist_ok=True)
    return subprocess.run(command, stdout=subprocess.PIPE, stderr=subprocess.PIPE, env=env, timeout=35, check=True).stdout


def capture(source):
    is_flow = source.stem == "00-flujograma"
    probe = source if is_flow else SOURCE / ".medir.html"
    if not is_flow:
        measurement = """
<script>
document.body.dataset.measure = [document.querySelector('.main-shell').scrollWidth,
 Math.max(document.querySelector('.main-shell').scrollHeight,
          document.querySelector('.sidebar').scrollHeight + 20,
          (document.querySelector('.modal')?.offsetHeight || 0) + 100)].join('x');
</script>
"""
        probe.write_text(source.read_text(encoding="utf-8").replace("</body>", measurement + "</body>"), encoding="utf-8")
    try:
        dom = chrome(probe, 1600, 650, "--dump-dom")
    finally:
        if not is_flow:
            probe.unlink(missing_ok=True)
    match = re.search(rb'data-measure="(\d+)x(\d+)"', dom)
    if not match:
        raise RuntimeError(f"No se pudo medir {source.name}")
    measured_width, measured_height = map(int, match.groups())
    width = max(1600, measured_width + 24) if is_flow else 1600
    height = measured_height + 24
    target = DOC / f"{source.stem}.png"
    chrome(source, width, height, f"--screenshot={target}")
    with target.open("rb") as png:
        header = png.read(24)
    assert header.startswith(b"\x89PNG\r\n\x1a\n")
    assert struct.unpack(">II", header[16:24]) == (width, height)
    print(f"{target.name}\t{width}×{height}\t{target.stat().st_size}", flush=True)


def main():
    diagram = (SOURCE / "00-flujograma.mmd").read_text(encoding="utf-8").rstrip()
    path = DOC / "usuarios-permisos.md"
    document = path.read_bytes()
    newline = b"\r\n" if b"\r\n" in document else b"\n"
    start = document.index(b"## Flujograma" + newline) + len(b"## Flujograma" + newline)
    end = document.index(b"## Maquetas" + newline, start)
    section = f"\n```mermaid\n{diagram}\n```\n\n".encode().replace(b"\n", newline)
    if document[start:end] != section:
        path.write_bytes(document[:start] + section + document[end:])
    (SOURCE / "00-flujograma.html").write_text(flow_html(diagram), encoding="utf-8")
    for source in sorted(SOURCE.glob("[0-9][0-9]-*.html")):
        capture(source)


if __name__ == "__main__":
    try:
        main()
    except subprocess.CalledProcessError as error:
        print(error.stderr.decode(errors="replace"))
        raise
