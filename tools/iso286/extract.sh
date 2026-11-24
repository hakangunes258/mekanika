#!/usr/bin/env bash
# Regenerates the data block of Services/Iso286.cs from the licensed ISO 286-1:2010 PDF.
# See tools/iso286/README.md. Nothing this writes is committed except what you paste into
# Iso286.cs yourself; the work directory holds the standard's numbers and stays outside git.
#
#   tools/iso286/extract.sh "references/tolerance/<the ISO 286-1 PDF>" /some/work/dir
set -euo pipefail

PDF="$(cd "$(dirname "$1")" && pwd)/$(basename "$1")"
WORK="$2"
HERE="$(cd "$(dirname "$0")" && pwd)"
PDFTOTEXT="${PDFTOTEXT:-pdftotext}"   # must be poppler's: xpdf's has no -bbox-layout

mkdir -p "$WORK"
cd "$WORK"
cp "$HERE"/spec*.json .

# PDF pages, not printed page numbers: Table 1 is printed on page 20 and is PDF page 26.
for p in 26 27 28 29 30 31; do
    "$PDFTOTEXT" -bbox-layout -f "$p" -l "$p" "$PDF" "p$p.xml"
done

for s in 1 2 3a 3b 4 5; do
    echo "== spec$s"
    python -I "$HERE/grid.py" "spec$s.json" > "grid$s.log"
    grep -E '^(ROW|MISSING|ORPHANS|columns|rows|three)' "grid$s.log" || true
done

python -I "$HERE/assemble.py"
python -I "$HERE/gen_cs.py" > /dev/null
echo
echo "Data block written to $WORK/iso286-data.cs.txt - replace the ItTable .. DeltaTable"
echo "section of Services/Iso286.cs with it, then run the tests."
