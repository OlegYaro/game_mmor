/* Combat redesign prototypes: shared battle simulation.
 * No DOM here, so node can run it headless (see README, "Проверка").
 * Fixed 10 Hz tick, seeded RNG; positions are floats only because this is a browser prototype
 * (the Core version would keep them in fixed point, see README).
 */
(function (root) {
'use strict';
const CR = root.CR = root.CR || {};
CR.TICK_MS = 100;

// ------------------------------------------------------------------ helpers
function mulberry(seed) {
  let a = seed >>> 0;
  return function () {
    a = (a + 0x6D2B79F5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
function clamp(v, a, b) { return v < a ? a : v > b ? b : v; }
function hyp(ax, ay, bx, by) { const dx = ax - bx, dy = ay - by; return Math.sqrt(dx * dx + dy * dy); }
function hash2(x, y) { let h = (x * 374761393 + y * 668265263) | 0; h = Math.imul(h ^ (h >>> 13), 1274126177); return ((h ^ (h >>> 16)) >>> 0) / 4294967296; }
CR.mulberry = mulberry; CR.clamp = clamp; CR.hyp = hyp; CR.hash2 = hash2;

class Heap {
  constructor() { this.n = []; this.p = []; }
  get size() { return this.n.length; }
  push(n, p) {
    const N = this.n, P = this.p; let i = N.length; N.push(n); P.push(p);
    while (i > 0) { const j = (i - 1) >> 1; if (P[j] <= p) break; N[i] = N[j]; P[i] = P[j]; i = j; }
    N[i] = n; P[i] = p;
  }
  pop() {
    const N = this.n, P = this.p; const rn = N[0]; this.top = P[0];
    const ln = N.pop(), lp = P.pop(); const L = N.length;
    if (L) {
      let i = 0;
      for (;;) {
        const l = 2 * i + 1, r = l + 1; let m = i, mp = lp;
        if (l < L && P[l] < mp) { m = l; mp = P[l]; }
        if (r < L && P[r] < mp) { m = r; mp = P[r]; }
        if (m === i) break;
        N[i] = N[m]; P[i] = P[m]; i = m;
      }
      N[i] = ln; P[i] = lp;
    }
    return rn;
  }
}

// ------------------------------------------------------------------ content
// Numbers are prototype numbers, close to data/combat/units.json where a unit already exists.
CR.UNITS = {
  sword:     { name: 'Мечник', hp: 70, atk: 4, def: 5, dmg: [6, 10], cd: 10, range: 0.95, speed: 0.15, kind: 'inf', morale: 70, shield: true },
  spear:     { name: 'Копейщик', hp: 66, atk: 3, def: 4, dmg: [6, 9], cd: 11, range: 1.35, speed: 0.14, kind: 'inf', morale: 70, antiCav: 2.2 },
  archer:    { name: 'Лучник', hp: 48, atk: 3, def: 2, dmg: [5, 8], cd: 16, range: 9.5, speed: 0.16, kind: 'ranged', morale: 60, ranged: true, melee: [2, 4] },
  crew:      { name: 'Расчёт', hp: 46, atk: 2, def: 2, dmg: [2, 5], cd: 12, range: 0.95, speed: 0.15, kind: 'crew', morale: 55 },
  hero:      { name: 'Вождь', hp: 340, atk: 8, def: 8, dmg: [15, 23], cd: 8, range: 1.15, speed: 0.2, kind: 'hero', morale: 90 },
  orc:       { name: 'Орк-рубака', hp: 74, atk: 4, def: 3, dmg: [7, 11], cd: 10, range: 0.95, speed: 0.145, kind: 'inf', morale: 70 },
  orcArcher: { name: 'Орк-лучник', hp: 50, atk: 3, def: 2, dmg: [4, 7], cd: 16, range: 9.5, speed: 0.15, kind: 'ranged', morale: 60, ranged: true, melee: [2, 4] },
  wolf:      { name: 'Волчий всадник', hp: 92, atk: 5, def: 3, dmg: [8, 12], cd: 10, range: 1.0, speed: 0.27, kind: 'cav', morale: 65, charge: 1.6 },
  chief:     { name: 'Вождь орков', hp: 300, atk: 7, def: 6, dmg: [12, 18], cd: 9, range: 1.1, speed: 0.15, kind: 'hero', morale: 95 }
};
CR.ENGINES = {
  ram:      { name: 'Таран', hp: 420, crew: 4, speed: 0.075, def: 8, cost: { wood: 40 }, build: 220, cd: 34 },
  catapult: { name: 'Катапульта', hp: 220, crew: 3, speed: 0.06, def: 4, min: 4, max: 16, cd: 60, ammo: 10, assemble: 30, cost: { wood: 50, stone: 10 }, build: 320 },
  tower:    { name: 'Осадная башня', hp: 720, crew: 6, speed: 0.05, def: 6, cost: { wood: 90 }, build: 420, dock: 30 },
  mantlet:  { name: 'Мантелет', hp: 220, crew: 1, speed: 0.12, def: 6, cost: { wood: 15 }, build: 90 },
  wagon:    { name: 'Обоз', hp: 320, crew: 0, speed: 0.07, def: 4 },
  ladder:   { name: 'Лестница', hp: 40, cost: { wood: 6 }, build: 45 }
};
const K = { NONE: 0, WALL: 1, TOWER: 2, GATE: 3, RUBBLE: 4, HALL: 5, HUT: 6, STAIRS: 7 };
CR.K = K;
const DIR8 = [[1, 0, 1], [-1, 0, 1], [0, 1, 1], [0, -1, 1], [1, 1, 1.414], [1, -1, 1.414], [-1, 1, 1.414], [-1, -1, 1.414]];
const DIR4 = [[1, 0], [-1, 0], [0, 1], [0, -1]];

// ------------------------------------------------------------------ battle
class Battle {
  constructor(o) {
    o = o || {};
    this.W = o.w || 64; this.H = o.h || 64; this.N = this.W * this.H;
    this.seed = o.seed || 7; this.R = mulberry(this.seed);
    this.tick = 0;
    this.terrain = new Uint8Array(this.N); // 0 grass, 1 dirt, 2 tree, 3 rock
    this.kind = new Uint8Array(this.N);
    this.sidx = new Int16Array(this.N).fill(-1);
    this.structs = []; this.units = []; this.regs = []; this.engines = [];
    this.projectiles = []; this.fx = []; this.msgs = [];
    this.links = []; this.linkMap = new Map(); this.topo = 1; this.fields = new Map();
    this.buckets = new Array(this.N); for (let i = 0; i < this.N; i++) this.buckets[i] = [];
    this.signals = { A: false, B: false };
    this.nextId = 1; this.over = null; this.hallHold = 0;
    this.start = [0, 0]; this.kills = [0, 0];
    this.attackersOn = new Map();
    this.fort = null; this.hall = null; this.camp = { x: 52, y: 52 };
    this.catShots = 0; this.sallyAt = o.sallyAt || 900;
    this.wood = o.wood ?? 120; this.stones = o.stones ?? 30;
    this.opts = o;
  }

  rint(a, b) { return a + Math.floor(this.R() * (b - a + 1)); }
  idx(x, y) { return y * this.W + x; }
  inb(x, y) { return x >= 0 && y >= 0 && x < this.W && y < this.H; }
  cellOf(x, y) { return Math.floor(y) * this.W + Math.floor(x); }
  structAt(c) { const s = this.sidx[c]; return s >= 0 ? this.structs[s] : null; }

  passG(c) {
    if (this.terrain[c] >= 2) return false;
    const k = this.kind[c];
    if (k === K.NONE || k === K.RUBBLE || k === K.STAIRS) return true;
    if (k === K.GATE) return !this.structs[this.sidx[c]].alive;
    return false;
  }
  passW(c) {
    const k = this.kind[c];
    if (k === K.WALL || k === K.TOWER || k === K.GATE) return k === K.GATE || this.structs[this.sidx[c]].alive;
    return false;
  }
  pass(layer, c) { return layer ? this.passW(c) : this.passG(c); }
  canStand(layer, x, y) {
    if (x < 0 || y < 0 || x >= this.W || y >= this.H) return false;
    return this.pass(layer, Math.floor(y) * this.W + Math.floor(x));
  }
  hAt(layer, c) {
    if (!layer) return this.kind[c] === K.RUBBLE ? 3 : 0;
    const s = this.structAt(c); return s ? s.h * 8 : 0;
  }
  insideFort(x, y) { const f = this.fort; return f && x > f.x0 + 1 && x < f.x1 && y > f.y0 + 1 && y < f.y1; }

  // ---------------------------------------------------------------- map building
  genTerrain() {
    const R = this.R;
    for (let y = 0; y < this.H; y++) for (let x = 0; x < this.W; x++) {
      const c = this.idx(x, y);
      const n = (hash2(x >> 2, y >> 2) * 0.6 + hash2(x >> 1, y >> 1) * 0.25 + R() * 0.15);
      const edge = Math.min(x, y, this.W - 1 - x, this.H - 1 - y);
      if (edge < 3 && n > 0.35) this.terrain[c] = 2;
      else if (n > 0.86) this.terrain[c] = 2;
      else if (R() < 0.006) this.terrain[c] = 3;
    }
  }
  clearRect(x0, y0, x1, y1, t) {
    for (let y = y0; y <= y1; y++) for (let x = x0; x <= x1; x++) if (this.inb(x, y)) this.terrain[this.idx(x, y)] = t || 0;
  }
  road(ax, ay, bx, by, w) {
    const n = Math.ceil(Math.max(Math.abs(bx - ax), Math.abs(by - ay)) * 2);
    for (let i = 0; i <= n; i++) {
      const x = ax + (bx - ax) * i / n, y = ay + (by - ay) * i / n;
      for (let dy = -w; dy <= w; dy++) for (let dx = -w; dx <= w; dx++) {
        const cx = Math.floor(x + dx * 0.5), cy = Math.floor(y + dy * 0.5);
        if (this.inb(cx, cy) && this.kind[this.idx(cx, cy)] === K.NONE) this.terrain[this.idx(cx, cy)] = 1;
      }
    }
  }
  addStruct(kind, cells, hp, h, extra) {
    const s = Object.assign({ id: this.structs.length, kind, cells, hp, maxHp: hp, h, alive: true, side: 1 }, extra || {});
    let sx = 0, sy = 0;
    for (const c of cells) { this.sidx[c] = s.id; sx += c % this.W + 0.5; sy += Math.floor(c / this.W) + 0.5; }
    s.x = sx / cells.length; s.y = sy / cells.length;
    this.structs.push(s); return s;
  }

  // A rectangular orc fort: palisade with walkway, towers, a gate with a gatehouse and a cauldron, a hall in the middle.
  buildFort(f) {
    this.fort = f;
    const { x0, y0, x1, y1 } = f;
    this.clearRect(x0 - 3, y0 - 3, x1 + 3, y1 + 3, 0);
    const kindAt = (x, y) => {
      if (f.towers.some(t => t[0] === x && t[1] === y)) return K.TOWER;
      if (f.gate.some(g => g[0] === x && g[1] === y)) return K.GATE;
      return K.WALL;
    };
    for (let x = x0; x <= x1; x++) for (const y of [y0, y1]) this.setWall(x, y, kindAt(x, y));
    for (let y = y0 + 1; y < y1; y++) for (const x of [x0, x1]) this.setWall(x, y, kindAt(x, y));
    const gc = f.gate.map(g => this.idx(g[0], g[1]));
    this.gate = this.addStruct('gate', gc, f.gateHp || 700, 2, { cauldron: { cd: 40 } });
    for (const c of gc) this.kind[c] = K.GATE;
    this.gate.front = f.gateFront.map(g => this.idx(g[0], g[1]));
    this.gate.inner = f.gateInner.map(g => this.idx(g[0], g[1]));
    this.gate.out = f.gateOut;
    for (const [x, y] of f.stairs) { const c = this.idx(x, y); this.kind[c] = K.STAIRS; }
    const hc = [];
    for (let y = f.hall[1]; y < f.hall[1] + 3; y++) for (let x = f.hall[0]; x < f.hall[0] + 3; x++) { hc.push(this.idx(x, y)); this.kind[this.idx(x, y)] = K.HALL; }
    this.hall = this.addStruct('hall', hc, 5000, 3);
    for (const [hx, hy] of f.huts) {
      const cc = [];
      for (let y = hy; y < hy + 2; y++) for (let x = hx; x < hx + 2; x++) { cc.push(this.idx(x, y)); this.kind[this.idx(x, y)] = K.HUT; }
      this.addStruct('hut', cc, 600, 2);
    }
    if (f.ballista) { const t = this.structAt(this.idx(f.ballista[0], f.ballista[1])); t.ballista = { cd: 30, aim: null }; }
    this.rebuildLinks();
  }
  setWall(x, y, k) {
    const c = this.idx(x, y);
    if (this.sidx[c] >= 0) return;
    this.terrain[c] = 0;
    if (k === K.GATE) return; // added as one struct
    this.kind[c] = k;
    if (k === K.TOWER) this.addStruct('tower', [c], 520, 3);
    else this.addStruct('wall', [c], 260, 2);
  }

  // ---------------------------------------------------------------- navigation
  rebuildLinks() {
    const N = this.N, W = this.W, links = [];
    for (let c = 0; c < N; c++) {
      const k = this.kind[c];
      if (k !== K.STAIRS && k !== K.RUBBLE) continue;
      const x = c % W, y = (c / W) | 0;
      for (const [dx, dy] of DIR4) {
        const nx = x + dx, ny = y + dy; if (!this.inb(nx, ny)) continue;
        const nc = this.idx(nx, ny);
        if (this.passW(nc)) links.push({ a: c, b: N + nc, cost: k === K.STAIRS ? 2 : 3, kind: k === K.STAIRS ? 'stairs' : 'rubble' });
      }
    }
    for (const e of this.engines) {
      if (e.dead) continue;
      if (e.type === 'ladder' && e.state === 'up') links.push({ a: e.foot, b: N + e.wall, cost: 6, kind: 'ladder', ref: e });
      if (e.type === 'tower' && e.state === 'docked') links.push({ a: e.dockCell, b: N + e.wall, cost: 2, kind: 'bridge', ref: e });
    }
    this.links = links; this.linkMap = new Map();
    for (const L of links) {
      if (!this.linkMap.has(L.a)) this.linkMap.set(L.a, []);
      if (!this.linkMap.has(L.b)) this.linkMap.set(L.b, []);
      this.linkMap.get(L.a).push({ to: L.b, L });
      this.linkMap.get(L.b).push({ to: L.a, L });
    }
    this.topo++; this.fields.clear();
  }
  nodePass(n) { return n >= this.N ? this.passW(n - this.N) : this.passG(n); }
  field(goals, key) {
    key = key || goals.join(',');
    const f = this.fields.get(key);
    if (f) return f;
    const N = this.N, W = this.W, H = this.H, dist = new Float64Array(N * 2).fill(Infinity);
    const heap = new Heap();
    for (const g of goals) if (this.nodePass(g)) { dist[g] = 0; heap.push(g, 0); }
    while (heap.size) {
      const n = heap.pop(), d = heap.top;
      if (d > dist[n]) continue;
      const layer = n >= N ? 1 : 0, c = n - layer * N, cx = c % W, cy = (c / W) | 0;
      for (let i = 0; i < 8; i++) {
        const dx = DIR8[i][0], dy = DIR8[i][1];
        const nx = cx + dx, ny = cy + dy;
        if (nx < 0 || ny < 0 || nx >= W || ny >= H) continue;
        const nc = ny * W + nx;
        if (!this.pass(layer, nc)) continue;
        if (dx && dy && (!this.pass(layer, cy * W + nx) || !this.pass(layer, ny * W + cx))) continue;
        const m = layer * N + nc, nd = d + DIR8[i][2];
        if (nd < dist[m]) { dist[m] = nd; heap.push(m, nd); }
      }
      const ls = this.linkMap.get(n);
      if (ls) for (const e of ls) { const nd = d + e.L.cost; if (nd < dist[e.to]) { dist[e.to] = nd; heap.push(e.to, nd); } }
    }
    if (this.fields.size > 80) this.fields.clear();
    this.fields.set(key, dist);
    return dist;
  }
  nodeOf(u) { return (u.layer ? this.N : 0) + this.cellOf(u.x, u.y); }
  stormGoals() {
    if (!this._storm) {
      const g = [];
      for (const c of this.hall.cells) {
        const x = c % this.W, y = (c / this.W) | 0;
        for (const [dx, dy] of DIR4) { const nc = this.idx(x + dx, y + dy); if (this.kind[nc] !== K.HALL) g.push(nc); }
      }
      this._storm = g;
    }
    return this._storm;
  }
  // Nearest passable cell centre on a layer around (x, y), within r rings.
  snap(layer, x, y, r) {
    const cx = Math.floor(x), cy = Math.floor(y);
    if (this.inb(cx, cy) && this.pass(layer, this.idx(cx, cy))) return { x, y, c: this.idx(cx, cy) };
    let best = null, bd = 1e9;
    for (let ring = 1; ring <= (r || 4); ring++) {
      for (let dy = -ring; dy <= ring; dy++) for (let dx = -ring; dx <= ring; dx++) {
        if (Math.max(Math.abs(dx), Math.abs(dy)) !== ring) continue;
        const nx = cx + dx, ny = cy + dy;
        if (!this.inb(nx, ny) || !this.pass(layer, this.idx(nx, ny))) continue;
        const d = hyp(nx + 0.5, ny + 0.5, x, y);
        if (d < bd) { bd = d; best = { x: nx + 0.5, y: ny + 0.5, c: this.idx(nx, ny) }; }
      }
      if (best) return best;
    }
    return null;
  }
  lineOK(layer, x0, y0, x1, y1) {
    const d = hyp(x0, y0, x1, y1), n = Math.ceil(d * 2.5);
    for (let i = 1; i <= n; i++) {
      const x = x0 + (x1 - x0) * i / n, y = y0 + (y1 - y0) * i / n;
      if (!this.canStand(layer, x, y)) return false;
    }
    return true;
  }

  // ---------------------------------------------------------------- units and regiments
  addUnit(type, side, x, y, reg, layer) {
    const T = CR.UNITS[type];
    const u = {
      id: this.nextId++, type, T, side, reg: reg || null, x, y, z: 0, layer: layer || 0, px: x, py: y, pz: 0,
      hp: T.hp, maxHp: T.hp, cd: Math.floor(this.R() * T.cd), target: null, slot: null, trans: null, crewOf: null,
      dead: false, deadTick: 0, face: side ? -1 : 1, walk: 0, atkTick: -99, hitTick: -99, busy: 0, storm: false,
      directOK: false, buf: {}, carry: 0, ctrl: null, moved: 0, stillTicks: 0, isUnit: true
    };
    u.z = this.hAt(u.layer, this.cellOf(x, y)); u.pz = u.z;
    this.units.push(u);
    if (reg) { reg.units.push(u); reg.alive.push(u); }
    this.start[side]++;
    return u;
  }
  addReg(o) {
    const T = CR.UNITS[o.type];
    const reg = {
      id: this.nextId++, side: o.side, type: o.type, name: o.name || T.name, color: o.color || '#3c64b4', num: o.num || 0,
      units: [], alive: [], startCount: o.count, morale: o.morale ?? T.morale, maxMorale: o.maxMorale || 85, state: 'ok',
      formation: o.formation || 'line', width: o.width || Math.max(4, Math.ceil(o.count / 3)), fx: o.fx ?? 0, fy: o.fy ?? -1,
      ax: o.x, ay: o.y, layer: o.layer || 0, order: { kind: 'hold' }, queue: [], goals: null, ladders: o.ladders || 0,
      ai: o.ai || null, rally: o.rally || { x: o.x, y: o.y }, blocked: null, quiet: 0, home: null, lossFactor: 1,
      icon: o.icon || o.type, isReg: true, cx: o.x, cy: o.y, signalWait: false, stance: null
    };
    this.regs.push(reg);
    if (o.cells) {
      for (let i = 0; i < o.count; i++) {
        const c = o.cells[i % o.cells.length], x = c % this.W + 0.5 + (this.R() - 0.5) * 0.3, y = Math.floor(c / this.W) + 0.5 + (this.R() - 0.5) * 0.3;
        const u = this.addUnit(o.type, o.side, x, y, reg, reg.layer);
        u.slot = { x, y, layer: reg.layer };
      }
      reg.home = reg.units.map(u => ({ x: u.slot.x, y: u.slot.y, layer: reg.layer }));
    } else {
      for (let i = 0; i < o.count; i++) this.addUnit(o.type, o.side, o.x, o.y, reg, reg.layer);
      this.setSlots(reg, o.x, o.y, reg.fx, reg.fy, reg.width, reg.formation, reg.layer, true);
      reg.home = reg.units.map(u => ({ x: u.slot.x, y: u.slot.y, layer: reg.layer }));
    }
    this.regCenter(reg);
    return reg;
  }

  // Offsets of a formation in (file, back) tile units, front rank first.
  formationOffsets(n, width, formation) {
    const out = [];
    if (formation === 'wedge') {
      let k = 0;
      while (out.length < n) { for (let i = 0; i < 2 * k + 1 && out.length < n; i++) out.push([(i - k) * 0.8, k * 0.8]); k++; }
      return out;
    }
    const sp = formation === 'loose' ? 1.35 : formation === 'shield' ? 0.62 : 0.85;
    const w = formation === 'column' ? Math.min(3, width) : Math.max(1, width);
    for (let i = 0; i < n; i++) {
      const rank = Math.floor(i / w), rowCount = Math.min(w, n - rank * w), file = i % w;
      out.push([(file - (rowCount - 1) / 2) * sp, rank * sp]);
    }
    return out;
  }
  slotPositions(reg, ax, ay, fx, fy, width, formation, layer, n) {
    const offs = this.formationOffsets(n, width, formation);
    const rx = -fy, ry = fx;
    return offs.map(([f, b]) => {
      let x = ax + rx * f - fx * b, y = ay + ry * f - fy * b;
      const s = this.snap(layer, x, y, 4);
      if (s && (Math.floor(s.x) !== Math.floor(x) || Math.floor(s.y) !== Math.floor(y))) { x = s.x; y = s.y; }
      return { x, y, layer };
    });
  }
  setSlots(reg, ax, ay, fx, fy, width, formation, layer, teleport) {
    const us = reg.alive.filter(u => !u.crewOf);
    const n = us.length; if (!n) return;
    const len = Math.hypot(fx, fy) || 1; fx /= len; fy /= len;
    reg.ax = ax; reg.ay = ay; reg.fx = fx; reg.fy = fy; reg.width = width; reg.formation = formation; reg.layer = layer;
    const slots = this.slotPositions(reg, ax, ay, fx, fy, width, formation, layer, n);
    const rx = -fy, ry = fx;
    const key = (x, y) => [-(x * fx + y * fy), x * rx + y * ry];
    const su = us.map(u => ({ u, k: key(u.x, u.y) }));
    const ss = slots.map(s => ({ s, k: key(s.x, s.y) }));
    // Ranks: sort by depth, then cut into rows of `width` and sort each row along the front, so lines do not cross.
    const cut = (arr) => {
      arr.sort((a, b) => a.k[0] - b.k[0]);
      const w = formation === 'column' ? Math.min(3, width) : width, rows = [];
      for (let i = 0; i < arr.length; i += w) rows.push(arr.slice(i, i + w).sort((a, b) => a.k[1] - b.k[1]));
      return rows.flat();
    };
    const A = cut(su), B = cut(ss);
    for (let i = 0; i < n; i++) {
      const u = A[i].u, s = B[i].s;
      u.slot = s;
      if (teleport) { u.x = u.px = s.x; u.y = u.py = s.y; u.z = u.pz = this.hAt(layer, this.cellOf(s.x, s.y)); u.layer = layer; }
    }
  }
  regCenter(reg) {
    let sx = 0, sy = 0, n = 0;
    for (const u of reg.alive) { if (u.crewOf) continue; sx += u.x; sy += u.y; n++; }
    if (n) { reg.cx = sx / n; reg.cy = sy / n; }
    reg.count = n;
    return reg;
  }

  // Orders: move, hold, attack (reg/engine), attackMove (node), assault (wall cells), storm (into the fort),
  // hitGate, retreat, follow (unit). `queue` adds after the current one; `signal` waits for signal A/B.
  order(reg, o, queue) {
    if (reg.dead) return;
    if (reg.state === 'rout') { this.say(`${reg.name}: бегут и не слышат приказов`, 'bad', reg.cx, reg.cy); return; }
    if (queue && reg.order && reg.order.kind !== 'hold') { reg.queue.push(o); return; }
    reg.queue = [];
    this.applyOrder(reg, o);
  }
  applyOrder(reg, o) {
    if (o.signal && !this.signals[o.signal]) { reg.pending = o; reg.signalWait = true; o = { kind: 'hold' }; }
    else { reg.pending = null; reg.signalWait = false; }
    reg.order = o; reg.blocked = null; reg.goals = null; reg.orderTick = this.tick;
    for (const u of reg.alive) { u.storm = false; if (o.kind !== 'hold') u.target = null; }
    const N = this.N;
    switch (o.kind) {
      case 'move': case 'retreat': {
        const layer = o.layer || 0;
        const s = this.snap(layer, o.x, o.y, 4);
        if (!s) { reg.blocked = 'Туда не пройти'; break; }
        this.setSlots(reg, s.x, s.y, o.fx ?? reg.fx, o.fy ?? reg.fy, o.width || reg.width, o.formation || reg.formation, layer, false);
        reg.goals = [layer * N + s.c];
        this.checkReach(reg);
        break;
      }
      case 'hold': {
        for (const u of reg.alive) if (!u.crewOf) u.slot = { x: u.x, y: u.y, layer: u.layer };
        break;
      }
      case 'attackMove': {
        reg.goals = [o.node];
        this.checkReach(reg);
        break;
      }
      case 'attack': {
        const t = o.target;
        reg.goals = [this.cellOf(t.cx ?? t.x, t.cy ?? t.y) + (t.layer ? N : 0)];
        break;
      }
      case 'storm': {
        reg.goals = o.node != null ? [o.node] : this.stormGoals();
        this.checkReach(reg);
        break;
      }
      case 'hitGate': {
        reg.goals = this.gate.alive ? this.gate.front.slice() : this.stormGoals();
        break;
      }
      case 'assault': this.planAssault(reg, o); break;
      case 'follow': break;
    }
  }
  checkReach(reg) {
    if (!reg.goals || !reg.alive.length) return;
    const f = this.field(reg.goals);
    let ok = 0;
    for (const u of reg.alive) if (f[this.nodeOf(u)] < Infinity) ok++;
    if (!ok) {
      reg.blocked = this.gate && this.gate.alive && reg.side === 0
        ? 'Нет пути: ворота закрыты. Нужен таран, пролом, лестницы или осадная башня'
        : 'Нет пути к цели';
      this.say(`${reg.name}: ${reg.blocked.toLowerCase()}`, 'bad', reg.cx, reg.cy);
    }
  }
  // Ladders: pick up to reg.ladders wall cells around the clicked one, two apart, with a free foot outside.
  planAssault(reg, o) {
    const N = this.N, W = this.W;
    const f0 = this.field(o.cells.map(c => N + c));
    const reach = reg.alive.some(u => f0[this.nodeOf(u)] < Infinity);
    reg.assault = { spots: [], wall: o.cells[0] };
    if (reach) { reg.goals = o.cells.map(c => N + c); return; }
    if (reg.ladders <= 0) {
      reg.blocked = 'Нет лестниц: постройте их в обозе или подведите осадную башню';
      this.say(`${reg.name}: нет лестниц`, 'bad', reg.cx, reg.cy);
      reg.order = { kind: 'hold' }; this.applyOrder(reg, reg.order); reg.blocked = 'Нет лестниц: постройте их в обозе или подведите осадную башню';
      return;
    }
    const w0 = o.cells[0], x0 = w0 % W, y0 = (w0 / W) | 0;
    const cand = [];
    for (let r = 0; r <= 6; r++) for (const sgn of r ? [-1, 1] : [1]) {
      for (const [ax, ay] of [[1, 0], [0, 1]]) {
        const x = x0 + ax * r * sgn, y = y0 + ay * r * sgn;
        if (!this.inb(x, y)) continue;
        const c = this.idx(x, y);
        if (this.kind[c] !== K.WALL || !this.structs[this.sidx[c]].alive) continue;
        const foot = this.outerFoot(c);
        if (foot < 0) continue;
        if (this.engines.some(e => e.type === 'ladder' && !e.dead && e.wall === c)) continue;
        if (cand.some(k => k.c === c)) continue;
        cand.push({ c, foot, r });
      }
    }
    cand.sort((a, b) => a.r - b.r);
    const spots = [];
    for (const k of cand) {
      if (spots.length >= reg.ladders) break;
      const kx = k.c % W, ky = (k.c / W) | 0;
      if (spots.some(s => Math.abs(s.c % W - kx) + Math.abs(((s.c / W) | 0) - ky) < 2)) continue;
      spots.push(k);
    }
    if (!spots.length) { reg.blocked = 'Здесь лестницу не поставить: нет подножия'; this.say(reg.blocked, 'bad', reg.cx, reg.cy); return; }
    reg.assault.spots = spots;
    reg.goals = spots.map(s => s.foot);
  }
  outerFoot(c) {
    const W = this.W, x = c % W, y = (c / W) | 0, f = this.fort;
    for (const [dx, dy] of DIR4) {
      const nx = x + dx, ny = y + dy; if (!this.inb(nx, ny)) continue;
      const nc = this.idx(nx, ny);
      const outside = nx < f.x0 || nx > f.x1 || ny < f.y0 || ny > f.y1;
      if (outside && this.passG(nc)) return nc;
    }
    return -1;
  }

  // ---------------------------------------------------------------- engines
  addEngine(type, side, x, y, o) {
    const D = CR.ENGINES[type];
    const e = {
      id: this.nextId++, type, D, side, x, y, px: x, py: y, hp: D.hp, maxHp: D.hp, crew: [], present: 0, dead: false,
      fx: o && o.fx || -0.7, fy: o && o.fy || -0.7, goal: null, target: null, state: 'idle', assembled: type === 'catapult' ? 0 : 1,
      cd: 0, ammo: D.ammo || 0, ammoMax: D.ammo || 0, aim: { key: null, n: 0 }, fireTick: -99, hitTick: -99, moving: false,
      isEngine: true, name: (o && o.name) || D.name, queue: [], stones: 0, wood: 0, progress: 0, layer: 0, z: 0, why: []
    };
    if (type === 'wagon') { e.stones = this.stones; e.wood = this.wood; }
    this.engines.push(e);
    if (o && o.crew) for (let i = 0; i < o.crew; i++) {
      const u = this.addUnit('crew', side, x + (this.R() - 0.5), y + 0.8 + (this.R() - 0.5) * 0.4, null);
      u.crewOf = e; e.crew.push(u);
    }
    return e;
  }
  addLadder(reg, spot) {
    const e = this.addEngine('ladder', reg.side, spot.foot % this.W + 0.5, Math.floor(spot.foot / this.W) + 0.5);
    e.wall = spot.c; e.foot = spot.foot; e.state = 'raising'; e.progress = 0; e.reg = reg; e.climbers = 0; e.push = 0;
    reg.ladders--;
    this.fx.push({ t: 'text', x: e.x, y: e.y, z: 10, s: 'Лестница!', c: '#f0d48a' });
    return e;
  }
  crewEngine(reg, e) {
    const need = Math.max(0, e.D.crew - e.crew.filter(u => !u.dead).length);
    if (!need) { this.say(`${e.name}: расчёт уже полный`, 'info', e.x, e.y); return 0; }
    const cand = reg.alive.filter(u => !u.crewOf && u.T.kind !== 'hero').sort((a, b) => hyp(a.x, a.y, e.x, e.y) - hyp(b.x, b.y, e.x, e.y));
    const take = cand.slice(0, need);
    for (const u of take) { u.crewOf = e; e.crew.push(u); u.target = null; }
    this.say(`${reg.name}: ${take.length} в расчёт «${e.name}»`, 'good', e.x, e.y);
    return take.length;
  }
  releaseCrew(e) {
    for (const u of e.crew) if (!u.dead && u.crewOf === e) { u.crewOf = null; if (u.reg) u.slot = { x: u.x, y: u.y, layer: u.layer }; }
    e.crew = e.crew.filter(u => !u.reg && !u.dead);
    for (const u of e.crew) u.crewOf = e;
  }
  engineOrder(e, o) {
    if (e.dead) return;
    if (o.kind === 'move') { e.goal = { x: o.x, y: o.y }; e.target = null; e.state = 'idle'; this.undock(e); }
    else if (o.kind === 'target') {
      e.target = o.target;
      if (e.type === 'ram') {
        const s = o.target.s;
        const front = s.kind === 'gate' ? s.front : [this.outerFoot(s.cells[0])].filter(c => c >= 0);
        if (!front.length) { this.say('Таран сюда не подъедет', 'bad', e.x, e.y); e.target = null; return; }
        let best = front[0], bd = 1e9;
        for (const c of front) { const d = hyp(c % this.W + 0.5, Math.floor(c / this.W) + 0.5, e.x, e.y); if (d < bd) { bd = d; best = c; } }
        e.goal = { x: best % this.W + 0.5, y: Math.floor(best / this.W) + 0.5 };
      } else if (e.type === 'tower') {
        const c = o.target.cell, foot = this.outerFoot(c);
        if (foot < 0 || this.kind[c] !== K.WALL) { this.say('Башню можно подвести только к целой стене с ровным подходом', 'bad', e.x, e.y); e.target = null; return; }
        this.undock(e);
        e.wall = c; e.dockCell = foot; e.goal = { x: foot % this.W + 0.5, y: Math.floor(foot / this.W) + 0.5 }; e.state = 'idle';
      } else if (e.type === 'catapult') {
        e.goalKeep = true;
      }
    }
  }
  undock(e) {
    if (e.type === 'tower' && e.state === 'docked') { e.state = 'idle'; this.rebuildLinks(); }
  }
  enginePos(t) {
    if (!t) return null;
    if (t.kind === 'struct') { const c = t.cell ?? t.s.cells[0]; return { x: c % this.W + 0.5, y: Math.floor(c / this.W) + 0.5, z: t.s.alive ? t.s.h * 8 : 3, s: t.s }; }
    if (t.kind === 'point') return { x: t.x, y: t.y, z: 0 };
    if (t.kind === 'unit') return t.u.dead ? null : { x: t.u.x, y: t.u.y, z: t.u.z };
    if (t.kind === 'engine') return t.e.dead ? null : { x: t.e.x, y: t.e.y, z: 6 };
    return null;
  }
  catDispersion(e, tx, ty) {
    const d = hyp(e.x, e.y, tx, ty);
    const key = Math.round(tx) + ':' + Math.round(ty);
    const n = e.aim.key === key ? e.aim.n : 0;
    return (0.3 + 0.075 * d) * Math.max(0.35, 1 - 0.22 * n);
  }
  // Checklist for "why does it not work": [{ok, text}], first failing item is the reason.
  diagnose(e) {
    const D = e.D, out = [], add = (ok, text) => out.push({ ok, text }), warn = (bad, text) => out.push({ ok: true, warn: !!bad, text });
    if (e.dead) { add(false, 'Уничтожено'); return out; }
    const crewN = e.crew.filter(u => !u.dead).length;
    if (D.crew && e.type === 'tower' && e.state === 'docked') warn(e.present < 3, `Расчёт ${e.present} из ${D.crew}: мосту люди не нужны, стрелки башни молчат без 3`);
    else if (D.crew) add(e.present >= D.crew, `Расчёт ${e.present} из ${D.crew} рядом` + (crewN < D.crew ? ` (живых ${crewN}): выделите полк и ПКМ по орудию` : e.present < D.crew ? ': люди отстали' : ''));
    if (e.type === 'catapult') {
      const p = this.enginePos(e.target);
      add(!!p, p ? 'Цель задана' : 'Нет цели: ПКМ по стене, башне или воротам');
      add(e.ammo > 0, `Камни ${e.ammo} из ${e.ammoMax}` + (e.ammo ? '' : ': подвезите обоз ближе 5 клеток'));
      if (p) {
        const d = hyp(e.x, e.y, p.x, p.y);
        add(d >= D.min && d <= D.max, d < D.min ? `Слишком близко: ${d.toFixed(1)} < ${D.min}` : d > D.max ? `Далеко: ${d.toFixed(1)} > ${D.max} клеток` : `Дальность ${d.toFixed(1)} (от ${D.min} до ${D.max})`);
        const r = this.catDispersion(e, p.x, p.y);
        const hit = Math.min(1, (0.75 * 0.75) / (r * r));
        add(true, `Разброс ±${r.toFixed(1)} кл., попадание в клетку ≈ ${Math.round(hit * 100)} %` + (e.aim.n ? `, пристрелка ${e.aim.n}` : ''));
        if (p.s && p.s.alive) {
          const shots = Math.ceil(p.s.hp / 67 / Math.max(0.15, hit));
          warn(shots > e.ammo, `До пролома ≈ ${shots} камней` + (shots > e.ammo ? ' — не хватит, подвезите обоз' : ', хватит'));
        }
        const allies = this.units.filter(u => !u.dead && u.side === e.side && hyp(u.x, u.y, p.x, p.y) < r + 1.3).length;
        if (allies) warn(true, `В зоне падения ${allies} своих — камень бьёт всех`);
      }
      add(!e.moving, e.moving ? 'На ходу разобрана: остановите, чтобы собрать' : e.assembled < 1 ? `Сборка ${Math.round(e.assembled * 100)} %` : 'Собрана');
    } else if (e.type === 'ram') {
      const t = e.target && e.target.s;
      add(!!t, t ? (t.kind === 'gate' ? 'Цель: ворота' : 'Цель: стена') : 'Нет цели: ПКМ по воротам');
      if (t) {
        const at = e.goal && hyp(e.x, e.y, e.goal.x, e.goal.y) < 0.6;
        add(at, at ? 'У ворот' : 'Едет к воротам');
        add(t.alive, t.alive ? `Ворота ${t.hp} из ${t.maxHp}: ≈ ${Math.ceil(t.hp / 52)} ударов, ${Math.ceil(t.hp / 52) * 3.4 | 0} с` : 'Ворота выбиты');
        const caul = this.gate && this.gate.alive && this.cauldronManned();
        if (t === this.gate) warn(caul, caul ? 'Над воротами котёл с маслом: снимите защитников над воротами лучниками' : 'Котёл молчит');
      }
    } else if (e.type === 'tower') {
      add(!!e.wall, e.wall != null ? 'Цель: участок стены' : 'Нет цели: ПКМ по стене');
      if (e.wall != null) add(e.state === 'docked', e.state === 'docked' ? 'Мост опущен: ведите полки (ПКМ по стене)' : e.state === 'docking' ? `Опускает мост ${Math.round(e.progress * 100)} %` : 'Едет к стене');
    } else if (e.type === 'mantlet') {
      add(true, 'Укрывает от стрел тех, кто стоит за щитом (2 клетки)');
    } else if (e.type === 'wagon') {
      add(true, `Камни ${e.stones}, дерево ${e.wood}`);
      add(true, 'Пополняет катапульты в 5 клетках');
      if (e.queue.length) add(true, `Строит: ${CR.ENGINES[e.queue[0].type].name} ${Math.round(e.queue[0].p / CR.ENGINES[e.queue[0].type].build * 100)} %`);
    } else if (e.type === 'ladder') {
      add(e.state === 'up', e.state === 'up' ? 'Стоит у стены' : e.state === 'raising' ? 'Поднимают' : 'Упала');
      if (e.state === 'up') add(e.push < 5, e.push >= 5 ? 'Её отталкивают! Нужны свои наверху' : 'Держится');
    }
    if (e.side === 0 && e.type !== 'wagon' && e.type !== 'ladder') {
      const bal = this.structs.find(s => s.ballista && s.alive && hyp(s.x, s.y, e.x, e.y) <= 15.5);
      if (bal) warn(true, `Под баллистой: ${hyp(bal.x, bal.y, e.x, e.y).toFixed(1)} кл. до угловой башни (бьёт на 15,5). Отведите или снесите башню`);
    }
    if (e.hp < e.maxHp * 0.35) warn(true, `Сильно повреждено: ${e.hp} из ${e.maxHp}`);
    return out;
  }
  cauldronManned() {
    const g = this.gate;
    return this.units.some(u => !u.dead && u.side === 1 && u.layer === 1 && !u.trans && hyp(u.x, u.y, g.x, g.y) < 1.7);
  }
  queueBuild(wagon, type, toReg) {
    const D = CR.ENGINES[type];
    const c = D.cost || {};
    if ((c.wood || 0) > wagon.wood || (c.stone || 0) > wagon.stones) {
      this.say(`Не хватает: ${c.wood ? 'дерево ' + c.wood + ' (есть ' + wagon.wood + ')' : ''} ${c.stone ? 'камень ' + c.stone : ''}`, 'bad', wagon.x, wagon.y);
      return false;
    }
    wagon.wood -= c.wood || 0; wagon.stones -= c.stone || 0;
    wagon.queue.push({ type, p: 0, toReg });
    this.say(`Обоз: строим «${D.name}»`, 'info', wagon.x, wagon.y);
    return true;
  }

  // ---------------------------------------------------------------- messages
  say(text, kind, x, y) { this.msgs.push({ text, kind: kind || 'info', x, y, tick: this.tick }); }

  // ---------------------------------------------------------------- tick
  step() {
    if (this.over) return;
    this.tick++;
    for (const u of this.units) { u.px = u.x; u.py = u.y; u.pz = u.z; }
    for (const e of this.engines) { e.px = e.x; e.py = e.y; }
    for (const p of this.projectiles) p.pt = p.t;
    this.rebuildBuckets();
    if (this.tick % 10 === 0) this.ai();
    for (const r of this.regs) this.updateReg(r);
    for (const e of this.engines) this.updateEngine(e);
    this.updateStructs();
    for (const u of this.units) if (!u.dead) this.updateUnit(u);
    this.separate();
    this.updateProjectiles();
    if (this.tick % 10 === 0) this.checkEnd();
  }
  rebuildBuckets() {
    for (const b of this.touched || []) this.buckets[b].length = 0;
    const touched = this.touched = [];
    this.attackersOn.clear();
    for (const u of this.units) {
      if (u.dead) continue;
      const c = this.cellOf(u.x, u.y);
      if (!this.buckets[c].length) touched.push(c);
      this.buckets[c].push(u);
      if (u.target && u.target.isUnit) this.attackersOn.set(u.target.id, (this.attackersOn.get(u.target.id) || 0) + 1);
    }
  }
  // Soft separation: no two fighters on one spot (half neighbourhood, both pushed, never into a blocked cell).
  separate() {
    const W = this.W;
    for (const c of this.touched) {
      const cx = c % W, cy = (c / W) | 0, b = this.buckets[c];
      for (let i = 0; i < b.length; i++) {
        const u = b[i];
        if (u.dead || u.trans) continue;
        for (let dy = 0; dy <= 1; dy++) for (let dx = -1; dx <= 1; dx++) {
          if (dy === 0 && dx < 0) continue;
          const nx = cx + dx, ny = cy + dy;
          if (nx < 0 || ny < 0 || nx >= W || ny >= this.H) continue;
          const nb = this.buckets[ny * W + nx];
          for (let j = 0; j < nb.length; j++) {
            const v = nb[j];
            if (v === u || v.dead || v.trans || v.layer !== u.layer) continue;
            if (dx === 0 && dy === 0 && j <= i) continue;
            let ddx = v.x - u.x, ddy = v.y - u.y;
            const rr = (u.T.kind === 'cav' || v.T.kind === 'cav') ? 0.66 : (u.T.kind === 'hero' || v.T.kind === 'hero') ? 0.6 : 0.46;
            const d2 = ddx * ddx + ddy * ddy;
            if (d2 >= rr * rr) continue;
            let d = Math.sqrt(d2);
            if (d < 1e-4) { ddx = ((u.id % 7) - 3) * 0.01 + 0.013; ddy = ((v.id % 5) - 2) * 0.01 + 0.007; d = Math.hypot(ddx, ddy); }
            const k = (rr - d) * 0.5 / d, px = ddx * k, py = ddy * k;
            const wu = u.crewOf || u.busy > this.tick ? 0.15 : 1, wv = v.crewOf || v.busy > this.tick ? 0.15 : 1;
            if (this.canStand(u.layer, u.x - px * wu, u.y - py * wu)) { u.x -= px * wu; u.y -= py * wu; }
            if (this.canStand(v.layer, v.x + px * wv, v.y + py * wv)) { v.x += px * wv; v.y += py * wv; }
          }
        }
      }
    }
  }
  near(x, y, r, fn) {
    const x0 = Math.max(0, Math.floor(x - r)), x1 = Math.min(this.W - 1, Math.floor(x + r));
    const y0 = Math.max(0, Math.floor(y - r)), y1 = Math.min(this.H - 1, Math.floor(y + r));
    for (let cy = y0; cy <= y1; cy++) for (let cx = x0; cx <= x1; cx++) {
      const b = this.buckets[cy * this.W + cx];
      for (let i = 0; i < b.length; i++) fn(b[i]);
    }
  }
  tlayer(u) { return u.trans ? (u.trans.t >= 0.75 ? u.trans.toLayer : u.trans.fromLayer) : u.layer; }

  // ---------------------------------------------------------------- regiments
  updateReg(reg) {
    if (reg.dead) return;
    reg.alive = reg.alive.filter(u => !u.dead);
    if (!reg.alive.length) { reg.dead = true; return; }
    this.regCenter(reg);
    if ((this.tick + reg.id) % 5 === 0) this.morale(reg);
    if (reg.pending && this.signals[reg.pending.signal]) {
      const p = Object.assign({}, reg.pending, { signal: null });
      reg.pending = null; reg.signalWait = false;
      this.applyOrder(reg, p);
    }
    reg.signalWait = !!reg.pending;
    const o = reg.order;
    if (reg.signalWait) return;
    if (o.kind === 'attack') {
      const t = o.target;
      if (t.dead || (t.isReg && t.state === 'rout' && reg.side === 1)) { this.nextOrder(reg); return; }
      if (this.tick % 10 === 0) reg.goals = [this.cellOf(t.cx ?? t.x, t.cy ?? t.y) + (t.layer ? this.N : 0)];
    }
    if (o.kind === 'follow') {
      const h = o.unit;
      if (h.dead) { this.applyOrder(reg, { kind: 'hold' }); return; }
      if (this.tick % 5 === 0 && hyp(h.x, h.y, reg.ax, reg.ay) > 1.5) {
        const fx = h.fx ?? reg.fx, fy = h.fy ?? reg.fy;
        const bx = h.x - fx * (2 + (o.rank || 0) * 3), by = h.y - fy * (2 + (o.rank || 0) * 3);
        const s = this.snap(h.layer, bx, by, 3);
        if (s) { this.setSlots(reg, s.x, s.y, fx, fy, reg.width, reg.formation, h.layer, false); reg.goals = [(h.layer ? this.N : 0) + s.c]; }
      }
    }
    if (o.kind === 'assault' && reg.assault && reg.assault.spots.length) {
      for (const sp of reg.assault.spots) {
        if (sp.placed) continue;
        if (reg.ladders <= 0 && !sp.carrier) continue;
        const fx = sp.foot % this.W + 0.5, fy = Math.floor(sp.foot / this.W) + 0.5;
        const u = reg.alive.find(v => !v.crewOf && !v.trans && v.layer === 0 && hyp(v.x, v.y, fx, fy) < 0.8);
        if (u && reg.ladders > 0) { sp.placed = this.addLadder(reg, sp); u.busy = this.tick + 30; }
      }
      const up = reg.assault.spots.filter(s => s.placed && !s.placed.dead && s.placed.state === 'up');
      const wallGoals = up.map(s => this.N + s.c);
      if (wallGoals.length && (!reg.goals || reg.goals[0] < this.N)) reg.goals = wallGoals;
      if (!wallGoals.length && reg.goals && reg.goals[0] >= this.N) {
        // all ladders fell: back to the feet, or give up
        const left = reg.assault.spots.filter(s => !s.placed || s.placed.dead);
        if (reg.ladders > 0 && left.length) { for (const s of left) s.placed = null; reg.goals = left.map(s => s.foot); }
        else if (!reg.alive.some(u => u.layer === 1 || u.trans)) { reg.blocked = 'Лестницы сброшены, новых нет'; this.say(`${reg.name}: лестницы сброшены`, 'bad', reg.cx, reg.cy); this.applyOrder(reg, { kind: 'hold' }); }
      }
    }
    if ((o.kind === 'move' || o.kind === 'retreat') && reg.queue.length && this.tick % 5 === 0) {
      let near = 0;
      for (const u of reg.alive) if (u.slot && hyp(u.x, u.y, u.slot.x, u.slot.y) < 1.2) near++;
      if (near >= reg.alive.length * 0.7) this.nextOrder(reg);
    }
  }
  nextOrder(reg) {
    if (reg.queue.length) this.applyOrder(reg, reg.queue.shift());
    else this.applyOrder(reg, { kind: 'hold' });
  }
  heroNear(side, x, y, r) {
    for (const u of this.units) if (!u.dead && u.side === side && u.T.kind === 'hero' && hyp(u.x, u.y, x, y) < r) return u;
    return null;
  }
  morale(reg) {
    let en = 0, al = 0;
    this.near(reg.cx, reg.cy, 5, v => { if (v.side !== reg.side) en++; else al++; });
    const hero = this.heroNear(reg.side, reg.cx, reg.cy, 8);
    reg.lossFactor = hero ? 0.6 : 1;
    reg.heroNear = !!hero;
    const cap = hero ? 95 : reg.maxMorale;
    if (!en) { reg.quiet++; reg.morale = Math.min(cap, reg.morale + (reg.state === 'rout' ? 1.2 : 0.4)); }
    else {
      reg.quiet = 0;
      if (en > 2 * al + 2) reg.morale -= 0.8;
      if (hero && reg.morale < cap) reg.morale += 0.5;
    }
    reg.morale = clamp(reg.morale, 0, 100);
    const prev = reg.state;
    if (reg.state === 'rout') {
      if (reg.morale >= 40 && reg.quiet >= 6) {
        reg.state = 'ok'; this.say(`${reg.name} собрались`, reg.side ? 'info' : 'good', reg.cx, reg.cy);
        this.applyOrder(reg, { kind: 'hold' });
      }
    } else if (reg.morale < 15) {
      reg.state = 'rout'; reg.queue = []; reg.order = { kind: 'hold' };
      for (const u of reg.alive) { u.target = null; if (u.crewOf) { /* crew stay */ } }
      this.say(`${reg.name} бегут!`, reg.side ? 'good' : 'bad', reg.cx, reg.cy);
      this.fx.push({ t: 'text', x: reg.cx, y: reg.cy, z: 20, s: 'БЕГУТ!', c: reg.side ? '#7fd39a' : '#ff6b5e' });
      for (const r of this.regs) if (r !== reg && !r.dead && hyp(r.cx, r.cy, reg.cx, reg.cy) < 9) r.morale += r.side === reg.side ? -8 : 5;
    } else reg.state = reg.morale < 35 ? 'waver' : 'ok';
    if (prev !== reg.state && reg.state === 'waver') this.fx.push({ t: 'text', x: reg.cx, y: reg.cy, z: 20, s: 'дрогнули', c: '#f0b04a' });
  }
  modeOf(u) {
    const reg = u.reg;
    if (!reg) return u.side === 0 ? { eng: 1.6, chase: false, leash: 2 } : { eng: 3, chase: true, leash: 99 };
    const k = reg.order.kind;
    if (reg.signalWait) return { eng: 1.5, chase: false, leash: 1.5 };
    if (k === 'hold') return { eng: reg.ai === 'chief' ? 4 : 2.2, chase: false, leash: reg.ai === 'chief' ? 5 : 2.2 };
    if (k === 'move' || k === 'retreat' || k === 'follow') return { eng: k === 'retreat' ? 0 : k === 'follow' ? 1.6 : 1.1, chase: false, leash: 0.8, moving: true };
    if (k === 'assault') return { eng: u.layer === 1 || u.storm ? 5 : 1.6, chase: u.layer === 1 || u.storm, leash: 99 };
    if (k === 'hitGate') return { eng: 1.4, chase: false, leash: 99 };
    return { eng: 6, chase: true, leash: 99 };
  }

  // ---------------------------------------------------------------- units
  updateUnit(u) {
    if (u.cd > 0) u.cd--;
    if (u.trans) { this.advanceTrans(u); if (u.trans) return; }
    u.z = this.hAt(u.layer, this.cellOf(u.x, u.y));
    if (u.busy > this.tick) return;
    if (u.ctrl) { this.heroTick(u); return; }
    if (u.crewOf) { this.crewTick(u); return; }
    const reg = u.reg;
    if (reg && reg.state === 'rout') { this.flee(u); return; }
    const mode = this.modeOf(u);
    const R = u.T.ranged ? u.T.range + (u.layer === 1 ? 1.5 : 0) : mode.eng;
    if (u.target && (u.target.dead || (this.tick + u.id) % 6 === 0)) u.target = null;
    if (!u.target && (R > 0) && ((this.tick + u.id) % 3 === 0)) u.target = this.findTarget(u, R, mode);
    const t = u.target;
    if (t) {
      const d = hyp(u.x, u.y, t.x, t.y);
      if (u.T.ranged) {
        if (d <= 1.1 && this.tlayer(t) === u.layer) { this.meleeAttack(u, t); return; }
        if (d <= R) { if (!mode.moving || u.stillTicks > 0) { this.shoot(u, t, d); return; } }
      } else {
        const reach = u.T.range + (t.isEngine ? 0.6 : t.isStruct ? 0.85 : 0);
        if (d <= reach && (t.isEngine || t.isStruct || this.tlayer(t) === this.tlayer(u) || (t.trans && d < reach))) { this.meleeAttack(u, t); return; }
        if (d <= Math.max(mode.eng, 1.2) + 0.5) {
          const leashOK = !u.slot || mode.leash > 50 || hyp(t.x, t.y, u.slot.x, u.slot.y) < mode.leash + 0.5;
          if (leashOK && (t.isEngine || this.tlayer(t) === u.layer)) { this.moveToward(u, t.x, t.y, this.speedOf(u)); return; }
        }
      }
    }
    // Wall defenders drop stones on enemies right under the wall.
    if (u.layer === 1 && u.side === 1 && !u.T.ranged && u.cd === 0 && (this.tick + u.id) % 4 === 0) {
      let v = null;
      this.near(u.x, u.y, 1.6, w => { if (!v && w.side !== u.side && !w.dead && w.layer === 0 && !w.trans) v = w; });
      if (v) { u.cd = 18; u.atkTick = this.tick; this.hurt(v, this.rint(4, 8), u, 'stone'); this.fx.push({ t: 'drop', x: u.x, y: u.y, z: u.z, tx: v.x, ty: v.y }); return; }
    }
    this.followOrder(u, mode);
  }
  speedOf(u) {
    let s = u.T.speed;
    if (u.reg) { if (u.reg.state === 'waver') s *= 0.85; if (u.reg.state === 'rout') s *= 1.2; if (u.reg.formation === 'shield') s *= 0.7; }
    if (u.buf.haste > this.tick) s *= 1.3;
    if (u.buf.shield > this.tick) s *= 0.75;
    for (const e of this.engines) if (e.type === 'mantlet' && !e.dead && e.side === u.side && e.moving && hyp(e.x, e.y, u.x, u.y) < 2.2) { s = Math.min(s, 0.11); break; }
    return s;
  }
  findTarget(u, R, mode) {
    let best = null, bs = 1e9;
    const myL = u.layer, ranged = u.T.ranged;
    this.near(u.x, u.y, R, v => {
      if (v.side === u.side || v.dead) return;
      const d = hyp(u.x, u.y, v.x, v.y); if (d > R) return;
      const vl = this.tlayer(v);
      if (!ranged) {
        if (vl !== myL && !(v.trans && v.trans.kind === 'ladder' && myL === 1 && d < 1.6)) return;
        if (d > 1.6 && !this.lineOK(myL, u.x, u.y, v.x, v.y)) return;
      }
      if (v.reg && v.reg.state === 'rout' && !ranged && u.T.kind !== 'cav' && d > 1.5) return;
      let s = d + (this.attackersOn.get(v.id) || 0) * (ranged ? 0.1 : 0.7);
      if (v.trans && v.trans.kind === 'ladder') s -= 3;
      if (ranged && v.crewOf) s -= 1.5;
      if (s < bs) { bs = s; best = v; }
    });
    if (!best && u.reg && u.reg.order.kind === 'attack' && u.reg.order.target.isEngine && !ranged) {
      const e = u.reg.order.target;
      if (!e.dead && hyp(u.x, u.y, e.x, e.y) < 8) best = e;
    }
    if (!best && u.T.kind === 'cav') {
      for (const e of this.engines) if (!e.dead && e.side !== u.side && e.type !== 'ladder' && hyp(u.x, u.y, e.x, e.y) < 4) { best = e; break; }
    }
    if (!best && !ranged && u.reg && u.reg.order.kind === 'hitGate' && this.gate.alive && hyp(u.x, u.y, this.gate.x, this.gate.y) < 2.4) {
      return { isStruct: true, s: this.gate, x: this.gate.x, y: this.gate.y, dead: false };
    }
    return best;
  }
  followOrder(u, mode) {
    const reg = u.reg;
    if (!reg) return;
    const o = reg.order;
    let goals = reg.goals;
    if (o.kind === 'assault' && (u.layer === 1 || u.storm || this.insideFort(u.x, u.y))) { u.storm = true; goals = this.stormGoals(); }
    if (o.kind === 'storm' || o.kind === 'attackMove' || o.kind === 'attack' || o.kind === 'hitGate' || (o.kind === 'assault' && goals === reg.goals)) {
      if (!goals) return;
      const f = this.field(goals);
      const fd = f[this.nodeOf(u)];
      if (fd < 0.9 && o.kind !== 'assault') { u.stillTicks++; return; }
      if (o.kind === 'attack' && fd < 2.5) { this.moveToward(u, o.target.cx ?? o.target.x, o.target.cy ?? o.target.y, this.speedOf(u)); return; }
      if (fd < Infinity) { this.stepField(u, f); return; }
      u.stillTicks++;
      return;
    }
    const s = u.slot;
    if (!s) return;
    const d = hyp(u.x, u.y, s.x, s.y);
    if (d < 0.12) { u.stillTicks++; if (reg.fx) u.face = (reg.fx - reg.fy) >= 0 ? 1 : -1; return; }
    if ((this.tick + u.id) % 5 === 0) u.directOK = s.layer === u.layer && d < 14 && this.lineOK(u.layer, u.x, u.y, s.x, s.y);
    if (u.directOK) { this.moveToward(u, s.x, s.y, this.speedOf(u)); return; }
    if (goals) {
      const f = this.field(goals);
      if (f[this.nodeOf(u)] < Infinity && f[this.nodeOf(u)] > 0.5) { this.stepField(u, f); return; }
      if (s.layer === u.layer) this.moveToward(u, s.x, s.y, this.speedOf(u));
    } else if (s.layer === u.layer) this.moveToward(u, s.x, s.y, this.speedOf(u));
  }
  stepField(u, f) {
    const N = this.N, W = this.W, layer = u.layer;
    const c = this.cellOf(u.x, u.y), n = layer * N + c, here = f[n];
    let best = -1, bd = here, via = null;
    const cx = c % W, cy = (c / W) | 0;
    for (let i = 0; i < 8; i++) {
      const dx = DIR8[i][0], dy = DIR8[i][1], nx = cx + dx, ny = cy + dy;
      if (!this.inb(nx, ny)) continue;
      const m = n + dy * W + dx;
      if (f[m] < bd) {
        if (dx && dy && (!this.pass(layer, cy * W + nx) || !this.pass(layer, ny * W + cx))) continue;
        bd = f[m]; best = m; via = null;
      }
    }
    const ls = this.linkMap.get(n);
    if (ls) for (const e of ls) if (f[e.to] + e.L.cost * 0.5 < bd) { bd = f[e.to]; best = e.to; via = e.L; }
    if (best < 0) { u.stillTicks++; return; }
    const ccx = cx + 0.5, ccy = cy + 0.5;
    if (via) {
      if (hyp(u.x, u.y, ccx, ccy) < 0.45) this.startTrans(u, via, best);
      else this.moveToward(u, ccx, ccy, this.speedOf(u));
      return;
    }
    const bc = best - layer * N;
    let tx = bc % W + 0.5, ty = Math.floor(bc / W) + 0.5;
    // look one step further for smoother paths
    const bx = bc % W, by = (bc / W) | 0;
    let b2 = -1, bd2 = bd;
    for (let i = 0; i < 8; i++) {
      const nx = bx + DIR8[i][0], ny = by + DIR8[i][1];
      if (!this.inb(nx, ny)) continue;
      const m = layer * N + ny * W + nx;
      if (f[m] < bd2) { bd2 = f[m]; b2 = m; }
    }
    if (b2 >= 0) {
      const c2 = b2 - layer * N, x2 = c2 % W + 0.5, y2 = Math.floor(c2 / W) + 0.5;
      if (this.lineOK(layer, u.x, u.y, x2, y2)) { tx = x2; ty = y2; }
    }
    this.moveToward(u, tx, ty, this.speedOf(u));
  }
  moveToward(u, tx, ty, s) {
    const dx = tx - u.x, dy = ty - u.y, d = Math.sqrt(dx * dx + dy * dy);
    if (d < 0.02) return true;
    const st = Math.min(s, d), nx = u.x + dx / d * st, ny = u.y + dy / d * st;
    if (this.canStand(u.layer, nx, ny)) { u.x = nx; u.y = ny; }
    else if (this.canStand(u.layer, nx, u.y)) u.x = nx;
    else if (this.canStand(u.layer, u.x, ny)) u.y = ny;
    u.walk += st; u.stillTicks = 0;
    const sx = dx - dy; if (Math.abs(sx) > 0.05) u.face = sx > 0 ? 1 : -1;
    return d <= s;
  }
  startTrans(u, L, toNode) {
    const N = this.N, from = this.nodeOf(u);
    const toLayer = toNode >= N ? 1 : 0, toC = toNode - toLayer * N;
    if (L.kind === 'ladder') {
      const lad = L.ref;
      if (lad.dead || lad.state !== 'up') return;
      if (lad.climbers >= 1) { u.stillTicks++; return; }
      lad.climbers++;
    }
    if (L.kind === 'bridge') {
      const tw = L.ref; tw.crossing = tw.crossing || 0;
      if (tw.crossing >= 3) { u.stillTicks++; return; }
      tw.crossing++;
    }
    const fromLayer = u.layer;
    const tx = toC % this.W + 0.5, ty = Math.floor(toC / this.W) + 0.5;
    const dur = L.kind === 'ladder' ? 24 : L.kind === 'stairs' ? 6 : L.kind === 'bridge' ? 7 : 10;
    u.trans = { kind: L.kind, ref: L.ref, fx: u.x, fy: u.y, fz: u.z, tx, ty, tz: this.hAt(toLayer, toC), fromLayer, toLayer, t: 0, dur, up: toLayer > fromLayer, fromNode: from };
    u.target = null;
  }
  advanceTrans(u) {
    const tr = u.trans;
    if (tr.kind === 'ladder') {
      const lad = tr.ref;
      if (lad.dead || lad.state !== 'up') { // ladder pushed away while climbing
        u.trans = null; u.layer = 0;
        const s = this.snap(0, tr.fx, tr.fy, 3); if (s) { u.x = s.x; u.y = s.y; }
        u.z = 0; this.hurt(u, this.rint(12, 22), null, 'fall');
        return;
      }
      if (tr.up && tr.t >= 0.85) {
        let blocker = null;
        this.near(tr.tx, tr.ty, 0.9, v => { if (!blocker && v.side !== u.side && !v.dead && v.layer === 1 && !v.trans) blocker = v; });
        if (blocker) { // fight at the top of the ladder
          if (u.cd === 0 && !u.T.ranged) this.meleeAttack(u, blocker);
          this.lerpTrans(u); return;
        }
      }
    }
    tr.t += 1 / tr.dur;
    if (tr.t >= 1) {
      u.trans = null; u.layer = tr.toLayer; u.x = tr.tx; u.y = tr.ty; u.z = tr.tz;
      if (tr.kind === 'ladder' && !tr.ref.dead) tr.ref.climbers = Math.max(0, tr.ref.climbers - 1);
      if (tr.kind === 'bridge') tr.ref.crossing = Math.max(0, (tr.ref.crossing || 1) - 1);
      if (u.reg && u.reg.order.kind === 'assault' && u.layer === 1) u.storm = true;
      return;
    }
    this.lerpTrans(u);
  }
  lerpTrans(u) {
    const tr = u.trans, t = tr.t;
    u.x = tr.fx + (tr.tx - tr.fx) * t; u.y = tr.fy + (tr.ty - tr.fy) * t;
    u.z = tr.fz + (tr.tz - tr.fz) * (tr.kind === 'ladder' ? t : Math.min(1, t * 1.4));
    u.walk += 0.08;
  }
  flee(u) {
    const reg = u.reg;
    const goal = (reg.side ? this.stormGoals() : [this.cellOf(reg.rally.x, reg.rally.y)]);
    const f = this.field(goal, reg.side ? null : 'rally' + reg.id);
    const fd = f[this.nodeOf(u)];
    if (fd < 1.5 || fd === Infinity) { u.stillTicks++; return; }
    this.stepField(u, f);
  }
  crewTick(u) {
    const e = u.crewOf;
    if (e.dead) { u.crewOf = null; return; }
    const i = e.crew.indexOf(u);
    const back = e.type === 'catapult' ? 1.2 : e.type === 'tower' ? 1.5 : 0.9;
    const n = Math.max(1, e.crew.length);
    const side = ((i % 2) ? 1 : -1) * (0.35 + 0.45 * Math.floor(i / 2) / Math.max(1, n / 2));
    const fx = e.fx, fy = e.fy, rx = -fy, ry = fx;
    let sx = e.x - fx * back * (e.type === 'ram' ? (0.3 + 0.4 * (i >> 1)) : 1) + rx * side;
    let sy = e.y - fy * back * (e.type === 'ram' ? (0.3 + 0.4 * (i >> 1)) : 1) + ry * side;
    if (e.type === 'ram') { sx = e.x - fx * (0.5 * (i >> 1) - 0.2) + rx * ((i % 2) ? 0.35 : -0.35); sy = e.y - fy * (0.5 * (i >> 1) - 0.2) + ry * ((i % 2) ? 0.35 : -0.35); }
    const d = hyp(u.x, u.y, sx, sy);
    if (d > 4) { const f = this.field([this.cellOf(e.x, e.y)], 'eng' + e.id + ':' + this.cellOf(e.x, e.y)); if (f[this.nodeOf(u)] < Infinity) { this.stepField(u, f); return; } }
    // crew defend themselves when an enemy is right next to them
    if (!e.moving && (this.tick + u.id) % 4 === 0) {
      let v = null; this.near(u.x, u.y, 1.2, w => { if (!v && w.side !== u.side && !w.dead && w.layer === u.layer) v = w; });
      if (v) { this.meleeAttack(u, v); return; }
    }
    if (d > 0.05) {
      if (this.canStand(0, sx, sy)) this.moveToward(u, sx, sy, Math.max(this.speedOf(u), e.D.speed * 1.2));
      else this.moveToward(u, e.x, e.y, this.speedOf(u));
      if (e.type === 'ram' && d < 0.4) { u.x = sx; u.y = sy; }
    }
    u.face = (fx - fy) >= 0 ? 1 : -1;
  }
  heroTick(u) {
    const c = u.ctrl;
    if (c.vx || c.vy) {
      const l = Math.hypot(c.vx, c.vy);
      u.fx = c.vx / l; u.fy = c.vy / l;
      this.moveToward(u, u.x + c.vx / l, u.y + c.vy / l, this.speedOf(u) * (c.dash ? 3 : 1));
      if (c.dash) c.dash--;
      return;
    }
    if (u.cd === 0) {
      let v = null, bd = 9;
      this.near(u.x, u.y, 1.6, w => { if (w.side !== u.side && !w.dead && this.tlayer(w) === u.layer) { const d = hyp(u.x, u.y, w.x, w.y); if (d < bd) { bd = d; v = w; } } });
      if (v && bd <= u.T.range + 0.2) this.meleeAttack(u, v);
    }
  }

  // ---------------------------------------------------------------- combat
  meleeAttack(u, t) {
    if (u.cd > 0) return;
    u.cd = u.T.cd + (u.reg && u.reg.state === 'waver' ? 3 : 0);
    u.atkTick = this.tick;
    const sx = (t.x - u.x) - (t.y - u.y); if (Math.abs(sx) > 0.05) u.face = sx > 0 ? 1 : -1;
    const dm = u.T.ranged ? u.T.melee : u.T.dmg;
    let base = this.rint(dm[0], dm[1]);
    if (t.isStruct) { this.hitStruct(t.s, Math.max(1, Math.round(base * 0.18)), t.x, t.y, 'melee'); return; }
    if (t.isEngine) { this.hurtEngine(t, Math.max(1, Math.round(base * (u.T.kind === 'cav' ? 0.32 : 0.25))), u); return; }
    let atk = u.T.atk + (u.buf.rally > this.tick ? 2 : 0) - (u.reg && u.reg.state === 'waver' ? 1 : 0);
    let def = t.T.def + (t.reg && t.reg.formation === 'shield' ? 2 : 0) + (t.buf.shield > this.tick ? 2 : 0);
    if (t.trans && t.trans.kind === 'ladder') def -= 3;
    if (u.trans && u.trans.kind === 'ladder') atk -= 2;
    let mult = clamp(1 + 0.05 * (atk - def) * 2, 0.3, 3);
    if (t.T.kind === 'cav' && u.T.antiCav) mult *= u.T.antiCav;
    if (u.T.charge && u.walk - (u.lastChargeWalk || 0) > 3) { mult *= u.T.charge; u.lastChargeWalk = u.walk; if (t.reg) t.reg.morale -= 1.5; this.fx.push({ t: 'charge', x: t.x, y: t.y }); }
    if (u.reg && u.reg.formation === 'wedge' && u.reg.order.kind !== 'hold' && u.walk - (u.lastChargeWalk || 0) > 3) { mult *= 1.3; u.lastChargeWalk = u.walk; }
    if (t.reg && t.reg.alive.length > 2) {
      const dx = u.x - t.x, dy = u.y - t.y, l = Math.hypot(dx, dy) || 1;
      const dot = (dx * t.reg.fx + dy * t.reg.fy) / l;
      if (dot < -0.4) { mult *= 1.35; t.reg.morale -= 0.5; if (this.R() < 0.15) this.fx.push({ t: 'text', x: t.x, y: t.y, z: 14, s: 'с тыла!', c: '#ffb15e' }); }
    }
    this.hurt(t, Math.max(1, Math.round(base * mult)), u, 'melee');
    u.lastChargeWalk = u.walk;
  }
  shoot(u, t, d) {
    if (u.cd > 0) return;
    u.cd = u.T.cd + (u.reg && u.reg.state === 'waver' ? 4 : 0);
    u.atkTick = this.tick;
    const sx = (t.x - u.x) - (t.y - u.y); if (Math.abs(sx) > 0.05) u.face = sx > 0 ? 1 : -1;
    const lead = (t.isUnit && !t.trans) ? 0.4 : 0;
    const tx = t.x + (t.x - (t.px ?? t.x)) * lead * d, ty = t.y + (t.y - (t.py ?? t.y)) * lead * d;
    this.projectiles.push({ kind: 'arrow', x0: u.x, y0: u.y, z0: u.z + 8, x1: tx, y1: ty, z1: (t.z || 0) + 5, t: 0, pt: 0, dur: Math.round(4 + d * 0.9), arc: 6 + d * 2.4,
      side: u.side, target: t, src: u, atk: u.T.atk, dmg: u.T.dmg, dist: d, fromLayer: u.layer });
  }
  hurt(t, dmg, src, kind) {
    if (t.dead) return;
    if (t.trans && t.trans.kind === 'ladder' && kind !== 'fall') dmg = Math.round(dmg * 1.4);
    t.hp -= dmg; t.hitTick = this.tick;
    this.fx.push({ t: 'hit', x: t.x, y: t.y, z: t.z, kind, dmg, side: t.side });
    if (src && t.reg && src.reg) {
      if (t.reg.order.kind === 'hold' && t.reg.side === 0 && !t.target && !t.T.ranged && src.layer === t.layer) t.target = src;
    }
    if (t.hp <= 0) this.kill(t, src);
  }
  kill(u, src) {
    u.dead = true; u.deadTick = this.tick; u.hp = 0;
    this.kills[u.side ? 0 : 1]++;
    this.fx.push({ t: 'die', u });
    if (u.trans) {
      if (u.trans.kind === 'ladder' && !u.trans.ref.dead) u.trans.ref.climbers = Math.max(0, u.trans.ref.climbers - 1);
      if (u.trans.kind === 'bridge') u.trans.ref.crossing = Math.max(0, (u.trans.ref.crossing || 1) - 1);
    }
    if (u.reg) {
      u.reg.morale -= 110 / u.reg.startCount * u.reg.lossFactor;
      for (const r of this.regs) if (!r.dead && r !== u.reg && hyp(r.cx, r.cy, u.x, u.y) < 6) r.morale += r.side === u.side ? -0.6 : 0.3;
    }
    if (u.T.kind === 'hero') {
      this.say(u.side ? 'Вождь орков пал!' : 'Вождь ранен и унесён с поля!', u.side ? 'good' : 'bad', u.x, u.y);
      for (const r of this.regs) if (!r.dead && r.side === u.side) r.morale -= 25;
    }
  }
  hurtEngine(e, dmg, src) {
    if (e.dead) return;
    e.hp -= dmg; e.hitTick = this.tick;
    this.fx.push({ t: 'hit', x: e.x, y: e.y, z: 8, kind: 'wood', dmg, side: e.side });
    if (e.hp <= 0) {
      e.dead = true; e.hp = 0;
      this.fx.push({ t: 'engineDie', e });
      this.say(`${e.name} разбит${e.type === 'catapult' || e.type === 'ladder' ? 'а' : ''}!`, e.side ? 'good' : 'bad', e.x, e.y);
      for (const u of e.crew) if (u.crewOf === e) u.crewOf = null;
      if (e.type === 'tower' || e.type === 'ladder') this.rebuildLinks();
      if (e.type === 'tower') for (const u of this.units) if (!u.dead && u.trans && u.trans.ref === e) { u.trans = null; this.hurt(u, this.rint(15, 25), null, 'fall'); }
    }
  }
  hitStruct(s, dmg, x, y, kind) {
    if (!s.alive || s.kind === 'hall' || s.kind === 'hut') return;
    s.hp -= dmg; s.hitTick = this.tick;
    this.fx.push({ t: 'structHit', s, x, y, z: s.h * 8, dmg, kind });
    if (s.hp <= 0) this.destroyStruct(s);
  }
  destroyStruct(s) {
    s.alive = false; s.hp = 0;
    if (s.kind === 'gate') {
      this.fx.push({ t: 'gateBreak', s });
      this.say('Ворота пали! Ведите полки в проход: ПКМ по воротам', 'good', s.x, s.y);
    } else {
      for (const c of s.cells) this.kind[c] = K.RUBBLE;
      this.fx.push({ t: 'structDie', s, x: s.x, y: s.y, z: s.h * 8 });
      this.say(s.kind === 'tower' ? 'Башня рухнула!' : 'Пролом в стене!', 'good', s.x, s.y);
      for (const u of this.units) if (!u.dead && u.layer === 1 && s.cells.includes(this.cellOf(u.x, u.y))) {
        u.layer = 0; u.z = 3; this.hurt(u, s.kind === 'tower' ? this.rint(30, 50) : this.rint(12, 22), null, 'fall');
      }
      for (const e of this.engines) if (!e.dead && e.type === 'ladder' && s.cells.includes(e.wall)) { e.dead = true; this.fx.push({ t: 'ladderFall', e }); }
      for (const e of this.engines) if (!e.dead && e.type === 'tower' && s.cells.includes(e.wall) && e.state === 'docked') e.state = 'idle';
    }
    this.rebuildLinks();
  }

  // ---------------------------------------------------------------- engines tick
  updateEngine(e) {
    if (e.dead) return;
    const D = e.D;
    if (e.type === 'ladder') return this.ladderTick(e);
    e.crew = e.crew.filter(u => !u.dead && u.crewOf === e);
    let present = 0;
    for (const u of e.crew) if (hyp(u.x, u.y, e.x, e.y) < 1.9) present++;
    e.present = present;
    // movement
    e.moving = false;
    if (e.goal && e.state !== 'docked' && e.state !== 'docking') {
      const d = hyp(e.x, e.y, e.goal.x, e.goal.y);
      if (d > 0.12) {
        const sp = D.crew ? D.speed * Math.min(1, present / D.crew) * (present >= Math.ceil(D.crew / 2) ? 1 : 0) : D.speed;
        if (sp > 0) {
          e.moving = true;
          const gc = this.cellOf(e.goal.x, e.goal.y);
          const f = this.field([gc], 'eg' + gc);
          const fake = { x: e.x, y: e.y, layer: 0, walk: 0, stillTicks: 0, face: 1, buf: {}, T: { speed: sp } };
          if (d < 1.2 || f[this.cellOf(e.x, e.y)] === Infinity) this.moveToward(fake, e.goal.x, e.goal.y, sp);
          else this.stepField(fake, f);
          const mx = fake.x - e.x, my = fake.y - e.y, ml = Math.hypot(mx, my);
          if (ml > 0.001) { e.fx = e.fx * 0.8 + mx / ml * 0.2; e.fy = e.fy * 0.8 + my / ml * 0.2; const l = Math.hypot(e.fx, e.fy); e.fx /= l; e.fy /= l; }
          e.x = fake.x; e.y = fake.y; e.roll = (e.roll || 0) + ml;
        }
      } else if (!e.target || e.type === 'mantlet' || e.type === 'wagon') e.goal = null;
    }
    if (e.type === 'catapult') {
      if (e.moving) { e.assembled = Math.max(0, e.assembled - 0.1); return; }
      const p = this.enginePos(e.target);
      if (e.target && !p) { e.target = null; return; }
      if (!p || present < D.crew) return;
      if (e.assembled < 1) { e.assembled = Math.min(1, e.assembled + 1 / D.assemble); return; }
      const dx = p.x - e.x, dy = p.y - e.y, d = Math.hypot(dx, dy);
      if (d > 0.1) { e.fx = dx / d; e.fy = dy / d; }
      if (e.cd > 0) { e.cd--; return; }
      if (d < D.min || d > D.max || e.ammo <= 0) return;
      if (e.target.kind === 'struct' && !e.target.s.alive) { e.target = null; return; }
      const r = this.catDispersion(e, p.x, p.y);
      const a = this.R() * Math.PI * 2, rr = r * Math.sqrt(this.R());
      const ix = p.x + Math.cos(a) * rr, iy = p.y + Math.sin(a) * rr;
      const key = Math.round(p.x) + ':' + Math.round(p.y);
      e.aim = { key, n: e.aim.key === key ? e.aim.n + 1 : 1 };
      e.ammo--; e.cd = D.cd; e.fireTick = this.tick; this.catShots++;
      this.fx.push({ t: 'fire', e });
      const ic = this.cellOf(ix, iy), s = this.structAt(ic);
      const iz = s && s.alive && (s.kind === 'wall' || s.kind === 'tower' || s.kind === 'gate') ? s.h * 8 : 0;
      this.projectiles.push({ kind: 'stone', x0: e.x, y0: e.y, z0: 14, x1: ix, y1: iy, z1: iz, t: 0, pt: 0, dur: Math.round(14 + d * 1.1), arc: 50 + d * 7, side: e.side, src: e, aimX: p.x, aimY: p.y });
      return;
    }
    if (e.type === 'ram') {
      const t = e.target && e.target.s;
      if (!t || !e.goal || e.moving) { e.cd = Math.max(e.cd, 10); return; }
      if (!t.alive) { e.target = null; return; }
      if (hyp(e.x, e.y, e.goal.x, e.goal.y) > 0.6 || present < D.crew) return;
      const dx = t.x - e.x, dy = t.y - e.y, l = Math.hypot(dx, dy) || 1; e.fx = dx / l; e.fy = dy / l;
      if (e.cd > 0) { e.cd--; return; }
      e.cd = D.cd; e.hitTick = this.tick;
      const dmg = Math.round(this.rint(45, 60) * (t.kind === 'gate' ? 1 : 0.8));
      this.fx.push({ t: 'ramHit', e, x: t.x, y: t.y });
      this.hitStruct(t, dmg, e.x + e.fx * 0.7, e.y + e.fy * 0.7, 'ram');
      return;
    }
    if (e.type === 'tower') {
      if (e.wall != null && e.state !== 'docked' && e.dockCell != null) {
        const fx = e.dockCell % this.W + 0.5, fy = Math.floor(e.dockCell / this.W) + 0.5;
        if (hyp(e.x, e.y, fx, fy) < 0.15) {
          if (!this.passW(e.wall)) { e.state = 'idle'; e.wall = null; return; }
          e.state = 'docking'; e.progress += 1 / D.dock;
          const wx = e.wall % this.W + 0.5, wy = Math.floor(e.wall / this.W) + 0.5;
          const l = hyp(wx, wy, e.x, e.y) || 1; e.fx = (wx - e.x) / l; e.fy = (wy - e.y) / l;
          if (e.progress >= 1) { e.state = 'docked'; e.progress = 1; this.rebuildLinks(); this.fx.push({ t: 'dock', e }); this.say('Мост башни опущен! ПКМ полками по этой стене', 'good', e.x, e.y); }
        }
      }
      if (present >= 3 && (this.tick + e.id) % 15 === 0) {
        let v = null, bd = 10;
        this.near(e.x, e.y, 10, w => { if (w.side !== e.side && !w.dead) { const d = hyp(e.x, e.y, w.x, w.y); if (d < bd) { bd = d; v = w; } } });
        if (v) this.projectiles.push({ kind: 'arrow', x0: e.x, y0: e.y, z0: 34, x1: v.x, y1: v.y, z1: v.z + 5, t: 0, pt: 0, dur: Math.round(4 + bd * 0.9), arc: 5 + bd * 1.5, side: e.side, target: v, src: e, atk: 3, dmg: [5, 8], dist: bd, fromLayer: 1 });
      }
      return;
    }
    if (e.type === 'wagon') {
      if (this.tick % 20 === 0 && e.stones > 0) {
        for (const c of this.engines) if (!c.dead && c.type === 'catapult' && c.side === e.side && c.ammo < c.ammoMax && hyp(c.x, c.y, e.x, e.y) < 5) {
          c.ammo++; e.stones--; this.fx.push({ t: 'text', x: c.x, y: c.y, z: 16, s: '+1 камень', c: '#cfd5df' });
          if (e.stones <= 0) break;
        }
      }
      if (e.queue.length && !e.moving) {
        const q = e.queue[0], QD = CR.ENGINES[q.type];
        q.p++;
        if (q.p >= QD.build) {
          e.queue.shift();
          if (q.type === 'ladder') {
            const r = q.toReg && !q.toReg.dead ? q.toReg : this.regs.find(x => x.side === e.side && !x.dead && !CR.UNITS[x.type].ranged);
            if (r) { r.ladders++; this.say(`Лестница готова: ${r.name} (${r.ladders})`, 'good', e.x, e.y); }
          } else {
            const s = this.snap(0, e.x - 1.6, e.y + 0.2, 5);
            const ne = this.addEngine(q.type, e.side, s ? s.x : e.x, s ? s.y : e.y, { crew: CR.ENGINES[q.type].crew });
            this.fx.push({ t: 'built', e: ne });
            this.say(`Готово: ${ne.name}`, 'good', ne.x, ne.y);
          }
        }
      }
    }
  }
  ladderTick(e) {
    if (e.state === 'raising') {
      e.progress += 1 / 30;
      if (e.progress >= 1) { e.state = 'up'; e.progress = 1; this.rebuildLinks(); this.fx.push({ t: 'ladderUp', e }); }
      return;
    }
    if (e.state !== 'up') return;
    const wx = e.wall % this.W + 0.5, wy = Math.floor(e.wall / this.W) + 0.5;
    let held = false, pusher = null;
    for (const u of this.units) {
      if (u.dead) continue;
      if (u.side === e.side) {
        if (u.trans && u.trans.ref === e && u.trans.t > 0.55) held = true;
        else if (u.layer === 1 && !u.trans && hyp(u.x, u.y, wx, wy) < 1.0) held = true;
      } else if (!pusher && u.layer === 1 && !u.trans && hyp(u.x, u.y, wx, wy) < 1.3 && !(u.target && !u.target.dead && hyp(u.x, u.y, u.target.x, u.target.y) < 1.3)) pusher = u;
    }
    if (pusher && !held) {
      e.push++; pusher.atkTick = this.tick - 2; pusher.cd = Math.max(pusher.cd, 3);
      if (e.push === 1) this.fx.push({ t: 'text', x: wx, y: wy, z: 22, s: 'толкают!', c: '#ffb15e' });
      if (e.push >= 22) {
        e.state = 'falling'; e.dead = true;
        this.fx.push({ t: 'ladderFall', e });
        this.say('Лестницу оттолкнули!', 'bad', wx, wy);
        this.rebuildLinks();
      }
    } else if (!pusher) e.push = Math.max(0, e.push - 1);
  }
  updateStructs() {
    for (const s of this.structs) {
      if (!s.alive) continue;
      if (s.ballista) {
        const b = s.ballista;
        if (b.cd > 0) { b.cd--; continue; }
        let best = null, bd = 15.5;
        for (const e of this.engines) if (!e.dead && e.side !== s.side && e.type !== 'ladder') { const d = hyp(e.x, e.y, s.x, s.y); if (d < bd) { bd = d; best = e; } }
        if (!best) { bd = 12; this.near(s.x, s.y, 12, v => { if (v.side !== s.side && !v.dead) { const d = hyp(v.x, v.y, s.x, s.y); if (d < bd) { bd = d; best = v; } } }); }
        if (best) {
          b.cd = 75; b.aim = { x: best.x, y: best.y }; b.fireTick = this.tick;
          this.projectiles.push({ kind: 'bolt', x0: s.x, y0: s.y, z0: s.h * 8 + 6, x1: best.x, y1: best.y, z1: best.isEngine ? 8 : (best.z || 0) + 5, t: 0, pt: 0, dur: Math.round(3 + bd * 0.4), arc: 3, side: s.side, target: best, src: s });
        }
      }
      if (s.cauldron) {
        const cd = s.cauldron;
        if (cd.cd > 0) { cd.cd--; continue; }
        if (!this.cauldronManned()) continue;
        const zone = s.front;
        const ins = (x, y) => zone.some(c => Math.abs(c % this.W + 0.5 - x) < 0.9 && Math.abs(Math.floor(c / this.W) + 0.5 - y) < 0.9);
        const victims = this.units.filter(u => !u.dead && u.side !== s.side && u.layer === 0 && ins(u.x, u.y));
        const engs = this.engines.filter(e => !e.dead && e.side !== s.side && e.type !== 'ladder' && ins(e.x, e.y));
        if (!victims.length && !engs.length) continue;
        cd.cd = 90;
        const fx0 = zone.reduce((a, c) => a + c % this.W + 0.5, 0) / zone.length, fy0 = zone.reduce((a, c) => a + Math.floor(c / this.W) + 0.5, 0) / zone.length;
        this.fx.push({ t: 'oil', x: fx0, y: fy0, z: s.h * 8 });
        this.fx.push({ t: 'text', x: fx0, y: fy0, z: 24, s: 'КИПЯЩЕЕ МАСЛО', c: '#ffb15e' });
        for (const u of victims) {
          const roof = u.crewOf && u.crewOf.type === 'ram' ? 0.5 : 1;
          this.hurt(u, Math.round(this.rint(25, 35) * roof), null, 'oil');
        }
        for (const e of engs) this.hurtEngine(e, 60, null);
      }
    }
  }

  // ---------------------------------------------------------------- projectiles
  updateProjectiles() {
    const keep = [];
    for (const p of this.projectiles) {
      p.t++;
      if (p.t < p.dur) { keep.push(p); continue; }
      if (p.kind === 'arrow') this.arrowLand(p);
      else if (p.kind === 'stone') this.stoneLand(p);
      else if (p.kind === 'bolt') this.boltLand(p);
      else if (p.kind === 'volley') this.volleyLand(p);
    }
    this.projectiles = keep;
  }
  arrowLand(p) {
    const t = p.target;
    const miss = () => this.fx.push({ t: 'miss', x: p.x1 + (this.R() - 0.5) * 0.8, y: p.y1 + (this.R() - 0.5) * 0.8 });
    if (!t || t.dead || hyp(t.x, t.y, p.x1, p.y1) > 0.9) { miss(); return; }
    if (t.isEngine) { this.hurtEngine(t, this.rint(1, 2), p.src); this.fx.push({ t: 'block', x: t.x, y: t.y, z: 10, kind: 'wood' }); return; }
    const chance = clamp(0.93 - p.dist * 0.03, 0.55, 0.93);
    if (this.R() > chance) { miss(); return; }
    if (this.tlayer(t) === 1 && !t.trans && p.fromLayer === 0 && this.R() < 0.45) { this.fx.push({ t: 'block', x: t.x, y: t.y, z: t.z + 4, kind: 'merlon' }); return; }
    if ((t.buf.shield > this.tick || (t.reg && t.reg.formation === 'shield' && !t.reg.order.kind.startsWith('move'))) && this.R() < 0.6) { this.fx.push({ t: 'block', x: t.x, y: t.y, z: t.z + 6, kind: 'shield' }); return; }
    if (t.crewOf && t.crewOf.type === 'ram' && this.R() < 0.75) { this.fx.push({ t: 'block', x: t.x, y: t.y, z: 10, kind: 'roof' }); return; }
    if (t.crewOf && t.crewOf.type === 'tower' && this.R() < 0.5) { this.fx.push({ t: 'block', x: t.x, y: t.y, z: 10, kind: 'roof' }); return; }
    for (const m of this.engines) {
      if (m.dead || m.type !== 'mantlet' || m.side !== t.side) continue;
      const dm = hyp(m.x, m.y, t.x, t.y); if (dm > 2.3) continue;
      const ax = p.x0 - m.x, ay = p.y0 - m.y, bx = t.x - m.x, by = t.y - m.y;
      const dot = (ax * bx + ay * by) / ((Math.hypot(ax, ay) || 1) * (Math.hypot(bx, by) || 1));
      if (dot < -0.2 && this.R() < 0.65) { this.hurtEngine(m, 2, p.src); this.fx.push({ t: 'block', x: m.x, y: m.y, z: 8, kind: 'mantlet' }); return; }
    }
    const mult = clamp(1 + 0.1 * (p.atk - t.T.def), 0.3, 3);
    this.hurt(t, Math.max(1, Math.round(this.rint(p.dmg[0], p.dmg[1]) * mult)), p.src && p.src.isUnit ? p.src : null, 'arrow');
  }
  stoneLand(p) {
    const x = p.x1, y = p.y1;
    this.fx.push({ t: 'impact', x, y, z: p.z1, big: true });
    this.near(x, y, 1.4, u => {
      const d = hyp(u.x, u.y, x, y); if (d > 1.35 || u.dead) return;
      this.hurt(u, Math.round(this.rint(18, 30) * (1 - d / 2.7)), null, 'stone');
    });
    for (const e of this.engines) if (!e.dead && e.type !== 'ladder' && hyp(e.x, e.y, x, y) < 1.3) this.hurtEngine(e, 45, null);
    const cx = Math.floor(x), cy = Math.floor(y), hit = new Set();
    for (let dy = -1; dy <= 1; dy++) for (let dx = -1; dx <= 1; dx++) {
      const nx = cx + dx, ny = cy + dy; if (!this.inb(nx, ny)) continue;
      const s = this.structAt(this.idx(nx, ny)); if (!s || !s.alive || hit.has(s)) continue;
      if (s.kind !== 'wall' && s.kind !== 'tower' && s.kind !== 'gate') continue;
      const d = hyp(nx + 0.5, ny + 0.5, x, y); if (d > 1.15) continue;
      hit.add(s);
      const dmg = Math.round(this.rint(55, 80) * (s.kind === 'gate' ? 0.7 : 1) * (1 - d * 0.45));
      this.hitStruct(s, dmg, nx + 0.5, ny + 0.5, 'stone');
    }
  }
  boltLand(p) {
    const t = p.target;
    if (!t || t.dead || hyp(t.x, t.y, p.x1, p.y1) > 1.0) { this.fx.push({ t: 'miss', x: p.x1, y: p.y1 }); return; }
    if (t.isEngine) { this.hurtEngine(t, this.rint(45, 60), null); this.fx.push({ t: 'text', x: t.x, y: t.y, z: 20, s: 'болт!', c: '#ff6b5e' }); }
    else this.hurt(t, this.rint(30, 42), null, 'bolt');
  }
  volleyLand(p) {
    let hitAny = false;
    this.near(p.x1, p.y1, 0.7, u => {
      if (hitAny || u.dead || u.side === p.side || hyp(u.x, u.y, p.x1, p.y1) > 0.6) return;
      hitAny = true;
      if (this.tlayer(u) === 1 && p.fromLayer === 0 && this.R() < 0.35) { this.fx.push({ t: 'block', x: u.x, y: u.y, z: u.z + 4, kind: 'merlon' }); return; }
      this.hurt(u, this.rint(p.dmg[0], p.dmg[1]), null, 'arrow');
    });
    if (!hitAny) this.fx.push({ t: 'miss', x: p.x1, y: p.y1 });
  }

  // ---------------------------------------------------------------- defender AI
  ai() {
    const N = this.N, threats = [];
    for (const e of this.engines) {
      if (e.dead || e.side !== 0) continue;
      if (e.type === 'ladder' && e.state === 'up') {
        let w = 3; this.near(e.x, e.y, 2.5, v => { if (v.side === 0) w++; });
        threats.push({ node: N + e.wall, x: e.wall % this.W + 0.5, y: Math.floor(e.wall / this.W) + 0.5, w, wall: true });
      }
      if (e.type === 'tower' && (e.state === 'docked' || e.state === 'docking')) threats.push({ node: N + e.wall, x: e.wall % this.W + 0.5, y: Math.floor(e.wall / this.W) + 0.5, w: 8, wall: true });
    }
    let onWall = 0, inside = 0, ix = 0, iy = 0, wx = 0, wy = 0;
    for (const u of this.units) {
      if (u.dead || u.side !== 0) continue;
      if (u.layer === 1 && !u.trans) { onWall++; wx += u.x; wy += u.y; }
      else if (this.insideFort(u.x, u.y)) { inside++; ix += u.x; iy += u.y; }
    }
    if (onWall) { const s = this.snap(1, wx / onWall, wy / onWall, 3); if (s) threats.push({ node: N + s.c, x: s.x, y: s.y, w: 2 + onWall, wall: true }); }
    const ground = [];
    if (inside) { const s = this.snap(0, ix / inside, iy / inside, 3); if (s) ground.push({ node: s.c, x: s.x, y: s.y, w: 3 + inside }); }
    if (!this.gate.alive) ground.push({ node: this.gate.inner[0], x: this.gate.x - 1, y: this.gate.y, w: 6 });
    for (const s of this.structs) if (!s.alive && s.kind === 'wall') {
      let w = 0; this.near(s.x, s.y, 5, v => { if (v.side === 0) w++; });
      if (w) { const sn = this.snap(0, s.x, s.y, 2); if (sn) ground.push({ node: sn.c, x: sn.x, y: sn.y, w: 3 + w }); }
    }
    const pick = (list, reg) => {
      let best = null, bs = -1e9;
      for (const t of list) { const sc = t.w * 3 - hyp(t.x, t.y, reg.cx, reg.cy); if (sc > bs) { bs = sc; best = t; } }
      return best;
    };
    for (const reg of this.regs) {
      if (reg.dead || reg.side !== 1 || !reg.ai || reg.state === 'rout') continue;
      const goHome = () => {
        if (reg.order.kind === 'hold') return;
        if (reg.order.kind === 'move' && reg.homing) {
          let near = 0;
          for (const u of reg.alive) if (u.slot && hyp(u.x, u.y, u.slot.x, u.slot.y) < 1.2) near++;
          if (near >= reg.alive.length * 0.7) { reg.order = { kind: 'hold' }; reg.goals = null; reg.homing = false; }
          return;
        }
        reg.homing = true;
        reg.alive.forEach((u, i) => { const h = reg.home[i % reg.home.length]; u.slot = { x: h.x, y: h.y, layer: h.layer }; u.target = null; });
        reg.order = { kind: 'move' }; reg.goals = [(reg.home[0].layer ? N : 0) + this.cellOf(reg.home[0].x, reg.home[0].y)];
      };
      if (reg.ai === 'wallGuard') {
        const t = pick(threats.filter(t => t.wall), reg);
        if (t) { if (reg.order.kind !== 'attackMove' || reg.order.node !== t.node) { this.applyOrder(reg, { kind: 'attackMove', node: t.node }); reg.wentOut = true; } }
        else goHome();
      } else if (reg.ai === 'reserve' || reg.ai === 'gateGuard') {
        const list = reg.ai === 'gateGuard' ? ground.filter(t => hyp(t.x, t.y, this.gate.x, this.gate.y) < 9) : ground;
        const t = pick(list, reg) || (reg.ai === 'reserve' && threats.length > 1 ? pick(threats, reg) : null);
        if (t) { if (reg.order.kind !== 'attackMove' || reg.order.node !== t.node) { this.applyOrder(reg, { kind: 'attackMove', node: t.node }); reg.wentOut = true; } }
        else goHome();
      } else if (reg.ai === 'wolves') {
        if (!reg.warned && (this.tick > this.sallyAt - 100 || (this.catShots >= 8 && this.tick > 400))) {
          reg.warned = true; reg.goAt = this.tick + 100;
          this.say('Разведка: за северной башней седлают волков — через 10 с вылазка на ваши машины. Прикройте их копейщиками', 'bad', reg.cx, reg.cy);
        }
        if (!reg.sallied && reg.warned && this.tick >= reg.goAt) {
          const targets = this.engines.filter(e => !e.dead && e.side === 0 && (e.type === 'catapult' || e.type === 'tower' || e.type === 'ram'));
          targets.sort((a, b) => hyp(a.x, a.y, reg.cx, reg.cy) - hyp(b.x, b.y, reg.cx, reg.cy));
          if (targets.length) {
            reg.sallied = true; reg.formation = 'wedge';
            this.applyOrder(reg, { kind: 'attack', target: targets[0] });
            this.say('Вылазка! Волчьи всадники идут на ваши машины', 'bad', reg.cx, reg.cy);
          }
        } else if (reg.sallied && reg.order.kind === 'hold' && this.tick % 50 === 0) {
          const targets = this.engines.filter(e => !e.dead && e.side === 0 && e.type !== 'ladder' && e.type !== 'wagon');
          let tt = null, bd = 14;
          for (const e of targets) { const d = hyp(e.x, e.y, reg.cx, reg.cy); if (d < bd) { bd = d; tt = e; } }
          if (tt) this.applyOrder(reg, { kind: 'attack', target: tt });
        }
      }
    }
  }

  // ---------------------------------------------------------------- end
  aliveCount(side, skipCrew) {
    let n = 0;
    for (const u of this.units) if (!u.dead && u.side === side && !(u.reg && u.reg.state === 'rout') && !(skipCrew && u.crewOf)) n++;
    return n;
  }
  checkEnd() {
    const h = this.hall;
    let mine = 0, theirs = 0;
    this.near(h.x, h.y, 4, u => { if (u.dead || u.layer) return; const d = hyp(u.x, u.y, h.x, h.y); if (d < 4) { if (u.side === 0) mine++; else theirs++; } });
    this.hallHold = mine >= 6 && theirs === 0 ? this.hallHold + 10 : 0;
    const d1 = this.aliveCount(1), d0 = this.aliveCount(0, true);
    if (this.hallHold >= 50 || d1 <= Math.ceil(this.start[1] * 0.12)) { this.over = { win: true, text: 'Крепость взята' }; this.say('Победа! Крепость взята', 'good'); }
    else if (d0 <= Math.ceil(this.start[0] * 0.1)) { this.over = { win: false, text: 'Войско разбито' }; this.say('Поражение: войско разбито', 'bad'); }
    else if (this.tick > 10 * 60 * 15) { this.over = { win: false, text: 'Время вышло' }; }
  }
  // ---------------------------------------------------------------- helpers for variants
  addBuff(units, key, ticks) { for (const u of units) if (!u.dead) u.buf[key] = this.tick + ticks; }
  volley(side, x, y, r, shooters, dmg) {
    for (const s of shooters) {
      if (s.dead) continue;
      const a = this.R() * Math.PI * 2, rr = r * Math.sqrt(this.R());
      const tx = x + Math.cos(a) * rr, ty = y + Math.sin(a) * rr, d = hyp(s.x, s.y, tx, ty);
      s.atkTick = this.tick; s.cd = Math.max(s.cd, 12);
      const sx = (tx - s.x) - (ty - s.y); s.face = sx >= 0 ? 1 : -1;
      this.projectiles.push({ kind: 'volley', x0: s.x, y0: s.y, z0: s.z + 8, x1: tx, y1: ty, z1: 0, t: 0, pt: 0, dur: Math.round(8 + d * 1.0), arc: 30 + d * 3.5, side, dmg: dmg || [6, 10], fromLayer: s.layer });
    }
  }
}

CR.Battle = Battle;

// ------------------------------------------------------------------ scenario: an orc fort on a 64x64 field
CR.makeSiege = function (o) {
  o = o || {};
  const b = new Battle({ seed: o.seed || 11, wood: o.wood, stones: o.stones, sallyAt: o.sallyAt });
  b.genTerrain();
  const f = {
    x0: 14, y0: 12, x1: 34, y1: 32,
    towers: [[14, 12], [34, 12], [14, 32], [34, 32], [34, 18], [34, 25], [24, 32], [14, 22], [24, 12]],
    gate: [[34, 21], [34, 22]], gateFront: [[35, 21], [35, 22]], gateInner: [[33, 21], [33, 22]], gateOut: [1, 0],
    stairs: [[33, 15], [33, 20], [33, 23], [33, 29], [17, 31], [21, 31], [28, 31], [15, 17], [15, 27], [19, 13], [29, 13]],
    hall: [23, 21], huts: [[18, 16], [28, 15], [18, 26], [28, 27], [21, 28]], ballista: [34, 32], gateHp: o.gateHp || 700
  };
  b.clearRect(34, 18, 63, 63, 0);
  b.clearRect(39, 4, 50, 16, 0);
  b.buildFort(f);
  b.road(36, 21.5, 52, 48, 1);
  b.road(36, 21.5, 46, 14, 1);
  b.camp = { x: 52, y: 52 };
  // defenders
  const cellsOf = (list) => list.map(([x, y]) => b.idx(x, y));
  const east = [], south = [], north = [], west = [];
  for (let y = 13; y <= 31; y++) east.push([34, y]);
  for (let x = 15; x <= 33; x++) south.push([x, 32]);
  for (let x = 15; x <= 33; x++) north.push([x, 12]);
  for (let y = 13; y <= 31; y++) west.push([14, y]);
  const D = o.defenders || {};
  const archersE = east.filter((_, i) => i % 2 === 0), archersS = south.filter((_, i) => i % 2 === 1);
  b.addReg({ side: 1, type: 'orcArcher', count: D.archersE ?? 12, cells: cellsOf(archersE), layer: 1, ai: 'archers', name: 'Лучники восточной стены', color: '#8c3a2a', fx: 1, fy: 0 });
  b.addReg({ side: 1, type: 'orcArcher', count: D.archersS ?? 12, cells: cellsOf(archersS), layer: 1, ai: 'archers', name: 'Лучники южной стены', color: '#8c3a2a', fx: 0, fy: 1 });
  b.addReg({ side: 1, type: 'orcArcher', count: D.archersN ?? 4, cells: cellsOf(north.filter((_, i) => i % 4 === 1).concat(west.filter((_, i) => i % 4 === 1))), layer: 1, ai: 'archers', name: 'Дозор', color: '#8c3a2a' });
  b.addReg({ side: 1, type: 'orc', count: D.wallE ?? 12, cells: cellsOf(east.filter((_, i) => i % 2 === 1)), layer: 1, ai: 'wallGuard', name: 'Стража восточной стены', color: '#5a6b2a', fx: 1, fy: 0 });
  b.addReg({ side: 1, type: 'orc', count: D.wallS ?? 12, cells: cellsOf(south.filter((_, i) => i % 2 === 0)), layer: 1, ai: 'wallGuard', name: 'Стража южной стены', color: '#5a6b2a', fx: 0, fy: 1 });
  b.addReg({ side: 1, type: 'orc', count: D.gate ?? 18, x: 31, y: 21.5, fx: 1, fy: 0, width: 6, ai: 'gateGuard', name: 'Стража ворот', color: '#6b4a2a' });
  b.addReg({ side: 1, type: 'orc', count: D.reserve ?? 18, x: 27, y: 25, fx: 0.7, fy: 0.7, width: 6, ai: 'reserve', name: 'Резерв', color: '#6b4a2a' });
  const chief = b.addReg({ side: 1, type: 'orc', count: D.guard ?? 8, x: 27, y: 22.5, fx: 1, fy: 0, width: 4, ai: 'chief', name: 'Дружина вождя', color: '#7a2a2a', maxMorale: 95, morale: 85 });
  const cu = b.addUnit('chief', 1, 26.6, 22.5, chief); cu.slot = { x: 26.6, y: 22.5, layer: 0 };
  if ((D.wolves ?? 10) > 0) b.addReg({ side: 1, type: 'wolf', count: D.wolves ?? 10, x: 44, y: 9, fx: 0, fy: 1, width: 5, ai: 'wolves', name: 'Волчьи всадники', color: '#4a4e55' });
  return b;
};

if (typeof module !== 'undefined') module.exports = CR;
})(typeof window !== 'undefined' ? window : globalThis);
