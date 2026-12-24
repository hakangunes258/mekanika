// Serves the published site the way GitHub Pages does. The development server cannot stand in
// for it: it answers every address with index.html, which hides a broken deep link.

import { createServer } from 'node:http';
import { existsSync, readFileSync, statSync } from 'node:fs';
import { extname, join, normalize, sep } from 'node:path';

const TYPES = {
    '.html': 'text/html; charset=utf-8', '.js': 'text/javascript', '.css': 'text/css', '.json': 'application/json',
    '.svg': 'image/svg+xml', '.png': 'image/png', '.wasm': 'application/wasm', '.xml': 'text/xml'
};

export function serve(root) {
    root = normalize(root);
    const server = createServer((req, res) => {
        const path = decodeURIComponent(new URL(req.url, 'http://localhost').pathname);
        let file = normalize(join(root, path));
        if (file !== root && !file.startsWith(root.endsWith(sep) ? root : root + sep)) { res.writeHead(403); return res.end(); }

        if (existsSync(file) && statSync(file).isDirectory()) {
            // Pages sends a folder address without its slash to the one with it.
            if (!path.endsWith('/')) { res.writeHead(301, { Location: path + '/' }); return res.end(); }
            file = join(file, 'index.html');
        }
        const found = existsSync(file);
        if (!found) file = join(root, '404.html');
        res.writeHead(found ? 200 : 404, {
            'Content-Type': TYPES[extname(file)] ?? 'application/octet-stream',
            'Cache-Control': path.startsWith('/_framework/') ? 'max-age=600' : 'no-store'
        });
        res.end(readFileSync(file));
    });
    return new Promise(resolve => server.listen(0, 'localhost', () => resolve({
        url: `http://localhost:${server.address().port}`,
        close: () => { server.closeAllConnections(); server.close(); }
    })));
}
