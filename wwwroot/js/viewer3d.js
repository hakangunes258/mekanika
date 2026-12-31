/*
 * Mekanika 3D geometry viewer
 * ---------------------------
 * Opens a full-screen viewer showing the geometry of a completed calculation.
 *
 * three.js is loaded LAZILY on first use - it is ~600 KB and must not be added
 * to the initial page load, which already carries the Blazor WASM runtime.
 *
 * Adding a new module means writing one entry in BUILDERS. Everything else
 * (scene, lighting, orbit controls, explode, transparency, legend, overlay UI)
 * is shared.
 *
 * A builder receives (THREE, p) where p is the parameter object sent from C#,
 * and returns:
 *   {
 *     title:   string shown bottom-right
 *     legend:  [{ color:'#rrggbb', label:'...' }]
 *     layers:  { name: THREE.Group }          added to the scene root
 *     explode: { name: [dx, dy, dz] }         offset applied when exploded
 *     ghosts:  [THREE.Material]               toggled by the transparency button
 *     camera:  { radius, target:[x,y,z], turn }   turn: how far the model is turned about Y at the start
 *     extra:   optional { label, states:[string], apply(stateIndex) }
 *   }
 */
window.mekanika3d = (function () {
    'use strict';

    const THREE_URL = 'https://cdnjs.cloudflare.com/ajax/libs/three.js/r128/three.min.js';
    // Pins the exact file. A new version needs a new hash, or the viewer will not open.
    const THREE_INTEGRITY = 'sha512-dLxUelApnYxpLt6K2iomGngnHO83iUvZytA3YjDUCjT0HDOHKXnVYdf3hU4JjM8uEhxf9nD1/ey98U3t2vZ0qQ==';

    let threeLoading = null;
    let session = null;   // live viewer state, null when closed

    // ---------------------------------------------------------------- loading

    function loadThree() {
        if (window.THREE) return Promise.resolve(window.THREE);
        if (threeLoading) return threeLoading;

        threeLoading = new Promise((resolve, reject) => {
            const s = document.createElement('script');
            s.src = THREE_URL;
            s.integrity = THREE_INTEGRITY;
            s.crossOrigin = 'anonymous';
            s.async = true;
            s.onload = () => window.THREE ? resolve(window.THREE)
                                          : reject(new Error('three.js loaded but THREE is undefined'));
            s.onerror = () => {
                threeLoading = null;
                reject(new Error('Could not load the 3D library. Check your connection and try again.'));
            };
            document.head.appendChild(s);
        });
        return threeLoading;
    }

    // ------------------------------------------------------------ shared CSS

    function injectStyles() {
        if (document.getElementById('mek3d-styles')) return;
        const css = `
.mek3d-overlay{position:fixed;inset:0;z-index:9000;background:#1a1d23;color:#e8ebf0;
  font-family:Inter,Arial,Helvetica,sans-serif;overflow:hidden}
.mek3d-canvas{position:absolute;inset:0}
.mek3d-ui{position:absolute;top:12px;left:12px;z-index:10;display:flex;flex-direction:column;gap:8px}
.mek3d-btn{background:#2b303a;border:1px solid #3d4450;color:#e8ebf0;padding:8px 12px;border-radius:8px;
  font-size:13px;cursor:pointer;text-align:left;min-width:190px;font-family:inherit}
.mek3d-btn:hover{background:#353c48}
.mek3d-btn.on{background:#2E5496;border-color:#4472C4}
.mek3d-close{position:absolute;top:12px;right:12px;z-index:11;background:#2b303a;border:1px solid #3d4450;
  color:#e8ebf0;width:38px;height:38px;border-radius:8px;font-size:20px;line-height:1;cursor:pointer}
.mek3d-close:hover{background:#c0392b;border-color:#e74c3c}
.mek3d-legend{position:absolute;top:60px;right:12px;z-index:10;background:rgba(30,34,42,.85);
  border:1px solid #3d4450;border-radius:8px;padding:10px 12px;font-size:12px;line-height:1.65;max-width:260px}
.mek3d-legend b{display:block;margin-bottom:4px}
.mek3d-sw{display:inline-block;width:12px;height:12px;border-radius:3px;margin-right:6px;vertical-align:-1px}
.mek3d-measure{position:absolute;left:12px;bottom:36px;z-index:10;display:none;
  background:rgba(30,34,42,.92);border:1px solid #4472C4;border-radius:8px;padding:10px 12px;
  font-size:12px;line-height:1.6;min-width:200px}
.mek3d-measure b{display:block;margin-bottom:6px;color:#FFD34D}
.mek3d-measure .row{display:flex;justify-content:space-between;gap:18px}
.mek3d-measure .row span:last-child{font-family:Consolas,monospace;color:#fff}
.mek3d-hint{position:absolute;bottom:10px;left:12px;z-index:10;font-size:11px;color:#8b93a1}
.mek3d-title{position:absolute;bottom:10px;right:12px;z-index:10;font-size:11px;color:#8b93a1;
  text-align:right;max-width:60vw}
.mek3d-msg{position:absolute;inset:0;display:flex;align-items:center;justify-content:center;
  flex-direction:column;gap:14px;font-size:14px;color:#b9c0cc;z-index:20;text-align:center;padding:24px}
.mek3d-spin{width:28px;height:28px;border:3px solid #3d4450;border-top-color:#4472C4;border-radius:50%;
  animation:mek3dspin .8s linear infinite}
@keyframes mek3dspin{to{transform:rotate(360deg)}}
@media (max-width:640px){
  .mek3d-btn{min-width:0;padding:7px 10px;font-size:12px}
  .mek3d-legend{display:none}
  .mek3d-title{display:none}
}`;
        const el = document.createElement('style');
        el.id = 'mek3d-styles';
        el.textContent = css;
        document.head.appendChild(el);
    }

    // ------------------------------------------------------- geometry helpers

    function makeHelpers(THREE) {
        const H = {};

        H.mat = (hex, o) => new THREE.MeshStandardMaterial(
            Object.assign({ color: hex, metalness: 0.55, roughness: 0.45 }, o || {}));

        H.ghost = (hex, opacity) => H.mat(hex, {
            metalness: 0.25, roughness: 0.6,
            transparent: true, opacity: opacity === undefined ? 0.28 : opacity,
            side: THREE.DoubleSide, depthWrite: false
        });

        /* A full annulus as a Shape (ri = 0 gives a solid disc). */
        H.annulus = function (ri, ro) {
            const s = new THREE.Shape();
            s.absarc(0, 0, ro, 0, Math.PI * 2, false);
            if (ri > 1e-4) {
                const hole = new THREE.Path();
                hole.absarc(0, 0, ri, 0, Math.PI * 2, true);
                s.holes.push(hole);
            }
            return s;
        };

        /* An annular SECTOR from a0 to a1 - used for cutaway views. */
        H.annulusSector = function (ri, ro, a0, a1) {
            const s = new THREE.Shape();
            s.absarc(0, 0, ro, a0, a1, false);
            if (ri > 1e-4) {
                s.absarc(0, 0, ri, a1, a0, true);
            } else {
                s.lineTo(0, 0);
            }
            s.closePath();
            return s;
        };

        /*
         * A shaft cross-section carrying `n` keyways of width b and depth t.
         * The keyway is a true notch in the profile, not a decal.
         */
        H.shaftWithKeyways = function (r, b, t, n) {
            const s = new THREE.Shape();
            const half = Math.min(b / 2, r * 0.98);
            const alpha = 2 * Math.asin(half / r);      // angular width of the slot
            const rFloor = Math.max(r - t, 0.05);       // keyway floor radius
            const step = (Math.PI * 2) / n;

            let first = true;
            for (let i = 0; i < n; i++) {
                const c = i * step;                      // slot centre angle
                const a0 = c + alpha / 2;                // arc starts after this slot
                const a1 = c + step - alpha / 2;         // and ends before the next

                if (first) { s.moveTo(Math.cos(a0) * r, Math.sin(a0) * r); first = false; }
                s.absarc(0, 0, r, a0, a1, false);

                // Walk into the next slot: down the wall, across the floor, back out.
                // The arc already ended on the near wall of the next slot, so walk
                // down that wall, across the floor, and back out to the far wall.
                const nc = c + step;
                const w1 = { x: Math.cos(nc + alpha / 2) * r, y: Math.sin(nc + alpha / 2) * r };
                const dirX = Math.cos(nc), dirY = Math.sin(nc);
                const tanX = -dirY, tanY = dirX;
                s.lineTo(dirX * rFloor - tanX * half, dirY * rFloor - tanY * half);
                s.lineTo(dirX * rFloor + tanX * half, dirY * rFloor + tanY * half);
                s.lineTo(w1.x, w1.y);
            }
            s.closePath();
            return s;
        };

        /*
         * Extrude a Shape along the X axis (the shaft axis in every module here)
         * and centre it on the origin.
         */
        H.prism = function (shape, length, material, curveSegments, steps) {
            const g = new THREE.ExtrudeGeometry(shape, {
                depth: length, bevelEnabled: false,
                curveSegments: curveSegments || 64, steps: steps || 1
            });
            g.translate(0, 0, -length / 2);
            g.rotateY(Math.PI / 2);                    // extrusion axis Z -> X
            const m = new THREE.Mesh(g, material);
            m.castShadow = true; m.receiveShadow = true;
            return m;
        };

        H.box = function (sx, sy, sz, material) {
            const m = new THREE.Mesh(new THREE.BoxGeometry(sx, sy, sz), material);
            m.castShadow = true; m.receiveShadow = true;
            return m;
        };

        /*
         * Surface of revolution about the X axis, for parts whose radius varies
         * along the axis (tapers, shoulders, stepped shafts) - `prism` cannot do
         * these because it extrudes one constant cross-section.
         *
         * `profile` is the closed meridian as [[axial, radius], ...]. When the
         * sweep is partial the two open ends are capped with flat faces so the
         * cutaway reads as solid material rather than a hollow shell.
         *
         * Pass a DoubleSide material - the cut faces are single quads and would
         * otherwise vanish when viewed from behind.
         */
        H.lathe = function (profile, phiStart, phiLen, material, seg) {
            const grp = new THREE.Group();

            // LatheGeometry takes Vector2(radius, axial) and revolves about Y;
            // rotating -90 deg about Z lands the axis on X like every other part.
            // A corner needs its point twice: normals are averaged over a shared one, which
            // shades a square shoulder as if it were round. Points along an arc stay shared.
            const n = profile.length, pts = [];
            const turn = i => {
                const a = profile[(i + n - 1) % n], b = profile[i % n], c = profile[(i + 1) % n];
                const u = Math.atan2(b[1] - a[1], b[0] - a[0]), v = Math.atan2(c[1] - b[1], c[0] - b[0]);
                return Math.abs(Math.atan2(Math.sin(v - u), Math.cos(v - u)));
            };
            for (let i = 0; i <= n; i++) {                  // back to the first one closes the meridian
                const q = profile[i % n], sharp = i > 0 && i < n && turn(i) > 0.45;
                for (let k = 0; k < (sharp ? 2 : 1); k++) pts.push(new THREE.Vector2(Math.max(q[1], 0), q[0]));
            }

            const g = new THREE.LatheGeometry(pts, seg || 72, phiStart, phiLen);
            g.rotateZ(-Math.PI / 2);
            const m = new THREE.Mesh(g, material);
            m.castShadow = true; m.receiveShadow = true;
            grp.add(m);

            if (phiLen < Math.PI * 2 - 1e-4) {
                const shape = new THREE.Shape();
                profile.forEach((p, i) => i === 0 ? shape.moveTo(p[0], p[1])
                                                  : shape.lineTo(p[0], p[1]));
                shape.closePath();
                // Local X stays axial; local Y must point along the radial
                // direction at angle a, which is (0, -sin a, cos a).
                [phiStart, phiStart + phiLen].forEach(a => {
                    const face = new THREE.Mesh(new THREE.ShapeGeometry(shape), material);
                    face.rotation.x = Math.PI / 2 + a;
                    grp.add(face);
                });
            }
            return grp;
        };

        /* Cylinder whose axis lies along X. */
        H.cylX = function (r, len, material, seg) {
            const m = new THREE.Mesh(new THREE.CylinderGeometry(r, r, len, seg || 48), material);
            m.rotation.z = Math.PI / 2;
            m.castShadow = true; m.receiveShadow = true;
            return m;
        };

        /*
         * Helical spring as a swept tube, axis along X.
         * Dead (ground) end coils are laid flat so closed-ground ends read correctly.
         */
        H.helix = function (meanRadius, wireR, length, totalCoils, deadCoils, material) {
            const pts = [];
            const N = Math.max(160, Math.round(totalCoils * 36));
            const active = Math.max(totalCoils - 2 * deadCoils, 0.1);

            for (let i = 0; i <= N; i++) {
                const c = totalCoils * (i / N);             // coil number along the wire
                let f;                                       // axial fraction 0..1
                if (c <= deadCoils) f = 0;
                else if (c >= totalCoils - deadCoils) f = 1;
                else f = (c - deadCoils) / active;

                const ang = 2 * Math.PI * c;
                pts.push(new THREE.Vector3(
                    -length / 2 + f * length,
                    Math.cos(ang) * meanRadius,            // cos, sin: wound right hand
                    Math.sin(ang) * meanRadius));
            }
            const curve = new THREE.CatmullRomCurve3(pts);
            // 20 radial facets keep adjacent-face angle (18 deg) below the edge
            // threshold, so EdgesGeometry does not draw longitudinal seams along
            // the wire - the tube stays smooth and does not flood the snap list.
            const g = new THREE.TubeGeometry(curve, N, wireR, 20, false);
            const m = new THREE.Mesh(g, material);
            m.castShadow = true; m.receiveShadow = true;
            return m;
        };

        /* Turns an extruded part about X in proportion to x. A positive rate is a right-hand helix. */
        H.twist = function (geometry, radPerMm) {
            if (Math.abs(radPerMm) < 1e-12) return;
            const pos = geometry.attributes.position;
            for (let i = 0; i < pos.count; i++) {
                const px = pos.getX(i), py = pos.getY(i), pz = pos.getZ(i);
                const t = px * radPerMm, ct = Math.cos(t), st = Math.sin(t);
                pos.setXYZ(i, px, py * ct - pz * st, py * st + pz * ct);
            }
            pos.needsUpdate = true;
            geometry.computeVertexNormals();
        };

        /* Points to a Shape, with other outlines or circles { x, y, r } cut out of it. */
        H.polygon = function (points, holes) {
            const s = new THREE.Shape(points.map(q => new THREE.Vector2(q[0], q[1])));
            (holes || []).forEach(h => {
                const path = new THREE.Path();
                if (Array.isArray(h)) path.setFromPoints(h.map(q => new THREE.Vector2(q[0], q[1])));
                else path.absarc(h.x || 0, h.y || 0, h.r, 0, Math.PI * 2, true);
                s.holes.push(path);
            });
            return s;
        };

        H.circle = (r, n) => Array.from({ length: n || 96 }, (_, i) => {
            const a = i * 2 * Math.PI / (n || 96);
            return [r * Math.cos(a), r * Math.sin(a)];
        });

        /*
         * Outline of z teeth between the radii rf and ra. psi(r) is half the angle a tooth takes at
         * the radius r; the first tooth stands at the angle `phase`. The space of an internal gear
         * has the same outline as a tooth, so a ring uses this as its hole.
         */
        H.toothed = function (z, rf, ra, psi, phase) {
            const pts = [], N = 8, step = Math.PI * 2 / z;
            const half = r => Math.max(psi(r), 0);
            const go = (r, a) => pts.push([Math.cos(a) * r, Math.sin(a) * r]);
            const arc = (r, a0, a1) => {                    // the end points are there already
                const n = Math.floor((a1 - a0) / 0.06);
                for (let k = 1; k <= n; k++) go(r, a0 + (a1 - a0) * k / (n + 1));
            };
            for (let i = 0; i < z; i++) {
                const c = (phase || 0) + i * step;
                for (let k = 0; k <= N; k++) { const r = rf + (ra - rf) * k / N; go(r, c - half(r)); }
                arc(ra, c - half(ra), c + half(ra));
                for (let k = half(ra) > 1e-6 ? N : N - 1; k >= 0; k--) { const r = rf + (ra - rf) * k / N; go(r, c + half(r)); }
                arc(rf, c + half(rf), c + step - half(rf));
            }
            return pts;
        };

        /*
         * Half tooth angle of an involute tooth: psi(r) = s_t/d + inv(alpha_t) - inv(alpha_r).
         * Below the base circle there is no involute, and psi keeps its value there, which draws a
         * radial flank down to the root instead of the fillet the tool leaves.
         */
        H.involute = function (mn, alphaDeg, betaDeg, z, x) {
            const b = betaDeg * Math.PI / 180, an = alphaDeg * Math.PI / 180;
            const at = Math.atan(Math.tan(an) / Math.cos(b)), d = mn * z / Math.cos(b);
            return H.involuteFrom(mn * (Math.PI / 2 + 2 * x * Math.tan(an)) / Math.cos(b), d, d * Math.cos(at));
        };
        H.involuteFrom = function (thickness, d, db) {
            const inv = r => { const a = Math.acos(Math.min(1, db / 2 / r)); return Math.tan(a) - a; };
            return r => thickness / d + inv(d / 2) - inv(Math.max(r, db / 2));
        };

        /* A plain toothed wheel in the middle of its face, with its bore. */
        H.gear = function (g, material) {
            const shape = H.polygon(H.toothed(g.z, g.df / 2, g.da / 2, H.involute(g.mn, g.alpha, g.beta, g.z, g.x), g.phase),
                                    g.bore > 0 ? [{ r: g.bore / 2 }] : []);
            const m = H.prism(shape, g.b, material, 48, Math.abs(g.beta) > 0.01 ? Math.max(8, Math.round(g.b / 2)) : 1);
            H.twist(m.geometry, (g.hand || 1) * Math.tan(g.beta * Math.PI / 180) / (g.d / 2));
            return m;
        };

        /* Round wire along a line of points, closed at both ends. */
        H.tube = function (points, r, material) {
            const grp = new THREE.Group();
            const curve = new THREE.CatmullRomCurve3(points.map(q => new THREE.Vector3(q[0], q[1], q[2])));
            const m = new THREE.Mesh(new THREE.TubeGeometry(curve, Math.max(60, points.length), r, 20, false), material);
            m.castShadow = true; m.receiveShadow = true;
            grp.add(m);
            [0, 1].forEach(t => {
                const cap = new THREE.Mesh(new THREE.CircleGeometry(r, 20), material);
                cap.position.copy(curve.getPointAt(t));
                cap.lookAt(curve.getPointAt(t).add(curve.getTangentAt(t).multiplyScalar(t ? 1 : -1)));
                grp.add(cap);
            });
            return grp;
        };

        /* External right-hand thread from x = 0 to -length. A picture of a thread: straight flanks, no radii. */
        H.thread = function (d, d3, pitch, length, material) {
            if (length / pitch > 90) return H.at(H.cylX(d / 2, length, material), -length / 2);
            const rows = Math.max(2, Math.ceil(length / pitch * 8)), cols = 32, pos = [], idx = [];
            for (let i = 0; i <= rows; i++) {
                const x = -length * i / rows;
                for (let j = 0; j <= cols; j++) {
                    const a = 2 * Math.PI * j / cols, turn = x / pitch - j / cols;
                    const t = Math.abs(2 * (turn - Math.floor(turn)) - 1);
                    const r = d3 / 2 + (d - d3) / 2 * Math.min(1, Math.max(0, (t - 0.15) / 0.7));
                    pos.push(x, Math.cos(a) * r, Math.sin(a) * r);
                }
            }
            const w = cols + 1;
            for (let i = 0; i < rows; i++) for (let j = 0; j < cols; j++) {
                const a = i * w + j;
                idx.push(a, a + w, a + 1, a + 1, a + w, a + w + 1);
            }
            pos.push(-length, 0, 0);
            for (let j = 0; j < cols; j++) idx.push(rows * w + j, (rows + 1) * w, rows * w + j + 1);
            const g = new THREE.BufferGeometry();
            g.setAttribute('position', new THREE.Float32BufferAttribute(pos, 3));
            g.setIndex(idx);
            g.computeVertexNormals();
            const m = new THREE.Mesh(g, material);
            m.userData.noEdges = true;                     // hundreds of flanks would swamp the snapping
            return m;
        };

        /* Moves a part along the axis and gives it back. */
        H.at = (part, x, y, z) => { part.position.set(x, y || 0, z || 0); return part; };

        /* Hexagon across flats s, one flat up. */
        H.hexagon = s => Array.from({ length: 6 }, (_, i) => {
            const a = i * Math.PI / 3;
            return [s / Math.sqrt(3) * Math.cos(a), s / Math.sqrt(3) * Math.sin(a)];
        });

        /*
         * A screw along X: the head stands on x = 0 and points to +X, the end is at -length.
         * o: { d, pitch, s, k, dw, socket, length, thread }, thread being the length that carries one.
         */
        H.screw = function (o, material) {
            const g = new THREE.Group(), d3 = o.d - 1.2269 * o.pitch;
            if (o.socket) {
                g.add(H.at(H.prism(H.annulus(0, o.dw / 2), o.k / 2, material), o.k / 4));
                g.add(H.at(H.prism(H.polygon(H.circle(o.dw / 2), [H.hexagon(o.s)]), o.k / 2, material), o.k * 0.75));
            } else {
                g.add(H.at(H.prism(H.polygon(H.hexagon(o.s)), o.k, material), o.k / 2));
            }
            const thread = Math.min(Math.max(o.thread, 0), o.length), shank = o.length - thread;
            if (shank > 1e-6) g.add(H.at(H.cylX(o.d / 2, shank, material), -shank / 2));
            if (thread > 1e-6) g.add(H.at(H.thread(o.d, d3, o.pitch, thread, material), -shank));
            return g;
        };

        H.nut = (d, s, m, material) => H.prism(H.polygon(H.hexagon(s), [{ r: d / 2 }]), m, material);

        /* An arrow that ends at `to`. */
        H.arrow = function (to, dir, length, material) {
            const v = new THREE.Vector3(dir[0], dir[1], dir[2]).normalize(), g = new THREE.Group(), r = length * 0.035;
            const stem = new THREE.Mesh(new THREE.CylinderGeometry(r, r, length * 0.72, 16), material);
            const tip = new THREE.Mesh(new THREE.ConeGeometry(r * 3, length * 0.28, 24), material);
            stem.position.y = -length * 0.64; tip.position.y = -length * 0.14;
            g.add(stem, tip);
            g.quaternion.setFromUnitVectors(new THREE.Vector3(0, 1, 0), v);
            g.position.set(to[0], to[1], to[2]);
            g.traverse(o => { o.userData.noEdges = true; });
            return g;
        };

        /*
         * A rolling bearing from its bore, outside diameter and width. Rolling elements and races are
         * in usual proportions, because a catalogue does not give them. The rings are cut open towards
         * the viewer unless `whole` is set; the rolling elements never are.
         */
        H.bearing = function (o, mat) {
            const { kind, d, D, B } = o, dm = (d + D) / 2, section = (D - d) / 2;
            const phi = o.whole ? Math.PI * 2 : Math.PI * 1.5;
            const inner = new THREE.Group(), outer = new THREE.Group(), rolling = new THREE.Group();
            const ring = (grp, profile) => grp.add(H.lathe(profile, 0, phi, mat.ring));
            const place = (part, i, n) => {
                const holder = new THREE.Group();
                holder.add(part);
                holder.rotation.x = 2 * Math.PI * (i + 0.5) / n;
                rolling.add(holder);
            };
            const ri = d / 2, ro = D / 2, h = B / 2;

            if (kind === 'ball' || kind === 'angular' || kind === 'selfaligning') {
                const rows = kind === 'selfaligning' ? 2 : 1;
                const Dw = Math.min(0.62 * section, rows === 2 ? 0.42 * B : 0.72 * B), rg = 0.52 * Dw;
                const low = dm / 2 - 0.2 * Dw, high = dm / 2 + 0.2 * Dw;
                const xs = rows === 2 ? [-0.24 * B, 0.24 * B] : [0];
                // Groove of radius rg around the ball, between the two heights of its shoulders.
                const groove = (x, side, from, to) => {
                    const a = s => Math.asin(Math.min(1, Math.abs(s - dm / 2) / rg));
                    const a0 = Math.PI - a(from), a1 = a(to), out = [];
                    for (let k = 0; k <= 14; k++) { const t = a0 + (a1 - a0) * k / 14; out.push([x + rg * Math.cos(t), dm / 2 + side * rg * Math.sin(t)]); }
                    return out;
                };
                // An angular contact bearing lacks one shoulder on each ring, on opposite sides.
                const cut = kind === 'angular' ? 0.36 * Dw : 0.2 * Dw;
                const lowCut = dm / 2 - cut, highCut = dm / 2 + cut;
                const inside = xs.reduce((l, x) => l.concat(groove(x, -1, low, lowCut)), []);
                ring(inner, [[-h, ri], [-h, low], ...inside, [h, lowCut], [h, ri]]);
                if (rows === 2) {                          // one spherical race for both rows
                    const R = Math.hypot(0.24 * B, dm / 2) + rg, arc = [];
                    for (let k = 0; k <= 16; k++) { const x = -h + B * k / 16; arc.push([x, Math.sqrt(R * R - x * x)]); }
                    ring(outer, [[-h, ro], ...arc, [h, ro]]);
                } else {
                    ring(outer, [[-h, ro], [-h, highCut], ...groove(0, 1, highCut, high), [h, high], [h, ro]]);
                }
                const n = Math.max(5, Math.floor(Math.PI * dm / (1.28 * Dw)));
                const ball = new THREE.SphereGeometry(Dw / 2, 28, 20);
                xs.forEach(x => { for (let i = 0; i < n; i++) place(H.at(new THREE.Mesh(ball, mat.rolling), x, dm / 2), i, n); });
                rolling.traverse(m => { m.userData.noEdges = true; });
                if (kind === 'angular' && o.angle > 0 && mat.line) {
                    // The line of contact on both cut faces: from the high shoulder of one ring to that of the other.
                    const a = o.angle * Math.PI / 180, l = 1.9 * section;
                    [0, Math.PI / 2].forEach(turn => {
                        const bar = new THREE.Mesh(new THREE.CylinderGeometry(Dw * 0.035, Dw * 0.035, l, 12), mat.line);
                        bar.rotation.z = -a; bar.position.y = dm / 2; bar.userData.noEdges = true;
                        const holder = new THREE.Group();
                        holder.add(bar); holder.rotation.x = turn;
                        rolling.add(holder);
                    });
                }
                return { inner, outer, rolling, count: n * rows };
            }

            if (kind === 'tapered') {
                const a = (o.angle || 12) * Math.PI / 180, half = 2 * Math.PI / 180;
                const tilt = a - half, Dw = 0.46 * section, L = 0.62 * B;
                const at = (x, side) => dm / 2 + x * Math.tan(tilt + side * half) + side * Dw / 2 / Math.cos(tilt);
                const e = 0.5 * L * Math.cos(tilt), rib = at(e, -1) + 0.3 * Dw;
                ring(inner, [[-h, ri], [-h, Math.max(at(-h, -1), ri + 0.06 * section)], [e * 1.06, at(e * 1.06, -1)], [e * 1.06, rib], [h, rib], [h, ri]]);
                ring(outer, [[-0.86 * h, ro], [-0.86 * h, at(-0.86 * h, 1)], [0.8 * h, Math.min(at(0.8 * h, 1), ro - 0.04 * section)], [0.8 * h, ro]]);
                const n = Math.max(8, Math.floor(Math.PI * dm / (1.2 * Dw))), spread = L / 2 * Math.tan(half);
                for (let i = 0; i < n; i++) {
                    const m = new THREE.Mesh(new THREE.CylinderGeometry(Dw / 2 + spread, Dw / 2 - spread, L, 28), mat.rolling);
                    m.rotation.z = -Math.PI / 2 + tilt;
                    place(H.at(m, 0, dm / 2), i, n);
                }
                return { inner, outer, rolling, count: n };
            }

            // Cylindrical rollers. Which ring carries the ribs is what the letters in front of the number say.
            const Dw = Math.min(0.5 * section, 0.7 * B), L = Math.min(0.62 * B, 1.3 * Dw), e = L / 2 * 1.04;
            const race = [dm / 2 - Dw / 2, dm / 2 + Dw / 2], rib = 0.26 * Dw, type = o.ribs || 'NU';
            const profile = (bottom, r, sign, left, right) => {
                const pts = [[-h, bottom]];
                if (left) pts.push([-h, r + sign * rib], [-e, r + sign * rib], [-e, r]); else pts.push([-h, r]);
                if (right) pts.push([e, r], [e, r + sign * rib], [h, r + sign * rib]); else pts.push([h, r]);
                pts.push([h, bottom]);
                return pts;
            };
            ring(inner, profile(ri, race[0], 1, type === 'N' || type === 'NUP', type !== 'NU'));
            ring(outer, profile(ro, race[1], -1, type !== 'N', type !== 'N'));
            const n = Math.max(6, Math.floor(Math.PI * dm / (1.25 * Dw)));
            for (let i = 0; i < n; i++) place(H.at(H.cylX(Dw / 2, L, mat.rolling, 32), 0, dm / 2), i, n);
            return { inner, outer, rolling, count: n };
        };

        return H;
    }

    // -------------------------------------------------------------- builders

    const BUILDERS = {};

    /* ---------------------------------------------------- interference fit */
    BUILDERS['interference-fit'] = function (THREE, p, H) {
        const d = num(p.d, 50), L = num(p.L, 40);
        const di = num(p.di, 0), Da = Math.max(num(p.Da, d * 1.6), d * 1.05);

        const rs = d / 2, ri = di / 2, ra = Da / 2;
        const shaftLen = L * 2.4;

        const mShaft = H.mat(0x9EA3AB, { metalness: 0.85, roughness: 0.3 });
        const mHub = H.mat(0x4CB38C, { metalness: 0.35, roughness: 0.55 });
        const mFace = H.mat(0xE8674C, { metalness: 0.4, roughness: 0.5,
                                        emissive: 0x3a1109, emissiveIntensity: 0.5 });

        const gShaft = new THREE.Group(), gHub = new THREE.Group(), gFace = new THREE.Group();

        // Cut away the quarter that faces the default camera, so the joint is
        // open to the viewer the moment it opens. H.prism maps shape angle 0 to
        // world -Z, so keeping [pi, 2.5pi] removes the +Y/+Z quadrant.
        const A0 = Math.PI, A1 = Math.PI * 2.5;
        gShaft.add(H.prism(H.annulusSector(ri, rs, A0, A1), shaftLen, mShaft));
        gHub.add(H.prism(H.annulusSector(rs, ra, A0, A1), L, mHub));

        // The interference itself is microns - far too small to draw. Show the
        // contact surface as a highlighted band instead of faking a gap.
        //
        // CylinderGeometry sweeps its own theta about Y. rotateZ(pi/2) followed by
        // rotateY(pi) lands it on the X axis with the SAME angular convention that
        // H.prism uses, so the band's opening lines up with the cutaway. Rotating
        // the mesh by z=+pi/2 alone leaves it 90 degrees out, which put the
        // highlight over solid material and left the exposed interface bare.
        const faceGeom = new THREE.CylinderGeometry(rs * 1.004, rs * 1.004, L, 64, 1, true,
                                                    A0, A1 - A0);
        faceGeom.rotateZ(Math.PI / 2);
        faceGeom.rotateY(Math.PI);
        const faceMesh = new THREE.Mesh(faceGeom, mFace);
        faceMesh.userData.noEdges = true;   // highlight band, not a real part
        gFace.add(faceMesh);

        const pr = num(p.pressure, 0);
        return {
            title: `Ø${fmt(d)} × ${fmt(L)} mm joint · hub Ø${fmt(Da)}` +
                   (di > 0 ? ` · hollow shaft Ø${fmt(di)}` : ' · solid shaft') +
                   (pr > 0 ? ` · p = ${fmt(pr)} MPa` : ''),
            legend: [
                { color: '#9EA3AB', label: 'Shaft' },
                { color: '#4CB38C', label: 'Hub' },
                { color: '#E8674C', label: 'Contact interface (p = ' + fmt(pr) + ' MPa)' }
            ],
            layers: { shaft: gShaft, hub: gHub, face: gFace },
            explode: { hub: [0, 0, 0], shaft: [-L * 1.5, 0, 0] },
            ghosts: [mHub],
            camera: { radius: Math.max(Da * 3.2, 180), target: [0, 0, 0] }
        };
    };

    /* ------------------------------------------------------------ taper fit */
    BUILDERS['taper-fit'] = function (THREE, p, H) {
        const L = num(p.L, 40);
        const dm = num(p.dm, 50);
        const ratio = num(p.ratio, 10);

        // Fall back to deriving the end diameters from the taper ratio if the
        // engine did not supply them: taper = (D_large - D_small) / L = 1/ratio,
        // so each end sits L/(2*ratio) either side of the mean diameter.
        const dL = num(p.dLarge, dm + L / (2 * ratio));
        const dS = num(p.dSmall, dm - L / (2 * ratio));

        const rL = Math.max(dL, dS) / 2;
        const rS = Math.min(dL, dS) / 2;
        const ri = num(p.di, 0) / 2;
        const Ra = Math.max(num(p.Da, dm * 1.7) / 2, rL * 1.15);

        // Keep three quarters of the revolution; the missing quadrant is the one
        // facing the default camera, so the taper interface is visible.
        const PHI0 = 0, PHILEN = Math.PI * 1.5;

        const mShaft = H.mat(0x9EA3AB, { metalness: 0.85, roughness: 0.3,
                                         side: THREE.DoubleSide });
        const mHub = H.mat(0x4CB38C, { metalness: 0.35, roughness: 0.55,
                                       side: THREE.DoubleSide });
        const mFace = H.mat(0xE8674C, { metalness: 0.4, roughness: 0.5,
                                        side: THREE.DoubleSide,
                                        emissive: 0x3a1109, emissiveIntensity: 0.5 });

        // Shaft: cylindrical body, the tapered seat, then a smaller stub.
        // Large end at -X so the hub drives on from the small end (+X).
        const ext = L * 0.5;
        const x0 = -L / 2 - ext, x1 = -L / 2, x2 = L / 2, x3 = L / 2 + ext;
        const shaftProfile = [
            [x0, rL], [x1, rL], [x2, rS], [x3, rS], [x3, ri], [x0, ri]
        ];

        // Hub: bore follows the cone, outside is cylindrical.
        const hubProfile = [
            [x1, rL], [x2, rS], [x2, Ra], [x1, Ra]
        ];

        const gShaft = new THREE.Group(), gHub = new THREE.Group(), gFace = new THREE.Group();
        gShaft.add(H.lathe(shaftProfile, PHI0, PHILEN, mShaft));
        gHub.add(H.lathe(hubProfile, PHI0, PHILEN, mHub));

        // Contact interface. The interference is microns, so it is shown as a
        // highlighted conical band rather than a drawable gap.
        const faceGeom = new THREE.CylinderGeometry(rS * 1.004, rL * 1.004, L, 72, 1, true,
                                                    PHI0, PHILEN);
        faceGeom.rotateZ(-Math.PI / 2);
        const faceMesh = new THREE.Mesh(faceGeom, mFace);
        faceMesh.userData.noEdges = true;   // highlight band, not a real part
        gFace.add(faceMesh);

        const pr = num(p.pressure, 0);
        const halfAngle = num(p.halfAngle, 0);
        const disp = num(p.disp, 0);

        return {
            title: `Taper 1:${fmt(ratio)} · Ø${fmt(dS)} → Ø${fmt(dL)} over ${fmt(L)} mm` +
                   (halfAngle > 0 ? ` · half-angle ${halfAngle.toFixed(3)}°` : '') +
                   (disp > 0 ? ` · drive-up ${fmt(disp)} mm` : '') +
                   (pr > 0 ? ` · p = ${fmt(pr)} MPa` : ''),
            legend: [
                { color: '#9EA3AB', label: 'Shaft (taper 1:' + fmt(ratio) + ')' },
                { color: '#4CB38C', label: 'Hub (Ø' + fmt(Ra * 2) + ')' },
                { color: '#E8674C', label: 'Contact interface (p = ' + fmt(pr) + ' MPa)' }
            ],
            layers: { shaft: gShaft, hub: gHub, face: gFace },
            // The hub is driven on axially, so it comes off the same way.
            explode: { hub: [L * 1.3, 0, 0], face: [L * 1.3, 0, 0] },
            ghosts: [mHub],
            camera: { radius: Math.max(Ra * 3.4, L * 3, 180), target: [0, 0, 0] }
        };
    };

    /* ------------------------------------------------------- key connection */
    BUILDERS['key-connection'] = function (THREE, p, H) {
        const d = num(p.d, 40), b = num(p.b, 12), h = num(p.h, 8);
        const l = num(p.l, 50), t1 = num(p.t1, 5), t2 = num(p.t2, 3.3);
        const n = Math.max(1, Math.round(num(p.n, 1)));
        const Dh = num(p.Dhub, d * 1.9);

        const rs = d / 2, rh = Math.max(Dh / 2, rs * 1.25);
        const shaftLen = l * 2.2;

        const mShaft = H.mat(0x9EA3AB, { metalness: 0.85, roughness: 0.3 });
        const mHub = H.mat(0x4CB38C, { metalness: 0.35, roughness: 0.55 });
        const mKey = H.mat(0xD4AE4D, { metalness: 0.8, roughness: 0.35 });

        const gShaft = new THREE.Group(), gHub = new THREE.Group(), gKey = new THREE.Group();

        // Shaft carries real notches; hub bore carries the mating notches.
        gShaft.add(H.prism(H.shaftWithKeyways(rs, b, t1, n), shaftLen, mShaft));

        // Hub bore carries the mating relief. A hair of clearance keeps the bore
        // and the shaft OD from z-fighting where they coincide.
        const hubShape = H.annulus(0, rh);
        const bore = H.shaftWithKeyways(rs * 1.002, b, -t2, n);  // negative depth -> relief
        hubShape.holes.push(new THREE.Path(bore.getPoints(200)));
        gHub.add(H.prism(hubShape, l, mHub));

        // Keys are built in the SAME shape space as the shaft and hub profiles and
        // extruded through H.prism, so all three share one angular convention.
        // Placing the key as a plain Box meant re-deriving the shape->world mapping
        // by hand, which is what put it 90 degrees away from its keyway.
        const step = (Math.PI * 2) / n;
        for (let i = 0; i < n; i++) {
            const th = i * step;                        // same slot angle as the profiles
            const ux = Math.cos(th), uy = Math.sin(th); // radial unit vector
            const vx = -uy, vy = ux;                    // tangential unit vector
            const rIn = rs - t1, rOut = rs - t1 + h;    // key spans t1 below the surface
            const half = b / 2;

            const s = new THREE.Shape();
            s.moveTo(ux * rIn - vx * half, uy * rIn - vy * half);
            s.lineTo(ux * rOut - vx * half, uy * rOut - vy * half);
            s.lineTo(ux * rOut + vx * half, uy * rOut + vy * half);
            s.lineTo(ux * rIn + vx * half, uy * rIn + vy * half);
            s.closePath();
            gKey.add(H.prism(s, l, mKey, 1));
        }

        return {
            title: `Shaft Ø${fmt(d)} · key ${fmt(b)}×${fmt(h)}×${fmt(l)} mm · ` +
                   `t₁=${fmt(t1)} t₂=${fmt(t2)} · ${n} key${n > 1 ? 's' : ''} (DIN 6885)`,
            legend: [
                { color: '#9EA3AB', label: 'Shaft with keyway (t₁ = ' + fmt(t1) + ' mm)' },
                { color: '#D4AE4D', label: 'Parallel key ' + fmt(b) + '×' + fmt(h) },
                { color: '#4CB38C', label: 'Hub (representative Ø' + fmt(rh * 2) + ')' }
            ],
            layers: { shaft: gShaft, key: gKey, hub: gHub },
            explode: { hub: [0, d * 1.1, 0], key: [0, d * 0.5, 0], shaft: [0, 0, 0] },
            ghosts: [mHub],
            camera: { radius: Math.max(rh * 6.5, 200), target: [0, 0, 0] }
        };
    };

    /* ----------------------------------------------------- compression spring */
    BUILDERS['compression-spring'] = function (THREE, p, H) {
        const d = num(p.d, 3), Dm = num(p.Dm, 25), L0 = num(p.L0, 80);
        const nt = Math.max(num(p.nt, 8), 2.2), na = Math.max(num(p.na, nt - 2), 0.5);
        const Lc = num(p.Lc, nt * d);
        const L1 = num(p.L1, 0), L2 = num(p.L2, 0);

        const mWire = H.mat(0xB8C0CC, { metalness: 0.9, roughness: 0.25 });
        const mPlate = H.mat(0x3E8578, { metalness: 0.35, roughness: 0.6,
                                         transparent: true, opacity: 0.55,
                                         side: THREE.DoubleSide });

        const gSpring = new THREE.Group(), gPlates = new THREE.Group();
        const deadCoils = Math.max((nt - na) / 2, 0);
        const plateR = Dm * 0.75;

        // States the user can step through: free, then whatever the calculation used.
        const states = [{ label: 'Free length L₀ = ' + fmt(L0), len: L0 }];
        if (L1 > 0 && Math.abs(L1 - L0) > 0.01) states.push({ label: 'L₁ = ' + fmt(L1), len: L1 });
        if (L2 > 0 && Math.abs(L2 - L1) > 0.01) states.push({ label: 'L₂ = ' + fmt(L2), len: L2 });
        if (Lc > 0) states.push({ label: 'Solid length Lc = ' + fmt(Lc), len: Lc });

        let wire = null;
        function rebuild(len) {
            if (wire) { gSpring.remove(wire); wire.geometry.dispose(); }
            wire = H.helix(Dm / 2, d / 2, Math.max(len - d, d), nt, deadCoils, mWire);
            gSpring.add(wire);
            gPlates.children.forEach((pl, i) => { pl.position.x = (i === 0 ? -1 : 1) * len / 2; });
        }

        [-1, 1].forEach(s => {
            const pl = new THREE.Mesh(new THREE.CylinderGeometry(plateR, plateR, 3, 48), mPlate);
            pl.rotation.z = Math.PI / 2;
            pl.position.x = s * L0 / 2;
            gPlates.add(pl);
        });
        rebuild(L0);

        return {
            title: `d=${fmt(d)} · Dm=${fmt(Dm)} · L₀=${fmt(L0)} · ` +
                   `n=${fmt(na)} active / ${fmt(nt)} total (EN 13906-1)`,
            legend: [
                { color: '#B8C0CC', label: 'Wire Ø' + fmt(d) + ' mm' },
                { color: '#3E8578', label: 'Bearing plates' }
            ],
            layers: { spring: gSpring, plates: gPlates },
            explode: {},
            ghosts: [mPlate],
            camera: { turn: 0.6, radius: Math.max(L0 * 2.6, Dm * 4, 180), target: [0, 0, 0] },
            extra: {
                label: 'State',
                states: states.map(s => s.label),
                apply: i => rebuild(states[Math.min(i, states.length - 1)].len)
            }
        };
    };

    /* --------------------------------------------------------- disc spring */
    BUILDERS['disc-spring'] = function (THREE, p, H) {
        /*
         * num() substitutes its default for anything <= 0. That is right for every
         * dimension here, and wrong for the deflection: s = 0 IS the free state and
         * has to survive, so it is read signed and clamped afterwards.
         */
        const snum = (v, d) => {
            const n = typeof v === 'number' ? v : parseFloat(v);
            return isFinite(n) ? n : d;
        };

        const De = num(p.de, 40);
        const Di = Math.min(num(p.di, De * 0.51), De * 0.96);
        const t = num(p.t, 2.25);
        const tc = Math.min(num(p.tc, t), t);            // t', the reduced calc thickness
        const l0 = num(p.l0, tc + 0.9);
        const h0 = Math.max(snum(p.h0, l0 - tc), 0);     // cone height, free state
        const n = Math.max(1, Math.round(num(p.n, 1)));  // discs nested per set
        const i = Math.max(1, Math.round(num(p.i, 1)));  // sets stacked in series
        const s2 = Math.max(0, Math.min(snum(p.s2, 0), h0));

        const ro = De / 2, ri = Di / 2;

        /*
         * A disc is a surface of revolution, so the whole column goes through
         * H.lathe - mixing in a prism or a bare CylinderGeometry would put a part
         * 90 degrees out (see the angular-convention table in CLAUDE.md). On the
         * lathe route [0, 1.5pi] leaves the +Y/+Z quadrant empty, which is the one
         * the default camera looks into.
         */
        const PHI0 = 0, PHILEN = Math.PI * 1.5;

        /*
         * The meridian is a parallelogram with AXIAL sides of t', so one disc is
         * h0 + t' = l0 tall exactly - the number the results table reports. The
         * thickness measured perpendicular to the flanks is then t'*cos(phi), 0,4 %
         * under t' at the module's own worked example (phi = 5,25 deg). Where
         * contact surfaces are ground t' < t; the ground flats are not an engine
         * input, so they are not drawn and the legend says what the section is.
         */
        const mDisc = H.mat(0x9EA3AB, { metalness: 0.8, roughness: 0.32,
                                        side: THREE.DoubleSide });
        const mAlt = H.mat(0x4CB38C, { metalness: 0.5, roughness: 0.42,
                                       side: THREE.DoubleSide });
        const mPlate = H.mat(0x3E8578, { metalness: 0.35, roughness: 0.6,
                                         transparent: true, opacity: 0.5,
                                         side: THREE.DoubleSide });

        const setHeight = s => (n - 1) * t + Math.max(h0 - s, 0) + tc;
        const colLength = s => i * setHeight(s);

        const gSets = [];
        for (let j = 0; j < i; j++) gSets.push(new THREE.Group());
        const gPlates = new THREE.Group();

        const plateR = Math.max(ro * 1.22, ro + t);
        const plateT = Math.max(t * 0.8, De * 0.03);

        function dropChildren(g) {
            g.children.slice().forEach(c => {
                g.remove(c);
                c.traverse(o => { if (o.geometry) o.geometry.dispose(); });
            });
        }

        function rebuild(s) {
            const rise = Math.max(h0 - s, 0);
            const Hs = setHeight(s);
            const Ltot = i * Hs;

            gSets.forEach((g, j) => {
                dropChildren(g);

                /*
                 * Parallel discs nest the same way round, offset by the MATERIAL
                 * thickness t - which is what makes a parallel set l0 + (n-1)*t
                 * tall. Successive sets alternate: set 0 presents its inner edge
                 * upward, set 1 meets it inner edge to inner edge, set 2 meets
                 * set 1 outer edge to outer edge, and so on up the column.
                 *
                 * u runs from a set's outer-edge contact face to its inner-edge
                 * contact face; toX() maps u into world X for either orientation,
                 * so both orientations come out of one construction.
                 */
                const up = (j % 2 === 0);
                const X0 = -Ltot / 2 + j * Hs;
                const toX = up ? (u => X0 + u) : (u => X0 + Hs - u);

                for (let k = 0; k < n; k++) {
                    const u0 = k * t;
                    const prof = [
                        [u0, ro],
                        [u0 + rise, ri],
                        [u0 + rise + tc, ri],
                        [u0 + tc, ro]
                    ].map(q => [toX(q[0]), q[1]]);
                    if (!up) prof.reverse();          // one winding either way round
                    g.add(H.lathe(prof, PHI0, PHILEN, up ? mDisc : mAlt));
                }
            });

            dropChildren(gPlates);
            [-1, 1].forEach(sgn => {
                const a = sgn * Ltot / 2, b = sgn * (Ltot / 2 + plateT);
                const x0 = Math.min(a, b), x1 = Math.max(a, b);
                gPlates.add(H.lathe([[x0, 0], [x0, plateR], [x1, plateR], [x1, 0]],
                                    PHI0, PHILEN, mPlate));
            });
        }

        // The DEFLECTED state is drawn first: the viewer shows this calculation,
        // not a catalogue picture. Free and flat follow on the state button.
        const states = [];
        if (s2 > 1e-6) {
            states.push({ s: s2, label: 'At s₂ = ' + fmt(s2) + ' /disc · L = ' +
                                        fmt(colLength(s2)) });
        }
        states.push({ s: 0, label: 'Free · L₀ = ' + fmt(colLength(0)) });
        if (h0 - s2 > 1e-6) {
            states.push({ s: h0, label: 'Flat · s = h₀ = ' + fmt(h0) +
                                        ' · L = ' + fmt(colLength(h0)) });
        }
        rebuild(states[0].s);

        const layers = { plates: gPlates };
        gSets.forEach((g, j) => { layers['set' + (j + 1)] = g; });

        // Exploded view spreads the series sets along the axis, which is where the
        // alternation is; the plates stay with the column ends.
        const Hfree = setHeight(0);
        const explode = { plates: [0, 0, 0] };
        gSets.forEach((g, j) => {
            explode['set' + (j + 1)] = [(j - (i - 1) / 2) * Hfree * 0.9, 0, 0];
        });

        const legend = [
            { color: '#9EA3AB', label: 'Disc Ø' + fmt(De) + '/Ø' + fmt(Di) +
                                       ' × ' + fmt(t) + ' mm, outer edge seated' }
        ];
        if (i > 1) {
            legend.push({ color: '#4CB38C',
                          label: 'Inverted set — sets meet face to face' });
        }
        legend.push({ color: '#3E8578',
                      label: 'Bearing plates (representative, not an engine input)' });
        if (tc < t - 1e-9) {
            legend.push({ color: '#6c757d',
                          label: 'Ground contact surfaces: section drawn at the reduced ' +
                                 't′ = ' + fmt(tc) + ' mm, so the column matches l₀' });
        }
        legend.push({ color: '#6c757d',
                      label: 'Dₑ and Dᵢ held constant as the disc flattens; ' +
                             'the guide pin or sleeve is not drawn' });

        return {
            title: 'Ø' + fmt(De) + '/Ø' + fmt(Di) + ' × ' + fmt(t) +
                   ' · l₀=' + fmt(l0) + ' · h₀=' + fmt(h0) +
                   ' · ' + n + '×' + i + ' discs · L₀=' +
                   fmt(colLength(0)) + ' mm (DIN 2092)',
            legend: legend,
            layers: layers,
            explode: explode,
            ghosts: [mPlate],
            // A disc spring is a wide, short part, so the floor is kept close to the
            // real extent - the shared fitCamera() takes the larger of this and the
            // radius that actually encloses the geometry, and a generous floor here
            // would win and leave the column small in the middle of the frame.
            camera: { radius: Math.max(De * 1.8, colLength(0) * 2.4, 90), target: [0, 0, 0] },
            extra: {
                label: 'State',
                states: states.map(s => s.label),
                apply: k => rebuild(states[Math.min(k, states.length - 1)].s)
            }
        };
    };

    /* ----------------------------------------------------------- gear pair */
    BUILDERS['gear-pair'] = function (THREE, p, H) {
        /*
         * num() rejects anything <= 0 and substitutes its default, which is right for a
         * diameter and wrong for a profile shift or a helix angle - x = -0.2 would silently
         * become 0 and draw a different gear. Signed inputs go through snum instead.
         */
        const snum = (v, d) => {
            const n = typeof v === 'number' ? v : parseFloat(v);
            return isFinite(n) ? n : d;
        };

        const mn = num(p.mn, 2);
        const alphaN = num(p.alphaN, 20);
        const beta = snum(p.beta, 0);
        const z1 = Math.max(4, Math.round(num(p.z1, 20)));
        const z2 = Math.max(4, Math.round(num(p.z2, 40)));
        const x1 = snum(p.x1, 0), x2 = snum(p.x2, 0);
        const b1 = num(p.b1, 20), b2 = num(p.b2, 20);
        const a = num(p.a, mn * (z1 + z2) / 2);

        const d1 = num(p.d1, mn * z1 / Math.cos(beta * Math.PI / 180));
        const d2 = num(p.d2, mn * z2 / Math.cos(beta * Math.PI / 180));
        const da1 = num(p.da1, d1 + 2 * mn), da2 = num(p.da2, d2 + 2 * mn);
        const df1 = num(p.df1, d1 - 2.5 * mn), df2 = num(p.df2, d2 - 2.5 * mn);

        const bore1 = num(p.di1, 0), bore2 = num(p.di2, 0);
        const webbed1 = String(p.blank1 || '') === 'Webbed';
        const webbed2 = String(p.blank2 || '') === 'Webbed';
        const hub1 = num(p.hub1, 0), hub2 = num(p.hub2, 0);
        const rimIn1 = num(p.rim1, 0), rimIn2 = num(p.rim2, 0);
        const web1 = num(p.web1, 0), web2 = num(p.web2, 0);

        // Keep the pinion's metalness near the wheel's. At 0,85 it mirrored the dark scene and
        // read as a black disc next to the wheel - legible on a light background, not on this one.
        const mPinion = H.mat(0xB9C0C9, { metalness: 0.5, roughness: 0.42 });
        const mWheel = H.mat(0x4CB38C, { metalness: 0.5, roughness: 0.45 });
        const mHub = H.mat(0xD4AE4D, { metalness: 0.55, roughness: 0.4 });

        const gearShape = (z, x, da, df, holeR) =>
            H.polygon(H.toothed(z, df / 2, da / 2, H.involute(mn, alphaN, beta, z, x), 0), holeR > 1e-4 ? [{ r: holeR }] : []);

        /*
         * A helical gear is the same transverse section rotated linearly along the axis:
         * the twist rate is tan(beta)/r_pitch. Applied to the extruded geometry rather than
         * faked, so the face advance the calculation reports is the one you can see.
         */
        function buildGear(z, x, d, da, df, b, bore, webbed, hubD, rimInD, webT, mat, hand) {
            const g = new THREE.Group();
            const rBore = bore / 2;
            const twist = hand * Math.tan(beta * Math.PI / 180) / (d / 2);
            const steps = Math.abs(beta) > 0.01 ? Math.max(8, Math.round(b / 2)) : 1;

            const useWeb = webbed && rimInD > 0 && webT > 0 && webT < b;
            const rimInner = useWeb ? rimInD / 2 : rBore;

            // Toothed rim. Everything else hangs off it.
            const rim = H.prism(gearShape(z, x, da, df, rimInner), b, mat, 48, steps);
            H.twist(rim.geometry, twist);
            g.add(rim);

            if (useWeb) {
                const rHub = Math.max(hubD / 2, rBore * 1.15);
                // Web: a thin disc from the hub out to the rim bore, centred on the face.
                g.add(H.prism(H.annulus(rHub, rimInner + 0.01), webT, mat, 64));
                // Hub: full face width, so the blank has something to clamp on.
                g.add(H.prism(H.annulus(rBore, rHub), b, mHub, 64));
            }
            return g;
        }

        const gPinion = new THREE.Group(), gWheel = new THREE.Group();
        // Gear 1's hand comes from the page (+1 right, -1 left); an external mesh needs the
        // opposite hand on gear 2. A positive twist rate is a right-hand helix here: the
        // section turns by +t about +X as x grows, and prism() is pure rotations, so no
        // mirror sneaks in. Before the hand was an input this was always +1 / -1.
        const hand1 = Number(p.hand1) === -1 ? -1 : 1;
        gPinion.add(buildGear(z1, x1, d1, da1, df1, b1, bore1, webbed1, hub1, rimIn1, web1, mPinion, hand1));
        gWheel.add(buildGear(z2, x2, d2, da2, df2, b2, bore2, webbed2, hub2, rimIn2, web2, mWheel, -hand1));

        /*
         * Meshing phase. Put a pinion TOOTH centre on the line of centres and a wheel SPACE
         * centre facing it. A tooth is symmetric about its own centre, so its neighbouring
         * space centre sits exactly half a pitch away at every radius - which makes this
         * correct for a profile-shifted pair too, where the reference circles are not the
         * ones in contact.
         */
        gPinion.rotation.x = Math.PI / 2;
        gWheel.rotation.x = -Math.PI / 2 - Math.PI / z2;
        gWheel.position.y = a;

        const span = da1 / 2 + a + da2 / 2;
        const hel = Math.abs(beta) > 0.01
            ? ` · β=${fmt(beta)}° (${hand1 === 1 ? 'RH' : 'LH'}/${hand1 === 1 ? 'LH' : 'RH'})`
            : ' · spur';

        const legend = [
            { color: '#9EA3AB', label: `Pinion z₁=${z1}, Ø${fmt(da1)} tip` },
            { color: '#4CB38C', label: `Wheel z₂=${z2}, Ø${fmt(da2)} tip` }
        ];
        if ((webbed1 && rimIn1 > 0) || (webbed2 && rimIn2 > 0)) {
            legend.push({ color: '#D4AE4D', label: 'Hub' });
        }
        legend.push({ color: '#6c757d', label: 'Root fillets are drawn as radial flanks below the base circle' });

        return {
            title: `mₙ=${fmt(mn)} · z=${z1}/${z2} · a=${fmt(a)} mm${hel} · ` +
                   `x=${fmt(x1)}/${fmt(x2)} (ISO 21771)`,
            legend: legend,
            layers: { pinion: gPinion, wheel: gWheel },
            explode: { wheel: [0, a * 0.55, 0] },
            ghosts: [mWheel],
            camera: { radius: Math.max(span * 1.5, 180), target: [0, a / 2, 0] }
        };
    };

    /* Signed values, and values whose zero means something: num() would replace both. */
    function signed(v, dflt) {
        const n = typeof v === 'number' ? v : parseFloat(v);
        return isFinite(n) ? n : (dflt || 0);
    }

    const STEEL = '#B9C0C9', GREEN = '#4CB38C', GOLD = '#D4AE4D', ORANGE = '#E8874C', BLUE = '#6FA8DC';
    const hex = c => parseInt(c.slice(1), 16);

    /* ----------------------------------------------------- clamp connection */
    BUILDERS['clamp-connection'] = function (THREE, p, H) {
        const d = num(p.d, 40), Da = Math.max(num(p.Da, 70), d * 1.05), L = num(p.L, 50), b = num(p.b, 4);
        const n = Math.max(1, Math.round(num(p.n, 2))), M = num(p.M, 8), P = num(p.P, 1.25);
        const s = num(p.s, M * 1.6), k = num(p.k, M * 0.65), mNut = num(p.mNut, M * 0.85);
        const rs = d / 2, ro = Da / 2, slit = Math.min(b, d * 0.9) / 2;

        // The lugs and the place of the bolts are not inputs: just large enough for the screws.
        const h = Math.min(Math.max(slit + 1.6 * M, ro * 0.42), ro * 0.92), reach = ro + 2.6 * M, bolt = ro + 1.3 * M;

        const mShaft = H.mat(0x9EA3AB, { metalness: 0.7, roughness: 0.35 });
        const mHub = H.mat(hex(GREEN), { metalness: 0.35, roughness: 0.55 });
        const mBolt = H.mat(hex(GOLD), { metalness: 0.7, roughness: 0.35 });
        const gShaft = new THREE.Group(), gHub = new THREE.Group(), gBolts = new THREE.Group();

        gShaft.add(H.cylX(rs, L * 2.2, mShaft, 96));

        // Ring with its two lugs, open towards the viewer (shape -x is world +z).
        const pts = [], arc = (r, a0, a1) => {
            for (let i = 0; i <= 96; i++) { const a = a0 + (a1 - a0) * i / 96; pts.push([r * Math.cos(a), r * Math.sin(a)]); }
        };
        const aLug = Math.asin(h / ro), aSlit = Math.asin(slit / rs);
        arc(ro, aLug, 2 * Math.PI - aLug);
        pts.push([reach, -h], [reach, -slit]);
        arc(rs, 2 * Math.PI - aSlit, aSlit);
        pts.push([reach, slit], [reach, h]);
        gHub.add(H.prism(H.polygon(pts.map(q => [-q[0], q[1]])), L, mHub));

        for (let i = 0; i < n; i++) {
            const one = new THREE.Group();
            one.add(H.screw({ d: M, pitch: P, s, k, length: 2 * h + mNut + 2 * P, thread: h - slit + mNut + 2 * P }, mBolt));
            one.add(H.at(H.nut(M, s, mNut, mBolt), -2 * h - mNut / 2));
            one.rotation.z = Math.PI / 2;                       // head up
            one.position.set(L * ((i + 0.5) / n - 0.5), h, bolt);
            gBolts.add(one);
        }
        return {
            title: `Shaft Ø${fmt(d)} · clamp Ø${fmt(Da)} × ${fmt(L)} mm · slit ${fmt(b)} mm · ${n} × M${p.M}`,
            legend: [
                { color: '#9EA3AB', label: 'Shaft' },
                { color: GREEN, label: 'Slit clamp (size of the lugs is representative)' },
                { color: GOLD, label: `${n} clamping bolt${n > 1 ? 's' : ''} M${p.M} (place is representative)` }
            ],
            layers: { shaft: gShaft, clamp: gHub, bolts: gBolts },
            explode: { shaft: [-L * 1.9, 0, 0], bolts: [0, h * 2.2, 0] },
            ghosts: [],
            camera: { turn: 0.1, radius: 100, target: [0, 0, 0] }
        };
    };

    /* ---------------------------------------------------------- single bolt */
    BUILDERS['single-bolt'] = function (THREE, p, H) {
        const d = num(p.d, 12), P = num(p.P, 1.75), dw = num(p.dw, 1.4 * d), socket = !!p.socket, tapped = !!p.tapped;
        const s = num(p.s, 1.5 * d), k = num(p.k, 0.62 * d), l = num(p.l, 60), mNut = num(p.mNut, 0.9 * d), sNut = num(p.sNut, 1.5 * d);
        const hole = Math.max(num(p.hole, d * 1.1), d * 1.001), shank = num(p.shank, 0);
        const parts = (p.parts || []).map(t => num(t, 0)).filter(t => t > 0);
        const w1 = num(p.w1, 0), w2 = num(p.w2, 0), wd1 = num(p.wd1, hole), wd2 = num(p.wd2, 2 * d);
        const known = num(p.Da, 0), R = Math.max(known || 2.6 * dw, dw * 1.02, w1 || w2 ? wd2 * 1.02 : 0) / 2;

        const mBolt = H.mat(hex(GOLD), { metalness: 0.7, roughness: 0.35 });
        const mNutM = H.mat(hex(ORANGE), { metalness: 0.6, roughness: 0.4 });
        const mWasher = H.mat(hex(BLUE), { metalness: 0.6, roughness: 0.4 });
        const mPart = [H.mat(hex(GREEN), { metalness: 0.35, roughness: 0.55 }), H.mat(hex(STEEL), { metalness: 0.5, roughness: 0.45 })];
        // The quarter that faces the viewer is left out of the parts, never of the bolt.
        const open = [Math.PI, Math.PI * 2.5];

        const layers = { bolt: new THREE.Group() }, explode = { bolt: [l * 0.7, 0, 0] };
        let x = 0, down = 0;
        const add = (name, mesh) => { layers[name] = mesh; explode[name] = [-(down++) * l * 0.18, 0, 0]; };
        layers.bolt.add(H.screw({ d, pitch: P, s, k, dw, socket, length: l, thread: shank > 0 ? l - shank - w1 : l }, mBolt));
        if (w1) { const g = new THREE.Group(); g.add(H.at(H.prism(H.annulus(wd1 / 2, wd2 / 2), w1, mWasher), -w1 / 2)); add('washer1', g); x -= w1; }
        parts.forEach((t, i) => {
            const g = new THREE.Group(), m = mPart[i % 2];
            if (tapped && i === parts.length - 1) {              // the thread, and what is left below the end of the bolt
                const deep = Math.min(Math.max(l + x, 0), t);
                if (deep > 0) g.add(H.at(H.prism(H.annulusSector(d / 2, R, open[0], open[1]), deep, m), x - deep / 2));
                if (t - deep > 1e-6) g.add(H.at(H.prism(H.annulusSector(0, R, open[0], open[1]), t - deep, m), x - deep - (t - deep) / 2));
            } else {
                g.add(H.at(H.prism(H.annulusSector(hole / 2, R, open[0], open[1]), t, m), x - t / 2));
            }
            add('part' + (i + 1), g);
            x -= t;
        });
        if (!tapped) {
            if (w2) { const g = new THREE.Group(); g.add(H.at(H.prism(H.annulus(wd1 / 2, wd2 / 2), w2, mWasher), x - w2 / 2)); add('washer2', g); x -= w2; }
            const g = new THREE.Group();
            g.add(H.at(H.nut(d, sNut, mNut, mNutM), x - mNut / 2));
            add('nut', g);
        }
        const legend = [
            { color: GOLD, label: `Bolt M${fmt(d).replace(/\.0+$/, '')} × ${fmt(l)}` + (shank > 0 ? `, shank ${fmt(shank)} mm` : '') },
            { color: GREEN, label: `Clamped parts, hole Ø${fmt(hole)}` + (known ? '' : ' (outside diameter is representative)') }
        ];
        if (tapped) legend.push({ color: parts.length % 2 ? GREEN : STEEL, label: 'The last part carries the thread' });
        else legend.push({ color: ORANGE, label: 'Nut' });
        if (w1 || w2) legend.push({ color: BLUE, label: `Washer Ø${fmt(wd2)}` });
        return {
            title: `${socket ? 'Socket head' : 'Hexagon head'} bolt · ${parts.map(fmt).join(' + ')} mm clamped · ${tapped ? 'tapped hole' : 'through hole'}`,
            legend, layers, explode, ghosts: [],
            camera: { turn: 0.6, radius: 60, target: [-l * 0.42, 0, 0] }
        };
    };

    /* ---------------------------------------------------------- bolt circle */
    BUILDERS['bolt-circle'] = function (THREE, p, H) {
        const n = Math.max(2, Math.round(num(p.n, 8))), Dt = num(p.Dt, 120), Do = num(p.Do, 160), Di = num(p.Di, 0);
        const h1 = num(p.h1, 20), h2 = num(p.h2, 20), hole = num(p.hole, 13.5), first = signed(p.first);
        const d = num(p.d, 12), P = num(p.P, 1.75), k = num(p.k, 7.5), s = num(p.s, 18), dw = num(p.dw, 17), socket = !!p.socket;
        const tapped = !!p.tapped, m = tapped ? num(p.engagement, d) : num(p.mNut, 10.8), sNut = num(p.sNut, 1.5 * d);
        const worst = Math.round(signed(p.worst));

        const m1 = H.ghost(hex(GREEN), 0.45), m2 = H.ghost(hex(STEEL), 0.5);
        const mBolt = H.mat(hex(GOLD), { metalness: 0.7, roughness: 0.35 });
        const mWorst = H.mat(0xD9482B, { metalness: 0.5, roughness: 0.4 });

        // Seen from the heads (+X), clockwise from the top: shape x is world -z, which is right from there.
        const at = i => { const a = (first + 360 * i / n) * Math.PI / 180; return [Dt / 2 * Math.sin(a), Dt / 2 * Math.cos(a)]; };
        const flange = r => {
            const f = H.annulus(Di / 2, Do / 2);
            if (r > 0) for (let i = 0; i < n; i++) { const h = new THREE.Path(); h.absarc(at(i)[0], at(i)[1], r, 0, Math.PI * 2, true); f.holes.push(h); }
            return f;
        };
        const g1 = new THREE.Group(), g2 = new THREE.Group(), gBolts = new THREE.Group(), gNuts = new THREE.Group();
        const curve = 64;
        g1.add(H.at(H.prism(flange(hole / 2), h1, m1, curve), h1 / 2));
        if (tapped) {
            g2.add(H.at(H.prism(flange(d / 2), Math.min(m, h2), m2, curve), -Math.min(m, h2) / 2));
            if (h2 - m > 1e-6) g2.add(H.at(H.prism(flange(0), h2 - m, m2, curve), -m - (h2 - m) / 2));
        } else {
            g2.add(H.at(H.prism(flange(hole / 2), h2, m2, curve), -h2 / 2));
        }

        const grip = tapped ? h1 : h1 + h2, length = tapped ? h1 + m : grip + m + 2 * P;
        const shank = Math.min(num(p.shank, 0), length);
        const screw = mat => H.screw({ d, pitch: n > 24 ? 1e-3 : P, s, k, dw, socket, length, thread: length - shank }, mat);
        const plain = screw(mBolt), marked = screw(mWorst), nut = H.nut(d, sNut, m, mBolt);
        for (let i = 0; i < n; i++) {
            const [sx, sy] = at(i);
            gBolts.add(H.at((i + 1 === worst ? marked : plain).clone(), h1, sy, -sx));
            if (!tapped) gNuts.add(H.at(nut.clone(), -h2 - m / 2, sy, -sx));
        }
        const legend = [
            { color: GREEN, label: `Flange 1, ${fmt(h1)} mm, Ø${fmt(Do)}` + (Di > 0 ? ` / Ø${fmt(Di)}` : '') },
            { color: STEEL, label: `Flange 2, ${fmt(h2)} mm` + (tapped ? ', tapped' : '') },
            { color: GOLD, label: `${n} bolts M${fmt(d).replace(/\.0+$/, '')} on Ø${fmt(Dt)}` }
        ];
        if (worst > 0) legend.push({ color: '#D9482B', label: `Bolt ${worst}: pulled the most` });
        const layers = { flange1: g1, flange2: g2, bolts: gBolts }, gap = grip + 2 * d;
        if (!tapped) layers.nuts = gNuts;
        return {
            title: `${n} × M${fmt(d).replace(/\.0+$/, '')} on Ø${fmt(Dt)} · joint face Ø${fmt(Do)}`,
            legend, layers,
            explode: { bolts: [gap * 1.5, 0, 0], flange2: [-gap * 0.8, 0, 0], nuts: [-gap * 1.5, 0, 0] },
            ghosts: [m1, m2],
            camera: { turn: 0.05, radius: 80, target: [0, 0, 0] }
        };
    };

    /* ------------------------------------------------------- ball and roller bearings */
    function bearingView(THREE, p, H, kind, extra) {
        const d = num(p.d, 25), D = Math.max(num(p.outside, 52), d * 1.05), B = num(p.B, 15);
        const mats = {
            ring: H.mat(hex(STEEL), { metalness: 0.6, roughness: 0.35, side: THREE.DoubleSide }),
            rolling: H.mat(hex(GOLD), { metalness: 0.75, roughness: 0.25 }),
            line: H.mat(hex(ORANGE), { emissive: 0x5a2408 })
        };
        const b = H.bearing(Object.assign({ kind, d, D, B }, extra), mats);
        const legend = [
            { color: STEEL, label: `Rings, Ø${fmt(d)} / Ø${fmt(D)} × ${fmt(B)} mm, cut open` },
            { color: GOLD, label: `${kind === 'ball' || kind === 'angular' ? 'Balls' : 'Rollers'}: size and number are representative, the cage is left out` }
        ];
        if (kind === 'angular') legend.push({ color: ORANGE, label: `Contact angle ${fmt(extra.angle)}°` });
        return {
            title: `${p.name ? p.name + ' · ' : ''}Ø${fmt(d)} × Ø${fmt(D)} × ${fmt(B)} mm`,
            legend,
            layers: { inner: b.inner, rolling: b.rolling, outer: b.outer },
            explode: { inner: [-B * 2.2, 0, 0], outer: [B * 2.2, 0, 0] },
            ghosts: [],
            camera: { turn: 0.05, radius: 20, target: [0, 0, 0] }
        };
    }
    BUILDERS['ball-bearing'] = (THREE, p, H) => bearingView(THREE, p, H, num(p.angle, 0) ? 'angular' : 'ball', { angle: num(p.angle, 0) });
    BUILDERS['roller-bearing'] = function (THREE, p, H) {
        if (p.tapered) return bearingView(THREE, p, H, 'tapered', { angle: Math.atan(num(p.e, 0.35) / 1.5) * 180 / Math.PI });
        const type = (/^(NUP|NJ|NU|N)(?=\d)/.exec(String(p.name || '')) || ['', 'NU'])[1];
        return bearingView(THREE, p, H, 'cylindrical', { ribs: type });
    };

    /* ------------------------------------------------------ internal gear pair */
    BUILDERS['internal-gear'] = function (THREE, p, H) {
        const mn = num(p.mn, 2), alpha = num(p.alphaN, 20), beta = signed(p.beta), hand = Number(p.hand1) === -1 ? -1 : 1;
        const z1 = Math.round(num(p.z1, 24)), z2 = Math.round(num(p.z2, 60)), a = num(p.a, mn * (z2 - z1) / 2);
        const b1 = num(p.b1, 20), b2 = num(p.b2, 20), da2 = num(p.da2, mn * (z2 - 2)), df2 = num(p.df2, mn * (z2 + 2.5));
        const rim = num(p.rim, 0), Do = rim > df2 ? rim : df2 + 7 * mn;

        const mPinion = H.mat(hex(STEEL), { metalness: 0.5, roughness: 0.42 });
        const mRing = H.mat(hex(GREEN), { metalness: 0.45, roughness: 0.45 });
        const gPinion = new THREE.Group(), gRing = new THREE.Group();

        // Both teeth and spaces are counted from the line of centres, which points up from both axes:
        // a tooth of the pinion stands in a space of the ring there.
        const pinion = H.gear({ z: z1, x: signed(p.x1), mn, alpha, beta, d: num(p.d1, mn * z1), da: num(p.da1, mn * (z1 + 2)), df: num(p.df1, mn * (z1 - 2.5)),
                                b: b1, bore: num(p.di1, 0), hand, phase: Math.PI / 2 }, mPinion);
        pinion.position.y = a;
        gPinion.add(pinion);

        // A space of the ring is a tooth of an external gear whose shift has the other sign: a
        // positive x2 thickens the ring's tooth, which narrows its space.
        const space = H.toothed(z2, da2 / 2, df2 / 2, H.involute(mn, alpha, beta, z2, -signed(p.x2)), Math.PI / 2);
        const ring = H.prism(H.polygon(H.circle(Do / 2, 160), [space]), b2, mRing, 48, Math.abs(beta) > 0.01 ? Math.max(8, Math.round(b2 / 2)) : 1);
        H.twist(ring.geometry, hand * Math.tan(beta * Math.PI / 180) / (num(p.d2, mn * z2) / 2));
        gRing.add(ring);

        return {
            title: `mₙ=${fmt(mn)} · z=${z1}/${z2} internal · a=${fmt(a)} mm` + (Math.abs(beta) > 0.01 ? ` · β=${fmt(beta)}° (${hand === 1 ? 'RH/RH' : 'LH/LH'})` : ' · spur') +
                   ` · x=${fmt(signed(p.x1))}/${fmt(signed(p.x2))}`,
            legend: [
                { color: STEEL, label: `Pinion z₁=${z1}` },
                { color: GREEN, label: `Ring gear z₂=${z2}, outside Ø${fmt(Do)}` + (rim > df2 ? '' : ' (representative)') },
                { color: '#6c757d', label: 'Root fillets are drawn as straight flanks' }
            ],
            layers: { pinion: gPinion, ring: gRing },
            explode: { pinion: [(b1 + b2) * 1.2, 0, 0] },
            ghosts: [],
            camera: { turn: -0.2, radius: 60, target: [0, 0, 0] }
        };
    };

    /* -------------------------------------------------------- three-gear train */
    BUILDERS['gear-train'] = function (THREE, p, H) {
        const mn = num(p.mn, 2), alpha = num(p.alphaN, 20), beta = signed(p.beta), hand = Number(p.hand1) === -1 ? -1 : 1;
        const g = p.gears || [], a12 = num(p.a12, 60), a23 = num(p.a23, 80), bend = signed(p.bend) * Math.PI / 180;
        const colours = [STEEL, GREEN, GOLD], names = ['Gear 1', 'Idler', 'Gear 3'];

        // As the page draws them: seen from the front (+X), gear 1 on the left, up is up.
        const centre = [[0, 0], [a12, 0], [a12 + a23 * Math.cos(bend), a23 * Math.sin(bend)]];
        const z = g.map(e => Math.round(num(e.z, 20))), pitch2 = 2 * Math.PI / z[1];
        const idler = Math.PI + Math.PI / z[1];                 // a space towards gear 1, which has a tooth there
        let past = (idler - bend) % pitch2;                     // a tooth of the idler beside the line to gear 3
        if (past > pitch2 / 2) past -= pitch2; else if (past < -pitch2 / 2) past += pitch2;
        const phase = [0, idler, Math.PI + bend - past * z[1] / z[2] + Math.PI / z[2]];

        const layers = {}, all = [Infinity, -Infinity, Infinity, -Infinity];
        g.forEach((e, i) => {
            const m = H.gear({ z: z[i], x: signed(e.x), mn, alpha, beta, d: num(e.d, mn * z[i]), da: num(e.da, mn * (z[i] + 2)), df: num(e.df, mn * (z[i] - 2.5)),
                               b: num(e.b, 20), bore: 0, hand: i === 1 ? -hand : hand, phase: phase[i] }, H.mat(hex(colours[i]), { metalness: 0.5, roughness: 0.43 }));
            m.position.set(0, centre[i][1], -centre[i][0]);
            layers['gear' + (i + 1)] = new THREE.Group();
            layers['gear' + (i + 1)].add(m);
            const r = num(e.da, 40) / 2;
            all[0] = Math.min(all[0], centre[i][0] - r); all[1] = Math.max(all[1], centre[i][0] + r);
            all[2] = Math.min(all[2], centre[i][1] - r); all[3] = Math.max(all[3], centre[i][1] + r);
        });
        const wide = Math.max(...g.map(e => num(e.b, 20)));
        return {
            title: `mₙ=${fmt(mn)} · z=${z.join('/')} · a=${fmt(a12)}/${fmt(a23)} mm` + (Math.abs(beta) > 0.01 ? ` · β=${fmt(beta)}°` : ' · spur') + ` · δ=${fmt(signed(p.bend))}°`,
            legend: g.map((e, i) => ({ color: colours[i], label: `${names[i]}: z=${z[i]}, tip Ø${fmt(num(e.da, 0))}, ${fmt(num(e.b, 0))} mm wide` }))
                     .concat([{ color: '#6c757d', label: 'Bores are not an input. Root fillets are drawn as radial flanks.' }]),
            layers,
            explode: { gear2: [wide * 2, 0, 0] },
            ghosts: [],
            camera: { turn: -0.2, radius: 60, target: [0, (all[2] + all[3]) / 2, -(all[0] + all[1]) / 2] }
        };
    };

    /* -------------------------------------------------------- planetary gear */
    BUILDERS['planetary-gear'] = function (THREE, p, H) {
        const mn = num(p.mn, 2), alpha = num(p.alphaN, 20), beta = signed(p.beta), hand = Number(p.hand1) === -1 ? -1 : 1;
        const g = p.gears || [{}, {}, {}], z = g.map((e, i) => Math.round(num(e.z, [21, 27, 75][i]))), N = Math.max(1, Math.round(num(p.n, 3)));
        const a = num(p.a, mn * (z[0] + z[1]) / 2), b = g.map(e => num(e.b, 20)), wide = Math.max(...b);
        const da2 = num(g[2].da, mn * (z[2] - 2)), df2 = num(g[2].df, mn * (z[2] + 2.5)), rim = num(p.rim, 0), Do = rim > df2 ? rim : df2 + 6 * mn;
        const metal = c => H.mat(hex(c), { metalness: 0.5, roughness: 0.43 });
        const mSun = metal(STEEL), mPlanet = metal(GOLD), mRing = metal(GREEN), mCarrier = metal(BLUE);
        const gSun = new THREE.Group(), gPlanets = new THREE.Group(), gRing = new THREE.Group(), gCarrier = new THREE.Group();
        const gear = (i, phase, h, bore, m) => H.gear({ z: z[i], x: signed(g[i].x), mn, alpha, beta, d: num(g[i].d, mn * z[i]), da: num(g[i].da, mn * (z[i] + 2)),
                                                        df: num(g[i].df, mn * (z[i] - 2.5)), b: b[i], bore, hand: h, phase }, m);
        const nearest = (angle, pitch) => angle - pitch * Math.round(angle / pitch);

        // Angles are anticlockwise from the right as seen from the front (+X). Planet 0 stands on top, and the
        // sun has a tooth there. At the other planets the next tooth of the sun is a little off the line, and
        // the planet is turned to suit.
        const up = Math.PI / 2, pin = num(g[1].df, mn * (z[1] - 2.5)) * 0.32, phases = [];
        gSun.add(gear(0, up, hand, 0, mSun));
        for (let j = 0; j < N; j++) {
            const at = up + 2 * Math.PI * j / N, off = nearest(up - at, 2 * Math.PI / z[0]);
            phases.push(Math.PI + at - off * z[0] / z[1] + Math.PI / z[1]);
            const planet = gear(1, phases[j], -hand, pin * 1.02, mPlanet);
            planet.position.set(0, a * Math.sin(at), -a * Math.cos(at));
            gPlanets.add(planet);
            const bolt = H.cylX(pin / 2, wide * 1.25, mCarrier);
            bolt.position.set(-wide * 0.12, a * Math.sin(at), -a * Math.cos(at));
            gCarrier.add(bolt);
        }
        // Where planet 0 has a tooth, the ring has a space.
        const ring = up + nearest(phases[0] - up, 2 * Math.PI / z[1]) * z[1] / z[2];
        const space = H.toothed(z[2], da2 / 2, df2 / 2, H.involute(mn, alpha, beta, z[2], -signed(g[2].x)), ring);
        const body = H.prism(H.polygon(H.circle(Do / 2, 160), [space]), b[2], mRing, 48, Math.abs(beta) > 0.01 ? Math.max(8, Math.round(b[2] / 2)) : 1);
        H.twist(body.geometry, -hand * Math.tan(beta * Math.PI / 180) / (num(g[2].d, mn * z[2]) / 2));
        gRing.add(body);
        const t = Math.max(wide * 0.18, 2), plate = H.cylX(Math.min(a + pin, da2 / 2), t, mCarrier);
        plate.position.x = -wide * 0.62 - t / 2;
        gCarrier.add(plate);

        return {
            title: `mₙ=${fmt(mn)} · z=${z.join('/')} · ${N} planet${N > 1 ? 's' : ''} · a=${fmt(a)} mm` + (Math.abs(beta) > 0.01 ? ` · β=${fmt(beta)}°` : ' · spur'),
            legend: [
                { color: STEEL, label: `Sun z=${z[0]}, tip Ø${fmt(num(g[0].da, 0))}` },
                { color: GOLD, label: `Planets z=${z[1]}, tip Ø${fmt(num(g[1].da, 0))}` },
                { color: GREEN, label: `Ring z=${z[2]}, outside Ø${fmt(Do)}` + (rim > df2 ? '' : ' (representative)') },
                { color: BLUE, label: 'Carrier with pins (representative)' }
            ],
            layers: { sun: gSun, planets: gPlanets, ring: gRing, carrier: gCarrier },
            explode: { sun: [wide * 3.4, 0, 0], planets: [wide * 1.7, 0, 0], carrier: [-wide * 1.7, 0, 0] },
            ghosts: [],
            camera: { turn: -0.2, radius: 60, target: [0, 0, 0] }
        };
    };

    /* ---------------------------------------------------------------- spline */
    BUILDERS['spline'] = function (THREE, p, H) {
        const z = Math.max(3, Math.round(num(p.z, 24))), L = num(p.L, 30), bore = num(p.bore, 0);
        const da1 = num(p.da1, 40), df1 = num(p.df1, 36), da2 = num(p.da2, 37), df2 = num(p.df2, 41);
        const Do = num(p.Do, 0), key = num(p.key, 0), out = Math.max(Do, df2 * 1.02) > df2 * 1.02 ? Do : df2 * 1.4;
        const psi = key > 0 ? r => Math.asin(Math.min(1, key / 2 / r)) : H.involuteFrom(num(p.tooth, 3), num(p.pitch, 36), num(p.base, 31));

        const mShaft = H.mat(hex(STEEL), { metalness: 0.6, roughness: 0.38 }), mHub = H.ghost(hex(GREEN), 0.42);
        const gShaft = new THREE.Group(), gHub = new THREE.Group();
        const up = Math.PI / 2, holes = bore > 0 ? [{ r: bore / 2 }] : [];
        gShaft.add(H.at(H.prism(H.polygon(H.toothed(z, df1 / 2, da1 / 2, psi, up), holes), L * 1.5, mShaft), L * 0.1));
        gShaft.add(H.at(H.prism(H.annulus(bore / 2, df1 / 2), L * 0.8, mShaft, 96), -L * 1.05));
        // A hair of room keeps the flanks of shaft and hub from flickering through each other.
        gHub.add(H.prism(H.polygon(H.circle(out / 2, 128), [H.toothed(z, da2 / 2, df2 / 2, r => psi(r) + 4e-4, up)]), L, mHub));
        return {
            title: `${key > 0 ? 'Straight-sided' : 'Involute'} spline · ${z} teeth · shaft Ø${fmt(da1)}/${fmt(df1)} · hub Ø${fmt(da2)}/${fmt(df2)} · ${fmt(L)} mm`,
            legend: [
                { color: STEEL, label: 'Shaft' + (bore > 0 ? `, bore Ø${fmt(bore)}` : '') },
                { color: GREEN, label: `Hub, Ø${fmt(out)}` + (Do > df2 ? '' : ' (representative)') },
                { color: '#6c757d', label: 'Drawn without play, chamfers and root radii' }
            ],
            layers: { shaft: gShaft, hub: gHub },
            explode: { hub: [L * 1.9, 0, 0] },
            ghosts: [mHub],
            camera: { turn: 0.35, radius: 60, target: [0, 0, 0] }
        };
    };

    /* --------------------------------------------------------- extension spring */
    BUILDERS['extension-spring'] = function (THREE, p, H) {
        const d = num(p.d, 2), Dm = num(p.Dm, 16), n = num(p.n, 40), Lk = num(p.Lk, (n + 1) * d), R = Dm / 2;
        const LH = [num(p.LH1, 0.9 * Dm), num(p.LH2, 0.9 * Dm)], hook = String(p.hook || 'German');
        const mWire = H.mat(0xB8C0CC, { metalness: 0.75, roughness: 0.28 }), mStud = H.mat(hex(GOLD), { metalness: 0.7, roughness: 0.35 });
        const gSpring = new THREE.Group();

        const states = [{ label: 'Free length L₀ = ' + fmt(Lk + LH[0] + LH[1]), s: 0 }];
        [num(p.s1, 0), num(p.s2, 0)].forEach((s, i) => { if (s > 0) states.push({ label: `L${'₁₂'[i]} = ` + fmt(Lk + LH[0] + LH[1] + s), s }); });

        function rebuild(s) {
            gSpring.children.slice().forEach(c => { gSpring.remove(c); c.traverse(o => { if (o.geometry) o.geometry.dispose(); }); });
            const rise = Lk - d + s, end = 2 * Math.PI * n, bend = Math.max(d, 0.35 * R), lead = hook === 'Threaded' || hook === 'Side' ? 0 : bend / R;
            const pts = [], body = f => [rise * (f / end - 0.5), R * Math.cos(f), R * Math.sin(f)];

            // A hook in its own directions: a outwards along the axis, u from the axis to the end of
            // the coil, v the way the wire runs there.
            const loop = (e, length) => {
                const f = e > 0 ? end : 0, at = (a, u, v) => [e * (rise / 2 + a), u * Math.cos(f) - e * v * Math.sin(f), u * Math.sin(f) + e * v * Math.cos(f)];
                const out = [], reach = length + d;             // axis of the wire at the far end of the hook
                if (hook === 'Threaded') return out;
                if (hook === 'Side') {
                    const r = reach / 2;
                    for (let k = 1; k <= 60; k++) { const t = k / 60 * 1.72 * Math.PI; out.push(at(r * (1 - Math.cos(t)), R, r * Math.sin(t))); }
                    return out;
                }
                for (let k = 0; k <= 8; k++) {                  // out of the coil and into the direction of the axis
                    const t = k / 8 * Math.PI / 2, v = bend * (Math.sin(t) - 1);
                    out.push(at(bend * (1 - Math.cos(t)), Math.sqrt(R * R - v * v), v));
                }
                const r = Math.min(R, (reach - bend) * 0.98), c = reach - r, turns = hook === 'DoubleLoop' ? 1 : 0;
                const last = -Math.PI + Math.acos(Math.min(1, Math.max(-1, (c - 1.05 * d) / r))) - 2 * Math.PI * turns;
                for (let k = 1; k <= 60 * (1 + turns); k++) {
                    const t = Math.PI / 2 + (last - Math.PI / 2) * k / (60 * (1 + turns));
                    out.push(at(c + r * Math.cos(t), R - r + r * Math.sin(t) + (R - r) * (Math.sin(t) - 1), turns * 1.05 * d * (Math.PI / 2 - t) / (2 * Math.PI)));
                }
                return out;
            };
            pts.push(...loop(-1, LH[0]).reverse());
            const N = Math.round(n * 32);
            for (let i = 0; i <= N; i++) { const f = end * i / N; if (f >= lead - 1e-9 && f <= end - lead + 1e-9) pts.push(body(f)); }
            pts.push(...loop(1, LH[1]));
            const wire = H.tube(pts, d / 2, mWire);
            gSpring.add(wire);
            if (hook === 'Threaded') [-1, 1].forEach((e, i) => {
                gSpring.add(H.at(H.cylX(R - d / 2, 3 * d, mStud), e * ((rise + d) / 2 - 1.5 * d)));
                gSpring.add(H.at(H.cylX((R - d / 2) * 0.55, LH[i], mStud), e * ((rise + d) / 2 + LH[i] / 2)));
            });
        }
        rebuild(0);
        const legend = [{ color: '#B8C0CC', label: `Wire Ø${fmt(d)} mm, wound right hand` }];
        if (hook === 'Threaded') legend.push({ color: GOLD, label: 'Threaded inserts (thickness is representative)' });
        else legend.push({ color: '#6c757d', label: 'The way the hooks are bent is simplified, their length is the calculated one' });
        return {
            title: `d=${fmt(d)} · Dm=${fmt(Dm)} · n=${fmt(n)} · body ${fmt(Lk)} mm · hooks ${fmt(LH[0])} / ${fmt(LH[1])} mm`,
            legend,
            layers: { spring: gSpring },
            explode: {}, ghosts: [],
            camera: { turn: 0.6, radius: 30, target: [0, 0, 0] },
            extra: { label: 'State', states: states.map(s => s.label), apply: i => rebuild(states[Math.min(i, states.length - 1)].s) }
        };
    };

    /* ----------------------------------------------------------- torsion spring */
    BUILDERS['torsion-spring'] = function (THREE, p, H) {
        const d = num(p.d, 2.5), Dm = num(p.Dm, 20), n = num(p.n, 8), Lk = num(p.Lk, n * d * 1.1);
        const l1 = num(p.l1, 0), l2 = num(p.l2, 0), legs = String(p.legs || 'Tangent'), mandrel = num(p.mandrel, 0);
        const hand = p.left ? -1 : 1, way = p.opening ? -1 : 1;
        const mWire = H.mat(0xB8C0CC, { metalness: 0.75, roughness: 0.28 }), mMandrel = H.ghost(hex(GREEN), 0.5);
        const gSpring = new THREE.Group(), gMandrel = new THREE.Group();

        const states = [{ label: 'Free', a: 0 }];
        [num(p.a1, 0), num(p.a2, 0)].forEach((a, i) => { if (a > 0) states.push({ label: `Position ${i + 1}: ${fmt(a)}°`, a }); });

        function rebuild(a) {
            gSpring.children.slice().forEach(c => { gSpring.remove(c); c.traverse(o => { if (o.geometry) o.geometry.dispose(); }); });
            const coils = n + way * a / 360, R = Dm * n / coils / 2;      // the wire keeps its length
            const pitch = (Lk - d) / n, rise = pitch * coils, end = 2 * Math.PI * coils;
            // Leg 1 stays where it is and leg 2 turns. A left-hand spring is the mirror image.
            const at = (x, f, r, along) => [x, r * Math.cos(f) - along * Math.sin(f), hand * (r * Math.sin(f) + along * Math.cos(f))];
            const pts = [], N = Math.round(coils * 36), steps = 12;
            const leg = (x, f, e, l) => {
                const out = [];
                for (let k = 1; k <= steps; k++) {
                    const t = l * k / steps;
                    out.push(legs === 'Radial' ? at(x, f, R + t, 0) : legs === 'Axial' ? at(x + e * t, f, R, 0) : at(x, f, R, e * t));
                }
                return out;
            };
            if (l1 > 0) pts.push(...leg(-rise / 2, 0, -1, l1).reverse());
            for (let i = 0; i <= N; i++) pts.push(at(rise * (i / N - 0.5), end * i / N, R, 0));
            if (l2 > 0) pts.push(...leg(rise / 2, end, 1, l2));
            gSpring.add(H.tube(pts, d / 2, mWire));
        }
        rebuild(0);
        const legend = [{ color: '#B8C0CC', label: `Wire Ø${fmt(d)} mm, wound ${p.left ? 'left' : 'right'} hand` }];
        const layers = { spring: gSpring };
        if (mandrel > 0) {
            gMandrel.add(H.cylX(mandrel / 2, Lk * 1.6, mMandrel, 72));
            layers.mandrel = gMandrel;
            legend.push({ color: GREEN, label: `Mandrel Ø${fmt(mandrel)} (length is representative)` });
        }
        return {
            title: `d=${fmt(d)} · Dm=${fmt(Dm)} · n=${fmt(n)} · legs ${fmt(l1)} / ${fmt(l2)} mm, ${legs.toLowerCase()} · load ${p.opening ? 'opens' : 'closes'} the coils`,
            legend, layers,
            explode: mandrel > 0 ? { mandrel: [-Lk * 2, 0, 0] } : {},
            ghosts: mandrel > 0 ? [mMandrel] : [],
            camera: { turn: 0.3, radius: 30, target: [0, 0, 0] },
            extra: { label: 'State', states: states.map(s => s.label), apply: i => rebuild(states[Math.min(i, states.length - 1)].a) }
        };
    };

    /* ------------------------------------------------------------------ O-ring */
    BUILDERS['o-ring'] = function (THREE, p, H) {
        const kind = String(p.kind || 'Piston'), face = kind.startsWith('Face');
        const section = num(p.section, 3.53), depth = num(p.depth, 2.9), w = num(p.w, 4.8);
        const mIn = H.mat(hex(STEEL), { metalness: 0.6, roughness: 0.38, side: THREE.DoubleSide });
        const mOut = H.mat(hex(GREEN), { metalness: 0.4, roughness: 0.5, side: THREE.DoubleSide });
        const mRing = H.mat(0x34383F, { metalness: 0.05, roughness: 0.75 }), mBack = H.mat(0xE9E4D4, { metalness: 0.05, roughness: 0.7 });
        const PHI = Math.PI * 1.5, gIn = new THREE.Group(), gOut = new THREE.Group(), gRing = new THREE.Group();

        // Pressed to the depth of the gland, the section keeps its area: as good as an ellipse.
        const high = Math.min(section, depth), wide = section * section / high;
        const oval = (x, r, ax, rad) => Array.from({ length: 36 }, (_, i) => [x + ax / 2 * Math.cos(i * Math.PI / 18), r + rad / 2 * Math.sin(i * Math.PI / 18)]);
        const turned = (grp, profile, m, all) => grp.add(H.lathe(profile, 0, all ? Math.PI * 2 : PHI, m, all ? 128 : 96));
        let title, legend, explode, back = !!p.backup;

        if (face) {
            const ri = num(p.faceInner, 60) / 2, ro = num(p.faceOuter, 70) / 2, gap = signed(p.gap), deep = depth - gap;
            const R = ro + 2.2 * w, t = 3 * deep;
            turned(gIn, [[-t, 0], [-t, R], [0, R], [0, ro], [-deep, ro], [-deep, ri], [0, ri], [0, 0]], mIn);
            turned(gOut, [[gap, 0], [gap, R], [gap + t * 0.7, R], [gap + t * 0.7, 0]], mOut);
            // Pressure from inside pushes the ring against the outer wall, pressure from outside against the inner one.
            const r = kind === 'FaceInternal' ? ro - wide / 2 : ri + wide / 2;
            turned(gRing, oval(-deep + high / 2, r, high, wide), mRing, true);
            back = false;
            title = `Face seal · groove Ø${fmt(2 * ri)} / Ø${fmt(2 * ro)} × ${fmt(deep)} mm deep · pressure from ${kind === 'FaceInternal' ? 'inside' : 'outside'}`;
            legend = [{ color: STEEL, label: 'Plate with the groove (outside is representative)' }, { color: GREEN, label: 'Cover' }];
            explode = { cover: [t * 5, 0, 0], ring: [t * 2.5, 0, 0] };
        } else {
            const bore = num(p.bore, 80) / 2, shaft = num(p.shaft, 79.9) / 2, groove = num(p.groove, 74) / 2, L = Math.max(5 * w, 0.35 * bore), wall = Math.max(2.5 * w, 0.12 * bore);
            const piston = kind === 'Piston', bottom = piston ? groove : shaft, x = back ? -w * 0.15 : 0;
            if (piston) {
                turned(gIn, [[-L / 2, 0], [-L / 2, shaft], [-w / 2, shaft], [-w / 2, groove], [w / 2, groove], [w / 2, shaft], [L / 2, shaft], [L / 2, 0]], mIn);
                turned(gOut, [[-L * 0.9, bore], [-L * 0.9, bore + wall], [L * 0.9, bore + wall], [L * 0.9, bore]], mOut);
            } else {
                turned(gIn, [[-L * 1.1, 0], [-L * 1.1, shaft], [L * 1.1, shaft], [L * 1.1, 0]], mIn);
                const R = groove + wall;
                turned(gOut, [[-L / 2, bore], [-L / 2, R], [L / 2, R], [L / 2, bore], [w / 2, bore], [w / 2, groove], [-w / 2, groove], [-w / 2, bore]], mOut);
            }
            turned(gRing, oval(x, bottom + high / 2, wide, high), mRing, true);
            if (back) {
                const lo = piston ? groove : shaft, hi = piston ? bore : groove, t = Math.max(w * 0.08, Math.min(w * 0.25, w / 2 - x - wide / 2));
                turned(gRing, [[w / 2 - t, lo], [w / 2 - t, hi], [w / 2, hi], [w / 2, lo]], mBack, true);
            }
            title = piston ? `Piston seal · bore Ø${fmt(2 * bore)} · piston Ø${fmt(2 * shaft)} · groove Ø${fmt(2 * groove)} × ${fmt(w)} mm`
                           : `Rod seal · rod Ø${fmt(2 * shaft)} · housing Ø${fmt(2 * bore)} · groove Ø${fmt(2 * groove)} × ${fmt(w)} mm`;
            legend = [{ color: STEEL, label: piston ? 'Piston with the groove' : 'Rod' }, { color: GREEN, label: piston ? 'Cylinder' : 'Housing with the groove' }];
            explode = piston ? { cover: [L * 2.4, 0, 0] } : { body: [-L * 2.6, 0, 0] };
        }
        legend.push({ color: '#34383F', label: `O-ring ${fmt(num(p.inside, 75))} × ${fmt(section)} mm, pressed to ${fmt(high)} mm` });
        if (back) legend.push({ color: '#E9E4D4', label: 'Back-up ring (thickness is representative, pressure from the left)' });
        legend.push({ color: '#6c757d', label: 'Nominal sizes, lengths and walls are representative' });
        return {
            title, legend,
            layers: { body: gIn, ring: gRing, cover: gOut },
            explode, ghosts: [],
            camera: { turn: 0.15, radius: 20, target: [0, 0, 0] }
        };
    };

    /* ----------------------------------------------------------- moment of inertia */
    /** The outlines of a section, the outside first, in x and y from its centroid. */
    function sectionOutline(H, p) {
        const kind = String(p.shape || 'Rectangle'), b = num(p.b, 100), h = num(p.h, 100), tf = num(p.tf, 10), tw = num(p.tw, 10);
        const bi = num(p.bi, 0), hi = num(p.hi, 0);
        const box = (x0, y0, x1, y1) => [[x0, y0], [x1, y0], [x1, y1], [x0, y1]];
        // Outline from the lower left corner of the section, as the page draws it.
        return {
            Rectangle: () => [box(0, 0, b, h)],
            HollowRectangle: () => [box(0, 0, b, h), box((b - bi) / 2, (h - hi) / 2, (b + bi) / 2, (h + hi) / 2)],
            Circle: () => [H.circle(b / 2, 128).map(q => [q[0] + b / 2, q[1] + b / 2])],
            HollowCircle: () => [H.circle(b / 2, 128), H.circle(bi / 2, 128)].map(c => c.map(q => [q[0] + b / 2, q[1] + b / 2])),
            IBeam: () => [[[0, 0], [b, 0], [b, tf], [(b + tw) / 2, tf], [(b + tw) / 2, h - tf], [b, h - tf], [b, h], [0, h], [0, h - tf], [(b - tw) / 2, h - tf], [(b - tw) / 2, tf], [0, tf]]],
            CChannel: () => [[[0, 0], [b, 0], [b, tf], [tw, tf], [tw, h - tf], [b, h - tf], [b, h], [0, h]]],
            TSection: () => [[[(b - tw) / 2, 0], [(b + tw) / 2, 0], [(b + tw) / 2, h - tf], [b, h - tf], [b, h], [0, h], [0, h - tf], [(b - tw) / 2, h - tf]]],
            LSection: () => [[[0, 0], [b, 0], [b, tf], [tf, tf], [tf, h], [0, h]]]
        }[kind]().map(c => c.map(q => [q[0] - signed(p.cx), q[1] - signed(p.cy)]));
    }

    BUILDERS['moment-of-inertia'] = function (THREE, p, H) {
        const b = num(p.b, 100), h = num(p.h, 100), length = num(p.length, 1000);
        const outline = sectionOutline(H, p);

        const size = Math.max(b, h), shown = Math.min(length, 5 * size);
        const mBar = H.mat(hex(STEEL), { metalness: 0.5, roughness: 0.42 });
        const mAxis = H.mat(hex(BLUE), { emissive: 0x12304a }), mMain = H.mat(hex(ORANGE), { emissive: 0x5a2408 });
        const gBar = new THREE.Group(), gAxes = new THREE.Group();
        gBar.add(H.prism(H.polygon(outline[0], outline.slice(1)), shown, mBar));

        // Axes through the centroid, on the end that faces the viewer. Angles run from X, seen from there.
        const line = (deg, m, l) => {
            const bar = new THREE.Mesh(new THREE.CylinderGeometry(size * 0.006, size * 0.006, l, 12), m);
            bar.rotation.x = (deg - 90) * Math.PI / 180;        // the cylinder stands along Y, which is 90 deg
            bar.position.x = shown / 2 + size * 0.012;
            bar.userData.noEdges = true;
            gAxes.add(bar);
        };
        const angle = signed(p.angle), turned = Math.abs(Math.sin(2 * angle * Math.PI / 180)) > 1e-6;
        line(0, mAxis, b * 1.35); line(90, mAxis, h * 1.35);
        const legend = [
            { color: STEEL, label: length > shown ? `Section, ${fmt(shown)} of ${fmt(length)} mm shown` : `Bar, ${fmt(length)} mm long` },
            { color: BLUE, label: 'Axes X and Y through the centroid' }
        ];
        if (turned) {
            line(angle, mMain, size * 1.3); line(angle + 90, mMain, size * 1.3);
            legend.push({ color: ORANGE, label: `Principal axes, turned by ${angle.toFixed(1)}°` });
        }
        return {
            title: `${String(p.name || 'Section')} · ${fmt(b)} × ${fmt(h)} mm`,
            legend,
            layers: { bar: gBar, axes: gAxes },
            explode: {}, ghosts: [],
            camera: { turn: 0.3, radius: 20, target: [0, 0, 0] }
        };
    };

    /* ---------------------------------------------------------------- buckling */
    BUILDERS['buckling'] = function (THREE, p, H) {
        const b = num(p.b, 60), h = num(p.h, 60), length = num(p.length, 2000), ends = String(p.ends || 'Pinned');
        // A slender bar at its true length is a line. Shown shorter, with the section to scale.
        const size = Math.max(b, h), shown = Math.min(length, 12 * size), sway = shown * 0.09, k = 4.49341;
        const outline = sectionOutline(H, p), way = signed(p.way) * Math.PI / 180;
        const mode = s => /^FixedFree/.test(ends) ? 1 - Math.cos(Math.PI * s / 2)
            : /^FixedPinned/.test(ends) ? (Math.sin(k * s) - k * Math.cos(k * s) - k * s + k) / 6.28
            : /^FixedFixed/.test(ends) ? (1 - Math.cos(2 * Math.PI * s)) / 2 : Math.sin(Math.PI * s);
        const mBar = H.mat(hex(BLUE), { metalness: 0.4, roughness: 0.42 }), mStraight = H.ghost(hex(STEEL), 0.32);
        const mEnd = H.mat(hex(GREEN)), mForce = H.mat(hex(ORANGE), { emissive: 0x5a2408 });
        const gBar = new THREE.Group(), gStraight = new THREE.Group(), gEnds = new THREE.Group(), gForce = new THREE.Group();
        const shape = () => H.polygon(outline[0], outline.slice(1));

        const bend = part => {
            const geometry = new THREE.ExtrudeGeometry(shape(), { depth: shown, bevelEnabled: false, steps: 60, curveSegments: 1 });
            const pos = geometry.attributes.position;
            for (let i = 0; i < pos.count; i++) {
                const w = sway * part * mode(pos.getZ(i) / shown);
                pos.setXYZ(i, pos.getX(i) + w * Math.cos(way), pos.getY(i) + w * Math.sin(way), pos.getZ(i) - shown / 2);
            }
            geometry.computeVertexNormals();
            const mesh = new THREE.Mesh(geometry, mBar);
            mesh.rotation.y = Math.PI / 2;                       // z of the shape runs along X, as with prism()
            return mesh;
        };
        gBar.add(bend(1));
        gStraight.add(H.prism(shape(), shown, mStraight));

        // The held end is at the left, the force comes from the right.
        const t = size * 0.25, x0 = shown / 2 + t / 2, plate = (x, r) => { const m = H.cylX(r, t, mEnd); m.position.x = x; gEnds.add(m); };
        plate(-x0, size * (/^Fixed/.test(ends) ? 1.1 : 0.75));
        if (!/^FixedFree/.test(ends)) plate(x0, size * (/^FixedFixed/.test(ends) ? 1.1 : 0.75));
        const free = /^FixedFree/.test(ends), at = free ? shown / 2 + 0.02 * size : x0 + t / 2;
        const from = [signed(p.ex), signed(p.ey)].map((e, i) => Math.max(-size, Math.min(size, e)) + (free ? sway * (i ? Math.sin(way) : Math.cos(way)) : 0));
        const long = size * 1.6;
        gForce.add(H.arrow([at, from[1], -from[0]], [-1, 0, 0], long, mForce));
        return {
            title: `Section ${fmt(b)} × ${fmt(h)} mm · length ${fmt(length)} mm · bends about ${p.axis || 'x'}`,
            legend: [
                { color: BLUE, label: 'Buckled bar, bent far more than in reality' },
                { color: STEEL, label: length > shown ? `Straight bar, ${fmt(shown)} of ${fmt(length)} mm long here` : 'Straight bar' },
                { color: GREEN, label: 'What holds the ends (size is representative)' },
                { color: ORANGE, label: 'Force' }
            ],
            layers: { bar: gBar, straight: gStraight, ends: gEnds, force: gForce },
            explode: {}, ghosts: [],
            camera: { turn: 0.6, radius: 20, target: [0, 0, 0] }
        };
    };

    /* ------------------------------------------------------------------- shaft */
    BUILDERS['shaft'] = function (THREE, p, H) {
        const seg = (p.segments || []).map(s => ({ l: num(s.l, 10), r: num(s.d, 20) / 2, b: num(s.bore, 0) / 2, f: num(s.fillet, 0) }));
        const total = seg.reduce((t, s) => t + s.l, 0), biggest = Math.max(...seg.map(s => s.r)), X = x => x - total / 2;
        let run = 0;
        seg.forEach(s => { s.x0 = run; run += s.l; s.x1 = run; });
        const under = x => seg.find(s => x <= s.x1 + 1e-9) || seg[seg.length - 1];

        const hollow = seg.some(s => s.b > 0);
        const mShaft = hollow ? H.ghost(hex(STEEL), 0.55) : H.mat(hex(STEEL), { metalness: 0.55, roughness: 0.4, side: THREE.DoubleSide });
        const mDark = H.mat(0x15181D, { metalness: 0.1, roughness: 0.9, side: THREE.DoubleSide });
        const gShaft = new THREE.Group(), gBearings = new THREE.Group(), gParts = new THREE.Group(), gForces = new THREE.Group();

        /*
         * The outside, row by row along the axis: { x, r } and, inside a keyway, the slot. Neighbouring
         * rows are joined, two rows at the same place make a face across the axis. That way a keyway is
         * a real pocket in one closed skin, and no seam shows where it ends.
         */
        const rows = [], features = (p.notches || []).map(n => Object.assign({}, n));
        seg.forEach((s, i) => {
            const left = seg[i - 1], right = seg[i + 1];
            const fl = left && left.r > s.r ? Math.min(left.f, left.r - s.r, s.l / 3) : 0;
            const fr = right && right.r > s.r ? Math.min(s.f, right.r - s.r, s.l / 3) : 0;
            if (fl > 0) for (let k = 0; k <= 6; k++) { const t = k / 6 * Math.PI / 2; rows.push({ x: s.x0 + fl * (1 - Math.cos(t)), r: s.r + fl * (1 - Math.sin(t)) }); }
            else rows.push({ x: s.x0, r: s.r });
            let at = s.x0 + fl;
            features.filter(n => under(n.x) === s && (n.type === 'Keyway' || n.type === 'RetainingRing' || n.type === 'Custom' && n.root > 0)).sort((a, b) => a.x - b.x).forEach(n => {
                const w = n.type === 'Keyway' ? Math.min(3.2 * s.r, 0.7 * s.l) : Math.max(1.1, 0.09 * s.r);
                const from = Math.max(at, n.x - w / 2), to = Math.min(s.x1 - fr, n.x + w / 2);
                if (to - from < 1e-3) return;
                const inside = n.type === 'Keyway' ? { r: s.r, half: Math.min(num(n.width, 0.5 * s.r) / 2, 0.8 * s.r), floor: s.r - num(n.depth, 0.2 * s.r) } : { r: Math.min(s.r, num(n.root, 1.88 * s.r) / 2) };
                rows.push({ x: from, r: s.r }, Object.assign({ x: from }, inside), Object.assign({ x: to }, inside), { x: to, r: s.r });
                at = to;
            });
            if (fr > 0) for (let k = 0; k <= 6; k++) { const t = k / 6 * Math.PI / 2; rows.push({ x: s.x1 - fr * (1 - Math.sin(t)), r: s.r + fr * (1 - Math.cos(t)) }); }
            else rows.push({ x: s.x1, r: s.r });
        });
        const slot = 8, round = 88, widest = Math.max(0.05, ...rows.filter(r => r.half).map(r => Math.asin(r.half / r.r)));
        const ring = row => {                                   // slot columns first, then once around
            const out = [], a = row.half ? Math.asin(row.half / row.r) : widest;
            for (let j = 0; j <= slot; j++) {
                if (!row.half) { const t = -a + 2 * a * j / slot; out.push([row.r * Math.cos(t), row.r * Math.sin(t)]); continue; }
                const top = Math.sqrt(row.r * row.r - row.half * row.half);
                out.push(j === 0 ? [top, -row.half] : j === slot ? [top, row.half] : [row.floor, row.half * (2 * (j - 1) / (slot - 2) - 1)]);
            }
            for (let j = 0; j <= round; j++) { const t = a + (2 * Math.PI - 2 * a) * j / round; out.push([row.r * Math.cos(t), row.r * Math.sin(t)]); }
            return out;
        };
        const pos = [], idx = [];                               // no corner is shared between strips, so edges stay sharp
        for (let i = 0; i + 1 < rows.length; i++) {
            const A = ring(rows[i]), B = ring(rows[i + 1]), xa = X(rows[i].x), xb = X(rows[i + 1].x);
            if (Math.abs(xa - xb) < 1e-9 && Math.abs(rows[i].r - rows[i + 1].r) < 1e-9 && !rows[i].half === !rows[i + 1].half) continue;
            [[0, slot, false], [slot + 1, slot + 1 + round, true]].forEach(([from, to, smooth]) => {
                const put = (x, q) => { pos.push(x, q[0], q[1]); return pos.length / 3 - 1; };
                let a = 0, b = 0;
                for (let j = from; j < to; j++) {
                    if (!smooth || j === from) { a = put(xa, A[j]); b = put(xb, B[j]); }
                    const c = put(xa, A[j + 1]), e = put(xb, B[j + 1]);
                    idx.push(a, c, b, c, e, b);
                    a = c; b = e;
                }
            });
        }
        const skin = new THREE.BufferGeometry();
        skin.setAttribute('position', new THREE.Float32BufferAttribute(pos, 3));
        skin.setIndex(idx);
        skin.computeVertexNormals();
        gShaft.add(new THREE.Mesh(skin, mShaft));

        // The ends and the bore, open towards the outside.
        const line = [[X(0), seg[0].r]];
        seg.forEach(s => line.push([X(s.x0), s.b], [X(s.x1), s.b]));
        line.push([X(total), seg[seg.length - 1].r]);
        const inside = new THREE.LatheGeometry(line.reduce((l, q) => l.concat([new THREE.Vector2(q[1], q[0]), new THREE.Vector2(q[1], q[0])]), []), 96);
        inside.rotateZ(-Math.PI / 2);
        gShaft.add(new THREE.Mesh(inside, mShaft));

        // A hole across the shaft: its two mouths, laid on the round surface. It runs from top to bottom.
        const holes = features.filter(n => n.type === 'TransverseHole' && num(n.hole, 0) > 0);
        holes.forEach(n => [1, -1].forEach(side => {
            const r = under(n.x).r, a = Math.min(n.hole / 2, 0.98 * r), g = new THREE.RingGeometry(0, a, 48, 8), q = g.attributes.position;
            for (let i = 0; i < q.count; i++) { const u = q.getX(i), v = q.getY(i); q.setXYZ(i, u, side * Math.sqrt(r * r - v * v) * 1.002, v); }
            g.computeVertexNormals();
            gShaft.add(H.at(new THREE.Mesh(g, mDark), X(n.x)));
        }));

        const legend = [{ color: STEEL, label: `Shaft, ${fmt(total)} mm` + (hollow ? ', with its bore' : '') }];
        const mats = { ring: H.mat(hex(BLUE), { metalness: 0.5, roughness: 0.4, side: THREE.DoubleSide }), rolling: H.mat(0xE3E7EC, { metalness: 0.75, roughness: 0.25 }) };
        const kinds = { DeepGrooveBall: 'ball', CylindricalRoller: 'cylindrical', TaperedRoller: 'tapered', SelfAligning: 'selfaligning' };
        (p.bearings || []).forEach(b => {
            const r = under(b.x).r, D = 2 * r + Math.max(1.5 * r, 14), B = Math.max(0.55 * r, 6);
            const made = H.bearing({ kind: kinds[b.type] || 'ball', d: 2 * r, D, B }, mats);
            [made.inner, made.rolling, made.outer].forEach(g => { const o = new THREE.Group(); o.add(g); gBearings.add(H.at(o, X(b.x))); });
        });
        legend.push({ color: BLUE, label: 'Bearings (size is representative)' });

        const mGear = H.mat(hex(GREEN), { metalness: 0.4, roughness: 0.5, side: THREE.DoubleSide }), mForce = H.mat(0xD9482B, { metalness: 0.2, roughness: 0.5 });
        const reach = {}, seen = {};
        (p.loads || []).filter(l => l.kind !== 'Force').forEach(l => {
            const s = under(l.x), r = s.r, w = Math.min(Math.max(0.9 * r, 6), 0.9 * s.l) / 2, known = num(l.d, 0) / 2 > r, R = known ? l.d / 2 : 1.9 * r, g = new THREE.Group();
            const rim = 0.12 * r + 2, turned = profile => g.add(H.lathe(profile, 0, Math.PI * 2, mGear, 96));
            if (l.kind === 'BevelGear') {
                const slope = Math.min(Math.tan(num(l.cone, 45) * Math.PI / 180), 2.5) * (l.tipRight ? -1 : 1);
                const at = x => Math.max(R + x * slope, r * 1.05);
                turned([[-w, r], [-w, at(-w)], [w, at(w)], [w, r]]);
            } else if (l.kind === 'Pulley' && l.pull === 'VBelt') {
                turned([[-w, r], [-w, R], [-0.85 * w, R], [-0.6 * w, R - rim], [-0.4 * w, R - rim], [-0.15 * w, R], [0.15 * w, R], [0.4 * w, R - rim], [0.6 * w, R - rim], [0.85 * w, R], [w, R], [w, r]]);
            } else if (l.kind === 'Pulley' && l.pull === 'Chain') {
                turned([[-w, r], [-w, r * 1.35], [-0.25 * w, r * 1.35], [-0.25 * w, R - rim], [-0.08 * w, R], [0.08 * w, R], [0.25 * w, R - rim], [0.25 * w, r * 1.35], [w, r * 1.35], [w, r]].map(q => [q[0], Math.min(Math.max(q[1], r), Math.max(R, r * 1.4))]));
            } else if (l.kind === 'Coupling') {
                turned([[-w * 1.3, r], [-w * 1.3, r * 1.3], [-0.4 * w, r * 1.3], [-0.4 * w, R], [0.4 * w, R], [0.4 * w, r * 1.3], [w * 1.3, r * 1.3], [w * 1.3, r]]);
            } else {
                turned([[-w, r], [-w, R], [w, R], [w, r]]);
            }
            gParts.add(H.at(g, X(l.x)));
            reach[l.x] = Math.max(reach[l.x] || 0, R);
            seen[l.kind] = true;
        });
        if (gParts.children.length) legend.push({ color: GREEN, label: (seen.Gear || seen.BevelGear ? 'Gears by their pitch surface, without teeth' : 'Parts on the shaft') + ' (widths are representative)' });

        // Forces entered by hand, each ending on what it presses on.
        (p.loads || []).filter(l => l.kind === 'Force').forEach(l => {
            const across = Math.hypot(signed(l.fy), signed(l.fz)), r = reach[l.x] || under(l.x).r, size = 1.8 * biggest;
            if (across > 0) { const y = l.fy / across, z = l.fz / across; gForces.add(H.arrow([X(l.x), -y * r, -z * r], [0, y, z], size, mForce)); }
            if (signed(l.fx) !== 0) { const e = Math.sign(l.fx); gForces.add(H.arrow([X(l.x) + e * size / 2, r + 0.25 * biggest, 0], [e, 0, 0], size, mForce)); }
        });
        const layers = { shaft: gShaft, bearings: gBearings };
        if (gParts.children.length) layers.parts = gParts;
        if (gForces.children.length) { layers.forces = gForces; legend.push({ color: '#D9482B', label: 'Forces entered by hand (direction only)' }); }
        if (features.some(n => n.type === 'Keyway')) legend.push({ color: '#6c757d', label: 'Keyways: section by DIN 6885 where it covers the diameter, length is representative' });
        if (holes.length) legend.push({ color: '#15181D', label: 'Hole across the shaft' });
        return {
            title: `${seg.length} segment${seg.length > 1 ? 's' : ''} · ${fmt(total)} mm · Ø${fmt(2 * Math.min(...seg.map(s => s.r)))} to Ø${fmt(2 * biggest)}`,
            legend, layers,
            explode: { bearings: [0, biggest * 5, 0], parts: [0, -biggest * 5 - 20, 0], forces: [0, -biggest * 5 - 20, 0] },
            ghosts: hollow ? [mShaft] : [],
            camera: { turn: 0.6, radius: 40, target: [0, 0, 0] }
        };
    };

    // ------------------------------------------------------------- utilities

    function num(v, dflt) {
        const n = typeof v === 'number' ? v : parseFloat(v);
        return (isFinite(n) && n > 0) ? n : dflt;
    }
    function fmt(v) {
        if (!isFinite(v)) return '-';
        return Math.abs(v) >= 100 ? v.toFixed(0) : (Math.abs(v) >= 10 ? v.toFixed(1) : v.toFixed(2));
    }

    // ------------------------------------------------------------- overlay UI

    function buildOverlay() {
        injectStyles();
        const ov = document.createElement('div');
        ov.className = 'mek3d-overlay';
        ov.innerHTML =
            '<div class="mek3d-canvas"></div>' +
            '<button class="mek3d-close" title="Close (Esc)">&times;</button>' +
            '<div class="mek3d-ui"></div>' +
            '<div class="mek3d-legend"></div>' +
            '<div class="mek3d-measure"></div>' +
            '<div class="mek3d-hint">Drag: rotate · Wheel: zoom · Right-drag: pan · ' +
            'Measure: snaps to corners &amp; edges · Esc: close</div>' +
            '<div class="mek3d-title"></div>' +
            '<div class="mek3d-msg"><div class="mek3d-spin"></div><div>Loading 3D view…</div></div>';
        document.body.appendChild(ov);
        document.body.style.overflow = 'hidden';
        return ov;
    }

    function showMessage(ov, html) {
        const m = ov.querySelector('.mek3d-msg');
        m.innerHTML = html;
        m.style.display = 'flex';
    }

    // ------------------------------------------------------------------ open

    function open(moduleKey, params) {
        if (session) close();

        const ov = buildOverlay();
        const esc = e => { if (e.key === 'Escape') close(); };
        document.addEventListener('keydown', esc);
        ov.querySelector('.mek3d-close').onclick = close;
        session = { ov, esc, raf: null, renderer: null, disposables: [] };

        if (!BUILDERS[moduleKey]) {
            showMessage(ov, '<div>No 3D view is defined for this module yet.</div>');
            return Promise.resolve();
        }

        return loadThree()
            .then(THREE => { if (session && session.ov === ov) start(THREE, ov, moduleKey, params || {}); })
            .catch(err => showMessage(ov, '<div>' + (err.message || 'Failed to load the 3D view.') + '</div>'));
    }

    /**
     * Case-insensitive view of the parameters a builder receives.
     *
     * IJSRuntime serialises with JsonSerializerDefaults.Web, which camelCases every
     * property name. So a Build3dParameters() key that starts with a capital never
     * arrives under the name the builder reads: `L` lands as `l`, `Da` as `da`,
     * `Dm`/`L0`/`Lc`/`L1`/`L2` as `dm`/`l0`/`lc`/`l1`/`l2`, `Dhub` as `dhub`. The
     * builder then read `undefined` and silently fell back to a hardcoded default,
     * so the viewer drew a plausible-looking model that was NOT the user's
     * calculation - worst in compression-spring, where nearly every dimension is
     * an uppercase key.
     *
     * Reading case-insensitively removes the trap for good, instead of relying on
     * everyone remembering to keep both sides lowercase. (Same serializer-defaults
     * trap as the jsonb one in the library rules - it has now bitten three times.)
     */
    function caseInsensitiveParams(params) {
        const map = {};
        Object.keys(params || {}).forEach(k => {
            const lk = k.toLowerCase();
            // Two keys differing only in case would be indistinguishable after
            // serialisation anyway - flag it rather than silently picking one.
            if (lk in map) console.warn('[mekanika3d] parameter case collision:', k);
            map[lk] = params[k];
        });
        return new Proxy(map, {
            get: (t, prop) => typeof prop === 'string' ? t[prop.toLowerCase()] : t[prop],
            has: (t, prop) => typeof prop === 'string' ? prop.toLowerCase() in t : prop in t
        });
    }

    function start(THREE, ov, moduleKey, params) {
        const H = makeHelpers(THREE);
        let spec;
        try {
            spec = BUILDERS[moduleKey](THREE, caseInsensitiveParams(params), H);
        } catch (e) {
            console.error('[mekanika3d] builder failed', e);
            showMessage(ov, '<div>The geometry could not be generated from these inputs.</div>');
            return;
        }
        ov.querySelector('.mek3d-msg').style.display = 'none';

        const host = ov.querySelector('.mek3d-canvas');
        const W = () => host.clientWidth, Hh = () => host.clientHeight;

        const scene = new THREE.Scene();
        scene.background = new THREE.Color(0x1a1d23);
        const camera = new THREE.PerspectiveCamera(45, W() / Hh(), 0.5, 20000);
        const renderer = new THREE.WebGLRenderer({ antialias: true });
        renderer.setSize(W(), Hh());
        renderer.setPixelRatio(Math.min(devicePixelRatio, 2));
        renderer.shadowMap.enabled = true;
        host.appendChild(renderer.domElement);
        session.renderer = renderer;

        scene.add(new THREE.AmbientLight(0xffffff, 0.52));
        scene.add(new THREE.HemisphereLight(0xbcd3ff, 0x2a2f38, 0.72));
        const key = new THREE.DirectionalLight(0xffffff, 0.9);
        key.position.set(240, 400, 280);
        scene.add(key);
        const fill = new THREE.DirectionalLight(0xffffff, 0.25);
        fill.position.set(-220, 160, -220);
        scene.add(fill);

        const root = new THREE.Group();
        scene.add(root);
        // -0.5 looks almost along the X axis, which suits wheels; long parts ask for a turn that shows their side.
        const home = spec.camera && spec.camera.turn !== undefined ? spec.camera.turn : -0.5;
        root.rotation.y = home;

        const layers = spec.layers || {};
        Object.keys(layers).forEach(k => root.add(layers[k]));

        // Where each layer sits before any explode offset. Captured once, here, because the
        // explode animation runs every frame and would otherwise overwrite it - see applyExplode.
        const layerHome = {};
        Object.keys(layers).forEach(k => layerHome[k] = layers[k].position.clone());

        // ---- edge overlays (legibility + snap targets)
        //
        // Metallic faces blend into one another, so without outlines the user
        // cannot tell where an edge is - let alone click one. EdgesGeometry keeps
        // only edges whose adjoining faces meet above a threshold angle, so it
        // emits the REAL geometric edges (rims, keyway walls, cut faces) and skips
        // the smooth tessellation seams of a cylinder. Those same edges become the
        // snap targets for the measure tool.
        const EDGE_ANGLE = 24;
        const edgeMat = new THREE.LineBasicMaterial({ color: 0x0d1014,
                                                      transparent: true, opacity: 0.6 });
        let snapSegments = [];   // { mesh, a:Vector3(local), b:Vector3(local) }

        function buildEdges() {
            const stale = [];
            root.traverse(o => { if (o.userData && o.userData.isEdgeOverlay) stale.push(o); });
            stale.forEach(o => { if (o.parent) o.parent.remove(o); o.geometry.dispose(); });
            snapSegments = [];

            const meshes = [];
            root.traverse(o => {
                if (o.isMesh && !o.userData.isEdgeOverlay && !o.userData.noEdges) meshes.push(o);
            });
            meshes.forEach(m => {
                let eg;
                try { eg = new THREE.EdgesGeometry(m.geometry, EDGE_ANGLE); }
                catch (e) { return; }
                if (!eg.attributes.position || eg.attributes.position.count === 0) { eg.dispose(); return; }

                const seg = new THREE.LineSegments(eg, edgeMat);
                seg.userData.isEdgeOverlay = true;
                seg.renderOrder = 2;
                m.add(seg);   // child of the mesh, so it moves with explode/state changes

                const pos = eg.attributes.position;
                for (let i = 0; i < pos.count; i += 2) {
                    snapSegments.push({
                        mesh: m,
                        a: new THREE.Vector3(pos.getX(i), pos.getY(i), pos.getZ(i)),
                        b: new THREE.Vector3(pos.getX(i + 1), pos.getY(i + 1), pos.getZ(i + 1))
                    });
                }
            });
        }
        buildEdges();

        const cam = spec.camera || {};
        const tgt = cam.target || [0, 0, 0];
        const target = new THREE.Vector3(tgt[0], tgt[1], tgt[2]);

        /*
         * Frame what was actually built, instead of trusting the builder's hand-tuned radius.
         *
         * The perspective camera's 45 degrees is the VERTICAL field of view; the horizontal
         * half-angle is scaled by the aspect ratio. In a narrow pane (the side panel runs about
         * 0,64) the horizontal angle is far tighter, and a radius tuned on a wide screen puts
         * part of the model off the sides. The gear pair showed this plainly: the pinion sat
         * fully in frame while the wheel was 41 % past the right edge, so the viewer looked
         * like it was drawing a single gear.
         *
         * So: measure the real vertices, take the radius that encloses them about the
         * builder's target, and back off far enough for the TIGHTER of the two half-angles.
         * cam.radius stays as a floor, which keeps a small part from filling the screen.
         */
        const fitRadius = apart => {
            const v = new THREE.Vector3(), moved = new THREE.Vector3();
            let far2 = 0, found = false;

            root.updateWorldMatrix(true, true);
            Object.keys(layers).forEach(name => {
                const away = apart && (spec.explode || {})[name] || [0, 0, 0];
                moved.set(away[0], away[1], away[2]).applyQuaternion(root.quaternion);
                layers[name].traverse(node => {
                    const pos = node.geometry && node.geometry.attributes && node.geometry.attributes.position;
                    if (!pos || (node.userData && node.userData.isEdgeOverlay)) return;
                    for (let i = 0; i < pos.count; i++) {
                        v.fromBufferAttribute(pos, i).applyMatrix4(node.matrixWorld).add(moved);
                        const d2 = v.distanceToSquared(target);
                        if (d2 > far2) far2 = d2;
                        found = true;
                    }
                });
            });
            if (!found || far2 <= 0) return 0;

            const vFov = 45 * Math.PI / 180;
            const aspect = Math.max(W() / Hh(), 0.2);
            const hFov = 2 * Math.atan(Math.tan(vFov / 2) * aspect);
            const half = Math.min(vFov, hFov) / 2;

            return Math.sqrt(far2) / Math.sin(half) * 1.06;        // 6 % breathing room
        };
        const baseRadius = Math.max(cam.radius || 300, fitRadius(false));
        // The exploded assembly is larger: the camera steps back by as much, whatever the zoom.
        const stepBack = Math.max(1, fitRadius(true) / baseRadius);

        const grid = new THREE.GridHelper(baseRadius * 4, 24, 0x3a4150, 0x2a2f38);
        grid.position.y = -baseRadius * 0.55;
        scene.add(grid);

        // ---- orbit
        let radius = baseRadius, theta = 0.95, phi = 1.15;
        const pan = new THREE.Vector3();
        function upd() {
            const st = Math.sin(phi) * radius, y = Math.cos(phi) * radius;
            camera.position.set(Math.sin(theta) * st + target.x + pan.x,
                                y + target.y + pan.y,
                                Math.cos(theta) * st + target.z + pan.z);
            camera.lookAt(target.x + pan.x, target.y + pan.y, target.z + pan.z);
        }
        upd();

        let drag = false, rmb = false, px = 0, py = 0;
        let downX = 0, downY = 0, travelled = 0;
        const el = renderer.domElement;
        const onDown = e => {
            drag = true; rmb = (e.button === 2);
            px = e.clientX; py = e.clientY;
            downX = e.clientX; downY = e.clientY; travelled = 0;
        };
        const onUp = e => {
            // A press that barely moved is a click, not an orbit drag - only then
            // does it place a measurement point.
            if (drag && measuring && travelled < 5 && e && e.button === 0) pickPoint(e);
            drag = false;
        };
        const onMove = e => {
            if (!drag) return;
            travelled = Math.max(travelled, Math.hypot(e.clientX - downX, e.clientY - downY));
            const dx = e.clientX - px, dy = e.clientY - py;
            px = e.clientX; py = e.clientY;
            if (rmb) {
                const ps = radius * 0.0016;
                const right = new THREE.Vector3(Math.cos(theta), 0, -Math.sin(theta));
                pan.addScaledVector(right, -dx * ps); pan.y += dy * ps;
            } else {
                theta -= dx * 0.006;
                phi = Math.max(0.15, Math.min(Math.PI - 0.15, phi - dy * 0.006));
            }
            upd();
        };
        const onWheel = e => {
            e.preventDefault();
            radius = Math.max(baseRadius * 0.15, Math.min(baseRadius * 6,
                     radius * (1 + Math.sign(e.deltaY) * 0.08)));
            upd();
        };
        const onCtx = e => e.preventDefault();
        // Hover snapping (measure mode only, and not while dragging the view).
        // Defined here but calls computeSnap/setHover, which are created in the
        // measurement block below - it only runs on real pointer events, by which
        // time everything is initialised.
        const onHover = e => {
            if (!measuring || drag) { if (measuring) setHover(null); return; }
            setHover(computeSnap(e.clientX, e.clientY));
        };
        el.addEventListener('mousedown', onDown);
        window.addEventListener('mouseup', onUp);
        window.addEventListener('mousemove', onMove);
        el.addEventListener('mousemove', onHover);
        el.addEventListener('wheel', onWheel, { passive: false });
        el.addEventListener('contextmenu', onCtx);

        let lastT = null;
        const onTS = e => { lastT = e.touches; };
        const onTM = e => {
            e.preventDefault();
            if (e.touches.length === 1 && lastT && lastT.length === 1) {
                theta -= (e.touches[0].clientX - lastT[0].clientX) * 0.006;
                phi = Math.max(0.15, Math.min(Math.PI - 0.15,
                      phi - (e.touches[0].clientY - lastT[0].clientY) * 0.006));
                upd();
            } else if (e.touches.length === 2 && lastT && lastT.length === 2) {
                const d0 = Math.hypot(lastT[0].clientX - lastT[1].clientX, lastT[0].clientY - lastT[1].clientY);
                const d1 = Math.hypot(e.touches[0].clientX - e.touches[1].clientX,
                                      e.touches[0].clientY - e.touches[1].clientY);
                if (d1 > 0) radius = Math.max(baseRadius * 0.15, Math.min(baseRadius * 6, radius * (d0 / d1)));
                upd();
            }
            lastT = e.touches;
        };
        el.addEventListener('touchstart', onTS, { passive: false });
        el.addEventListener('touchmove', onTM, { passive: false });

        // ---- measurement
        //
        // Model units are millimetres (the builders are fed engine values directly),
        // so raycast hit points give real dimensions with no scaling.
        //
        // Besides the straight point-to-point distance the panel breaks the result
        // into the axial component (X is the shaft axis in every module) and the
        // radial component, which is what you actually want when checking a
        // diameter, a keyway depth or a fit length.
        const measureGroup = new THREE.Group();
        scene.add(measureGroup);
        const raycaster = new THREE.Raycaster();
        const panel = ov.querySelector('.mek3d-measure');
        let measuring = false;
        let picks = [];

        // Marker that follows the cursor's snap point so the user sees exactly
        // which corner/edge will be picked before clicking.
        const hoverMarker = new THREE.Mesh(
            new THREE.SphereGeometry(baseRadius * 0.014, 16, 12),
            new THREE.MeshBasicMaterial({ color: 0x35E0C0, depthTest: false }));
        hoverMarker.renderOrder = 1000;
        hoverMarker.visible = false;
        scene.add(hoverMarker);

        const _proj = new THREE.Vector3();
        function toScreen(worldPt, rect) {
            _proj.copy(worldPt).project(camera);
            return { x: (_proj.x * 0.5 + 0.5) * rect.width,
                     y: (-_proj.y * 0.5 + 0.5) * rect.height,
                     behind: _proj.z > 1 };
        }
        function segDist2D(px, py, ax, ay, bx, by) {
            const dx = bx - ax, dy = by - ay;
            const len2 = dx * dx + dy * dy;
            let t = len2 > 0 ? ((px - ax) * dx + (py - ay) * dy) / len2 : 0;
            t = Math.max(0, Math.min(1, t));
            const cx = ax + t * dx, cy = ay + t * dy;
            return { dist: Math.hypot(px - cx, py - cy), t };
        }

        // Snap the cursor to the nearest real corner, then edge, then fall back to
        // the plain surface point. Corners win with a slightly wider radius so a
        // deliberate click near a vertex always lands exactly on it.
        const VERTEX_PX = 12, EDGE_PX = 9;
        const _wa = new THREE.Vector3(), _wb = new THREE.Vector3();
        function computeSnap(clientX, clientY) {
            const rect = el.getBoundingClientRect();
            const px = clientX - rect.left, py = clientY - rect.top;
            root.updateMatrixWorld(true);

            let best = null, bestD = Infinity, kind = null;

            // 1. corners (edge endpoints)
            for (const s of snapSegments) {
                _wa.copy(s.a).applyMatrix4(s.mesh.matrixWorld);
                const A = toScreen(_wa, rect);
                if (!A.behind) {
                    const d = Math.hypot(A.x - px, A.y - py);
                    if (d < VERTEX_PX && d < bestD) { bestD = d; best = _wa.clone(); kind = 'vertex'; }
                }
                _wb.copy(s.b).applyMatrix4(s.mesh.matrixWorld);
                const B = toScreen(_wb, rect);
                if (!B.behind) {
                    const d = Math.hypot(B.x - px, B.y - py);
                    if (d < VERTEX_PX && d < bestD) { bestD = d; best = _wb.clone(); kind = 'vertex'; }
                }
            }
            if (best) return { point: best, kind };

            // 2. nearest point along an edge
            bestD = Infinity;
            for (const s of snapSegments) {
                _wa.copy(s.a).applyMatrix4(s.mesh.matrixWorld);
                _wb.copy(s.b).applyMatrix4(s.mesh.matrixWorld);
                const A = toScreen(_wa, rect), B = toScreen(_wb, rect);
                if (A.behind || B.behind) continue;
                const r = segDist2D(px, py, A.x, A.y, B.x, B.y);
                if (r.dist < EDGE_PX && r.dist < bestD) {
                    bestD = r.dist; best = _wa.clone().lerp(_wb, r.t); kind = 'edge';
                }
            }
            if (best) return { point: best, kind };

            // 3. plain surface hit
            const ndc = new THREE.Vector2((px / rect.width) * 2 - 1, -(py / rect.height) * 2 + 1);
            raycaster.setFromCamera(ndc, camera);
            const hits = raycaster.intersectObject(root, true);
            for (const h of hits) {
                if (h.object.userData.isEdgeOverlay || h.object.userData.noEdges) continue;
                return { point: h.point.clone(), kind: 'surface' };
            }
            return null;
        }

        function setHover(snap) {
            if (!snap) { hoverMarker.visible = false; return; }
            hoverMarker.position.copy(snap.point);
            hoverMarker.material.color.setHex(
                snap.kind === 'vertex' ? 0x35E0C0 : snap.kind === 'edge' ? 0xFFD34D : 0x8b93a1);
            hoverMarker.visible = true;
        }

        function clearMeasure() {
            measureGroup.children.slice().forEach(c => {
                measureGroup.remove(c);
                if (c.geometry) c.geometry.dispose();
                if (c.material) c.material.dispose();
            });
            picks = [];
            hoverMarker.visible = false;
            drawPanel();
        }

        function drawPanel() {
            if (!measuring) { panel.style.display = 'none'; return; }
            panel.style.display = 'block';
            if (picks.length === 0) {
                panel.innerHTML = '<b>Measure</b><div>Hover a corner or edge — the marker ' +
                                  'shows the snap point — then click.</div>';
                return;
            }
            if (picks.length === 1) {
                panel.innerHTML = '<b>Measure</b><div>Click the second point.</div>';
                return;
            }
            const a = picks[0], c = picks[1];
            const dx = c.x - a.x, dy = c.y - a.y, dz = c.z - a.z;
            const row = (k, v) => '<div class="row"><span>' + k + '</span><span>' +
                                  v.toFixed(2) + ' mm</span></div>';
            panel.innerHTML = '<b>Measure</b>' +
                row('Distance', Math.hypot(dx, dy, dz)) +
                row('Axial (ΔX)', Math.abs(dx)) +
                row('Radial', Math.hypot(dy, dz)) +
                '<div style="margin-top:6px;color:#8b93a1">Click again for a new measurement.</div>';
        }

        function pickPoint(e) {
            const snap = computeSnap(e.clientX, e.clientY);
            if (!snap) return;

            if (picks.length >= 2) clearMeasure();
            const p = snap.point;
            picks.push(p);

            const dot = new THREE.Mesh(
                new THREE.SphereGeometry(baseRadius * 0.011, 16, 12),
                new THREE.MeshBasicMaterial({ color: 0xFFD34D, depthTest: false }));
            dot.position.copy(p);
            dot.renderOrder = 999;
            measureGroup.add(dot);

            if (picks.length === 2) {
                const line = new THREE.Line(
                    new THREE.BufferGeometry().setFromPoints(picks),
                    new THREE.LineBasicMaterial({ color: 0xFFD34D, depthTest: false }));
                line.renderOrder = 999;
                measureGroup.add(line);
            }
            drawPanel();
        }

        // ---- control buttons
        const ui = ov.querySelector('.mek3d-ui');
        const mkBtn = (label, on) => {
            const b = document.createElement('button');
            b.className = 'mek3d-btn' + (on ? ' on' : '');
            b.textContent = label;
            ui.appendChild(b);
            return b;
        };

        const ghosts = spec.ghosts || [];
        let transparent = true;
        if (ghosts.length) {
            const bT = mkBtn('Section view: transparent', true);
            const solidOpacity = 0.97;
            const baseOpacity = ghosts.map(m => m.opacity);
            bT.onclick = () => {
                transparent = !transparent;
                ghosts.forEach((m, i) => {
                    m.opacity = transparent ? baseOpacity[i] : solidOpacity;
                    m.transparent = true;
                    m.depthWrite = !transparent;
                    m.needsUpdate = true;
                });
                bT.textContent = 'Section view: ' + (transparent ? 'transparent' : 'solid');
                bT.classList.toggle('on', transparent);
            };
        }

        const bM = mkBtn('Measure: off', false);
        bM.onclick = () => {
            measuring = !measuring;
            clearMeasure();                       // also refreshes the panel
            el.style.cursor = measuring ? 'crosshair' : '';
            bM.textContent = 'Measure: ' + (measuring ? 'on' : 'off');
            bM.classList.toggle('on', measuring);
        };

        const explode = spec.explode || {};
        let exploded = false, expT = 0;
        if (Object.keys(explode).length) {
            const bE = mkBtn('Exploded view', false);
            bE.onclick = () => {
                exploded = !exploded;
                radius *= exploded ? stepBack : 1 / stepBack;
                upd();
                bE.classList.toggle('on', exploded);
                // Parts move when exploded, so any existing measurement would no
                // longer correspond to the assembled geometry.
                clearMeasure();
            };
        }

        if (spec.extra && spec.extra.states && spec.extra.states.length > 1) {
            let idx = 0;
            const bX = mkBtn(spec.extra.states[0], true);
            bX.onclick = () => {
                idx = (idx + 1) % spec.extra.states.length;
                spec.extra.apply(idx);
                bX.textContent = spec.extra.states[idx];
                buildEdges();     // meshes were rebuilt at a different length
                clearMeasure();
            };
        }

        let spin = false;
        const bS = mkBtn('Auto-rotate: off', false);
        bS.onclick = () => {
            spin = !spin;
            bS.textContent = 'Auto-rotate: ' + (spin ? 'on' : 'off');
            bS.classList.toggle('on', spin);
        };

        const bR = mkBtn('Reset view', false);
        bR.onclick = () => {
            radius = baseRadius * (exploded ? stepBack : 1); theta = 0.95; phi = 1.15;
            pan.set(0, 0, 0); root.rotation.y = home; upd();
        };

        // ---- legend + title
        const leg = ov.querySelector('.mek3d-legend');
        if (spec.legend && spec.legend.length) {
            leg.innerHTML = '<b>Components</b>' + spec.legend.map(i =>
                '<span class="mek3d-sw" style="background:' + i.color + '"></span>' + i.label).join('<br>');
        } else {
            leg.style.display = 'none';
        }
        ov.querySelector('.mek3d-title').textContent = spec.title || '';

        // ---- loop
        /*
         * The explode offset is ADDED to wherever the builder put the layer.
         *
         * This used to be a bare position.set(), which silently destroyed any position a
         * builder had assigned - and it ran every frame, so there was no way to see it in the
         * code that set the position. The first four builders bake their offsets into the
         * geometry and never position a layer, so nothing showed. The gear pair positions the
         * wheel at the centre distance, and the explode loop pulled it back onto the pinion
         * every frame: the two gears rendered concentrically and it looked like the viewer was
         * drawing a single gear.
         */
        function applyExplode(f) {
            Object.keys(explode).forEach(k => {
                const g = layers[k], o = explode[k];
                if (!g || !o) return;
                const base = layerHome[k];
                g.position.set(base.x + o[0] * f, base.y + o[1] * f, base.z + o[2] * f);
            });
        }
        function frame() {
            session.raf = requestAnimationFrame(frame);
            expT += ((exploded ? 1 : 0) - expT) * 0.08;
            applyExplode(expT);
            if (spin) root.rotation.y += 0.004;
            renderer.render(scene, camera);
        }
        frame();

        const onResize = () => {
            camera.aspect = W() / Hh();
            camera.updateProjectionMatrix();
            renderer.setSize(W(), Hh());
        };
        window.addEventListener('resize', onResize);

        session.cleanup = function () {
            window.removeEventListener('resize', onResize);
            window.removeEventListener('mouseup', onUp);
            window.removeEventListener('mousemove', onMove);
            el.removeEventListener('mousemove', onHover);
            el.removeEventListener('mousedown', onDown);
            el.removeEventListener('wheel', onWheel);
            el.removeEventListener('contextmenu', onCtx);
            el.removeEventListener('touchstart', onTS);
            el.removeEventListener('touchmove', onTM);
            scene.traverse(o => {
                if (o.geometry) o.geometry.dispose();
                if (o.material) (Array.isArray(o.material) ? o.material : [o.material])
                    .forEach(m => m.dispose());
            });
            renderer.dispose();
        };
    }

    function close() {
        if (!session) return;
        if (session.raf) cancelAnimationFrame(session.raf);
        if (session.cleanup) { try { session.cleanup(); } catch (e) { console.warn(e); } }
        document.removeEventListener('keydown', session.esc);
        if (session.ov && session.ov.parentNode) session.ov.parentNode.removeChild(session.ov);
        document.body.style.overflow = '';
        session = null;
    }

    /*
     * Builds a module's geometry without opening the overlay and returns the bounding box of
     * every layer, in millimetres. A builder cannot be eyeballed from a terminal, so this is
     * how a new one gets checked against its inputs: the boxes must match the diameters and
     * face widths that went in. Needs three.js, so it lazy-loads exactly like open() does.
     */
    async function inspect(moduleKey, params) {
        const THREE = await loadThree();
        const build = BUILDERS[moduleKey];
        if (!build) throw new Error('no builder for ' + moduleKey);

        const spec = build(THREE, caseInsensitiveParams(params), makeHelpers(THREE));
        const out = { title: spec.title, layers: {} };

        /*
         * Box3.setFromObject is NOT usable here. It takes each mesh's LOCAL bounding box and
         * transforms its eight corners, so any rotated part reports the axis-aligned box of a
         * rotated box - larger than the part. The wheel, phased by -90 deg - 180/z, came out
         * 7% oversize and looked like a geometry bug. Walk the real vertices instead.
         */
        const v = new THREE.Vector3();
        Object.keys(spec.layers).forEach(name => {
            const root = spec.layers[name];
            root.updateWorldMatrix(true, true);

            const min = [Infinity, Infinity, Infinity];
            const max = [-Infinity, -Infinity, -Infinity];

            root.traverse(node => {
                const pos = node.geometry && node.geometry.attributes && node.geometry.attributes.position;
                if (!pos) return;
                for (let i = 0; i < pos.count; i++) {
                    v.fromBufferAttribute(pos, i).applyMatrix4(node.matrixWorld);
                    ['x', 'y', 'z'].forEach((axis, k) => {
                        if (v[axis] < min[k]) min[k] = v[axis];
                        if (v[axis] > max[k]) max[k] = v[axis];
                    });
                }
            });
            out.layers[name] = { min: min, max: max };
        });
        return out;
    }

    return { open, close, inspect, supports: k => !!BUILDERS[k] };
})();
