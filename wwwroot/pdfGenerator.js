// ============================================================
// pdfGenerator.js  –  Mekanika PDF Export  (v7 – autotable)
// ============================================================

// ---------- SVG → Base64 helper (used by MomentOfInertia) ----------
window.convertSvgToBase64 = function (svgString) {
    return new Promise((resolve) => {
        try {
            const svgBlob = new Blob([svgString], { type: 'image/svg+xml;charset=utf-8' });
            const url = URL.createObjectURL(svgBlob);
            const img = new Image();
            img.onload = function () {
                const canvas = document.createElement('canvas');
                canvas.width  = (img.width  || 300) * 2;
                canvas.height = (img.height || 200) * 2;
                const ctx = canvas.getContext('2d');
                ctx.fillStyle = '#fafafa';
                ctx.fillRect(0, 0, canvas.width, canvas.height);
                ctx.scale(2, 2);
                ctx.drawImage(img, 0, 0);
                URL.revokeObjectURL(url);
                resolve(canvas.toDataURL('image/png'));
            };
            img.onerror = () => { URL.revokeObjectURL(url); resolve(''); };
            img.src = url;
        } catch (e) { resolve(''); }
    });
};

// ---------- Logo loader ----------
// The header logo is embedded as the PNG FILE'S OWN BYTES, fetched once when this
// script loads. Two things were wrong with the canvas route it replaces (Dec 2026):
//
//  - Size. A canvas always re-encodes with an alpha channel, and jsPDF cannot keep
//    an alpha PNG compressed: it splits off the soft mask and writes both planes
//    raw. 1200 x 430 x (3 + 1) bytes is the ~2.1 MB every report weighed. The file
//    on disk is RGB with no alpha, so jsPDF passes its Flate stream straight
//    through - about 42 KB, written once and referenced from every page.
//  - A race. The image was requested only when the button was pressed and given
//    2 s, so the same report came out with the logo (2 MB) or without it (50 KB)
//    depending on the network. Starting the request at load means it has long
//    finished by the time anyone presses the button; the wait below is only for
//    the rare click that beats it.
const logoBytesPromise = fetch('logo.png', { cache: 'force-cache' })
    .then(r => r.ok ? r.arrayBuffer() : null)
    .then(b => b ? new Uint8Array(b) : null)
    .catch(() => null);

function getLogoBytes() {
    return Promise.race([
        logoBytesPromise,
        new Promise(resolve => setTimeout(() => resolve(null), 10000))
    ]);
}

// ---------- Drawing on the page → JPEG ----------
// jsPDF cannot draw an SVG, so every drawing in the results is painted onto a canvas first. A
// copy outside the page has no stylesheet, so the styles in force are written into it. JPEG,
// because a PNG from a canvas has an alpha channel and jsPDF writes that uncompressed (see the
// logo below).
const DRAWN_STYLES = ['fill', 'fill-rule', 'stroke', 'stroke-width', 'stroke-dasharray', 'stroke-linecap', 'stroke-linejoin',
    'paint-order', 'opacity', 'font-family', 'font-size', 'font-style', 'font-weight', 'text-anchor', 'dominant-baseline'];

async function svgToPicture(svg) {
    const box = svg.viewBox.baseVal;
    if (!box || !box.width || !box.height) return null;
    const copy = svg.cloneNode(true);
    const originals = [svg, ...svg.querySelectorAll('*')], copies = [copy, ...copy.querySelectorAll('*')];
    originals.forEach((el, i) => {
        const now = getComputedStyle(el);
        copies[i].setAttribute('style', now.display === 'none' && el !== svg
            ? 'display:none' : DRAWN_STYLES.map(s => `${s}:${now.getPropertyValue(s)}`).join(';'));
    });
    const scale = Math.min(3, 2000 / box.width);
    const width = Math.round(box.width * scale), height = Math.round(box.height * scale);
    copy.setAttribute('xmlns', 'http://www.w3.org/2000/svg');
    copy.setAttribute('width', width);
    copy.setAttribute('height', height);

    const url = URL.createObjectURL(new Blob([new XMLSerializer().serializeToString(copy)], { type: 'image/svg+xml;charset=utf-8' }));
    try {
        const img = new Image();
        img.src = url;
        await img.decode();
        const canvas = document.createElement('canvas');
        canvas.width = width;
        canvas.height = height;
        const ctx = canvas.getContext('2d');
        ctx.fillStyle = '#fff';
        ctx.fillRect(0, 0, width, height);
        ctx.drawImage(img, 0, 0, width, height);
        return { data: canvas.toDataURL('image/jpeg', 0.9), width: box.width, height: box.height };
    } catch (e) {
        console.warn('[PDF] Drawing left out:', e);
        return null;
    } finally {
        URL.revokeObjectURL(url);
    }
}

// ---------- Character-cleaning helper ----------
// Replaces every Unicode character that jsPDF/Helvetica cannot encode
// with a safe ASCII/Latin-1 equivalent.
function cleanText(raw) {
    if (!raw) return '';
    return raw
        // Greek / math symbols used in engineering
        .replace(/τ/g, 'tau')
        .replace(/σ/g, 'sigma')
        .replace(/λ/g, 'lambda')
        .replace(/μ/g, 'mu')
        .replace(/π/g, 'pi')
        .replace(/φ/g, 'phi')
        .replace(/α/g, 'alpha')
        .replace(/β/g, 'beta')
        .replace(/γ/g, 'gamma')
        .replace(/δ/g, 'delta')
        .replace(/ε/g, 'epsilon')
        .replace(/η/g, 'eta')
        .replace(/θ/g, 'theta')
        .replace(/ρ/g, 'rho')
        .replace(/ω/g, 'omega')
        .replace(/ν/g, 'nu')
        .replace(/ζ/g, 'zeta')
        .replace(/\u2032/g, "'")    // PRIME, as in K' and c'
        .replace(/\u200A/g, ' ')    // hair space
        .replace(/\u0304/g, '')     // combining macron: the chordal s-bar reads as s
        .replace(/\u0233/g, 'y')    // precomposed y-bar (centroid), not in Latin-1
        .replace(/κ/g, 'kappa')
        .replace(/Σ/g, 'Sigma')
        .replace(/Δ/g, 'Delta')
        .replace(/Θ/g, 'Theta')
        .replace(/Φ/g, 'Phi')
        // A power of ten keeps a caret: flattening the superscript alone turned
        // "1.0 x 10¹²" cycles into "1.0 x 1012".
        .replace(/10([⁻⁰¹²³⁴⁵⁶⁷⁸⁹]+)/g, '10^$1')
        .replace(/\)([⁰¹²³⁴⁵⁶⁷⁸⁹]+)/g, ')^$1')   // an exponent on a bracket
        // Subscript/superscript digits (Unicode blocks U+2080–U+2089, U+00B2 etc.)
        .replace(/₀/g, '0').replace(/₁/g, '1').replace(/₂/g, '2')
        .replace(/₃/g, '3').replace(/₄/g, '4').replace(/₅/g, '5')
        .replace(/₆/g, '6').replace(/₇/g, '7').replace(/₈/g, '8').replace(/₉/g, '9')
        .replace(/⁰/g, '0').replace(/¹/g, '1').replace(/²/g, '2')
        .replace(/³/g, '3').replace(/⁴/g, '4').replace(/⁵/g, '5')
        .replace(/⁶/g, '6').replace(/⁷/g, '7').replace(/⁸/g, '8').replace(/⁹/g, '9')
        // Status icons — handle "✓ OK", "❌ FAIL", "⚠️ Marginal" patterns
        .replace(/✓\s*OK/g,       'OK')
        .replace(/✔\s*OK/g,       'OK')
        .replace(/❌\s*FAIL/g,    'FAIL')
        .replace(/⚠️\s*Marginal/g, 'Marginal')
        .replace(/⚠\s*Marginal/g,  'Marginal')
        .replace(/⚠️\s*Note:/g,   'Note:')
        .replace(/⚠️\s*Warning:/g,'Warning:')
        .replace(/✓\s*/g,  'OK ')
        .replace(/✔\s*/g,  'OK ')
        .replace(/❌\s*/g, 'FAIL ')
        .replace(/⚠️/g,   'WARN ')
        .replace(/⚠/g,    'WARN ')
        .replace(/🔒/g, '')
        .replace(/⚡/g, '')
        // Math / special
        .replace(/∞/g,  'Inf')
        .replace(/≥/g,  '>=')
        .replace(/≤/g,  '<=')
        .replace(/≠/g,  '!=')
        .replace(/×/g,  'x')
        .replace(/÷/g,  '/')
        .replace(/°/g,  'deg')
        .replace(/±/g,  '+/-')
        .replace(/·/g,  '.')
        .replace(/−/g, '-')   // MINUS SIGN, not hyphen
        .replace(/⁻/g, '-')   // superscript minus
        .replace(/≈/g, '~')
        .replace(/√/g, 'sqrt')
        .replace(/★/g, '*')   // the preferable-fit star
        .replace(/ₒ/g, 'o').replace(/ₑ/g, 'e')
        .replace(/ₙ/g, 'n').replace(/ᵢ/g, 'i')
        // Arrows
        .replace(/→/g, '->')
        .replace(/←/g, '<-')
        .replace(/↑/g, '^')
        .replace(/↓/g, 'v')
        // Dashes / quotes
        .replace(/–/g, '-').replace(/—/g, '-')
        .replace(/\u2018/g, "'").replace(/\u2019/g, "'")
        .replace(/\u201C/g, '"').replace(/\u201D/g, '"')
        // Bullet / misc
        .replace(/•/g, '-')
        .replace(/…/g, '...')
        // Remove any remaining non-Latin-1 chars (codepoint > 255)
        .replace(/[^\x00-\xFF]/g, '?')
        .trim();
}

// Get clean text from a DOM element,
// optionally looking for a data-pdf-text override attribute.
function cellText(el) {
    if (!el) return '';
    // If the Razor template set a clean override, use it
    const override = el.getAttribute('data-pdf-text');
    if (override !== null) return cleanText(override);
    // Collapse whitespace: a note written across several source lines inside a
    // colspan cell brought the Razor indentation with it and printed with gaps
    // of twenty spaces. A cell is one run of text.
    return cleanText(el.textContent.replace(/\s+/g, ' '));
}

// Row background colour from CSS class
function rowFill(row) {
    if (row.classList.contains('danger'))    return [255, 235, 238];
    if (row.classList.contains('warning'))   return [255, 248, 225];
    if (row.classList.contains('success'))   return [232, 245, 233];
    if (row.classList.contains('highlight')) return [227, 242, 253];
    return null; // default white
}

// ============================================================
// Main entry point called by Blazor:
//   generatePdf(elementId, fileName)
// ============================================================
window.generatePdf = async function (elementId, fileName) {

    const element = document.getElementById(elementId);
    if (!element) { alert('Error: Could not find content element.'); return; }

    // Loading overlay
    const loadingDiv = document.createElement('div');
    loadingDiv.id = 'pdf-loading';
    loadingDiv.style.cssText =
        'position:fixed;top:0;left:0;width:100%;height:100%;background:rgba(0,0,0,0.6);' +
        'display:flex;justify-content:center;align-items:center;z-index:9999;';
    loadingDiv.innerHTML =
        '<div style="background:white;padding:40px 60px;border-radius:12px;text-align:center;box-shadow:0 4px 20px rgba(0,0,0,0.3);">' +
        '<p style="margin:0 0 10px 0;font-size:18px;font-weight:600;color:#333;">Generating PDF</p>' +
        '<p style="margin:0;font-size:14px;color:#666;">Please wait...</p></div>';
    document.body.appendChild(loadingDiv);

    try {
        const { jsPDF } = window.jspdf;
        const doc = new jsPDF({ orientation: 'portrait', unit: 'mm', format: 'a4', compress: true });

        const pageW  = doc.internal.pageSize.getWidth();
        const pageH  = doc.internal.pageSize.getHeight();
        const margin = 14;
        const cW     = pageW - 2 * margin;  // content width
        let   curY   = 32;

        const logoBytes = await getLogoBytes();

        // ---- Header (called once per page) ----
        // The fixed alias makes every page reference the one image object rather
        // than leaving it to jsPDF to recognise the same bytes again.
        function addHeader() {
            if (logoBytes) {
                try { doc.addImage(logoBytes, 'PNG', margin, 7, 32, 0, 'mekanika-logo'); }
                catch (e) { fallbackHeader(); }
            } else { fallbackHeader(); }

            function fallbackHeader() {
                doc.setFontSize(15);
                doc.setTextColor(0, 119, 190);
                doc.setFont('helvetica', 'bold');
                doc.text('MEKANIKA', margin, 15);
            }

            doc.setFontSize(10);
            doc.setTextColor(120, 120, 120);
            doc.setFont('helvetica', 'normal');
            doc.text('Calculation Report', pageW - margin, 15, { align: 'right' });

            doc.setDrawColor(200, 200, 200);
            doc.setLineWidth(0.4);
            doc.line(margin, 22, pageW - margin, 22);
        }

        // ---- Footer ----
        function addFooter(pageNum, totalPages) {
            doc.setFontSize(8);
            doc.setTextColor(160, 160, 160);
            doc.setFont('helvetica', 'normal');
            // The build goes on the report because these engines' results change
            // between deploys - three modules moved in the Nov 2026 round alone - and
            // a saved PDF is the one copy of a result that outlives the session. It
            // reads "dev" for a local build and is left out if the shell did not set
            // it, rather than printing an empty separator.
            const stamp = window.mekanikaBuildStamp;
            const build = stamp ? ` | Build ${stamp}` : '';
            doc.text(
                `Generated by Mekanika (www.mekanika.org)${build} | Page ${pageNum} of ${totalPages}`,
                pageW / 2, pageH - 8, { align: 'center' }
            );
        }

        // ---- Page-break guard ----
        function checkBreak(needed) {
            if (curY + needed > pageH - 22) {
                doc.addPage();
                curY = 32;
                addHeader();
                return true;
            }
            return false;
        }

        addHeader();

        // ---- Which calculation this is ----
        // The header says "Calculation Report" on every module, so a saved PDF did not say
        // what it was a report OF - a gear report and an internal gear report were told
        // apart by their file names only (Nov 2026 gear report, D-09). The page's own
        // heading and its one-line standard reference go at the top of page 1.
        (function moduleTitle() {
            var h1  = document.querySelector('.page-header h1');
            var sub = document.querySelector('.page-header p');
            var title = h1 ? cleanText(h1.textContent.replace(/\s+/g, ' ')) : '';
            if (!title) return;
            doc.setFont('helvetica', 'bold');
            doc.setFontSize(14);
            doc.setTextColor(44, 62, 80);
            doc.text(title, margin, curY + 2);
            curY += 8;
            var subTxt = sub ? cleanText(sub.textContent.replace(/\s+/g, ' ')) : '';
            if (subTxt) {
                doc.setFont('helvetica', 'normal');
                doc.setFontSize(9);
                doc.setTextColor(110, 110, 110);
                var lines = doc.splitTextToSize(subTxt, cW);
                doc.text(lines, margin, curY);
                curY += lines.length * 4.2;
            }
            curY += 4;
        })();

        // ---- Result content, in document order ----
        //
        // Everything a result card can hold, dispatched by element type, in the DOM's
        // own order: querySelectorAll with a comma-separated selector returns document
        // order, which is what keeps a note under the table it belongs to. Three
        // grouped passes (all tables, then all alerts, then all images) is how this
        // used to work, and it both reordered a card's content and dropped everything
        // that was neither a table nor an alert - the whole of disc spring's scope
        // list, and the compression spring's note that its static check is NOT
        // EN 13906-1's own method. A report that keeps the numbers and loses the
        // sentence qualifying them is worse than one that keeps neither.
        //
        // .note-box is gear-pair's explanatory note, a <div> holding bare text - the Scope
        // statement, the working-force note, the shaft and contact pattern assumptions. It
        // matched none of these selectors, so all seventeen of them were on the page and
        // not in the report (Nov 2026 gear report, D-09). It is drawn like a paragraph.
        //
        // .formula is moment-of-inertia's "Formulas Used" card: one <div> per equation,
        // so the card printed its heading and nothing under it (Dec 2026 report, MI-03).
        // Each is drawn as its own indented line.
        //
        // Drawings are <svg role="img">; the icons are not, their role is on a <span>. The ones
        // beside the input fields come in an .input-drawing with the sentence that belongs under it.
        const BLOCK_SELECTOR = 'table, .alert, .note-box, .formula, .input-drawing, .diagram-caption, svg[role="img"], img[src^="data:image"], p, ul, ol, h3, h4';

        function cardBlocks(card) {
            return Array.from(card.querySelectorAll(BLOCK_SELECTOR)).filter(function (el) {
                // Skip anything inside a block already drawn as a whole: a <p> in an
                // alert, a <p> in a table cell. <li> is never selected - its list draws it.
                var owner = el.parentElement && el.parentElement.closest('table, .alert, .note-box, .formula, .input-drawing, .diagram-caption');
                return !owner;
            });
        }

        // The source newlines and indentation come along with textContent, and
        // splitTextToSize honours them - which printed result prose with twenty
        // spaces in front of every line but the first. Collapse before wrapping.
        function flowText(el) {
            return cleanText(el.textContent).replace(/\s+/g, ' ').trim();
        }

        // Wrapped body text. The style is re-applied per line because checkBreak may
        // start a new page, and addHeader() leaves its own font and colour behind.
        function drawWrapped(txt, opts) {
            var o = opts || {};
            var size = o.size || 8.5;
            var style = o.style || 'normal';
            var colour = o.colour || [90, 90, 90];
            var indent = o.indent || 3;
            var lead = o.lead || 4.3;
            var pad = o.bullet ? 4 : 0;
            doc.setFontSize(size);
            doc.setFont('helvetica', style);
            var lines = doc.splitTextToSize(txt, cW - indent - 3 - pad);
            lines.forEach(function (line, i) {
                checkBreak(lead + 2);
                doc.setFontSize(size);
                doc.setFont('helvetica', style);
                doc.setTextColor(colour[0], colour[1], colour[2]);
                if (o.bullet && i === 0) doc.text('-', margin + indent, curY);
                doc.text(line, margin + indent + pad, curY);
                curY += lead;
            });
        }

        function drawParagraph(el) {
            var txt = flowText(el);
            if (!txt) return;
            curY += 1.5;
            drawWrapped(txt);
            curY += 2.5;
        }

        function drawFormula(el) {
            // In an equation a superscript is an exponent, so it keeps a caret:
            // flattened, "b x h³" printed as "b x h3", which reads as a variable
            // named h3. Table units ("mm⁴") stay flat - "mm4" is the convention there
            // and is not ambiguous.
            var txt = cleanText(el.textContent.replace(/([A-Za-z)])([⁰¹²³⁴⁵⁶⁷⁸⁹]+)/g, '$1^$2'))
                .replace(/\s+/g, ' ').trim();
            if (!txt) return;
            drawWrapped(txt, { indent: 8, colour: [40, 40, 40], lead: 4.8 });
        }

        function drawList(el) {
            var items = Array.prototype.filter.call(el.children, function (li) {
                return li.tagName === 'LI';
            });
            if (items.length === 0) return;
            curY += 1.5;
            items.forEach(function (li) {
                var txt = flowText(li);
                if (txt) drawWrapped(txt, { bullet: true, indent: 4 });
                curY += 1.2;
            });
            curY += 1.5;
        }

        function drawSubheading(el) {
            var txt = flowText(el);
            if (!txt) return;
            checkBreak(16);
            curY += 3;
            doc.setFontSize(10);
            doc.setFont('helvetica', 'bold');
            doc.setTextColor(52, 73, 94);
            doc.text(txt, margin + 3, curY);
            curY += 6;
        }

        // Alerts wrap. They used to be forced onto one line by deleting characters off
        // the end until the line fit, so whatever followed the first clause - the
        // remedy, usually - was simply not in the report.
        function drawAlert(alert) {
            var txt = flowText(alert);
            if (!txt) return;
            var bg, fg;
            if (alert.classList.contains('alert-danger')) { bg = [248, 215, 218]; fg = [114, 28, 36]; }
            else if (alert.classList.contains('alert-warning')) { bg = [255, 243, 205]; fg = [133, 100, 4]; }
            else if (alert.classList.contains('alert-success')) { bg = [212, 237, 218]; fg = [21, 87, 36]; }
            else { bg = [209, 236, 241]; fg = [12, 84, 96]; }

            doc.setFontSize(9);
            doc.setFont('helvetica', 'bold');
            var lines = doc.splitTextToSize(txt, cW - 10);
            var boxH = lines.length * 4.4 + 5.6;

            // The box is drawn in one piece, so it has to fit in one piece. One too
            // tall for any page is written as plain text in the alert's own colour
            // rather than clipped.
            if (boxH + 4 > pageH - 54) {
                drawWrapped(txt, { size: 9, style: 'bold', colour: fg });
                curY += 3;
                return;
            }
            checkBreak(boxH + 4);
            doc.setFillColor(bg[0], bg[1], bg[2]);
            doc.roundedRect(margin, curY, cW, boxH, 1.5, 1.5, 'F');
            doc.setFontSize(9);
            doc.setFont('helvetica', 'bold');
            doc.setTextColor(fg[0], fg[1], fg[2]);
            lines.forEach(function (line, i) {
                doc.text(line, margin + 5, curY + 5.6 + i * 4.4);
            });
            curY += boxH + 3;
        }

        function drawImage(img) {
            checkBreak(65);
            try {
                var iW = 90;
                var iX = (pageW - iW) / 2;
                doc.addImage(img.src, 'PNG', iX, curY, iW, 0);
                curY += 58;
            } catch (e) { console.warn('[PDF] Image error:', e); }
        }

        // 0.25 mm for a unit of the drawing makes its 13 px text about as large as the report's.
        function drawDrawing(el) {
            const picture = pictures.get(el.matches('svg') ? el : el.querySelector('svg[role="img"]'));
            if (!picture) return;
            const mm = Math.min(0.25, cW / picture.width, 130 / picture.height);
            let w = picture.width * mm, h = picture.height * mm;
            const note = el.matches('.input-drawing') && el.parentElement.querySelector(':scope > .field-note');
            // A little smaller rather than on the next page, away from the table it explains.
            const below = note ? 14 : 6, room = pageH - 22 - curY - below;
            if (room < h && room > 0.7 * h) { w *= room / h; h = room; }
            checkBreak(h + below - 0.1);
            curY += 2;
            doc.addImage(picture.data, 'JPEG', (pageW - w) / 2, curY, w, h);
            curY += h + 3;
            const last = note && Array.from(el.parentElement.querySelectorAll(':scope > .input-drawing')).pop() === el;
            if (last) drawParagraph(note);
        }

        function drawTable(table) {
        // Build rows array
        const body = [];
        table.querySelectorAll('tbody tr').forEach((row) => {
            const tds   = row.querySelectorAll('td');
            const count = tds.length;
            const fill  = rowFill(row);

            // Determine column content
            let rowData;
            if (count >= 4) {
                rowData = [
                    cellText(tds[0]),
                    cellText(tds[1]),
                    cellText(tds[2]),
                    cellText(tds[3])
                ];
            } else if (count === 3) {
                rowData = [cellText(tds[0]), '', cellText(tds[1]), cellText(tds[2])];
            } else if (count === 2) {
                rowData = [cellText(tds[0]), '', cellText(tds[1]), ''];
            } else {
                rowData = [cellText(tds[0]), '', '', ''];
            }

            const isBold = row.classList.contains('highlight') ||
                           row.classList.contains('danger')    ||
                           row.classList.contains('warning')   ||
                           row.classList.contains('success');

            // Build cell style overrides
            const cellStyles = {};
            if (fill) {
                for (let i = 0; i < 4; i++) {
                    cellStyles[i] = { fillColor: fill };
                }
            }

            body.push({
                cells:      rowData,
                isBold:     isBold,
                cellStyles: cellStyles
            });
        });

        if (body.length === 0) return;

        // Column widths: Description | Symbol | Value | Unit
        const colWidths = [cW * 0.44, cW * 0.16, cW * 0.24, cW * 0.16];

        doc.autoTable({
            startY:    curY,
            margin:    { left: margin, right: margin },
            tableWidth: cW,
            head: [[
                { content: 'Description', styles: { halign: 'left'   } },
                { content: 'Symbol',      styles: { halign: 'center' } },
                { content: 'Value',       styles: { halign: 'right'  } },
                { content: 'Unit',        styles: { halign: 'center' } }
            ]],
            body: body.map(r => r.cells),
            columnStyles: {
                0: { cellWidth: colWidths[0], halign: 'left',   fontStyle: 'normal' },
                1: { cellWidth: colWidths[1], halign: 'center', fontStyle: 'italic', textColor: [100, 100, 100] },
                2: { cellWidth: colWidths[2], halign: 'right',  fontStyle: 'normal' },
                3: { cellWidth: colWidths[3], halign: 'center', textColor: [100, 100, 100] }
            },
            headStyles: {
                fillColor:  [248, 249, 250],
                textColor:  [44,  62,  80],
                fontStyle:  'bold',
                fontSize:   9,
                lineWidth:  0,
                lineColor:  [222, 226, 230]
            },
            bodyStyles: {
                fontSize:   9,
                cellPadding: { top: 2.2, bottom: 2.2, left: 3, right: 3 },
                lineColor:  [238, 238, 238],
                lineWidth:  0.2,
                textColor:  [50, 50, 50]
            },
            alternateRowStyles: { fillColor: [255, 255, 255] },
            // Per-row styling via willDrawCell
            willDrawCell: (data) => {
                if (data.section !== 'body') return;
                const rowMeta = body[data.row.index];
                if (!rowMeta) return;
                const fill = rowMeta.cellStyles[data.column.index];
                if (fill && fill.fillColor) {
                    data.cell.styles.fillColor = fill.fillColor;
                }
                if (rowMeta.isBold) {
                    data.cell.styles.fontStyle = 'bold';
                }
            },
            didDrawPage: (data) => {
                // Re-draw header on new page
                if (data.pageNumber > 1) addHeader();
            }
        });

        curY = doc.lastAutoTable.finalY + 4;
    
        }

        // ---- Process each .card, and every alert that stands outside one ----
        // A page's verdict alerts often sit directly in the results container, above
        // the first card - single bolt puts every engine error and warning there. Only
        // cards were walked, so a report could carry four safety factors and drop the
        // error saying one of the loads was never evaluated (Dec 2026, SB-07).
        // querySelectorAll returns document order, so each top-level alert lands
        // where it stands on the page.
        const cards = element.querySelectorAll('.card');
        const sections = Array.from(element.querySelectorAll('.card, .alert')).filter(function (el) {
            return el.classList.contains('card') || !el.parentElement.closest('.card, .alert');
        });

        // Painting a picture has to be waited for, and what follows runs in one go.
        const pictures = new Map(await Promise.all(Array.from(element.querySelectorAll('.card svg[role="img"]'))
            .map(async svg => [svg, await svgToPicture(svg)])));

        let ci = -1;
        sections.forEach((card) => {
            if (!card.classList.contains('card')) { drawAlert(card); curY += 2; return; }
            ci++;
            // Card section title (blue bar)
            const headerEl  = card.querySelector('.card-header h2');
            const headerTxt = headerEl ? cleanText(headerEl.textContent) : `Section ${ci + 1}`;

            // The header plus something under it. 18 reserved the bar alone, which is
            // how disc spring's last page came out as a title and nothing else.
            checkBreak(34);
            doc.setFillColor(0, 119, 190);
            doc.roundedRect(margin, curY, cW, 9, 1.5, 1.5, 'F');
            doc.setFontSize(11);
            doc.setTextColor(255, 255, 255);
            doc.setFont('helvetica', 'bold');
            doc.text(headerTxt, margin + 4, curY + 6.2);
            curY += 12;

            cardBlocks(card).forEach(function (el) {
                if (el.tagName === 'TABLE') drawTable(el);
                else if (el.classList.contains('alert')) drawAlert(el);
                else if (el.tagName === 'IMG') drawImage(el);
                else if (el.matches('svg, .input-drawing')) drawDrawing(el);
                else if (el.tagName === 'UL' || el.tagName === 'OL') drawList(el);
                else if (el.tagName === 'H3' || el.tagName === 'H4') drawSubheading(el);
                else if (el.classList.contains('formula')) drawFormula(el);
                else drawParagraph(el);
            });

            curY += 5; // gap between cards
        });

        // If element had no .card children, do a plain text dump
        if (cards.length === 0) {
            element.querySelectorAll('p, h2, h3, h4').forEach((el) => {
                checkBreak(9);
                const isH = el.tagName.startsWith('H');
                doc.setFontSize(isH ? 12 : 9);
                doc.setFont('helvetica', isH ? 'bold' : 'normal');
                doc.setTextColor(50, 50, 50);
                doc.text(cleanText(el.textContent), margin + 3, curY);
                curY += isH ? 9 : 7;
            });
        }

        // ---- Stamp footers on all pages ----
        const total = doc.internal.getNumberOfPages();
        for (let i = 1; i <= total; i++) {
            doc.setPage(i);
            if (i > 1) addHeader();   // header already on page 1
            addFooter(i, total);
        }

        doc.save(fileName);

    } catch (err) {
        console.error('[PDF] Error:', err);
        alert('PDF generation error: ' + err.message);
    } finally {
        const ld = document.getElementById('pdf-loading');
        if (ld) ld.remove();
    }
};
