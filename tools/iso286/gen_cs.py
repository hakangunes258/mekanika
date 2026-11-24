"""Emit the C# data block for Services/Iso286.cs from the verified extraction."""
import json, sys
sys.stdout.reconfigure(encoding='utf-8')
d = json.load(open("iso286-data.json", encoding='utf-8'))

def num(t):
    if t in (None, ''): return None
    return float(t.replace('+Δ', '').replace(',', '.'))

def fmt(v):
    if v is None: return "N"
    return str(int(v)) if v == int(v) else f"{v:g}"

FD = list(d["shaft"].keys())
assert len(FD) == 41
MAIN = list(d["it"].keys())
assert len(MAIN) == 21

# The one value the two tables disagree on: shaft ef above 18 up to 30 mm prints -25,
# the hole table prints EF +28, and sqrt(e*f) = sqrt(40*20) = 28.3. See the comment in Iso286.cs.
for k in ("18-24", "24-30"):
    assert d["shaft"][k]["ef"] == "-25", d["shaft"][k]["ef"]
    d["shaft"][k]["ef"] = "-28"

def row(name, vals, width=6):
    cells = ", ".join(f"{fmt(v):>{width}}" for v in vals)
    return f'        ["{name}"] = new double[] {{ {cells} }},'

out = []
out.append("    // ---- Table 1: standard tolerance values, in micrometres ------------------------")
out.append("    // Rows IT01, IT0, IT1 .. IT18; columns against MainRanges. IT12..IT18 are printed")
out.append("    // in millimetres in the standard and are held here in micrometres like the rest.")
out.append("    private static readonly Dictionary<string, double[]> ItTable = new()")
out.append("    {")
for g in ["01", "0"] + [str(n) for n in range(1, 19)]:
    out.append(row("IT" + g, [d["it"][k][g] for k in MAIN], 5))
out.append("    };")
out.append("")

def table(var, title, cols, *srcs):
    out.append(f"    // ---- {title} ----")
    out.append(f"    private static readonly Dictionary<string, double[]> {var} = new()")
    out.append("    {")
    for c in cols:
        vals = []
        for k in FD:
            v = None
            for s in srcs:
                if c in d[s][k]:
                    v = num(d[s][k][c]); break
            vals.append(v)
        out.append(row(c, vals, 5))
    out.append("    };")
    out.append("")

table("ShaftDeviation", "Tables 4 and 5: shaft fundamental deviations, in micrometres (es for a..h, ei for j..zc)",
      "a b c cd d e ef f fg g h j5_6 j7 j8 k4_7 k_other m n p r s t u v x y z za zb zc".split(), "shaft", "shaft2")
table("HoleDeviation", "Tables 2 and 3: hole fundamental deviations, in micrometres (EI for A..H, ES for J..ZC)",
      "A B C CD D E EF F FG G H J6 J7 J8 K_le8 K_gt8 M_le8 M_gt8 N_le8 N_gt8 P R S T U V X Y Z ZA ZB ZC".split(), "hole", "hole2")

out.append("    // ---- Table 3, right-hand columns: the delta values, in micrometres -------------")
out.append("    // Rows IT3 .. IT8; columns against the first 13 MainRanges (up to 500 mm).")
out.append("    private static readonly double[][] DeltaTable =")
out.append("    {")
dk = [k for k in FD if float(k.split('-')[1]) <= 500]
main500 = MAIN[:13]
for g in range(3, 9):
    vals = []
    for m in main500:
        hi = float(m.split('-')[1])
        # every intermediate range of a main range carries the same delta
        cands = {d["delta"][k][str(g)] if str(g) in d["delta"][k] else d["delta"][k][g] for k in dk
                 if float(k.split('-')[1]) <= hi and float(k.split('-')[1]) > (0 if m.startswith('None') else float(m.split('-')[0]))}
        assert len(cands) == 1, (g, m, cands)
        vals.append(cands.pop())
    out.append(f"        /* IT{g} */ new double[] {{ " + ", ".join(f"{fmt(v):>4}" for v in vals) + " },")
out.append("    };")
open("iso286-data.cs.txt", "w", encoding='utf-8', newline='\n').write("\n".join(out) + "\n")
print("\n".join(out[:8])); print("..."); print("\n".join(out[-9:]))
print(f"\n{len(out)} lines")
