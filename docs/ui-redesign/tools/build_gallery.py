#!/usr/bin/env python3
"""Build a single self-contained gallery HTML from mockups/d*/NN_*.png (images inlined as base64)."""
import base64, pathlib, re, sys, html
root = pathlib.Path(__file__).resolve().parent.parent / "mockups"
out = pathlib.Path(sys.argv[1] if len(sys.argv) > 1 else "gallery.html")
DIRS = [("d1-pixel-chronicle","1 · Пиксельная летопись"),("d2-dark-glass","2 · Тёмное стекло и золото"),
        ("d3-stone-iron","3 · Камень и железо"),("d4-commander-tablet","4 · Планшет полководца")]
shots = {}
for d, _ in DIRS:
    for p in sorted((root/d).glob("*.png")):
        m = re.match(r"(\d\d)", p.name)
        if m: shots.setdefault(m.group(1), {}).setdefault(d, []).append(p)
if not shots: sys.exit("no PNGs found")
def b64(p): return "data:image/png;base64," + base64.b64encode(p.read_bytes()).decode()
parts = ["""<!doctype html><html lang="ru"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Макеты интерфейсов</title><style>
body{margin:0;background:#15130f;color:#eee;font:16px system-ui,sans-serif}
header{position:sticky;top:0;background:#15130fee;padding:12px 20px;z-index:5;display:flex;gap:16px;flex-wrap:wrap;align-items:center}
h1{font-size:18px;margin:0 12px 0 0}label{cursor:pointer}
section{padding:20px}h2{margin:0 0 12px;font-size:20px}
.row{display:grid;grid-template-columns:repeat(auto-fit,minmax(520px,1fr));gap:16px}
figure{margin:0;background:#222;padding:8px;border-radius:6px}figcaption{padding:6px 2px;font-size:14px;opacity:.85}
img{width:100%;display:block;cursor:zoom-in}
#z{position:fixed;inset:0;background:#000d;display:none;place-items:center;z-index:9}#z img{max-width:96vw;max-height:96vh;width:auto;cursor:zoom-out}
</style><header><h1>Макеты: выберите по каждому экрану</h1>"""]
for d, n in DIRS:
    parts.append(f'<label><input type="checkbox" checked data-d="{d}"> {n}</label>')
parts.append("</header>")
for k in sorted(shots):
    parts.append(f'<section><h2>Экран {k}</h2><div class="row">')
    for d, n in DIRS:
        for p in shots[k].get(d, []):
            parts.append(f'<figure data-d="{d}"><img src="{b64(p)}" alt="{html.escape(p.name)}"><figcaption>{n} · {html.escape(p.stem)}</figcaption></figure>')
    parts.append("</div></section>")
parts.append("""<div id="z"><img></div><script>
const z=document.getElementById('z'),zi=z.querySelector('img');
document.addEventListener('click',e=>{if(e.target.matches('figure img')){zi.src=e.target.src;z.style.display='grid'}else if(z.contains(e.target))z.style.display='none'});
document.querySelectorAll('header input').forEach(c=>c.onchange=()=>document.querySelectorAll('figure[data-d="'+c.dataset.d+'"]').forEach(f=>f.style.display=c.checked?'':'none'));
</script></html>""")
out.write_text("".join(parts), encoding="utf-8")
print("gallery:", out, out.stat().st_size//1024, "KB")
