/* ==========================================================================
   Shared pixel sprites for UI v2 mockups (both styles).
   A tiny pixel-art rasteriser: shapes (ellipse, polygon, rect) are filled on
   an N x N art grid with 4-tone ramps (shadow, mid, light, highlight) lit from
   the top-left, ordered (Bayer) dithering at tone borders, inner part lines
   and a selective outline (darker on the shadow side). No external files.

   API
     SPR.url(name, scale)        data-URL of an icon (16 x 16 grid) or portrait
     SPR.img(name, px, cls)      <img> markup at px size (16/32/48/64/96)
     SPR.face(who, px, cls)      round portrait markup (24 x 24 grid, cropped)
     SPR.upgrade(root)           swaps <img src=".../icons/NAME.png"> for the
                                 richer sprite when one exists, and resident
                                 creature sprites inside round frames for
                                 portraits (by data-who, nearby name, or role)
     SPR.names(), SPR.people     lists for the contact sheet
   Runs SPR.upgrade(document) on window load. Opt out per image: data-spr="off".
   ========================================================================== */
(function () {
  'use strict';

  /* ------------------------------------------------------------- palette */
  // ramp = [outline, shadow, mid, light, highlight]
  var C = {
    bark: ['#1e1209', '#4a2c16', '#6b4423', '#8d5e33', '#b07d48'],
    wood: ['#26170b', '#6e4521', '#97622f', '#c08446', '#e3ac6a'],
    plank: ['#2a190b', '#86562a', '#b07738', '#d49c55', '#f2c886'],
    grain: ['#3a2410', '#a8763c', '#d2a05c', '#ebc488', '#fbe3b8'],
    stone: ['#17191e', '#454a55', '#6b727f', '#98a0ac', '#cfd6de'],
    slate: ['#121419', '#353a45', '#535a69', '#7a8291', '#aab3c1'],
    sand: ['#2b2218', '#7d6a52', '#a68f70', '#c9b292', '#ece0c6'],
    iron: ['#12151b', '#3b4352', '#636e82', '#97a4b9', '#e3ecf7'],
    gold: ['#331d04', '#8c5a0e', '#c8901e', '#f0c03c', '#fff2a6'],
    amber: ['#2e1a02', '#a86a0c', '#e09a1c', '#f6c44a', '#fff0a8'],
    copper: ['#2a1206', '#8a3c16', '#c4622a', '#e8904a', '#ffcf94'],
    wheat: ['#3a2806', '#9a7018', '#cfa032', '#ecc85a', '#fbeaa0'],
    straw: ['#3a2c0c', '#a07c2c', '#c9a448', '#e6c66c', '#f8e6a6'],
    bread: ['#341a06', '#8c4614', '#bd7330', '#e0a157', '#f6d394'],
    crust: ['#2c1404', '#6e3410', '#9a5420', '#c47c3a', '#e8b070'],
    sack: ['#2e271b', '#93856a', '#c4b694', '#e3d8bc', '#fbf6ea'],
    carrot: ['#360f04', '#a3381a', '#dd6224', '#f6903f', '#ffc884'],
    leaf: ['#0d1f0b', '#2a5420', '#46802c', '#72b040', '#bfe680'],
    leafD: ['#0b1a0a', '#1f4019', '#336426', '#4f8a32', '#86bd55'],
    cabb: ['#10260e', '#3a6c2a', '#62a03e', '#94cc60', '#d8f4a4'],
    berry: ['#22060e', '#6c1026', '#a81c3a', '#da3d52', '#ff9aa4'],
    apple: ['#2a0606', '#8a1414', '#c42a1e', '#ec5a36', '#ffb08a'],
    red: ['#2a0807', '#7a1a14', '#b02e22', '#d8503a', '#f79a7c'],
    wine: ['#1e0508', '#5a1420', '#82202e', '#aa3644', '#d6707a'],
    blue: ['#0c1426', '#203e72', '#2f5ca2', '#4f84cc', '#a4c8f4'],
    navy: ['#080c18', '#18284a', '#24396a', '#355290', '#6a8cc8'],
    green: ['#0e1e0c', '#2c5422', '#447a30', '#68a444', '#a8d878'],
    olive: ['#14180a', '#3e4a1e', '#5a6a2a', '#7a8c3c', '#a8b866'],
    cloth: ['#1c140e', '#4a3826', '#6c5338', '#8f714e', '#b89a72'],
    linen: ['#2a2418', '#a29278', '#c9b896', '#e4d6b6', '#fbf3de'],
    leather: ['#1e1008', '#55311a', '#7c4a26', '#a26838', '#c99060'],
    white: ['#2a2a30', '#a8aab4', '#cfd2da', '#eceef2', '#ffffff'],
    purple: ['#1a0c22', '#4a2266', '#6a3592', '#9058bc', '#cca4ec'],
    teal: ['#081c1e', '#1c5258', '#2a7c80', '#46a8a8', '#9ee4dc'],
    fire: ['#3a0e02', '#c2380c', '#f2731c', '#ffb43a', '#fff2a0'],
    glass: ['#0e1a26', '#2c5a7a', '#4f8fb4', '#8cc4e0', '#e4f6ff'],
    roof: ['#220a06', '#7a2818', '#a83c24', '#cc5a36', '#ec8a5c'],
    plaster: ['#2a2418', '#b3a282', '#d6c6a2', '#ece0c2', '#fbf4e2'],
    orc: ['#0e1a0a', '#34501c', '#4e7028', '#6e9236', '#a0c060'],
    skin: ['#3a1d12', '#b46e4c', '#dc966c', '#f2b98e', '#ffdcbc'],
    skinT: ['#2e160c', '#94573a', '#bd7a52', '#d99b6e', '#f3c296'],
    skinD: ['#1e0e08', '#5e3420', '#83492c', '#a5643e', '#c88a5c'],
    hairBrown: ['#140c06', '#3a2414', '#5a3820', '#7c5230', '#9e7044'],
    hairBlack: ['#08080a', '#1c1a1e', '#2e2a30', '#433e46', '#5e5862'],
    hairBlond: ['#2e2008', '#8a6a24', '#bf9a3e', '#e2c264', '#f6e2a0'],
    hairRed: ['#2a0c04', '#7a2a10', '#a8441c', '#cf6a30', '#ee9a5a'],
    hairGrey: ['#1e1e22', '#6a6a72', '#94949c', '#bcbcc4', '#e2e2e8'],
    soot: ['#0c0c0e', '#26262c', '#3a3a42', '#50505a', '#6c6c78']
  };

  var BAYER = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];
  var LX = -0.55, LY = -0.68, LZ = 0.62;
  (function () { var n = Math.sqrt(LX * LX + LY * LY + LZ * LZ); LX /= n; LY /= n; LZ /= n; })();

  function h2r(h) { var n = parseInt(h.slice(1), 16); return [n >> 16 & 255, n >> 8 & 255, n & 255]; }
  function r2h(r) { return '#' + r.map(function (v) { v = Math.max(0, Math.min(255, Math.round(v))); return (v < 16 ? '0' : '') + v.toString(16); }).join(''); }
  function mix(a, b, t) { var x = h2r(a), y = h2r(b); return r2h([0, 1, 2].map(function (i) { return x[i] + (y[i] - x[i]) * t; })); }

  /* -------------------------------------------------------------- shapes */
  function E(cx, cy, rx, ry) {
    return { k: 'e', cx: cx, cy: cy, rx: rx, ry: ry, bb: [cx - rx, cy - ry, cx + rx, cy + ry],
      in: function (x, y) { var a = (x - cx) / rx, b = (y - cy) / ry; return a * a + b * b <= 1; } };
  }
  function P(p) {
    var x0 = 1e9, y0 = 1e9, x1 = -1e9, y1 = -1e9, i;
    for (i = 0; i < p.length; i += 2) { x0 = Math.min(x0, p[i]); x1 = Math.max(x1, p[i]); y0 = Math.min(y0, p[i + 1]); y1 = Math.max(y1, p[i + 1]); }
    return { k: 'p', bb: [x0, y0, x1, y1], in: function (x, y) {
      var c = false, n = p.length / 2, j = n - 1;
      for (var k = 0; k < n; j = k++) {
        var xi = p[k * 2], yi = p[k * 2 + 1], xj = p[j * 2], yj = p[j * 2 + 1];
        if (((yi > y) !== (yj > y)) && (x < (xj - xi) * (y - yi) / (yj - yi) + xi)) c = !c;
      }
      return c;
    } };
  }
  function R(x, y, w, h) { return P([x, y, x + w, y, x + w, y + h, x, y + h]); }
  // thick segment (quad) from (x0,y0) to (x1,y1) of width w
  function SEG(x0, y0, x1, y1, w) {
    var dx = x1 - x0, dy = y1 - y0, l = Math.sqrt(dx * dx + dy * dy) || 1, nx = -dy / l * w / 2, ny = dx / l * w / 2;
    return P([x0 + nx, y0 + ny, x1 + nx, y1 + ny, x1 - nx, y1 - ny, x0 - nx, y0 - ny]);
  }
  function CUT(a, b) { return { k: a.k, cx: a.cx, cy: a.cy, rx: a.rx, ry: a.ry, bb: a.bb, in: function (x, y) { return a.in(x, y) && !b.in(x, y); } }; }
  function AND(a, b) { return { k: a.k, cx: a.cx, cy: a.cy, rx: a.rx, ry: a.ry, bb: a.bb, in: function (x, y) { return a.in(x, y) && b.in(x, y); } }; }
  function OR(a, b) {
    return { k: 'p', bb: [Math.min(a.bb[0], b.bb[0]), Math.min(a.bb[1], b.bb[1]), Math.max(a.bb[2], b.bb[2]), Math.max(a.bb[3], b.bb[3])],
      in: function (x, y) { return a.in(x, y) || b.in(x, y); } };
  }
  function HP(f) { return { k: 'p', bb: [-99, -99, 99, 99], in: f }; }

  /* -------------------------------------------------------------- canvas */
  function Pix(w, h) {
    this.w = w; this.h = h; this.n = 0;
    this.col = new Array(w * h).fill(null);
    this.rmp = new Array(w * h).fill(null);
    this.lay = new Int16Array(w * h).fill(-1);
    this.nool = new Uint8Array(w * h);
  }
  Pix.prototype.ok = function (x, y) { return x >= 0 && y >= 0 && x < this.w && y < this.h; };
  Pix.prototype.filled = function (x, y) { return this.ok(x, y) && this.col[y * this.w + x] !== null; };
  Pix.prototype.set = function (x, y, c, r, nool) {
    if (!this.ok(x, y)) return;
    var i = y * this.w + x;
    this.col[i] = c; this.rmp[i] = r || null; this.lay[i] = this.n; this.nool[i] = nool ? 1 : 0;
  };
  // pixel: p(x, y, ramp, toneIndex) or p(x, y, '#hex')
  Pix.prototype.p = function (x, y, r, i, nool) {
    if (typeof r === 'string') this.set(x, y, r, null, i === true || nool);
    else this.set(x, y, r[i == null ? 2 : i], r, nool);
    return this;
  };
  // hand-drawn rows: pal maps a char to [ramp, tone] or '#hex'; '.' is empty
  Pix.prototype.map = function (x0, y0, rows, pal) {
    this.n++;
    for (var y = 0; y < rows.length; y++) for (var x = 0; x < rows[y].length; x++) {
      var ch = rows[y][x], v = pal[ch]; if (!v) continue;
      if (typeof v === 'string') this.set(x0 + x, y0 + y, v, null); else this.set(x0 + x, y0 + y, v[0][v[1]], v[0]);
    }
    return this;
  };
  Pix.prototype.ps = function (r, i, pts) { for (var k = 0; k < pts.length; k += 2) this.p(pts[k], pts[k + 1], r, i); return this; };
  Pix.prototype.ln = function (x0, y0, x1, y1, r, i, nool) {
    var dx = Math.abs(x1 - x0), dy = -Math.abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, e = dx + dy;
    for (;;) {
      this.p(x0, y0, r, i, nool);
      if (x0 === x1 && y0 === y1) break;
      var e2 = 2 * e;
      if (e2 >= dy) { e += dy; x0 += sx; }
      if (e2 <= dx) { e += dx; y0 += sy; }
    }
    return this;
  };
  // fill a shape. o: sh ('sph'|'bev'|'cylH'|'cylV'|'flat'), tone (fixed 0..3), b (bias), dz (dither),
  //   ol (inner line where the shape meets earlier fills), g (vertical gradient), cx/cy/rx/ry (light body)
  Pix.prototype.f = function (s, r, o) {
    o = o || {};
    this.n++;
    var bb = s.bb, w = this.w, h = this.h;
    var x0 = Math.max(0, Math.floor(bb[0])), y0 = Math.max(0, Math.floor(bb[1]));
    var x1 = Math.min(w - 1, Math.ceil(bb[2])), y1 = Math.min(h - 1, Math.ceil(bb[3]));
    var sh = o.sh || (s.k === 'e' ? 'sph' : 'bev');
    var cx = o.cx != null ? o.cx : (s.cx != null ? s.cx : (bb[0] + bb[2]) / 2);
    var cy = o.cy != null ? o.cy : (s.cy != null ? s.cy : (bb[1] + bb[3]) / 2);
    var rx = o.rx || (s.rx != null ? s.rx : (bb[2] - bb[0]) / 2) || 1;
    var ry = o.ry || (s.ry != null ? s.ry : (bb[3] - bb[1]) / 2) || 1;
    var dz = o.dz == null ? 0.14 : o.dz, bias = o.b || 0, gr = o.g == null ? 1 : o.g;
    var self = this, pend = [];
    function ins(x, y) { return s.in(x + 0.5, y + 0.5); }
    for (var y = y0; y <= y1; y++) for (var x = x0; x <= x1; x++) {
      if (!ins(x, y)) continue;
      var t;
      if (o.tone != null) t = null;
      else if (sh === 'flat') t = (o.t == null ? 0.5 : o.t) + bias;
      else if (sh === 'bev') {
        t = 0.52 + bias - 0.22 * gr * ((y + 0.5 - bb[1]) / Math.max(1, bb[3] - bb[1]) - 0.5);
        if (!ins(x - 1, y) || !ins(x, y - 1)) t += 0.28;
        if (!ins(x + 1, y) || !ins(x, y + 1)) t -= 0.3;
      } else {
        var nx = (x + 0.5 - cx) / rx, ny = (y + 0.5 - cy) / ry;
        if (sh === 'cylH') nx = 0.25 * nx;
        if (sh === 'cylV') ny = 0.25 * ny;
        var d = nx * nx + ny * ny; if (d > 1) { nx /= Math.sqrt(d); ny /= Math.sqrt(d); d = 1; }
        var nz = Math.sqrt(1 - d);
        t = 0.5 + 0.6 * (nx * LX + ny * LY + nz * LZ) - 0.08 + bias;
      }
      var tone;
      if (t === null) tone = o.tone;
      else {
        var tt = t + (BAYER[(y & 3) * 4 + (x & 3)] / 16 - 0.47) * dz;
        tone = tt < 0.3 ? 0 : tt < 0.6 ? 1 : tt < 0.86 ? 2 : 3;
        if (o.max != null && tone > o.max) tone = o.max;
        if (o.min != null && tone < o.min) tone = o.min;
      }
      var line = false;
      if (o.ol) {
        var nb = [[-1, 0], [1, 0], [0, -1], [0, 1]];
        for (var k = 0; k < 4; k++) {
          var ax = x + nb[k][0], ay = y + nb[k][1];
          if (!ins(ax, ay) && self.filled(ax, ay) && (o.ol !== 'down' || nb[k][1] === 1 || nb[k][0] === 1)) { line = true; break; }
        }
      }
      pend.push([x, y, line ? r[0] : r[1 + tone]]);
    }
    for (var q = 0; q < pend.length; q++) this.set(pend[q][0], pend[q][1], pend[q][2], r, o.nool);
    return this;
  };
  // run fn(x, y) for every filled pixel inside the shape
  Pix.prototype.each = function (s, fn) {
    for (var y = 0; y < this.h; y++) for (var x = 0; x < this.w; x++)
      if (this.filled(x, y) && s.in(x + 0.5, y + 0.5)) fn(x, y);
    return this;
  };
  // recolour a filled pixel to tone i of its own ramp
  Pix.prototype.tone = function (x, y, i) {
    if (!this.filled(x, y)) return this;
    var r = this.rmp[y * this.w + x]; if (r) this.col[y * this.w + x] = r[i];
    return this;
  };
  // selective outline: darkest tone of the neighbour ramp; softer on the lit (top-left) side
  Pix.prototype.outline = function () {
    var w = this.w, h = this.h, src = this.col.slice(), rm = this.rmp.slice(), ly = this.lay.slice(), no = this.nool;
    for (var y = 0; y < h; y++) for (var x = 0; x < w; x++) {
      var i = y * w + x; if (src[i] !== null) continue;
      var best = -1, lit = false, bc = null;
      [[1, 0, 1], [0, 1, 1], [-1, 0, 0], [0, -1, 0]].forEach(function (d) {
        var ax = x + d[0], ay = y + d[1]; if (ax < 0 || ay < 0 || ax >= w || ay >= h) return;
        var j = ay * w + ax; if (src[j] === null || no[j]) return;
        if (ly[j] > best) { best = ly[j]; lit = !!d[2]; bc = j; }
      });
      if (bc === null) continue;
      var r = rm[bc], c = r ? r[0] : mix(src[bc], '#000000', 0.7);
      if (lit && r) c = mix(r[0], r[1], 0.38);
      this.col[i] = c; this.rmp[i] = r; this.lay[i] = -2;
    }
    return this;
  };
  Pix.prototype.blit = function (src, ox, oy) {
    for (var y = 0; y < src.h; y++) for (var x = 0; x < src.w; x++) {
      var i = y * src.w + x; if (src.col[i] === null) continue;
      var X = x + ox, Y = y + oy; if (!this.ok(X, Y)) continue;
      var j = Y * this.w + X; this.col[j] = src.col[i]; this.rmp[j] = src.rmp[i]; this.lay[j] = 0;
    }
    return this;
  };
  Pix.prototype.canvas = function (s) {
    var c = document.createElement('canvas'); c.width = this.w * s; c.height = this.h * s;
    var x2 = c.getContext('2d');
    for (var y = 0; y < this.h; y++) for (var x = 0; x < this.w; x++) {
      var v = this.col[y * this.w + x]; if (v === null) continue;
      x2.fillStyle = v; x2.fillRect(x * s, y * s, s, s);
    }
    return c;
  };

  /* -------------------------------------------------------- small makers */
  function cube(g, cx, ty, a, hgt, r, o) {
    o = o || {};
    var hb = a / 2;
    g.f(P([cx, ty, cx + a, ty + hb, cx, ty + a, cx - a, ty + hb]), r, { tone: o.top == null ? 3 : o.top, ol: true });
    g.f(P([cx - a, ty + hb, cx, ty + a, cx, ty + a + hgt, cx - a, ty + hb + hgt]), r, { tone: o.left == null ? 2 : o.left, ol: 'down' });
    g.f(P([cx, ty + a, cx + a, ty + hb, cx + a, ty + hb + hgt, cx, ty + a + hgt]), r, { tone: o.right == null ? 0 : o.right, ol: true });
  }
  function sparkle(g, x, y, c) { g.p(x, y, c || '#ffffff', true); g.p(x - 1, y, c || '#fff6d0', true); g.p(x + 1, y, c || '#fff6d0', true); g.p(x, y - 1, c || '#fff6d0', true); g.p(x, y + 1, c || '#fff6d0', true); }
  function logEnd(g, cx, cy, rx, ry) {
    g.f(E(cx, cy, rx + 0.6, ry + 0.5), C.bark, { tone: 0, ol: true });
    g.f(E(cx + 0.1, cy, rx - 0.2, ry - 0.2), C.grain, { tone: 2 });
    g.p(Math.floor(cx) - 1, Math.floor(cy) - 1, C.grain, 4);
    g.p(Math.floor(cx), Math.floor(cy), C.grain, 0).p(Math.floor(cx), Math.floor(cy) + 1, C.grain, 1);
  }
  function house(g, x, y, s, roofR) {
    // timber-framed house, footprint width s*9 at origin x,y (bottom-left)
    var w = 9 * s, hw = 6 * s;
    g.f(R(x + 0.5, y - hw, w - 1, hw), C.plaster, { g: 0.6 });
    g.f(P([x - 1, y - hw + 0.5, x + w / 2, y - hw - 5.6 * s, x + w + 1, y - hw + 0.5]), roofR || C.roof, { ol: true });
    return { wall: [x + 0.5, y - hw, w - 1, hw] };
  }

  /* ---------------------------------------------------------- sprite defs */
  var DEF = {}, ALIAS = {};
  function def(name, fn, size) { DEF[name] = { fn: fn, size: size || 16 }; }

  /* ===== items ===== */
  function logRound(g, cx, cy, r) {
    g.f(OR(E(cx + 1.8, cy - 1.4, r, r), SEG(cx, cy, cx + 1.8, cy - 1.4, 2 * r)), C.bark, { sh: 'sph', cx: cx + 1, cy: cy - 1, rx: r + 1, ry: r + 1, b: -0.08, ol: true });
    g.f(E(cx, cy, r, r), C.bark, { tone: 1, ol: true });
    g.f(E(cx, cy, r - 1, r - 1), C.grain, { b: 0.08 });
    g.f(CUT(E(cx, cy, r - 1.9, r - 1.9), E(cx, cy, r - 2.8, r - 2.8)), C.grain, { tone: 0 });
    g.p(Math.floor(cx), Math.floor(cy), C.grain, 1);
  }
  function logH(g, x0, cy, len, r) {
    g.f(OR(R(x0, cy - r, len, 2 * r), E(x0 + len, cy, r * 0.55, r)), C.bark, { sh: 'cylH', cy: cy, ry: r, ol: true });
    for (var x = Math.ceil(x0 + 2); x < x0 + len; x += 3) { g.tone(x, Math.round(cy - 1), 1); g.tone(x + 1, Math.round(cy + 1), 1); }
    g.f(E(x0, cy, r * 0.62 + 0.6, r + 0.5), C.bark, { tone: 0, ol: true });
    g.f(E(x0 + 0.2, cy, r * 0.62 - 0.1, r - 0.35), C.grain, { tone: 3 });
    g.p(Math.floor(x0), Math.floor(cy), C.grain, 1).p(Math.floor(x0), Math.floor(cy) - 1, C.grain, 2).p(Math.floor(x0) - 1, Math.floor(cy) - 2, C.grain, 4);
  }
  def('item_wood', function (g) {
    logH(g, 5.6, 5.4, 8.2, 2.9);
    logH(g, 3, 11.6, 10.6, 3.1);
    g.p(11, 2, C.bark, 2).p(12, 1, C.leaf, 3).p(13, 1, C.leaf, 2).p(12, 0, C.leaf, 4).p(13, 2, C.leaf, 1);
  });
  def('item_lumber', function (g) {
    [[1, 10], [2, 6.6], [0.6, 3.2]].forEach(function (q, k) {
      var x = q[0], y = q[1];
      g.f(P([x + 1.6, y, x + 14.4, y, x + 12.8, y + 1.8, x, y + 1.8]), C.plank, { tone: 3 });
      g.f(R(x, y + 1.8, 12.8, 2.2), C.plank, { tone: 1 });
      g.f(P([x + 12.8, y + 1.8, x + 14.4, y, x + 14.4, y + 2.2, x + 12.8, y + 4]), C.grain, { tone: 1 });
      var yy = Math.floor(y + 2.6);
      g.p(Math.floor(x + 2), yy, C.iron, 3).p(Math.floor(x + 10), yy, C.iron, 3);
      g.p(Math.floor(x + 5), Math.floor(y + 1), C.plank, 2).p(Math.floor(x + 6), Math.floor(y + 1), C.plank, 2).p(Math.floor(x + 9), Math.floor(y + 0.6), C.plank, 4);
      g.p(Math.floor(x + 6), yy, C.plank, 0).p(Math.floor(x + 7), yy, C.plank, 1);
    });
  });
  def('item_stone', function (g) {
    g.f(P([9.4, 14.8, 10, 11.2, 12, 9.2, 14.2, 9.4, 15.6, 12, 15.4, 14.8]), C.slate, { sh: 'sph', cx: 12.5, cy: 11.5, rx: 3.6, ry: 3.4 });
    g.f(P([1, 13.2, 1.6, 9.2, 4.4, 5.6, 8.6, 5.2, 11.2, 8, 11.4, 12.6, 9.6, 14.8, 2.4, 14.8]), C.stone, { sh: 'sph', cx: 5.6, cy: 9.4, rx: 5.6, ry: 5, ol: true });
    g.f(E(7.5, 14.2, 1.8, 1.1), C.stone, { b: 0.05 });
    g.ps(C.stone, 1, [6, 8, 6, 9, 7, 10, 7, 11, 3, 11]);
    g.ps(C.stone, 4, [4, 7, 5, 6, 3, 8]);
    g.p(5, 5, C.leaf, 3).p(6, 5, C.leaf, 2).p(4, 6, C.leaf, 2);
  });
  function block(g, x, y, w, h, d, r) {
    g.f(P([x, y, x + d, y - d, x + w + d, y - d, x + w, y]), r, { tone: 3, ol: true });
    g.f(P([x + w, y, x + w + d, y - d, x + w + d, y + h - d, x + w, y + h]), r, { tone: 0, ol: true });
    g.f(R(x, y, w, h), r, { b: -0.06, ol: true });
  }
  def('item_stone_block', function (g) {
    block(g, 0.6, 10.2, 6.6, 4.8, 1.6, C.sand);
    block(g, 7.4, 10.2, 6.6, 4.8, 1.6, C.sand);
    block(g, 4, 5, 6.6, 4.8, 1.6, C.sand);
    g.ps(C.sand, 1, [3, 12, 4, 13, 10, 13, 11, 12, 7, 7, 6, 8]);
    g.ps(C.sand, 4, [2, 11, 9, 11, 5, 6]);
  });
  function crate(g, x, y, w, h, d) {
    g.f(P([x, y, x + d, y - d, x + w + d, y - d, x + w, y]), C.plank, { tone: 3, ol: true });
    g.f(P([x + w, y, x + w + d, y - d, x + w + d, y + h - d, x + w, y + h]), C.plank, { tone: 0, ol: true });
    g.f(R(x, y, w, h), C.plank, { b: -0.04, ol: true });
    var X = Math.round(x), Y = Math.round(y), W = Math.round(w), H = Math.round(h);
    for (var i = 1; i < W - 1; i++) { g.tone(X + i, Y + Math.round(H / 2) - 1, 1); }
    g.ln(X + 1, Y + H - 2, X + W - 2, Y + 1, C.plank, 4);
    g.ln(X + 2, Y + H - 2, X + W - 2, Y + 2, C.plank, 1);
    g.ps(C.iron, 3, [X, Y, X + W - 1, Y, X, Y + H - 1, X + W - 1, Y + H - 1]);
  }
  def('item_ore', function (g) {
    g.f(P([1, 13.6, 2, 8.4, 5, 5.2, 9.6, 4.6, 12.6, 7.4, 13.4, 12, 11, 14.8, 2.6, 14.8]), C.slate, { sh: 'sph', cx: 6.5, cy: 8.6, rx: 6.2, ry: 5.6 });
    g.ps(C.copper, 2, [5, 8, 6, 8, 6, 9, 7, 9, 9, 11, 10, 11, 10, 12, 4, 11, 9, 6]);
    g.ps(C.copper, 3, [5, 7, 10, 10, 4, 10]);
    g.ps(C.copper, 4, [5, 7, 10, 10]);
    g.ps(C.slate, 4, [4, 6, 3, 8, 6, 5]);
    g.f(E(13, 13.2, 2, 1.6), C.copper, {});
    sparkle(g, 13, 2);
  });
  def('item_ingot', function (g) {
    var ing = function (x, y, w, hh) { g.f(P([x, y + hh, x + w, y + hh, x + w - 1.4, y, x + 1.4, y]), C.iron, { b: 0.04 }); };
    ing(0.6, 10, 7.6, 4.4); ing(7.8, 10, 7.6, 4.4); ing(4.2, 5.8, 7.6, 4.2);
    g.ps(C.iron, 1, [4, 12, 11, 12, 8, 8]);
    sparkle(g, 12, 3);
  });
  def('item_gold', function (g) {
    var stack = function (cx, top, bot) {
      g.f(R(cx - 3, top, 6, bot - top), C.gold, { sh: 'cylV', cx: cx, rx: 3 });
      for (var y = Math.ceil(top) + 1; y < bot; y += 2) for (var x = cx - 3; x < cx + 3; x++) g.tone(x, y, 1);
      g.f(E(cx, top, 3, 1.3), C.gold, { tone: 3 });
      g.p(cx - 1, Math.floor(top), C.gold, 4).p(cx, Math.floor(top), C.gold, 2);
    };
    stack(10, 5.4, 13.4); stack(5, 8.6, 14.6);
    g.f(E(12.2, 12, 2.6, 2.8), C.gold, { ol: true });
    g.f(E(12.2, 12, 1.2, 1.4), C.gold, { tone: 1 });
    g.p(12, 12, C.gold, 3);
    sparkle(g, 3, 3);
  });
  def('item_wheat', function (g) {
    g.map(0, 0, [
      '................',
      '.......ab.......',
      '..a...abba...b..',
      '.aab..baab..abb.',
      '.abba.abba.abba.',
      '..bab.baab.bab..',
      '..abb.abba.bba..',
      '...ab.baab.ba...',
      '....b..ab..b....',
      '.....s.ss.s.....',
      '......ssss......',
      '.....rrrrrr.....',
      '......tsst......',
      '.....s.ss.s.....',
      '....s..ss..s....',
      '...s...ss...s...'
    ], { a: [C.wheat, 4], b: [C.wheat, 2], s: [C.straw, 2], t: [C.straw, 1], r: [C.red, 2] });
    g.ps(C.wheat, 3, [7, 2, 8, 4, 3, 3, 12, 4, 7, 6, 3, 5, 13, 5]);
    g.ps(C.wheat, 1, [8, 7, 4, 6, 11, 6]);
    g.p(10, 11, C.red, 1).p(5, 11, C.red, 3);
  });
  def('item_flour', function (g) {
    g.f(E(8, 11, 5.8, 4.4), C.sack, { cy: 10 });
    g.f(P([5.2, 7.4, 10.8, 7.4, 11.8, 4.4, 4.2, 4.4]), C.sack, { ol: true });
    g.f(P([4, 4.6, 5.6, 1.6, 7.2, 3.6, 8.8, 1.4, 10.4, 3.6, 12, 4.6]), C.sack, { tone: 3 });
    g.f(R(4.8, 6.4, 6.4, 1.3), C.leather, { tone: 2 });
    g.p(11, 6, C.leather, 2).p(12, 7, C.leather, 1);
    g.ps(C.wheat, 2, [8, 9, 7, 10, 9, 10, 8, 11, 8, 12, 8, 13]);
    g.ps(C.wheat, 3, [8, 9, 7, 10]);
    g.p(14, 14, '#ffffff', true).p(13, 15, '#f2ead8', true).p(1, 14, '#f2ead8', true).p(6, 2, '#ffffff', true);
  });
  def('item_bread', function (g) {
    g.f(E(12, 6.4, 3, 2.4), C.crust, {});
    g.f(E(7.6, 10.2, 6.6, 3.8), C.bread, { ol: true, cy: 9.4 });
    [[4, 10], [7, 9], [10, 9]].forEach(function (q) {
      g.p(q[0], q[1], '#f6dcaa').p(q[0] + 1, q[1] - 1, '#fbe8c0').p(q[0] + 1, q[1], C.bread, 1);
    });
    g.ps(C.bread, 4, [5, 7, 6, 7, 8, 7]);
    g.ps(C.crust, 4, [11, 5]);
  });
  def('item_vegetable', function (g) {
    g.f(E(3.4, 11, 2.4, 2.8), C.cabb, { b: -0.1 });
    g.f(E(9.8, 11.2, 2.4, 2.8), C.cabb, { b: -0.1 });
    g.f(E(6.6, 8.8, 4.6, 4.4), C.cabb, { ol: true });
    g.ps(C.cabb, 1, [6, 6, 6, 7, 7, 8, 7, 9, 7, 10, 5, 9, 4, 10, 9, 9]);
    g.ps(C.cabb, 4, [4, 6, 5, 5]);
    g.f(P([7, 15.4, 12.4, 6.2, 15, 7.6]), C.carrot, { ol: true });
    g.ps(C.carrot, 1, [11, 10, 12, 9, 10, 12]);
    g.ps(C.carrot, 4, [11, 8, 9, 11]);
    g.ln(13, 6, 15, 2, C.leaf, 3); g.ln(13, 6, 12, 2, C.leaf, 2); g.ln(14, 6, 15, 4, C.leaf, 4);
    g.f(E(3.4, 13.6, 1.9, 1.7), C.wine, { ol: true });
    g.p(2, 15, C.wine, 1).p(3, 11, C.leaf, 3).p(4, 10, C.leaf, 2);
  });
  def('item_berries', function (g) {
    g.ln(2, 2, 8, 7, C.bark, 2); g.ln(8, 7, 9, 9, C.bark, 2);
    g.f(E(4, 6.4, 2.4, 1.4), C.leaf, {});
    g.f(E(9.6, 3.4, 2.4, 1.4), C.leaf, {});
    g.ps(C.leaf, 1, [3, 6, 9, 3]);
    [[8.5, 9.5], [11.5, 9], [6, 11.5], [10, 12], [13, 12.2], [8, 14], [11.5, 14.4], [5, 14.2]].forEach(function (b) {
      g.f(E(b[0], b[1], 1.6, 1.6), C.berry, { ol: true });
      g.p(Math.floor(b[0] - 0.6), Math.floor(b[1] - 0.6), '#ffd0d4');
    });
  });
  def('item_sword', function (g) {
    g.f(P([5.2, 9.8, 13, 2, 14.6, 1.4, 14, 3, 6.2, 10.8]), C.iron, { b: 0.05 });
    g.ln(6, 10, 13, 3, C.iron, 4);
    g.f(SEG(2.6, 9, 6.8, 13.2, 1.7), C.gold, { ol: true });
    g.f(SEG(2.2, 13.8, 4.6, 11.4, 1.6), C.leather, {});
    g.ps(C.leather, 1, [3, 12, 4, 11]);
    g.f(E(1.9, 14.1, 1.4, 1.4), C.gold, {});
    sparkle(g, 12, 6);
  });
  def('item_bow', function (g) {
    var arc = AND(CUT(E(14, 14, 12.4, 12.4), E(14, 14, 10.6, 10.6)), HP(function (x, y) { return x < 14 && y < 14; }));
    g.f(arc, C.wood, { sh: 'bev' });
    g.ln(2, 13, 13, 2, C.linen, 3, true);
    g.ln(3, 13, 13, 3, C.linen, 1, true);
    g.f(SEG(3.2, 5.6, 5.6, 3.2, 2.4), C.leather, { ol: true });
    g.ps(C.leather, 3, [4, 4, 5, 3]);
    g.p(1, 14, C.wood, 0).p(14, 1, C.wood, 0);
    g.f(SEG(6, 10, 13.6, 2.4, 1), C.wood, { tone: 3 });
    g.f(P([13, 1, 15, 1, 15, 3]), C.iron, {});
    g.ps(C.red, 3, [6, 11, 5, 10, 7, 11]);
  });

  /* ===== resource groups (top bar) ===== */
  def('group_food', function (g) {
    g.f(SEG(11.6, 8.4, 14.2, 2.8, 2), C.carrot, {});
    g.ln(14, 3, 15, 1, C.leaf, 3); g.p(13, 1, C.leaf, 2);
    g.f(E(5.6, 7.6, 3.8, 2.4), C.bread, {});
    g.ps(C.bread, 4, [4, 6, 6, 6]);
    g.f(E(10.2, 7.4, 2.4, 2.4), C.apple, { ol: true });
    g.p(10, 4, C.bark, 1).p(11, 4, C.leaf, 3).p(9, 6, '#ffd2c0');
    g.f(P([1.6, 9, 14.4, 9, 12.8, 15, 3.2, 15]), C.straw, { ol: true });
    g.each(P([1.6, 9, 14.4, 9, 12.8, 15, 3.2, 15]), function (x, y) { if (y > 9 && ((x + (y >> 1)) % 3 === 0)) g.tone(x, y, 1); });
    g.f(R(1, 8.2, 14, 1.8), C.straw, { tone: 3, ol: true });
  });
  def('group_wood', function (g) {
    g.f(R(3, 8, 10, 6), C.bark, { sh: 'cylV', cx: 8, rx: 5 });
    g.f(P([1.4, 14.6, 3.4, 11.4, 4.4, 14.6]), C.bark, {});
    g.f(P([11.6, 14.6, 12.6, 11.4, 14.6, 14.6]), C.bark, {});
    g.ps(C.bark, 1, [5, 10, 5, 11, 10, 11, 10, 12, 7, 12]);
    g.f(E(8, 8, 5, 2), C.grain, { tone: 2, ol: true });
    g.ps(C.grain, 1, [6, 8, 7, 7, 9, 7, 10, 8, 8, 8]);
    g.f(SEG(9.2, 7.2, 14.6, 1.6, 1.4), C.wood, {});
    g.f(P([5.8, 8.6, 7.6, 5.2, 10.4, 6.4, 9.4, 8.4]), C.iron, { ol: true });
    g.p(7, 6, C.iron, 4);
  });
  def('group_stone', function (g) {
    g.f(SEG(4, 2.8, 14.4, 13.6, 1.4), C.wood, {});
    g.f(SEG(1.2, 7.4, 4.4, 2.6, 1.8), C.iron, {});
    g.f(SEG(4.4, 2.6, 9.6, 1.2, 1.8), C.iron, {});
    g.f(E(11.4, 13, 3.6, 2.4), C.slate, { ol: true });
    g.f(P([1, 15, 1.6, 11, 4.4, 8.6, 7.6, 9, 9, 12, 8.4, 15]), C.stone, { sh: 'sph', cx: 4.6, cy: 11.6, rx: 4.4, ry: 3.6, ol: true });
    g.ps(C.stone, 4, [3, 10, 4, 9]); g.ps(C.stone, 1, [5, 12, 6, 13]);
  });
  def('group_metal', function (g) {
    g.f(P([3, 15, 13, 15, 11.4, 11.4, 4.6, 11.4]), C.iron, { b: -0.08 });
    g.f(R(6, 8.4, 4, 3.4), C.iron, { b: -0.12 });
    g.f(P([0.4, 5.6, 3.6, 5, 13.6, 5, 15.4, 6, 13.4, 8.6, 3.6, 8.6]), C.iron, { ol: true });
    g.f(R(5.6, 3, 4.4, 2.2), C.fire, { tone: 3 });
    g.p(6, 3, C.fire, 4).p(9, 4, C.fire, 2);
    g.p(12, 1, C.fire, 4, true).p(13, 3, C.fire, 3, true).p(3, 2, C.fire, 3, true).p(11, 0, C.fire, 3, true);
  });
  def('group_weapon', function (g) {
    g.f(SEG(13.6, 14.2, 4.2, 4.8, 1.4), C.wood, {});
    g.f(P([1, 3.4, 4.2, 0.8, 7, 4.6, 4.6, 7]), C.iron, { ol: true });
    g.p(2, 3, C.iron, 4).p(3, 2, C.iron, 4);
    g.f(P([4.4, 10.6, 12.6, 2.4, 14.6, 1.4, 13.6, 3.4, 5.4, 11.6]), C.iron, { ol: true });
    g.ln(5, 11, 12, 4, C.iron, 4);
    g.f(SEG(2.4, 9.6, 6.4, 13.6, 1.6), C.gold, { ol: true });
    g.f(SEG(1.8, 14.2, 3.8, 12.2, 1.5), C.leather, {});
  });
  def('group_money', function (g) {
    g.f(E(7.6, 10.6, 5.6, 4.6), C.leather, { cy: 9.6 });
    g.f(P([4.8, 6.8, 10.4, 6.8, 11.8, 4.2, 3.4, 4.2]), C.leather, { ol: true });
    g.f(P([3, 4.4, 4.4, 2.2, 6, 3.6, 7.6, 2, 9.2, 3.6, 10.8, 2.2, 12.2, 4.4]), C.leather, { tone: 2 });
    g.f(R(4.4, 6.2, 6.8, 1.3), C.gold, { tone: 2 });
    g.f(E(7.6, 10.8, 1.8, 1.8), C.gold, { ol: true });
    g.p(7, 10, C.gold, 4);
    g.f(E(13, 13.6, 2.4, 1.3), C.gold, { tone: 2, ol: true });
    g.f(E(12.6, 11.4, 2, 1.2), C.gold, { tone: 3, ol: true });
    sparkle(g, 13, 7);
  });
  def('group_residents', function (g) {
    g.f(P([0.6, 15, 1.4, 10.6, 4, 9.4, 7.6, 9.4, 9.8, 10.6, 10.4, 15]), C.blue, {});
    g.f(E(5.6, 6, 2.6, 2.8), C.skin, {});
    g.f(AND(E(5.6, 5.4, 2.9, 2.6), HP(function (x, y) { return y < 5.2; })), C.hairBrown, {});
    g.p(5, 6, '#2a1c14').p(7, 6, '#2a1c14');
    g.f(P([5.4, 16, 6, 12.2, 8.6, 11, 13, 11, 15.2, 12.2, 15.8, 16]), C.red, { ol: true });
    g.f(E(10.8, 7.4, 2.8, 3), C.skinT, { ol: true });
    g.f(AND(E(10.8, 6.6, 3.1, 2.8), HP(function (x, y) { return y < 6.4; })), C.hairBlond, {});
    g.p(10, 8, '#2a1c14').p(12, 8, '#2a1c14');
  });
  def('group_storage', function (g) {
    g.f(R(9.6, 5.6, 5.6, 8.8), C.wood, { sh: 'cylV', cx: 12.4, rx: 2.8 });
    g.f(E(12.4, 5.6, 2.8, 1.1), C.grain, { tone: 2 });
    for (var x = 10; x < 15; x++) { g.tone(x, 7, 0); g.tone(x, 12, 0); }
    crate(g, 0.6, 6.6, 9, 8.4, 1.8);
  });

  /* ===== hubs (dock) ===== */
  def('win_build', function (g) {
    g.f(R(1.6, 7.6, 9.2, 7.4), C.plaster, { g: 0.6 });
    g.ps(C.wood, 1, [2, 8, 2, 9, 2, 10, 2, 11, 2, 12, 2, 13, 2, 14, 10, 8, 10, 9, 10, 10, 10, 11, 10, 12, 10, 13, 10, 14]);
    for (var x = 2; x <= 10; x++) g.p(x, 10, C.wood, 1);
    g.f(R(5, 11, 2.2, 4), C.wood, { tone: 0 });
    g.p(6, 13, C.gold, 3);
    g.f(R(7.8, 11.4, 1.6, 1.6), C.glass, { tone: 2 }); g.f(R(3.2, 11.4, 1.6, 1.6), C.glass, { tone: 2 });
    g.f(R(8.4, 2.4, 1.8, 4), C.stone, {});
    g.f(P([0, 8.2, 6.2, 2, 12.4, 8.2]), C.roof, { ol: true });
    for (var y = 4; y < 8; y += 2) for (var xx = 0; xx < 13; xx += 2) g.tone(xx + (y >> 1 & 1), y, 1);
    g.f(SEG(9.4, 15, 13.2, 9.4, 1.5), C.wood, { ol: true });
    g.f(SEG(11.4, 7.6, 15.4, 10.6, 2.6), C.iron, { ol: true });
    g.p(12, 8, C.iron, 4).p(13, 9, C.iron, 4);
  });
  def('win_residents', function (g) {
    g.f(P([-0.4, 15, 0.4, 11, 2.4, 10, 5.6, 10, 7, 11, 7.4, 15]), C.green, { b: -0.08 });
    g.f(E(3.6, 7, 2.2, 2.4), C.skinT, { b: -0.05 });
    g.f(AND(E(3.6, 6.3, 2.5, 2.2), HP(function (x, y) { return y < 6.4; })), C.hairBlond, {});
    g.f(P([8.6, 15, 9, 11, 11, 10, 14.2, 10, 15.6, 11, 16.4, 15]), C.blue, { b: -0.08 });
    g.f(E(12.4, 7, 2.2, 2.4), C.skin, { b: -0.05 });
    g.f(AND(E(12.4, 6.3, 2.5, 2.2), HP(function (x, y) { return y < 6.4; })), C.hairBlack, {});
    g.f(P([3.4, 16, 4, 12, 6.4, 10.8, 9.6, 10.8, 12, 12, 12.6, 16]), C.red, { ol: true });
    g.f(E(8, 7.6, 2.6, 2.9), C.skin, { ol: true });
    g.f(AND(E(8, 6.8, 2.9, 2.6), HP(function (x, y) { return y < 6.9; })), C.hairBrown, {});
    g.p(7, 8, '#2a1c14').p(9, 8, '#2a1c14').p(3, 7, '#2a1c14').p(13, 7, '#2a1c14');
    g.ps(C.gold, 3, [8, 12]);
  });
  def('win_stocks', function (g) {
    crate(g, 0.6, 7.4, 9.6, 7.6, 1.8);
    g.f(E(5.4, 4.6, 2.8, 2.6), C.sack, { ol: true });
    g.f(P([3.8, 2.8, 5.4, 0.6, 7, 2.8]), C.sack, { tone: 3 });
    g.p(5, 2, C.leather, 2).p(6, 2, C.leather, 1);
    g.f(R(11.6, 9.8, 4, 4.8), C.gold, { sh: 'cylV', cx: 13.6, rx: 2 });
    for (var x = 12; x < 16; x++) { g.tone(x, 11, 1); g.tone(x, 13, 1); }
    g.f(E(13.6, 9.8, 2, 1), C.gold, { tone: 3 });
    sparkle(g, 14, 6);
  });
  def('win_map', function (g) {
    g.f(P([2, 3.2, 14, 2.4, 14, 13.4, 2, 14]), C.linen, { tone: 3 });
    g.each(P([2, 3.2, 14, 2.4, 14, 13.4, 2, 14]), function (x, y) { if ((x * 7 + y * 3) % 11 === 0) g.tone(x, y, 3); });
    g.f(E(6.2, 7, 2.8, 2), C.leaf, { tone: 1 }); g.f(E(10.8, 10.6, 2.2, 1.6), C.leaf, { tone: 1 });
    g.f(E(10.6, 5, 2, 1.4), C.glass, { tone: 2 });
    g.ps('#8a2a1a', null, []);
    [[4, 12], [5, 11], [6, 11], [8, 10], [9, 9], [10, 8]].forEach(function (q) { g.p(q[0], q[1], C.red, 2); });
    g.ln(11, 4, 11, 8, C.bark, 1);
    g.ps(C.red, 3, [12, 4, 13, 4, 12, 5]); g.p(13, 5, C.red, 1);
    g.f(R(0.6, 2.6, 2.2, 12), C.linen, { sh: 'cylV', cx: 1.7, rx: 1.1, ol: true });
    g.f(R(13.2, 1.8, 2.2, 12.2), C.linen, { sh: 'cylV', cx: 14.3, rx: 1.1, ol: true });
  });
  def('win_hero', function (g) {
    g.f(P([1.6, 11.4, 1.6, 4.4, 4.8, 8, 8, 2.6, 11.2, 8, 14.4, 4.4, 14.4, 11.4]), C.gold, { b: 0.02 });
    g.f(R(1.6, 10.2, 12.8, 3.6), C.gold, { ol: true, g: 0.4 });
    g.f(E(8, 12, 1.3, 1.2), C.red, { ol: true });
    g.f(E(4.4, 12, 1, 1), C.blue, { ol: true });
    g.f(E(11.6, 12, 1, 1), C.blue, { ol: true });
    g.f(E(1.6, 3.6, 1, 1), C.white, {}); g.f(E(8, 1.8, 1, 1), C.white, {}); g.f(E(14.4, 3.6, 1, 1), C.white, {});
    g.ps(C.gold, 4, [3, 7, 7, 5, 2, 11]);
    g.f(R(1, 13.8, 14, 1.4), C.wine, { tone: 1 });
  });
  def('win_trade', function (g) {
    g.f(P([4.6, 15, 11.4, 15, 9.8, 13.2, 6.2, 13.2]), C.wood, {});
    g.f(R(7.2, 2.6, 1.6, 11), C.wood, { sh: 'cylV', cx: 8, rx: 0.8 });
    g.f(R(1.4, 3.6, 13.2, 1.4), C.gold, { tone: 2, ol: true });
    g.f(E(8, 2.4, 1.3, 1.3), C.gold, {});
    g.ln(2, 5, 1, 9, C.iron, 3, true); g.ln(2, 5, 4, 9, C.iron, 3, true);
    g.ln(13, 5, 12, 10, C.iron, 3, true); g.ln(13, 5, 15, 10, C.iron, 3, true);
    g.f(P([-0.4, 9.2, 5.2, 9.2, 4, 11.2, 0.8, 11.2]), C.gold, { ol: true });
    g.f(P([10.8, 10.2, 16.4, 10.2, 15.2, 12.2, 12, 12.2]), C.gold, { ol: true });
    g.ps(C.gold, 4, [1, 8, 2, 8, 13, 9]);
  });
  def('win_chronicle', function (g) {
    g.f(P([3, 2.4, 14, 1.6, 14.4, 13, 3.4, 14]), C.linen, { tone: 2 });
    g.f(P([1.6, 2.8, 12.6, 2, 13, 13.4, 2, 14.4]), C.wine, { ol: true });
    g.f(R(1.6, 2.6, 1.8, 12), C.wine, { tone: 0 });
    g.f(P([6, 6.4, 7.8, 4.6, 9.6, 6.4, 7.8, 8.2]), C.gold, { ol: true });
    g.ln(5, 10, 11, 10, C.gold, 2); g.ln(6, 11, 10, 11, C.gold, 1);
    g.f(P([10, 13.4, 11.4, 13.4, 11.4, 16, 10.7, 15.2, 10, 16]), C.gold, { tone: 2 });
  });

  /* ===== states ===== */
  function smallHouse(g) {
    g.f(R(2.4, 8, 11.2, 7), C.plaster, { g: 0.5 });
    g.ps(C.wood, 1, [3, 8, 3, 9, 3, 10, 3, 11, 3, 12, 3, 13, 3, 14, 12, 8, 12, 9, 12, 10, 12, 11, 12, 12, 12, 13, 12, 14]);
    for (var x = 3; x <= 12; x++) g.p(x, 10, C.wood, 1);
    g.ln(4, 11, 6, 14, C.wood, 1);
    g.f(R(7, 10.6, 2.4, 4.4), C.wood, { tone: 0 });
    g.p(9, 13, C.gold, 3);
    g.f(R(10, 11.2, 1.6, 1.6), C.fire, { tone: 3 });
    g.f(R(10.4, 2.8, 2, 4), C.stone, {});
    g.p(11, 1, '#c8ccd4', true).p(12, 0, '#a8acb4', true);
    g.f(P([0.4, 8.6, 8, 1.6, 15.6, 8.6]), C.roof, { ol: true });
    for (var y = 4; y < 9; y += 2) for (var xx = 1; xx < 16; xx += 2) g.tone(xx + (y >> 1 & 1), y, 1);
  }
  def('state_home', smallHouse);
  def('cat_housing', smallHouse);
  def('state_clock', function (g) {
    g.f(P([4.4, 2.8, 11.6, 2.8, 8.4, 7.8, 8.4, 8.2, 11.6, 13.2, 4.4, 13.2, 7.6, 8.2, 7.6, 7.8]), C.glass, { tone: 2, dz: 0 });
    g.f(P([5.8, 4.8, 10.2, 4.8, 8, 7.6]), C.sand, { tone: 2 });
    g.f(P([5, 13.2, 11, 13.2, 8, 10.4]), C.sand, { tone: 2 });
    g.p(8, 8, C.sand, 3).p(8, 9, C.sand, 3);
    g.ps(C.glass, 4, [5, 3, 6, 4, 5, 12]);
    g.f(R(2.6, 1.2, 10.8, 1.8), C.wood, { ol: true });
    g.f(R(2.6, 13, 10.8, 1.8), C.wood, { ol: true });
    g.f(R(3, 2.8, 1.2, 10.2), C.wood, { tone: 2 }); g.f(R(11.8, 2.8, 1.2, 10.2), C.wood, { tone: 0 });
  });
  def('state_alert', function (g) {
    g.f(P([8, 0.6, 15.6, 14.8, 0.4, 14.8]), C.amber, { b: 0.04 });
    g.f(R(7, 4.6, 2, 5.6), C.amber, { tone: 0 }); g.f(R(7, 11.4, 2, 1.8), C.amber, { tone: 0 });
  });
  def('state_check', function (g) {
    g.f(E(8, 8, 7, 7), C.green, {});
    var pts = [[4, 8], [5, 9], [6, 10], [7, 11], [8, 10], [9, 9], [10, 8], [11, 7], [12, 6]];
    pts.forEach(function (q) { g.p(q[0], q[1], '#f4ffe8'); g.p(q[0], q[1] - 1, '#ffffff'); });
  });
  def('state_health', function (g) {
    g.f(OR(OR(E(5.2, 5.8, 3.6, 3.4), E(10.8, 5.8, 3.6, 3.4)), P([1.6, 7, 14.4, 7, 8, 14.6])), C.red, { sh: 'sph', cx: 7.4, cy: 7.4, rx: 7, ry: 7 });
    g.ps('#ffd6cc', null, []); g.p(4, 4, '#ffe2da').p(3, 5, '#ffb8a8').p(5, 4, '#ffb8a8');
  });
  def('state_shield', function (g) {
    g.f(P([1.4, 1.4, 14.6, 1.4, 14.6, 8, 8, 15.4, 1.4, 8]), C.gold, {});
    g.f(P([2.8, 2.8, 13.2, 2.8, 13.2, 7.8, 8, 13.6, 2.8, 7.8]), C.blue, { ol: true });
    g.f(P([8, 2.8, 13.2, 2.8, 13.2, 7.8, 8, 13.6]), C.blue, { tone: 0 });
    g.ps(C.gold, 3, [7, 5, 8, 5, 6, 6, 9, 6, 7, 7, 8, 7, 7, 8, 8, 8, 7, 9, 8, 9]);
    g.ps(C.blue, 4, [3, 3, 4, 3, 3, 4]);
  });
  def('state_sword', function (g) {
    g.f(P([6.8, 10, 6.8, 2.6, 8, 0.6, 9.2, 2.6, 9.2, 10]), C.iron, {});
    g.ln(8, 2, 8, 9, C.iron, 4);
    g.f(R(3.6, 9.8, 8.8, 1.8), C.gold, { ol: true });
    g.f(R(7, 11.6, 2, 2.6), C.leather, {});
    g.f(E(8, 14.6, 1.4, 1.2), C.gold, {});
  });
  def('state_lock', function (g) {
    g.f(CUT(E(8, 6.2, 4.4, 4.8), E(8, 6.2, 2.4, 2.9)), C.iron, {});
    g.f(R(2.6, 7, 10.8, 8), C.gold, { ol: true });
    g.f(E(8, 10, 1.1, 1.1), C.gold, { tone: 0 }); g.f(R(7.4, 10.4, 1.2, 2.6), C.gold, { tone: 0 });
    g.ps(C.gold, 4, [3, 8, 4, 8]);
  });
  def('state_worker', function (g) {
    g.f(SEG(3, 14, 10.6, 6.4, 1.8), C.wood, {});
    g.f(SEG(7.4, 2.4, 13.6, 8.6, 3.2), C.iron, { ol: true });
    g.p(8, 3, C.iron, 4).p(9, 3, C.iron, 4);
  });
  def('state_enter', function (g) {
    g.f(OR(R(5, 4.4, 10, 11), E(10, 4.6, 5, 3.6)), C.stone, {});
    g.f(OR(R(6.6, 5, 6.8, 10), E(10, 5.2, 3.4, 2.6)), C.wood, { ol: true, b: -0.1 });
    g.p(12, 10, C.gold, 3);
    g.f(P([0.4, 8, 3.6, 8, 3.6, 5.6, 7.4, 9.4, 3.6, 13.2, 3.6, 10.8, 0.4, 10.8]), C.green, { ol: true });
  });
  def('state_rise', function (g) {
    g.f(P([8, 0.8, 14.6, 7.6, 10.6, 7.6, 10.6, 15, 5.4, 15, 5.4, 7.6, 1.4, 7.6]), C.green, {});
  });
  def('state_pause', function (g) {
    g.f(R(3, 2, 3.6, 12), C.white, {}); g.f(R(9.4, 2, 3.6, 12), C.white, {});
  });

  /* ===== orders ===== */
  def('order_hold', function (g) {
    g.f(R(11.2, 2.6, 1.4, 13), C.wood, {});
    g.f(P([11.9, 0, 13.8, 3, 10, 3]), C.iron, {});
    g.f(P([1.4, 3.4, 11, 3.4, 11, 8.6, 6.2, 14.6, 1.4, 8.6]), C.gold, { ol: true });
    g.f(P([2.6, 4.6, 9.8, 4.6, 9.8, 8.4, 6.2, 12.8, 2.6, 8.4]), C.red, { ol: true });
    g.ps(C.gold, 3, [6, 6, 5, 7, 6, 7, 7, 7, 6, 8, 6, 9]);
  });
  def('order_attack', function (g) {
    g.f(P([5.2, 9.8, 13, 2, 14.6, 1.4, 14, 3, 6.2, 10.8]), C.iron, {});
    g.ln(6, 10, 13, 3, C.iron, 4);
    g.f(SEG(2.6, 9, 6.8, 13.2, 1.7), C.gold, { ol: true });
    g.f(SEG(2.2, 13.8, 4.6, 11.4, 1.6), C.leather, {});
    g.f(E(1.9, 14.1, 1.4, 1.4), C.gold, {});
    var arc = AND(CUT(E(5, 4, 5.6, 5.6), E(5, 4, 4.4, 4.4)), HP(function (x, y) { return x > 4 && y > 1; }));
    g.f(arc, C.red, { tone: 2, nool: true });
  });
  def('order_march', function (g) {
    g.f(P([4.2, 1.6, 9.4, 1.6, 9.6, 9.4, 13.8, 10.4, 14.8, 13.4, 14.8, 14.6, 4, 14.6]), C.leather, {});
    g.f(R(4, 13.4, 10.8, 1.6), C.bark, { tone: 0 });
    g.f(R(3.8, 1.2, 6, 1.8), C.leather, { tone: 3 });
    g.ps(C.leather, 1, [7, 5, 7, 7, 8, 9]); g.ps(C.gold, 3, [5, 5, 5, 7, 5, 9]);
    g.ln(0, 6, 2, 6, C.white, 2, true); g.ln(0, 9, 2, 9, C.white, 3, true); g.ln(1, 12, 2, 12, C.white, 2, true);
  });
  def('order_wall', function (g) {
    g.f(OR(OR(OR(R(1, 8.4, 14, 6.6), R(1, 5.6, 3.4, 3)), R(6.3, 5.6, 3.4, 3)), R(11.6, 5.6, 3.4, 3)), C.stone, {});
    [9, 12].forEach(function (y) { for (var x = 1; x < 15; x++) g.tone(x, y, 1); });
    [[4, 10], [9, 10], [6, 13], [12, 13], [2, 7], [13, 7]].forEach(function (q) { g.tone(q[0], q[1], 1); });
    g.f(P([8, 0.2, 11.4, 3.6, 9.2, 3.6, 9.2, 6.6, 6.8, 6.6, 6.8, 3.6, 4.6, 3.6]), C.gold, { ol: true });
  });
  def('order_shelter', function (g) {
    g.f(R(4, 5.4, 8, 10), C.stone, { g: 0.6 });
    g.f(OR(OR(R(3, 3.4, 2.6, 2.6), R(6.7, 3.4, 2.6, 2.6)), R(10.4, 3.4, 2.6, 2.6)), C.stone, { ol: true });
    g.f(R(3, 5.4, 10, 1.4), C.stone, { tone: 2, ol: true });
    g.f(OR(R(6.8, 11, 2.4, 4.4), E(8, 11, 1.2, 1.2)), C.wood, { tone: 0 });
    g.p(8, 8, '#0c0d10').p(8, 9, '#0c0d10');
    [[5, 9], [10, 10], [5, 13], [10, 13]].forEach(function (q) { g.tone(q[0], q[1], 1); });
    g.ln(8, 0, 8, 3, C.bark, 1); g.ps(C.red, 3, [9, 0, 10, 1, 9, 1]);
  });
  ALIAS.order_tower = 'order_shelter';
  def('order_follow', function (g) {
    g.f(R(3.4, 1.4, 1.4, 14), C.wood, {});
    g.f(E(4.1, 1.2, 1.1, 1.1), C.gold, {});
    g.f(P([4.8, 2.4, 14.6, 2.4, 12, 5.8, 14.6, 9.4, 4.8, 9.4]), C.red, { ol: true });
    g.ps(C.gold, 3, [7, 5, 8, 4, 9, 5, 10, 4, 7, 6, 8, 6, 9, 6, 10, 6]);
    g.f(P([8, 12, 12, 12, 12, 10.4, 15.4, 13, 12, 15.6, 12, 14, 8, 14]), C.gold, { ol: true });
  });
  def('order_retreat', function (g) {
    var arc = AND(CUT(E(9, 9, 6, 6), E(9, 9, 3.6, 3.6)), HP(function (x, y) { return y < 9.6 || x > 9; }));
    g.f(arc, C.amber, {});
    g.f(P([0.4, 9, 6.6, 9, 3.5, 13.8]), C.amber, { ol: true });
  });
  def('order_release', function (g) {
    g.f(E(8, 8, 2.2, 2.2), C.linen, {});
    var arr = function (pts) { g.f(P(pts), C.green, { ol: true }); };
    arr([1, 1, 6, 1, 4.4, 2.6, 6.6, 4.8, 4.8, 6.6, 2.6, 4.4, 1, 6]);
    arr([15, 1, 15, 6, 13.4, 4.4, 11.2, 6.6, 9.4, 4.8, 11.6, 2.6, 10, 1]);
    arr([1, 15, 1, 10, 2.6, 11.6, 4.8, 9.4, 6.6, 11.2, 4.4, 13.4, 6, 15]);
    arr([15, 15, 10, 15, 11.6, 13.4, 9.4, 11.2, 11.2, 9.4, 13.4, 11.6, 15, 10]);
  });
  def('order_rally', function (g) {
    g.f(P([0.6, 4.6, 3.6, 3.6, 8.6, 5.4, 12.6, 8.4, 15, 11.8, 14, 13.2, 11, 10.6, 7.2, 9.2, 3.4, 9.6, 0.6, 9.2]), C.linen, { cy: 6 });
    g.f(E(1.4, 6.9, 1.2, 2.4), C.bark, { tone: 0 });
    g.ln(6, 5, 5, 9, C.gold, 2); g.ln(10, 7, 9, 10, C.gold, 2);
    g.ln(11, 12, 8, 15, C.leather, 2);
    g.p(13, 2, C.gold, 3, true).p(14, 4, C.gold, 3, true).p(11, 2, C.gold, 2, true);
  });
  def('order_alarm', function (g) {
    g.f(P([4, 12.4, 4.6, 5.6, 8, 2.4, 11.4, 5.6, 12, 12.4, 13.8, 13.8, 2.2, 13.8]), C.gold, {});
    g.f(E(8, 14.6, 1.4, 1.1), C.iron, {});
    g.f(R(7.4, 0.8, 1.2, 1.8), C.iron, {});
    g.ps(C.gold, 4, [6, 5, 5, 7]);
    g.ln(0, 5, 1, 4, C.amber, 3, true); g.ln(0, 9, 1, 9, C.amber, 3, true); g.ln(15, 5, 14, 4, C.amber, 3, true); g.ln(15, 9, 14, 9, C.amber, 3, true);
  });

  /* ===== build categories ===== */
  def('cat_food', function (g) {
    [[10.6, 3.8], [12.6, 3.2], [14.4, 4.4]].forEach(function (h) { g.ln(Math.round(h[0]), Math.round(h[1]) + 2, 12, 11, C.straw, 1); });
    [[10.6, 3.8], [12.6, 3.2], [14.4, 4.4]].forEach(function (h) { g.f(E(h[0], h[1], 1.2, 2.3), C.wheat, {}); });
    g.f(E(7, 10.8, 6.4, 3.6), C.bread, { ol: true, cy: 10 });
    [[4, 11], [7, 10], [10, 10]].forEach(function (q) { g.p(q[0], q[1], '#f6dcaa').p(q[0] + 1, q[1] - 1, '#fbe8c0'); });
  });
  def('cat_crafts', function (g) {
    g.f(P([3, 15, 13, 15, 11.4, 12.2, 4.6, 12.2]), C.iron, { b: -0.1 });
    g.f(R(6, 10, 4, 2.4), C.iron, { b: -0.14 });
    g.f(P([0.6, 7.6, 3.6, 7, 13.6, 7, 15.4, 8, 13.4, 10.2, 3.6, 10.2]), C.iron, { ol: true });
    g.f(SEG(4.4, 6.8, 10.6, 0.8, 1.4), C.wood, {});
    g.f(SEG(9, 0.2, 13.6, 4, 2.6), C.iron, { ol: true });
    g.p(4, 5, C.fire, 4, true).p(2, 4, C.fire, 3, true).p(5, 3, C.fire, 3, true);
  });
  def('cat_mining', function (g) {
    g.f(SEG(3.4, 3, 13.8, 13.4, 1.4), C.wood, {});
    g.f(SEG(0.8, 7.4, 3.8, 2.4, 1.8), C.iron, {});
    g.f(SEG(3.8, 2.4, 9.2, 0.8, 1.8), C.iron, {});
    g.f(P([1, 15, 1.4, 11, 4.6, 8.6, 9, 9, 11, 12.4, 10, 15]), C.slate, { sh: 'sph', cx: 5.4, cy: 11.4, rx: 5, ry: 4, ol: true });
    g.ps(C.copper, 3, [4, 11, 5, 11, 7, 12, 6, 13]); g.ps(C.copper, 4, [4, 10, 7, 11]);
  });
  def('cat_military', function (g) {
    g.f(SEG(1.4, 1.4, 14.6, 14.6, 1.6), C.iron, { b: 0.06 });
    g.f(SEG(14.6, 1.4, 1.4, 14.6, 1.6), C.iron, { b: 0.06 });
    g.f(P([3.4, 3.6, 12.6, 3.6, 12.6, 8.6, 8, 14.4, 3.4, 8.6]), C.gold, { ol: true });
    g.f(P([4.6, 4.8, 11.4, 4.8, 11.4, 8.4, 8, 12.6, 4.6, 8.4]), C.red, { ol: true });
    g.ps(C.gold, 3, [7, 6, 8, 6, 7, 7, 8, 7, 7, 8, 8, 8, 7, 9, 8, 9, 6, 7, 9, 7]);
  });
  def('cat_defense', function (g) {
    g.f(OR(R(0.6, 6.4, 14.8, 8.6), OR(OR(R(0.6, 3.6, 3, 3), R(6.5, 3.6, 3, 3)), R(12.4, 3.6, 3, 3))), C.stone, { g: 0.5 });
    [9, 12].forEach(function (y) { for (var x = 1; x < 15; x++) g.tone(x, y, 1); });
    [[3, 10], [11, 10], [2, 13], [13, 13], [6, 7], [10, 7]].forEach(function (q) { g.tone(q[0], q[1], 1); });
    g.f(OR(R(5.4, 9.6, 5.2, 5.4), E(8, 9.8, 2.6, 2.4)), C.wood, { ol: true, b: -0.1 });
    g.ln(5, 12, 10, 12, C.iron, 2); g.ln(8, 8, 8, 14, C.iron, 1);
  });
  def('cat_other', function (g) {
    g.f(R(2.6, 9, 10.8, 6), C.stone, { sh: 'cylV', cx: 8, rx: 5.4 });
    [[4, 11], [8, 12], [11, 11], [5, 14], [10, 14]].forEach(function (q) { g.tone(q[0], q[1], 1); });
    g.f(E(8, 9, 5.4, 1.8), C.stone, { tone: 3, ol: true });
    g.f(E(8, 9.2, 3.8, 1), C.glass, { tone: 1 });
    g.f(R(2.4, 3, 1.4, 6.6), C.wood, {}); g.f(R(12.2, 3, 1.4, 6.6), C.wood, { b: -0.1 });
    g.f(P([0.6, 4, 8, 0.4, 15.4, 4, 13.6, 4.6, 2.4, 4.6]), C.roof, { ol: true });
    g.ln(8, 4, 8, 5, C.iron, 3, true);
    g.f(R(7, 5.4, 2, 1.6), C.wood, { tone: 2 });
  });

  def('ui_gear', function (g) {
    for (var k = 0; k < 8; k++) {
      var a = k * Math.PI / 4 + Math.PI / 8, c = Math.cos(a), s = Math.sin(a);
      g.f(SEG(8 + 3.6 * c, 8 + 3.6 * s, 8 + 7.3 * c, 8 + 7.3 * s, 2.8), C.iron, { b: -0.04 });
    }
    g.f(CUT(E(8, 8, 5.4, 5.4), E(8, 8, 2, 2)), C.iron, { ol: true });
    g.f(CUT(E(8, 8, 3.4, 3.4), E(8, 8, 2, 2)), C.gold, { tone: 2, ol: true });
  });

  /* ===== jobs ===== */
  def('job_farm', function (g) {
    g.f(P([0.6, 12, 15.4, 12, 15.4, 15, 0.6, 15]), C.bark, { tone: 1 });
    for (var x = 1; x < 15; x += 3) g.p(x, 12, C.bark, 3);
    [[3, 11], [8, 10], [13, 11]].forEach(function (s) {
      g.ln(s[0], s[1] + 1, s[0], s[1] - 2, C.leaf, 2);
      g.p(s[0] - 1, s[1] - 2, C.leaf, 3).p(s[0] + 1, s[1] - 3, C.leaf, 3).p(s[0] + 1, s[1] - 1, C.leaf, 2);
    });
    g.f(SEG(4, 9, 12, 1, 1.3), C.wood, {});
    g.f(P([1.6, 7, 4.6, 7.6, 3.8, 10.4, 1, 9.4]), C.iron, { ol: true });
  });
  def('job_quarry', function (g) {
    cube(g, 6, 7.2, 5, 3.4, C.sand, { top: 3, left: 2, right: 1 });
    g.f(SEG(6.6, 2.4, 15, 10.4, 1.3), C.wood, {});
    g.f(SEG(9.6, 0.6, 15, 3.2, 1.6), C.iron, {});
    g.f(SEG(9.6, 0.6, 7.6, 5, 1.6), C.iron, {});
  });
  def('job_chop', function (g) {
    g.f(R(1, 9.4, 14, 5.2), C.bark, { sh: 'cylH', cy: 12, ry: 2.6 });
    logEnd(g, 1.6, 12, 1.4, 2.4);
    g.f(SEG(7.4, 9, 13.4, 1.4, 1.5), C.wood, {});
    g.f(P([4.6, 10.6, 5.6, 6.6, 9, 7.8, 8.4, 10.6]), C.iron, { ol: true });
    g.p(6, 7, C.iron, 4);
  });
  def('job_train', function (g) {
    g.f(R(7.2, 6, 1.6, 9.6), C.wood, {});
    g.f(R(2, 7.2, 12, 1.6), C.wood, { b: -0.06 });
    g.f(E(8, 9.4, 3.6, 3.6), C.straw, { ol: true });
    g.f(E(8, 9.4, 2.2, 2.2), C.red, { tone: 2 }); g.f(E(8, 9.4, 1, 1), C.white, { tone: 3 });
    g.f(E(8, 3.6, 2.4, 2.6), C.straw, { ol: true });
    g.ps(C.straw, 1, [7, 3, 9, 3]);
  });
  def('job_forage', function (g) {
    [[5, 6], [8, 5], [11, 6], [6.5, 4], [9.5, 3.6]].forEach(function (b) { g.f(E(b[0], b[1], 1.5, 1.5), C.berry, { ol: true }); g.p(Math.floor(b[0] - 0.5), Math.floor(b[1] - 0.5), '#ffd0d4'); });
    g.f(E(12.6, 3, 1.8, 1), C.leaf, {});
    g.f(P([1.6, 7.6, 14.4, 7.6, 12.8, 15, 3.2, 15]), C.straw, { ol: true });
    g.each(P([1.6, 7.6, 14.4, 7.6, 12.8, 15, 3.2, 15]), function (x, y) { if (y > 8 && ((x + (y >> 1)) % 3 === 0)) g.tone(x, y, 1); });
    g.f(R(1, 7, 14, 1.8), C.straw, { tone: 3, ol: true });
  });

  /* ===== map layers ===== */
  def('layer_settlement', function (g) {
    g.f(R(8.6, 6.4, 6, 5), C.plaster, { b: -0.1 });
    g.f(P([7.6, 7, 11.6, 2.4, 15.6, 7]), C.slate, { ol: true });
    g.f(R(1.4, 9, 7.6, 6), C.plaster, {});
    g.f(P([0.4, 9.6, 5.2, 4.6, 10, 9.6]), C.roof, { ol: true });
    g.f(R(4, 11.4, 2, 3.6), C.wood, { tone: 0 }); g.f(R(11, 8.4, 1.6, 1.6), C.fire, { tone: 3 });
    g.ln(1, 12, 1, 14, C.wood, 1);
  });
  def('layer_camp', function (g) {
    g.f(P([1, 15, 7.6, 3, 14.6, 15]), C.leather, { ol: true });
    g.f(P([5.4, 15, 7.6, 9, 9.8, 15]), C.bark, { tone: 0 });
    g.ln(7, 3, 5, 0, C.bark, 2); g.ln(8, 3, 10, 0, C.bark, 2);
    g.ps(C.leather, 4, [5, 8, 4, 10]);
    g.f(R(12.8, 4, 1.2, 11), C.bark, {});
    g.f(E(13.4, 4, 1.8, 1.6), C.white, {});
    g.p(13, 4, '#1a1a1e').p(14, 4, '#1a1a1e');
    g.ps(C.orc, 3, [3, 12, 4, 13, 11, 13]);
  });
  def('layer_raid', function (g) {
    g.f(SEG(3, 15, 9.8, 6.4, 1.6), C.wood, {});
    g.f(OR(E(11.4, 5, 3.4, 4.4), P([8, 6, 12, 0, 15, 6])), C.fire, { ol: true });
    g.f(E(11.4, 6, 1.6, 2.2), C.fire, { tone: 3 });
    g.f(R(8.6, 7.6, 3, 1.6), C.iron, { tone: 1 });
    g.p(5, 3, C.fire, 3, true).p(15, 9, C.fire, 2, true).p(7, 1, C.fire, 2, true);
  });
  def('layer_chest', function (g) {
    g.f(R(1.6, 7.6, 12.8, 7), C.wood, {});
    g.f(AND(E(8, 7.8, 6.4, 4.6), HP(function (x, y) { return y < 7.8; })), C.wood, { ol: true, b: 0.08 });
    g.f(R(3.4, 3.2, 1.6, 11.4), C.gold, { tone: 2, ol: true }); g.f(R(11, 3.2, 1.6, 11.4), C.gold, { tone: 1, ol: true });
    g.f(R(1.6, 7, 12.8, 1.4), C.gold, { tone: 2, ol: true });
    g.f(R(6.8, 8, 2.4, 2.8), C.gold, { ol: true }); g.p(8, 9, '#1a1006');
    sparkle(g, 14, 2);
  });
  def('layer_ruins', function (g) {
    g.f(R(1.4, 4, 3.6, 11), C.sand, { g: 0.4 });
    g.f(R(11, 7.4, 3.6, 7.6), C.sand, { g: 0.4 });
    g.f(AND(CUT(E(8, 6.6, 6.6, 4.6), E(8, 6.8, 3.4, 2.8)), HP(function (x, y) { return y < 6.8 && x < 9.4; })), C.sand, { ol: true });
    g.f(P([0.4, 15.4, 15.6, 15.4, 14.4, 13.8, 2, 13.8]), C.sand, { tone: 1 });
    g.f(E(8.6, 13, 1.8, 1.2), C.sand, {});
    g.ps(C.leaf, 3, [2, 4, 3, 3, 12, 7, 13, 14]); g.ps(C.leaf, 2, [1, 5, 11, 8]);
    g.ps(C.sand, 1, [3, 8, 2, 11, 12, 11]);
  });
  def('layer_power', function (g) {
    g.f(E(8, 13.6, 6, 2), C.slate, { tone: 1 });
    g.f(P([8, 0.6, 12, 6, 10.4, 14, 5.6, 14, 4, 6]), C.purple, { b: 0.06 });
    g.f(P([8, 0.6, 8, 14, 5.6, 14, 4, 6]), C.purple, { b: 0.18 });
    g.ln(8, 2, 8, 13, C.purple, 4);
    g.p(2, 3, C.purple, 4, true).p(14, 4, C.purple, 4, true).p(13, 10, C.purple, 3, true).p(1, 9, C.purple, 3, true);
  });
  def('layer_view', function (g) {
    g.f(SEG(1.6, 13.4, 11, 4, 3.4), C.leather, { b: 0.04 });
    g.f(SEG(9.2, 5.8, 14, 1, 4.2), C.gold, { ol: true });
    g.f(SEG(5.6, 9.4, 7.4, 7.6, 3.8), C.gold, { tone: 1, ol: true });
    g.f(E(14, 1.4, 1.4, 1.4), C.glass, { tone: 3 });
  });

  /* ===== buildings (icons) ===== */
  def('bld_wall', function (g) { DEF.order_wall.fn(g); });
  def('bld_tower', function (g) { DEF.order_shelter.fn(g); });
  def('bld_well', function (g) { DEF.cat_other.fn(g); });
  def('bld_hall', function (g) {
    g.f(R(1.4, 7, 13.2, 8), C.plaster, { g: 0.5 });
    for (var x = 2; x < 15; x += 3) g.ln(x, 7, x, 14, C.wood, 1);
    g.f(P([0, 7.6, 8, 1.6, 16, 7.6]), C.slate, { ol: true });
    g.f(OR(R(6.6, 10.2, 2.8, 4.8), E(8, 10.4, 1.4, 1.2)), C.wood, { tone: 0 });
    g.f(R(7.4, 3.2, 1.2, 3), C.gold, { tone: 3 });
    g.ln(8, 0, 8, 2, C.bark, 1); g.ps(C.red, 3, [9, 0, 10, 0, 9, 1]);
  });
  def('bld_tavern', function (g) {
    g.f(R(2.6, 4.4, 8.6, 10.6), C.wood, { sh: 'cylV', cx: 6.9, rx: 4.3 });
    [6, 13].forEach(function (y) { for (var x = 3; x < 11; x++) g.tone(x, y, 0); });
    g.f(CUT(E(12, 9.2, 3, 3.4), E(12, 9.2, 1.4, 1.8)), C.wood, { ol: true });
    g.f(OR(E(4.6, 3.6, 2.4, 1.8), OR(E(8, 3, 2.6, 2), E(10.6, 4, 1.8, 1.6))), C.white, {});
    g.ps(C.amber, 3, [4, 9, 5, 10, 8, 8]);
  });
  def('bld_mill', function (g) {
    g.f(P([4.4, 15, 11.6, 15, 10.4, 6, 5.6, 6]), C.plaster, {});
    g.f(P([4.6, 6.4, 8, 2.6, 11.4, 6.4]), C.roof, { ol: true });
    g.f(R(7, 11.4, 2, 3.6), C.wood, { tone: 0 });
    g.f(SEG(1.6, 0.6, 14.4, 12.2, 1.4), C.wood, { ol: true });
    g.f(SEG(14.4, 0.6, 1.6, 12.2, 1.4), C.wood, { ol: true });
    g.f(P([1.6, 0.6, 4.6, 0.6, 5.4, 4, 3, 3.4]), C.linen, { tone: 2 });
    g.f(P([14.4, 0.6, 11.4, 0.6, 10.6, 4, 13, 3.4]), C.linen, { tone: 3 });
    g.f(E(8, 6.4, 1, 1), C.iron, {});
  });
  def('bld_siege', function (g) {
    g.f(R(1, 11, 13, 2.4), C.wood, {});
    g.f(E(3.4, 13.8, 1.8, 1.8), C.bark, {}); g.f(E(11.4, 13.8, 1.8, 1.8), C.bark, {});
    g.f(SEG(4, 11, 13.4, 2.6, 1.6), C.wood, { ol: true });
    g.f(E(13.8, 2.4, 1.8, 1.8), C.stone, {});
    g.f(P([7, 11, 9, 6, 10, 11]), C.wood, { tone: 0 });
  });
  def('bld_lodge', function (g) {
    g.f(R(2, 8.4, 12, 6.6), C.bark, { g: 0.4 });
    for (var y = 10; y < 15; y += 2) for (var x = 2; x < 14; x++) g.tone(x, y, 1);
    g.f(P([0.4, 9, 8, 3.4, 15.6, 9]), C.straw, { ol: true });
    g.f(R(7, 10.6, 2.4, 4.4), C.bark, { tone: 0 });
    g.ln(3, 4, 6, 1, C.wood, 3);
  });

  /* ========================================================== portraits */
  // 24 x 24 bust; o: skin, hair, hs (hair style), beard, hat, hatC, cloth, fem, old, mark
  var EYE = '#24160e', WHITE = '#f6f0e4';
  function person(g, o) {
    var S = C[o.skin || 'skin'], H = C[o.hair || 'hairBrown'];
    var fem = !!o.fem, rx = fem ? 4.9 : 5.3, ry = fem ? 5.8 : 6.1;
    var faceWin = P([7.2, 8.3, 9.2, 7.4, 11, 8, 12, 7.4, 13, 8, 14.8, 7.4, 16.8, 8.3, 17.2, 19, 6.8, 19]);
    // back hair
    if (o.hs === 'long' || o.hs === 'braid' || o.hs === 'kerch') g.f(OR(P([5.6, 8.6, 18.4, 8.6, 19, 18.6, 5, 18.6]), E(12, 9.6, 6.4, 6.6)), H, { b: -0.12 });
    // torso
    clothes(g, o, S);
    // neck
    g.f(R(9.6, 14.4, 4.8, 4.2), S, { tone: 0, dz: 0 });
    g.ps(S, 2, [10, 17, 11, 17]);
    // ears
    g.f(E(6.7, 11.4, 1.3, 1.8), S, {});
    g.f(E(17.3, 11.4, 1.3, 1.8), S, { b: -0.12 });
    // head
    g.f(E(12, 10.6, rx, ry), S, { ol: true, dz: 0.1 });
    // eyes, brows, nose, mouth
    var ey = 11;
    g.p(9, ey, WHITE).p(10, ey, o.eye || EYE).p(13, ey, o.eye || EYE).p(14, ey, WHITE);
    g.p(10, ey - 1, mix(S[1], EYE, 0.4)).p(13, ey - 1, mix(S[1], EYE, 0.4));
    if (fem) { g.p(8, ey - 1, EYE).p(15, ey - 1, EYE); }
    var br = o.hair === 'hairGrey' ? H[2] : H[1];
    if (o.hat !== 'helmet' || true) { g.p(9, ey - 2, br).p(10, ey - 2, br).p(13, ey - 2, br).p(14, ey - 2, br); }
    g.p(11, 13, S[3]).p(12, 13, S[1]).p(12, 12, S[2]);
    var lip = fem ? '#b0463e' : mix(S[1], '#6a2418', 0.45);
    g.p(11, 14, lip).p(12, 14, lip).p(10, 14, S[1]).p(13, 14, S[1]);
    if (fem) g.p(11, 15, mix(S[2], '#c06050', 0.25)).p(12, 15, mix(S[2], '#c06050', 0.25));
    var blush = mix(S[2], '#e0705c', 0.32);
    g.p(8, 13, blush).p(15, 13, blush);
    if (o.old) { g.p(8, 12, S[1]).p(15, 12, S[1]).p(9, 15, S[1]).p(14, 15, S[1]); }
    // beard
    if (o.beard === 'full') {
      g.f(P([6.8, 10.6, 7.4, 14.4, 9.2, 17, 12, 18, 14.8, 17, 16.6, 14.4, 17.2, 10.6, 16.2, 12.8, 14.8, 13.6, 9.2, 13.6, 7.8, 12.8]), H, { ol: 'down' });
      g.p(11, 14, '#3a1c12').p(12, 14, '#3a1c12').p(10, 13, H[2]).p(13, 13, H[2]).p(11, 13, H[3]);
    } else if (o.beard === 'mustache') {
      g.ps(H, 2, [10, 13, 11, 13, 12, 13, 13, 13]); g.ps(H, 1, [9, 14, 14, 14]); g.p(11, 13, H[3]);
    } else if (o.beard === 'goatee') {
      g.ps(H, 2, [10, 13, 11, 13, 12, 13, 13, 13, 11, 15, 12, 15, 11, 16, 12, 16]); g.p(12, 16, H[1]);
    } else if (o.beard === 'stubble') {
      [[8, 14], [9, 15], [10, 16], [13, 16], [14, 15], [15, 14], [11, 16], [12, 16]].forEach(function (q) { g.p(q[0], q[1], mix(S[1], H[1], 0.45)); });
    }
    // hair front
    var hs = o.hs || 'short';
    if (hs !== 'bald' && o.hat !== 'helmet' && o.hat !== 'hood') {
      var cap = CUT(E(12, 9.5, 6, 6.2), faceWin);
      if (hs === 'short' || hs === 'bun') cap = AND(cap, HP(function (x, y) { return y < 12.2; }));
      if (hs === 'curly') cap = OR(cap, OR(E(7.2, 6, 2, 2), OR(E(12, 4, 2.4, 2), E(16.8, 6, 2, 2))));
      g.f(cap, H, { ol: true });
      g.ps(H, 4, [9, 5, 10, 5, 11, 4]);
      if (hs === 'bun') g.f(E(12, 3.2, 2.4, 2), H, { ol: true });
      if (hs === 'braid') { g.f(OR(E(18, 15, 1.4, 1.6), OR(E(18.4, 17.6, 1.3, 1.5), E(18.6, 20, 1.2, 1.4))), H, { ol: true }); g.ps(C.red, 3, [18, 21]); }
    }
    hat(g, o, S, H);
    // marks
    if (o.soot) { g.p(15, 12, C.soot[3]).p(16, 13, C.soot[2]).p(8, 15, C.soot[3]); }
    if (o.scar) { g.p(14, 9, S[1]).p(15, 10, S[1]).p(15, 11, S[0]); }
  }
  function torso(o) { return P([-0.4, 24.4, 0.8, 20.2, 3.8, 18.2, 8.4, 17.2, 15.6, 17.2, 20.2, 18.2, 23.2, 20.2, 24.4, 24.4]); }
  function clothes(g, o, S) {
    var K = C[o.cloth || 'cloth'], t = o.top || 'tunic';
    g.f(torso(o), K, { g: 0.4 });
    if (t === 'apron') {
      g.f(P([7.4, 24.4, 8, 19.2, 16, 19.2, 16.6, 24.4]), C.leather, { ol: true });
      g.ln(8, 19, 9, 17, C.leather, 1); g.ln(16, 19, 15, 17, C.leather, 1);
      g.p(12, 21, C.iron, 3).p(11, 21, C.iron, 2);
    } else if (t === 'shirt') {
      g.ln(8, 18, 8, 23, C.leather, 2); g.ln(16, 18, 16, 23, C.leather, 1);
      g.p(8, 20, C.gold, 3).p(16, 20, C.gold, 2);
    } else if (t === 'miller') {
      g.f(P([7, 24.4, 7.6, 19.6, 16.4, 19.6, 17, 24.4]), C.white, { ol: true });
      g.ps('#ffffff', null, []); g.p(4, 21, '#f4f0e6').p(19, 20, '#f4f0e6').p(10, 22, '#ffffff');
    } else if (t === 'plaid') {
      g.each(torso(o), function (x, y) { if (x % 4 === 1 || y % 4 === 2) g.tone(x, y, 1); if (x % 4 === 1 && y % 4 === 2) g.tone(x, y, 0); });
    } else if (t === 'mail') {
      g.each(torso(o), function (x, y) { if ((x + y) % 2 === 0) g.tone(x, y, 1); });
      g.f(P([8, 24.4, 8.6, 19.4, 15.4, 19.4, 16, 24.4]), C[o.tabard || 'blue'], { ol: true });
      g.ps(C.gold, 3, [11, 21, 12, 21, 12, 22, 11, 22, 11, 20, 12, 23]);
      g.f(E(3.6, 20, 3.2, 2.2), C.iron, { ol: true }); g.f(E(20.4, 20, 3.2, 2.2), C.iron, { ol: true, b: -0.1 });
    } else if (t === 'robe') {
      g.ln(5, 18, 15, 24, C.leather, 2);
      g.f(R(13.6, 21, 3, 2.6), C.leather, { ol: true });
      g.p(3, 18, C.leaf, 3).p(4, 17, C.leaf, 2).p(2, 17, C.leaf, 4);
    } else if (t === 'quiver') {
      g.ln(4, 18, 16, 24, C.leather, 2);
      g.ps(C.white, 3, [19, 15, 20, 14, 21, 15]); g.ps(C.red, 3, [20, 16, 21, 16, 19, 16]);
      g.ln(18, 17, 20, 15, C.wood, 2);
    } else if (t === 'cloak') {
      g.f(OR(P([-0.4, 24.4, 0.8, 19.6, 6, 17, 18, 17, 23.2, 19.6, 24.4, 24.4]), P([0, 0, 0, 0, 0, 0])), C[o.cloak || 'wine'], {});
      g.f(P([9, 17.4, 15, 17.4, 13.6, 24.4, 10.4, 24.4]), K, { ol: true });
      g.f(E(12, 18.4, 1.2, 1), C.gold, {});
    } else if (t === 'hero') {
      g.each(torso(o), function (x, y) { if ((x + y) % 2 === 0) g.tone(x, y, 1); });
      g.f(P([-0.4, 24.4, 0.4, 19.4, 4.6, 17.6, 6.4, 24.4]), C.red, { ol: true });
      g.f(P([24.4, 24.4, 23.6, 19.4, 19.4, 17.6, 17.6, 24.4]), C.red, { ol: true, b: -0.1 });
      g.f(E(6, 18.6, 1.4, 1.2), C.gold, {}); g.f(E(18, 18.6, 1.4, 1.2), C.gold, {});
      g.ln(7, 19, 17, 19, C.gold, 2);
    } else if (t === 'vest') {
      g.f(P([6, 24.4, 7, 18, 9.6, 17.4, 11, 24.4]), C.leather, { ol: true });
      g.f(P([18, 24.4, 17, 18, 14.4, 17.4, 13, 24.4]), C.leather, { ol: true, b: -0.08 });
    } else if (t === 'patched') {
      g.f(R(16, 20, 3, 3), C.linen, { tone: 1, ol: true }); g.ps(C.linen, 0, [16, 20, 18, 22]);
      g.f(R(4, 21, 2.6, 2.4), C.green, { tone: 0, ol: true });
    }
    // collar opening
    if (t !== 'mail' && t !== 'hero') g.f(P([9.6, 17.2, 14.4, 17.2, 12, 20]), S, { tone: 0 });
  }
  function hat(g, o, S, H) {
    var t = o.hat;
    if (!t) return;
    var K = C[o.hatC || 'red'];
    if (t === 'straw') {
      g.f(OR(E(12, 4.6, 4.8, 3.2), R(7.2, 4.4, 9.6, 2.8)), C.straw, { ol: true });
      g.f(R(7.2, 5.6, 9.6, 1.4), C[o.hatC || 'red'], { tone: 1 });
      g.f(E(12, 7.6, 9.6, 1.9), C.straw, { ol: true });
      g.each(E(12, 4.6, 4.8, 3.2), function (x, y) { if ((x + y) % 3 === 0) g.tone(x, y, 1); });
    } else if (t === 'bandana') {
      g.f(AND(OR(R(6, 5.8, 12, 3.2), E(12, 6.2, 5.8, 2.6)), E(12, 9.4, 6.4, 6.6)), K, { ol: true });
      g.f(E(18.4, 8.4, 1.3, 1.1), K, { ol: true });
      g.p(19, 10, K[2]).p(20, 11, K[1]).p(18, 10, K[1]);
      g.ps(K, 4, [9, 6, 10, 6]);
    } else if (t === 'helmet') {
      g.f(AND(E(12, 9, 6.4, 6.2), HP(function (x, y) { return y < 9.2; })), C.iron, { ol: true });
      g.f(R(5.6, 8, 12.8, 1.8), C.iron, { tone: 1, ol: true });
      g.f(R(11.4, 8.4, 1.2, 4.6), C.iron, { tone: 2 });
      g.ps(C.iron, 4, [8, 4, 9, 4, 7, 5]); g.ps(C.gold, 3, [7, 8, 17, 8]);
      if (o.plume) g.f(OR(E(12, 2, 1.6, 1.6), E(13.6, 1.4, 1.4, 1.2)), C.red, { ol: true });
    } else if (t === 'hood') {
      var hood = CUT(OR(E(12, 10.4, 7.4, 8.2), P([3.4, 13, 20.6, 13, 22.6, 21, 1.4, 21])), E(12, 11.6, 4.6, 5.6));
      g.f(hood, K, { ol: true });
      g.each(E(12, 4, 6, 2.4), function (x, y) { g.tone(x, y, 3); });
    } else if (t === 'cap') {
      g.f(E(12, 5.4, 6.4, 3.1), K, { ol: true });
      g.f(R(6.4, 6.6, 11.2, 1.6), K, { tone: 1, ol: true });
      g.ps(K, 4, [9, 3, 10, 3]);
    } else if (t === 'beanie') {
      g.f(AND(E(12, 8.2, 6, 5.6), HP(function (x, y) { return y < 8.4; })), K, { ol: true });
      g.f(R(6, 6.6, 12, 2), K, { tone: 1, ol: true });
      for (var x = 7; x < 18; x += 2) g.tone(x, 7, 0);
      g.f(E(12, 2.4, 1.6, 1.4), K, { ol: true });
    } else if (t === 'feather') {
      g.f(P([6.2, 8.6, 7.6, 4.4, 12, 3, 17, 5.4, 18, 8.6]), K, { ol: true });
      g.ln(15, 5, 20, 0, C.red, 3); g.ln(16, 5, 21, 1, C.red, 2);
    } else if (t === 'crown') {
      g.f(R(6.4, 5.8, 11.2, 2), C.gold, { ol: true });
      g.f(OR(OR(P([6.6, 6, 7.4, 3, 8.6, 6]), P([11, 6, 12, 2.2, 13, 6])), P([15.4, 6, 16.6, 3, 17.4, 6])), C.gold, { ol: true });
      g.p(12, 6, C.red, 3).p(8, 6, C.blue, 3).p(16, 6, C.blue, 3);
    } else if (t === 'kerch') {
      g.f(AND(E(12, 7.8, 6.6, 5), HP(function (x, y) { return y < 8.6; })), K, { ol: true });
      g.f(E(17.6, 9.6, 1.4, 1.2), K, { ol: true });
      g.ps(K, 4, [9, 4, 10, 4]);
    } else if (t === 'bandage') {
      g.f(AND(R(6, 6.4, 12, 2.2), E(12, 9.6, 6.6, 6.6)), C.white, { ol: true });
      g.p(14, 7, '#b8322a').p(15, 7, '#d0483a');
    } else if (t === 'goggles') {
      g.f(R(6, 6.8, 12, 1.4), C.leather, { tone: 1 });
      g.f(E(9.6, 7, 1.6, 1.3), C.glass, { ol: true }); g.f(E(14.4, 7, 1.6, 1.3), C.glass, { ol: true });
    }
  }

  var PEOPLE = {
    cedric: { name: 'Седрик', role: 'Кузнец', skin: 'skin', hair: 'hairBlack', beard: 'full', hat: 'bandana', hatC: 'red', cloth: 'slate', top: 'apron', soot: 1 },
    hale: { name: 'Хейл', role: 'Лесоруб', skin: 'skin', hair: 'hairRed', beard: 'full', hat: 'beanie', hatC: 'leaf', cloth: 'red', top: 'plaid' },
    varek: { name: 'Варек', role: 'Лесоруб', skin: 'skinT', hair: 'hairBrown', beard: 'goatee', hat: 'beanie', hatC: 'navy', cloth: 'green', top: 'plaid', scar: 1 },
    maren: { name: 'Марен', role: 'Лесоруб', skin: 'skin', hair: 'hairBlond', beard: 'stubble', cloth: 'blue', top: 'plaid' },
    emmett: { name: 'Эммет', role: 'Фермер', skin: 'skinT', hair: 'hairGrey', beard: 'mustache', hat: 'straw', hatC: 'red', cloth: 'linen', top: 'shirt', old: 1 },
    nolan: { name: 'Нолан', role: 'Фермер', skin: 'skin', hair: 'hairBlond', beard: 'stubble', hat: 'straw', hatC: 'blue', cloth: 'linen', top: 'shirt' },
    petra: { name: 'Петра', role: 'Пекарь', skin: 'skin', hair: 'hairRed', hs: 'kerch', fem: 1, hat: 'kerch', hatC: 'white', cloth: 'linen', top: 'miller' },
    fenna: { name: 'Фенна', role: 'Мельник', skin: 'skin', hair: 'hairBlond', hs: 'braid', fem: 1, hat: 'cap', hatC: 'white', cloth: 'sack', top: 'miller' },
    gwen: { name: 'Гвен', role: 'Плавильщица', skin: 'skinT', hair: 'hairBlack', hs: 'bun', fem: 1, hat: 'goggles', cloth: 'slate', top: 'apron', soot: 1 },
    orla: { name: 'Орла', role: 'Каменотёс', skin: 'skin', hair: 'hairBrown', hs: 'short', fem: 1, hat: 'cap', hatC: 'stone', cloth: 'stone', top: 'apron' },
    brina: { name: 'Брина', role: 'Лекарь', skin: 'skin', hair: 'hairBlond', hs: 'long', fem: 1, hat: 'hood', hatC: 'green', cloth: 'green', top: 'robe' },
    delia: { name: 'Делия', role: 'Разнорабочая', skin: 'skinT', hair: 'hairBrown', hs: 'long', fem: 1, hat: 'bandage', cloth: 'cloth', top: 'patched' },
    edric: { name: 'Эдрик', role: 'Стражник', skin: 'skin', hair: 'hairBrown', beard: 'mustache', hat: 'helmet', plume: 1, cloth: 'iron', top: 'mail', tabard: 'blue' },
    garrick: { name: 'Гаррик', role: 'Стражник', skin: 'skinT', hair: 'hairGrey', beard: 'full', hat: 'helmet', cloth: 'iron', top: 'mail', tabard: 'blue', old: 1 },
    tobin: { name: 'Тобин', role: 'Стражник', skin: 'skin', hair: 'hairBlond', hat: 'helmet', cloth: 'iron', top: 'mail', tabard: 'blue' },
    silas: { name: 'Силас', role: 'Стражник', skin: 'skinD', hair: 'hairBlack', beard: 'goatee', hat: 'helmet', cloth: 'iron', top: 'mail', tabard: 'blue' },
    wistan: { name: 'Уистан', role: 'Лучник', skin: 'skin', hair: 'hairBrown', beard: 'stubble', hat: 'feather', hatC: 'olive', cloth: 'green', top: 'quiver' },
    rowen: { name: 'Ровен', role: 'Лучник', skin: 'skinT', hair: 'hairRed', hat: 'feather', hatC: 'green', cloth: 'olive', top: 'quiver' },
    joren: { name: 'Йорен', role: 'Лучник', skin: 'skinD', hair: 'hairBlack', beard: 'mustache', hat: 'feather', hatC: 'olive', cloth: 'green', top: 'quiver' },
    alden: { name: 'Алден', role: 'Разнорабочий', skin: 'skin', hair: 'hairBrown', hs: 'curly', beard: 'stubble', cloth: 'cloth', top: 'patched' },
    kira: { name: 'Кира', role: 'Странница', skin: 'skin', hair: 'hairBlack', hs: 'long', fem: 1, hat: 'hood', hatC: 'wine', cloth: 'cloth', top: 'cloak', cloak: 'wine' },
    builder: { name: 'Строитель', role: 'Строитель', skin: 'skinT', hair: 'hairBrown', beard: 'mustache', hat: 'cap', hatC: 'amber', cloth: 'cloth', top: 'vest' },
    hero: { name: 'Вождь', role: 'Вождь', skin: 'skin', hair: 'hairBrown', beard: 'full', hat: 'crown', cloth: 'iron', top: 'hero' }
  };
  var ORDER = ['cedric', 'emmett', 'fenna', 'hale', 'edric', 'brina', 'nolan', 'petra', 'varek', 'maren', 'orla', 'gwen', 'delia', 'garrick', 'tobin', 'silas', 'wistan', 'rowen', 'joren', 'alden', 'kira', 'builder', 'hero'];
  var BY_SPRITE = { resident_guard: 'edric', resident_unemployed: 'alden', resident_craftsman: 'cedric', resident_lumberjack: 'hale',
    resident_archer: 'wistan', resident_farmer: 'emmett', resident_stonemason: 'orla', resident_hunter: 'rowen', resident_builder: 'builder',
    resident_miner: 'gwen', hero: 'hero' };
  var PROF = { prof_guard: 'edric', prof_archer: 'wistan', prof_farmer: 'emmett', prof_blacksmith: 'cedric', prof_lumberjack: 'hale',
    prof_healer: 'brina', prof_builder: 'builder', prof_craftsman: 'petra', prof_stonemason: 'orla', prof_miner: 'gwen', prof_hunter: 'rowen', prof_armorer: 'garrick' };
  var NAMES = {};
  Object.keys(PEOPLE).forEach(function (k) { NAMES[PEOPLE[k].name] = k; });

  /* ------------------------------------------------------------ building */
  var CACHE = {}, PIX = {};
  function pixOf(name) {
    if (PIX[name]) return PIX[name];
    var g;
    if (PEOPLE[name]) {
      g = new Pix(24, 24); person(g, PEOPLE[name]); g.outline();
    } else if (PROF[name]) {
      g = new Pix(16, 16); g.blit(pixOf(PROF[name]), -4, -3);
    } else {
      var d = DEF[ALIAS[name] || name]; if (!d) return null;
      g = new Pix(d.size, d.size); d.fn(g); g.outline();
    }
    PIX[name] = g;
    return g;
  }
  function has(name) { return !!(PEOPLE[name] || PROF[name] || DEF[ALIAS[name] || name]); }
  function url(name, scale) {
    var key = name + '@' + (scale || 4);
    if (CACHE[key]) return CACHE[key];
    var g = pixOf(name); if (!g) return null;
    return (CACHE[key] = g.canvas(scale || 4).toDataURL());
  }
  function img(name, px, cls) {
    var g = pixOf(name); if (!g) return '';
    px = px || g.w * 2;
    return '<img class="spr ' + (cls || '') + '" src="' + url(name, Math.max(1, Math.round(px / g.w))) + '" width="' + px + '" height="' + px + '" alt="">';
  }
  // round portrait: grid 24 scaled to the smallest integer that covers the frame, centred
  function face(who, px, cls) {
    px = px || 48;
    var s = Math.ceil(px / 24), d = 24 * s, off = Math.round((px - d) / 2);
    return '<span class="spr-face ' + (cls || '') + '" style="width:' + px + 'px;height:' + px + 'px"><img src="' + url(who, s) +
      '" style="left:' + off + 'px;top:' + (off + Math.round(s / 2)) + 'px;width:' + d + 'px;height:' + d + 'px" alt=""></span>';
  }
  function guessWho(el) {
    var n = el, depth = 0;
    while (n && depth < 5) {
      if (n.dataset && n.dataset.who && PEOPLE[n.dataset.who]) return n.dataset.who;
      var t = (n.textContent || '');
      if (t.length < 160) {
        var best = null, bi = 1e9;
        Object.keys(NAMES).forEach(function (nm) { var i = t.indexOf(nm); if (i >= 0 && i < bi) { bi = i; best = NAMES[nm]; } });
        if (best) return best;
      }
      n = n.parentElement; depth++;
    }
    return null;
  }
  function upgrade(root) {
    (root || document).querySelectorAll('img').forEach(function (im) {
      if (im.dataset.spr === 'off' || im.dataset.sprDone) return;
      var src = im.getAttribute('src') || '', m = src.match(/icons\/([a-z0-9_]+)\.png$/);
      if (m && has(m[1])) {
        var w = im.clientWidth || im.width || 0, sc = (w && w % 16 === 0) ? w / 16 : 4;
        im.src = url(m[1], sc); im.classList.add('spr'); im.dataset.sprDone = '1';
        im.style.imageRendering = 'pixelated';
        return;
      }
      m = src.match(/creatures\/(resident_[a-z]+|hero)_idle_se\.png$/);
      if (!m) return;
      var box = im.parentElement; if (!box) return;
      var cs = getComputedStyle(box);
      var round = /50%/.test(cs.borderRadius) || /(^|\s)(face|pi|portrait|med|medal)(\s|$)/.test(box.className) || parseFloat(cs.borderTopLeftRadius) >= box.clientWidth / 2 - 1;
      if (!round || cs.overflow !== 'hidden' && !/face|pi/.test(box.className)) return;
      var who = im.dataset.who || guessWho(box) || BY_SPRITE[m[1]];
      if (!who || !PEOPLE[who]) return;
      if (box.clientWidth > 128 && !im.dataset.who) return;
      var bw = box.clientWidth || 48, bh = box.clientHeight || bw, s = Math.ceil(Math.min(bw, bh) / 24) + (Math.min(bw, bh) % 24 === 0 ? 0 : 0), d = 24 * s;
      im.src = url(who, s); im.dataset.sprDone = '1'; im.classList.add('spr-portrait');
      im.style.cssText += ';position:absolute;width:' + d + 'px;height:' + d + 'px;left:' + Math.round((bw - d) / 2) + 'px;top:' + Math.round((bh - d) / 2 + s) + 'px;image-rendering:pixelated;max-width:none;transform:none';
      if (cs.position === 'static') box.style.position = 'relative';
    });
  }

  window.SPR = {
    url: url, img: img, face: face, upgrade: upgrade, has: has, people: PEOPLE, order: ORDER, ramps: C,
    names: function () { return Object.keys(DEF).concat(Object.keys(ALIAS)); }
  };
  if (document.readyState === 'complete') upgrade(document);
  else window.addEventListener('load', function () { upgrade(document); });
})();
