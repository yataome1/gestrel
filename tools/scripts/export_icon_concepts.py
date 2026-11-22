"""Exports the 10 icon concepts (desktop / config file / tray) as SVG files into assets/icon-concepts/."""
import os

C = [
("01-dive", "俯冲",
 '<circle cx="32" cy="32" r="30" fill="#1E88C8"/><polyline points="16,20 28,40 39,29 49,46" fill="none" stroke="#fff" stroke-width="5.5" stroke-linecap="round" stroke-linejoin="round"/>',
 '<circle cx="8" cy="8" r="7.5" fill="#1E88C8"/><polyline points="4,5 7,10 10,7 12.5,11.5" fill="none" stroke="#fff" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"/>'),
("02-origami", "折纸隼",
 '<rect x="2" y="2" width="60" height="60" rx="14" fill="#FBEFE6"/><polygon points="12,40 32,14 34,36" fill="#D85A30"/><polygon points="32,14 52,30 34,36" fill="#993C1D"/><polygon points="12,40 34,36 26,52" fill="#F0997B"/><polygon points="34,36 52,30 44,48" fill="#712B13"/><circle cx="38" cy="25" r="2.4" fill="#fff"/>',
 '<polygon points="2,11 8,2 9,9" fill="#D85A30"/><polygon points="8,2 14,7 9,9" fill="#993C1D"/><polygon points="2,11 9,9 7,14" fill="#F0997B"/><polygon points="9,9 14,7 12,13" fill="#712B13"/>'),
("03-monoline-g", "单线 G",
 '<rect x="3" y="3" width="58" height="58" rx="14" fill="#fff" stroke="#D3D1C7"/><path d="M46 22 A16 16 0 1 0 48 36 L34 36" fill="none" stroke="#2C2C2A" stroke-width="5" stroke-linecap="round"/><circle cx="46" cy="22" r="4.5" fill="#E24B4A"/>',
 '<path d="M12 4.5 A6 6 0 1 0 13 9.5 L8.5 9.5" fill="none" stroke="CUR" stroke-width="2" stroke-linecap="round"/><circle cx="12" cy="4.5" r="1.8" fill="#E24B4A"/>'),
("04-trail", "残影轨迹",
 '<rect x="2" y="2" width="60" height="60" rx="16" fill="#26215C"/><circle cx="14" cy="46" r="3" fill="#7F77DD" opacity=".45"/><circle cx="21" cy="38" r="4" fill="#7F77DD" opacity=".65"/><circle cx="30" cy="31" r="5" fill="#AFA9EC" opacity=".85"/><circle cx="41" cy="26" r="6" fill="#5DCAA5"/><circle cx="50" cy="16" r="4" fill="#9FE1CB"/>',
 '<rect x=".5" y=".5" width="15" height="15" rx="4" fill="#26215C"/><circle cx="4" cy="12" r="1.3" fill="#7F77DD"/><circle cx="7.5" cy="8.5" r="1.8" fill="#AFA9EC"/><circle cx="11.5" cy="5" r="2.4" fill="#5DCAA5"/>'),
("05-mouse", "鼠标右键",
 '<rect x="18" y="8" width="28" height="44" rx="14" fill="#FAEEDA" stroke="#633806" stroke-width="3"/><path d="M32 8 V26" stroke="#633806" stroke-width="3"/><path d="M32 9.5 A12.5 12.5 0 0 1 44.5 22 V26 H32 Z" fill="#EF9F27"/><path d="M48 46 q10 -6 6 -18" fill="none" stroke="#BA7517" stroke-width="3" stroke-linecap="round"/><polygon points="50,25 58,27 53,33" fill="#BA7517"/>',
 '<rect x="3" y="1.5" width="8" height="13" rx="4" fill="none" stroke="CUR" stroke-width="1.4"/><path d="M7 2 A3.6 3.6 0 0 1 10.3 5.5 V7 H7 Z" fill="#EF9F27"/><path d="M13 12 q2.5 -2 1.5 -6" fill="none" stroke="#EF9F27" stroke-width="1.3" stroke-linecap="round"/>'),
("06-rune", "符文",
 '<rect x="4" y="4" width="56" height="56" rx="6" fill="#2F3640"/><rect x="9" y="9" width="46" height="46" rx="3" fill="none" stroke="#D4A84B" stroke-width="1.2" opacity=".5"/><polyline points="24,16 24,48" stroke="#D4A84B" stroke-width="4.5" fill="none"/><polyline points="24,22 40,32 24,42" stroke="#D4A84B" stroke-width="4.5" fill="none"/><line x1="40" y1="32" x2="44" y2="48" stroke="#D4A84B" stroke-width="4.5"/>',
 '<rect x=".5" y=".5" width="15" height="15" rx="2" fill="#2F3640"/><polyline points="6,3 6,13" stroke="#D4A84B" stroke-width="1.6" fill="none"/><polyline points="6,5 10.5,8 6,11" stroke="#D4A84B" stroke-width="1.6" fill="none"/>'),
("07-pixel", "像素",
 '<rect x="4" y="4" width="56" height="56" rx="4" fill="#173404"/>' + "".join(f'<rect x="{4+x*4}" y="{12+y*4}" width="4" height="4" fill="#97C459"/>' for x, y in [(3,2),(4,3),(5,4),(3,4),(3,3),(4,4),(6,5),(7,6),(8,7),(9,6),(10,5),(9,7),(10,7),(10,6)]) + '<rect x="16" y="20" width="4" height="4" fill="#EAF3DE"/>',
 '<rect x="0" y="0" width="16" height="16" rx="1" fill="#173404"/>' + "".join(f'<rect x="{x}" y="{y+2}" width="2" height="2" fill="#97C459"/>' for x, y in [(2,3),(3,4),(4,5),(5,6),(6,7),(7,6),(8,5),(9,4),(10,5),(11,6),(12,7)])),
("08-seal", "印章",
 '<rect x="6" y="6" width="52" height="52" rx="5" fill="#B8312F"/><rect x="10" y="10" width="44" height="44" rx="3" fill="none" stroke="#FCEBEB" stroke-width="1.5"/><text x="32" y="44" text-anchor="middle" font-size="32" font-family="serif" fill="#FCEBEB">隼</text>',
 '<rect x=".5" y=".5" width="15" height="15" rx="2" fill="#B8312F"/><text x="8" y="12.5" text-anchor="middle" font-size="11" font-family="serif" fill="#FCEBEB">隼</text>'),
("09-compass", "罗盘",
 '<circle cx="32" cy="32" r="27" fill="#EAF3DE" stroke="#3B6D11" stroke-width="3"/><polyline points="26,18 32,12 38,18" fill="none" stroke="#3B6D11" stroke-width="3.5" stroke-linecap="round"/><polyline points="26,46 32,52 38,46" fill="none" stroke="#639922" stroke-width="3.5" stroke-linecap="round"/><polyline points="18,26 12,32 18,38" fill="none" stroke="#639922" stroke-width="3.5" stroke-linecap="round"/><polyline points="46,26 52,32 46,38" fill="none" stroke="#639922" stroke-width="3.5" stroke-linecap="round"/><circle cx="32" cy="32" r="4" fill="#3B6D11"/>',
 '<circle cx="8" cy="8" r="7" fill="none" stroke="CUR" stroke-width="1.3"/><polyline points="6,5 8,3 10,5" fill="none" stroke="#97C459" stroke-width="1.4"/><polyline points="6,11 8,13 10,11" fill="none" stroke="CUR" stroke-width="1.2"/><circle cx="8" cy="8" r="1.4" fill="#97C459"/>'),
("10-feather", "羽毛",
 '<rect x="2" y="2" width="60" height="60" rx="30" fill="#FBEAF0"/><path d="M44 12 C26 16 18 32 20 46 C34 44 46 30 44 12 Z" fill="#ED93B1"/><path d="M44 12 L20 46" stroke="#72243E" stroke-width="2"/><path d="M20 46 q-4 6 -10 8" fill="none" stroke="#D4537E" stroke-width="2.5" stroke-dasharray="3 3" stroke-linecap="round"/>',
 '<path d="M13 1.5 C7 3 4 8 4.5 12.5 C9 12 13 8 13 1.5 Z" fill="#ED93B1"/><path d="M13 1.5 L4.5 12.5" stroke="#72243E" stroke-width=".9"/><path d="M4.5 12.5 l-3 2.5" stroke="#D4537E" stroke-width="1.2" stroke-linecap="round"/>'),
]

def svg(vb, size, inner):
    return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {vb} {vb}" width="{size}" height="{size}">{inner}</svg>\n'

def doc(mark):
    return ('<path d="M14 4 H40 L52 16 V60 H14 Z" fill="#fff" stroke="#B4B2A9" stroke-width="1.2"/>'
            '<path d="M40 4 V16 H52" fill="#F1EFE8" stroke="#B4B2A9" stroke-width="1.2"/>'
            '<text x="20" y="14" font-size="7" fill="#5F5E5A" font-family="monospace">{ }</text>'
            f'<g transform="translate(19 25) scale(.44)">{mark}</g>'
            '<rect x="14" y="50" width="24" height="9" fill="#444441"/>'
            '<text x="26" y="57" text-anchor="middle" font-size="6.5" fill="#fff" font-family="sans-serif">JSON</text>')

root = os.path.join(os.path.dirname(__file__), "..", "..", "assets", "icon-concepts")
os.makedirs(root, exist_ok=True)
cards = []
for slug, name, mark, tray in C:
    d = os.path.join(root, slug)
    os.makedirs(d, exist_ok=True)
    open(os.path.join(d, "desktop.svg"), "w").write(svg(64, 256, mark))
    open(os.path.join(d, "config-file.svg"), "w").write(svg(64, 256, doc(mark)))
    open(os.path.join(d, "tray-dark-taskbar.svg"), "w").write(svg(16, 64, tray.replace("CUR", "#ffffff")))
    open(os.path.join(d, "tray-light-taskbar.svg"), "w").write(svg(16, 64, tray.replace("CUR", "#202020")))
    t = lambda cur, s: svg(16, s, tray.replace("CUR", cur))
    cards.append(f'''<section><h2>{slug[:2]} {name}</h2><div class="row">
<figure>{svg(64, 128, mark)}<figcaption>桌面</figcaption></figure>
<figure>{svg(64, 128, doc(mark))}<figcaption>配置文件</figcaption></figure>
<figure><div class="bar dark">{t("#ffffff",16)}{t("#ffffff",32)}</div><div class="bar light">{t("#202020",16)}{t("#202020",32)}</div><figcaption>托盘 16 / 32 px</figcaption></figure>
</div></section>''')

open(os.path.join(root, "index.html"), "w").write('''<!doctype html><html lang="zh-CN"><meta charset="utf-8"><title>Gestrel 图标方案</title>
<style>body{font-family:system-ui,"Microsoft YaHei",sans-serif;margin:24px;background:#fafafa;color:#222}
main{display:grid;grid-template-columns:repeat(auto-fit,minmax(460px,1fr));gap:16px}
section{background:#fff;border:1px solid #ddd;border-radius:12px;padding:12px 16px}h2{font-size:16px;font-weight:500;margin:0 0 8px}
.row{display:flex;gap:20px;align-items:flex-end}figure{margin:0;text-align:center}figcaption{font-size:12px;color:#777}
.bar{display:flex;gap:10px;align-items:center;padding:6px 10px;border-radius:6px;margin-bottom:6px}.dark{background:#202020}.light{background:#eee}</style>
<h1 style="font-size:20px;font-weight:500">Gestrel 图标方案（10 套）</h1><main>''' + "".join(cards) + "</main></html>\n")
print(f"wrote {len(C)} concepts to {os.path.normpath(root)}")
