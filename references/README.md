# Reference standards

Drop the PDFs or scans a module needs into a folder named after its URL key,
e.g. `references/key-connection/`.

**Nothing in here is ever committed.** `.gitignore` carries
`references/*` with `!references/README.md`, so only this file is tracked.
The repository is public and publishes to GitHub Pages; licensed copies of
standards must not reach it. (The ISO 6336 PDF used earlier carries a
Beuth/SNV licensee watermark, which is exactly why this rule exists.)

Reproducing a standard's *tables* is a separate legal question from citing it
or using its method. The site already embeds several — see the note on quoting
standards in CLAUDE.md — and that exposure is worth a lawyer's opinion before
adding to it.

---

## What each module is waiting for

After the Nov 2026 review, these are the findings that could not be fixed
without the source. Everything else in the review has been done.

### key-connection — DIN 6885-1, DIN 6892
- DIN 6885-1 Table 1 above 130 mm shaft diameter (36×20, 40×22, 45×25,
  50×28, 56×32 …) to extend `StandardKeys`.
- DIN 6885-1 standard length series (… 28, 32, 36, 40, 45, 50, 56 …) to
  replace the 5 mm rounding of `RequiredKeyLength`.
- DIN 6892's permissible pressure method: the support factor f_S, the
  hardness factor f_H, the equivalent torque, and how it treats cast iron
  (which has no yield point, so the 0,9·R_e stand-in is doubly wrong there).
  **`ModuleMetadataService` advertises DIN 6892 with `IsVerified = true`
  while the engine does not implement it — decide the flag and the public
  description together when this arrives.**

### compression-spring, extension-spring, torsion-spring — EN 10270
- R_m as a function of wire diameter for each class (SH, DH, VDC, VDSiCr,
  1.4310 …). All three modules currently use one value per class, so a thick
  wire is credited with more strength than the standard allows and a thin one
  with less.
- EN 13906-2's permissible initial tension band for extension springs: the
  current 0,05–0,20·R_m is a flat band where the standard reads it off a curve
  against the spring index and the winding method.

### disc-spring — DIN 2092, DIN 2093
DIN 2093:2006-03 is here and was used in December 2026: static limit on σ_OM, fatigue lines,
smallest preload, and the table values as a check. `IsVerified = false` still. Missing:

- **DIN 2092**, the calculation itself. The formulas agree with every disc in the DIN 2093 tables,
  but the standard has not been read.
- **The DIN 2093 dimension tables** (series A, B, C, De 8–250). Not embedded on
  purpose — see the note on quoting standards in CLAUDE.md, and note that wrong
  dimensional data here would feed every number downstream. The series shown on the
  page is a resemblance test on h₀/t, which is derived rather than reproduced.

Also worth a reference run when one is available: a manufacturer catalogue row
(Schnorr, Mubea, Christian Bauer) diffed the way the three KISSsoft gear reports
were — F at 0,25/0,50/0,75 h₀ and the four corner stresses are all published.

### spline — DIN 5480-1, DIN 5466-1, ISO 14
- To hand: AGMA 945-A18, ISO 4156-1:2021, ANSI B92.1-1996, DIN 5480-16:1986, a handbook chapter, papers.
- Missing: DIN 5480-1 in force, DIN 5466-1 (load along the teeth), ISO 14.

### gear-train — a reference report
- No report for a train with an idler has been compared.

### planetary-gear — a reference report

For a whole planetary gear: load sharing, K_V and the safety of all three gears. The load sharing factor comes from
Arnaudov and Karaivanov, *Planetary Gear Trains*, which is here. ISO 6336-1:2019 may treat planetary gears more fully.

### buckling — nothing needed

Formulas from Shigley and NASA SP-8007. EN 1993-1-1 only if a check for building structures is ever wanted.

### bolt-circle — VDI 2230 Part 2
- Part 1:2003 was used. Part 2 covers joints with many bolts and flanges that bend.

### ball-bearing — ISO 281, catalogues
- ISO 281 Table 3 for the 15° angular contact series: e and Y as functions of
  i·Fa/C0. The single catalogue pair is used over the whole range today and
  the results say so.
- Current manufacturer values for the 68xx/69xx series. 6305, 6807 and 6809
  disagree with NSK, and 6806/6807 and 6808/6809 share identical C0 values,
  which looks like a copy-paste.

### roller-bearing — catalogues
- NU314's C0 (220 kN here, 168 in NSK), and the pairs that share one C across
  different sizes: NU315/NU316, NU318E/NU319E, NU252/NU256, and
  H-E32213/H-E32214 which share both C and C0.
- NJ and NUP data if those types are to be offered; the dropdown now says
  "NU series" because that is all the database holds.

### clamp-connection — a slotted-hub source
- The single-slit lever effect: a hub cut through on one side hinges at the
  slot root, so the bolt force is amplified by the lever arm and the pressure
  is not the uniform band the split-hub model assumes. The module is
  `IsVerified = false` for exactly this. Anything with the geometry and the
  verified result would do — a machine-design handbook treatment (Roloff/Matek,
  Niemann, Decker), a VDI or DIN clause if one exists, or a published FE study.
- VDI 2230 Table 5.4/1 and Table A8 help here too, for the same reason as the
  single bolt: the embedding amount f_Z and the tightening factor alpha_A are
  shared between the two modules.

### gear-pair — ISO 1328-1:1995
- The 1995 grades alongside the 2013 classes. ISO 6336-1:2006 normatively
  references the 1995 edition, and the mismatch is the dominant remaining
  difference against the reference reports (conservative, about 4 % on S_H and
  8 % on S_F).

### internal-gear — a reference report
- Any KISSsoft-class run of an internal pair. `IsVerified = false` until one
  exists. The assumptions most likely to move: K_V with z_n2 → ∞ and the
  annulus as infinite mass, ISO 6336-3 Eq. (11) (ρ_fPv, not implemented), and
  the annulus root fillet ρ_F2.

### single-bolt — VDI 2230
- The eccentric branch, R3 to R5: I_Bers, s_sym, a, u and the gapping limit.
  Not implemented; the input field is l_A, not the eccentricity.
- R9's thread stripping calculation. A practice minimum engagement by material
  is used instead, and the results say which.
- Table A8's own α_A values, to confirm the ones now in `BoltService`.
- Table 5.4/1's embedding amounts per interface, to confirm f_Z.

### limits-fits — ISO 286-1 present (`references/tolerance/`), ISO 286-2 wanted
ISO 286-1:2010 is here (the file name says 2013; the content is the 2010 second edition)
and the module is built from it. Two things it cannot settle:
- **The js / JS rounding.** ISO 286-1 defines ±IT/2 and nothing else; the page shows that.
  `Iso286.TryGetDeviations` — what the interference fit and the gear pair call — rounds an odd
  IT down to ±(IT−1)/2 for every grade, which is believed to be ISO 286-2's rule for JS7..JS11
  only. ISO 286-2's own wording decides whether js6 should stop being rounded there.
- **Shaft ef above 18 up to 30 mm.** 286-1:2010 prints −25 in Table 4 and +28 for EF in
  Table 2; −28 is used (see `Iso286.cs`). ISO 286-2's ef column, or a corrigendum to 286-1,
  would confirm it.

### tolerance-stack-up — the new ISO 2768, a reference report
- **The new edition of ISO 2768.** `Services/Iso2768.cs` carries Table 1 of ISO 2768-1:1989,
  checked against the identical Indian adoption. A new edition is being published to replace
  it; compare its linear dimension table and its rejection rule (clause 6 of the 1989 edition).
- A worked stack-up from a commercial tool, with a mean shift and a temperature change.
  `IsVerified = false` until one has been compared.

### o-ring — ISO 3601
- ISO 3601-2 is here as DIN ISO 3601-2:2010-08 (the 2008 edition), added in December 2026. Its two
  worked examples (Annex B) and the 784 glands of its Tables 2 and 4 were run through the engine, and
  the module takes its limits, groove widths and corner radii from it.
  The 2016 edition replaced this one, and search results point to a third of November 2025. What
  changed could not be read.
- ISO 3601-3 is here as DIN ISO 3601-3:2010-08 (the 2005 edition): surface defects and the quality
  grades N, S and CS. It has nothing to calculate.
- **ISO 3601-4** (back-up rings) is not here. Part 2 gives the groove widths with one or two of them.
- ISO 3601-1 is here as DIN ISO 3601-1:2013-11 (the 2012 edition). All 346 sizes of the module were
  compared with its Tables 2 to 6 in December 2026. It is older than Amendment 1 of 2019, from which
  the tolerances of cross-sections above 8,4 mm come.

### shaft — a reference report; DIN 743 only if it is ever wanted
The module follows Shigley (Dec 2026) and needs no further standard. `IsVerified = false` until a
report from a commercial tool has been compared: a stepped shaft with two gears and a keyway,
with deflections, slopes, critical speed and, if the tool offers it, a Shigley or FKM fatigue check.

DIN 743-1:2000-10 is in `references/shaft/`. It gives the method and no values: the notch, size
and roughness factors are in **Part 2**, the material strengths in **Part 3**, the worked examples
in **Beiblatt 1**. DIN 743-1:2012-12 replaced this edition. A DIN 743 check would be a second
method beside the present one, not a set of factors to mix into it.

### Needs nothing

**interference-fit**, **taper-fit** and **moment-of-inertia** have no open
source-dependent finding. The first two follow DIN 7190 and every correction
from the review was made against physics the module already had (Lame, von
Mises, the rotating disc); the third is pure geometry with no standard behind
it. If DIN 7190-1/-2 ever comes to hand it is still worth a confirmation pass
on the roughness allowance and the assembly temperature, but nothing is
blocked on it.
