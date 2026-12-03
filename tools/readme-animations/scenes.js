'use strict';
/* The scenes of the README animations. Each scene shows on the left what the camera sees (120 x 120 units) and on the
   right what happens on the screen (160 x 100 units). t runs from 0 to 1 and starts again. render.html draws them. */
const FONT = '"Bahnschrift","DIN Alternate","Segoe UI",sans-serif';
const K = { stage: '#0c110b', cam: '#121a10', scr: '#1d291c', line: '#46573f', txt: '#eef4ea', dim: '#93a48b', lime: '#b8f03c', amber: '#ffd21f',
  sky: '#6fd3ff', red: '#ff5f52', orange: '#ff9f45', mint: '#4fe0b5', lilac: '#cbb0ff', paper: '#f1f5ec', ink: '#10150e', skin: '#56783f' };
const TAU = Math.PI * 2;
const clamp = (v, a = 0, b = 1) => Math.min(b, Math.max(a, v));
const lerp = (a, b, k) => a + (b - a) * k;
const ease = k => (k < .5 ? 4 * k * k * k : 1 - Math.pow(-2 * k + 2, 3) / 2);
const seg = (t, a, b) => ease(clamp((t - a) / (b - a)));
const lin = (t, a, b) => clamp((t - a) / (b - a));
let px = 1; // size of one unit in pixels, so that no text gets smaller than 13 px

/* ---------------------------------------------------------------- Hands */
// Coordinates in palm sizes: the wrist is at 0/0, y points up, the thumb is on the right. Order as in MediaPipe.
const LONG = {
  t: [[.31, .17], [.58, .40], [.79, .59], [.97, .76]], i: [[.31, .95], [.38, 1.41], [.42, 1.68], [.45, 1.93]],
  m: [[.07, 1], [.09, 1.5], [.10, 1.8], [.11, 2.06]], r: [[-.17, .95], [-.23, 1.41], [-.27, 1.68], [-.31, 1.93]],
  p: [[-.39, .82], [-.53, 1.15], [-.61, 1.36], [-.68, 1.56]] };
const SHORT = {
  t: [[.28, .17], [.46, .42], [.37, .64], [.12, .68]], i: [[.31, .95], [.37, 1.22], [.33, .99], [.28, .79]],
  m: [[.07, 1], [.09, 1.29], [.08, 1.03], [.06, .80]], r: [[-.17, .95], [-.20, 1.22], [-.18, .98], [-.16, .77]],
  p: [[-.39, .82], [-.46, 1.04], [-.42, .84], [-.38, .67]] };
const make = (thumb, ...long) => [[0, 0], ...thumb, ...['i', 'm', 'r', 'p'].flatMap((f, n) => (long[n] ? LONG : SHORT)[f])];
const SIDE = [[.33, .15], [.64, .29], [.91, .36], [1.16, .39]];
const POSES = {
  open: make(LONG.t, 1, 1, 1, 1), fist: make(SHORT.t), point: make(SHORT.t, 1), L: make(SIDE, 1), peace: make(SHORT.t, 1, 1),
  three: make(SHORT.t, 1, 1, 1), rock: make(SHORT.t, 1, 0, 0, 1), thumb: make([[.32, .22], [.62, .36], [.94, .38], [1.24, .37]]),
  pinch: [[0, 0], [.31, .17], [.59, .46], [.75, .77], [.79, 1.04], [.31, .95], [.52, 1.33], [.71, 1.29], [.80, 1.09], ...LONG.m, ...LONG.r, ...LONG.p] };
const mix = (a, b, k) => a.map((q, n) => [lerp(q[0], b[n][0], k), lerp(q[1], b[n][1], k)]);
function pose(t, ...keys) { // keys: [time, name]
  if (t <= keys[0][0]) return POSES[keys[0][1]];
  for (let n = 1; n < keys.length; n++) {
    if (t <= keys[n][0]) return mix(POSES[keys[n - 1][1]], POSES[keys[n][1]], seg(t, keys[n - 1][0], keys[n][0]));
  }
  return POSES[keys[keys.length - 1][1]];
}
const BONES = [[0, 1], [1, 2], [2, 3], [3, 4], [0, 5], [5, 6], [6, 7], [7, 8], [5, 9], [9, 10], [10, 11], [11, 12], [9, 13], [13, 14],
  [14, 15], [15, 16], [13, 17], [17, 18], [18, 19], [19, 20], [0, 17]];
const FINGERS = [[1, 2, 3, 4], [5, 6, 7, 8], [9, 10, 11, 12], [13, 14, 15, 16], [17, 18, 19, 20]];
const WIDTHS = [.29, .255, .265, .255, .225];

// Transparent shapes on top of each other would show every overlap. So a pale hand uses mixed colours.
function blend(color, base, k) {
  const part = (hex, n) => parseInt(hex.slice(1 + 2 * n, 3 + 2 * n), 16);
  return `rgb(${[0, 1, 2].map(n => Math.round(lerp(part(base, n), part(color, n), k))).join(' ')})`;
}

function hand(g, points, x, y, size, o = {}) {
  const a = (o.rot || 0) * Math.PI / 180, ca = Math.cos(a), sa = Math.sin(a), f = o.flip ? -1 : 1;
  const q = points.map(([u, v]) => [x + size * (u * f * ca + v * sa), y + size * (u * f * sa - v * ca)]);
  const path = ids => { g.beginPath(); ids.forEach((n, k) => g[k ? 'lineTo' : 'moveTo'](q[n][0], q[n][1])); };
  const edge = o.edge || K.cam, shade = color => (o.alpha ?? 1) < 1 ? blend(color, edge, o.alpha) : color;
  const skin = shade(o.skin || K.skin);
  g.save();
  g.lineJoin = g.lineCap = 'round';
  if (!o.bare) {
    const curled = FINGERS.map((ids, n) => (n ? points[ids[3]][1] < points[ids[1]][1] : points[4][0] < points[2][0]));
    const finger = n => {
      path(n ? FINGERS[n] : [0, ...FINGERS[0]].slice(1));
      g.strokeStyle = edge; g.lineWidth = size * (WIDTHS[n] + .075); g.stroke();
      g.strokeStyle = skin; g.lineWidth = size * WIDTHS[n]; g.stroke();
    };
    [4, 3, 2, 1, 0].filter(n => !curled[n]).forEach(finger);
    path([0, 1, 5, 9, 13, 17]); g.closePath();
    g.fillStyle = g.strokeStyle = skin; g.lineWidth = size * .30; g.stroke(); g.fill();
    if (!curled[0]) { path([1, 2]); g.lineWidth = size * .29; g.stroke(); }
    [4, 3, 2, 1, 0].filter(n => curled[n]).forEach(finger);
  }
  g.strokeStyle = shade(o.color || K.lime); g.lineWidth = Math.max(.9, size * .042);
  if (o.dash) g.setLineDash([size * .1, size * .1]);
  for (const bone of BONES) { path(bone); g.stroke(); }
  g.setLineDash([]);
  g.fillStyle = shade(o.dots || K.txt);
  q.forEach(([u, v], n) => { g.beginPath(); g.arc(u, v, size * (n && n % 4 === 0 ? .075 : .052), 0, TAU); g.fill(); });
  g.restore();
  return q;
}

function face(g, x, y, r, yaw, closed, alpha = 1) {
  g.save(); g.globalAlpha *= alpha;
  g.fillStyle = K.skin;
  g.beginPath(); g.roundRect(x - r * .34, y + r * .7, r * .68, r, r * .2); g.fill();
  g.beginPath(); g.ellipse(x, y + r * 2.15, r * 1.75, r * 1.0, 0, 0, TAU); g.fill();
  g.beginPath(); g.ellipse(x, y, r * .82, r * 1.08, 0, 0, TAU); g.lineWidth = r * .12; g.strokeStyle = K.cam; g.stroke();
  g.fillStyle = '#648b4a'; g.fill();
  g.fillStyle = K.lime;
  for (let i = -3; i <= 3; i++) {
    for (let j = -4; j <= 4; j++) {
      const u = i / 3.6, v = j / 4.7;
      if (u * u + v * v > .92) continue;
      g.beginPath(); g.arc(x + r * .82 * (u + yaw * .36 * (1 - u * u)), y + r * 1.08 * v, r * .028, 0, TAU); g.fill();
    }
  }
  const at = (u, v) => [x + r * (u + yaw * .42 * (1 - u * u)), y + r * v];
  g.strokeStyle = K.txt; g.fillStyle = K.txt; g.lineCap = 'round'; g.lineWidth = r * .075;
  for (const u of [-.32, .32]) {
    const [ex, ey] = at(u, -.2);
    if (closed > .5) { g.beginPath(); g.arc(ex, ey - r * .05, r * .14, .3, Math.PI - .3); g.stroke(); }
    else {
      g.beginPath(); g.ellipse(ex, ey, r * .15, r * .11, 0, 0, TAU); g.fill();
      g.beginPath(); g.arc(ex + yaw * r * .05, ey, r * .06, 0, TAU); g.fillStyle = K.ink; g.fill(); g.fillStyle = K.txt;
    }
  }
  const [nx, ny] = at(.02, .16), [mx, my] = at(0, .5);
  g.beginPath(); g.moveTo(nx - r * .04, ny - r * .16); g.lineTo(nx + yaw * r * .12, ny); g.stroke();
  g.beginPath(); g.arc(mx, my - r * .16, r * .24, .5, Math.PI - .5); g.stroke();
  g.restore();
}

/* ------------------------------------------------------- Drawing helpers */
function box(g, x, y, w, h, r, fill, stroke, width = 1.4) {
  g.beginPath(); g.roundRect(x, y, w, h, r);
  if (fill) { g.fillStyle = fill; g.fill(); }
  if (stroke) { g.strokeStyle = stroke; g.lineWidth = width; g.stroke(); }
}
function text(g, s, x, y, size, color = K.txt, align = 'left', weight = 600) {
  g.font = `${weight} ${Math.max(size, 13 / px)}px ${FONT}`;
  g.textAlign = align; g.textBaseline = 'middle'; g.fillStyle = color; g.fillText(s, x, y);
}
function line(g, points, color, width, dash) {
  g.save(); g.beginPath(); points.forEach(([x, y], n) => g[n ? 'lineTo' : 'moveTo'](x, y));
  g.lineJoin = g.lineCap = 'round'; if (dash) g.setLineDash(dash);
  g.strokeStyle = color; g.lineWidth = width; g.stroke(); g.restore();
}
function dot(g, x, y, r, fill, stroke, width = 1.6) {
  g.beginPath(); g.arc(x, y, r, 0, TAU);
  if (fill) { g.fillStyle = fill; g.fill(); }
  if (stroke) { g.strokeStyle = stroke; g.lineWidth = width; g.stroke(); }
}
function ring(g, x, y, r, k, color, width = 3) {
  dot(g, x, y, r, null, 'rgb(255 255 255 / .18)', width);
  if (k <= 0) return;
  g.beginPath(); g.arc(x, y, r, -TAU / 4, -TAU / 4 + TAU * Math.min(k, .9999));
  g.lineCap = 'round'; g.strokeStyle = color; g.lineWidth = width; g.stroke();
}
function cursor(g, x, y, k = 1) {
  g.save(); g.translate(x, y); g.scale(k, k);
  g.beginPath(); [[0, 0], [0, 13], [3.2, 10], [5.6, 15], [8, 14], [5.6, 9.2], [10, 9]].forEach(([u, v], n) => g[n ? 'lineTo' : 'moveTo'](u, v)); g.closePath();
  g.fillStyle = '#fff'; g.strokeStyle = K.ink; g.lineWidth = 1; g.lineJoin = 'round'; g.fill(); g.stroke(); g.restore();
}
function ripple(g, x, y, k, color) {
  if (k <= 0 || k >= 1) return;
  g.save(); g.globalAlpha *= 1 - k; dot(g, x, y, 4 + 18 * k, null, color, 2.4); g.restore();
}
function check(g, x, y, s, color) { line(g, [[x - s * .5, y], [x - s * .12, y + s * .38], [x + s * .55, y - s * .42]], color, s * .22); }
function win(g, x, y, w, h, bar, body = K.paper) {
  box(g, x, y, w, h, 3, body);
  g.save(); g.beginPath(); g.roundRect(x, y, w, h, 3); g.clip(); g.fillStyle = bar; g.fillRect(x, y, w, 7); g.restore();
  for (let n = 0; n < 3; n++) dot(g, x + w - 5 - n * 5, y + 3.5, 1.3, K.ink);
}
function rows(g, x, y, w, n, color = '#b9c6b1') { for (let i = 0; i < n; i++) box(g, x, y + i * 7, w * (i === n - 1 ? .6 : 1), 3, 1.5, color); }
function wall(g, a, b) {
  const s = g.createLinearGradient(0, 0, 160, 100); s.addColorStop(0, a); s.addColorStop(1, b);
  g.fillStyle = s; g.fillRect(0, 0, 160, 100);
}
function chart(g, x, y, w, h, values, color) {
  values.forEach((v, n) => { const bw = w / values.length; box(g, x + n * bw + bw * .14, y + h * (1 - v), bw * .72, h * v, 1.5, Array.isArray(color) ? color[n] : color); });
}
function lock(g, x, y, s, color) {
  g.beginPath(); g.arc(x, y - s * .1, s * .34, Math.PI, 0); g.strokeStyle = color; g.lineWidth = s * .16; g.stroke();
  box(g, x - s * .52, y - s * .1, s * 1.04, s * .8, s * .12, color); dot(g, x, y + s * .26, s * .11, K.ink);
}

/* --------------------------------------------------------------- Scenes */
const peak = u => 74 - 46 * Math.exp(-Math.pow((u - .62) * 7, 2)) - 12 * Math.sin(u * 5);
POSES.four = make(SHORT.t, 1, 1, 1, 1);
POSES.blade = POSES.open.map(([u, v]) => [u * .22, v]);

const desktop = g => {
  wall(g, '#21455f', '#2f7a8a'); win(g, 12, 12, 78, 54, K.sky); rows(g, 18, 26, 64, 4);
  win(g, 98, 36, 50, 46, K.amber); chart(g, 104, 50, 38, 26, [.5, .8, .6, .95], '#2f7a8a');
};
const keycap = (g, label, x, y, w, down, color = K.lime) => {
  box(g, x, y + (down ? 1.5 : 0), w, 15, 3, down ? color : '#26301f', down ? null : '#5d6f57', 1.4);
  if (!down) box(g, x, y + 13, w, 3, 1.5, '#5d6f57');
  text(g, label, x + w / 2, y + 7.9 + (down ? 1.5 : 0), 7.5, down ? K.ink : K.txt, 'center', 700);
};
const speaker = (g, x, y, s, color) => {
  g.fillStyle = color; g.beginPath();
  [[-1, -.35], [-.45, -.35], [.15, -.85], [.15, .85], [-.45, .35], [-1, .35]].forEach(([u, v], n) => g[n ? 'lineTo' : 'moveTo'](x + u * s, y + v * s));
  g.closePath(); g.fill();
};

const SCENES = {
  mouse: {
    c(g, t) { const k = seg(t, .08, .86); hand(g, POSES.point, lerp(32, 84, k), 112 - 16 * Math.sin(k * Math.PI), 38); },
    s(g, t) {
      desktop(g);
      const path = u => [lerp(28, 132, u), lerp(74, 70, u) - 34 * Math.sin(u * Math.PI)], k = seg(t, .08, .86);
      line(g, Array.from({ length: 24 }, (_, i) => path(k * i / 23)), 'rgb(255 255 255 / .5)', 1.4, [2, 3]);
      const [x, y] = path(k); cursor(g, x, y);
    } },
  dwell: {
    c(g, t) {
      const k = seg(t, .04, .28), q = hand(g, POSES.point, lerp(36, 58, k) + Math.sin(t * 40) * .3, 108, 40);
      if (t > .3 && t < .46) ring(g, q[8][0], q[8][1], 9, lin(t, .3, .45), K.lime, 3);
      ripple(g, q[8][0], q[8][1], lin(t, .45, .62), K.lime);
    },
    s(g, t) {
      wall(g, '#17324a', '#1d5064'); win(g, 18, 14, 124, 72, K.sky); rows(g, 26, 30, 108, 2);
      const clicked = t > .45, k = seg(t, .04, .28), x = lerp(60, 110, k), y = lerp(40, 65, k);
      box(g, 88, 56, 44, 18, 4, clicked ? K.lime : '#2f7a8a'); clicked ? check(g, 110, 65, 12, K.ink) : box(g, 98, 63, 24, 4, 2, '#fff');
      ripple(g, x, y, lin(t, .45, .62), K.ink); cursor(g, x, y);
    } },
  grab: {
    c(g, t) {
      const x = lerp(42, 84, seg(t, .58, .88)), q = hand(g, pose(t, [.06, 'open'], [.14, 'fist']), x, 100, 40, { color: t > .5 ? K.orange : K.lime });
      if (t > .14 && t < .51) ring(g, (q[0][0] + q[9][0]) / 2, (q[0][1] + q[9][1]) / 2, 24, lin(t, .14, .5), K.orange, 4);
    },
    s(g, t) {
      wall(g, '#22405a', '#1b5a52'); win(g, 112, 8, 40, 30, K.amber); rows(g, 117, 20, 30, 2);
      const held = t > .5, shrink = seg(t, .5, .56), m = seg(t, .58, .88);
      const w = lerp(110, 80, shrink), h = lerp(72, 50, shrink), cx = lerp(lerp(64, 60, shrink), 104, m), cy = lerp(52, 56, m), x = cx - w / 2, y = cy - h / 2;
      win(g, x, y, w, h, held ? K.orange : K.sky); rows(g, x + 6, y + 14, w - 12, 4);
      if (held) box(g, x - 2, y - 2, w + 4, h + 4, 4.5, null, K.orange, 1.8);
      if (t > .14 && t < .51) ring(g, cx, cy, 10, lin(t, .14, .5), K.orange, 3);
      cursor(g, cx, cy);
    } },
  dock: {
    c(g, t) { hand(g, POSES.fist, lerp(80, 24, seg(t, .1, .46)), 100, 40, { color: K.orange }); },
    s(g, t) {
      wall(g, '#22405a', '#1b5a52');
      const m = seg(t, .1, .46), snap = seg(t, .5, .6), near = lin(t, .36, .46);
      if (snap < 1) { g.save(); g.globalAlpha *= .35 * near; box(g, 2, 2, 78, 96, 3, K.orange); g.restore(); }
      const x = lerp(lerp(66, 4, m), 2, snap), y = lerp(26, 2, snap), w = lerp(80, 78, snap), h = lerp(50, 96, snap);
      win(g, x, y, w, h, K.orange); rows(g, x + 6, y + 14, w - 12, Math.round(lerp(4, 10, snap)));
      box(g, x - 1.5, y - 1.5, w + 3, h + 3, 4.5, null, K.orange, 1.8);
      cursor(g, lerp(106, 28, m), 51);
    } },
  resize: {
    c(g, t) {
      hand(g, POSES.fist, 30, 100, 30, { color: K.orange });
      const k = seg(t, .14, .46) - .6 * seg(t, .6, .86), q = hand(g, mix(POSES.pinch, POSES.open, .2 + .8 * k), 88, 106, 30, { flip: true });
      line(g, [q[4], q[8]], K.orange, 2.4);
    },
    s(g, t) {
      wall(g, '#22405a', '#1b5a52');
      const k = seg(t, .14, .46) - .6 * seg(t, .6, .86), z = lerp(.6, 1.25, k), w = 80 * z, h = 50 * z;
      win(g, 80 - w / 2, 50 - h / 2, w, h, K.orange); rows(g, 86 - w / 2, 64 - h / 2, w - 12, Math.max(2, Math.round(4 * z)));
      box(g, 78.5 - w / 2, 48.5 - h / 2, w + 3, h + 3, 4.5, null, K.orange, 1.8);
      box(g, 120, 82, 34, 13, 3, 'rgb(12 17 11 / .7)'); text(g, Math.round(z * 100) + ' %', 137, 88.8, 8, '#fff', 'center');
    } },
  scroll: {
    c(g, t) {
      const lift = seg(t, .16, .24) - seg(t, .3, .46) + seg(t, .56, .64) - seg(t, .7, .86);
      hand(g, POSES.open, 56, 114 - 34 * lift, 30);
      if ((t > .15 && t < .27) || (t > .55 && t < .67)) { line(g, [[100, 74], [100, 42]], K.sky, 3); line(g, [[93, 49], [100, 42], [107, 49]], K.sky, 3); }
    },
    s(g, t) {
      g.fillStyle = K.paper; g.fillRect(0, 0, 160, 100);
      const out = k => 1 - Math.pow(1 - k, 3), off = 46 * out(lin(t, .16, .44)) + 46 * out(lin(t, .56, .84));
      g.save(); g.translate(0, -off);
      for (let i = 0; i < 9; i++) {
        const y = 10 + i * 24;
        box(g, 12, y, 60, 6, 2, K.ink); rows(g, 12, y + 10, 118, 2, '#b9c6b1'); if (i % 3 === 1) box(g, 134, y, 14, 14, 2, '#9fd3ee');
      }
      g.restore();
      box(g, 154, 4, 3, 92, 1.5, '#d5ddcf'); box(g, 154, 4 + 62 * off / 92, 3, 30, 1.5, '#7f95a5');
    } },
  maximize: {
    c(g, t) {
      const s = 25, touch = seg(t, .1, .28), apart = seg(t, .4, .56), gap = lerp(lerp(40, 0, touch), 34, apart), dx = 1.586 * s;
      const a = hand(g, POSES.point, 60 - dx - gap / 2, 92, s, { rot: 40 }), b = hand(g, POSES.point, 60 + dx + gap / 2, 92, s, { rot: -40, flip: true });
      if (t > .3) line(g, [a[8], b[8]], K.orange, 2.4);
      ripple(g, 60, 92 - 1.189 * s, lin(t, .56, .76), K.orange);
    },
    s(g, t) {
      wall(g, '#22405a', '#1b5a52');
      const k = seg(t, .52, .66), x = lerp(40, 0, k), y = lerp(24, 0, k), w = lerp(80, 160, k), h = lerp(50, 100, k);
      win(g, x, y, w, h, K.sky); rows(g, x + 6, y + 14, w - 12, Math.round(lerp(4, 10, k)));
    } },
  minimize: {
    c(g, t) {
      const k = seg(t, .2, .46);
      hand(g, POSES.open, 30, lerp(92, 134, k), 26); hand(g, POSES.open, 90, lerp(92, 134, k), 26, { flip: true });
      if (t > .18 && t < .48) for (const x of [30, 90]) { line(g, [[x, 12], [x, 34]], K.sky, 3); line(g, [[x - 6, 28], [x, 34], [x + 6, 28]], K.sky, 3); }
    },
    s(g, t) {
      wall(g, '#22405a', '#1b5a52'); g.fillStyle = '#0d131a'; g.fillRect(0, 88, 160, 12);
      [0, 1, 2].forEach(n => box(g, 8 + n * 12, 90.5, 8, 7, 2, ['#5a7590', K.sky, '#5f8f78'][n]));
      const k = seg(t, .44, .6);
      g.save(); g.globalAlpha *= 1 - .7 * k;
      win(g, lerp(30, 20, k), lerp(16, 90, k), lerp(100, 8, k), lerp(64, 6, k), K.sky); if (k < .5) rows(g, 36, 30, 88, 5);
      g.restore();
    } },
  throw: {
    c(g, t) {
      const k = seg(t, .3, .44), q = hand(g, POSES.blade, lerp(30, 92, k), 106, 38);
      line(g, [q[0], q[17], q[18], q[19], q[20]], K.orange, 3.4);
      if (t > .28 && t < .5) { line(g, [[24, 20], [96, 20]], K.orange, 3); line(g, [[89, 13], [96, 20], [89, 27]], K.orange, 3); }
    },
    s(g, t) {
      g.fillStyle = '#0f1512'; g.fillRect(0, 0, 160, 100);
      const monitor = x => {
        box(g, x + 30, 66, 12, 10, 0, '#3a4737'); box(g, x + 22, 75, 28, 3, 1.5, '#3a4737'); box(g, x, 18, 72, 48, 3, '#3a4737');
        const s = g.createLinearGradient(x, 20, x + 70, 64); s.addColorStop(0, '#21455f'); s.addColorStop(1, '#2f7a8a'); g.fillStyle = s; g.fillRect(x + 2, 20, 68, 44);
      };
      monitor(4); monitor(84);
      const k = seg(t, .36, .56), x = lerp(14, 94, k);
      if (k > 0 && k < 1) { g.save(); g.globalAlpha *= .35; box(g, x - 10, 30, 52, 30, 2, K.orange); g.restore(); }
      win(g, x, 28, 52, 30, K.orange); rows(g, x + 5, 40, 42, 2);
      text(g, '1', 40, 86, 8, K.dim, 'center'); text(g, '2', 120, 86, 8, K.dim, 'center');
    } },
  volume: {
    c(g, t) {
      const k = seg(t, .12, .78), v = lerp(.2, .85, k);
      hand(g, POSES.L, 48, 100, 36, { rot: lerp(-30, 30, k) });
      dot(g, 96, 24, 17, 'rgb(12 17 11 / .8)'); ring(g, 96, 24, 13, v, K.sky, 3.5); text(g, String(Math.round(v * 100)), 96, 24.6, 8, K.txt, 'center');
    },
    s(g, t) {
      const v = lerp(.2, .85, seg(t, .12, .78));
      wall(g, '#1c1f2b', '#2c2140');
      box(g, 26, 34, 108, 32, 8, '#0f1218', '#3d4456');
      speaker(g, 44, 50, 7, K.txt);
      for (let n = 1; n <= 3; n++) if (v > n / 3.6) { g.beginPath(); g.arc(46, 50, 3 + n * 3.4, -.75, .75); g.strokeStyle = K.txt; g.lineWidth = 1.6; g.stroke(); }
      box(g, 66, 48, 44, 4, 2, 'rgb(255 255 255 / .2)'); box(g, 66, 48, 44 * v, 4, 2, K.sky); dot(g, 66 + 44 * v, 50, 4, '#fff');
      text(g, String(Math.round(v * 100)), 126, 50.6, 9, K.txt, 'right');
    } },
  clap: {
    c(g, t) {
      const k = seg(t, .16, .3) - seg(t, .4, .58);
      hand(g, POSES.open, lerp(20, 47, k), 106, 26, { rot: lerp(0, 16, k) });
      hand(g, POSES.open, lerp(100, 73, k), 106, 26, { rot: lerp(0, -16, k), flip: true });
      ripple(g, 60, 66, lin(t, .3, .52), K.amber);
    },
    s(g, t) {
      g.fillStyle = '#121418'; g.fillRect(0, 0, 160, 100);
      box(g, 10, 8, 140, 66, 4, '#243040'); dot(g, 116, 28, 9, K.amber);
      g.fillStyle = '#3b6b4a'; g.beginPath(); g.moveTo(10, 74); g.lineTo(58, 36); g.lineTo(92, 60); g.lineTo(118, 44); g.lineTo(150, 74); g.closePath(); g.fill();
      const playing = t > .3, p = .22 + (playing ? .42 * lin(t, .3, 1) : 0);
      box(g, 10, 84, 140, 4, 2, 'rgb(255 255 255 / .2)'); box(g, 10, 84, 140 * p, 4, 2, K.amber); dot(g, 10 + 140 * p, 86, 4, '#fff');
      const play = (alpha, grow) => {
        g.save(); g.globalAlpha *= alpha; dot(g, 80, 41, 14 + grow, 'rgb(0 0 0 / .6)');
        g.fillStyle = '#fff'; g.beginPath(); g.moveTo(75, 33); g.lineTo(89, 41); g.lineTo(75, 49); g.closePath(); g.fill(); g.restore();
      };
      if (!playing) play(1, 0); else if (t < .5) play(1 - lin(t, .3, .5), 8 * lin(t, .3, .5));
    } },
  screenshot: {
    c(g, t) {
      const s = 26, come = seg(t, .04, .24), xa = 34, ya = 102, xb = xa + 1.61 * s, yb = ya - 2.32 * s;
      hand(g, POSES.L, xa - 16 * (1 - come), ya + 10 * (1 - come), s, { color: K.amber });
      hand(g, POSES.L, xb + 16 * (1 - come), yb - 10 * (1 - come), s, { rot: 180, color: K.amber });
      if (t > .24 && t < .62) { g.save(); g.fillStyle = 'rgb(255 210 31 / .18)'; g.fillRect(xa + .42 * s, ya - 2.0 * s, .78 * s, 1.62 * s); g.restore(); ring(g, xa + .81 * s, ya - 1.19 * s, 8, lin(t, .26, .62), K.amber, 3); }
      const flash = t > .62 ? Math.max(0, 1 - (t - .62) / .08) : 0;
      if (flash) { g.fillStyle = `rgb(255 255 255 / ${flash * .85})`; g.fillRect(0, 0, 120, 120); }
    },
    s(g, t) {
      desktop(g);
      const flash = t > .62 ? Math.max(0, 1 - (t - .62) / .1) : 0, k = seg(t, .68, .82);
      if (t > .62) {
        const w = lerp(160, 52, k), h = w * .625, x = lerp(0, 102, k), y = lerp(0, 61, k);
        g.save(); g.beginPath(); g.rect(x, y, w, h); g.clip(); g.translate(x, y); g.scale(w / 160, h / 100); desktop(g); g.restore();
        box(g, x, y, w, h, 1.5, null, '#fff', 2);
        if (k >= 1) { dot(g, x + w - 1, y + 1, 6.5, K.lime); check(g, x + w - 1, y + 1, 7, K.ink); }
      }
      if (flash) { g.fillStyle = `rgb(255 255 255 / ${flash})`; g.fillRect(0, 0, 160, 100); }
    } },
  undo: {
    c(g, t) {
      const a = -48 * (seg(t, .12, .26) - seg(t, .36, .46)) + 48 * (seg(t, .58, .72) - seg(t, .82, .92));
      hand(g, POSES.peace, 56, 108, 36, { rot: a });
      dot(g, 98, 22, 15, 'rgb(12 17 11 / .8)', '#46573f', 1.4);
      g.beginPath(); g.moveTo(98, 22); g.arc(98, 22, 12, -TAU / 4, -TAU / 4 + a * Math.PI / 180, a < 0); g.closePath(); g.fillStyle = a < 0 ? K.amber : K.mint; g.fill();
    },
    s(g, t) {
      g.fillStyle = K.paper; g.fillRect(0, 0, 160, 100); g.fillStyle = '#d5ddcf'; g.fillRect(0, 0, 160, 12);
      rows(g, 12, 22, 136, 4, '#9aa893');
      const undone = t > .26 && t < .72;
      box(g, 12, 50, 58, 3, 1.5, '#9aa893'); if (!undone) box(g, 74, 48.5, 34, 6, 2, K.orange);
      if (t > .26 && t < .5) { keycap(g, 'Ctrl', 40, 70, 24, true, K.amber); keycap(g, 'Z', 68, 70, 16, true, K.amber); }
      if (t > .72 && t < .95) { keycap(g, 'Ctrl', 40, 70, 24, true, K.mint); keycap(g, 'Y', 68, 70, 16, true, K.mint); }
    } },
  mic: {
    c(g, t) {
      face(g, 60, 44, 30, 0, 0);
      hand(g, POSES.four, 64, lerp(146, 104, seg(t, .06, .22)), 24);
      if (t > .22 && t < .61) ring(g, 60, 58, 22, lin(t, .24, .6), K.sky, 3.5);
    },
    s(g, t) {
      g.fillStyle = '#16202a'; g.fillRect(0, 0, 160, 100);
      box(g, 8, 8, 70, 60, 4, '#2a4256'); box(g, 82, 8, 70, 60, 4, '#3a3352');
      dot(g, 43, 32, 9, '#5d8aa8'); box(g, 29, 44, 28, 18, 8, '#5d8aa8'); dot(g, 117, 32, 9, '#8577ad'); box(g, 103, 44, 28, 18, 8, '#8577ad');
      const muted = t > .6;
      dot(g, 80, 84, 10, muted ? K.red : '#2d3b48');
      box(g, 77, 76, 6, 10, 3, '#fff'); g.beginPath(); g.arc(80, 83, 5.5, 0, Math.PI); g.strokeStyle = '#fff'; g.lineWidth = 1.4; g.stroke(); line(g, [[80, 88.5], [80, 91]], '#fff', 1.4);
      if (muted) line(g, [[73, 77], [87, 91]], '#fff', 2);
    } },
  ears: {
    c(g, t) {
      face(g, 60, 46, 26, 0, 0);
      const k = seg(t, .06, .22);
      hand(g, POSES.open, lerp(16, 31, k), lerp(132, 64, k), 17, { rot: lerp(0, 12, k), flip: true });
      hand(g, POSES.open, lerp(104, 89, k), lerp(132, 64, k), 17, { rot: lerp(0, -12, k) });
      if (t > .22 && t < .61) for (const x of [36, 84]) ring(g, x, 46, 12, lin(t, .24, .6), K.sky, 3);
    },
    s(g, t) {
      wall(g, '#1c1f2b', '#2c2140');
      const muted = t > .6;
      box(g, 40, 26, 80, 48, 8, '#0f1218', '#3d4456');
      speaker(g, 76, 50, 11, muted ? K.red : K.txt);
      if (muted) { line(g, [[90, 42], [104, 58]], K.red, 2.6); line(g, [[104, 42], [90, 58]], K.red, 2.6); }
      else for (let n = 1; n <= 3; n++) { g.beginPath(); g.arc(80, 50, 4 + n * 5, -.75, .75); g.strokeStyle = K.txt; g.lineWidth = 2; g.stroke(); }
    } },
  lockpc: {
    c(g, t) {
      const p = pose(t, [.1, 'open'], [.16, 'fist'], [.24, 'fist'], [.3, 'open'], [.38, 'open'], [.44, 'fist']);
      hand(g, p, 30, 102, 25); hand(g, p, 90, 102, 25, { flip: true });
      [.1, .16, .3, .44].forEach((at, n) => dot(g, 42 + n * 12, 112, 3.4, t > at ? K.mint : null, K.mint, 1.4));
    },
    s(g, t) {
      desktop(g);
      const locked = seg(t, .48, .56);
      if (locked > 0) { g.save(); g.globalAlpha *= locked; wall(g, '#0e1d1a', '#123a33'); lock(g, 80, 44, 36, K.mint); text(g, '12:30', 80, 80, 11, K.txt, 'center'); g.restore(); }
    } },
  estop: {
    c(g, t) {
      const press = t > .2 && t < .46;
      keycap(g, 'Ctrl', 10, 50, 30, press && t > .2, K.red); keycap(g, 'Alt', 44, 50, 26, press && t > .24, K.red); keycap(g, 'P', 74, 50, 18, (press && t > .28) || (t > .76 && t < .86), t > .7 ? K.lime : K.red);
      text(g, t > .7 ? 'P in the NEXA window' : 'in any program', 60, 86, 7.5, K.dim, 'center');
    },
    s(g, t) {
      g.fillStyle = K.cam; g.fillRect(0, 0, 160, 100);
      const stopped = t > .3 && t < .8, k = seg(t, .3, .36) - seg(t, .8, .86);
      hand(g, POSES.open, 78, 92, 30, { color: stopped ? K.dim : K.lime, alpha: 1 - .6 * k, edge: K.cam });
      if (k > 0) { g.save(); g.globalAlpha *= k; g.fillStyle = K.red; g.fillRect(0, 36, 160, 28); text(g, 'ALL GESTURES STOPPED', 80, 50.4, 10, '#fff', 'center', 700); g.restore(); }
    } },
  pinchbuttons: {
    c(g, t) { hand(g, pose(t, [.1, 'open'], [.22, 'pinch'], [.64, 'pinch'], [.76, 'open']), lerp(34, 66, seg(t, .26, .62)), 106, 40); },
    s(g, t) {
      wall(g, '#22405a', '#1b5a52');
      const k = seg(t, .26, .62), into = seg(t, .64, .78), x = lerp(26, 114, k), y = lerp(58, 46, k), lit = t > .5;
      g.fillStyle = lit ? '#ffe36e' : K.amber; g.beginPath(); g.roundRect(100, 28, 18, 8, 2); g.fill(); box(g, 100, 33, 42, 32, 3, lit ? '#ffe36e' : K.amber);
      if (into < 1) {
        g.save(); g.translate(x, y); g.scale(1 - into * .85, 1 - into * .85); g.globalAlpha *= 1 - into * .6;
        box(g, -11, -15, 22, 29, 2, '#fff'); rows(g, -7, -9, 14, 3, '#7f95a5'); g.restore();
      } else { dot(g, 142, 32, 7.5, K.lime); text(g, '1', 142, 32.6, 9, K.ink, 'center', 700); }
      cursor(g, x + 4, y + 6);
    } },
  zoom: {
    c(g, t) { const x = lerp(47, 25, seg(t, .15, .7)); hand(g, POSES.pinch, x - 6, 98, 27); hand(g, POSES.pinch, 126 - x, 98, 27, { flip: true }); },
    s(g, t) {
      const z = lerp(1, 2.3, seg(t, .15, .7));
      g.fillStyle = '#e7efdc'; g.fillRect(0, 0, 160, 100);
      g.save(); g.translate(80, 52); g.scale(z, z); g.translate(-80, -52);
      box(g, 92, 20, 30, 22, 4, '#a9d98b'); box(g, 34, 60, 24, 18, 4, '#a9d98b');
      line(g, [[-40, 84], [20, 78], [58, 90], [100, 72], [150, 80], [210, 62]], '#7cc8ee', 8);
      for (const r of [[[-40, 34], [60, 40], [210, 22]], [[44, -30], [56, 50], [40, 140]], [[110, -30], [100, 48], [128, 140]], [[-40, 62], [80, 52], [210, 56]]]) line(g, r, '#fff', 5);
      line(g, [[-40, 62], [80, 52], [210, 56]], K.amber, 2.6);
      g.restore();
      g.fillStyle = K.red; g.beginPath(); g.arc(80, 38, 8, Math.PI * .86, Math.PI * 2.14); g.lineTo(80, 53); g.closePath(); g.fill(); dot(g, 80, 37.5, 3, '#fff');
    } },
  desktops: {
    c(g, t) { hand(g, POSES.three, lerp(86, 36, seg(t, .22, .5)), 108 + 60 * seg(t, .7, .85), 41); },
    s(g, t) {
      const k = seg(t, .24, .54);
      g.save(); g.translate(-166 * k, 0);
      wall(g, '#21455f', '#2f7a8a'); win(g, 16, 16, 70, 52, K.sky); rows(g, 22, 30, 56, 4); win(g, 92, 30, 52, 48, K.amber); chart(g, 98, 44, 40, 28, [.4, .7, .5, .95], '#2f7a8a');
      g.translate(166, 0);
      wall(g, '#6b3a1a', '#b2622a'); win(g, 22, 18, 116, 62, K.orange, '#26190f'); dot(g, 80, 53, 15, K.orange);
      g.fillStyle = '#26190f'; g.beginPath(); g.moveTo(75, 45); g.lineTo(89, 53); g.lineTo(75, 61); g.closePath(); g.fill();
      g.restore();
      for (let n = 0; n < 2; n++) dot(g, 76 + n * 8, 92, 2.3, (n ? k : 1 - k) > .5 ? '#fff' : 'rgb(255 255 255 / .4)');
    } },
  brightness: {
    c(g, t) { hand(g, POSES.L, 62, 96, 36, { rot: lerp(34, -34, seg(t, .12, .78)), flip: true }); },
    s(g, t) {
      const b = lerp(.22, 1, seg(t, .12, .78));
      wall(g, '#79cdf5', '#d9f3ff'); dot(g, 112, 30, 13, K.amber);
      g.fillStyle = '#58a85a'; g.beginPath(); g.moveTo(0, 74); g.quadraticCurveTo(40, 42, 84, 72); g.quadraticCurveTo(122, 50, 160, 70); g.lineTo(160, 100); g.lineTo(0, 100); g.fill();
      g.fillStyle = '#2f7a44'; g.beginPath(); g.moveTo(0, 90); g.quadraticCurveTo(60, 66, 160, 92); g.lineTo(160, 100); g.lineTo(0, 100); g.fill();
      g.fillStyle = `rgb(6 10 6 / ${(1 - b) * .88})`; g.fillRect(0, 0, 160, 100);
      dot(g, 36, 38, 22, 'rgb(12 17 11 / .82)'); ring(g, 36, 38, 16, b, K.amber, 4); text(g, Math.round(b * 100) + ' %', 36, 38.6, 9, '#fff', 'center');
    } },
  presentation: {
    c(g, t) {
      const swipe = seg(t, .6, .78);
      hand(g, pose(t, [.46, 'point'], [.56, 'open']), t < .46 ? lerp(40, 66, seg(t, .08, .44)) : lerp(lerp(66, 82, seg(t, .46, .58)), 34, swipe), 107, 39);
    },
    s(g, t) {
      const k = seg(t, .62, .84);
      g.save(); g.translate(-160 * k, 0);
      g.fillStyle = K.paper; g.fillRect(0, 0, 160, 100); box(g, 12, 11, 74, 7, 2, K.ink); chart(g, 14, 30, 132, 56, [.34, .48, .42, .66, .9], ['#9fb4a0', '#9fb4a0', '#9fb4a0', '#9fb4a0', '#ff9f45']);
      const p = seg(t, .08, .44);
      if (t < .6) { g.save(); g.globalAlpha *= .35; dot(g, lerp(40, 133, p), lerp(66, 34, p), 8, K.red); g.restore(); dot(g, lerp(40, 133, p), lerp(66, 34, p), 3.4, K.red); }
      g.translate(160, 0);
      g.fillStyle = K.amber; g.fillRect(0, 0, 160, 100); box(g, 12, 14, 100, 10, 2, K.ink); box(g, 12, 30, 64, 5, 2, '#6d5a09'); box(g, 12, 39, 72, 5, 2, '#6d5a09');
      dot(g, 120, 66, 23, K.ink); g.fillStyle = K.paper; g.beginPath(); g.moveTo(120, 66); g.arc(120, 66, 23, -TAU / 4, TAU * .36); g.closePath(); g.fill();
      g.restore();
    } },
  drawing: {
    c(g, t) { const a = -TAU / 4 + TAU * seg(t, .14, .74); hand(g, pose(t, [.78, 'pinch'], [.88, 'open']), 40 + 13 * Math.cos(a), 99 + 10 * Math.sin(a), 37); },
    s(g, t) {
      g.fillStyle = K.paper; g.fillRect(0, 0, 160, 100);
      line(g, [[14, 10], [14, 88], [150, 88]], '#8b9a85', 1.6);
      line(g, Array.from({ length: 60 }, (_, n) => [16 + n * 2.2, peak(n / 59)]), '#2f7a8a', 3);
      const k = seg(t, .14, .74), n = Math.round(60 * k), cx = 97, cy = 32;
      const ellipse = Array.from({ length: n + 1 }, (_, i) => { const a = -TAU / 4 + TAU * i / 60; return [cx + (25 + i * .03) * Math.cos(a), cy + 21 * Math.sin(a)]; });
      if (n) line(g, ellipse, K.red, 3.4);
      const end = ellipse[ellipse.length - 1]; dot(g, end[0], end[1], 3.6, K.red, '#fff', 1.6);
    } },
  tracks: {
    c(g, t) { hand(g, POSES.thumb, 84, 84, 36, { rot: lerp(-90, -28, seg(t, .22, .46) - seg(t, .74, .9)) }); },
    s(g, t) {
      wall(g, '#1c1f2b', '#2c2140');
      const k = seg(t, .4, .62);
      g.save(); g.beginPath(); g.roundRect(14, 16, 58, 58, 4); g.clip();
      g.translate(-62 * k, 0);
      g.fillStyle = K.orange; g.fillRect(14, 16, 58, 58); dot(g, 43, 45, 19, K.ink); dot(g, 43, 45, 7, K.orange);
      g.fillStyle = K.mint; g.fillRect(76, 16, 58, 58); line(g, [[80, 62], [92, 34], [104, 58], [116, 28], [130, 56]], K.ink, 5);
      g.restore();
      const second = k > .5;
      box(g, 82, 24, second ? 62 : 48, 8, 3, '#fff'); box(g, 82, 38, second ? 34 : 44, 5, 2, '#a99fc4');
      const part = second ? lin(t, .52, 1) * .22 + .03 : .62 + t * .25;
      box(g, 82, 64, 64, 4, 2, 'rgb(255 255 255 / .25)'); box(g, 82, 64, 64 * part, 4, 2, second ? K.mint : K.orange); dot(g, 82 + 64 * part, 66, 4, '#fff');
      [[-12, 1], [0, 0], [12, 1]].forEach(([u, small]) => dot(g, 114 + u * 1.3, 85, small ? 4 : 6, small ? 'rgb(255 255 255 / .55)' : '#fff'));
    } },
  obs: {
    c(g, t) { hand(g, pose(t, [.3, 'point'], [.36, 'peace'], [.62, 'peace'], [.68, 'three']), 58, 108, 42); },
    s(g, t) {
      const n = t < .35 ? 0 : t < .67 ? 1 : 2;
      const person = (x, y, k) => { dot(g, x, y - 9 * k, 8 * k, '#31402b'); box(g, x - 15 * k, y, 30 * k, 22 * k, 9 * k, '#31402b'); };
      const show = (which, x, y, w, h) => {
        g.save(); g.beginPath(); g.roundRect(x, y, w, h, 2); g.clip(); g.fillStyle = [K.sky, K.lilac, K.mint][which]; g.fillRect(x, y, w, h);
        if (which === 0) person(x + w / 2, y + h * .62, h / 42);
        if (which === 1) { box(g, x + w * .16, y + h * .18, w * .68, h * .64, 2, K.paper); chart(g, x + w * .24, y + h * .3, w * .52, h * .46, [.5, .9, .7], '#6d4fb0'); }
        if (which === 2) { box(g, x + w * .08, y + h * .16, w * .5, h * .62, 2, K.paper); chart(g, x + w * .14, y + h * .28, w * .38, h * .42, [.5, .9, .7], '#1f7d62'); person(x + w * .78, y + h * .66, h / 56); }
        g.restore();
      };
      g.fillStyle = '#171b22'; g.fillRect(0, 0, 160, 100);
      show(n, 8, 8, 100, 62); box(g, 12, 12, 24, 10, 3, K.red); text(g, 'LIVE', 24, 17.4, 7, '#fff', 'center', 700);
      [0, 1, 2].forEach(i => { show(i, 116, 8 + i * 29, 36, 24); if (i === n) box(g, 114.5, 6.5 + i * 29, 39, 27, 3, null, '#fff', 2.4); });
      rows(g, 8, 78, 90, 2, '#3c4655');
    } },
  custom: {
    c(g, t) {
      hand(g, POSES.rock, 58, 100, 39, { color: t > .44 ? K.sky : K.lime });
      const k = lin(t, .1, .44);
      if (t < .46) { dot(g, 14, 12, 4, K.red); text(g, 'REC', 22, 12.4, 7, K.txt, 'left', 700); }
      box(g, 20, 108, 80, 4, 2, 'rgb(255 255 255 / .2)'); box(g, 20, 108, 80 * k, 4, 2, K.sky);
      text(g, Math.round(20 * k) + '/20', 100, 101, 7, K.txt, 'right');
    },
    s(g, t) {
      const card = seg(t, .46, .58), app = seg(t, .68, .84);
      wall(g, '#173244', '#1f4b61');
      g.save(); g.globalAlpha *= card; box(g, 12, 18 + 8 * (1 - card), 52, 64, 5, '#0f2230', K.sky, 2); hand(g, POSES.rock, 37, 70 + 8 * (1 - card), 19, { bare: true, color: K.sky }); g.restore();
      const arrow = seg(t, .56, .68);
      if (arrow > 0) { line(g, [[72, 50], [72 + 16 * arrow, 50]], '#fff', 3); if (arrow > .9) line(g, [[83, 44], [89, 50], [83, 56]], '#fff', 3); }
      g.save(); g.translate(124, 50); g.scale(app, app); g.globalAlpha *= app; win(g, -27, -32, 54, 64, K.sky);
      for (let i = 0; i < 12; i++) box(g, -20 + (i % 3) * 14, -10 + Math.floor(i / 3) * 10, 11, 7, 1.6, i === 11 ? K.orange : '#b9c6b1');
      box(g, -20, -20, 40, 7, 1.6, '#d5ddcf'); g.restore();
    } },
  profiles: {
    c(g, t) { const p = (t * 3) % 1, k = seg(p, .16, .55); hand(g, POSES.three, lerp(80, 36, k), 107, 39, { alpha: Math.min(1, p / .1, (1 - p) / .18) }); },
    s(g, t) {
      const n = Math.min(2, Math.floor(t * 3)), hot = seg((t * 3) % 1, .45, .6);
      g.fillStyle = '#16222b'; g.fillRect(0, 0, 160, 100);
      [['Browser', 'Alt+Left', K.sky], ['Slides', 'Page Down', K.amber], ['Music', 'next track', K.mint]].forEach(([name, action, color], i) => {
        const y = 8 + i * 30, on = i === n;
        box(g, 8, y, 144, 25, 5, on ? color : '#22323d');
        dot(g, 22, y + 12.5, 7.5, on ? K.ink : color);
        if (i === 0) { dot(g, 22, y + 12.5, 4.2, null, on ? color : '#22323d', 1.4); line(g, [[18, y + 12.5], [26, y + 12.5]], on ? color : '#22323d', 1.2); }
        if (i === 1) box(g, 18, y + 9.5, 8, 6, 1, on ? color : '#22323d');
        if (i === 2) { dot(g, 20.4, y + 15, 2, on ? color : '#22323d'); line(g, [[22.2, y + 15], [22.2, y + 8.6], [25.4, y + 10]], on ? color : '#22323d', 1.4); }
        text(g, name, 35, y + 12.9, 8, on ? K.ink : K.txt);
        if (on && hot > .1) { g.save(); g.globalAlpha *= hot; text(g, action, 146, y + 12.9, 8, K.ink, 'right', 700); g.restore(); }
      });
    } },
  head: {
    c(g, t) { face(g, 60, 50, 33, lerp(-.75, .75, seg(t, .1, .6)), t > .68 && t < .82 ? 1 : 0); },
    s(g, t) {
      wall(g, '#17324a', '#1d5064'); win(g, 18, 14, 124, 72, K.sky); rows(g, 26, 30, 108, 2);
      const clicked = t > .82;
      box(g, 88, 56, 44, 18, 4, clicked ? K.lime : '#2f7a8a'); clicked ? check(g, 110, 65, 12, K.ink) : box(g, 98, 63, 24, 4, 2, '#fff');
      const k = seg(t, .1, .6), x = lerp(34, 112, k), y = lerp(70, 64, k);
      ripple(g, x, y, lin(t, .82, .98), K.ink); cursor(g, x, y);
    } },
  calibration: {
    c(g, t) {
      const corners = [[24, 28], [96, 28], [96, 62], [24, 62], [24, 28]], p = clamp(t / .86) * 4, n = Math.min(3, Math.floor(p)), k = seg(p - n, .2, .9);
      const x = lerp(corners[n][0], corners[n + 1][0], k), y = lerp(corners[n][1], corners[n + 1][1], k);
      g.save(); g.setLineDash([4, 4]); box(g, 24, 28, 72, 34, 2, null, K.sky, 1.4); g.restore();
      corners.slice(0, 4).forEach(([u, v], i) => dot(g, u, v, 4, p >= i + .05 ? K.sky : K.cam, K.sky, 1.6));
      hand(g, POSES.point, x - .45 * 23, y + 1.93 * 23, 23);
    },
    s(g, t) {
      g.fillStyle = '#14222c'; g.fillRect(0, 0, 160, 100);
      const n = Math.max(2, Math.round(90 * lin(t, .08, .86))), noise = i => 3.2 * Math.sin(i * 2.3) + 2.6 * Math.sin(i * 5.1 + 1) + 1.6 * Math.sin(i * 9.7);
      text(g, 'before', 8, 12, 8, K.dim); text(g, 'after', 8, 60, 8, K.sky);
      line(g, Array.from({ length: n }, (_, i) => [8 + i * 1.6, 34 + 8 * Math.sin(i / 13) + noise(i)]), '#8b9aa5', 1.8);
      line(g, Array.from({ length: n }, (_, i) => [8 + i * 1.6, 82 + 8 * Math.sin(i / 13)]), K.sky, 3);
    } },
  desktopfeedback: {
    c(g, t) { hand(g, POSES.point, 54 + Math.sin(t * 40) * .4, 108 + Math.cos(t * 33) * .4, 43); },
    s(g, t) {
      wall(g, '#5a2d12', '#8a4a1d'); win(g, 10, 10, 84, 62, K.orange); rows(g, 18, 26, 66, 5); win(g, 78, 26, 70, 58, K.amber);
      const clicked = t > .7;
      box(g, 92, 48, 42, 18, 4, clicked ? K.lime : '#c9702a'); clicked ? check(g, 113, 57, 12, K.ink) : box(g, 102, 55, 22, 4, 2, '#fff');
      const k = lin(t, .12, .68);
      if (!clicked) { dot(g, 113, 58, 17, 'rgb(12 17 11 / .45)'); ring(g, 113, 58, 17, k, K.lime, 4); }
      ripple(g, 113, 58, lin(t, .7, .92), K.lime); cursor(g, 113, 58);
    } },
  settings: {
    c(g, t) {
      const r = 10 + 15 * (seg(t, .12, .46) - .55 * seg(t, .58, .84)), q = hand(g, POSES.point, 50, 108, 35);
      g.save(); g.setLineDash([3, 3]); dot(g, q[8][0], q[8][1], r, 'rgb(255 159 69 / .22)', K.orange, 1.8); g.restore();
    },
    s(g, t) {
      const v = seg(t, .12, .46) - .55 * seg(t, .58, .84);
      g.fillStyle = K.paper; g.fillRect(0, 0, 160, 100); g.fillStyle = K.orange; g.fillRect(0, 0, 160, 16); text(g, 'NEXA settings', 8, 8.6, 8.5, K.ink, 'left', 700);
      [['Trembling allowed', .2 + .65 * v], ['Rest for a click', .42], ['Prediction', .1]].forEach(([name, value], i) => {
        const y = 33 + i * 25;
        text(g, name, 8, y, 8, i ? '#7a8873' : K.ink); box(g, 84, y - 2, 68, 4, 2, '#cfd8c8'); box(g, 84, y - 2, 68 * value, 4, 2, i ? '#9aa893' : K.orange); dot(g, 84 + 68 * value, y, i ? 5 : 6.5, i ? '#7a8873' : K.ink);
      });
    } },
  practice: {
    c(g, t) {
      const a = lerp(-38, 24, seg(t, .12, .74));
      hand(g, POSES.L, 54, 98, 35, { rot: 24, bare: true, dash: true, color: '#ffffff90', dots: '#ffffff90' });
      hand(g, POSES.L, 54, 98, 35, { rot: a, alpha: .92, color: t > .74 ? K.lime : K.orange });
    },
    s(g, t) {
      const k = seg(t, .12, .74), ok = k >= .999;
      g.fillStyle = ok ? '#22380f' : '#2b1c10'; g.fillRect(0, 0, 160, 100);
      text(g, 'Volume', 80, 8, 8, K.dim, 'center');
      ring(g, 80, 46, 26, k, ok ? K.lime : K.orange, 7);
      ok ? check(g, 80, 46, 24, K.lime) : text(g, Math.round(k * 100) + ' %', 80, 47, 15, '#fff', 'center', 700);
      text(g, ok ? 'Well done!' : 'Move further or faster', 80, 88, 9, ok ? K.lime : '#fff', 'center');
    } },
  wake: {
    c(g, t) {
      const k = lin(t, .12, .62), q = hand(g, POSES.open, 56, 106, 40, { color: k >= 1 ? K.lime : K.dim });
      ring(g, (q[0][0] + q[9][0]) / 2, (q[0][1] + q[9][1]) / 2, 25, k, K.orange, 4.5);
    },
    s(g, t) {
      const on = seg(t, .62, .7);
      wall(g, '#1a2430', '#243447'); g.fillStyle = '#0d131a'; g.fillRect(0, 86, 160, 14);
      [0, 1, 2, 3].forEach(n => box(g, 8 + n * 12, 89.5, 8, 7, 2, ['#5a7590', '#7f6a99', '#5f8f78', '#98785b'][n]));
      dot(g, 148, 93, 4.4, on > .5 ? K.lime : '#75818c');
      box(g, 16, 22, 128, 44, 8, on > .5 ? K.lime : '#101821', on > .5 ? null : '#4a5a69');
      const c = on > .5 ? K.ink : '#c5d0da';
      if (on > .5) { dot(g, 37, 44, 7, c); for (let n = 0; n < 8; n++) { const a = n * TAU / 8; line(g, [[37 + 10 * Math.cos(a), 44 + 10 * Math.sin(a)], [37 + 13 * Math.cos(a), 44 + 13 * Math.sin(a)]], c, 2); } }
      else { dot(g, 37, 44, 9, c); dot(g, 41.5, 41, 8, '#101821'); }
      text(g, on > .5 ? 'NEXA is awake' : 'NEXA is asleep', 58, 44.6, 11, c);
      if (on > 0 && on < 1) ripple(g, 148, 93, on, K.lime);
    } },
  smarthome: {
    c(g, t) { hand(g, pose(t, [.14, 'fist'], [.3, 'open'], [.44, 'open'], [.5, 'L']), 54, 105, 39, { rot: -34 * seg(t, .54, .86) }); },
    s(g, t) {
      const on = seg(t, .24, .38), level = on * lerp(1, .4, seg(t, .54, .86));
      g.fillStyle = '#10201c'; g.fillRect(0, 0, 160, 100); g.fillStyle = '#0a1613'; g.fillRect(0, 82, 160, 18);
      const glow = g.createRadialGradient(80, 36, 4, 80, 50, 78); glow.addColorStop(0, `rgb(255 226 120 / ${.95 * level})`); glow.addColorStop(1, 'rgb(255 226 120 / 0)');
      g.fillStyle = glow; g.fillRect(0, 0, 160, 100);
      line(g, [[80, 0], [80, 20]], '#7f9089', 2);
      g.fillStyle = K.mint; g.beginPath(); g.moveTo(71, 20); g.lineTo(89, 20); g.lineTo(100, 38); g.lineTo(60, 38); g.closePath(); g.fill();
      dot(g, 80, 39, 5.5, level > .05 ? '#fff3b8' : '#42544d');
      box(g, 42, 70, 76, 5, 2, '#5b4330'); box(g, 50, 75, 4, 16, 1, '#5b4330'); box(g, 106, 75, 4, 16, 1, '#5b4330'); box(g, 92, 58, 10, 12, 2, K.orange);
      text(g, Math.round(level * 100) + ' %', 150, 12, 9, K.txt, 'right');
    } },
  plugins: {
    c(g, t) { hand(g, POSES.open, 58 + 12 * Math.sin(TAU * 2.5 * lin(t, .08, .5)), 107, 38, { color: t > .3 ? K.mint : K.lime }); },
    s(g, t) {
      g.fillStyle = '#10231d'; g.fillRect(0, 0, 160, 100);
      ['Pointer', 'Scrolling', 'Windows'].forEach((name, i) => { box(g, 10, 7 + i * 22, 140, 18, 4, '#1c3a31'); check(g, 22, 16 + i * 22, 8, K.mint); text(g, name, 36, 16.5 + i * 22, 8.5); });
      const k = seg(t, .3, .56);
      g.save(); g.translate(170 * (1 - k), 0); box(g, 10, 73, 140, 18, 4, K.mint);
      line(g, [[19, 79], [19, 85]], K.ink, 1.8); line(g, [[25, 79], [25, 85]], K.ink, 1.8); box(g, 16.5, 81, 11, 6.6, 2.4, K.ink);
      text(g, 'Wave (plugin)', 36, 82.5, 8.5, K.ink, 'left', 700); if (t > .64) check(g, 140, 82, 9, K.ink); g.restore();
    } },
  awaylock: {
    c(g, t) { const x = lerp(60, 190, seg(t, .1, .38)); face(g, x, 50, 31, seg(t, .06, .2) * .8, 0); },
    s(g, t) {
      const gone = seg(t, .32, .42), locked = seg(t, .8, .86);
      wall(g, '#1d5a50', '#22405a'); win(g, 18, 14, 124, 70, K.mint); rows(g, 28, 30, 100, 6);
      g.fillStyle = `rgb(8 12 8 / ${.78 * gone})`; g.fillRect(0, 0, 160, 100);
      if (t > .42 && t < .8) {
        const p = (t - .42) / .38 * 3, n = 3 - Math.floor(p);
        ring(g, 80, 50, 27, 1 - (p % 1), K.amber, 5); text(g, String(n), 80, 51.4, 30, '#fff', 'center', 700);
      }
      if (locked > 0) { g.save(); g.globalAlpha *= locked; g.fillStyle = '#0e1d1a'; g.fillRect(0, 0, 160, 100); lock(g, 80, 48, 40, K.mint); g.restore(); }
    } },
  replay: {
    c(g, t) {
      const k = lin(t, .06, .46), x = u => lerp(26, 74, u), y = u => 104 + 8 * Math.sin(u * 9);
      const n = Math.round(k * 26);
      for (let i = 0; i < n; i++) { const u = i / 26; dot(g, x(u) + 4, y(u) - 76, 1.3, K.lilac); }
      hand(g, POSES.open, x(k), y(k), 35, { alpha: t > .5 ? .6 : 1 });
    },
    s(g, t) {
      const rec = lin(t, .06, .46), play = lin(t, .54, .94), playing = t > .5;
      g.fillStyle = '#1b1627'; g.fillRect(0, 0, 160, 100);
      if (playing) { g.fillStyle = K.lime; g.beginPath(); g.moveTo(8, 6); g.lineTo(18, 11); g.lineTo(8, 16); g.closePath(); g.fill(); } else dot(g, 13, 11, 4.6, K.red);
      text(g, playing ? '--replay' : '--record', 23, 11.5, 8.5);
      const cols = Math.round(rec * 29);
      for (let i = 0; i < cols; i++) for (let j = 0; j < 4; j++) dot(g, 10 + i * 5, 76 + j * 5 + 1.6 * Math.sin(i * .9 + j), 1.5, playing && i / 29 < play ? K.lime : K.lilac);
      if (playing) {
        hand(g, POSES.open, lerp(32, 124, play), 62 + 5 * Math.sin(play * 9), 18, { bare: true });
        line(g, [[10 + play * 140, 71], [10 + play * 140, 97]], '#fff', 1.8);
      }
    } },
  prediction: {
    c(g, t) { hand(g, POSES.point, 52 + 24 * Math.sin(t * TAU * 1.5), 108, 42); },
    s(g, t) {
      const at = u => 80 + 56 * Math.sin(u * TAU * 1.5);
      g.fillStyle = '#1b1627'; g.fillRect(0, 0, 160, 100);
      [['without prediction', 34, .075, '#9b92ad'], ['with prediction', 82, .012, K.lime]].forEach(([name, y, delay, color]) => {
        text(g, name, 10, y - 20, 8.5, color); line(g, [[18, y], [142, y]], 'rgb(255 255 255 / .16)', 2);
        const real = at(t), shown = at(t - delay);
        line(g, [[real, y], [shown, y]], color, 3); dot(g, shown, y, 6, color); dot(g, real, y, 8.5, null, '#fff', 2);
      });
    } },
};
