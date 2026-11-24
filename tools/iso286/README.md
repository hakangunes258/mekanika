# ISO 286-1 table extraction

`Services/Iso286.cs` carries ISO 286-1:2010 Tables 1 to 5 and the delta values. They were
**not typed**. They were pulled out of the PDF by word coordinates, cross-checked, and the C#
was generated from the result. These scripts are how. Run them again only if the source
changes (a corrigendum, a new edition); never edit the tables in `Iso286.cs` by hand.

They need the licensed PDF in `references/tolerance/` (gitignored), poppler's `pdftotext`
(xpdf's has no `-bbox-layout`), and Python 3. The `spec*.json` files hold
only positions. `assemble.py` does contain standard values: the 241 that `Iso286.cs` carried
before this, kept as the regression set.

```bash
PDFTOTEXT=/path/to/poppler/pdftotext tools/iso286/extract.sh "references/tolerance/<pdf>" /tmp/iso286
```

## What each step does, and why it is written that way

- **`grid.py`** maps every number on a page to a column by its x-centre and to a row by its
  y-centre. A merged cell sits at the mean y of the rows it spans, so its span is recovered
  rather than guessed — but **only as one whole main size range of Table 1**. An earlier
  version allowed any run of rows and matched six-row spans that do not exist.
- A three-row main range centres its merged cell exactly on the middle row, which is
  indistinguishable from a single-row value. It is filled across the group only when that
  middle row is the only one in its group that has a value in that column.
- **Table 3 is printed rotated 90°**, two pages, and its `−1 000` numbers break across two
  lines. `"transpose": true` undoes the rotation; the thousands join handles the split.
- **Table 3's P column above 250 mm is typeset against the first row of each merged group**,
  not centred. `"first_row_fill": ["P"]` handles that one column and nothing else, and the
  mirror check below confirms the result.
- **`assemble.py`** is the gate. It exits non-zero, writing nothing, unless the failures are
  exactly the known `EF` pair above 18 up to 30 mm. It checks: the 241 values `Iso286.cs` carried before the full tables,
  1107 hole/shaft mirror pairs, that IT grows with grade and size, and that the `+ Δ` marks
  sit exactly above 3 up to 500 mm in K, M and N.
- **`gen_cs.py`** writes the C#, applies the one correction (shaft `ef` above 18 up to 30 mm:
  printed −25, used −28; see the class comment in `Iso286.cs`) and asserts the printed value
  is still −25, so a corrected source makes it stop rather than double-correct.
