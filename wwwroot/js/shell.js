// shell.js - the two things the app shell asks of the page itself.
//
// Both are here rather than in share.js / analytics.js because neither belongs to a
// feature: they are page chrome. This file is NOT deferred in index.html, because
// setBuildStamp has to exist by the time Blazor's startup code runs.

// ---- build stamp -----------------------------------------------------------
// The stamp is a compiled constant inside the WASM assembly, so the only way the
// JavaScript side can learn it is to be told. Program.cs calls this during host
// startup, before the first render; pdfGenerator.js (deferred, so later) reads the
// value when it stamps a report footer.
window.mekanikaBuildStamp = '';

window.mekanikaSetBuildStamp = function (stamp) {
    window.mekanikaBuildStamp = stamp || '';
};

// ---- scroll to the results --------------------------------------------------
// Every calculator is one page with two views: the input form, then the results in
// its place. Pressing Calculate at the bottom of a long form swapped the view and
// left the scroll position where it was, so on gear-pair or torsion-spring the
// reader stayed looking at the middle of a results table with no idea the top had
// changed. Nothing in the app called scrollTo before this.
//
// The jump is INSTANT, not smooth, and that is deliberate on two counts. A smooth
// scroll is an animation that competes with the layout: the results are far taller
// than the form, and Chrome's scroll anchoring moved the position back down mid-flight
// - measured, the page ended up at y = 3966 having started at 1533. It is also simply
// not honoured everywhere; in the embedded browser the request was dropped and the page
// never moved at all, while an instant scroll landed every time. And what is happening
// here is a view being replaced wholesale, which reads as a page change rather than as
// travel across one page.
//
// Called twice: once now, once after two frames, so that a layout which settles after
// the first call cannot leave the reader half way down.
window.mekanikaScrollToTop = function () {
    var go = function () {
        try {
            window.scrollTo({ top: 0, left: 0, behavior: 'auto' });
        } catch (e) {
            window.scrollTo(0, 0);
        }
    };

    go();

    if (window.requestAnimationFrame) {
        requestAnimationFrame(function () { requestAnimationFrame(go); });
    }
};


// ---- reachable scroll boxes --------------------------------------------------
// On a phone .results-table becomes its own horizontal scroll box, which is what
// keeps the page itself from going sideways. The side effect was that the right-hand
// columns could only be reached by touch: a scrollable region with no focusable
// content is unreachable from a keyboard, and axe reports one
// scrollable-region-focusable violation per table.
//
// tabindex is added HERE rather than in the markup for two reasons: the tables are
// written out by fourteen pages, and - more importantly - only the ones that actually
// overflow should become tab stops. On a desktop nothing overflows, so nothing gains
// one. Called when a results view appears, and again on resize, because rotating a
// phone changes the answer.
//
// No role="region". A <table> with role="region" is no longer a table to a screen
// reader, which costs more than the label gains; the tabindex alone satisfies the
// rule, and aria-label names the table in its own right.
function mekanikaTagOne(table) {
    var overflows = table.scrollWidth > table.clientWidth + 1;

    if (!overflows) {
        if (table.getAttribute('data-mk-scroll') === '1') {
            table.removeAttribute('tabindex');
            table.removeAttribute('data-mk-scroll');
        }
        return;
    }

    table.setAttribute('tabindex', '0');
    table.setAttribute('data-mk-scroll', '1');

    if (!table.hasAttribute('aria-label')) {
        var card = table.closest('.card');
        var head = card ? card.querySelector('.card-header h2') : null;
        var name = head ? head.textContent.trim() : '';
        table.setAttribute('aria-label', name
            ? name + ' - scrollable table, use the arrow keys'
            : 'Scrollable table, use the arrow keys');
    }
}

window.mekanikaTagScrollableTables = function () {
    try {
        document.querySelectorAll('.results-table').forEach(mekanikaTagOne);
    } catch (e) { /* never worth throwing out of a render */ }
};

(function () {
    var timer = null;
    window.addEventListener('resize', function () {
        if (timer) clearTimeout(timer);
        timer = setTimeout(window.mekanikaTagScrollableTables, 200);
    });
})();

// ---- the mobile drawer's focus ----------------------------------------------
// app.css takes the closed drawer out of the tab order with visibility:hidden. These
// are the other two halves a drawer owes a keyboard: focus goes INTO it when it opens
// and comes BACK to the button when it closes, and Escape closes it.
//
// Escape is handled by clicking the toggle button rather than by calling back into
// .NET: the button already owns the open/closed state, so one path sets it and the
// re-render brings us back here with the new value. Nothing to keep in sync.
var mekanikaNavEscape = null;

window.mekanikaNavOpened = function (open) {
    var toggle = document.querySelector('.nav-toggle');
    var nav = document.getElementById('main-nav');

    if (mekanikaNavEscape) {
        document.removeEventListener('keydown', mekanikaNavEscape);
        mekanikaNavEscape = null;
    }

    if (!open) {
        // Only pull focus back if it is still inside the drawer - a visitor who
        // clicked the backdrop or followed a link has moved on, and yanking focus
        // to the menu button then would be the rudest possible response.
        if (toggle && nav && nav.contains(document.activeElement)) toggle.focus();
        return;
    }

    if (nav) {
        var first = nav.querySelector('a, button, [tabindex]:not([tabindex="-1"])');
        if (first) first.focus();
    }

    mekanikaNavEscape = function (e) {
        if (e.key !== 'Escape' && e.key !== 'Esc') return;
        if (toggle) toggle.click();
    };
    document.addEventListener('keydown', mekanikaNavEscape);
};

// ---- the drawing beside the input fields -------------------------------------
// Shared/InputDrawing.razor draws the part; whatever in it belongs to a field carries
// data-field="<the field's id>" and data-note="<one sentence>". While a field has the
// focus or the pointer, its dimension is marked and the sentence is shown under the
// drawing. A click on the dimension goes to the field. data-goto marks a dimension that
// follows from a field: a click goes there too, but the field does not mark it. A part that
// belongs to several fields names them all, with blanks between the ids.
//
// One set of listeners on the document, because Blazor builds and drops the forms. The
// class lives on elements Blazor owns, but it only rewrites a class that it changes itself.
(function () {
    // Only on the form: with the results the same drawing has no fields to point at.
    var PARTS = '.form-grid .input-drawing [data-field], .form-grid .input-drawing [data-goto]';

    // What belongs to the field id, or the one part under the pointer.
    function mark(id, only) {
        document.querySelectorAll('.form-grid .input-drawing').forEach(function (drawing) {
            var note = '';
            drawing.querySelectorAll('[data-field], [data-goto]').forEach(function (part) {
                var on = only ? part === only : !!id && part.hasAttribute('data-field') && ids(part).includes(id);
                part.classList.toggle('is-active', on);
                if (on) note = part.getAttribute('data-note') || note;
            });
            var line = drawing.querySelector('[data-drawing-note]');
            if (line) line.textContent = note;
        });
    }

    function ids(part) {
        return (part.getAttribute('data-field') || part.getAttribute('data-goto') || '').split(' ');
    }

    function focused() {
        var el = document.activeElement;
        return el && el.closest('.form-grid') ? el.id : '';
    }

    // The dimension under the pointer, or the field the pointer is in.
    function under(target) {
        if (!target.closest) return null;
        var part = target.closest(PARTS);
        if (part) return { part: part };
        if (!target.closest('.form-grid')) return null;
        var field = target.closest('input[id], select[id]');
        if (!field) {
            var group = target.closest('.part-row, .form-group');
            field = group && group.querySelector('input[id], select[id]');
        }
        return field ? { id: field.id } : null;
    }

    document.addEventListener('focusin', function () {
        if (document.querySelector('.form-grid .input-drawing')) mark(focused());
    });

    // A new value can change the drawing and its sentence (the end type of a spring does).
    document.addEventListener('change', function () {
        if (document.querySelector('.form-grid .input-drawing')) requestAnimationFrame(function () { mark(focused()); });
    });

    document.addEventListener('pointerover', function (e) {
        if (!document.querySelector('.form-grid .input-drawing')) return;
        var hit = under(e.target);
        mark(hit ? hit.id : focused(), hit && hit.part);
    });

    document.addEventListener('click', function (e) {
        var part = e.target.closest && e.target.closest(PARTS);
        if (part) window.mekanikaGoToField(ids(part)[0]);
    });

    // A field inside a folded part is unfolded first: by its own button, so that the page knows.
    window.mekanikaGoToField = function (id) {
        var field = document.getElementById(id);
        if (!field) return;
        var folded = field.closest('[hidden]');
        var button = folded && document.querySelector('[aria-controls="' + folded.id + '"]');
        if (!button) { field.focus(); return; }
        button.click();
        requestAnimationFrame(function () { field.focus(); });
    };
})();
