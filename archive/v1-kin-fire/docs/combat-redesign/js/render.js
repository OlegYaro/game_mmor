/* Combat redesign prototypes: pixel-art isometric renderer (tile 32x16, 8 px per height level, integer zoom).
 * Everything is drawn into a low-res buffer in world pixels and scaled up without smoothing.
 */
(function (root) {
'use strict';
const CR = root.CR = root.CR || {};
const K = CR.K, hyp = CR.hyp, hash2 = CR.hash2;

const PAL = {
  grass: ['#5c9a3b', '#62a140', '#58953a', '#67a645', '#5f9d3d'], grassDark: '#4b8433', grassLight: '#79b550', grassTuft: '#457c2f',
  flowers: ['#ead26a', '#dc6f8e', '#f3f0e4', '#8fb8ea'],
  dirt: ['#9a7a4c', '#957447', '#a07f50'], dirtDark: '#7d6140', dirtLight: '#b3915f', yard: ['#8d7650', '#88714b', '#937b54'],
  log: '#8a5a32', logDark: '#64401f', logLight: '#ab7642', logEdge: '#4a2e17', plank: '#9b6a3b', plankDark: '#734d2a',
  iron: '#4b4f57', ironLight: '#7d838d', stone: '#9b978e', stoneDark: '#6f6b64', stoneLight: '#bdb8ad',
  thatch: '#b38d4d', thatchDark: '#8a6a35', thatchLight: '#d0ab66', hide: '#9a7a58', hideDark: '#76593d',
  leaf: ['#2f6a2e', '#3c8338', '#58a548'], leafDark: '#24532a', trunk: '#5a3a22',
  skin: '#e2b48a', skinDark: '#b98762', orc: '#6f9a3a', orcDark: '#4e7228', orcLight: '#8db54f',
  steel: '#b9c1ca', steelDark: '#7c8794', leather: '#6b4a2e', leatherDark: '#4d3420', pants: '#3a3a46', boot: '#2a2018',
  blood: '#a3202a', bloodDark: '#6e1218', gold: '#f0d48a', goldDark: '#b48d3e', shadow: 'rgba(10,14,8,0.28)'
};
CR.PAL = PAL;

function shade(hex, f) {
  const n = parseInt(hex.slice(1), 16);
  let r = (n >> 16) & 255, g = (n >> 8) & 255, b = n & 255;
  if (f < 0) { r *= 1 + f; g *= 1 + f; b *= 1 + f; } else { r += (255 - r) * f; g += (255 - g) * f; b += (255 - b) * f; }
  return '#' + ((1 << 24) | (Math.round(r) << 16) | (Math.round(g) << 8) | Math.round(b)).toString(16).slice(1);
}
CR.shade = shade;

class Renderer {
  constructor(canvas, battle) {
    this.cv = canvas; this.ctx = canvas.getContext('2d');
    this.buf = document.createElement('canvas'); this.bx = this.buf.getContext('2d');
    this.zoom = 2; this.cx = 0; this.cy = 0; this.shake = 0;
    this.parts = []; this.floaters = []; this.dying = []; this.falling = [];
    this.time = 0; this.alpha = 0;
    this.groundHook = null; this.worldHook = null; this.screenHook = null;
    this.selected = new Set(); this.hoverReg = null; this.showBanners = true;
    this.setBattle(battle);
    this.resize();
  }
  setBattle(b) {
    this.b = b;
    this.OX = b.H * 16 + 16; this.OY = 64;
    this.WW = (b.W + b.H) * 16 + 32; this.WH = (b.W + b.H) * 8 + 128;
    this.terrain = document.createElement('canvas'); this.terrain.width = this.WW; this.terrain.height = this.WH;
    this.decal = document.createElement('canvas'); this.decal.width = this.WW; this.decal.height = this.WH;
    this.dx = this.decal.getContext('2d');
    this.parts = []; this.floaters = []; this.dying = []; this.falling = [];
    this.drawTerrain();
    this.trees = [];
    for (let c = 0; c < b.N; c++) if (b.terrain[c] >= 2) this.trees.push(c);
  }
  resize() {
    this.dpr = Math.max(1, Math.round(root.devicePixelRatio || 1));
    const w = this.cv.clientWidth || root.innerWidth, h = this.cv.clientHeight || root.innerHeight;
    this.cssW = w; this.cssH = h;
    this.cv.width = w * this.dpr; this.cv.height = h * this.dpr;
    this.fitBuffer();
  }
  fitBuffer() {
    this.bw = Math.ceil(this.cssW / this.zoom) + 2; this.bh = Math.ceil(this.cssH / this.zoom) + 2;
    this.buf.width = this.bw; this.buf.height = this.bh;
  }
  setZoom(z, sx, sy) {
    z = Math.max(1, Math.min(4, z));
    if (z === this.zoom) return;
    if (sx != null) { const w = this.s2w(sx, sy); this.zoom = z; this.fitBuffer(); const w2 = this.s2w(sx, sy); this.cx += w.x - w2.x; this.cy += w.y - w2.y; }
    else { this.zoom = z; this.fitBuffer(); }
  }
  // world pixel of a tile point
  wx(x, y) { return this.OX + (x - y) * 16; }
  wy(x, y, z) { return this.OY + (x + y) * 8 - (z || 0); }
  view() { return { L: Math.round(this.cx - this.bw / 2), T: Math.round(this.cy - this.bh / 2) }; }
  w2s(x, y, z) { const v = this.view(); return { x: (this.wx(x, y) - v.L) * this.zoom, y: (this.wy(x, y, z) - v.T) * this.zoom }; }
  s2w(sx, sy) { const v = this.view(); return { x: v.L + sx / this.zoom, y: v.T + sy / this.zoom }; }
  s2tile(sx, sy, z) {
    const w = this.s2w(sx, sy); const a = (w.x - this.OX) / 16, bb = (w.y + (z || 0) - this.OY) / 8;
    return { x: (a + bb) / 2, y: (bb - a) / 2 };
  }
  centerOn(x, y) { this.cx = this.wx(x, y); this.cy = this.wy(x, y, 0); }
  clampCam() { this.cx = Math.max(0, Math.min(this.WW, this.cx)); this.cy = Math.max(0, Math.min(this.WH, this.cy)); }

  // ------------------------------------------------------------ terrain
  diamond(ctx, tx, ty, color) {
    ctx.fillStyle = color;
    for (let r = 0; r < 16; r++) { const hw = r < 8 ? 2 * (r + 1) : 2 * (16 - r); ctx.fillRect(tx - hw, ty + r, hw * 2, 1); }
  }
  drawTerrain() {
    const b = this.b, ctx = this.terrain.getContext('2d');
    ctx.fillStyle = PAL.grass[0]; ctx.fillRect(0, 0, this.WW, this.WH);
    for (let y = 0; y < b.H; y++) for (let x = 0; x < b.W; x++) {
      const c = b.idx(x, y), t = b.terrain[c], h = hash2(x, y), h2 = hash2(x + 101, y + 37);
      const tx = this.wx(x, y), ty = this.wy(x, y, 0);
      const inside = b.fort && x > b.fort.x0 && x < b.fort.x1 && y > b.fort.y0 && y < b.fort.y1;
      let base = PAL.grass[(h * 5) | 0];
      if (t === 1) base = PAL.dirt[(h * 3) | 0];
      if (inside) base = h < 0.6 ? PAL.yard[(h2 * 3) | 0] : PAL.grass[(h * 5) | 0];
      this.diamond(ctx, tx, ty, base);
      const speck = (col, n, seed) => {
        ctx.fillStyle = col;
        for (let i = 0; i < n; i++) {
          const a = hash2(x * 7 + i, y * 13 + seed), bb = hash2(x * 11 + seed, y * 5 + i);
          const r = 2 + Math.floor(bb * 12), hw = r < 8 ? 2 * (r + 1) : 2 * (16 - r);
          ctx.fillRect(Math.floor(tx - hw + 2 + a * (hw * 2 - 4)), ty + r, 1, 1);
        }
      };
      if (t === 1 || (inside && h < 0.6)) { speck(PAL.dirtDark, 5, 3); speck(PAL.dirtLight, 4, 9); if (h2 > 0.7) speck('#8a8780', 2, 17); }
      else {
        speck(PAL.grassDark, 6, 1); speck(PAL.grassLight, 4, 5);
        if (h2 > 0.55) { // grass tufts
          ctx.fillStyle = PAL.grassTuft;
          const ox = tx - 6 + Math.floor(h * 12), oy = ty + 6 + Math.floor(h2 * 4);
          ctx.fillRect(ox, oy, 1, 2); ctx.fillRect(ox + 2, oy - 1, 1, 3); ctx.fillRect(ox + 4, oy, 1, 2);
          ctx.fillStyle = PAL.grassLight; ctx.fillRect(ox + 2, oy - 1, 1, 1);
        }
        if (h2 < 0.08 && !inside) { // flowers
          ctx.fillStyle = PAL.flowers[(h * 4) | 0];
          const ox = tx - 4 + Math.floor(h * 8), oy = ty + 5 + Math.floor(h2 * 50);
          ctx.fillRect(ox, oy, 1, 1); ctx.fillRect(ox + 3, oy + 2, 1, 1); ctx.fillRect(ox - 2, oy + 3, 1, 1);
        }
      }
      if (t === 3) { // rocks drawn flat in terrain
        ctx.fillStyle = PAL.stoneDark; ctx.fillRect(tx - 6, ty + 5, 12, 6);
        ctx.fillStyle = PAL.stone; ctx.fillRect(tx - 5, ty + 4, 10, 5);
        ctx.fillStyle = PAL.stoneLight; ctx.fillRect(tx - 4, ty + 4, 4, 2);
      }
    }
  }

  // ------------------------------------------------------------ decals
  decalPx(x, y, z, col, w, h) { this.dx.fillStyle = col; this.dx.fillRect(Math.round(this.wx(x, y)) + (w ? 0 : 0), Math.round(this.wy(x, y, z || 0)), w || 1, h || 1); }
  decalBlood(x, y, n) {
    const ctx = this.dx, cx = Math.round(this.wx(x, y)), cy = Math.round(this.wy(x, y, 0));
    for (let i = 0; i < (n || 6); i++) {
      ctx.fillStyle = Math.random() < 0.6 ? PAL.blood : PAL.bloodDark;
      ctx.globalAlpha = 0.55 + Math.random() * 0.35;
      ctx.fillRect(cx + Math.round((Math.random() - 0.5) * 8), cy + Math.round((Math.random() - 0.5) * 4), 1 + (Math.random() < 0.4 ? 1 : 0), 1);
    }
    ctx.globalAlpha = 1;
  }
  decalScorch(x, y, r) {
    const ctx = this.dx, cx = Math.round(this.wx(x, y)), cy = Math.round(this.wy(x, y, 0));
    for (let i = 0; i < 26; i++) {
      const a = Math.random() * Math.PI * 2, d = Math.random() * r;
      ctx.fillStyle = i % 3 ? 'rgba(60,46,30,0.45)' : 'rgba(30,24,18,0.5)';
      ctx.fillRect(Math.round(cx + Math.cos(a) * d * 2), Math.round(cy + Math.sin(a) * d), 2, 1);
    }
    ctx.fillStyle = PAL.stoneDark;
    for (let i = 0; i < 5; i++) ctx.fillRect(Math.round(cx + (Math.random() - 0.5) * r * 3), Math.round(cy + (Math.random() - 0.5) * r * 1.5), 1, 1);
  }
  decalArrow(x, y) {
    const ctx = this.dx, cx = Math.round(this.wx(x, y)), cy = Math.round(this.wy(x, y, 0));
    ctx.fillStyle = '#6b4a2e'; ctx.fillRect(cx, cy - 3, 1, 3);
    ctx.fillStyle = '#e8e2d0'; ctx.fillRect(cx, cy - 4, 1, 1);
  }
  decalCorpse(u) {
    const ctx = this.dx, cx = Math.round(this.wx(u.x, u.y)), cy = Math.round(this.wy(u.x, u.y, u.layer ? 0 : u.z));
    if (u.layer === 1) return; // falls off; body on walkway is not baked
    this.decalBlood(u.x, u.y, 10);
    ctx.globalAlpha = 0.92;
    this.drawCorpse(ctx, u, cx, cy);
    ctx.globalAlpha = 1;
  }
  decalWreck(e) {
    const ctx = this.dx, cx = Math.round(this.wx(e.x, e.y)), cy = Math.round(this.wy(e.x, e.y, 0));
    for (let i = 0; i < 18; i++) {
      ctx.fillStyle = i % 3 ? PAL.logDark : '#2a221a';
      ctx.fillRect(cx + Math.round((Math.random() - 0.5) * 22), cy + Math.round((Math.random() - 0.5) * 9), 2 + (Math.random() * 4 | 0), 1);
    }
  }

  // ------------------------------------------------------------ particles and fx
  part(o) { if (this.parts.length < 1600) this.parts.push(Object.assign({ vx: 0, vy: 0, vz: 0, g: 0.35, life: 0, max: 30, s: 1, drag: 0.96 }, o)); }
  burst(x, y, z, n, o) {
    for (let i = 0; i < n; i++) {
      const a = Math.random() * Math.PI * 2, sp = (o.sp || 0.05) * (0.4 + Math.random());
      this.part(Object.assign({}, o, { x, y, z, vx: Math.cos(a) * sp, vy: Math.sin(a) * sp, vz: (o.up || 1) * (0.5 + Math.random()) * 1.2, max: (o.max || 30) * (0.6 + Math.random() * 0.6) }));
    }
  }
  float(x, y, z, s, c, big) { this.floaters.push({ x, y, z, s, c, t: 0, big: !!big }); }
  consume() {
    const b = this.b;
    for (const f of b.fx) {
      switch (f.t) {
        case 'hit': {
          const blood = f.kind === 'melee' || f.kind === 'arrow' || f.kind === 'bolt' || f.kind === 'stone';
          if (f.kind === 'wood') { this.burst(f.x, f.y, f.z, 3, { c: PAL.logLight, kind: 'chip', sp: 0.05, up: 1.4 }); break; }
          if (blood) this.burst(f.x, f.y, f.z + 6, f.kind === 'melee' ? 3 : 2, { c: f.side ? '#5a1a14' : PAL.blood, kind: 'blood', sp: 0.04, up: 1, max: 22 });
          if (f.kind === 'melee' && Math.random() < 0.5) this.burst(f.x, f.y, f.z + 7, 2, { c: '#fff6c8', kind: 'spark', sp: 0.06, g: 0.1, max: 8 });
          if (f.kind === 'oil') this.burst(f.x, f.y, f.z + 4, 3, { c: '#e9e4da', kind: 'steam', sp: 0.02, g: -0.05, max: 40, s: 2 });
          if (f.dmg >= 14 || f.kind === 'fall') this.float(f.x, f.y, f.z + 14, '-' + f.dmg, f.side ? '#f2f2f2' : '#ff8a7a');
          break;
        }
        case 'block': {
          const c = f.kind === 'shield' ? '#e8eef6' : f.kind === 'merlon' ? '#fff0b0' : PAL.logLight;
          this.burst(f.x, f.y, f.z + 4, 3, { c, kind: 'spark', sp: 0.06, g: 0.12, max: 9 });
          if (f.kind !== 'shield') this.burst(f.x, f.y, f.z + 4, 2, { c: PAL.logDark, kind: 'chip', sp: 0.04, up: 1, max: 20 });
          if (Math.random() < 0.15) this.float(f.x, f.y, f.z + 12, f.kind === 'merlon' ? 'в зубцы' : f.kind === 'shield' ? 'щит' : 'щит', '#cfd5df');
          break;
        }
        case 'miss': this.decalArrow(f.x, f.y); this.burst(f.x, f.y, 0, 2, { c: '#a08a68', kind: 'dust', sp: 0.01, g: -0.01, max: 18, s: 1 }); break;
        case 'die': this.dying.push({ u: f.u, t0: this.time }); this.burst(f.u.x, f.u.y, f.u.z + 6, 5, { c: f.u.side ? '#5a1a14' : PAL.blood, kind: 'blood', sp: 0.05, up: 1.2, max: 24 }); break;
        case 'impact': {
          this.shake = Math.max(this.shake, 3.5);
          this.burst(f.x, f.y, f.z, 18, { c: '#a99577', kind: 'dust', sp: 0.09, g: -0.015, max: 55, s: 2, drag: 0.9 });
          this.burst(f.x, f.y, f.z, 10, { c: PAL.stoneDark, kind: 'chip', sp: 0.09, up: 2.2, max: 34 });
          this.burst(f.x, f.y, f.z + 2, 6, { c: '#5c544a', kind: 'smoke', sp: 0.02, g: -0.04, max: 70, s: 3 });
          if (!f.z) this.decalScorch(f.x, f.y, 1.2);
          break;
        }
        case 'structHit': {
          const s = f.s, n = f.kind === 'stone' ? 12 : f.kind === 'ram' ? 8 : 2;
          this.burst(f.x, f.y, f.z, n, { c: Math.random() < 0.5 ? PAL.logLight : PAL.log, kind: 'chip', sp: f.kind === 'melee' ? 0.03 : 0.08, up: 1.8, max: 32 });
          if (f.kind !== 'melee') { this.float(f.x, f.y, f.z + 10, '-' + f.dmg, '#f0d48a'); this.shake = Math.max(this.shake, f.kind === 'stone' ? 2 : 1.5); }
          s.shakeT = this.time;
          break;
        }
        case 'structDie': {
          this.shake = Math.max(this.shake, 6);
          this.burst(f.x, f.y, f.z, 30, { c: PAL.log, kind: 'chip', sp: 0.1, up: 2.5, max: 45 });
          this.burst(f.x, f.y, f.z * 0.5, 24, { c: '#a99577', kind: 'dust', sp: 0.08, g: -0.015, max: 80, s: 3, drag: 0.92 });
          this.float(f.x, f.y, f.z + 18, f.s.kind === 'tower' ? 'БАШНЯ РУХНУЛА' : 'ПРОЛОМ', '#f0d48a', true);
          break;
        }
        case 'gateBreak': {
          const s = f.s; this.shake = Math.max(this.shake, 7);
          this.burst(s.x + 0.5, s.y, 10, 40, { c: Math.random() < 0.5 ? PAL.plank : PAL.logDark, kind: 'chip', sp: 0.12, up: 2.2, max: 50 });
          this.burst(s.x + 0.5, s.y, 4, 26, { c: '#a99577', kind: 'dust', sp: 0.08, g: -0.015, max: 80, s: 3, drag: 0.92 });
          this.float(s.x, s.y, 34, 'ВОРОТА ПАЛИ', '#f0d48a', true);
          break;
        }
        case 'ramHit': this.burst(f.x + 0.4, f.y, 8, 4, { c: '#a99577', kind: 'dust', sp: 0.04, g: -0.02, max: 30, s: 2 }); break;
        case 'oil': {
          for (let i = 0; i < 26; i++) this.part({ x: f.x + (Math.random() - 0.5) * 1.6, y: f.y + (Math.random() - 0.5) * 1.6, z: f.z + Math.random() * 6, vz: -0.5 - Math.random(), g: 0.3, c: i % 3 ? '#c46a1a' : '#f2b046', kind: 'oil', max: 30, s: 2 });
          this.burst(f.x, f.y, 2, 14, { c: '#ece6dc', kind: 'steam', sp: 0.03, g: -0.06, max: 70, s: 3, drag: 0.94 });
          this.decalScorch(f.x, f.y, 1.4);
          break;
        }
        case 'fire': this.burst(f.e.x, f.e.y, 2, 6, { c: '#a99577', kind: 'dust', sp: 0.04, g: -0.02, max: 30, s: 2 }); break;
        case 'ladderUp': this.burst(f.e.x, f.e.y, 0, 6, { c: '#a99577', kind: 'dust', sp: 0.03, g: -0.02, max: 28, s: 2 }); break;
        case 'ladderFall': this.falling.push({ e: f.e, t0: this.time }); break;
        case 'dock': this.burst(f.e.x, f.e.y, 30, 12, { c: '#a99577', kind: 'dust', sp: 0.05, g: -0.01, max: 40, s: 2 }); this.shake = Math.max(this.shake, 2); this.float(f.e.x, f.e.y, 48, 'МОСТ!', '#f0d48a', true); break;
        case 'engineDie': {
          this.shake = Math.max(this.shake, 4);
          this.burst(f.e.x, f.e.y, 8, 26, { c: PAL.log, kind: 'chip', sp: 0.1, up: 2, max: 45 });
          this.burst(f.e.x, f.e.y, 6, 14, { c: '#4c4640', kind: 'smoke', sp: 0.03, g: -0.05, max: 100, s: 3 });
          this.decalWreck(f.e);
          break;
        }
        case 'built': this.burst(f.e.x, f.e.y, 6, 16, { c: '#f0d48a', kind: 'spark', sp: 0.05, g: -0.02, max: 30 }); break;
        case 'drop': this.part({ x: f.x, y: f.y, z: f.z + 6, vx: (f.tx - f.x) / 10, vy: (f.ty - f.y) / 10, vz: 0.3, g: 0.45, c: PAL.stone, kind: 'rock', max: 16, s: 2, drag: 1 }); break;
        case 'charge': this.burst(f.x, f.y, 0, 8, { c: '#a99577', kind: 'dust', sp: 0.06, g: -0.02, max: 30, s: 2 }); break;
        case 'text': this.float(f.x, f.y, f.z, f.s, f.c, f.big); break;
      }
    }
    b.fx.length = 0;
  }
  stepParts(dt) {
    const k = dt / 16.7, ps = this.parts;
    let w = 0;
    for (let i = 0; i < ps.length; i++) {
      const p = ps[i];
      p.life += k;
      if (p.life >= p.max) {
        if (p.kind === 'blood' && Math.random() < 0.5) this.decalBlood(p.x, p.y, 1);
        if (p.kind === 'oil') { this.dx.fillStyle = 'rgba(70,40,10,0.5)'; this.dx.fillRect(Math.round(this.wx(p.x, p.y)), Math.round(this.wy(p.x, p.y, 0)), 2, 1); }
        continue;
      }
      p.x += p.vx * k; p.y += p.vy * k; p.z += p.vz * k; p.vz -= p.g * k;
      p.vx *= Math.pow(p.drag, k); p.vy *= Math.pow(p.drag, k);
      if (p.z < 0 && (p.kind === 'blood' || p.kind === 'chip' || p.kind === 'oil' || p.kind === 'rock')) {
        p.z = 0; p.vx = p.vy = 0; p.vz = 0; p.g = 0;
        if (p.kind === 'blood') { this.decalBlood(p.x, p.y, 1); p.life = p.max; continue; }
        if (p.kind === 'chip' && Math.random() < 0.3) { this.dx.fillStyle = p.c; this.dx.fillRect(Math.round(this.wx(p.x, p.y)), Math.round(this.wy(p.x, p.y, 0)), 1, 1); }
      }
      ps[w++] = p;
    }
    ps.length = w;
    for (const f of this.floaters) f.t += dt;
    this.floaters = this.floaters.filter(f => f.t < (f.big ? 2200 : 1100));
  }

  // ------------------------------------------------------------ main render
  render(alpha, dt) {
    const b = this.b, ctx = this.bx;
    this.alpha = alpha; this.time += dt;
    this.consume();
    this.stepParts(dt);
    this.clampCam();
    const v = this.view();
    let L = v.L, T = v.T;
    if (this.shake > 0.2) { L += Math.round((Math.random() - 0.5) * this.shake); T += Math.round((Math.random() - 0.5) * this.shake); this.shake *= Math.pow(0.85, dt / 16.7); } else this.shake = 0;
    this.L = L; this.T = T;
    ctx.setTransform(1, 0, 0, 1, 0, 0);
    ctx.imageSmoothingEnabled = false;
    ctx.fillStyle = '#2d4a22'; ctx.fillRect(0, 0, this.bw, this.bh);
    ctx.drawImage(this.terrain, L, T, this.bw, this.bh, 0, 0, this.bw, this.bh);
    ctx.drawImage(this.decal, L, T, this.bw, this.bh, 0, 0, this.bw, this.bh);
    ctx.setTransform(1, 0, 0, 1, -L, -T);
    if (this.groundHook) this.groundHook(ctx, this);
    // dying units: bake into decals after the fall
    this.dying = this.dying.filter(d => { if (this.time - d.t0 > 650) { this.decalCorpse(d.u); return false; } return true; });
    const list = this.collect(L, T);
    list.sort((a, b2) => a.k - b2.k);
    for (const o of list) o.f(ctx);
    this.drawProjectiles(ctx);
    this.drawParts(ctx);
    if (this.worldHook) this.worldHook(ctx, this);
    // upscale
    const m = this.ctx, S = this.zoom * this.dpr;
    m.setTransform(1, 0, 0, 1, 0, 0);
    m.imageSmoothingEnabled = false;
    m.drawImage(this.buf, 0, 0, this.bw, this.bh, 0, 0, this.bw * S, this.bh * S);
    m.setTransform(this.dpr, 0, 0, this.dpr, 0, 0);
    this.drawScreen(m);
    if (this.screenHook) this.screenHook(m, this);
  }
  sx(x, y) { return Math.round(this.wx(x, y)); }
  sy(x, y, z) { return Math.round(this.wy(x, y, z)); }
  lerp(o, k) { const a = this.alpha; return o['p' + k] + (o[k] - o['p' + k]) * a; }
  collect(L, T) {
    const b = this.b, out = [], R = L + this.bw + 64, B = T + this.bh + 96;
    const vis = (x, y) => { const X = this.wx(x, y), Y = this.wy(x, y, 0); return X > L - 64 && X < R && Y > T - 16 && Y < B; };
    for (const c of this.trees) {
      const x = c % b.W, y = (c / b.W) | 0;
      if (!vis(x + 0.5, y + 0.5) || b.terrain[c] !== 2) continue;
      out.push({ k: x + y + 1, f: ctx => this.drawTree(ctx, x, y) });
    }
    for (const s of b.structs) {
      if (!vis(s.x, s.y)) continue;
      if (s.kind === 'hall') { const c0 = s.cells[s.cells.length - 1]; out.push({ k: c0 % b.W + Math.floor(c0 / b.W) + 1.2, f: ctx => this.drawHall(ctx, s) }); continue; }
      if (s.kind === 'hut') { const c0 = s.cells[s.cells.length - 1]; out.push({ k: c0 % b.W + Math.floor(c0 / b.W) + 1, f: ctx => this.drawHut(ctx, s) }); continue; }
      for (const c of s.cells) { const x = c % b.W, y = (c / b.W) | 0; out.push({ k: x + y + 1, f: ctx => this.drawCell(ctx, s, c, x, y) }); }
    }
    for (const e of b.engines) {
      if (e.dead) continue;
      const x = this.lerp(e, 'x'), y = this.lerp(e, 'y');
      if (!vis(x, y)) continue;
      if (e.type === 'ladder') { const fx = e.foot % b.W, fy = (e.foot / b.W) | 0; out.push({ k: fx + fy + 0.95, f: ctx => this.drawLadder(ctx, e) }); continue; }
      out.push({ k: x + y + (e.type === 'tower' ? 0.6 : 0.3), f: ctx => this.drawEngine(ctx, e, x, y) });
    }
    for (const fl of this.falling) {
      const e = fl.e, fx = e.foot % b.W, fy = (e.foot / b.W) | 0;
      if (this.time - fl.t0 < 900) out.push({ k: fx + fy + 0.95, f: ctx => this.drawLadder(ctx, e, (this.time - fl.t0) / 900) });
    }
    this.falling = this.falling.filter(fl => this.time - fl.t0 < 900);
    for (const u of b.units) {
      if (u.dead) continue;
      const x = this.lerp(u, 'x'), y = this.lerp(u, 'y'), z = this.lerp(u, 'z');
      if (!vis(x, y)) continue;
      const top = u.layer === 1 || (u.trans && u.trans.t > 0.6 && u.trans.toLayer === 1);
      const k = top ? Math.floor(x) + Math.floor(y) + 1.6 : x + y;
      out.push({ k, f: ctx => this.drawUnit(ctx, u, x, y, z) });
    }
    for (const d of this.dying) {
      const u = d.u; if (!vis(u.x, u.y)) continue;
      const k = u.layer === 1 ? Math.floor(u.x) + Math.floor(u.y) + 1.6 : u.x + u.y;
      out.push({ k, f: ctx => this.drawDying(ctx, u, (this.time - d.t0) / 650) });
    }
    return out;
  }

  // ------------------------------------------------------------ structures
  block(ctx, tx, ty, hp, top, left, right) {
    // left face
    ctx.fillStyle = left;
    for (let i = 0; i < 16; i++) ctx.fillRect(tx - 16 + i, ty + 8 + (i >> 1) - hp, 1, hp + 1);
    ctx.fillStyle = right;
    for (let i = 0; i < 16; i++) ctx.fillRect(tx + i, ty + 16 - ((i + 1) >> 1) - hp, 1, hp + 1);
    if (top) this.diamond(ctx, tx, ty - hp, top);
  }
  drawCell(ctx, s, c, x, y) {
    const b = this.b, tx = this.sx(x, y), ty = this.sy(x, y, 0);
    const shk = s.shakeT && this.time - s.shakeT < 160 ? Math.round(Math.sin(this.time * 0.12) * 1) : 0;
    const X = tx + shk;
    if (!s.alive && s.kind !== 'gate') return this.drawRubble(ctx, X, ty, x, y, s.kind === 'tower');
    const hr = s.hp / s.maxHp;
    if (s.kind === 'wall') this.drawPalisade(ctx, X, ty, x, y, hr);
    else if (s.kind === 'tower') this.drawTower(ctx, X, ty, x, y, s, hr);
    else if (s.kind === 'gate') this.drawGate(ctx, X, ty, x, y, s, c, hr);
  }
  logFace(ctx, x0, y0, len, hp, slope, base, dark, light, hr, seed) {
    // vertical logs along a face; slope +1 for the left face (going down), -1 for the right face (going up)
    for (let i = 0; i < len; i++) {
      const yTop = y0 + (slope > 0 ? (i >> 1) : -((i + 1) >> 1)) - hp;
      const log = i % 3, broken = hr < 0.34 && hash2(seed + i, 7) < 0.25;
      const spike = log === 1 ? 3 : log === 0 ? 1 : 2;
      ctx.fillStyle = log === 0 ? light : log === 2 ? dark : base;
      ctx.fillRect(x0 + i, yTop - spike + (broken ? 4 : 0), 1, hp + spike + 1 - (broken ? 4 : 0));
      if (hr < 0.67 && hash2(seed + i, 3) < (hr < 0.34 ? 0.35 : 0.15)) { ctx.fillStyle = '#2a1a0c'; ctx.fillRect(x0 + i, yTop + 3 + ((hash2(i, seed) * (hp - 4)) | 0), 1, 2); }
    }
    ctx.fillStyle = 'rgba(0,0,0,0.18)';
    for (let i = 0; i < len; i++) ctx.fillRect(x0 + i, y0 + (slope > 0 ? (i >> 1) : -((i + 1) >> 1)) - 5, 1, 1);
  }
  drawPalisade(ctx, tx, ty, x, y, hr) {
    const hp = 16;
    this.diamond(ctx, tx, ty - hp, PAL.plank);
    ctx.fillStyle = PAL.plankDark;
    for (let r = 2; r < 16; r += 4) { const hw = r < 8 ? 2 * (r + 1) : 2 * (16 - r); ctx.fillRect(tx - hw + 1, ty - hp + r, hw * 2 - 2, 1); }
    this.logFace(ctx, tx - 16, ty + 8, 16, hp, 1, PAL.log, PAL.logDark, PAL.logLight, hr, x * 31 + y);
    this.logFace(ctx, tx, ty + 16, 16, hp, -1, shade(PAL.log, -0.12), shade(PAL.logDark, -0.12), PAL.log, hr, x * 17 + y * 3);
    ctx.fillStyle = PAL.iron; ctx.fillRect(tx - 16, ty + 8 - 10, 16, 1); ctx.fillRect(tx, ty + 8 - 3, 16, 1);
  }
  drawTower(ctx, tx, ty, x, y, s, hr) {
    const hp = 24;
    this.logFace(ctx, tx - 16, ty + 8, 16, hp, 1, PAL.log, PAL.logDark, PAL.logLight, hr, x * 13 + y);
    this.logFace(ctx, tx, ty + 16, 16, hp, -1, shade(PAL.log, -0.12), shade(PAL.logDark, -0.12), PAL.log, hr, x + y * 29);
    this.diamond(ctx, tx, ty - hp, PAL.plank);
    // corner posts and parapet
    ctx.fillStyle = PAL.logEdge;
    ctx.fillRect(tx - 16, ty + 8 - hp - 6, 2, 7); ctx.fillRect(tx + 14, ty + 8 - hp - 6, 2, 7); ctx.fillRect(tx - 1, ty + 16 - hp - 6, 2, 7);
    ctx.fillStyle = PAL.logLight; ctx.fillRect(tx - 15, ty + 8 - hp - 6, 1, 6);
    // banner
    const wave = Math.round(Math.sin(this.time * 0.006 + x) * 1.5);
    ctx.fillStyle = PAL.logEdge; ctx.fillRect(tx, ty - hp - 20, 1, 20);
    ctx.fillStyle = '#9a2a22'; ctx.fillRect(tx + 1, ty - hp - 19, 7, 4); ctx.fillRect(tx + 1 + wave, ty - hp - 15, 6, 2);
    ctx.fillStyle = '#e8e0cc'; ctx.fillRect(tx + 3, ty - hp - 18, 2, 2);
    if (s.ballista) this.drawBallistaTop(ctx, tx, ty - hp + 8, s);
    if (hr < 0.67) { ctx.fillStyle = '#2a1a0c'; ctx.fillRect(tx - 8, ty - 6, 1, 4); ctx.fillRect(tx - 7, ty - 2, 1, 3); if (hr < 0.34) { ctx.fillRect(tx + 6, ty - 10, 1, 5); ctx.fillRect(tx + 5, ty - 5, 1, 4); } }
  }
  drawBallistaTop(ctx, cx, cy, s) {
    const a = s.ballista.aim, face = a ? ((a.x - s.x) - (a.y - s.y) >= 0 ? 1 : -1) : 1;
    const rec = s.ballista.fireTick && (this.b.tick - s.ballista.fireTick) < 4;
    ctx.fillStyle = PAL.logEdge; ctx.fillRect(cx - 4, cy - 2, 9, 2);
    ctx.fillStyle = PAL.plankDark; ctx.fillRect(cx - 1, cy - 5, 2, 4);
    ctx.fillStyle = PAL.log; ctx.fillRect(cx - 5 * face - (face < 0 ? 0 : 0), cy - 7, 1, 1);
    const bx = cx + face * 2;
    ctx.fillStyle = '#5b3a1e'; ctx.fillRect(bx - 1, cy - 9, 2, 1); ctx.fillRect(bx + face * 1, cy - 10, 1, 1); ctx.fillRect(bx - face * 2, cy - 10, 1, 1);
    ctx.fillRect(bx + face * 2, cy - 11, 1, 1); ctx.fillRect(bx - face * 3, cy - 11, 1, 1);
    ctx.fillStyle = '#d9d2c0'; if (!rec) ctx.fillRect(bx - face * 3 - (face > 0 ? 0 : 0), cy - 11, 1, 1);
    ctx.fillStyle = PAL.iron; ctx.fillRect(Math.min(cx - face * 3, cx + face * 4), cy - 8, 7, 1);
  }
  drawGate(ctx, tx, ty, x, y, s, c, hr) {
    const hp = 20, b = this.b, outerX = b.gate.out[0] > 0;
    this.diamond(ctx, tx, ty - hp, PAL.plank);
    this.logFace(ctx, tx - 16, ty + 8, 16, hp, 1, PAL.log, PAL.logDark, PAL.logLight, 1, x * 7);
    if (outerX) {
      // right face holds the doors
      for (let i = 0; i < 16; i++) {
        const yTop = ty + 16 - ((i + 1) >> 1) - hp;
        ctx.fillStyle = i < 2 || i > 13 ? PAL.logDark : (i % 4 === 0 ? '#5a3a20' : '#7a5230');
        ctx.fillRect(tx + i, yTop - 2, 1, 6);
        if (s.alive) {
          ctx.fillStyle = (i % 4 === 0) ? '#4e321b' : (hr < 0.4 && hash2(i, c) < 0.3 ? '#3a2412' : '#7f5634');
          ctx.fillRect(tx + i, yTop + 4, 1, hp - 3);
          ctx.fillStyle = PAL.iron; ctx.fillRect(tx + i, yTop + 7, 1, 1); ctx.fillRect(tx + i, yTop + 14, 1, 1);
        } else {
          ctx.fillStyle = '#1e140c'; ctx.fillRect(tx + i, yTop + 4, 1, hp - 3);
          if (hash2(i, c) < 0.4) { ctx.fillStyle = '#5a3a20'; ctx.fillRect(tx + i, yTop + hp - 4, 1, 4); }
        }
      }
      if (s.alive && hr < 0.67) { ctx.fillStyle = '#2a1a0c'; ctx.fillRect(tx + 5, ty + 2, 1, 5); ctx.fillRect(tx + 6, ty + 7, 1, 3); }
    } else this.logFace(ctx, tx, ty + 16, 16, hp, -1, shade(PAL.log, -0.12), PAL.logDark, PAL.log, 1, x);
    // cauldron on the first gate cell
    if (s.cauldron && c === s.cells[0] && s.alive) {
      const px = tx + 2, py = ty - hp + 5;
      ctx.fillStyle = '#1e1e22'; ctx.fillRect(px - 3, py - 3, 7, 4); ctx.fillStyle = '#3a3a42'; ctx.fillRect(px - 2, py - 4, 5, 1);
      ctx.fillStyle = '#d86a1c'; ctx.fillRect(px - 1, py - 4, 3, 1);
      if (Math.random() < 0.08) this.part({ x: x + 0.5, y: y + 0.4, z: hp + 6, vz: 0.15, g: -0.01, c: '#dcd6cc', kind: 'steam', max: 50, s: 2 });
    }
    if (s.alive && c === s.cells[1]) {
      const wv = Math.round(Math.sin(this.time * 0.005) * 1.5);
      ctx.fillStyle = PAL.logEdge; ctx.fillRect(tx, ty - hp - 22, 1, 22);
      ctx.fillStyle = '#7a1c16'; ctx.fillRect(tx + 1, ty - hp - 21, 9, 6); ctx.fillRect(tx + 1 + wv, ty - hp - 15, 8, 3);
      ctx.fillStyle = '#e8e0cc'; ctx.fillRect(tx + 4, ty - hp - 19, 3, 2); ctx.fillRect(tx + 4, ty - hp - 17, 1, 1); ctx.fillRect(tx + 6, ty - hp - 17, 1, 1);
    }
  }
  drawRubble(ctx, tx, ty, x, y, big) {
    for (let i = 0; i < (big ? 16 : 11); i++) {
      const a = hash2(x * 5 + i, y * 3), bb = hash2(x + i * 7, y * 11);
      const px = tx - 12 + Math.floor(a * 24), py = ty + 4 + Math.floor(bb * 8) - Math.floor((1 - Math.abs(a - 0.5) * 2) * 4);
      ctx.fillStyle = i % 3 === 0 ? PAL.logDark : i % 3 === 1 ? PAL.log : '#7d6a52';
      ctx.fillRect(px, py, 2 + Math.floor(bb * 4), 2);
    }
    ctx.fillStyle = PAL.logEdge; ctx.fillRect(tx - 7, ty + 1, 1, 7); ctx.fillRect(tx + 5, ty + 3, 1, 5);
  }
  drawHall(ctx, s) {
    const b = this.b, c0 = s.cells[0], x0 = c0 % b.W, y0 = (c0 / b.W) | 0;
    // footprint 3x3: draw walls as a big block, then a gable roof
    const tx = this.sx(x0 + 1.5, y0 + 1.5), ty = this.sy(x0 + 1.5, y0 + 1.5, 0);
    const hp = 18;
    ctx.fillStyle = PAL.logDark;
    for (let i = 0; i < 48; i++) ctx.fillRect(tx - 48 + i, ty + (i >> 1) - hp, 1, hp + 1);
    ctx.fillStyle = shade(PAL.logDark, -0.15);
    for (let i = 0; i < 48; i++) ctx.fillRect(tx + i, ty + 24 - ((i + 1) >> 1) - hp, 1, hp + 1);
    for (let i = 0; i < 48; i += 3) { ctx.fillStyle = PAL.log; ctx.fillRect(tx - 48 + i, ty + (i >> 1) - hp, 1, hp); ctx.fillRect(tx + i + 1, ty + 24 - ((i + 2) >> 1) - hp, 1, hp); }
    // door
    ctx.fillStyle = '#1e140c'; ctx.fillRect(tx + 16, ty + 9, 7, 9); ctx.fillStyle = PAL.iron; ctx.fillRect(tx + 16, ty + 8, 7, 1);
    // roof
    for (let r = 0; r < 30; r++) {
      const w = 48 - r * 1.6;
      ctx.fillStyle = r % 4 === 0 ? PAL.thatchDark : r % 4 === 2 ? PAL.thatchLight : PAL.thatch;
      ctx.fillRect(Math.round(tx - w), ty - hp - 24 + r + Math.round(r * 0.1), Math.round(w * 2), 1);
    }
    ctx.fillStyle = PAL.thatchDark; ctx.fillRect(tx - 1, ty - hp - 26, 3, 30);
    // skull totem
    ctx.fillStyle = '#e8e0cc'; ctx.fillRect(tx - 2, ty - hp - 33, 5, 4); ctx.fillStyle = '#1e140c'; ctx.fillRect(tx - 1, ty - hp - 32, 1, 1); ctx.fillRect(tx + 1, ty - hp - 32, 1, 1);
    ctx.fillStyle = '#e8e0cc'; ctx.fillRect(tx - 5, ty - hp - 34, 2, 1); ctx.fillRect(tx + 4, ty - hp - 34, 2, 1);
  }
  drawHut(ctx, s) {
    const b = this.b, c0 = s.cells[0], x0 = c0 % b.W, y0 = (c0 / b.W) | 0;
    const tx = this.sx(x0 + 1, y0 + 1), ty = this.sy(x0 + 1, y0 + 1, 0);
    for (let r = 0; r < 22; r++) {
      const w = Math.round(4 + r * 1.15);
      ctx.fillStyle = r % 5 === 0 ? PAL.hideDark : (r % 5 === 3 ? shade(PAL.hide, 0.1) : PAL.hide);
      ctx.fillRect(tx - w, ty - 14 + r, w, 1);
      ctx.fillStyle = r % 5 === 0 ? shade(PAL.hideDark, -0.2) : shade(PAL.hide, -0.18);
      ctx.fillRect(tx, ty - 14 + r, w, 1);
    }
    ctx.fillStyle = PAL.logEdge; ctx.fillRect(tx - 2, ty - 18, 1, 5); ctx.fillRect(tx + 1, ty - 18, 1, 5);
    ctx.fillStyle = '#1e140c'; ctx.fillRect(tx + 3, ty + 1, 5, 6);
  }
  drawTree(ctx, x, y) {
    const tx = this.sx(x + 0.5, y + 0.5), ty = this.sy(x + 0.5, y + 0.5, 0), h = hash2(x * 3, y * 7);
    const sway = Math.round(Math.sin(this.time * 0.0015 + h * 6) * 0.7);
    ctx.fillStyle = PAL.shadow; ctx.fillRect(tx - 8, ty - 1, 16, 3); ctx.fillRect(tx - 6, ty - 2, 12, 5);
    ctx.fillStyle = PAL.trunk; ctx.fillRect(tx - 1, ty - 8, 3, 8);
    const s = 7 + Math.floor(h * 4);
    if (h < 0.3) { // pine
      for (let r = 0; r < 4; r++) {
        const w = 3 + r * 2, yy = ty - 26 + r * 5;
        ctx.fillStyle = PAL.leafDark; ctx.fillRect(tx - w + sway, yy, w * 2 + 1, 5);
        ctx.fillStyle = '#2f6e3a'; ctx.fillRect(tx - w + 1 + sway, yy, w, 3);
      }
      return;
    }
    const blob = (cx, cy, r, col) => { ctx.fillStyle = col; for (let i = -r; i <= r; i++) { const w = Math.round(Math.sqrt(r * r - i * i) * 1.15); ctx.fillRect(cx - w, cy + i, w * 2 + 1, 1); } };
    blob(tx + sway, ty - 12 - s, s, PAL.leafDark);
    blob(tx + sway - 1, ty - 13 - s, s - 1, PAL.leaf[0]);
    blob(tx + sway - 2, ty - 15 - s, s - 3, PAL.leaf[1]);
    blob(tx + sway - 3, ty - 17 - s, Math.max(1, s - 6), PAL.leaf[2]);
  }

  // ------------------------------------------------------------ units
  colorsOf(u) {
    const reg = u.reg, rc = reg ? reg.color : (u.crewOf ? '#8a6a3a' : '#6b6b6b');
    if (u.side === 0) return { tunic: u.type === 'crew' ? '#8a6a3a' : rc, tunicDark: shade(u.type === 'crew' ? '#8a6a3a' : rc, -0.3), skin: PAL.skin, skinDark: PAL.skinDark, trim: u.type === 'hero' ? PAL.gold : '#d8c8a0' };
    return { tunic: u.type === 'orcArcher' ? '#5a4a30' : PAL.leather, tunicDark: PAL.leatherDark, skin: PAL.orc, skinDark: PAL.orcDark, trim: reg ? reg.color : '#7a2a2a' };
  }
  drawUnit(ctx, u, x, y, z) {
    const fx = this.sx(x, y), fy = this.sy(x, y, z), b = this.b;
    const flash = b.tick - u.hitTick < 1 + (this.alpha > 0.5 ? 0 : 1);
    const at = b.tick - u.atkTick + this.alpha;
    const sel = this.selected.has(u) || (u.reg && this.selected.has(u.reg)) || (u.crewOf && this.selected.has(u.crewOf));
    if (!u.trans) { ctx.fillStyle = PAL.shadow; ctx.fillRect(fx - 3, fy - 1, 7, 2); ctx.fillRect(fx - 2, fy - 2, 5, 1); }
    if (sel) this.ring(ctx, fx, fy, u.side ? '#ff6b5e' : PAL.gold);
    if (u.type === 'wolf') return this.drawWolf(ctx, u, fx, fy, flash, at);
    const s = u.face >= 0 ? 1 : -1;
    const P = (dx, dy, w, h, c) => { ctx.fillStyle = flash && c !== PAL.shadow ? '#ffffff' : c; ctx.fillRect(s > 0 ? fx + dx : fx - dx - w + 1, fy + dy, w, h); };
    const C = this.colorsOf(u);
    const big = u.T.kind === 'hero' ? 1 : 0, orc = u.side === 1;
    const climbing = u.trans && u.trans.kind === 'ladder';
    const ph = climbing ? Math.floor(this.time / 120) % 2 : Math.floor(u.walk * 5) % 4;
    const moving = climbing || (Math.abs(u.x - u.px) + Math.abs(u.y - u.py) > 0.01);
    const l1 = moving ? [0, 1, 0, -1][ph] : 0;
    // legs
    P(-2, -3, 2, 3 - (l1 > 0 ? 1 : 0), orc ? PAL.leatherDark : PAL.pants); P(1, -3, 2, 3 - (l1 < 0 ? 1 : 0), orc ? PAL.leatherDark : PAL.pants);
    P(-2 + l1, -1, 2, 1, PAL.boot); P(1 - l1, -1, 2, 1, PAL.boot);
    // body
    const bh = 5 + big, by = -3 - bh;
    P(-2 - big, by, 5 + big * 2, bh, C.tunic); P(-2 - big, by + bh - 1, 5 + big * 2, 1, C.tunicDark); P(-2 - big, by, 1, bh, C.tunicDark);
    if (orc) { P(-3, by, 1, 2, PAL.iron); P(3, by, 1, 2, PAL.iron); }
    if (u.type === 'hero') { P(-4, by + 1, 2, bh + 1, '#9a2420'); P(-1, by + 1, 3, 1, PAL.gold); }
    // head
    const hy = by - 3 - (orc ? 0 : 0);
    P(-1, hy, 3 + (orc ? 1 : 0), 3, C.skin); P(-1, hy + 2, 1, 1, C.skinDark);
    if (orc) { P(2, hy + 2, 1, 1, '#f2eedc'); P(1, hy + 1, 1, 1, '#2a0a06'); }
    else P(1, hy + 1, 1, 1, '#2a1a14');
    // headgear
    if (u.type === 'sword' || u.type === 'spear') { P(-2, hy - 1, 5, 2, PAL.steel); P(-2, hy - 1, 1, 2, PAL.steelDark); P(1, hy + 1, 1, 1, PAL.steelDark); }
    else if (u.type === 'archer') { P(-2, hy - 1, 5, 2, shade(C.tunic, -0.15)); P(-2, hy, 1, 3, shade(C.tunic, -0.15)); }
    else if (u.type === 'crew') { P(-1, hy - 1, 4, 1, '#c8a86a'); }
    else if (u.type === 'hero') { P(-2, hy - 2, 5, 2, PAL.gold); P(-1, hy - 3, 1, 1, PAL.gold); P(1, hy - 3, 1, 1, PAL.gold); P(-2, hy - 1, 1, 2, PAL.goldDark); }
    else if (u.type === 'orc') { P(-1, hy - 1, 4, 1, PAL.iron); }
    else if (u.type === 'chief') { P(-2, hy - 1, 6, 2, PAL.iron); P(-3, hy - 3, 1, 2, '#e8e0cc'); P(4, hy - 3, 1, 2, '#e8e0cc'); P(-4, by + 1, 2, bh, '#7a1c16'); }
    else if (u.type === 'orcArcher') { P(-2, hy - 1, 5, 1, '#3a2c1a'); }
    // shield
    if (u.T.shield || u.type === 'orc' || u.type === 'chief') {
      const sc = u.side ? '#5a3a20' : (u.reg ? u.reg.color : '#4a6aa8');
      P(-4 - big, by + 1, 2, 4, shade(sc, -0.25)); P(-3 - big, by, 2, 5, sc); P(-3 - big, by + 2, 1, 1, u.side ? PAL.iron : '#f0ead8');
    }
    // weapon and attack pose
    const atk = at >= 0 && at < 4, pose = atk ? (at < 1 ? 0 : at < 2.2 ? 1 : 2) : -1;
    if (u.T.ranged) {
      const draw = atk && pose < 2;
      P(2, by - 1, 1, 1, '#6a4422'); P(3, by, 1, 5, '#6a4422'); P(2, by + 5, 1, 1, '#6a4422');
      P(draw ? 0 : 2, by + 2, draw ? 3 : 1, 1, '#dcd6c4');
      if (draw) P(4, by + 2, 2, 1, '#e8e2cf');
    } else if (u.type === 'spear') {
      if (pose === 1) { P(1, by + 2, 9, 1, '#7a5530'); P(10, by + 2, 2, 1, PAL.steel); }
      else { P(3, by - 6, 1, 12, '#7a5530'); P(3, by - 8, 1, 2, PAL.steel); }
    } else if (u.type === 'crew') {
      if (pose === 0) { P(2, by - 3, 1, 4, '#7a5530'); P(1, by - 4, 3, 2, PAL.iron); } else { P(2, by + 1, 3, 1, '#7a5530'); P(4, by, 2, 3, PAL.iron); }
    } else {
      const blade = u.side ? PAL.ironLight : PAL.steel;
      if (pose === 0) { P(2, by - 5, 1, 6, blade); P(1, by + 1, 3, 1, PAL.goldDark); }
      else if (pose === 1) { P(3, by + 1, 6, 1, blade); P(2, by, 1, 3, PAL.goldDark); if (u.side) P(6, by, 3, 2, blade); }
      else if (pose === 2) { P(3, by + 3, 1, 1, PAL.goldDark); P(4, by + 4, 1, 1, blade); P(5, by + 5, 1, 1, blade); P(6, by + 6, 1, 1, blade); }
      else { P(3, by - 1, 1, 5, blade); P(2, by + 3, 3, 1, PAL.goldDark); if (u.side) P(4, by - 1, 2, 2, blade); }
    }
    if (u.carryLadder) P(-5, by - 2, 11, 1, PAL.logLight);
    if (u.reg && u.reg.state === 'rout') { ctx.fillStyle = '#f2f2f2'; ctx.fillRect(fx, fy + by - 9, 1, 3); ctx.fillRect(fx, fy + by - 5, 1, 1); }
    if (u.T.kind === 'hero' && u.side === 0) { const t = this.time * 0.004; ctx.fillStyle = 'rgba(240,212,138,' + (0.25 + 0.15 * Math.sin(t)) + ')'; ctx.fillRect(fx - 1, fy + by - 9, 3, 1); }
  }
  drawWolf(ctx, u, fx, fy, flash, at) {
    const s = u.face >= 0 ? 1 : -1;
    const P = (dx, dy, w, h, c) => { ctx.fillStyle = flash ? '#fff' : c; ctx.fillRect(s > 0 ? fx + dx : fx - dx - w + 1, fy + dy, w, h); };
    const ph = Math.floor(u.walk * 6) % 4, l = [0, 1, 0, -1][ph];
    P(-6, -3, 2, 3, '#4f535a'); P(-3 + l, -3, 1, 3, '#4f535a'); P(2 - l, -3, 1, 3, '#4f535a'); P(4, -3, 1, 3, '#4f535a');
    P(-6, -7, 11, 4, '#7a7e86'); P(-6, -4, 11, 1, '#5a5e66'); P(-8, -8, 3, 2, '#7a7e86');
    P(4, -9, 4, 4, '#7a7e86'); P(7, -7, 2, 2, '#9aa0a8'); P(6, -8, 1, 1, '#e8c040'); P(5, -10, 1, 1, '#5a5e66');
    // rider
    P(-2, -12, 4, 5, PAL.leather); P(-1, -15, 3, 3, PAL.orc); P(1, -14, 1, 1, '#2a0a06');
    const atk = at >= 0 && at < 3;
    if (atk) { P(2, -11, 5, 1, PAL.ironLight); } else { P(2, -17, 1, 6, PAL.ironLight); }
  }
  drawCorpse(ctx, u, cx, cy) {
    const C = this.colorsOf(u), s = (u.id % 2) ? 1 : -1;
    const P = (dx, dy, w, h, c) => { ctx.fillStyle = c; ctx.fillRect(s > 0 ? cx + dx : cx - dx - w + 1, cy + dy, w, h); };
    if (u.type === 'wolf') { P(-6, -3, 12, 3, '#6a6e76'); P(5, -4, 3, 3, '#6a6e76'); P(-2, -5, 4, 2, PAL.leather); return; }
    P(-5, -2, 3, 2, u.side ? PAL.leatherDark : PAL.pants); P(-2, -3, 5, 3, C.tunic); P(-2, -1, 5, 1, C.tunicDark); P(3, -3, 3, 3, C.skin);
    if (!u.T.ranged) P(-1, -4, 6, 1, u.side ? PAL.ironLight : PAL.steel);
  }
  drawDying(ctx, u, k) {
    const fx = this.sx(u.x, u.y), fy = this.sy(u.x, u.y, u.z);
    if (k < 0.35) { ctx.globalAlpha = 1; this.drawUnit(ctx, Object.assign({}, u, { dead: false, hitTick: this.b.tick, px: u.x, py: u.y }), u.x, u.y, u.z); return; }
    const C = this.colorsOf(u), s = (u.id % 2) ? 1 : -1;
    const lift = Math.round((1 - Math.min(1, (k - 0.35) * 3)) * 4);
    ctx.globalAlpha = u.layer === 1 ? Math.max(0, 1 - (k - 0.35) * 1.6) : 1;
    this.drawCorpse(ctx, u, fx + s * lift, fy - lift);
    ctx.globalAlpha = 1;
  }
  ring(ctx, fx, fy, col) {
    ctx.fillStyle = col;
    ctx.fillRect(fx - 3, fy - 2, 7, 1); ctx.fillRect(fx - 3, fy + 2, 7, 1); ctx.fillRect(fx - 5, fy - 1, 2, 1); ctx.fillRect(fx + 4, fy - 1, 2, 1);
    ctx.fillRect(fx - 5, fy + 1, 2, 1); ctx.fillRect(fx + 4, fy + 1, 2, 1); ctx.fillRect(fx - 6, fy, 1, 1); ctx.fillRect(fx + 6, fy, 1, 1);
  }

  // ------------------------------------------------------------ engines
  drawEngine(ctx, e, x, y) {
    const fx = this.sx(x, y), fy = this.sy(x, y, 0), b = this.b;
    const flash = b.tick - e.hitTick < 1;
    const face = (e.fx - e.fy) >= 0 ? 1 : -1, down = (e.fx + e.fy) >= 0;
    const P = (dx, dy, w, h, c) => { ctx.fillStyle = flash ? '#fff' : c; ctx.fillRect(face > 0 ? fx + dx : fx - dx - w + 1, fy + dy, w, h); };
    const sel = this.selected.has(e);
    ctx.fillStyle = PAL.shadow; ctx.fillRect(fx - 12, fy - 2, 24, 4); ctx.fillRect(fx - 9, fy - 3, 18, 6);
    if (sel) { ctx.fillStyle = PAL.gold; ctx.fillRect(fx - 13, fy + 3, 26, 1); ctx.fillRect(fx - 13, fy - 4, 26, 1); ctx.fillRect(fx - 14, fy - 3, 1, 6); ctx.fillRect(fx + 13, fy - 3, 1, 6); }
    const roll = Math.floor((e.roll || 0) * 6) % 2;
    const wheel = (dx, dy) => { P(dx - 2, dy - 2, 5, 5, '#3a2614'); P(dx - 1, dy - 1, 3, 3, roll ? '#6b4426' : '#5a381c'); P(dx, dy, 1, 1, PAL.iron); };
    if (e.type === 'ram') {
      const at = b.tick - e.hitTick + this.alpha, sw = at >= 0 && at < 6 ? Math.round(Math.sin(Math.min(1, at / 3) * Math.PI) * 4) : 0;
      wheel(-8, -2); wheel(7, -2);
      P(-11, -8, 22, 5, PAL.logDark);
      P(-12 + sw, -9, 6 + 22, 3, PAL.log); P(15 + sw, -10, 4, 5, PAL.iron); P(18 + sw, -9, 1, 3, PAL.ironLight);
      for (let r = 0; r < 8; r++) P(-11 + r, -16 + r, 22 - r * 2 + 2, 1, r % 3 === 0 ? PAL.hideDark : PAL.hide);
      P(-12, -9, 1, 6, PAL.logEdge); P(10, -9, 1, 6, PAL.logEdge);
      P(-10, -17, 20, 1, PAL.hideDark);
    } else if (e.type === 'catapult') {
      const at = b.tick - e.fireTick + this.alpha;
      let ang;
      if (at >= 0 && at < 3) ang = -2.6 + (at / 3) * 2.0; else if (at >= 3 && at < 40) ang = -0.6 - Math.min(1, (at - 3) / 30) * 2.0; else ang = -2.6;
      if (e.assembled < 1 && !e.moving) ang = -2.6 + (1 - e.assembled) * 1.2;
      wheel(-9, -2); wheel(8, -2);
      P(-11, -6, 22, 3, PAL.logDark); P(-11, -7, 22, 1, PAL.log);
      P(-3, -16, 2, 10, PAL.log); P(2, -16, 2, 10, PAL.log); P(-4, -17, 9, 2, PAL.logDark);
      // arm
      const px0 = 0, py0 = -15, L = 15;
      const ex = Math.cos(ang) * L, ey = Math.sin(ang) * L;
      for (let i = 0; i <= L; i++) { const t = i / L; P(Math.round(px0 + ex * t), Math.round(py0 + ey * t), 2, 1, PAL.logLight); }
      P(Math.round(px0 - ex * 0.3) - 2, Math.round(py0 - ey * 0.3) - 1, 5, 4, PAL.iron);
      const loaded = e.ammo > 0 && !(at >= 0 && at < 30);
      P(Math.round(px0 + ex) - 1, Math.round(py0 + ey) - 1, 3, 2, PAL.leatherDark);
      if (loaded) P(Math.round(px0 + ex) - 1, Math.round(py0 + ey) - 3, 3, 2, PAL.stone);
      if (e.assembled < 1 && !e.moving && e.present >= e.D.crew && e.target) {
        ctx.fillStyle = '#1b1508'; ctx.fillRect(fx - 10, fy - 26, 20, 3);
        ctx.fillStyle = PAL.gold; ctx.fillRect(fx - 9, fy - 25, Math.round(18 * e.assembled), 1);
      }
      if (e.moving) { P(-11, -9, 22, 2, PAL.hideDark); }
    } else if (e.type === 'tower') {
      const hp = 44, tx = fx, ty = fy - 12;
      this.block(ctx, tx, ty, hp, null, flash ? '#fff' : '#6b4426', flash ? '#fff' : '#523219');
      if (!flash) {
        // wet hides against fire arrows, three storeys, on both faces
        for (let k = 0; k < 3; k++) for (let i = 1; i < 15; i++) {
          ctx.fillStyle = (i + k * 2) % 5 === 0 ? PAL.hideDark : PAL.hide;
          ctx.fillRect(tx - 16 + i, ty + 8 + (i >> 1) - hp + 3 + k * 14, 1, 10);
          ctx.fillStyle = (i + k * 2) % 5 === 0 ? shade(PAL.hideDark, -0.25) : shade(PAL.hide, -0.22);
          ctx.fillRect(tx + i, ty + 16 - ((i + 1) >> 1) - hp + 3 + k * 14, 1, 10);
        }
        // storey beams and corner posts
        ctx.fillStyle = PAL.logEdge;
        for (let k = 0; k < 4; k++) for (let i = 0; i < 16; i++) { ctx.fillRect(tx - 16 + i, ty + 8 + (i >> 1) - hp + 1 + k * 14, 1, 2); ctx.fillRect(tx + i, ty + 16 - ((i + 1) >> 1) - hp + 1 + k * 14, 1, 2); }
        ctx.fillRect(tx - 16, ty + 8 - hp, 2, hp); ctx.fillRect(tx - 1, ty + 16 - hp, 2, hp); ctx.fillRect(tx + 14, ty + 8 - hp, 2, hp);
        // arrow slits with archers' glints
        ctx.fillStyle = '#1e140c';
        for (const [sx2, sy2] of [[-11, 8], [-6, 10], [5, 10], [10, 8]]) ctx.fillRect(tx + sx2, ty - hp + 18 + sy2, 2, 4);
        if (e.present >= 3 && Math.floor(this.time / 400) % 3 === 0) { ctx.fillStyle = '#e8e2cf'; ctx.fillRect(tx - 10, ty - hp + 27, 1, 1); }
      }
      this.diamond(ctx, tx, ty - hp, PAL.plank);
      ctx.fillStyle = PAL.logEdge;
      for (let i = 0; i < 16; i += 4) { ctx.fillRect(tx - 16 + i, ty + 8 + (i >> 1) - hp - 5, 2, 5); ctx.fillRect(tx + i, ty + 16 - (i >> 1) - hp - 5, 2, 5); }
      ctx.fillStyle = PAL.logLight; ctx.fillRect(tx - 16, ty + 8 - hp - 5, 1, 5);
      // wheels in front of the body
      wheel(-12, 2); wheel(-4, 6); wheel(4, 6); wheel(12, 2);
      // the bridge: swings down from the top on ropes
      if (e.wall != null && (e.state === 'docked' || e.state === 'docking')) {
        const wx = e.wall % b.W + 0.5, wy = Math.floor(e.wall / b.W) + 0.5;
        const k = e.state === 'docked' ? 1 : e.progress;
        const ax = tx, ay = ty - hp + 6, bx = this.sx(wx, wy), by = this.sy(wx, wy, 17);
        const ex = ax + (bx - ax) * k, ey = ay + (by - ay) * k - (1 - k) * 26;
        for (let i = 0; i <= 24; i++) { const t = i / 24; ctx.fillStyle = i % 3 ? '#b07a44' : PAL.plankDark; ctx.fillRect(Math.round(ax + (ex - ax) * t) - 4, Math.round(ay + (ey - ay) * t), 9, 3); }
        ctx.fillStyle = PAL.logEdge;
        for (let i = 0; i <= 24; i += 2) { const t = i / 24; ctx.fillRect(Math.round(ax + (ex - ax) * t) - 5, Math.round(ay + (ey - ay) * t) - 1, 1, 2); ctx.fillRect(Math.round(ax + (ex - ax) * t) + 5, Math.round(ay + (ey - ay) * t) - 1, 1, 2); }
        ctx.fillStyle = '#cdb48a';
        for (let i = 0; i <= 12; i++) { const t = i / 12; ctx.fillRect(Math.round(tx + (ex - tx) * t), Math.round(ty - hp - 12 + (ey - (ty - hp - 12)) * t), 1, 1); }
      }
      ctx.fillStyle = PAL.logEdge; ctx.fillRect(tx, ty - hp - 18, 1, 18);
      const wv = Math.round(Math.sin(this.time * 0.006) * 1.5);
      ctx.fillStyle = '#3c64b4'; ctx.fillRect(tx + 1, ty - hp - 17, 8, 5); ctx.fillRect(tx + 1 + wv, ty - hp - 12, 7, 2);
      ctx.fillStyle = '#f0d48a'; ctx.fillRect(tx + 4, ty - hp - 16, 2, 2);
    } else if (e.type === 'mantlet') {
      wheel(-5, -1); wheel(5, -1);
      for (let i = 0; i < 12; i++) P(-6 + i, -13 + (i >> 2), 1, 11, i % 3 === 0 ? PAL.logDark : PAL.log);
      P(-6, -9, 12, 1, PAL.iron); P(-6, -5, 12, 1, PAL.iron);
      P(-8, -6, 3, 1, PAL.logDark);
    } else if (e.type === 'wagon') {
      wheel(-7, -1); wheel(6, -1);
      P(-10, -7, 20, 5, PAL.plankDark); P(-10, -8, 20, 1, PAL.plank);
      for (let i = 0; i < 5; i++) P(-8 + i * 3, -10 - (i % 2), 3, 3, i % 2 ? PAL.stone : PAL.stoneLight);
      P(-9, -12, 8, 2, PAL.logLight); P(-9, -11, 8, 1, PAL.logDark);
      // ox
      P(11, -8, 9, 5, '#7a5a3a'); P(19, -9, 3, 3, '#7a5a3a'); P(21, -10, 1, 1, '#e8e0cc'); P(12, -3, 1, 3, '#5a3a20'); P(17, -3, 1, 3, '#5a3a20');
      if (e.queue && e.queue.length) {
        const q = e.queue[0], D = CR.ENGINES[q.type];
        // scaffold where the new engine appears
        const sx = this.sx(x - 1.6, y + 0.2), sy = this.sy(x - 1.6, y + 0.2, 0);
        const k = q.p / D.build;
        ctx.fillStyle = PAL.logDark;
        ctx.fillRect(sx - 8, sy - 14, 1, 14); ctx.fillRect(sx + 7, sy - 14, 1, 14); ctx.fillRect(sx - 8, sy - 14, 16, 1);
        ctx.fillStyle = PAL.log; ctx.fillRect(sx - 7, sy - 3 - Math.round(k * 9), 14, Math.round(k * 9) + 1);
        if (Math.random() < 0.2) this.part({ x: x - 1.6, y: y + 0.2, z: 6 + k * 8, vz: 0.6, g: 0.1, c: '#fff1b0', kind: 'spark', max: 8 });
        ctx.fillStyle = '#1b1508'; ctx.fillRect(sx - 9, sy - 20, 18, 3); ctx.fillStyle = PAL.gold; ctx.fillRect(sx - 8, sy - 19, Math.round(16 * k), 1);
      }
    }
    // health bar when damaged
    if (e.hp < e.maxHp) {
      const w = 18, hh = e.type === 'tower' ? 80 : 22;
      ctx.fillStyle = '#1b1508'; ctx.fillRect(fx - w / 2 - 1, fy - hh - 1, w + 2, 3);
      ctx.fillStyle = e.hp / e.maxHp > 0.5 ? '#7fd39a' : e.hp / e.maxHp > 0.25 ? '#f0b04a' : '#ff6b5e';
      ctx.fillRect(fx - w / 2, fy - hh, Math.round(w * e.hp / e.maxHp), 1);
    }
    if (e.moving && Math.random() < 0.25) this.part({ x: x + (Math.random() - 0.5) * 0.8, y: y + (Math.random() - 0.5) * 0.8, z: 0, vz: 0.2, g: -0.01, c: '#a99577', kind: 'dust', max: 30, s: 2 });
  }
  drawLadder(ctx, e, fallK) {
    const b = this.b, W = b.W;
    const fx0 = e.foot % W + 0.5, fy0 = Math.floor(e.foot / W) + 0.5, wx = e.wall % W + 0.5, wy = Math.floor(e.wall / W) + 0.5;
    const footX = fx0 + (wx - fx0) * 0.25, footY = fy0 + (wy - fy0) * 0.25;
    const ax = this.sx(footX, footY), ay = this.sy(footX, footY, 0);
    let bx = this.sx(wx - (wx - fx0) * 0.45, wy - (wy - fy0) * 0.45), by = this.sy(wx, wy, 19);
    let k = e.state === 'raising' ? e.progress : 1;
    if (fallK != null) k = 1 - fallK * 1.3;
    // rotate the top around the foot: lying flat away from the wall at k=0
    const flatX = this.sx(fx0 + (fx0 - wx) * 1.2, fy0 + (fy0 - wy) * 1.2), flatY = this.sy(fx0 + (fx0 - wx) * 1.2, fy0 + (fy0 - wy) * 1.2, 0);
    const kk = Math.max(0, Math.min(1, k));
    bx = flatX + (bx - flatX) * kk; by = flatY + (by - flatY) * kk;
    if (fallK != null && fallK > 0.8) ctx.globalAlpha = Math.max(0, (1 - fallK) * 5);
    const n = Math.max(2, Math.round(Math.hypot(bx - ax, by - ay) / 3));
    for (let i = 0; i <= n; i++) {
      const t = i / n, x = Math.round(ax + (bx - ax) * t), y = Math.round(ay + (by - ay) * t);
      ctx.fillStyle = PAL.logLight; ctx.fillRect(x - 3, y, 1, 3); ctx.fillRect(x + 2, y, 1, 3);
      ctx.fillStyle = PAL.logDark; ctx.fillRect(x - 2, y + 1, 4, 1);
    }
    ctx.globalAlpha = 1;
    if (e.push > 2 && fallK == null) { ctx.fillStyle = '#ff6b5e'; ctx.fillRect(bx - 1, by - 8, 2, 4); ctx.fillRect(bx - 1, by - 3, 2, 1); }
  }

  // ------------------------------------------------------------ projectiles and particles
  projPos(p, t) {
    const k = Math.min(1, t / p.dur);
    return { x: p.x0 + (p.x1 - p.x0) * k, y: p.y0 + (p.y1 - p.y0) * k, z: p.z0 + (p.z1 - p.z0) * k + 4 * p.arc * k * (1 - k) };
  }
  drawProjectiles(ctx) {
    for (const p of this.b.projectiles) {
      const t = (p.pt ?? p.t) + (p.t - (p.pt ?? p.t)) * this.alpha + this.alpha * 0;
      const a = this.projPos(p, t), q = this.projPos(p, t + 0.35);
      const ax = this.sx(a.x, a.y), ay = this.sy(a.x, a.y, a.z), qx = this.sx(q.x, q.y), qy = this.sy(q.x, q.y, q.z);
      const gx = this.sx(a.x, a.y), gy = this.sy(a.x, a.y, 0);
      if (p.kind === 'stone') {
        const k = t / p.dur, sz = k > 0.7 ? 3 : 2;
        ctx.fillStyle = 'rgba(0,0,0,' + (0.1 + 0.25 * k) + ')'; ctx.fillRect(gx - sz, gy - 1, sz * 2 + 1, 2);
        ctx.fillStyle = PAL.stoneDark; ctx.fillRect(ax - 2, ay - 2, 4, 4); ctx.fillStyle = PAL.stoneLight; ctx.fillRect(ax - 1, ay - 2, 2, 1);
        if (Math.random() < 0.4) this.part({ x: a.x, y: a.y, z: a.z, g: 0, c: 'rgba(200,190,170,0.6)', kind: 'trail', max: 10, s: 1 });
      } else {
        ctx.fillStyle = 'rgba(0,0,0,0.25)'; ctx.fillRect(gx, gy, 1, 1);
        const dx = qx - ax, dy = qy - ay, l = Math.hypot(dx, dy) || 1, ux = dx / l, uy = dy / l;
        const len = p.kind === 'bolt' ? 6 : 3;
        ctx.fillStyle = p.kind === 'bolt' ? '#3a2a1a' : '#e6dcc4';
        for (let i = 0; i < len; i++) ctx.fillRect(Math.round(ax - ux * i), Math.round(ay - uy * i), 1, 1);
        ctx.fillStyle = '#ffffff'; ctx.fillRect(Math.round(ax + ux), Math.round(ay + uy), 1, 1);
      }
    }
  }
  drawParts(ctx) {
    for (const p of this.parts) {
      const x = this.sx(p.x, p.y), y = this.sy(p.x, p.y, p.z), k = p.life / p.max;
      let s = p.s;
      if (p.kind === 'dust' || p.kind === 'smoke' || p.kind === 'steam') { s = Math.round(p.s + k * (p.kind === 'smoke' ? 4 : 3)); ctx.globalAlpha = (1 - k) * (p.kind === 'smoke' ? 0.55 : 0.45); }
      else if (p.kind === 'spark') ctx.globalAlpha = 1 - k;
      else ctx.globalAlpha = 1;
      ctx.fillStyle = p.c;
      ctx.fillRect(x - (s >> 1), y - (s >> 1), s, s);
    }
    ctx.globalAlpha = 1;
  }

  // ------------------------------------------------------------ screen-space overlay: banners, floaters
  drawScreen(m) {
    const b = this.b;
    if (this.showBanners) for (const r of b.regs) {
      if (r.dead || !r.count) continue;
      if (r.side === 1 && r.ai === 'archers' && !this.selected.has(r) && this.hoverReg !== r) continue;
      let lead = null, bz = 0;
      for (const u of r.alive) if (!u.crewOf) { lead = u; bz = Math.max(bz, u.z); break; }
      if (!lead) continue;
      const p = this.w2s(r.cx, r.cy, bz + 26);
      if (p.x < -40 || p.y < -40 || p.x > this.cssW + 40 || p.y > this.cssH + 40) continue;
      this.banner(m, p.x, p.y, r);
    }
    for (const f of this.floaters) {
      const k = f.t / (f.big ? 2200 : 1100);
      const p = this.w2s(f.x, f.y, f.z + k * (f.big ? 16 : 12));
      m.globalAlpha = Math.min(1, (1 - k) * 2);
      m.font = (f.big ? '700 15px ' : '600 12px ') + 'Inter, -apple-system, "Segoe UI", sans-serif';
      m.textAlign = 'center';
      m.fillStyle = 'rgba(10,8,4,0.8)'; m.fillText(f.s, p.x + 1, p.y + 1);
      m.fillStyle = f.c; m.fillText(f.s, p.x, p.y);
    }
    m.globalAlpha = 1;
  }
  banner(m, x, y, r) {
    const sel = this.selected.has(r), hov = this.hoverReg === r, enemy = r.side === 1;
    const w = enemy ? 16 : 22, h = enemy ? 12 : 16;
    x = Math.round(x); y = Math.round(y);
    m.fillStyle = 'rgba(0,0,0,0.5)'; m.fillRect(x - 1, y - h - 10, 2, h + 14);
    m.fillStyle = '#2a1d10'; m.fillRect(x, y - h - 10, 1, h + 14);
    m.fillStyle = enemy ? '#7a1c16' : r.color;
    m.fillRect(x + 1, y - h - 10, w, h);
    m.beginPath(); m.moveTo(x + 1, y - 10); m.lineTo(x + 1 + w / 2, y - 6); m.lineTo(x + 1 + w, y - 10); m.fill();
    if (sel || hov) { m.strokeStyle = sel ? '#f0d48a' : 'rgba(255,255,255,0.6)'; m.lineWidth = sel ? 2 : 1; m.strokeRect(x + 0.5, y - h - 10.5, w + 1, h + 1); }
    m.fillStyle = '#fff7e2'; m.textAlign = 'center'; m.font = '700 11px Inter, -apple-system, sans-serif';
    if (!enemy) m.fillText(r.num ? String(r.num) : CR.iconChar(r), x + 1 + w / 2, y - h + 1);
    else m.fillText(CR.iconChar(r), x + 1 + w / 2, y - h);
    // bars: strength and morale
    const bw = 28, bx = x - 13, by = y - 4;
    m.fillStyle = 'rgba(8,10,14,0.75)'; m.fillRect(bx - 1, by - 1, bw + 2, 6);
    m.fillStyle = enemy ? '#d86a5e' : '#7fd39a'; m.fillRect(bx, by, Math.round(bw * r.count / r.startCount), 2);
    m.fillStyle = r.state === 'rout' ? '#ff6b5e' : r.state === 'waver' ? '#f0b04a' : '#8fb8ea'; m.fillRect(bx, by + 3, Math.round(bw * Math.max(0, r.morale) / 100), 1);
    if (r.state !== 'ok' || r.signalWait || r.blocked) {
      m.font = '600 11px Inter, -apple-system, sans-serif'; m.textAlign = 'left';
      const t = r.state === 'rout' ? 'бегут' : r.state === 'waver' ? 'дрогнули' : r.signalWait && r.pending ? 'ждут ' + (r.pending.signal === 'A' ? 'А' : 'Б') : 'нет пути';
      m.fillStyle = 'rgba(8,10,14,0.75)'; const tw = m.measureText(t).width; m.fillRect(x + w + 4, y - h - 10, tw + 8, 15);
      m.fillStyle = r.state === 'rout' || r.blocked ? '#ff6b5e' : '#f0b04a'; m.fillText(t, x + w + 8, y - h + 1);
    }
  }

  // ------------------------------------------------------------ overlay helpers for variants (world px, on the buffer)
  groundRing(ctx, x, y, r, col, dash, z) {
    const n = Math.max(24, Math.round(r * 40));
    ctx.fillStyle = col;
    for (let i = 0; i < n; i++) {
      if (dash && ((i + Math.floor(this.time / 120)) % 4 >= 2)) continue;
      const a = i / n * Math.PI * 2;
      ctx.fillRect(this.sx(x + Math.cos(a) * r, y + Math.sin(a) * r), this.sy(x + Math.cos(a) * r, y + Math.sin(a) * r, z || 0), 1, 1);
    }
  }
  groundDisc(ctx, x, y, r, col, z) {
    ctx.fillStyle = col;
    const X = this.wx(x, y), Y = this.wy(x, y, z || 0), rx = r * 22.6, ry = r * 11.3;
    for (let i = -Math.ceil(ry); i <= Math.ceil(ry); i++) { const w = Math.round(rx * Math.sqrt(Math.max(0, 1 - (i * i) / (ry * ry)))); ctx.fillRect(Math.round(X - w), Math.round(Y + i), w * 2, 1); }
  }
  tileHi(ctx, c, col, z) {
    const b = this.b, x = c % b.W, y = (c / b.W) | 0;
    this.diamond(ctx, this.sx(x, y), this.sy(x, y, z || 0), col);
  }
  dotLine(ctx, pts, col, gap) {
    ctx.fillStyle = col; gap = gap || 4;
    let acc = (this.time / 40) % gap;
    for (let i = 1; i < pts.length; i++) {
      const a = pts[i - 1], bb = pts[i];
      const ax = this.wx(a.x, a.y), ay = this.wy(a.x, a.y, a.z || 0), bx = this.wx(bb.x, bb.y), by = this.wy(bb.x, bb.y, bb.z || 0);
      const l = Math.hypot(bx - ax, by - ay);
      for (let d = gap - acc; d < l; d += gap) ctx.fillRect(Math.round(ax + (bx - ax) * d / l), Math.round(ay + (by - ay) * d / l), 1, 1);
      acc = (acc + l) % gap;
    }
  }
  arc(ctx, x0, y0, z0, x1, y1, z1, h, col) {
    const pts = [];
    for (let i = 0; i <= 28; i++) { const k = i / 28; pts.push({ x: x0 + (x1 - x0) * k, y: y0 + (y1 - y0) * k, z: z0 + (z1 - z0) * k + 4 * h * k * (1 - k) }); }
    this.dotLine(ctx, pts, col, 3);
  }
  ghost(ctx, x, y, col, z) {
    const X = this.sx(x, y), Y = this.sy(x, y, z || 0);
    ctx.fillStyle = col; ctx.fillRect(X - 2, Y - 1, 5, 2); ctx.fillRect(X - 1, Y - 2, 3, 4); ctx.fillRect(X, Y - 8, 1, 6);
  }
}
CR.Renderer = Renderer;
CR.iconChar = function (r) {
  const t = r.type;
  return t === 'sword' ? '⚔' : t === 'spear' ? '↑' : t === 'archer' || t === 'orcArcher' ? '➶' : t === 'wolf' ? 'W' : t === 'orc' ? '⚔' : '•';
};
})(typeof window !== 'undefined' ? window : globalThis);
