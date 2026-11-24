"""Merge the extracted ISO 286-1 tables, cross-check them, and write one data file."""
import json, sys, re
sys.stdout.reconfigure(encoding='utf-8')

def load(n): return json.load(open(f"table{n}.json", encoding='utf-8'))

def num(t):
    if t is None or t == '': return None
    t = t.replace('+Δ', '')
    return float(t.replace(',', '.'))

def delta(t): return t is not None and t.endswith('+Δ')

FD = [k for k in load(4)]             # 41 intermediate ranges, "None-3" .. "2800-3150"
IT = [k for k in load(1)]             # 21 main ranges
def hi(k): return float(k.split('-')[1])
def lo(k): a = k.split('-')[0]; return 0.0 if a == 'None' else float(a)

t1, t2, t4, t5 = load(1), load(2), load(4), load(5)
t3 = {**load('3a'), **load('3b')}
for k in FD: t3.setdefault(k, {})
# M above 500 is one cell across both grade bands
for k in FD:
    if 'M_all' in t2[k]:
        for c in ('M_le8', 'M_gt8'):
            assert c not in t2[k], (k, c)
            t2[k][c] = t2[k]['M_all']
        del t2[k]['M_all']

fails = []
def check(cond, msg):
    if not cond: fails.append(msg)

# ---- 1. IT, against the values Iso286.cs already carries (IT5..IT11, 1..500) ----
old_it = {5:[4,5,6,8,9,11,13,15,18,20,23,25,27],6:[6,8,9,11,13,16,19,22,25,29,32,36,40],
 7:[10,12,15,18,21,25,30,35,40,46,52,57,63],8:[14,18,22,27,33,39,46,54,63,72,81,89,97],
 9:[25,30,36,43,52,62,74,87,100,115,130,140,155],10:[40,48,58,70,84,100,120,140,160,185,210,230,250],
 11:[60,75,90,110,130,160,190,220,250,290,320,360,400]}
n_old = 0
for g, vals in old_it.items():
    for i, v in enumerate(vals):
        check(num(t1[IT[i]][f"IT{g}"]) == v, f"IT{g} {IT[i]}: new {t1[IT[i]][f'IT{g}']} old {v}"); n_old += 1
# IT12..IT18 are printed in mm
it = {}
for k in IT:
    row = {}
    for g in ["01","0"] + [str(n) for n in range(1,19)]:
        v = num(t1[k].get(f"IT{g}"))
        if v is not None and g not in ("01","0") and int(g) >= 12: v = round(v * 1000, 3)
        row[g] = v
    it[k] = row
# IT must grow with grade, in every range
for k in IT:
    vs = [it[k][g] for g in ["01","0"]+[str(n) for n in range(1,19)] if it[k][g] is not None]
    check(all(a < b for a, b in zip(vs, vs[1:])), f"IT not increasing in {k}: {vs}")
# and with size, in every grade
for g in ["01","0"]+[str(n) for n in range(1,19)]:
    vs = [it[k][g] for k in IT if it[k][g] is not None]
    check(all(a <= b for a, b in zip(vs, vs[1:])), f"IT{g} not non-decreasing with size")

# ---- 2. shafts n..u against Iso286.cs (1..500) ----
old_ei = {'n':[4,8,10,12,12,15,15,17,17,20,20,23,23,27,27,27,31,31,31,34,34,37,37,40,40],
 'p':[6,12,15,18,18,22,22,26,26,32,32,37,37,43,43,43,50,50,50,56,56,62,62,68,68],
 'r':[10,15,19,23,23,28,28,34,34,41,43,51,54,63,65,68,77,80,84,94,98,108,114,126,132],
 's':[14,19,23,28,28,35,35,43,43,53,59,71,79,92,100,108,122,130,140,158,170,190,208,232,252],
 't':[None]*6+[41,48,54,66,75,91,104,122,134,146,166,180,196,218,240,268,294,330,360],
 'u':[18,23,28,33,33,41,48,60,70,87,102,124,144,170,190,210,236,258,284,315,350,390,435,490,540]}
for L, vals in old_ei.items():
    for i, v in enumerate(vals):
        check(num(t5[FD[i]].get(L)) == v, f"{L} {FD[i]}: new {t5[FD[i]].get(L)} old {v}"); n_old += 1

# ---- 3. the mirror rule, hole against shaft ----
mirror = 0
for k in FD:
    for H, s in zip("A B C CD D E EF F FG G H".split(), "a b c cd d e ef f fg g h".split()):
        a, b = num(t2[k].get(H)), num(t4[k].get(s))
        check((a is None) == (b is None) and (a is None or a == -b), f"{H} {k}: {a} vs -{s} {b}"); mirror += 1
    for H in "P R S T U V X Y Z ZA ZB ZC".split():
        a, b = num(t3[k].get(H)), num(t5[k].get(H.lower()))
        check((a is None) == (b is None) and (a is None or a == -b), f"{H} {k}: {a} vs -{H.lower()} {b}"); mirror += 1
    # K, M, N: the base of the formula cell is the mirror of k (IT4..7), m, n
    for H, col, s in (("K", 'K_le8', 'k4_7'), ("M", 'M_le8', 'm'), ("N", 'N_le8', 'n')):
        src = t2 if H != "N" else t3
        a, b = num(src[k].get(col)), num(t5[k].get(s))
        check(a is not None and b is not None and a == -b, f"{H}<=IT8 {k}: {src[k].get(col)} vs -{s} {b}"); mirror += 1
    a, b = num(t2[k].get('M_gt8')), num(t5[k].get('m'))
    check(a is not None and a == -b, f"M>IT8 {k}: {a} vs -m {b}"); mirror += 1

# ---- 4. delta is printed exactly where 4.3.2.5 says: K, M, N up to IT8, above 3 up to 500 ----
for k in FD:
    inside = lo(k) >= 3 and hi(k) <= 500
    for src, col in ((t2,'K_le8'), (t2,'M_le8'), (t3,'N_le8')):
        check(delta(src[k].get(col)) == inside, f"delta flag {col} {k}: {src[k].get(col)}")
    for src in (t2, t3, t4, t5):
        for c, v in src[k].items():
            if c not in ('K_le8','M_le8','N_le8'):
                check(not delta(v), f"unexpected delta {c} {k}")

# Δ table: per main range up to 500, grades 3..8, rising with grade
dl = {}
for k in FD:
    if hi(k) > 500: continue
    row = {g: num(t3[k].get(f"IT{g}")) for g in range(3, 9)}
    check(all(v is not None for v in row.values()), f"delta missing in {k}: {row}")
    dl[k] = row

print(f"old values reproduced: {n_old - sum(1 for f in fails if ' old ' in f)}/{n_old}")
print(f"mirror checks: {mirror}")
print(f"FAILURES: {len(fails)}")
for f in fails: print("  ", f)

# The one known disagreement (see Iso286.cs). Anything else, or its absence, stops here.
EXPECTED = {"EF 18-24: 28.0 vs -ef -25.0", "EF 24-30: 28.0 vs -ef -25.0"}
if set(fails) != EXPECTED:
    sys.exit("unexpected cross-check result - nothing written")

out = dict(it_ranges=[[lo(k), hi(k)] for k in IT], fd_ranges=[[lo(k), hi(k)] for k in FD],
           it=it, shaft={**{k: t4[k] for k in FD}}, shaft2={k: t5[k] for k in FD},
           hole={k: t2[k] for k in FD}, hole2={k: {c: v for c, v in t3[k].items() if not c.startswith('IT')} for k in FD},
           delta=dl)
json.dump(out, open("iso286-data.json", "w", encoding='utf-8'), ensure_ascii=False, indent=0)
