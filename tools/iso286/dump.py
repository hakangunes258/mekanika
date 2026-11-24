import sys, xml.etree.ElementTree as ET
sys.stdout.reconfigure(encoding='utf-8', errors='replace')
NS = '{http://www.w3.org/1999/xhtml}'
path = sys.argv[1]
tol = float(sys.argv[2]) if len(sys.argv) > 2 else 3.0
root = ET.parse(path).getroot()
words = []
for w in root.iter(NS + 'word'):
    words.append((float(w.get('yMin')), float(w.get('yMax')),
                  float(w.get('xMin')), float(w.get('xMax')), (w.text or '').strip()))
words.sort(key=lambda t: ((t[0] + t[1]) / 2, t[2]))
rows = []
for y0, y1, x0, x1, txt in words:
    ym = (y0 + y1) / 2
    if rows and abs(rows[-1][0] - ym) <= tol:
        rows[-1][1].append((x0, x1, txt))
        rows[-1][0] = (rows[-1][0] * (len(rows[-1][1]) - 1) + ym) / len(rows[-1][1])
    else:
        rows.append([ym, [(x0, x1, txt)]])
for ym, cells in rows:
    cells.sort()
    print(f"y={ym:7.1f} | " + "  ".join(f"{x0:6.1f}:{t}" for x0, x1, t in cells))
