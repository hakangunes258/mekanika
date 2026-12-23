/*
    Head tags of the current page, driven from Services/SeoService.cs.

    THIS FILE MUST KEEP ITS LINE BREAKS. It shipped once as a single line that still
    contained line comments, so the first one commented out the rest of the file and no
    page had its own tags for months. Never minify it; block comments only.
*/

window.mekanikaSetPageHead = function (head) {
    var set = function (attribute, name, content) {
        var selector = 'meta[' + attribute + '="' + name + '"]';
        var tag = document.head.querySelector(selector);
        if (!tag) {
            tag = document.createElement('meta');
            tag.setAttribute(attribute, name);
            document.head.appendChild(tag);
        }
        tag.setAttribute('content', content);
    };

    set('name', 'title', head.title);
    set('name', 'description', head.description);
    set('name', 'keywords', head.keywords);
    set('name', 'robots', head.url ? 'index, follow' : 'noindex');

    /* index.html writes the twitter tags with "property", so they are matched that way. */
    ['og', 'twitter'].forEach(function (network) {
        set('property', network + ':title', head.heading);
        set('property', network + ':description', head.description);
        set('property', network + ':url', head.url || location.origin + location.pathname);
    });

    var canonical = document.head.querySelector('link[rel="canonical"]');
    if (!head.url) {
        if (canonical) canonical.remove();
    } else {
        if (!canonical) {
            canonical = document.createElement('link');
            canonical.rel = 'canonical';
            document.head.appendChild(canonical);
        }
        canonical.href = head.url;
    }

    /* The structured data in the HTML file describes the page that was opened first. */
    document.head.querySelectorAll('script[data-page]').forEach(function (block) {
        if (block.dataset.page !== head.url) block.remove();
    });
};
