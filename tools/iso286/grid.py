"""
Pull one ISO 286-1 table out of pdftotext -bbox-layout output.

Columns are matched on the x-centre of the header label, rows on the y-centre of
the size-range cell. A merged cell sits at the mean y of the rows it spans, so
its span is recovered and reported rather than guessed: every emitted value says
which rows it came from, and anything that cannot be placed is listed, not dropped.
"""
import sys, json, re, xml.etree.ElementTree as ET
sys.stdout.reconfigure(encoding='utf-8', errors='replace')

NS = '{http://www.w3.org/1999/xhtml}'
NUM = re.compile(r'^[+-]?[0-9]+(?:,[0-9]+)?(?:\+Δ)?$')


def cx(w): return (w['x0'] + w['x1']) / 2
def cy(w): return (w['y0'] + w['y1']) / 2


def words(path):
    out = []
    for w in ET.parse(path).getroot().iter(NS + 'word'):
        t = (w.text or '').strip().replace('−', '-').replace('–', '-')
        if t:
            out.append(dict(x0=float(w.get('xMin')), x1=float(w.get('xMax')),
                            y0=float(w.get('yMin')), y1=float(w.get('yMax')), t=t))
    return out


def join_thousands(ws):
    """'-1' + '050' written as two words is one number (-1050)."""
    ws = [dict(w) for w in ws]
    used = set()
    for i, p in enumerate(ws):
        if not re.fullmatch(r'[+-]?[0-9]{1,2}', p['t']):
            continue
        for j, w in enumerate(ws):
            if j == i or j in used or not re.fullmatch(r'[0-9]{3}', w['t']):
                continue
            if abs(cy(p) - cy(w)) < 2.5 and 0 <= w['x0'] - p['x1'] < 4:
                p['t'] += w['t']; p['x1'] = w['x1']; used.add(j)
                break
    return [w for j, w in enumerate(ws) if j not in used]




def transpose(ws, H=1000.0):
    """Undo a table printed rotated 90 degrees: reading order runs up the page."""
    return [dict(x0=H - w['y1'], x1=H - w['y0'], y0=w['x0'], y1=w['x1'], t=w['t']) for w in ws]


def merge_delta(ws):
    """'-1' '+' 'Δ' printed as three words is one formula cell, -1+Δ."""
    ws = [dict(w) for w in ws]
    gone = set()
    for i, w in enumerate(ws):
        if i in gone or not re.fullmatch(r'[+-]?[0-9]+', w['t']):
            continue
        line = sorted((j for j, v in enumerate(ws) if j != i and j not in gone
                       and abs(cy(v) - cy(w)) < 4 and 0 <= v['x0'] - w['x1'] < 14),
                      key=lambda j: ws[j]['x0'])
        if len(line) >= 2 and ws[line[0]]['t'] == '+' and ws[line[1]]['t'] in ('∆', 'Δ'):
            w['t'] += '+Δ'
            w['x1'] = ws[line[1]]['x1']
            gone.update(line[:2])
    return [w for j, w in enumerate(ws) if j not in gone]


def main():
    spec = json.load(open(sys.argv[1], encoding='utf-8'))
    ws = words(spec['xml'])
    if spec.get('transpose'):
        ws = transpose(ws)
    ws = merge_delta(join_thousands(ws))

    # --- columns: the header labels, taken from the band the spec names -------
    band = spec['header_y']
    hx = spec.get('header_x', [-1e9, 1e9])
    heads = [w for w in ws if band[0] <= cy(w) <= band[1] and w['t'] in spec['columns']
             and hx[0] <= cx(w) <= hx[1]]
    seen, cols = set(), []
    for w in sorted(heads, key=cx):
        if w['t'] in seen:
            continue
        seen.add(w['t'])
        cols.append((w['t'], cx(w)))
    missing = [c for c in spec['columns'] if c not in seen]
    # sub-columns the header prints only once (j by grade band, k by grade band)
    for name, x in spec.get('columns_x', {}).items():
        cols.append((name, float(x)))
    cols.sort(key=lambda c: c[1])

    # --- rows: the size ranges, located by their "Above" cell ----------------
    rows = []
    for lo, hi in spec['ranges']:
        hits = [w for w in ws if w['t'] == str(hi).replace(' ', '')
                and spec['size_x'][0] <= cx(w) <= spec['size_x'][1]
                and cy(w) > band[1]
                and (not spec.get('value_y_max') or cy(w) <= spec['value_y_max'])]
        if lo:  # every range but the first also prints its lower bound, to its left
            hits = [w for w in hits
                    if any(abs(cy(v) - cy(w)) < 3 and v['x1'] <= w['x0'] + 1
                           and v['t'] == str(lo).replace(' ', '') for v in ws)]
        if not lo:
            # the first range's lower bound is a dash, so its "up to" cell can also be
            # read as the next range's "above" cell; the first range is the topmost.
            hits = sorted(hits, key=cy)[:1]
        if len(hits) != 1:
            print(f"ROW {lo}-{hi}: {len(hits)} candidates")
        if hits:
            rows.append(dict(lo=lo, hi=hi, y=cy(hits[0]) + spec.get('row_offset', 0.0)))
    rows.sort(key=lambda r: r['y'])
    main = spec.get('main') or [[r['lo'], r['hi']] for r in rows]
    groups = []
    for lo, hi in main:
        idx = [k for k, r in enumerate(rows)
               if (r['lo'] or 0) >= (lo or 0) and r['hi'] <= hi]
        if idx:
            groups.append((idx[0], idx[-1]))

    # --- values --------------------------------------------------------------
    vmin = spec['value_x_min']
    grid, orphans, spans = {}, [], []
    for w in ws:
        if not NUM.match(w['t']) or cx(w) < vmin or cy(w) <= band[1]:
            continue
        if spec.get('value_y_max') and cy(w) > spec['value_y_max']:
            continue
        col = min(cols, key=lambda c: abs(c[1] - cx(w)))
        if abs(col[1] - cx(w)) > spec.get('col_tol', 9):
            orphans.append((w['t'], round(cx(w), 1), round(cy(w), 1), 'no column'))
            continue
        # which run of consecutive rows is this cell centred on?
        rtol = spec.get('row_tol', 4)
        best = None
        for i, r in enumerate(rows):
            d = abs(r['y'] - cy(w))
            if d <= rtol and (best is None or d < best[0]):
                best = (d, i, i)
        if best is None:
            for mi, mj in groups:
                if mj > mi:
                    mid = sum(r['y'] for r in rows[mi:mj + 1]) / (mj - mi + 1)
                    d = abs(mid - cy(w))
                    if d <= rtol and (best is None or d < best[0]):
                        best = (d, mi, mj)
        if best is None:
            orphans.append((w['t'], round(cx(w), 1), round(cy(w), 1), 'no row'))
            continue
        _, i, j = best
        if j > i:
            spans.append((col[0], rows[i]['lo'], rows[j]['hi'], w['t']))
        for r in rows[i:j + 1]:
            key = (r['lo'], r['hi'])
            if key in grid and col[0] in grid[key] and grid[key][col[0]] != w['t']:
                orphans.append((w['t'], round(cx(w), 1), round(cy(w), 1),
                                f"clash {col[0]} {key} had {grid[key][col[0]]}"))
            grid.setdefault(key, {})[col[0]] = w['t']

    fills = []
    for mi, mj in groups:
        if mj - mi != 2:
            continue
        mid = (rows[mi + 1]['lo'], rows[mi + 1]['hi'])
        for name, _ in cols:
            v = grid.get(mid, {}).get(name)
            outer = [(rows[k]['lo'], rows[k]['hi']) for k in (mi, mj)]
            if v is not None and all(name not in grid.get(o, {}) for o in outer):
                for o in outer:
                    grid.setdefault(o, {})[name] = v
                fills.append(f"{name} {rows[mi]['lo']}-{rows[mj]['hi']}={v}")
    # Some columns set a merged cell's text against the first row of its group
    # instead of centring it (Table 3, P above 250 mm). Only for columns the spec
    # names, and only when the rest of the group is empty.
    for mi, mj in groups:
        if mj == mi:
            continue
        first = (rows[mi]['lo'], rows[mi]['hi'])
        for name in spec.get('first_row_fill', []):
            v = grid.get(first, {}).get(name)
            rest = [(rows[k]['lo'], rows[k]['hi']) for k in range(mi + 1, mj + 1)]
            if v is not None and all(name not in grid.get(o, {}) for o in rest):
                for o in rest:
                    grid.setdefault(o, {})[name] = v
                fills.append(f"[first-row] {name} {rows[mi]['lo']}-{rows[mj]['hi']}={v}")
    print(f"three-row fills ({len(fills)}): " + "; ".join(fills))
    print(f"columns  ({len(cols)}): " + " ".join(f"{n}@{x:.0f}" for n, x in cols))
    if missing:
        print(f"MISSING COLUMNS: {missing}")
    print(f"rows     ({len(rows)}): {rows[0]['lo']}-{rows[0]['hi']} .. {rows[-1]['lo']}-{rows[-1]['hi']}")
    found = [f"{lo}-{hi}" for lo, hi in spec['ranges'] if not any(r['lo'] == lo and r['hi'] == hi for r in rows)]
    if found:
        print(f"MISSING ROWS: {found}")
    print(f"merged cells ({len(spans)}): " + "; ".join(f"{c} {a}-{b}={v}" for c, a, b, v in spans[:40]))
    if orphans:
        print(f"ORPHANS ({len(orphans)}): {orphans[:30]}")
    print()
    print("range\t" + "\t".join(n for n, _ in cols))
    for lo, hi in spec['ranges']:
        cells = grid.get((lo, hi), {})
        print(f"{lo}-{hi}\t" + "\t".join(cells.get(n, '') for n, _ in cols))
    json.dump({f"{lo}-{hi}": grid.get((lo, hi), {}) for lo, hi in spec['ranges']},
              open(spec['out'], 'w', encoding='utf-8'), indent=0, ensure_ascii=False)


main()
