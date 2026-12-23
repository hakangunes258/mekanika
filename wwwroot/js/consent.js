/*
    The visitor's analytics choice, and the only place Google Analytics is loaded.

    Nothing from Google Analytics is requested until the visitor accepts: gtag.js is
    not in index.html any more, it is added here. The same answer gates the events in
    analytics.js. Services/ConsentService.cs is the .NET side; Shared/ConsentBanner.razor
    asks the question and the privacy page lets it be changed.

    Advertising is not covered because there is none. AdSense was removed in Dec 2026: no
    ad was ever shown, and its script sent the full page address to doubleclick.net
    INCLUDING the #fragment - which on this site carries a shared calculation's inputs
    (#s=...) and, on the way back from sign-in, the session tokens. Do not add a
    third-party script to index.html without checking what it does with location.href.

    Loaded before analytics.js and before Blazor, without defer. Block comments only,
    and keep the line breaks - see seo.js for why.
*/

window.mekanikaConsent = (function () {
    const KEY = 'mekanika.consent';
    const GA_ID = 'G-ZKK6W37JVN';

    /* Holds the answer for this visit when storage is blocked. */
    let current = null;
    let loaded = false;

    try {
        const stored = localStorage.getItem(KEY);
        if (stored === 'granted' || stored === 'denied') current = stored;
    } catch (e) { }

    function loadAnalytics() {
        window['ga-disable-' + GA_ID] = false;
        if (loaded) return;
        loaded = true;

        window.dataLayer = window.dataLayer || [];
        window.gtag = function () { window.dataLayer.push(arguments); };
        window.gtag('consent', 'default', {
            analytics_storage: 'granted',
            ad_storage: 'denied',
            ad_user_data: 'denied',
            ad_personalization: 'denied'
        });
        window.gtag('js', new Date());
        window.gtag('config', GA_ID);

        const script = document.createElement('script');
        script.async = true;
        script.src = 'https://www.googletagmanager.com/gtag/js?id=' + GA_ID;
        document.head.appendChild(script);
    }

    /* Withdrawing has to undo as well as stop: the identifiers go too. */
    function clearAnalytics() {
        window['ga-disable-' + GA_ID] = true;

        try { localStorage.removeItem('ga_client_id'); } catch (e) { }
        try { sessionStorage.removeItem('ga_session_data'); } catch (e) { }

        const host = location.hostname;
        const domains = ['', '; domain=' + host, '; domain=.' + host.replace(/^www\./, '')];
        document.cookie.split(';')
            .map(function (c) { return c.split('=')[0].trim(); })
            .filter(function (name) { return /^(_ga|_gid|_gat|__gads|__gpi)/.test(name); })
            .forEach(function (name) {
                domains.forEach(function (domain) {
                    document.cookie = name + '=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/' + domain;
                });
            });
    }

    if (current === 'granted') loadAnalytics();

    return {
        /* 'granted', 'denied', or null when the visitor has not answered yet. */
        get: function () { return current; },

        set: function (granted) {
            current = granted ? 'granted' : 'denied';
            try { localStorage.setItem(KEY, current); } catch (e) { }
            if (granted) loadAnalytics(); else clearAnalytics();
        }
    };
})();
