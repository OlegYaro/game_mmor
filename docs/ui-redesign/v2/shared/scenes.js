/* ==========================================================================
   Pixel scenes for building cards (no dependencies).
   Markup:  <div class="scene" data-scene="forge" data-state="sword"></div>
   On load every .scene[data-scene] gets an inline SVG (viewBox 0 0 110 55,
   1 art pixel = 1 unit). Re-render with window.renderScenes(root).
   window.renderScene(id, state, opts) returns the SVG markup string.
   Colours are classes "c<char>" defined in scenes.css (palette via --sc-*).
   Animations are CSS keyframes from scenes.css; each animated group only
   carries --dur / --d (duration and phase) inline.

   Scenes / states:
     forge: sword | bow | sleep      mill: work | idle      sawmill: work | idle
     field: work | idle              house: day | night     barracks: drill | idle
     hall: idle                      bakery: work | idle
     construct: progress  (data-progress="0..100" or style="--p:60")
   Options on the .scene element:
     data-speed="0.5|1|2" (or any positive number), CSS --sc-speed on any ancestor.
     --sc-t: 2.5s + --sc-play: paused freezes the frame at 2.5 s (tests).
   Palette (all optional, set on the page or any ancestor):
     --sc-bg-top --sc-bg-bot --sc-floor --sc-wood --sc-wood-dark --sc-iron
     --sc-iron-light --sc-stone --sc-ember --sc-glow --sc-skin --sc-cloth
     --sc-cloth2 --sc-accent --sc-line; extras for outdoor scenes:
     --sc-leaf --sc-sky --sc-night (derived from the palette when unset).
   ========================================================================== */
(function () {
  'use strict';

  var VW = 110, VH = 55;

  /* ------------------------------------------------------------------ utils */
  function fx(n) { return +(+n).toFixed(3); }
  function hash(n) {
    n = (n ^ 61) ^ (n >>> 16); n = (n + (n << 3)) | 0; n ^= n >>> 4;
    n = Math.imul(n, 0x27d4eb2d); n ^= n >>> 15; return n >>> 0;
  }
  // Animated group: cls = animation class, dur/d in seconds.
  function an(cls, dur, d, inner) {
    return '<g class="' + cls + '" style="--dur:' + fx(dur) + 's;--d:' + fx(d) + 's">' + inner + '</g>';
  }
  // Cycle N frames evenly over dur (frame k is visible in [k/N, (k+1)/N)).
  function cycle(frames, dur, d0) {
    var n = frames.length;
    return frames.map(function (f, k) {
      return an('a-on' + n, dur, (d0 || 0) - dur * ((n - k) % n) / n, f);
    }).join('');
  }
  function at(x, y, inner, extra) {
    return '<g transform="translate(' + x + ' ' + y + ')' + (extra || '') + '">' + inner + '</g>';
  }
  function dot(c, x, y, w, h) {
    return '<rect x="' + (x || 0) + '" y="' + (y || 0) + '" width="' + (w || 1) + '" height="' + (h || 1) + '" class="c' + c + '"/>';
  }
  function stop(o, col, op) {
    return '<stop offset="' + o + '" style="stop-color:var(--_' + col + ');stop-opacity:' + op + '"/>';
  }
  function radial(id, cx, cy, r, stops, tf) {
    return '<radialGradient id="' + id + '" cx="' + cx + '" cy="' + cy + '" r="' + r +
      '" gradientUnits="userSpaceOnUse"' + (tf ? ' gradientTransform="' + tf + '"' : '') + '>' + stops + '</radialGradient>';
  }
  function linear(id, x1, y1, x2, y2, stops) {
    return '<linearGradient id="' + id + '" x1="' + x1 + '" y1="' + y1 + '" x2="' + x2 + '" y2="' + y2 +
      '" gradientUnits="userSpaceOnUse">' + stops + '</linearGradient>';
  }
  function fillRect(id, x, y, w, h, extra) {
    return '<rect x="' + x + '" y="' + y + '" width="' + w + '" height="' + h + '" fill="url(#' + id + ')"' + (extra || '') + '/>';
  }

  /* ------------------------------------------------------- pixel canvas */
  // Px collects pixels (char per cell) and emits run-merged <rect>s.
  function key(x, y) { return (y + 512) * 4096 + (x + 512); }
  function Px() { this.m = new Map(); }
  Px.prototype.set = function (x, y, c) {
    if (c && c !== '.' && c !== ' ') this.m.set(key(x, y), c);
    return this;
  };
  Px.prototype.get = function (x, y) { return this.m.get(key(x, y)); };
  Px.prototype.has = function (x, y) { return this.m.has(key(x, y)); };
  Px.prototype.rect = function (x, y, w, h, c) {
    for (var j = 0; j < h; j++) for (var i = 0; i < w; i++) this.set(x + i, y + j, c);
    return this;
  };
  // Bresenham line with a t*t square brush.
  Px.prototype.line = function (x0, y0, x1, y1, c, t) {
    t = t || 1;
    var dx = Math.abs(x1 - x0), dy = -Math.abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, e = dx + dy;
    for (;;) {
      this.rect(x0, y0, t, t, c);
      if (x0 === x1 && y0 === y1) break;
      var e2 = 2 * e;
      if (e2 >= dy) { e += dy; x0 += sx; }
      if (e2 <= dx) { e += dx; y0 += sy; }
    }
    return this;
  };
  Px.prototype.path = function (pts, c, t) {
    for (var i = 0; i + 1 < pts.length; i++) this.line(pts[i][0], pts[i][1], pts[i + 1][0], pts[i + 1][1], c, t);
    return this;
  };
  // Polygon fill sampled at pixel centres (even-odd).
  Px.prototype.poly = function (pts, c) {
    var ys = pts.map(function (p) { return p[1]; });
    var y0 = Math.floor(Math.min.apply(null, ys)), y1 = Math.ceil(Math.max.apply(null, ys));
    for (var y = y0; y <= y1; y++) {
      var cy = y + 0.5, xs = [];
      for (var i = 0, j = pts.length - 1; i < pts.length; j = i++) {
        var a = pts[i], b = pts[j];
        if ((a[1] > cy) !== (b[1] > cy)) xs.push(a[0] + (cy - a[1]) * (b[0] - a[0]) / (b[1] - a[1]));
      }
      xs.sort(function (p, q) { return p - q; });
      for (var k = 0; k + 1 < xs.length; k += 2)
        for (var x = Math.ceil(xs[k] - 0.5); x + 0.5 < xs[k + 1]; x++) this.set(x, y, c);
    }
    return this;
  };
  Px.prototype.disc = function (cx, cy, r, c) {
    for (var y = Math.floor(cy - r); y <= Math.ceil(cy + r); y++)
      for (var x = Math.floor(cx - r); x <= Math.ceil(cx + r); x++)
        if ((x + 0.5 - cx) * (x + 0.5 - cx) + (y + 0.5 - cy) * (y + 0.5 - cy) <= r * r) this.set(x, y, c);
    return this;
  };
  // Sprite from rows of chars; o.flip mirrors horizontally, o.map remaps chars.
  Px.prototype.spr = function (rows, x, y, o) {
    o = o || {};
    var w = Math.max.apply(null, rows.map(function (r) { return r.length; }));
    for (var j = 0; j < rows.length; j++) for (var i = 0; i < rows[j].length; i++) {
      var c = rows[j][i];
      if (o.map && o.map[c]) c = o.map[c];
      this.set(o.flip ? x + w - 1 - i : x + i, y + j, c);
    }
    return this;
  };
  Px.prototype.each = function (fn) {
    this.m.forEach(function (c, k) { fn((k % 4096) - 512, Math.floor(k / 4096) - 512, c); });
  };
  // 4-neighbour outline around all non-outline pixels (o.noBottom skips below).
  Px.prototype.outline = function (c, o) {
    c = c || 'K'; o = o || {};
    var self = this, add = [];
    this.each(function (x, y, ch) {
      if (ch === c) return;
      [[1, 0], [-1, 0], [0, 1], [0, -1]].forEach(function (d) {
        if (o.noBottom && d[1] === 1) return;
        if (!self.has(x + d[0], y + d[1])) add.push([x + d[0], y + d[1]]);
      });
    });
    add.forEach(function (p) { self.set(p[0], p[1], c); });
    return this;
  };
  Px.prototype.add = function (other) {
    var self = this;
    other.each(function (x, y, c) { self.set(x, y, c); });
    return this;
  };
  // Pixels on the left/right lit edge (first non-outline pixel per row).
  Px.prototype.rim = function (side, c) {
    var rows = {}, out = new Px();
    this.each(function (x, y, ch) { (rows[y] = rows[y] || []).push([x, ch]); });
    Object.keys(rows).forEach(function (y) {
      var r = rows[y].sort(function (a, b) { return side === 'right' ? b[0] - a[0] : a[0] - b[0]; });
      for (var i = 0; i < r.length; i++) if (r[i][1] !== 'K') { out.set(r[i][0], +y, c); break; }
    });
    return out;
  };
  // Emit rects: horizontal runs, merged vertically when identical.
  Px.prototype.svg = function (attr) {
    var rows = new Map();
    this.each(function (x, y, c) { if (!rows.has(y)) rows.set(y, []); rows.get(y).push([x, c]); });
    var ys = Array.from(rows.keys()).sort(function (a, b) { return a - b; });
    var open = new Map(), out = [];
    ys.forEach(function (y) {
      var cells = rows.get(y).sort(function (a, b) { return a[0] - b[0]; }), runs = [];
      cells.forEach(function (cell) {
        var last = runs[runs.length - 1];
        if (last && last.c === cell[1] && last.x + last.w === cell[0]) last.w++;
        else runs.push({ x: cell[0], w: 1, c: cell[1] });
      });
      var next = new Map();
      runs.forEach(function (r) {
        var k = r.x + ',' + r.w + ',' + r.c, o = open.get(k);
        if (o && o.y + o.h === y) { o.h++; next.set(k, o); }
        else { var n = { x: r.x, y: y, w: r.w, h: 1, c: r.c }; out.push(n); next.set(k, n); }
      });
      open = next;
    });
    return '<g' + (attr ? ' ' + attr : '') + '>' + out.map(function (r) {
      return '<rect x="' + r.x + '" y="' + r.y + '" width="' + r.w + '" height="' + r.h + '" class="c' + r.c + '"/>';
    }).join('') + '</g>';
  };
  function px() { return new Px(); }

  // Brick/stone masonry: mortar background, offset courses, lit top edges.
  function masonry(p, x, y, w, h, o) {
    o = o || {};
    var course = o.course || 4, seed = o.seed || 1, base = o.brick || 7;
    var body = o.body || 'tttj', top = o.top || 'u', mortar = o.mortar || 'T';
    p.rect(x, y, w, h, mortar);
    for (var row = 0, yy = y; yy < y + h; row++, yy += course) {
      var xx = x - (row % 2 ? Math.floor(base / 2) + 1 : 0), i = 0;
      var bh = Math.min(course - 1, y + h - yy);
      while (xx < x + w) {
        var bw = base + (hash(seed * 977 + row * 31 + i * 7) % 3) - 1;
        var x0 = Math.max(xx, x), x1 = Math.min(xx + bw - 1, x + w);
        if (x1 > x0 && bh > 0) {
          var b = body[hash(seed * 131 + row * 13 + i * 17) % body.length];
          p.rect(x0, yy, x1 - x0, bh, b);
          if (top && b !== 'j') p.rect(x0, yy, x1 - x0, 1, top);
        }
        xx += bw; i++;
      }
    }
    return p;
  }

  // Thick limb: shoulder -> elbow (sleeve) -> hand (skin), 2 px brush.
  function limb(p, sh, el, ha, sleeve, skin) {
    p.line(sh[0], sh[1], el[0], el[1], sleeve, 2);
    p.line(el[0], el[1], ha[0], ha[1], skin, 2);
    return p;
  }

  /* -------------------------------------------------------------- sprites */
  // Craftsman, side view facing left, 14 x 24, no arms (drawn per pose).
  var SMITH = [
    '....KKKKK.....',
    '...KhhhhhKK...',
    '..KhhhhhhhhK..',
    '..KsshhhhhhK..',
    '.KssKsShhhhK..',
    'KsssssSShhK...',
    '.KhhssSShK....',
    '..KhhhhKK.....',
    '..KaaKccccK...',
    '.KaaaaacccCK..',
    '.KaaaaaaccCK..',
    '.KaaaaaaccCK..',
    '.KaaaaaaacCK..',
    '.KWWWWWWWWWK..',
    '.KaaaaaaaACK..',
    '.KaaaaaaaAIK..',
    '.KaaaaaaaAIK..',
    '.KaaaaaaaAIK..',
    '.KAAAAAAAKIK..',
    '..KIIK.KIIK...',
    '..KIIK.KIIK...',
    '..KIIK.KIIK...',
    '.KWWWK.KWWWK..',
    'KWWWWK.KWWWWK.'
  ];
  var FLAME = [
    ['..g..', '..g..', '.ggg.', '.gxg.', 'ggxgg', 'gexeg', 'eeeee'],
    ['.g...', '.gg..', '.ggg.', 'ggxg.', 'gxxgg', 'gexeg', 'eeeee'],
    ['...g.', '..gg.', '.ggg.', '.gxgg', 'ggxgg', 'gexeg', 'eeeee']
  ];
  var CAT = [
    '.K.K.........',
    'KyKyK..KKKK..',
    'KyyyKKKyyyyK.',
    'KyKyyyyyYyyyK',
    'KyyyyyyyyYyyK',
    '.KKKKKKKKKKK.'
  ];
  var ZBIG = ['xxxx', '..x.', '.x..', 'xxxx'];
  var ZSMALL = ['xxx', '..x', '.x.', 'xxx'];

  function glyph(rows) { return px().spr(rows, 0, 0).outline('K').svg(); }

  /* ================================================================ FORGE */
  // Layout (art pixels): furnace x 2..31, bellows 32..45, anvil 40..55,
  // smith 59..72, tool rack 75..88, window 91..103, table 77..106, floor y 46.
  function forge(state, U) {
    var S = state === 'bow' || state === 'sleep' ? state : 'sword';
    var heat = S === 'sword' ? 2 : S === 'bow' ? 1 : 0;
    var r = room(U), defs = r.defs, g = '';

    /* --- light definitions --- */
    defs += radial(U('wglow'), 17, 37, 62, stop(0, 'glow', .55) + stop(.25, 'ember', .28) + stop(.6, 'ember', .08) + stop(1, 'ember', 0));
    defs += radial(U('fglow'), 17, 47, 34, stop(0, 'glow', .55) + stop(.4, 'ember', .25) + stop(1, 'ember', 0), 'translate(17 47) scale(1 .28) translate(-17 -47)');
    defs += radial(U('front'), 17, 37, 48, stop(0, 'glow', .22) + stop(.5, 'ember', .08) + stop(1, 'ember', 0));
    defs += radial(U('flash'), 48, 31, 16, stop(0, 'glow', .75) + stop(.35, 'glow', .3) + stop(1, 'ember', 0));
    defs += radial(U('cand'), 102, 26, 14, stop(0, 'glow', .35) + stop(1, 'glow', 0));
    defs += linear(U('beam'), 97, 6, 78, 46, S === 'sleep'
      ? stop(0, 'ironl', .3) + stop(1, 'ironl', 0)
      : stop(0, 'glow', .16) + stop(1, 'glow', 0));

    var glowOp = [.38, .7, 1][heat];

    /* --- back wall --- */
    g += r.wall;
    g += an(heat === 0 ? 'a-pulse' : 'a-flick', heat === 0 ? 4.8 : 1.2, 0,
      '<g opacity="' + glowOp + '">' + fillRect(U('wglow'), 0, 0, VW, 46) + '</g>');

    /* --- timber frame, window, shelves (static) --- */
    var st = beams();                                                   // ceiling beam, right post
    // window x 91..103, y 5..17
    st.rect(91, 5, 13, 13, 'W');
    st.rect(92, 6, 11, 11, S === 'sleep' ? 'z' : 'q');
    if (S !== 'sleep') { st.rect(92, 12, 11, 5, 'Q'); st.rect(92, 14, 5, 3, 'n'); st.rect(99, 15, 4, 2, 'n'); st.rect(93, 13, 2, 1, 'n'); }
    st.rect(97, 6, 1, 11, 'W').rect(92, 11, 11, 1, 'W');
    st.rect(90, 18, 15, 1, 'v').rect(90, 19, 15, 1, 'W');
    // horseshoe for luck
    st.spr(['i.i', 'l.i', 'i.i', 'lii'], 61, 7);
    // shelf with ingots and a jar
    st.rect(36, 14, 16, 1, 'v').rect(36, 15, 16, 1, 'W').set(38, 16, 'W').set(49, 16, 'W');
    st.rect(38, 11, 5, 3, 'i').rect(38, 11, 5, 1, 'l').rect(39, 9, 3, 2, 'i').rect(39, 9, 3, 1, 'l');
    st.rect(44, 10, 3, 4, 'a').rect(44, 10, 3, 1, 'A').set(45, 11, 'y');
    // tool rack: tongs, hammer, file
    st.rect(75, 11, 14, 2, 'W').rect(75, 11, 14, 1, 'w');
    st.line(76, 13, 79, 21, 'i').line(80, 13, 77, 21, 'I').set(78, 17, 'l');           // tongs (crossed)
    st.line(77, 21, 76, 24, 'I').line(79, 21, 80, 24, 'i');
    st.line(82, 13, 82, 20, 'w').rect(80, 20, 5, 3, 'i').rect(80, 20, 5, 1, 'l');
    st.line(87, 13, 87, 15, 'W').line(87, 16, 87, 22, 'I');
    g += st.outline('K').svg();

    /* --- window light: beam, sky details --- */
    if (S === 'sleep') {
      g += at(100, 7, px().spr(['.xx', 'x..', 'x..', '.xx'], 0, 0).svg());          // crescent moon
      [[93, 8], [95, 13], [99, 14], [94, 15]].forEach(function (s, i) {
        g += an('a-twinkle', 2 + i * .4, -i * .7, dot('x', s[0], s[1]));
      });
    } else {
      g += an('a-drift', 6, -1, at(91, 8, px().rect(1, 0, 3, 1, 'x').rect(0, 1, 5, 1, 'x').svg()));
    }
    g += an('a-pulse', 6, 0, '<polygon points="92,7 103,7 86,46 66,46" fill="url(#' + U('beam') + ')"/>');

    /* --- furnace --- */
    var F = px();
    masonry(F, 3, 18, 28, 28, { seed: 7 });
    F.rect(2, 16, 30, 1, 'u').rect(2, 17, 30, 1, 'j');                 // top slab
    F.poly([[5, 16], [30, 16], [25, 7], [10, 7]], 'i');                   // iron hood
    F.line(10, 7, 6, 14, 'l').rect(5, 15, 25, 1, 'I');
    [9, 14, 19, 24].forEach(function (x) { F.set(x, 13, 'I'); });
    F.rect(13, 0, 9, 7, 'i').rect(13, 0, 1, 7, 'l').rect(20, 0, 2, 7, 'I').rect(12, 3, 11, 1, 'I');
    // mouth (arched firebox)
    var mouth = px();
    [[29, 12, 9], [30, 10, 13], [31, 9, 15]].forEach(function (r) { mouth.rect(r[1], r[0], r[2], 1, 'K'); });
    mouth.rect(8, 32, 17, 11, 'K');
    // ring of voussoir stones around the arch
    var ring = px();
    mouth.each(function (x, y) {
      for (var dy = -2; dy <= 2; dy++) for (var dx = -2; dx <= 2; dx++) {
        var nx = x + dx, ny = y + dy;
        if (ny <= 42 && !mouth.has(nx, ny)) ring.set(nx, ny, 'u');
      }
    });
    ring.each(function (x, y) {
      var seg = Math.floor((Math.atan2(y - 42, x - 16.5) + Math.PI) / (Math.PI / 8));
      ring.set(x, y, seg % 2 ? 'u' : 't');
    });
    F.add(ring);
    F.rect(5, 43, 24, 1, 'u').rect(5, 44, 24, 2, 'j');                   // hearth sill
    F.outline('K');
    // firebox interior, brighter with heat
    mouth.each(function (x, y) {
      var c = 'K', r = hash(x * 53 + y * 97) % 6;
      if (heat === 2) c = y >= 37 ? 'e' : y >= 34 ? (r < 2 ? 'e' : 'E') : y >= 32 ? (r < 1 ? 'E' : 'K') : 'K';
      if (heat === 1) c = y >= 37 ? (r < 3 ? 'e' : 'E') : y >= 34 ? (r < 1 ? 'e' : 'E') : y >= 33 && r < 2 ? 'E' : 'K';
      if (heat === 0) c = y >= 38 && r < 2 ? 'E' : 'K';
      F.set(x, y, c);
    });
    g += F.svg();

    // coals: two shimmering frames
    var coal = function (seed) {
      var p = px(), pal = [['E', 'W', 'E', 'e'], ['e', 'E', 'g', 'e'], ['e', 'g', 'x', 'g']][heat];
      for (var x = 8; x <= 24; x++) for (var y = 40; y <= 42; y++) p.set(x, y, pal[hash(seed + x * 7 + y * 131) % 4]);
      for (x = 9; x <= 23; x += 1) if (hash(seed + x) % 3 === 0) p.set(x, 39, pal[hash(seed * 3 + x) % 4]);
      return p.svg();
    };
    g += cycle([coal(11), coal(29)], heat ? .8 : 2.4);
    // flames
    if (heat) {
      var flames = heat === 2 ? [[9, .5, 0], [13, .6, -.2], [18, .45, -.1]] : [[11, .7, 0], [17, .8, -.3]];
      flames.forEach(function (f, i) {
        var frames = FLAME.map(function (rows) {
          var rr = heat === 2 ? rows : rows.slice(3);
          return px().spr(rr, f[0], 39 - rr.length + 1).svg();
        });
        if (i === 1) frames.reverse();
        g += cycle(frames, f[1], f[2]);
      });
    }

    /* --- floor --- */
    g += r.floor;
    g += an(heat === 0 ? 'a-pulse' : 'a-flick', heat === 0 ? 4.8 : 1.2, -.3,
      '<g opacity="' + glowOp + '">' + fillRect(U('fglow'), 0, 40, 70, 15) + '</g>');

    /* --- bellows on the furnace side --- */
    // teardrop boards, pleated leather, iron nozzle into the furnace side
    var bellowsOpen = px().spr([
      '.......KKKKKKKK...',
      '.....KKvvvvvvvvKKK',
      '...KKwwwwwwwwwwwwK',
      '..KAaAaAaAaAaAaKKK',
      'KKIaAaAaAaAaAaAK..',
      'KlIAaAaAaAaAaAaK..',
      '..KKwwwwwwwwwwwKKK',
      '....KKWWWWWWWWWWWK',
      '......KKKKKKKKKKKK'], 31, 20).svg();
    var bellowsShut = px().spr([
      '..................',
      '..................',
      '.......KKKKKKKKKKK',
      '.....KKvvvvvvvvvvK',
      'KKIKKwwwwwwwwwwKKK',
      'KlIaAaAaAaAaAaAK..',
      '..KKwwwwwwwwwwwKKK',
      '....KKWWWWWWWWWWWK',
      '......KKKKKKKKKKKK'], 31, 20).svg();
    g += heat === 2 ? cycle([bellowsOpen, bellowsShut], 1.2, -.3) : bellowsShut;

    /* --- quench bucket --- */
    var bk = px();
    bk.rect(33, 40, 6, 6, 'w').rect(33, 40, 6, 1, 'l').rect(34, 40, 4, 1, 'I').rect(33, 42, 6, 1, 'I').rect(33, 44, 6, 1, 'I');
    bk.rect(35, 41, 1, 1, 'v').rect(37, 43, 1, 1, 'W');
    g += bk.outline('K', { noBottom: true }).svg();

    /* --- table and what lies on it --- */
    var tb = px();
    tb.rect(77, 33, 30, 2, 'w').rect(77, 33, 30, 1, 'v').rect(77, 35, 30, 1, 'W');
    tb.rect(79, 36, 2, 10, 'W').rect(103, 36, 2, 10, 'W').rect(81, 41, 22, 1, 'W');
    g += tb.outline('K', { noBottom: true }).svg();
    // shavings pile and crate under the table
    g += px().rect(88, 42, 9, 4, 'w').rect(88, 42, 9, 1, 'v').rect(92, 42, 1, 4, 'W').outline('K', { noBottom: true }).svg();
    if (S !== 'sword') g += px().spr(['..v.y.', '.vyvvy', 'yvyvyv'], 74, 43).svg();

    /* --- anvil on a stump, hot bar --- */
    var av = px();
    av.rect(44, 42, 11, 4, 'w').rect(44, 42, 11, 1, 'v').set(47, 43, 'W').set(51, 44, 'W');
    av.outline('K', { noBottom: true });
    av.spr([
      '..KKKKKKKKKKKKK.',
      'KKllllllllllllK.',
      '.KKiiiiiiiiiiIK.',
      '...KKKiiiiiiIK..',
      '......KiiiiIK...',
      '......KiiiiIK...',
      '.....KiiiiiiIK..',
      '....KIIIIIIIIIK.'], 40, 34);
    g += av.svg();

    /* --- cat by the hearth (quiet states) --- */
    if (S !== 'sword') {
      g += px().spr(CAT, 16, 40, { map: { y: 'v', Y: 'w' } }).svg();
      var tailA = px().line(29, 44, 30, 43, 'v').line(31, 42, 31, 41, 'v').outline('K').svg();
      var tailB = px().line(29, 44, 31, 44, 'v').set(32, 43, 'v').outline('K').svg();
      g += cycle([tailA, tailA, tailB], 2.4, -.5);
    }

    /* --- state specific: craftsman and props --- */
    if (S === 'sword') g += forgeSword();
    else if (S === 'bow') g += forgeBow();
    else g += forgeSleep(U);

    /* --- smoke from the flue and the firebox lip --- */
    // smoke leaks from the flue seam and curls up along the wall
    var puffs = heat === 0 ? [[23, 6, 0], [23, 5, -2.2]] : [[23, 6, 0], [24, 3, -1], [23, 7, -2]];
    puffs.forEach(function (p, i) {
      g += at(p[0], p[1], an('a-puff', heat ? 3 : 4.5, p[2], dot('m', 0, 0, 2 - (i % 2), 2 - (i % 2))));
    });
    if (heat) [[14, 28, 0], [18, 28, -.9]].forEach(function (p) {
      g += at(p[0], p[1], an('a-puff', 1.8, p[2], dot('m')));
    });

    /* --- dust motes in the window beam --- */
    [[84, 24, 0], [78, 31, -1.5], [88, 20, -3], [73, 36, -4.5]].forEach(function (m) {
      g += at(m[0], m[1], an('a-mote', 6, m[2], dot(S === 'sleep' ? 'x' : 'g')));
    });

    /* --- glints on hanging tools --- */
    g += an('a-glint', 4.8, -1, dot('x', 81, 20));
    g += an('a-glint', 4.8, -3.2, dot('x', 79, 17));

    /* --- warm light over everything near the fire, vignette --- */
    g += an(heat === 0 ? 'a-pulse' : 'a-flick', heat === 0 ? 4.8 : 1.2, -.6,
      '<g opacity="' + glowOp + '">' + fillRect(U('front'), 0, 0, 70, VH) + '</g>');
    g += r.vig;

    return { defs: defs, body: g };

    /* ---------- sword: hammer beat, sparks, piece-by-piece sword ---------- */
    function forgeSword() {
      var s = '';
      // sword on the table: ghost + four parts revealed one per blow
      s += '<g opacity=".22">' + px().rect(80, 30, 21, 2, 'l').rect(85, 28, 1, 6, 'l').svg() + '</g>';
      s += px().rect(80, 32, 21, 1, 'W').svg();
      s += an('a-rev1', 4.8, 0, px().rect(80, 30, 2, 2, 'y').rect(82, 30, 3, 2, 'W').rect(85, 28, 1, 6, 'y').set(85, 28, 'g').svg());
      s += an('a-rev2', 4.8, 0, px().rect(86, 30, 5, 1, 'l').rect(86, 31, 5, 1, 'i').svg());
      s += an('a-rev3', 4.8, 0, px().rect(91, 30, 5, 1, 'l').rect(91, 31, 5, 1, 'i').svg());
      s += an('a-rev4', 4.8, 0, px().rect(96, 30, 4, 1, 'l').rect(96, 31, 4, 1, 'i').set(100, 31, 'l').svg());
      s += an('a-done', 4.8, 0, dot('x', 85, 30, 2, 1));
      // ingots waiting on the table
      s += px().rect(102, 31, 4, 2, 'i').rect(102, 31, 4, 1, 'l').outline('K', { noBottom: true }).svg();

      // hot bar on the anvil (+ heat overlay brightening at each blow)
      s += px().rect(44, 33, 8, 1, 'e').svg();
      s += an('a-hot', 1.2, 0, px().rect(45, 33, 6, 1, 'g').set(47, 33, 'x').svg());

      // craftsman: back arm with tongs, body, front arm frames
      var ox = 59, oy = 22;
      var back = px();
      limb(back, [64, 31], [61, 35], [57, 34], 'C', 'S');
      back.line(56, 35, 52, 33, 'I');
      back.outline('K');
      s += back.svg();
      var body = px().spr(SMITH, ox, oy);
      s += body.svg();
      s += an('a-flick', 1.2, -.2, '<g opacity=".5">' + body.rim('left', 'g').svg() + '</g>');

      var armR = px(); limb(armR, [66, 31], [67, 25], [65, 20], 'c', 's');
      armR.line(66, 19, 69, 15, 'v').rect(68, 11, 5, 4, 'i').rect(68, 11, 5, 1, 'l').rect(68, 14, 5, 1, 'I');
      armR.outline('K');
      var armM = px(); limb(armM, [66, 31], [63, 27], [60, 23], 'c', 's');
      armM.line(59, 22, 56, 19, 'v').rect(52, 15, 4, 4, 'i').rect(52, 15, 4, 1, 'l').rect(52, 18, 1, 1, 'I');
      armM.outline('K');
      var armS = px(); limb(armS, [66, 31], [61, 33], [56, 30], 'c', 's');
      armS.line(51, 30, 55, 30, 'v').rect(46, 28, 5, 4, 'i').rect(46, 28, 5, 1, 'l').rect(46, 31, 5, 1, 'I');
      armS.outline('K');
      s += an('a-hamR', 1.2, 0, armR.svg()) + an('a-hamM', 1.2, 0, armM.svg()) + an('a-hamS', 1.2, 0, armS.svg());

      // impact: flash, sparks (left arcs + mirrored right arcs), steam
      s += an('a-flash', 1.2, 0, fillRect(U('flash'), 30, 14, 36, 34));
      var sp = function (cls, c, d) { return an(cls, 1.2, d || 0, dot(c)); };
      s += at(47, 31, sp('a-spk1', 'g') + sp('a-spk1', 'e', -1.17) + sp('a-spk2', 'x') + sp('a-spk3', 'g') + sp('a-spk4', 'e'));
      s += at(49, 31, sp('a-spk1', 'g') + sp('a-spk2', 'e') + sp('a-spk4', 'g'), ' scale(-1 1)');
      s += at(45, 32, an('a-wisp', 1.2, 0, dot('m'))) + at(50, 32, an('a-wisp', 1.2, -.08, dot('m')));
      // bucket steam
      s += at(35, 39, an('a-steam', 2.4, 0, dot('m'))) + at(37, 39, an('a-steam', 2.4, -1.2, dot('m')));
      return s;
    }

    /* ---------- bow: plane the stave, then string and draw ---------- */
    function forgeBow() {
      var s = '';
      // stave in a vise on the table
      s += px().rect(80, 32, 17, 1, 'v').rect(96, 29, 4, 4, 'W').rect(96, 29, 4, 1, 'w').rect(100, 30, 2, 1, 'I').outline('K', { noBottom: true }).svg();
      // finished bow hanging on the post (hidden while it is in hand)
      var wallBow = px().path([[101, 21], [102, 22], [103, 24], [103, 31], [102, 33], [101, 34]], 'v').line(100, 21, 100, 34, 'x').svg();
      s += an('a-bowPlane', 6, 0, wallBow);
      s += px().rect(101, 24, 1, 1, 'K').svg();

      var ox = 63, oy = 22;
      var sh = [67, 31], shB = [66, 31];
      var body = px().spr(SMITH, ox, oy, { flip: true });

      function backArm(el, ha) { return px().add(limb(px(), shB, el, ha, 'C', 'S')).outline('K'); }
      function frontArm(el, ha, extra) {
        var p = limb(px(), sh, el, ha, 'c', 's');
        if (extra) extra(p);
        return p.outline('K');
      }
      // planing frames
      var knife = function (x0) { return function (p) { p.line(x0, 32, x0 + 7, 32, 'l').rect(x0, 30, 1, 2, 'w').rect(x0 + 7, 30, 1, 2, 'w'); }; };
      var P1 = backArm([72, 35], [83, 31]).svg() + body.svg() + frontArm([72, 34], [78, 31], knife(78)).svg();
      var P2 = backArm([70, 35], [80, 31]).svg() + body.svg() + frontArm([70, 34], [75, 31], knife(75)).svg();
      var shav = '';
      [[78, 34, 0], [80, 34, -.35]].forEach(function (f) { shav += at(f[0], f[1], an('a-fall', .75, f[2], dot('v', 0, 0, 2, 1))); });
      s += an('a-bowPlane', 6, 0, cycle([P1, P2], .75) + shav);

      // drawing frames: bow held out, string relaxed (D1) and drawn (D2)
      // bow held at chest height (grip y 30, tips y 22 / 38)
      var bowRelax = [[78, 22], [79, 23], [80, 25], [80, 35], [79, 37], [78, 38]];
      var bowBent = [[78, 22], [80, 24], [81, 26], [81, 34], [80, 36], [78, 38]];
      var D1 = backArm([73, 31], [79, 30]).svg() + body.svg() +
        px().path(bowRelax, 'v').set(78, 22, 'W').set(78, 38, 'W').line(77, 23, 77, 37, 'x').svg() +
        frontArm([71, 34], [75, 30]).svg();
      var D2 = backArm([74, 31], [80, 30]).svg() + body.svg() +
        px().path(bowBent, 'v').set(78, 22, 'W').set(78, 38, 'W').path([[78, 23], [72, 30], [78, 37]], 'x').svg() +
        frontArm([65, 33], [71, 30]).svg();
      s += an('a-bowD1', 6, 0, D1) + an('a-bowD2', 6, 0, D2);
      s += an('a-twang', 6, 0, px().line(76, 25, 76, 35, 'x').svg());
      s += an('a-flick', 1.6, 0, '<g opacity=".35">' + body.rim('left', 'g').svg() + '</g>');
      return s;
    }

    /* ---------- sleep: head on arms, breathing, z z z, candle ---------- */
    function forgeSleep(U) {
      var s = '';
      // mug and candle
      s += px().rect(94, 30, 3, 3, 'w').rect(94, 30, 3, 1, 'v').set(97, 31, 'w').outline('K', { noBottom: true }).svg();
      s += fillRect(U('cand'), 88, 14, 28, 24);
      s += px().rect(101, 29, 2, 4, 'x').rect(100, 32, 4, 1, 'I').rect(102, 29, 1, 3, 'u').outline('K', { noBottom: true }).svg();
      s += cycle([
        px().spr(['.g', 'gg', 'eg'], 101, 26).svg(),
        px().spr(['g.', 'gg', 'ge'], 101, 26).svg(),
        px().spr(['..', 'g.', 'gg'], 101, 26).svg()], .6);

      // stool
      s += px().rect(63, 38, 9, 2, 'w').rect(63, 38, 9, 1, 'v').rect(64, 40, 2, 6, 'W').rect(69, 40, 2, 6, 'W').outline('K', { noBottom: true }).svg();
      function sleeper(b) {
        var p = px();
        p.rect(65, 35, 10, 3, 'I').rect(73, 38, 3, 6, 'I').rect(73, 44, 5, 2, 'W');          // legs
        p.poly([[63, 38], [72, 38], [78, 30 - b], [69, 26 - b]], 'c');                         // back
        p.poly([[68, 38], [72, 38], [78, 30 - b], [76, 29 - b]], 'a');                         // apron
        p.rect(64, 34, 9, 1, 'W');                                                            // belt
        p.line(76, 29 - b, 78, 31, 'c', 2).rect(77, 30, 8, 2, 'c').rect(84, 30, 2, 2, 's');    // arms on table
        p.spr(['.hhhh..', 'hhhhhh.', 'hhhhhhS', 'hhhShss', '.hhhssh', '..hhhh.'], 77, 25 - b);   // head on the arms
        return p.outline('K', { noBottom: true });
      }
      var B0 = sleeper(0), B1 = sleeper(1);
      s += cycle([B0.svg(), B1.svg()], 3.6);
      s += an('a-pulse', 4.8, 0, '<g opacity=".35">' + B0.rim('left', 'e').svg() + '</g>');
      // z z z
      // z z z drift up and to the left, into the empty wall over his back
      var zs = [[73, 21, ZSMALL, 0], [72, 19, ZBIG, -1.2], [74, 20, ZSMALL, -2.4]];
      zs.forEach(function (z) { s += at(z[0], z[1], an('a-zl', 3.6, z[3], glyph(z[2]))); });
      return s;
    }
  }

  /* ======================================================= shared kits */
  Px.prototype.move = function (dx, dy, flipW) {
    var out = new Px();
    this.each(function (x, y, c) { out.set((flipW ? flipW - 1 - x : x) + dx, y + dy, c); });
    return out;
  };

  // Small villager, 6 x 11 art px (+ outline), local origin = head top-left,
  // facing right (o.flip mirrors). o.arm(p) draws arms / tools in local coords.
  function person(x, y, o) {
    o = o || {};
    var p = px(), c = o.cloth || 'c', C = o.clothD || 'C', h = o.hair || 'h', L = o.legs || 'I';
    p.rect(1, 0, 4, 4, 's').rect(1, 0, 4, 1, h).rect(1, 1, 1, 2, h).set(4, 2, 'K').set(5, 2, 's');
    if (o.helmet) p.rect(1, -1, 4, 2, 'i').rect(1, -1, 4, 1, 'l').rect(0, 1, 6, 1, 'i');
    if (o.hat) p.rect(0, 0, 6, 1, o.hat).rect(1, -1, 4, 1, o.hat);
    if (o.beard) p.rect(3, 3, 2, 1, h);
    p.rect(1, 4, 4, 4, c).rect(1, 4, 1, 4, C);
    if (o.apron) p.rect(3, 5, 2, 3, o.apron);
    var pose = o.pose || 'stand';
    if (pose === 'walk1') p.set(1, 8, L).set(1, 9, L).set(0, 10, L).set(4, 8, L).set(4, 9, L).set(5, 10, L).set(2, 8, L).set(3, 8, L);
    else if (pose === 'walk2') p.rect(2, 8, 2, 3, L);
    else if (pose === 'sit') p.rect(1, 8, 5, 1, L).rect(5, 9, 1, 2, L).rect(4, 8, 1, 1, L);
    else p.rect(1, 8, 1, 3, L).rect(4, 8, 1, 3, L).rect(2, 8, 2, 1, L);
    if (o.arm) o.arm(p); else p.rect(3, 5, 1, 2, C).set(3, 7, 's');
    p.outline('K');
    return p.move(x, y, o.flip ? 6 : 0);
  }

  // Walk 20 px right, turn, walk back. mk(pose, flipped) returns frame SVG.
  function pace(x, y, dur, mk) {
    var right = cycle([mk('walk1', false), mk('walk2', false)], .5);
    var left = cycle([mk('walk1', true), mk('walk2', true)], .5);
    return at(x, y, an('a-walkback', dur, 0, cycle([right, left], dur)));
  }

  function tree(p, x, base, r, o) {
    o = o || {};
    p.rect(x - 1, base - r - 2, 2, r + 2, 'W');
    p.disc(x, base - r - 3, r, 'n');
    p.disc(x - 1, base - r - 4, r - 2, 'L');
    p.disc(x + 1, base - r - 1, r - 2, 'n');
    for (var i = 0; i < r * 3; i++) {
      var a = hash(x * 31 + i * 7) % 360 * Math.PI / 180, d = (hash(x + i * 13) % 100) / 100 * (r - 1);
      p.set(Math.round(x + Math.cos(a) * d), Math.round(base - r - 3 + Math.sin(a) * d), i % 3 ? 'N' : 'L');
    }
    return p;
  }

  // Waving flag frames generated from a column-offset sine.
  function flagFrames(x, y, w, h, n, main, shade) {
    var out = [];
    for (var f = 0; f < n; f++) {
      var p = px();
      for (var i = 0; i < w; i++) {
        var dy = Math.round(Math.sin(i * .9 - f * 2 * Math.PI / n) * (i / w) * 1.6);
        p.rect(x + i, y + dy, 1, h, main).set(x + i, y + dy + h - 1, shade);
      }
      out.push(p.outline('K').svg());
    }
    return out;
  }

  function birds(list) {
    var a = px().spr(['K.K', '.K.'], 0, 0).svg(), b = px().spr(['...', 'KKK'], 0, 0).svg();
    return list.map(function (bd) {
      return at(bd[0], bd[1], an('a-fly', bd[2], bd[3], cycle([a, b], .5, bd[3])));
    }).join('');
  }

  function cloud(x, y, w) {
    var p = px().rect(x + 2, y, w - 4, 1, 'x').rect(x, y + 1, w, 2, 'x').rect(x + 1, y + 3, w - 2, 1, 'b');
    p.rect(x + 3, y - 1, Math.max(2, w - 8), 1, 'x');
    return p.svg();
  }

  // Sky, distant hills and ground for outdoor scenes.
  function outdoor(U, o) {
    o = o || {};
    var gy = o.ground || 44, night = !!o.night, defs = '', back = '', ground = '';
    defs += linear(U('sky'), 0, 0, 0, gy, night ? stop(0, 'line', 1) + stop(1, 'night', 1) : stop(0, 'skyt', 1) + stop(1, 'skyb', 1));
    defs += radial(U('sun'), 16, 9, 22, stop(0, 'glow', .55) + stop(1, 'glow', 0));
    defs += '<radialGradient id="' + U('vig') + '" cx=".5" cy=".46" r=".72">' + stop(.6, 'line', 0) + stop(1, 'line', night ? .7 : .45) + '</radialGradient>';
    back += fillRect(U('sky'), 0, 0, VW, gy + 1);
    if (night) {
      back += px().disc(92, 9, 3.5, 'x').disc(94, 8, 3, 'z').svg();
      [[8, 6], [21, 3], [33, 9], [47, 4], [60, 7], [72, 3], [81, 12], [103, 5], [15, 13], [54, 13]].forEach(function (s, i) {
        back += an('a-twinkle', 1.8 + (i % 4) * .5, -i * .37, dot('x', s[0], s[1]));
      });
    } else {
      back += fillRect(U('sun'), 0, 0, 40, 30) + px().disc(16, 9, 3.5, 'g').disc(15, 8, 2, 'x').svg();
      (o.clouds || [[30, 6, 12, 0], [70, 3, 9, -3]]).forEach(function (c) {
        back += an('a-drift', 8, c[3], cloud(c[0], c[1], c[2]));
      });
    }
    // two layers of hills
    var far = px(), near = px();
    for (var x = 0; x < VW; x++) {
      var h1 = Math.round(gy - 9 + 3 * Math.sin(x / 11 + 1) + 2 * Math.sin(x / 5));
      var h2 = Math.round(gy - 4 + 2 * Math.sin(x / 8 + 3) + Math.sin(x / 3));
      far.rect(x, h1, 1, gy - h1, 'n');
      near.rect(x, h2, 1, gy - h2, 'N');
    }
    back += '<g opacity="' + (night ? .35 : .45) + '">' + far.svg() + '</g>' + near.svg();
    var gr = px().rect(0, gy, VW, VH - gy, o.dirt ? 'f' : 'n').rect(0, gy, VW, 1, o.dirt ? 'H' : 'L');
    for (var i = 0; i < 70; i++) {
      var gx = hash(i * 17 + 3) % VW, gyy = gy + 2 + hash(i * 29 + 5) % (VH - gy - 2);
      gr.set(gx, gyy, o.dirt ? (i % 3 ? 'F' : 'H') : (i % 3 ? 'N' : 'L'));
      if (!o.dirt && i % 2) gr.set(gx, gyy - 1, 'N');
    }
    ground += gr.svg();
    return { defs: defs, back: back, ground: ground, vig: fillRect(U('vig'), 0, 0, VW, VH),
      tint: night ? '<rect width="' + VW + '" height="' + VH + '" class="cz" opacity=".55" style="mix-blend-mode:multiply"/>' : '' };
  }

  // Interior shell: wall with brick texture, ceiling beam, plank floor.
  function room(U) {
    var defs = '', wall = '', floor = '';
    defs += linear(U('wall'), 0, 0, 0, 46, stop(0, 'bgt', 1) + stop(1, 'bgb', 1));
    defs += '<pattern id="' + U('brick') + '" width="12" height="8" patternUnits="userSpaceOnUse">' +
      dot('K', 0, 3, 12, 1) + dot('K', 0, 7, 12, 1) + dot('K', 0, 0, 1, 3) + dot('K', 6, 4, 1, 3) + '</pattern>';
    defs += '<radialGradient id="' + U('vig') + '" cx=".5" cy=".46" r=".72">' + stop(.55, 'line', 0) + stop(1, 'line', .72) + '</radialGradient>';
    wall += fillRect(U('wall'), 0, 0, VW, 46) + fillRect(U('brick'), 0, 0, VW, 46, ' opacity=".22"');
    var fl = px();
    fl.rect(0, 46, VW, 9, 'f').rect(0, 46, VW, 1, 'F');
    [49, 52].forEach(function (y, r) {
      fl.rect(0, y, VW, 1, 'F');
      for (var x = (r ? 7 : 0); x < VW; x += 15) fl.rect(x, y - 2, 1, 2, 'F');
    });
    for (var x = 4; x < VW; x += 15) fl.rect(x, 53, 1, 2, 'F');
    floor += fl.svg();
    return { defs: defs, wall: wall, floor: floor, vig: fillRect(U('vig'), 0, 0, VW, VH) };
  }
  function beams() {
    var st = px();
    st.rect(0, 0, VW, 2, 'W').rect(0, 2, VW, 1, 'w');
    [24, 56, 86].forEach(function (x) { st.rect(x, 0, 3, 2, 'v'); });
    st.rect(106, 3, 4, 43, 'W').rect(106, 3, 1, 43, 'w');
    return st;
  }

  // Timber-framed cottage. Returns Px; window cells listed in o.windows.
  function cottage(p, x, y, w, h, o) {
    o = o || {};
    var rh = o.roof || Math.round(w * .42);
    p.rect(x, y, w, h, 'b');
    p.rect(x, y, w, 1, 'W').rect(x, y + h - 1, w, 1, 'W').rect(x, y, 1, h, 'W').rect(x + w - 1, y, 1, h, 'W');
    p.rect(x, y + Math.floor(h / 2), w, 1, 'W');
    for (var bx = x + 6; bx < x + w - 3; bx += 7) p.rect(bx, y, 1, h, 'W');
    p.poly([[x - 3, y + 1], [x + w + 3, y + 1], [x + w / 2 + 1.5, y - rh], [x + w / 2 - 1.5, y - rh]], 'r');
    for (var ry = y - rh + 2; ry < y; ry += 2) {
      for (var rx = x - 3; rx < x + w + 3; rx++) if (p.get(rx, ry) === 'r' && (rx + ry) % 4 !== 0) p.set(rx, ry, 'R');
    }
    p.rect(x - 3, y, w + 6, 1, 'W');
    if (o.door) p.rect(o.door, y + h - 8, 5, 8, 'W').rect(o.door + 1, y + h - 7, 3, 7, 'w').set(o.door + 3, y + h - 4, 'y');
    (o.windows || []).forEach(function (wx) {
      p.rect(wx[0], wx[1], 5, 4, 'W').rect(wx[0] + 1, wx[1] + 1, 3, 2, o.lit ? 'g' : 'z').set(wx[0] + 2, wx[1] + 1, 'W').set(wx[0] + 2, wx[1] + 2, 'W');
      p.rect(wx[0] - 1, wx[1] + 4, 7, 1, 'v');
    });
    return p;
  }

  /* ================================================================ MILL */
  function mill(state, U) {
    var work = state !== 'idle', o = outdoor(U, { ground: 42 }), s = '';
    s += o.back;
    s += px().add(tree(px(), 8, 42, 5)).add(tree(px(), 100, 42, 6)).outline('K', { noBottom: true }).svg();
    s += o.ground;
    // tower: tapered stone, wooden cap
    var t = px();
    var tower = px().poly([[58, 46], [78, 46], [75, 18], [61, 18]], 'b');
    tower.each(function (x, y) { t.set(x, y, (hash(x * 7 + y * 131) % 9 === 0) ? 'u' : (x > 72 ? 'j' : 't')); });
    for (var y = 22; y < 46; y += 5) for (var x = 58; x < 79; x++) if (t.has(x, y)) t.set(x, y, 'T');
    t.rect(64, 37, 7, 9, 'W').rect(65, 38, 5, 8, 'K').rect(64, 36, 7, 1, 'u');
    t.rect(70, 27, 3, 4, 'K').rect(70, 27, 3, 1, 'u');
    t.poly([[58, 19], [78, 19], [72, 10], [64, 10]], 'r');
    for (var ry = 12; ry < 19; ry += 2) for (x = 58; x < 79; x++) if (t.get(x, ry) === 'r' && (x + ry) % 4) t.set(x, ry, 'R');
    t.rect(57, 18, 23, 1, 'W');
    s += t.outline('K', { noBottom: true }).svg();
    // sacks by the door and a cart
    var sacks = px().spr(['.bb.', 'bbbb', 'bbbb', 'bbbb'], 79, 42).spr(['.bb.', 'bbbb', 'bbbb'], 82, 43).set(80, 42, 'W').set(83, 43, 'W');
    s += sacks.outline('K', { noBottom: true }).svg();
    var cart = px().rect(88, 40, 16, 3, 'w').rect(88, 40, 16, 1, 'v').rect(103, 38, 1, 3, 'W').line(87, 41, 83, 41, 'W');
    cart.spr(['.bb..bb.', 'bbbbbbbb'], 90, 38).disc(92, 45, 2.5, 'W').disc(100, 45, 2.5, 'W').set(92, 45, 'v').set(100, 45, 'v');
    s += cart.outline('K').svg();
    // sails: 4 frames over a quarter turn
    var sailFrame = function (ang) {
      var p = px(), cx = 68, cy = 15, R = 14;
      for (var k = 0; k < 4; k++) {
        var a = ang + k * Math.PI / 2, ux = Math.cos(a), uy = Math.sin(a), vx = -uy, vy = ux;
        var P = function (r, q) { return [cx + .5 + ux * r + vx * q, cy + .5 + uy * r + vy * q]; };
        var I = function (r, q) { var v = P(r, q); return [Math.floor(v[0]), Math.floor(v[1])]; };
        p.poly([P(5, .6), P(R, .6), P(R, 4.6), P(5, 4.6)], 'b');
        for (var r = 8; r < R; r += 4) { var A = I(r, 1), B = I(r, 4); p.line(A[0], A[1], B[0], B[1], 'W'); }
        var E = I(R, 4.2), F = I(5, 4.2); p.line(F[0], F[1], E[0], E[1], 'W');
        var S0 = I(1, 0), S1 = I(R + 1, 0); p.line(S0[0], S0[1], S1[0], S1[1], 'W');
      }
      p.disc(cx, cy, 1.6, 'W').set(cx, cy, 'v');
      return p.svg();
    };
    var frames = [0, 1, 2, 3].map(function (k) { return sailFrame(Math.PI / 4 + k * Math.PI / 8); });
    s += work ? cycle(frames, 1.2) : frames[0];
    if (work) {
      // miller carries a sack from the door to the cart and back
      // there with a sack on the shoulder, back empty-handed
      s += pace(70, 34, 4.8, function (pose, back) {
        return person(0, 0, { pose: pose, flip: back, cloth: 'b', clothD: 'u', hair: 'h', arm: back ? null : function (p) {
          p.spr(['.bb.', 'bbbb', 'bbbb'], 0, 1).set(1, 1, 'W').rect(3, 5, 2, 1, 's');
        } }).svg();
      });
      [[66, 38, 0], [68, 39, -.8], [67, 37, -1.6]].forEach(function (d) { s += at(d[0], d[1], an('a-steam', 2.4, d[2], dot('b'))); });
    } else {
      s += person(84, 33, { pose: 'sit', cloth: 'b', clothD: 'u', hair: 'h', arm: function (p) { p.rect(4, 5, 2, 1, 's').set(6, 4, 'W').set(6, 3, 'm'); } }).svg();
      s += at(91, 35, an('a-rise', 2.4, 0, dot('m'))) + at(91, 35, an('a-rise', 2.4, -1.2, dot('m')));
    }
    // wheat in the foreground, swaying
    var wheat = function (ph) {
      var p = px();
      for (var x = 1; x < 50; x += 2) {
        var hgt = 6 + hash(x * 5) % 3, tip = ((x >> 1) + ph) % 2;
        p.line(x, 54, x, 54 - hgt + 2, 'w').rect(x + tip, 54 - hgt, 1, 2, 'g').set(x + tip, 54 - hgt + 2, 'v');
      }
      return p.svg();
    };
    s += cycle([wheat(0), wheat(1)], 1.6);
    s += birds([[18, 12, 8, 0], [26, 16, 8, -3]]);
    s += o.vig;
    return { defs: o.defs, body: s };
  }

  /* ============================================================= SAWMILL */
  function sawmill(state, U) {
    var work = state !== 'idle', o = outdoor(U, { ground: 44, dirt: true, clouds: [[44, 4, 10, -2]] }), s = '';
    s += o.back;
    var trees = px();
    [6, 18, 96, 106].forEach(function (x, i) { tree(trees, x, 44, 5 + (i % 2)); });
    s += trees.outline('K', { noBottom: true }).svg();
    s += o.ground;
    // open shed: posts and a lean-to roof
    var sh = px();
    sh.rect(30, 14, 2, 32, 'W').rect(86, 10, 2, 36, 'W').rect(30, 14, 1, 32, 'w');
    sh.poly([[22, 14], [96, 6], [96, 11], [22, 19]], 'r');
    for (var x = 22; x < 97; x++) {
      var ry = 14 - (x - 22) * 8 / 74;
      if (x % 4) sh.set(x, Math.round(ry + 1.5), 'R');
      if ((x + 2) % 4) sh.set(x, Math.round(ry + 3.3), 'R');
    }
    sh.line(22, 19, 96, 11, 'W');
    s += sh.outline('K', { noBottom: true }).svg();
    // log pile and plank stack
    var pile = px();
    [[36, 41], [40, 41], [44, 41], [38, 37], [42, 37]].forEach(function (l) { pile.disc(l[0], l[1], 2.2, 'w').set(l[0], l[1], 'v').set(l[0] - 1, l[1] - 1, 'W'); });
    pile.rect(90, 35, 16, 2, 'v').rect(91, 37, 15, 2, 'w').rect(90, 39, 16, 2, 'v').rect(91, 41, 15, 2, 'w').rect(90, 43, 16, 2, 'v');
    s += pile.outline('K', { noBottom: true }).svg();
    // trestle with a log
    var tr = px();
    tr.line(52, 45, 56, 37, 'W').line(60, 45, 56, 37, 'W').line(72, 45, 76, 37, 'W').line(80, 45, 76, 37, 'W');
    tr.rect(48, 33, 34, 4, 'w').rect(48, 33, 34, 1, 'v').rect(48, 36, 34, 1, 'W');
    tr.rect(47, 33, 1, 4, 'v').set(47, 34, 'W').set(47, 35, 'w');
    s += tr.outline('K', { noBottom: true }).svg();
    var worker = { h: 'W', c: 'n', C: 'N', a: 'w', A: 'W' };
    if (work) {
      s += px().rect(66, 33, 1, 2, 'K').svg();     // kerf
      var frame = function (dx) {
        var p = px();
        limb(p, [92, 31], [88, 33], [82 + dx, 30], 'C', 'S');
        p.outline('K');
        var b = px().spr(SMITH, 85, 22, { map: worker });
        var f = px();
        limb(f, [93, 31], [88, 34], [81 + dx, 31], 'n', 's');
        // bow saw: blade crosses the log at x 66, frame above
        f.line(62 + dx, 32, 80 + dx, 32, 'l').line(64 + dx, 32, 66 + dx, 27, 'w').line(78 + dx, 32, 76 + dx, 27, 'w').line(66 + dx, 27, 76 + dx, 27, 'W');
        f.outline('K');
        return p.svg() + b.svg() + f.svg();
      };
      s += cycle([frame(0), frame(-3), frame(-6), frame(-3)], 1.2);
      [[66, 37, 0], [67, 37, -.4], [65, 37, -.8]].forEach(function (d) { s += at(d[0], d[1], an('a-fall', 1.2, d[2], dot(d[2] ? 'v' : 'g'))); });
      s += px().spr(['..v.', '.vgv', 'vgvv'], 64, 43).svg();
    } else {
      s += px().rect(40, 40, 6, 6, 'w').rect(40, 40, 6, 1, 'v').line(43, 39, 46, 34, 'W').rect(45, 33, 3, 2, 'l').outline('K', { noBottom: true }).svg();
      // dozing on the plank stack, legs dangling over its edge
      var sit = px().spr(SMITH.slice(0, 13), 92, 21, { map: worker });
      var legs = px().rect(86, 33, 9, 2, 'I').rect(86, 35, 2, 8, 'I').rect(84, 43, 4, 2, 'W');
      limb(legs, [99, 30], [96, 34], [91, 33], 'n', 's');
      legs.outline('K');
      s += legs.svg() + cycle([sit.svg(), sit.move(0, -1).svg()], 3);
      s += at(93, 16, an('a-z', 3.6, 0, glyph(ZSMALL))) + at(95, 14, an('a-z', 3.6, -1.8, glyph(ZSMALL)));
    }
    // falling leaves from the big trees
    [[98, 30, 0, 'n'], [10, 30, -1.7, 'L'], [104, 28, -3.1, 'v']].forEach(function (l) { s += at(l[0], l[1], an('a-fall', 4.8, l[2], dot(l[3]))); });
    s += birds([[50, 4, 9, -1]]);
    s += o.vig;
    return { defs: o.defs, body: s };
  }

  /* =============================================================== FIELD */
  function field(state, U) {
    var work = state !== 'idle', o = outdoor(U, { ground: 34 }), s = '';
    s += o.back + o.ground;
    // furrows of wheat at three depths, each row sways with its own phase
    var row = function (base, hgt, step, ph, c, tipC) {
      var p = px(), n = 0;
      for (var x = (base % 3); x < VW; x += step + (hash(x * 7 + base) % 3 === 0 ? 1 : 0), n++) {
        var r = hash(x * 3 + base * 11);
        if (r % 9 === 0) continue;
        var hh = hgt + r % 3 - 1, tip = ((n >> 1) + ph) % 2;
        p.line(x, base, x, base - hh + 2, c).rect(x + tip, base - hh, 1, 2, r % 4 ? tipC : 'v');
        if (r % 5 === 0) p.set(x - 1, base - 2, c);
      }
      return p.svg();
    };
    s += px().rect(0, 36, VW, 1, 'N').rect(0, 42, VW, 1, 'N').svg();
    s += '<g opacity=".8">' + cycle([row(38, 4, 2, 0, 'w', 'v'), row(38, 4, 2, 1, 'w', 'v')], 2, 0) + '</g>';
    s += cycle([row(44, 6, 2, 0, 'v', 'g'), row(44, 6, 2, 1, 'v', 'g')], 2, -.5);
    // scarecrow
    var sc = px().rect(20, 22, 1, 22, 'W').rect(14, 27, 13, 1, 'W').rect(18, 26, 5, 8, 'a').rect(18, 26, 5, 1, 'A');
    sc.rect(18, 20, 5, 5, 'v').rect(17, 19, 7, 2, 'W').rect(18, 18, 5, 1, 'W').set(19, 22, 'K').set(21, 22, 'K').rect(14, 28, 2, 2, 'v').rect(25, 28, 2, 2, 'v');
    s += sc.outline('K', { noBottom: true }).svg();
    var crow = function (dy) { return px().spr(['.KK.', 'KKKy', 'KKK.', '.K.K'], 0, dy).svg(); };
    s += at(23, 14, cycle([crow(0), crow(0), crow(-1)], 2.4, -.4));
    if (work) {
      // farmer with a scythe: wind-up, mid, sweep
      var mower = function (snath, blade, hands) {
        return person(0, 0, { pose: 'stand', cloth: 'c', hat: 'v', arm: function (p) {
          p.line(snath[0], snath[1], snath[2], snath[3], 'w').line(blade[0], blade[1], blade[2], blade[3], 'l');
          p.rect(hands[0], hands[1], 1, 1, 's').rect(hands[2], hands[3], 1, 1, 's');
        } }).svg();
      };
      var F1 = mower([4, 4, -2, 11], [-2, 11, -6, 10], [3, 5, 1, 8]);
      var F2 = mower([4, 4, 5, 11], [5, 11, 1, 11], [4, 5, 4, 8]);
      var F3 = mower([3, 4, 10, 10], [10, 10, 7, 11], [5, 6, 7, 8]);
      s += at(60, 36, cycle([F1, F1, F2, F3, F3, F2], 1.8));
      s += px().spr(['.v.v.', 'vvgvv', '.WWW.', 'vvvvv'], 44, 41).spr(['.v.v', 'vgvv', '.WW.', 'vvvv'], 36, 42).outline('K', { noBottom: true }).svg();
      [[68, 46, 0], [70, 45, -.9]].forEach(function (d) { s += at(d[0], d[1], an('a-steam', 1.8, d[2], dot('g'))); });
    } else {
      [[56, 30, 0], [80, 26, -2]].forEach(function (b) { s += at(b[0], b[1], an('a-firefly', 4, b[1] / 10, cycle([dot('x'), dot('b')], .3))); });
      s += person(78, 34, { pose: 'sit', cloth: 'c', hat: 'v', arm: function (p) { p.rect(4, 5, 2, 1, 's').rect(6, 2, 1, 4, 'w'); } }).svg();
      s += at(82, 30, an('a-z', 3.6, -1, glyph(ZSMALL)));
    }
    // front row of wheat over everyone's feet
    s += cycle([row(54, 8, 2, 0, 'v', 'g'), row(54, 8, 2, 1, 'v', 'g')], 2, -1);
    s += birds([[60, 8, 10, -2], [66, 11, 10, -5]]);
    s += o.vig;
    return { defs: o.defs, body: s };
  }

  /* =============================================================== HOUSE */
  function house(state, U) {
    var night = state === 'night', o = outdoor(U, { ground: 44, night: night }), s = '';
    o.defs += radial(U('win'), 55, 38, 30, stop(0, 'glow', .55) + stop(1, 'glow', 0));
    s += o.back;
    s += px().add(tree(px(), 10, 44, 6)).add(tree(px(), 98, 44, 5)).outline('K', { noBottom: true }).svg();
    s += o.ground;
    // fence and path
    var fe = px();
    for (var x = 2; x < 30; x += 4) fe.rect(x, 39, 1, 6, 'w').set(x, 38, 'v');
    for (x = 84; x < 110; x += 4) fe.rect(x, 39, 1, 6, 'w').set(x, 38, 'v');
    fe.rect(0, 41, 30, 1, 'W').rect(84, 41, 26, 1, 'W');
    s += fe.svg();
    s += px().poly([[52, 45], [58, 45], [62, 55], [48, 55]], 'f').svg();
    // the cottage
    var c = px();
    c.rect(66, 8, 4, 10, 't').rect(66, 8, 4, 1, 'u').rect(65, 7, 6, 1, 'j');
    cottage(c, 36, 25, 38, 20, { door: 53, windows: [[40, 29], [65, 29], [40, 37], [65, 37]], lit: night, roof: 15 });
    s += c.outline('K', { noBottom: true }).svg();
    // chimney smoke
    [[67, 5, 0], [68, 4, -1], [67, 5, -2]].forEach(function (p, i) { s += at(p[0], p[1], an('a-puff', 3, p[2], dot('m', 0, 0, 2 - i % 2, 2 - i % 2))); });
    if (!night) {
      // washing line with flapping cloth
      var lineP = px().rect(80, 30, 1, 15, 'W').rect(104, 30, 1, 15, 'W').line(80, 31, 104, 31, 'K');
      s += lineP.svg();
      var wash = function (f) {
        var p = px().rect(84, 32, 4, 5 - f, 'c').rect(90, 32, 5, 4 + f, 'b').rect(97, 32, 4, 5 - f, 'y');
        p.set(84 + 3 * f, 37 - f, 'c').set(94 - f, 36 + f, 'b');
        return p.svg();
      };
      s += cycle([wash(0), wash(1)], 1.2);
      // hens pecking
      var hen = function (peck) {
        return px().spr(peck ? ['....', '.xx.', 'xxxxe', '.KK.'] : ['..xe', '.xxx', 'xxxx.', '.KK.'], 0, 0).outline('K', { noBottom: true }).svg();
      };
      s += at(24, 47, cycle([hen(0), hen(1), hen(0), hen(0)], 2.4)) + at(31, 49, cycle([hen(1), hen(0), hen(0)], 1.8, -.4));
      // flowers by the door
      s += px().set(47, 43, 'y').set(49, 42, 'e').set(51, 43, 'y').set(59, 43, 'e').set(61, 42, 'y').rect(46, 44, 7, 1, 'N').rect(58, 44, 7, 1, 'N').svg();
      s += birds([[20, 14, 9, 0], [27, 10, 9, -4]]);
      s += o.vig;
    } else {
      s += o.tint;
      // lit windows glow over the tint, flickering
      var lit = px();
      [[40, 29], [65, 29], [40, 37], [65, 37]].forEach(function (w) { lit.rect(w[0] + 1, w[1] + 1, 3, 2, 'g').set(w[0] + 2, w[1] + 1, 'W').set(w[0] + 2, w[1] + 2, 'W'); });
      s += an('a-flick', 1.4, 0, fillRect(U('win'), 20, 18, 70, 37) + lit.svg());
      s += px().rect(54, 38, 3, 1, 'g').svg();
      [[20, 40, 0], [88, 36, -1.3], [34, 47, -2.6], [96, 46, -.7], [76, 42, -3.3]].forEach(function (f) {
        s += at(f[0], f[1], an('a-firefly', 4, f[2], dot('g')));
      });
      // cat on the roof ridge
      s += px().spr(['K.K..', 'KKK..', 'KKKKK', '.K.K.'], 46, 7).svg();
      s += o.vig;
    }
    return { defs: o.defs, body: s };
  }

  /* ============================================================ BARRACKS */
  function barracks(state, U) {
    var drill = state !== 'idle', o = outdoor(U, { ground: 38, dirt: true, clouds: [[50, 3, 10, -4]] }), s = '';
    s += o.back;
    // palisade
    var pal = px();
    for (var x = 40; x < VW; x += 3) { var hh = 15 + hash(x) % 3; pal.rect(x, 38 - hh, 3, hh, 'w').set(x + 1, 38 - hh - 1, 'w').rect(x, 38 - hh, 1, hh, 'v').rect(x + 2, 38 - hh, 1, hh, 'W'); }
    pal.rect(40, 27, 70, 1, 'W');
    s += pal.outline('K', { noBottom: true }).svg();
    // barracks hall at the left
    var b = px();
    cottage(b, 2, 20, 34, 18, { door: 16, windows: [[5, 25], [27, 25]], roof: 10 });
    b.rect(18, 1, 1, 10, 'W');
    s += b.outline('K', { noBottom: true }).svg();
    s += cycle(flagFrames(19, 2, 8, 5, 3, 'c', 'C'), .9);
    s += o.ground;
    // training dummies
    var dummy = function (lean) {
      var p = px().rect(97, 30, 1, 16, 'W').rect(93 + lean, 28, 9, 2, 'W');
      p.rect(95 + lean, 30, 5, 8, 'v').rect(95 + lean, 30, 5, 1, 'w').set(97 + lean, 33, 'w').rect(96 + lean, 25, 3, 3, 'b').set(97 + lean, 26, 'K');
      return p.outline('K', { noBottom: true }).svg();
    };
    if (drill) {
      s += cycle([dummy(0), dummy(1)], 1.2, -.6);
      var soldier = function (thrust) {
        return person(0, 0, { pose: thrust ? 'walk1' : 'stand', helmet: true, cloth: 'c', arm: function (p) {
          if (thrust) p.line(1, 6, 13, 6, 'w').set(14, 6, 'l').set(15, 6, 'l').rect(4, 5, 3, 1, 's');
          else p.line(4, -4, 4, 9, 'w').set(4, -5, 'l').set(4, -6, 'l').rect(4, 6, 1, 1, 's');
          p.rect(0, 5, 2, 3, 'y');
        } }).svg();
      };
      [[48, 35], [64, 35], [80, 35]].forEach(function (pos, i) {
        s += at(pos[0], pos[1], cycle([soldier(0), soldier(1)], 1.2));
        s += at(pos[0] + 1, pos[1] + 11, an('a-dust', 1.2, 0, dot('H', 0, 0, 2, 1)));
      });
      var sarge = function (up) {
        return person(0, 0, { cloth: 'a', beard: true, hat: 'y', arm: function (p) { if (up) p.line(4, 5, 6, 1, 's'); else p.rect(4, 5, 1, 3, 's'); } }).svg();
      };
      s += at(36, 34, cycle([sarge(1), sarge(0)], 1.2));
    } else {
      s += dummy(0);
      // campfire with resting soldiers
      var fire = function (f) { return px().spr(FLAME[f].slice(2), 64, 40).svg(); };
      s += px().rect(62, 45, 9, 1, 'W').set(63, 44, 'W').set(69, 44, 'W').svg();
      s += cycle([fire(0), fire(1), fire(2)], .5);
      s += at(65, 38, an('a-puff', 3, 0, dot('m'))) + at(67, 38, an('a-puff', 3, -1.5, dot('m')));
      s += person(52, 36, { pose: 'sit', helmet: true, cloth: 'c' }).svg();
      s += person(75, 36, { pose: 'sit', helmet: true, cloth: 'c', flip: true }).svg();
      s += px().line(47, 34, 51, 46, 'w').set(46, 33, 'l').svg();
      // guard paces by the gate
      s += pace(84, 35, 6, function (pose, back) {
        return person(0, 0, { pose: pose, flip: back, helmet: true, cloth: 'c', arm: function (p) { p.line(4, -4, 4, 9, 'w').set(4, -5, 'l').rect(4, 6, 1, 1, 's'); } }).svg();
      });
    }
    s += o.vig;
    return { defs: o.defs, body: s };
  }

  /* ================================================================ HALL */
  function hall(state, U) {
    var o = outdoor(U, { ground: 42 }), s = '';
    s += o.back;
    s += px().add(tree(px(), 6, 42, 5)).add(tree(px(), 104, 42, 5)).outline('K', { noBottom: true }).svg();
    s += o.ground;
    // plaza
    var pl = px().rect(0, 45, VW, 10, 'j');
    for (var y = 45; y < VW; y += 3) for (var x = (y % 2) * 2; x < VW; x += 5) pl.rect(x, y, 4, 2, 'u');
    s += pl.svg();
    // the hall: stone ground floor, timber upper floor, tower
    var h = px();
    masonry(h, 28, 30, 54, 15, { seed: 5, course: 3, brick: 6 });
    cottage(h, 30, 19, 50, 11, { windows: [[34, 22], [46, 22], [60, 22], [72, 22]], roof: 8 });
    h.rect(49, 34, 12, 11, 'W').rect(50, 35, 10, 10, 'w').rect(54, 35, 1, 10, 'W').set(53, 40, 'y').set(56, 40, 'y');
    h.rect(48, 33, 14, 1, 'u').rect(46, 45, 18, 1, 'u');
    // bell tower over the ridge
    masonry(h, 51, 6, 9, 13, { seed: 9, course: 3, brick: 5 });
    h.rect(53, 9, 5, 5, 'K').rect(54, 10, 3, 4, 'y').set(55, 10, 'K').rect(50, 6, 11, 1, 'u');
    h.poly([[49, 6], [62, 6], [56, 0], [55, 0]], 'r');
    for (var ry = 2; ry < 6; ry += 2) for (var rx = 49; rx < 62; rx++) if (h.get(rx, ry) === 'r' && rx % 3) h.set(rx, ry, 'R');
    // banners on the facade
    [32, 74].forEach(function (bx) { h.rect(bx, 31, 4, 9, 'c').rect(bx, 31, 4, 1, 'y').set(bx + 1, 35, 'y').set(bx + 2, 35, 'y').set(bx, 40, 'c').set(bx + 3, 40, 'c'); });
    s += h.outline('K', { noBottom: true }).svg();
    s += px().rect(55, -3, 1, 1, 'W').svg();
    // well
    var w = px().rect(8, 38, 9, 7, 't').rect(8, 38, 9, 1, 'u').rect(9, 30, 1, 8, 'W').rect(15, 30, 1, 8, 'W').poly([[6, 31], [19, 31], [12.5, 26]], 'r').rect(10, 32, 5, 1, 'W');
    s += w.outline('K', { noBottom: true }).svg();
    s += an('a-bob', 2, 0, px().rect(12, 34, 2, 2, 'w').set(12, 33, 'K').svg());
    // town flag on a tall pole by the hall
    s += px().rect(88, 12, 1, 33, 'W').rect(87, 44, 3, 1, 'W').set(88, 11, 'y').outline('K', { noBottom: true }).svg();
    s += cycle(flagFrames(89, 12, 10, 6, 3, 'y', 'Y'), .9);
    // townsfolk crossing the plaza
    var walker = function (opts) { return cycle([person(0, 0, Object.assign({ pose: 'walk1' }, opts)).svg(), person(0, 0, Object.assign({ pose: 'walk2' }, opts)).svg()], .5); };
    s += at(20, 42, an('a-walk', 8, 0, walker({ cloth: 'c' })));
    s += at(60, 43, an('a-walk', 8, -4, walker({ cloth: 'a', hair: 'W', apron: 'b' })));
    s += at(84, 41, '<g transform="translate(6 0) scale(-1 1)">' + an('a-walk', 10, -2, walker({ cloth: 'n', clothD: 'N', hat: 'y' })) + '</g>');
    // pigeons
    var pig = function (dy) { return px().spr(['.l.', 'lll', '.K.'], 0, dy).svg(); };
    s += at(40, 50, an('a-hop', 3, 0, pig(0))) + at(70, 51, an('a-hop', 3.6, -1.3, pig(0)));
    s += birds([[16, 10, 9, -2]]);
    s += o.vig;
    return { defs: o.defs, body: s };
  }

  /* =========================================================== CONSTRUCT */
  function construct(state, U, opts) {
    var p100 = Math.max(0, Math.min(100, opts.progress == null ? 60 : opts.progress));
    var o = outdoor(U, { ground: 44, dirt: true, clouds: [[20, 5, 10, -1]] }), s = '';
    s += o.back + o.ground;
    var base = 45, full = 22, built = Math.round(full * Math.min(p100, 80) / 80);
    // planned outline (ghost) of the walls
    s += '<g opacity=".25">' + px().rect(34, base - full, 1, full, 'x').rect(78, base - full, 1, full, 'x').rect(34, base - full, 45, 1, 'x').svg() + '</g>';
    // walls up to the current height
    var wl = px();
    if (built > 0) masonry(wl, 34, base - built, 45, built, { seed: 4, course: 3, brick: 6 });
    if (built > 4) wl.rect(52, base - Math.min(built, 9), 7, Math.min(built, 9), 'K');
    if (p100 > 80) {
      var rh = Math.round(14 * (p100 - 80) / 20);
      wl.poly([[31, base - full + 1], [82, base - full + 1], [56.5, base - full - rh]], p100 >= 100 ? 'r' : 'w');
      if (p100 < 100) for (var x = 34; x < 80; x += 4) wl.line(x, base - full, 56, base - full - rh, 'W');
    }
    s += wl.outline('K', { noBottom: true }).svg();
    // scaffolding around the walls
    var sc = px(), top = base - built;
    [30, 56, 82].forEach(function (x) { sc.rect(x, Math.min(top - 6, 30), 1, base - Math.min(top - 6, 30), 'W'); });
    for (var ly = base - 7; ly >= top - 4 && ly > 16; ly -= 8) sc.rect(28, ly, 57, 1, 'v').rect(28, ly + 1, 57, 1, 'W');
    s += sc.svg();
    // builder hammering on the top course
    if (p100 < 100) {
      var bx = 60, by = Math.max(top - 12, 10);
      var hammer = function (up) {
        return person(0, 0, { cloth: 'a', hat: 'v', arm: function (p) {
          if (up) p.line(4, 5, 6, 1, 's').rect(6, -1, 3, 2, 'i').line(6, 1, 6, 0, 'w');
          else p.line(4, 5, 7, 7, 's').rect(8, 7, 2, 2, 'i');
        } }).svg();
      };
      s += at(bx, by, cycle([hammer(1), hammer(0)], .8));
      s += at(bx + 9, by + 9, an('a-dust', .8, 0, dot('b')) + an('a-dust', .8, -.05, dot('b', 1, -1)));
      // A-frame derrick: winch at the foot, boom to a pulley over the wall
      var cr = px().line(12, 45, 18, 20, 'W', 2).line(24, 45, 18, 20, 'W', 2).line(14, 37, 23, 37, 'W');
      cr.line(19, 21, 37, 11, 'w', 2).disc(19, 41, 2.6, 'w').line(17, 41, 21, 41, 'W').line(19, 39, 19, 43, 'W');
      s += cr.outline('K', { noBottom: true }).svg();
      s += px().line(21, 40, 37, 13, 'K').disc(38, 12, 1.6, 'i').set(38, 12, 'l').svg();
      o.defs += '<clipPath id="' + U('rope') + '"><rect x="0" y="13" width="' + VW + '" height="42"/></clipPath>';
      var load = px().rect(38, 14, 1, 25, 'K').rect(36, 39, 5, 4, 't').rect(36, 39, 5, 1, 'u').set(39, 41, 'j').outline('K', { noBottom: true });
      s += '<g clip-path="url(#' + U('rope') + ')">' + an('a-lift', 4, 0, load.svg()) + '</g>';
    } else {
      // topping-out: flag on the ridge, builders cheering by the door
      s += cycle(flagFrames(57, 8, 7, 4, 3, 'y', 'Y'), .9) + px().rect(56, 7, 1, 10, 'W').svg();
      var cheer = function (up) {
        return person(0, 0, { cloth: 'a', hat: 'v', arm: function (p) { if (up) p.line(4, 5, 6, 1, 's').set(6, 0, 's'); else p.line(4, 5, 6, 3, 's'); } }).svg();
      };
      s += at(42, 34, cycle([cheer(1), cheer(0)], .6)) + at(64, 34, cycle([cheer(0), cheer(1)], .7));
      s += at(48, 30, an('a-z', 2.4, 0, dot('y'))) + at(61, 29, an('a-zl', 2.4, -1.2, dot('g')));
    }
    // labourer carrying a plank
    s += pace(84, 33, 6, function (pose, back) {
      return person(0, 0, { pose: pose, flip: back, cloth: 'c', arm: function (p) { p.rect(-3, 3, 12, 1, 'v').rect(3, 4, 1, 2, 's'); } }).svg();
    });
    // material piles
    s += px().rect(1, 41, 9, 4, 't').rect(2, 38, 6, 3, 't').rect(1, 41, 9, 1, 'u').rect(2, 38, 6, 1, 'u').set(5, 42, 'j').rect(92, 42, 16, 1, 'v').rect(93, 43, 15, 1, 'w').rect(92, 44, 16, 1, 'v').outline('K', { noBottom: true }).svg();
    s += o.vig;
    return { defs: o.defs, body: s };
  }

  /* ============================================================== BAKERY */
  function bakery(state, U) {
    var work = state !== 'idle', r = room(U), s = '', defs = r.defs;
    defs += radial(U('oglow'), 20, 38, 50, stop(0, 'glow', .5) + stop(.4, 'ember', .18) + stop(1, 'ember', 0));
    s += r.wall;
    s += an('a-flick', 1.4, 0, '<g opacity="' + (work ? .9 : .45) + '">' + fillRect(U('oglow'), 0, 0, VW, VH) + '</g>');
    s += beams().outline('K').svg();
    // dome oven
    var ov = px(), dome = px().disc(20, 33, 16, 'x').rect(4, 33, 33, 13, 'x');
    var mas = masonry(px(), 2, 16, 37, 30, { seed: 12, course: 3, brick: 5 });
    dome.each(function (x, y) { ov.set(x, y, mas.get(x, y) || 't'); });
    ov.rect(17, 3, 6, 15, 't').rect(17, 3, 1, 15, 'u').rect(16, 3, 8, 1, 'j');
    ov.rect(2, 44, 37, 2, 'j').rect(2, 44, 37, 1, 'u');
    ov.outline('K', { noBottom: true });
    [[16, 30, 9], [14, 31, 13], [13, 32, 15]].forEach(function (m) { ov.rect(m[0], m[1], m[2], 1, 'K'); });  // [x, y, w] arch rows
    ov.rect(13, 33, 15, 9, 'K').rect(13, 39, 15, 3, work ? 'E' : 'K');
    s += ov.svg();
    var coals = function (sd) { var p = px(); for (var x = 14; x < 27; x++) p.set(x, 41, ['e', 'E', 'g', 'e'][hash(sd + x * 5) % 4]); return p.svg(); };
    s += cycle([coals(3), coals(8)], work ? .8 : 2.4);
    if (work) [[15, .5, 0], [20, .6, -.2]].forEach(function (f) {
      s += cycle(FLAME.map(function (rows) { return px().spr(rows.slice(2), f[0], 36).svg(); }), f[1], f[2]);
    });
    // loaves baking inside the mouth (on the hearth)
    s += px().spr(['.vvv.', 'vgvvv'], 21, 40).svg();
    s += r.floor;
    // shelves with loaves
    var sh = px();
    [16, 25].forEach(function (y, i) {
      sh.rect(76, y, 28, 1, 'v').rect(76, y + 1, 28, 1, 'W');
      for (var x = 78 + i * 2; x < 101; x += 6) sh.spr(['.www.', 'wvgvw', 'wwwww'], x, y - 3);
    });
    s += sh.outline('K').svg();
    [[81, 11, 0], [93, 11, -1.2], [87, 20, -.6], [99, 20, -1.8]].forEach(function (d) { s += at(d[0], d[1], an('a-steam', 2.4, d[2], dot('x'))); });
    // flour sack and table
    s += px().spr(['.bb..', '.WW..', 'bbbbu', 'bbbbu', 'bbbbu', 'bbbyu', 'bbbbu', 'bbbuu'], 44, 38).outline('K', { noBottom: true }).svg();
    var tb = px().rect(50, 34, 30, 2, 'w').rect(50, 34, 30, 1, 'v').rect(52, 36, 2, 10, 'W').rect(76, 36, 2, 10, 'W').rect(54, 41, 22, 1, 'W');
    tb.rect(54, 33, 6, 1, 'b').set(56, 32, 'b');                  // flour heap
    tb.rect(60, 32, 6, 1, 'w').set(59, 32, 'W').set(66, 32, 'W'); // rolling pin
    s += tb.outline('K', { noBottom: true }).svg();
    var baker = { h: 'W', a: 'b', A: 'u', c: 'c', C: 'C' };
    var ox = 77, oy = 22;
    var cap = px().rect(ox + 3, oy - 2, 7, 3, 'b').rect(ox + 4, oy - 3, 5, 1, 'b').outline('K');
    var body = px().spr(SMITH, ox, oy, { map: baker });
    if (work) {
      var knead = function (press) {
        var p = px();
        limb(p, [83, 31], [79, 34], [73, press ? 32 : 30], 'C', 'S');
        p.outline('K');
        var d = press ? px().rect(67, 32, 9, 2, 'b').rect(68, 31, 7, 1, 'b') : px().rect(68, 30, 6, 3, 'b').rect(69, 29, 4, 1, 'b');
        var f = px();
        limb(f, [85, 31], [80, 35], [72, press ? 31 : 29], 'c', 's');
        f.outline('K');
        return d.outline('K', { noBottom: true }).svg() + p.svg() + body.svg() + cap.svg() + f.svg();
      };
      s += cycle([knead(0), knead(1)], 1);
      s += at(70, 30, an('a-dust', 1, 0, dot('b')) + an('a-dust', 1, -.1, dot('b', 4, 0)));
    } else {
      var rest = function (dy) {
        var p = px().add(body).add(cap).move(0, 0);
        var f = px(); limb(f, [85, 31], [82, 34], [80, 32], 'c', 's'); f.rect(78, 30, 2, 2, 'b');
        f.outline('K');
        return '<g transform="translate(0 ' + dy + ')">' + p.svg() + '</g>' + f.svg();
      };
      s += cycle([rest(0), rest(0), rest(-1)], 3);
      s += px().spr(['.K.K.........', 'KvKvK..KKKK..', 'KvvvKKKvvvvK.', 'KvKvvvvvvwvvK', 'KvvvvvvvvvwvK', '.KKKKKKKKKKK.'], 30, 40).svg();
      s += at(79, 27, an('a-steam', 2.4, 0, dot('x')));
    }
    s += r.vig;
    return { defs: defs, body: s };
  }

  /* ============================================================ registry */
  var SCENES = {
    forge: { states: ['sword', 'bow', 'sleep'], draw: forge },
    mill: { states: ['work', 'idle'], draw: mill },
    sawmill: { states: ['work', 'idle'], draw: sawmill },
    field: { states: ['work', 'idle'], draw: field },
    house: { states: ['day', 'night'], draw: house },
    barracks: { states: ['drill', 'idle'], draw: barracks },
    hall: { states: ['idle'], draw: hall },
    construct: { states: ['progress'], draw: construct },
    bakery: { states: ['work', 'idle'], draw: bakery }
  };

  var uid = 0;
  function renderScene(id, state, opts) {
    var sc = SCENES[id];
    if (!sc) return '';
    var st = sc.states.indexOf(state) >= 0 ? state : sc.states[0];
    var pre = 'sc' + (++uid) + '-';
    var out = sc.draw(st, function (n) { return pre + n; }, opts || {});
    return '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ' + VW + ' ' + VH +
      '" preserveAspectRatio="xMidYMid slice" shape-rendering="crispEdges" role="img" aria-label="' + id + ': ' + st + '">' +
      '<defs>' + out.defs + '</defs>' + out.body + '</svg>';
  }

  function progressOf(el) {
    var v = el.getAttribute('data-progress');
    if (v == null || v === '') v = getComputedStyle(el).getPropertyValue('--p');
    v = parseFloat(v);
    return isFinite(v) ? Math.max(0, Math.min(100, v)) : 60;
  }

  function renderOne(el) {
    var sp = el.getAttribute('data-speed');
    // 0.5 / 1 / 2 are handled in CSS; any other positive number goes inline.
    if (sp && !/^(0\.5|1|2)$/.test(sp) && isFinite(+sp) && +sp > 0 && el.style.getPropertyValue('--sc-speed') !== sp) el.style.setProperty('--sc-speed', sp);
    el.__scProgress = progressOf(el);
    el.innerHTML = renderScene(el.getAttribute('data-scene'), el.getAttribute('data-state'), { progress: el.__scProgress });
  }

  function renderScenes(root) {
    (root || document).querySelectorAll('.scene[data-scene]').forEach(renderOne);
  }

  // Re-render when scene/state/progress change (also --p set via style).
  var observer = typeof MutationObserver !== 'undefined' ? new MutationObserver(function (list) {
    var seen = new Set();
    list.forEach(function (m) {
      var el = m.target;
      if (seen.has(el) || !(el.matches && el.matches('.scene[data-scene]'))) return;
      if (m.attributeName === 'style' && progressOf(el) === el.__scProgress) return;
      seen.add(el);
      renderOne(el);
    });
  }) : null;
  function watch(root) {
    if (!observer) return;
    (root || document).querySelectorAll('.scene[data-scene]').forEach(function (el) {
      observer.observe(el, { attributes: true, attributeFilter: ['data-scene', 'data-state', 'data-progress', 'style'] });
    });
  }

  window.renderScene = renderScene;
  window.renderScenes = function (root) { renderScenes(root); watch(root); };
  window.SCENE_LIST = function () {
    var o = {};
    Object.keys(SCENES).forEach(function (k) { o[k] = SCENES[k].states.slice(); });
    return o;
  };

  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', function () { window.renderScenes(); });
  else window.renderScenes();
})();
