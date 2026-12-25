/**
 * Runs in the page. What is drawn over what in the drawings beside the input fields: a text on another text,
 * a text cut by a line that is not its own part of the picture, a text outside the picture. The texts carry
 * the values that were typed, so this is only worth something with a filled form.
 */
export function overlaps(document) {
    const found = [];
    for (const svg of document.querySelectorAll('.input-drawing svg')) {
        const view = svg.viewBox.baseVal;
        const toView = svg.getScreenCTM().inverse();
        const box = e => {                                   // the glyphs, without the room above and below them
            const b = e.getBBox(), m = toView.multiply(e.getScreenCTM());
            const xs = [], ys = [], size = parseFloat(document.defaultView.getComputedStyle(e).fontSize);
            for (const x of [b.x + 1, b.x + b.width - 1]) for (const y of [b.y + 0.27 * size, b.y + b.height - 0.27 * size]) {
                const p = new document.defaultView.DOMPoint(x, y).matrixTransform(m);
                xs.push(p.x); ys.push(p.y);
            }
            return { left: Math.min(...xs), right: Math.max(...xs), top: Math.min(...ys), bottom: Math.max(...ys), text: e.textContent.trim(), e };
        };
        const texts = [...svg.querySelectorAll('text')].filter(e => e.getClientRects().length && e.textContent.trim()).map(box);
        for (const [i, a] of texts.entries()) {
            if (a.left < view.x - 0.5 || a.top < view.y - 0.5 || a.right > view.x + view.width + 0.5 || a.bottom > view.y + view.height + 0.5) found.push(`"${a.text}" leaves the picture`);
            for (const b of texts.slice(i + 1))
                if (a.left < b.right && b.left < a.right && a.top < b.bottom && b.top < a.bottom) found.push(`"${a.text}" lies on "${b.text}"`);
        }
        const lines = 'path.dim-line, path.dim-load, path.dim-arrow, path.dim-load-tip, path.dim-ext, path.coil-edge, path.part-line, path.part-thin, path.part-ghost, line.part-ghost, path.part-hidden, path.ground-face, line.ground-face';
        for (const line of svg.querySelectorAll(lines)) {
            if (line.getAttribute('d') === '' || !line.getClientRects().length) continue;
            const length = line.getTotalLength(), m = toView.multiply(line.getScreenCTM()), hit = new Set();
            const half = line.matches('.coil-edge') ? parseFloat(line.getAttribute('stroke-width')) / 2 : 0;
            for (let at = 0; at <= length; at += 1.5) {
                const p = line.getPointAtLength(at).matrixTransform(m);
                for (const t of texts)
                    if (p.x > t.left - half && p.x < t.right + half && p.y > t.top - half && p.y < t.bottom + half) hit.add(t);
            }
            for (const t of hit) found.push(`"${t.text}" is crossed by a line (${line.getAttribute('class')} ${line.getAttribute('d')?.slice(0, 40) ?? ''})`);
        }
    }
    return found;
}
