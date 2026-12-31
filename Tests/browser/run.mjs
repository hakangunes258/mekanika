// Opens the published site in a real browser and uses it: every calculator, its PDF report, its
// shared link, the 3D view, the navigation and the addresses Pages answers with 404.html.
//
//     node Tests/browser/run.mjs publish/wwwroot              everything
//     node Tests/browser/run.mjs publish/wwwroot shaft home   only these
//
// The deploy workflow runs it on the files it is about to upload, so a page that breaks there
// never goes live. Needs Node 22 or later and Chrome; there is nothing to install.
//
// Not covered: signing in and saving to an account (no test account), and Google Analytics
// after a visitor accepts it (it would count the test as a visitor).

import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { inflateSync } from 'node:zlib';
import { CALCULATORS } from './calculators.mjs';
import { launchChrome } from './chrome.mjs';
import { overlaps } from './overlaps.mjs';
import { serve } from './server.mjs';

const [root, ...only] = process.argv.slice(2);
if (!root) { console.error('Usage: node Tests/browser/run.mjs <published wwwroot> [test ...]'); process.exit(2); }
if (!existsSync(join(root, '404.html')) || !existsSync(join(root, 'gear-pair/index.html'))) {
    console.error(`${root} is not a published site: run dotnet publish and tools/generate-static-pages.mjs first.`);
    process.exit(2);
}

const AT_ONCE = 4;
const FAILURES = 'browser-test-failures';

// The only outside addresses a visitor's browser may contact before choosing anything. They are
// the ones the privacy page names; another one appearing here is a finding, not a nuisance.
const ALLOWED_HOSTS = ['localhost', 'fonts.googleapis.com', 'fonts.gstatic.com', 'cdnjs.cloudflare.com'];

const check = (ok, message) => { if (!ok) throw new Error(message); };

const site = await serve(root);
const chrome = await launchChrome();

// ============ WHAT A VISITOR DOES ============

const press = (tab, label) => tab.until(`the button "${label}"`, text => {
    const b = [...document.querySelectorAll('main button')].find(b => b.textContent.trim().replace(/\s+/g, ' ') === text && !b.disabled);
    b?.click();
    return !!b;
}, [label]);

const formIsUp = tab => tab.until('the form', () =>
    [...document.querySelectorAll('main .btn-success')].some(b => b.textContent.trim() === 'Calculate' && !b.disabled));

const resultsAreUp = async tab => {
    // The refusal of an earlier press stays on screen while the next one is calculating, so it
    // only counts once the button is back.
    await tab.until('the results', () => document.getElementById('results-content')
        || (document.querySelector('main .alert-danger')?.innerText.includes('Cannot calculate')
            && [...document.querySelectorAll('main .btn-success')].some(b => b.textContent.trim() === 'Calculate' && !b.disabled)));
    const refusal = await tab.run(() => document.getElementById('results-content') ? null : document.querySelector('main .alert-danger').innerText);
    check(!refusal, `Calculate refused: ${refusal}`);
    return tab.run(() => document.getElementById('results-content').innerText);
};

/** Types into the form, then reads it back: a field that does not keep its value is a dead one. */
async function fill(tab, fields) {
    for (const [id, value] of Object.entries(fields))
        check(await tab.run(async (id, value) => {
            const e = document.getElementById(id);
            if (!e) return false;
            if (e.tagName === 'SELECT') {
                const o = [...e.options].find(o => o.value === value) ?? [...e.options].find(o => o.text.split(/[\s(]/)[0] === value)
                    ?? [...e.options].find(o => o.value !== '' && Number(o.value) === Number(value));
                if (!o) return false;
                value = o.value;
            }
            e.value = value;
            e.dispatchEvent(new Event('change', { bubbles: true }));
            await new Promise(r => setTimeout(r, 30));
            return true;
        }, id, String(value)), `the form has no field or option for ${id} = ${value}`);

    for (const [id, value] of Object.entries(fields))
        check(await tab.run((id, value) => {
            const e = document.getElementById(id);
            return e.value === value || (e.value !== '' && Number(e.value) === Number(value))
                || (e.tagName === 'SELECT' && e.selectedOptions[0].text.split(/[\s(]/)[0] === value);
        }, id, String(value)), `${id} did not keep the value ${value}`);
}

// ============ WHAT HAS TO BE TRUE OF EVERY PAGE ============

async function checkPage(tab, where) {
    const faults = await tab.run(() => {
        const found = [];
        const ids = [...document.querySelectorAll('[id]')].map(e => e.id);
        const twice = [...new Set(ids.filter((id, i) => ids.indexOf(id) !== i))];
        if (twice.length) found.push(`ids used twice: ${twice.join(', ')}`);

        for (const e of document.querySelectorAll('main input, main select, main textarea')) {
            const named = e.getAttribute('aria-label') || e.title || [...e.labels ?? []].some(l => l.innerText.trim());
            if (!named && e.offsetParent) found.push(`a field without a name: ${e.id || e.outerHTML.slice(0, 90)}`);
        }
        const heights = [...new Set([...document.querySelectorAll('main .form-grid .form-group :is(input, select):not([type=checkbox], [type=radio])')]
            .filter(e => e.offsetParent).map(e => Math.round(e.getBoundingClientRect().height)))];
        if (heights.length > 1) found.push(`fields of different heights: ${heights.join(', ')} px`);
        if (/\bNaN\b|Infinity/.test(document.querySelector('main').innerText)) found.push('NaN or Infinity on the page');
        const crashed = document.getElementById('blazor-error-ui');
        if (crashed && getComputedStyle(crashed).display !== 'none') found.push('the app reports an unhandled error');
        return found;
    });
    check(!faults.length, `${where}: ${faults.join('; ')}`);
}

/** Going to a field has to mark its part of the drawing beside it, and no text in a drawing may be covered. */
async function checkDrawing(tab) {
    const faults = await tab.run(async source => {
        // The parts on a shaft are folded; a folded field cannot have the focus.
        for (const b of document.querySelectorAll('.form-grid .shaft-item-toggle[aria-expanded="false"]')) b.click();
        await new Promise(r => setTimeout(r, 50));
        const covered = eval(`(${source})`), found = covered(document);
        const drawings = [...document.querySelectorAll('.input-drawing')];
        if (!drawings.length) found.push('the form has none');
        const ids = e => (e.dataset.field ?? e.dataset.goto).split(' ');
        const parts = drawings.flatMap(d => [...d.querySelectorAll('[data-field], [data-goto]')]);
        for (const part of parts) if (!document.getElementById(ids(part)[0])) found.push(`no field ${ids(part)[0]}`);
        const fields = new Set(parts.filter(e => e.dataset.field).flatMap(ids));
        for (const id of fields) {
            const field = document.getElementById(id);
            if (!field || field.disabled) continue;          // a part may name fields that only some choices show
            field.focus();
            await new Promise(r => setTimeout(r, 20));
            const marked = [...document.querySelectorAll('.input-drawing .is-active')];
            if (!marked.length || marked.some(e => !ids(e).includes(id))) found.push(`${id} is not marked`);
        }
        return [...new Set(found)];
    }, overlaps.toString());
    check(!faults.length, `drawing: ${faults.join('; ')}`);
}

async function checkPhone(tab, where) {
    await tab.width(375);
    await new Promise(r => setTimeout(r, 150));
    const width = await tab.run(() => document.documentElement.scrollWidth);
    await tab.width(null);
    check(width <= 375, `${where}: ${width} px wide on a 375 px phone`);
}

/** The text and the pictures of a report written by jsPDF, whose streams are plain Flate. */
function readPdf(file) {
    const raw = readFileSync(file).toString('latin1');
    let text = '';
    // By the length the file states: the last byte of a stream can be a line break itself.
    for (const m of raw.matchAll(/\/Length (\d+)[^]*?\bstream\r?\n/g)) {
        const start = m.index + m[0].length;
        try { text += inflateSync(Buffer.from(raw.slice(start, start + Number(m[1])), 'latin1')).toString('latin1'); } catch { /* a picture or a font */ }
    }
    const words = s => s.replace(/\\(.)/g, '$1');
    return {
        valid: raw.startsWith('%PDF-') && raw.trimEnd().endsWith('%%EOF'),
        size: raw.length,
        pictures: (raw.match(/\/Subtype\s*\/Image/g) ?? []).length,
        text: [...text.matchAll(/\(((?:\\.|[^\\)])*)\)\s*Tj/g)].map(m => words(m[1])).join('\n'),
        // What stands beside the logo, above the line at 22 mm of a page 297 mm high.
        top: [...text.matchAll(/ ([\d.]+) Td\s*\(((?:\\.|[^\\)])*)\)\s*Tj/g)].filter(m => Number(m[1]) > 275 * 72 / 25.4).map(m => words(m[2]))
    };
}

// ============ THE TESTS ============

const TESTS = {};
const PAGES = ['materials', 'bearings', 'boltdatabase', 'about', 'contact', 'privacy'];

for (const [name, spec] of Object.entries(CALCULATORS)) TESTS[name] = async (visitor, downloads) => {
    const tab = await visitor.open(`${site.url}/${name}/`);
    await formIsUp(tab);
    await checkPage(tab, 'form');
    await checkPhone(tab, 'form');

    if (spec.starts === 'blank') {
        await press(tab, 'Calculate');
        await tab.until('the reason why an empty form is refused', () => document.querySelector('main .alert-danger')?.innerText.includes('Cannot calculate'));
    }

    if (spec.example) await press(tab, 'Load example');
    await fill(tab, spec.type);
    await checkDrawing(tab);
    const onForm = await tab.run(() => document.querySelectorAll('.input-drawing').length);
    await formIsUp(tab);
    await press(tab, 'Calculate');
    const results = await resultsAreUp(tab);
    check(results.length > 300, 'the results are almost empty');
    for (const text of spec.shows ?? []) check(results.includes(text), `the results do not show "${text}"`);
    await checkPage(tab, 'results');
    await checkPhone(tab, 'results');

    // Beside the menu a card is narrower on a small window than on a phone; a wide table scrolls there.
    for (const width of [780, 862]) {
        await tab.width(width);
        await new Promise(r => setTimeout(r, 150));
        const out = await tab.run(() => [...document.querySelectorAll('#results-content table')].filter(t => getComputedStyle(t.parentElement).overflowX === 'visible'
            && t.getBoundingClientRect().right > t.closest('.card').getBoundingClientRect().right).map(t => t.closest('.card').querySelector('h2')?.innerText));
        await tab.width(null);
        check(!out.length, `tables wider than their card in a ${width} px window: ${out.join(', ')}`);
    }

    // The report, with the logo and every drawing of the results
    const drawn = await tab.run(() => document.querySelectorAll('#results-content svg[role="img"]').length);
    const title = await tab.run(() => document.querySelector('main h1').innerText.trim());
    await press(tab, 'Save as PDF');
    const pdf = await waitForFile(downloads, '.pdf');
    const report = readPdf(pdf);
    check(report.valid, 'the PDF is damaged');
    check(report.text.includes(title), `the PDF does not carry the title "${title}"`);
    for (const text of spec.shows ?? []) check(report.text.includes(text), `the PDF does not carry "${text}"`);
    const pictures = 1 + drawn + (spec.pictures ?? 0);
    // Limits and fits, the tolerance chain and the shaft have drawings of their own there, to scale.
    check(drawn >= onForm, `${onForm} drawings on the form, but only ${drawn} with the results and in the PDF`);
    const covered = await tab.run(source => eval(`(${source})`)(document), overlaps.toString());
    check(!covered.length, `drawing in the results: ${covered.join('; ')}`);
    check(report.pictures === pictures, `the PDF holds ${report.pictures} pictures, not ${pictures}`);
    check(report.size < 700_000, `the PDF weighs ${Math.round(report.size / 1000)} kB`);

    // Every column of every table: short plain cells must be in the report as often as on the page
    const cells = await tab.run(() => [...document.querySelectorAll('#results-content .card table :is(th, td):not([data-pdf-text])')]
        .map(c => c.textContent.replace(/\s+/g, ' ').trim()).filter(c => /^[\x21-\x7e][\x20-\x7e]{0,9}$/.test(c)));
    const printed = report.text.split('\n').map(line => line.trim());
    const often = (list, c) => list.filter(x => x === c).length;
    const lost = [...new Set(cells)].filter(c => often(printed, c) < often(cells, c));
    check(!lost.length, `the PDF tables lack ${lost.slice(0, 8).map(c => `"${c}" (${often(printed, c)} of ${often(cells, c)})`).join(', ')}`);
    const beside = [...new Set(report.top)].filter(t => t !== 'Calculation Report');
    check(!beside.length, `the PDF prints over its page header: ${beside.join(', ')}`);

    if (!spec.flat) {
        await tab.run(() => document.querySelector('main .btn-3d').click());
        await tab.until('the 3D view', () => document.querySelector('.mek3d-canvas canvas') && document.querySelector('.mek3d-overlay').innerText.includes('Components'));
        const caption = await tab.run(() => document.querySelector('.mek3d-overlay').innerText);
        check(!/NaN|undefined|Infinity/.test(caption), `the 3D view got a size that is not a number: ${caption}`);
    }

    // The shared link, opened by somebody else: a tab that shares nothing with this one
    await tab.run(() => document.querySelector('main .btn-share').click());
    const link = await tab.until('the shared link', () => document.querySelector('.share-link-input')?.value);
    const other = await visitor.open(link);
    const theirs = await resultsAreUp(other);
    check(theirs === results, `the shared link gives other results:\n${firstDifference(results, theirs)}`);
    check(await other.run(() => document.body.innerText.includes('Opened from a shared link')), 'the shared link does not say that it is one');
};

TESTS.home = async visitor => {
    const tab = await visitor.open(`${site.url}/`);
    await tab.until('the calculators', n => document.querySelectorAll('main a.module-card').length >= n, [Object.keys(CALCULATORS).length]);
    await checkPage(tab, 'home');
    await checkPhone(tab, 'home');

    const missing = await tab.run(names => names.filter(n => !document.querySelector(`main a[href$="${n}"]`) || !document.querySelector(`nav a[href$="${n}"]`)), Object.keys(CALCULATORS));
    check(!missing.length, `not on the home page or not in the menu: ${missing.join(', ')}`);

    const cards = await tab.run(() => [...document.querySelectorAll('main a.module-card')].map(a => new URL(a.href).pathname.replace(/\//g, '')));
    const untested = cards.filter(c => !CALCULATORS[c] && !PAGES.includes(c));
    check(!untested.length, `no browser test for ${untested.join(', ')}: add it to calculators.mjs`);

    await tab.run(() => document.querySelector('main a[href$="key-connection"]').click());
    await formIsUp(tab);
    check(await tab.run(() => location.pathname === '/key-connection' && /Key/.test(document.title)), 'the address or the title did not follow the click');

    await tab.until('the analytics question', () => document.querySelector('.consent-banner'));
    await tab.run(() => [...document.querySelectorAll('.consent-banner button')].find(b => b.textContent === 'Decline').click());
    await tab.until('the question to go away', () => !document.querySelector('.consent-banner'));
    const again = await visitor.open(`${site.url}/`);
    await again.until('the home page', () => document.querySelector('main a.module-card'));
    await new Promise(r => setTimeout(r, 500));
    check(await again.run(() => !document.querySelector('.consent-banner')), 'the analytics question comes back after Decline');
};

TESTS['information pages'] = async visitor => {
    await Promise.all(PAGES.map(async page => {
        const tab = await visitor.open(`${site.url}/${page}/`);
        await tab.until(`/${page}/`, () => document.querySelector('main h1'));
        await checkPage(tab, page);
        await checkPhone(tab, page);
    }));
};

// Pages has no file for these, so it answers with 404.html, which hands the address over.
TESTS['addresses without a file'] = async visitor => {
    const login = await visitor.open(`${site.url}/login`);
    await login.until('the sign-in page', () => location.pathname === '/login' && /Sign in/i.test(document.querySelector('main h1')?.innerText));
    const nowhere = await visitor.open(`${site.url}/no-such-page`);
    await nowhere.until('the "no page" message', () => location.pathname === '/no-such-page' && document.querySelector('.not-found'));
    // These two are the browser reporting the 404 itself, which is what is being tested.
    for (const tab of [login, nowhere]) tab.errors = tab.errors.filter(e => !/status of 404/.test(e));
};

// A second link opened over visible results only changes the fragment: the page is not reloaded.
TESTS['a damaged link over results'] = async visitor => {
    const link = values => '/key-connection#s=' + Buffer.from(`1~key-connection~${values}`).toString('base64url');
    const good = 'd=40;b=12;h=8;l=50;t1=5;t2=3.3;nk=1;T=500';
    const tab = await visitor.open(site.url + link(good));
    await resultsAreUp(tab);
    await tab.run(l => { location.href = l; }, link(good.replace('d=40', 'd=0')));
    await tab.until('the form with the reason', () => !document.getElementById('results-content') && document.querySelector('main .alert-danger'));
};

// The form starts with one empty segment, and the drawing shows what the visitor has added and nothing else.
TESTS['a shaft being filled in'] = async visitor => {
    const tab = await visitor.open(`${site.url}/shaft/`);
    await formIsUp(tab);
    const segments = () => tab.run(() => ({
        rows: document.querySelectorAll('main input[id^="segment-"][id$="-length"]').length,
        parts: document.querySelectorAll('.input-drawing [data-field^="load"], .input-drawing [data-field^="bearing"], .input-drawing [data-field^="notch"]').length,
        own: document.querySelectorAll('.input-drawing rect.shaft-part').length,
        dashed: document.querySelectorAll('.input-drawing rect.shaft-part[stroke-dasharray]').length
    }));
    for (let n = 1; n <= 12; n++) {
        const s = await segments();
        check(s.rows === n && s.own === n && s.dashed === n && s.parts === 0, `not ${n} empty segments: ${JSON.stringify(s)}`);
        await checkDrawing(tab);
        check(await tab.run(() => document.querySelector('main .shaft-missing').innerText) === 'Still missing: bearing A, bearing B and a load.', 'the form does not say what is missing');
        if (n < 12) await press(tab, '+ Add segment');
        await new Promise(r => setTimeout(r, 50));
    }
    await fill(tab, { 'segment-1-length': 40, 'segment-1-diameter': 30, 'segment-3-diameter': 50 });
    const s = await segments();
    check(s.own === 12 && s.dashed === 11, `own shaft: ${JSON.stringify(s)}`);
    await checkDrawing(tab);

    // A gear put on a segment goes along when a segment before it gets longer.
    await tab.run(() => { for (let i = 0; i < 9; i++) [...document.querySelectorAll('main button')].filter(b => b.textContent.trim() === 'Remove' && b.ariaLabel.startsWith('Remove segment')).at(-1).click(); });
    await tab.until('three segments', () => document.querySelectorAll('main input[id^="segment-"][id$="-length"]').length === 3);
    const onSegment = async (n, part, field) => {
        await tab.run(n => document.querySelector(`main button[aria-label="Add to segment ${n}"]`).click(), n);
        await tab.until(`the tile ${part}`, l => { const b = document.querySelector(`main button[aria-label="${l}"]`); b?.click(); return !!b; }, [`${part} on segment ${n}`]);
        await tab.until(`the cursor in ${field}`, id => document.activeElement?.id === id, [field]);
    };
    // Placed the wrong way round on purpose: the left bearing is A.
    await onSegment(3, 'Bearing', 'bearing-a-position');
    await onSegment(1, 'Bearing', 'bearing-a-position');
    check(await tab.run(() => document.getElementById('bearing-b-segment').value) === '2', 'the bearing on the right is not B');
    await onSegment(1, 'Coupling', 'load-1-position');
    await onSegment(2, 'Gear', 'load-2-position');
    await onSegment(2, 'Keyway', 'notch-1-position');
    await onSegment(3, 'Retaining ring groove', 'notch-2-position');
    await onSegment(3, 'Hole across', 'notch-3-position');
    check(await tab.run(() => !document.querySelector('main .shaft-missing')), 'the form still misses something');
    await checkDrawing(tab);

    // Every size stands in the drawing, also while no field is in use, and "?" for one that is missing.
    const lettering = () => tab.run(() => [...document.querySelectorAll('.input-drawing text')].map(t => t.textContent.trim()));
    let written = await lettering();
    for (const text of ['40', 'Ø30', '?', 'Ø?', 'Ø50', '20', 'A, Coupling 1', 'Gear 2, N1']) check(written.includes(text), `the drawing does not show "${text}": ${written.join(' | ')}`);

    // A bore with solid shaft on both sides cannot be made. The form says so at once.
    const closed = () => tab.run(() => document.querySelector('main .shaft-row .alert-warning')?.innerText.trim() ?? '');
    await fill(tab, { 'segment-2-diameter': 40, 'segment-2-bore': 8 });
    check((await closed()).includes('Segment 2: the bore cannot be made'), 'the form accepts a bore that no tool reaches');
    await fill(tab, { 'segment-3-bore': 8 });
    check(await closed() === '', `the form still refuses a bore that is open at one end: ${await closed()}`);
    await fill(tab, { 'segment-2-bore': 0, 'segment-3-bore': 0, 'segment-2-diameter': 0 });

    // A bore in one segment is drawn there only, until it is given to all of them.
    const bores = () => tab.run(() => document.querySelectorAll('.input-drawing path.shaft-bore').length);
    await fill(tab, { 'notch-3-hole': 6, 'segment-1-bore': 12 });
    check(await bores() === 1, `${await bores()} bores are drawn, not the one of segment 1`);
    await checkDrawing(tab);
    await tab.run(() => document.querySelector('main button[aria-label="Use the bore of segment 1 in all segments"]').click());
    await tab.until('the bore in all segments', () => ['1', '2', '3'].every(n => document.getElementById(`segment-${n}-bore`).value === '12'));
    check(await bores() === 3, `${await bores()} bores are drawn, not three`);
    await checkDrawing(tab);
    const place = () => tab.run(() => /x = [\d.]+ mm/.exec(document.querySelector('[aria-controls="load-2-fields"]').innerText.replaceAll('\u00a0', ' '))?.[0]);
    await fill(tab, { 'segment-2-length': 60, 'segment-3-length': 50 });
    check(await place() === 'x = 70 mm', `the gear is at ${await place()}, not in the middle of segment 2`);
    await fill(tab, { 'segment-1-length': 55, 'load-2-position': 12.5 });
    check(await place() === 'x = 67.5 mm', `the gear is at ${await place()} and did not go along`);
    written = await lettering();
    for (const text of ['55', '60', '50', '165', '67.5', '(Ø12)']) check(written.includes(text), `the drawing does not show "${text}": ${written.join(' | ')}`);
    await checkDrawing(tab);
    await checkPhone(tab, 'half a shaft');

    // A click on a folded part in the drawing unfolds it and goes to its first field.
    await tab.run(() => document.querySelector('[aria-controls="load-2-fields"]').click());
    await tab.until('the folded gear', () => document.getElementById('load-2-fields').hidden);
    await tab.run(() => document.querySelector('.input-drawing [data-field^="load-2-position"]').dispatchEvent(new MouseEvent('click', { bubbles: true })));
    await tab.until('the gear unfolded again', () => document.activeElement?.id === 'load-2-position');

    // Without its segment a gear keeps its fields and waits for another one; a bearing is gone.
    await fill(tab, { 'load-2-pitch-diameter': 77 });
    await tab.run(() => document.querySelector('main button[aria-label="Remove segment 2"]').click());
    await tab.until('the gear without a segment', () => document.querySelector('main .shaft-loose #load-2-segment')?.value === '');
    await fill(tab, { 'load-2-segment': '1' });
    await tab.until('the gear on the last segment', () => !document.querySelector('main .shaft-loose #load-2-segment') && document.getElementById('load-2-pitch-diameter').value === '77');
    await tab.run(() => document.querySelector('main button[aria-label="Remove Bearing A"]').click());
    await tab.until('bearing A missing', () => document.querySelector('main .shaft-missing')?.innerText === 'Still missing: bearing A.');
    check(!/[.;][A-Z]/.test(await tab.run(() => document.querySelector('.diagram-caption').innerText)), 'two sentences of the caption run together');

    // Clear goes back to one empty segment, without a word about a part that is gone.
    await press(tab, 'Clear');
    await tab.until('one empty segment again', () => document.querySelectorAll('.input-drawing rect.shaft-part').length === 1);
    const cleared = await segments(), note = await tab.run(() => document.querySelector('[data-drawing-note]').textContent);
    check(cleared.rows === 1 && cleared.dashed === 1 && cleared.parts === 0 && note === '', `after Clear: ${JSON.stringify(cleared)} "${note}"`);
};

// ============ RUNNING THEM ============

async function waitForFile(folder, ending) {
    const end = Date.now() + 15000;
    while (Date.now() < end) {
        const file = readdirSync(folder).find(f => f.endsWith(ending));
        if (file) return join(folder, file);
        await new Promise(r => setTimeout(r, 100));
    }
    throw new Error(`waited 15 s for a ${ending} file`);
}

function firstDifference(a, b) {
    const [x, y] = [a.split('\n'), b.split('\n')];
    const i = x.findIndex((line, i) => line !== y[i]);
    return `    sent:     ${x[i]}\n    received: ${y[i]}`;
}

async function attempt(name, keep) {
    const downloads = mkdtempSync(join(tmpdir(), 'mekanika-pdf-'));
    const visitor = await chrome.newVisitor(downloads);
    try {
        await TESTS[name](visitor, downloads);
        for (const tab of visitor.tabs) {
            check(!tab.errors.length, `errors in the browser console:\n    ${tab.errors.slice(0, 5).join('\n    ')}`);
            const strangers = [...tab.hosts].filter(h => !ALLOWED_HOSTS.includes(h));
            check(!strangers.length, `the page contacted ${strangers.join(', ')}`);
        }
        return null;
    } catch (e) {
        const seen = visitor.tabs.flatMap(t => t.errors);
        if (keep) {
            mkdirSync(FAILURES, { recursive: true });
            for (const [i, tab] of visitor.tabs.entries())
                try { writeFileSync(join(FAILURES, `${name.replaceAll(' ', '-')}-${i + 1}.png`), await tab.screenshot()); } catch { /* the tab is gone */ }
        }
        return e.message + (seen.length && !e.message.includes('console') ? `\n    console: ${seen.slice(0, 5).map(e => e.split('\n')[0].slice(0, 300)).join('\n    ')}` : '');
    } finally {
        await visitor.close().catch(() => { });
        rmSync(downloads, { recursive: true, force: true });
    }
}

const started = Date.now();
const names = only.length ? only : Object.keys(TESTS);
const unknown = names.filter(n => !TESTS[n]);
if (unknown.length) { console.error(`No such test: ${unknown.join(', ')}\nThere are: ${Object.keys(TESTS).join(', ')}`); process.exit(2); }

const queue = [...names], failed = [];
await Promise.all(Array.from({ length: AT_ONCE }, async () => {
    for (let name; (name = queue.shift());) {
        const t = Date.now();
        // Once more on a failure: the libraries come over the network, and a hiccup there must not
        // stop a deploy. A real fault fails twice; one that does not is still reported.
        const first = await attempt(name, false);
        const problem = first && await attempt(name, true);
        const seconds = ((Date.now() - t) / 1000).toFixed(1);
        if (problem) { failed.push(name); console.log(`✗ ${name} (${seconds} s)\n    ${problem}`); if (process.env.CI) console.log(`::error title=Browser test: ${name}::${problem.split('\n')[0]}`); }
        else { console.log(`✓ ${name} (${seconds} s)`); if (first) console.log(`${process.env.CI ? '::warning::' : '    '}${name} passed only on the second attempt: ${first.split('\n')[0]}`); }
    }
}));

await chrome.close();
site.close();
console.log(`\n${names.length - failed.length} of ${names.length} passed in ${Math.round((Date.now() - started) / 1000)} s`);
if (failed.length) console.log(`Pictures of the failures are in ${FAILURES}/`);
process.exit(failed.length ? 1 : 0);
