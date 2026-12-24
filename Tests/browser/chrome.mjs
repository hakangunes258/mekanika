// A small client for Chrome's own remote-control protocol (CDP), so the browser tests need
// no npm package: Node's WebSocket and the Chrome that is already installed are enough.

import { spawn } from 'node:child_process';
import { existsSync, mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

const CANDIDATES = [
    process.env.CHROME,
    '/usr/bin/google-chrome',
    '/usr/bin/chromium',
    'C:/Program Files/Google/Chrome/Application/chrome.exe',
    'C:/Program Files (x86)/Google/Chrome/Application/chrome.exe',
    'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe',
    '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome'
];

export async function launchChrome() {
    const exe = CANDIDATES.find(p => p && existsSync(p));
    if (!exe) throw new Error('Chrome was not found. Set CHROME to its full path.');

    // A profile of its own: the tests never touch the one the person at this computer uses.
    const profile = mkdtempSync(join(tmpdir(), 'mekanika-chrome-'));
    const child = spawn(exe, [
        '--headless=new', '--remote-debugging-port=0', `--user-data-dir=${profile}`,
        '--window-size=1280,900', '--no-first-run', '--no-default-browser-check', '--disable-extensions',
        '--disable-background-timer-throttling', '--disable-renderer-backgrounding',
        '--enable-unsafe-swiftshader',                       // WebGL without a graphics card
        ...(process.env.CI ? ['--no-sandbox'] : []),
        'about:blank'
    ], { stdio: ['ignore', 'ignore', 'pipe'] });

    // A test run that ends early must not leave a browser behind.
    process.on('exit', () => child.kill());

    const address = await new Promise((resolve, reject) => {
        let log = '';
        const timer = setTimeout(() => reject(new Error('Chrome did not start:\n' + log)), 30000);
        child.stderr.on('data', d => {
            log += d;
            const m = /DevTools listening on (ws:\S+)/.exec(log);
            if (m) { clearTimeout(timer); resolve(m[1]); }
        });
        child.on('exit', code => { clearTimeout(timer); reject(new Error(`Chrome ended with code ${code}:\n${log}`)); });
    });

    const socket = new WebSocket(address);
    await new Promise((resolve, reject) => { socket.onopen = resolve; socket.onerror = () => reject(new Error('No connection to Chrome')); });

    let id = 0;
    const waiting = new Map(), listeners = new Map();
    socket.onmessage = e => {
        const m = JSON.parse(e.data);
        if (m.id) {
            const w = waiting.get(m.id);
            waiting.delete(m.id);
            clearTimeout(w?.timer);
            m.error ? w?.reject(new Error(`${w.method}: ${m.error.message}`)) : w?.resolve(m.result);
        } else listeners.get(m.sessionId)?.(m.method, m.params);
    };
    const send = (method, params = {}, sessionId) => new Promise((resolve, reject) => {
        // A page that hangs, or was replaced while it was asked, never answers.
        const mine = ++id;
        const timer = setTimeout(() => { waiting.delete(mine); reject(new Error(`${method}: no answer from the page`)); }, 15000);
        waiting.set(mine, { resolve, reject, method, timer });
        socket.send(JSON.stringify({ id, method, params, sessionId }));
    });

    return {
        /** A tab with storage of its own, like a new visitor. */
        async newVisitor(downloads) {
            const { browserContextId } = await send('Target.createBrowserContext');
            await send('Browser.setDownloadBehavior', { behavior: 'allow', browserContextId, downloadPath: downloads });
            const tabs = [];
            return {
                async open(url) {
                    const tab = await openTab(send, listeners, browserContextId, url);
                    tabs.push(tab);
                    return tab;
                },
                tabs,
                close: () => send('Target.disposeBrowserContext', { browserContextId })
            };
        },
        async close() {
            const ended = new Promise(r => child.once('exit', r));
            await Promise.race([send('Browser.close').catch(() => { }), new Promise(r => setTimeout(r, 5000))]);
            await Promise.race([ended, new Promise(r => setTimeout(r, 5000))]);
            child.kill();
            try { rmSync(profile, { recursive: true, force: true, maxRetries: 5, retryDelay: 300 }); } catch { /* the system clears its temp folder */ }
        }
    };
}

async function openTab(send, listeners, browserContextId, url) {
    const { targetId } = await send('Target.createTarget', { url: 'about:blank', browserContextId });
    const { sessionId } = await send('Target.attachToTarget', { targetId, flatten: true });
    const call = (method, params) => send(method, params, sessionId);

    const tab = { errors: [], hosts: new Set() };
    listeners.set(sessionId, (method, p) => {
        if (method === 'Runtime.exceptionThrown')
            tab.errors.push(p.exceptionDetails.exception?.description ?? p.exceptionDetails.text);
        else if (method === 'Runtime.consoleAPICalled' && p.type === 'error')
            tab.errors.push(p.args.map(a => a.value ?? a.description ?? '').join(' '));
        else if (method === 'Log.entryAdded' && p.entry.level === 'error')
            tab.errors.push(`${p.entry.text} ${p.entry.url ?? ''}`);
        else if (method === 'Page.javascriptDialogOpening') {
            // The page stands still until somebody answers.
            tab.errors.push(`a message box: ${p.message}`);
            call('Page.handleJavaScriptDialog', { accept: true }).catch(() => { });
        }
        else if (method === 'Network.requestWillBeSent' && /^https?:/.test(p.request.url))
            tab.hosts.add(new URL(p.request.url).hostname);
    });
    for (const domain of ['Runtime', 'Log', 'Network', 'Page']) await call(`${domain}.enable`);

    /** Runs a function in the page and returns its result. */
    tab.run = async (fn, ...args) => {
        const r = await call('Runtime.evaluate', {
            expression: `(${fn})(...${JSON.stringify(args)})`, awaitPromise: true, returnByValue: true, userGesture: true
        });
        if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description ?? r.exceptionDetails.text);
        return r.result.value;
    };

    /** Waits until the function returns something true. */
    tab.until = async (what, fn, args = [], timeout = 20000) => {
        const end = Date.now() + timeout;
        let last;
        while (Date.now() < end) {
            // A page that is just being replaced cannot answer; the next round asks the new one.
            try { const v = await tab.run(fn, ...args); if (v) return v; last = undefined; } catch (e) { last = e; }
            await new Promise(r => setTimeout(r, 50));
        }
        throw new Error(`waited ${timeout / 1000} s for ${what}${last ? `: ${last.message}` : ''}`);
    };

    tab.width = width => width
        ? call('Emulation.setDeviceMetricsOverride', { width, height: 812, deviceScaleFactor: 1, mobile: true })
        : call('Emulation.clearDeviceMetricsOverride');
    tab.screenshot = async () => Buffer.from((await call('Page.captureScreenshot', { format: 'png' })).data, 'base64');
    tab.close = () => { listeners.delete(sessionId); return send('Target.closeTarget', { targetId }); };

    await call('Page.navigate', { url });
    return tab;
}
