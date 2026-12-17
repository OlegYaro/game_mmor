/* Combat redesign prototypes: shared game shell — loop, camera, selection, context orders, formation drag,
 * order ring, engine card with the "why does it not work" checklist, regiment list, minimap, toasts, overlays.
 * A variant passes options and hooks (see variant-*.js).
 */
(function (root) {
'use strict';
const CR = root.CR;
const hyp = CR.hyp, K = CR.K;
const $ = (s, el) => (el || document).querySelector(s);
const h = (tag, cls, html) => { const e = document.createElement(tag); if (cls) e.className = cls; if (html != null) e.innerHTML = html; return e; };
const kc = (k) => `<span class="kc">${k}</span>`;
CR.kc = kc;
const FORMS = [['line', 'Линия', 'formation'], ['loose', 'Рассыпной', 'loose'], ['shield', 'Стена щитов', 'shield'], ['wedge', 'Клин', 'wedge'], ['column', 'Колонна', 'column']];
CR.FORMS = FORMS;

class Game {
  constructor(o) {
    this.o = o;
    this.f = Object.assign({ ring: true, drag: true, wasd: true, signals: false, danger: false, stages: false, autopause: false, digits: true }, o.features || {});
    this.sel = new Set();
    this.speed = 1; this.paused = true; this.acc = 0; this.last = 0; this.started = false;
    this.mouse = { x: 0, y: 0, in: false }; this.keys = new Set();
    this.signalMode = null; this.dangerOn = !!o.dangerDefault; this.autoPause = !!o.autoPauseDefault;
    this.toastList = [];
    this.buildDom();
    this.b = o.setup(this);
    this.r = new CR.Renderer($('#cv'), this.b);
    this.r.selected = this.sel;
    this.r.groundHook = (ctx, r) => this.drawGround(ctx, r);
    this.r.worldHook = (ctx, r) => { if (this.o.worldHook) this.o.worldHook(ctx, r, this); };
    this.r.screenHook = (ctx, r) => this.drawScreen(ctx, r);
    if (o.camera) this.r.centerOn(o.camera.x, o.camera.y); else this.r.centerOn(42, 34);
    this.r.zoom = o.zoom || 2; this.r.fitBuffer();
    this.bindInput();
    this.buildMinimap();
    this.refreshPanels(true);
    if (o.afterSetup) o.afterSetup(this);
    root.addEventListener('resize', () => { this.r.resize(); });
    requestAnimationFrame(t => this.frame(t));
    const auto = /[?&]auto/.test(location.search) && o.autoplay;
    if (o.intro && !auto) this.showIntro(); else this.start();
    if (auto) { this.setPaused(false); o.autoplay(this); }
    const qs = new URLSearchParams(location.search);
    if (qs.get('zoom')) { this.r.zoom = +qs.get('zoom'); this.r.fitBuffer(); }
    if (qs.get('at')) { const [ax, ay] = qs.get('at').split(',').map(Number); this.r.centerOn(ax, ay); }
    if (qs.has('ring')) { const rr = this.b.regs.filter(x => x.side === 0 && !x.dead).slice(0, 2); if (rr.length) { this.select(rr); const p = this.r.w2s(rr[0].cx, rr[0].cy, 0); this.openRing(Math.round(p.x), Math.round(p.y - 40)); const it = this.ringItems()[2]; this.ringItem = it; const els = document.querySelectorAll('.ri'); if (els[2]) els[2].classList.add('on'); } }
    if (qs.has('smoke')) { if (!this.started) { this.closeModal(); this.start(); } setTimeout(() => CR.smoke(this), 50); }
    if (qs.get('sel') === 'engine') { const e = this.b.engines.find(x => x.side === 0 && !x.dead && x.type === (qs.get('type') || 'catapult')); if (e) this.select([e]); }
    root.__game = this;
  }

  // ------------------------------------------------------------ DOM
  buildDom() {
    const o = this.o;
    document.body.classList.add('cr');
    document.body.innerHTML = `
      <canvas id="cv"></canvas>
      <div class="tb" id="tb">
        <a class="tb-back" href="index.html" title="К выбору вариантов">‹ Варианты</a>
        <div class="tb-title"><b>${o.title}</b><span>${o.sub || ''}</span></div>
        <div class="tb-sep"></div>
        <div class="tb-clock" id="clock">00:00</div>
        <div class="tb-speed" id="speed"></div>
        <div class="tb-sep"></div>
        <div class="tb-army"><span class="dot ours"></span>Войско <b id="cnt0">0</b><span class="dot theirs"></span>Враг <b id="cnt1">0</b></div>
        <div class="tb-baro" title="Соотношение сил (живые и не бегущие)"><i id="baro"></i></div>
        <div class="tb-fill"></div>
        <div id="tbExtra" class="tb-extra"></div>
        <button class="hb" id="helpBtn">Управление ${kc('F1')}</button>
      </div>
      <div id="stagebar" class="stagebar hidden"></div>
      <div id="toasts" class="toasts"></div>
      <div id="left" class="dockl"></div>
      <div id="hintline" class="hintline"></div>
      <div id="selp" class="selp hidden"></div>
      <div id="card" class="card hidden"></div>
      <div id="extra"></div>
      <div class="mini" id="mini"><div class="mini-h">ПОЛЕ БОЯ ${kc('M')}</div><canvas id="minic" width="260" height="140"></canvas></div>
      <div id="ring" class="ring hidden"></div>
      <div id="modal" class="modal hidden"></div>
      <div id="errlog" class="errlog"></div>`;
    root.addEventListener('error', e => { const el = $('#errlog'); if (el) { el.textContent += 'ERR: ' + e.message + ' @' + (e.lineno || '') + '\n'; el.style.display = 'block'; } });
    const sp = $('#speed');
    [['pause', 0], ['×½', 0.5], ['×1', 1], ['×2', 2], ['×3', 3]].forEach(([t, v]) => {
      const bt = h('button', 'seg', t === 'pause' ? CR.iconImg('pause', 1.5) : t);
      bt.dataset.v = v; bt.title = v ? 'Скорость ' + t + '  ( [ и ] )' : 'Пауза (Пробел)';
      bt.onclick = () => { if (!+v) this.setPaused(true); else { this.speed = +v; this.setPaused(false); } };
      sp.appendChild(bt);
    });
    $('#helpBtn').onclick = () => this.showHelp();
    if (this.f.signals) {
      const ex = $('#tbExtra');
      ex.innerHTML = `<button class="hb sig" data-s="A">${CR.iconImg('horn', 1.5)} Сигнал А ${kc('Y')}</button><button class="hb sig" data-s="B">${CR.iconImg('horn', 1.5)} Сигнал Б ${kc('U')}</button>`;
      ex.querySelectorAll('.sig').forEach(bt => bt.onclick = () => this.fireSignal(bt.dataset.s));
    }
    if (this.f.danger || this.f.autopause) {
      const ex = $('#tbExtra');
      if (this.f.danger) { const bt = h('button', 'hb tog', `${CR.iconImg('eye', 1.5)} Угрозы ${kc('O')}`); bt.id = 'dangerBtn'; bt.onclick = () => { this.dangerOn = !this.dangerOn; this.refreshPanels(true); }; ex.appendChild(bt); }
      if (this.f.autopause) { const bt = h('button', 'hb tog', `${CR.iconImg('pause', 1.5)} Автопауза`); bt.id = 'apBtn'; bt.onclick = () => { this.autoPause = !this.autoPause; this.refreshPanels(true); }; ex.appendChild(bt); }
    }
  }
  modal(html, cls) {
    const m = $('#modal'); m.className = 'modal ' + (cls || ''); m.innerHTML = `<div class="mbox">${html}</div>`;
    m.classList.remove('hidden');
    return m;
  }
  closeModal() { $('#modal').classList.add('hidden'); }
  showIntro() {
    const m = this.modal((typeof this.o.intro === 'function' ? this.o.intro() : this.o.intro) + `<div class="mrow"><button class="btn primary" id="goBtn">${this.o.startLabel || 'К бою'} ${kc('Enter')}</button><button class="btn" id="helpBtn2">Все клавиши</button></div>`, 'intro');
    $('#goBtn', m).onclick = () => { this.closeModal(); this.start(); };
    $('#helpBtn2', m).onclick = () => this.showHelp();
    this.introOpen = true;
  }
  start() {
    if (this.started) return;
    this.started = true; this.introOpen = false;
    this.setPaused(!!this.o.startPaused);
    if (this.o.onStart) this.o.onStart(this);
  }
  showHelp() {
    const m = this.modal(`<h2>Управление · ${this.o.title}</h2>${this.o.help || ''}
      <h3>Общее для всех вариантов</h3>
      <table class="keys">
        <tr><td>${kc('WASD')} ${kc('стрелки')}, средняя кнопка</td><td>двигать камеру</td></tr>
        <tr><td>колесо, ${kc('+')} ${kc('−')}</td><td>масштаб ×1…×4</td></tr>
        <tr><td>${kc('Пробел')}, ${kc('[')} ${kc(']')}</td><td>пауза, медленнее / быстрее (приказы можно давать на паузе)</td></tr>
        <tr><td>${kc('Esc')}</td><td>снять выбор, закрыть окно</td></tr>
        <tr><td>Клик по вести вверху</td><td>камера к месту события</td></tr>
      </table>
      <div class="mrow"><button class="btn primary" id="closeHelp">Понятно ${kc('Esc')}</button></div>`, 'help');
    $('#closeHelp', m).onclick = () => { this.closeModal(); if (this.introOpen) this.showIntro(); };
  }
  setPaused(p) {
    this.paused = p;
    $('#speed').querySelectorAll('.seg').forEach(bt => bt.classList.toggle('on', p ? bt.dataset.v === '0' : +bt.dataset.v === this.speed));
    document.body.classList.toggle('paused', p);
  }

  // ------------------------------------------------------------ loop
  frame(t) {
    const dt = Math.min(100, this.last ? t - this.last : 16); this.last = t;
    const b = this.b;
    if (this.started && !this.paused && !b.over && !this.introOpen) {
      this.acc += dt * this.speed;
      let n = 0;
      while (this.acc >= CR.TICK_MS && n < 8) {
        b.step(); this.acc -= CR.TICK_MS; n++;
        if (this.o.onTick) this.o.onTick(this);
        this.pumpMsgs();
        if (this.paused) { this.acc = 0; break; }
      }
      if (n >= 8) this.acc = 0;
    }
    this.panCamera(dt);
    this.r.render(this.paused ? 1 : Math.min(1, this.acc / CR.TICK_MS), dt);
    if (t - (this.lastPanel || 0) > 200) { this.lastPanel = t; this.refreshPanels(); this.drawMinimap(); }
    if (b.over && !this.endShown) this.showEnd();
    requestAnimationFrame(tt => this.frame(tt));
  }
  panCamera(dt) {
    const r = this.r, s = dt * 0.55 / (r.zoom * 0.6);
    let vx = 0, vy = 0;
    const k = this.keys;
    if (this.f.wasd) { if (k.has('KeyW')) vy -= 1; if (k.has('KeyS')) vy += 1; if (k.has('KeyA')) vx -= 1; if (k.has('KeyD')) vx += 1; }
    if (k.has('ArrowUp')) vy -= 1; if (k.has('ArrowDown')) vy += 1; if (k.has('ArrowLeft')) vx -= 1; if (k.has('ArrowRight')) vx += 1;
    if (vx || vy) { r.cx += vx * s; r.cy += vy * s; }
    if (this.o.cameraTick) this.o.cameraTick(this, dt);
  }
  pumpMsgs() {
    const b = this.b;
    for (const m of b.msgs) {
      this.toast(m.text, m.kind, m.x, m.y);
      if (this.autoPause && (m.kind === 'bad' || /пал|Пролом|Мост|бегут/.test(m.text)) && !this.paused) {
        this.setPaused(true);
        this.toast('Автопауза: ' + m.text + ' — отдайте приказы и снимите паузу', 'info');
        if (m.x != null) this.r.centerOn(m.x, m.y);
      }
    }
    b.msgs.length = 0;
  }
  toast(text, kind, x, y) {
    const box = $('#toasts');
    if (this.toastList.length && this.toastList[0].text === text) return;
    const el = h('div', 'toast ' + (kind || 'info'), text);
    if (x != null) { el.classList.add('jump'); el.onclick = () => this.r.centerOn(x, y); }
    box.prepend(el);
    this.toastList.unshift({ text, el });
    while (this.toastList.length > 5) { const t = this.toastList.pop(); t.el.remove(); }
    setTimeout(() => { el.classList.add('fade'); setTimeout(() => { el.remove(); this.toastList = this.toastList.filter(t => t.el !== el); }, 600); }, 5200);
  }
  showEnd() {
    this.endShown = true;
    const b = this.b, win = b.over.win;
    const lost0 = b.start[0] - b.aliveCount(0), lost1 = b.start[1] - b.aliveCount(1);
    const m = this.modal(`<h2 class="${win ? 'good' : 'bad'}">${win ? 'Победа' : 'Поражение'}: ${b.over.text}</h2>
      <div class="stats"><div><b>${Math.floor(b.tick / 600)}:${String(Math.floor(b.tick / 10) % 60).padStart(2, '0')}</b><span>длился бой</span></div>
      <div><b>${lost0}</b><span>наших пало или бежало</span></div><div><b>${lost1}</b><span>врагов пало или бежало</span></div>
      <div><b>${b.catShots}</b><span>камней выпущено</span></div></div>
      ${this.o.endNote ? this.o.endNote(this) : ''}
      <div class="mrow"><button class="btn primary" onclick="location.reload()">Ещё раз</button><a class="btn" href="index.html">К вариантам</a></div>`, 'end');
  }

  // ------------------------------------------------------------ picking
  pick(sx, sy) {
    const b = this.b, r = this.r, z = r.zoom;
    let best = null, bd = 1e9;
    for (const u of b.units) {
      if (u.dead) continue;
      const p = r.w2s(r.lerp(u, 'x'), r.lerp(u, 'y'), r.lerp(u, 'z'));
      const dx = sx - p.x, dy = sy - (p.y - 7 * z);
      if (Math.abs(dx) > 6 * z || dy < -10 * z || dy > 8 * z) continue;
      const d = dx * dx + dy * dy * 0.5 - p.y * 0.001;
      if (d < bd) { bd = d; best = u; }
    }
    let eng = null, engY = -1e9;
    for (const e of b.engines) {
      if (e.dead) continue;
      if (e.type === 'ladder') continue;
      const p = r.w2s(r.lerp(e, 'x'), r.lerp(e, 'y'), 0);
      const top = (e.type === 'tower' ? 58 : 20) * z;
      if (sx > p.x - 14 * z && sx < p.x + 14 * z && sy > p.y - top && sy < p.y + 4 * z) { if (!eng || p.y > engY) { eng = e; engY = p.y; } }
    }
    const out = { unit: best, engine: eng };
    if (eng && best && best.crewOf !== eng && best.side !== 0) out.engine = null;
    if (eng && !best) out.unit = null;
    for (const zz of [24, 16]) {
      const t = r.s2tile(sx, sy, zz), cx = Math.floor(t.x), cy = Math.floor(t.y);
      if (!b.inb(cx, cy)) continue;
      const c = b.idx(cx, cy), s = b.structAt(c);
      if (s && (s.kind === 'wall' || s.kind === 'tower' || s.kind === 'gate') && (s.alive || s.kind === 'gate') && s.h * 8 >= zz - 4) { out.struct = s; out.cell = c; break; }
    }
    const g = r.s2tile(sx, sy, 0);
    out.x = g.x; out.y = g.y;
    const gc = b.inb(Math.floor(g.x), Math.floor(g.y)) ? b.idx(Math.floor(g.x), Math.floor(g.y)) : -1;
    out.gcell = gc;
    if (!out.struct && gc >= 0) {
      const s = b.structAt(gc);
      if (s && b.kind[gc] === K.RUBBLE) { out.rubble = s; out.cell = gc; }
      else if (s && s.kind === 'gate') { out.struct = s; out.cell = gc; }
    }
    return out;
  }
  selRegs() { return [...this.sel].filter(x => x.isReg && !x.dead && x.side === 0); }
  selEngines() { return [...this.sel].filter(x => x.isEngine && !x.dead); }
  selUnits() { return [...this.sel].filter(x => x.isUnit && !x.dead); }
  select(items, add) {
    if (!add) this.sel.clear();
    for (const it of items) if (it) {
      if (add && this.sel.has(it) && items.length === 1) this.sel.delete(it); else this.sel.add(it);
      if (it.isReg && !CR.UNITS[it.type].ranged) this.lastFoot = it;
    }
    this.refreshPanels(true);
  }

  // ------------------------------------------------------------ input
  bindInput() {
    const cv = $('#cv');
    cv.addEventListener('contextmenu', e => e.preventDefault());
    cv.addEventListener('mousemove', e => { this.mouse.x = e.offsetX; this.mouse.y = e.offsetY; this.mouse.in = true; this.onMove(e); });
    cv.addEventListener('mouseleave', () => { this.mouse.in = false; });
    cv.addEventListener('mousedown', e => this.onDown(e));
    root.addEventListener('mouseup', e => this.onUp(e));
    cv.addEventListener('wheel', e => { e.preventDefault(); this.r.setZoom(this.r.zoom + (e.deltaY < 0 ? 1 : -1), e.offsetX, e.offsetY); }, { passive: false });
    cv.addEventListener('dblclick', e => this.onDbl(e));
    root.addEventListener('keydown', e => this.onKey(e));
    root.addEventListener('keyup', e => this.keys.delete(e.code));
    root.addEventListener('blur', () => this.keys.clear());
  }
  onMove(e) {
    const d = this.drag;
    if (d) {
      d.x1 = e.offsetX; d.y1 = e.offsetY;
      if (d.btn === 1) { this.r.cx = d.cx0 - (d.x1 - d.x0) / this.r.zoom; this.r.cy = d.cy0 - (d.y1 - d.y0) / this.r.zoom; return; }
      if (Math.hypot(d.x1 - d.x0, d.y1 - d.y0) > 6) d.moved = true;
      if (d.btn === 2 && d.moved && this.ringOpen && !d.ringFromKey) { this.ringHover(e); return; }
      if (d.btn === 2 && d.moved && !this.ringOpen) clearTimeout(this.ringTimer);
    }
    if (this.o.onMouseMove) this.o.onMouseMove(this, e);
  }
  onDown(e) {
    if (this.introOpen) return;
    const r = this.r;
    this.drag = { btn: e.button, x0: e.offsetX, y0: e.offsetY, x1: e.offsetX, y1: e.offsetY, moved: false, cx0: r.cx, cy0: r.cy, shift: e.shiftKey, ctrl: e.ctrlKey || e.metaKey, alt: e.altKey, t: performance.now() };
    if (this.ringOpen && e.button === 0) return;
    if (e.button === 2 && this.f.ring && this.selRegs().length) {
      clearTimeout(this.ringTimer);
      this.ringTimer = setTimeout(() => { if (this.drag && this.drag.btn === 2 && !this.drag.moved) this.openRing(this.drag.x0, this.drag.y0); }, 320);
    }
    if (this.o.onMouseDown && this.o.onMouseDown(this, e)) { this.drag = null; }
  }
  onUp(e) {
    const d = this.drag; this.drag = null;
    clearTimeout(this.ringTimer);
    if (!d) return;
    if (this.ringOpen) {
      if (d.btn === 2 || d.btn === 0) { const it = this.ringItem; if (it) this.runRing(it); this.closeRing(); }
      return;
    }
    if (d.btn === 1) return;
    if (d.btn === 0) {
      if (d.moved) this.boxSelect(d, d.shift);
      else this.leftClick(d.x0, d.y0, d.shift);
    } else if (d.btn === 2) {
      if (d.moved && this.f.drag && this.selRegs().length) this.dragOrder(d, d.shift);
      else this.rightClick(d.x0, d.y0, d.shift, d.alt);
    }
  }
  onDbl(e) {
    const p = this.pick(e.offsetX, e.offsetY);
    if (p.unit && p.unit.side === 0 && p.unit.reg) {
      const t = p.unit.reg.type;
      const regs = this.b.regs.filter(r => !r.dead && r.side === 0 && r.type === t && this.onScreen(r.cx, r.cy));
      this.select(regs, e.shiftKey);
    }
  }
  onScreen(x, y) { const p = this.r.w2s(x, y, 0); return p.x > 0 && p.y > 0 && p.x < this.r.cssW && p.y < this.r.cssH; }
  leftClick(sx, sy, add) {
    if (this.o.onLeftClick && this.o.onLeftClick(this, sx, sy, add)) return;
    const p = this.pick(sx, sy);
    if (p.engine && p.engine.side === 0 && (!p.unit || p.unit.crewOf === p.engine || p.unit.side === 1)) { this.select([p.engine], add); return; }
    if (p.unit) {
      const u = p.unit;
      if (u.side === 0) {
        if (u.crewOf) { this.select([u.crewOf], add); return; }
        if (u.reg) { this.select([u.reg], add); return; }
        if (this.o.selectableUnit && this.o.selectableUnit(u)) { this.select([u], add); return; }
      } else if (u.reg) { this.inspect = u.reg; this.r.hoverReg = u.reg; this.refreshPanels(true); return; }
    }
    if (!add) { this.sel.clear(); this.inspect = null; this.refreshPanels(true); }
  }
  boxSelect(d, add) {
    const x0 = Math.min(d.x0, d.x1), x1 = Math.max(d.x0, d.x1), y0 = Math.min(d.y0, d.y1), y1 = Math.max(d.y0, d.y1);
    const regs = new Set(), engs = new Set(), units = new Set(), r = this.r;
    for (const u of this.b.units) {
      if (u.dead || u.side !== 0) continue;
      const p = r.w2s(r.lerp(u, 'x'), r.lerp(u, 'y'), r.lerp(u, 'z'));
      if (p.x < x0 || p.x > x1 || p.y - 6 < y0 || p.y - 6 > y1) continue;
      if (u.crewOf) engs.add(u.crewOf); else if (u.reg) regs.add(u.reg); else if (this.o.selectableUnit && this.o.selectableUnit(u)) units.add(u);
    }
    for (const e of this.b.engines) {
      if (e.dead || e.side !== 0 || e.type === 'ladder') continue;
      const p = r.w2s(r.lerp(e, 'x'), r.lerp(e, 'y'), 0);
      if (p.x >= x0 && p.x <= x1 && p.y >= y0 && p.y <= y1) engs.add(e);
    }
    const items = regs.size || units.size ? [...regs, ...units] : [...engs];
    if (!items.length && !add) { this.sel.clear(); this.refreshPanels(true); return; }
    this.select(items, add);
  }
  onKey(e) {
    if (e.target && (e.target.tagName === 'INPUT' || e.target.tagName === 'TEXTAREA')) return;
    const code = e.code;
    if (this.introOpen) { if (code === 'Enter') { this.closeModal(); this.start(); } return; }
    if (!$('#modal').classList.contains('hidden')) {
      if (code === 'Escape' || code === 'Enter' || code === 'F1') { e.preventDefault(); if (this.endShown) return; this.closeModal(); }
      return;
    }
    if (this.o.onKey && this.o.onKey(this, e)) { e.preventDefault(); return; }
    this.keys.add(code);
    const regs = this.selRegs();
    const shift = e.shiftKey;
    switch (code) {
      case 'F1': e.preventDefault(); this.showHelp(); return;
      case 'Space': e.preventDefault(); this.setPaused(!this.paused); return;
      case 'BracketLeft': this.stepSpeed(-1); return;
      case 'BracketRight': this.stepSpeed(1); return;
      case 'Equal': case 'NumpadAdd': this.r.setZoom(this.r.zoom + 1); return;
      case 'Minus': case 'NumpadSubtract': this.r.setZoom(this.r.zoom - 1); return;
      case 'Escape': if (this.ringOpen) this.closeRing(); else { this.sel.clear(); this.inspect = null; this.refreshPanels(true); } return;
      case 'KeyM': this.r.centerOn(30, 30); this.r.setZoom(1); return;
      case 'Home': { const rr = this.b.regs.filter(x => x.side === 0 && !x.dead); if (rr.length) this.r.centerOn(rr.reduce((a, x) => a + x.cx, 0) / rr.length, rr.reduce((a, x) => a + x.cy, 0) / rr.length); return; }
      case 'KeyO': if (this.f.danger) { this.dangerOn = !this.dangerOn; this.refreshPanels(true); } return;
      case 'KeyY': if (this.f.signals) this.fireSignal('A'); return;
      case 'KeyU': if (this.f.signals) this.fireSignal('B'); return;
      case 'KeyV': if (this.f.signals) { this.signalMode = this.signalMode === null ? 'A' : this.signalMode === 'A' ? 'B' : null; this.refreshPanels(true); } return;
    }
    if (code === 'KeyA' && (e.ctrlKey || e.metaKey)) { e.preventDefault(); this.select(this.b.regs.filter(r => r.side === 0 && !r.dead)); return; }
    if (this.f.digits && /^Digit[1-9]$/.test(code)) {
      const n = +code.slice(5);
      const r = this.b.regs.find(x => x.side === 0 && x.num === n && !x.dead);
      if (r) {
        if (this.lastDigit === n && performance.now() - this.lastDigitT < 350) this.r.centerOn(r.cx, r.cy);
        this.lastDigit = n; this.lastDigitT = performance.now();
        this.select([r], shift);
      }
      return;
    }
    if (code === 'KeyE' && !this.f.wasdE) {
      const es = this.b.engines.filter(x => x.side === 0 && !x.dead && x.type !== 'ladder');
      if (es.length) { const cur = this.selEngines()[0]; const i = (es.indexOf(cur) + 1) % es.length; this.select([es[i]]); this.r.centerOn(es[i].x, es[i].y); }
      return;
    }
    if (!regs.length) return;
    const mt = this.mouseTile();
    switch (code) {
      case 'KeyH': this.orderAll(regs, { kind: 'hold' }, shift); this.toast('Держать позицию', 'info'); break;
      case 'KeyX': for (const r of regs) this.giveOrder(r, { kind: 'retreat', x: r.rally.x, y: r.rally.y, fx: -1, fy: -1 }, shift); this.toast('Отступить к лагерю', 'info'); break;
      case 'KeyF': this.cycleFormation(regs); break;
      case 'KeyQ': this.runRing({ id: 'attack', x: mt.x, y: mt.y }); break;
      case 'KeyT': this.runRing({ id: 'wall', x: mt.x, y: mt.y }); break;
      case 'KeyG': this.runRing({ id: 'gate', x: mt.x, y: mt.y }); break;
      case 'KeyC': this.runRing({ id: 'crew', x: mt.x, y: mt.y }); break;
      case 'KeyR': if (this.f.ring) this.openRing(this.mouse.x, this.mouse.y, true); break;
    }
  }
  stepSpeed(d) {
    const sp = [0, 0.5, 1, 2, 3];
    let i = this.paused ? 0 : sp.indexOf(this.speed);
    i = Math.max(0, Math.min(sp.length - 1, i + d));
    if (!i) this.setPaused(true); else { this.speed = sp[i]; this.setPaused(false); }
  }
  mouseTile() { return this.r.s2tile(this.mouse.x, this.mouse.y, 0); }
  fireSignal(s) {
    if (this.b.signals[s]) return;
    const n = this.b.regs.filter(r => !r.dead && r.side === 0 && r.pending && r.pending.signal === s).length;
    this.b.signals[s] = true;
    this.toast(`Сигнал ${s === 'A' ? 'А' : 'Б'}! Выступили: ${n}`, 'good');
    for (const r of this.b.regs) if (!r.dead && r.side === 0 && r.pending && r.pending.signal === s) this.b.updateReg(r);
    this.refreshPanels(true);
  }

  // ------------------------------------------------------------ orders
  giveOrder(r, o, queue) {
    if (this.signalMode && !queue) o.signal = this.signalMode;
    this.b.order(r, o, queue);
  }
  orderAll(regs, o, queue) { for (const r of regs) this.giveOrder(r, Object.assign({}, o), queue); }
  cycleFormation(regs) {
    const i = (FORMS.findIndex(f => f[0] === regs[0].formation) + 1) % FORMS.length;
    this.setFormation(regs, FORMS[i][0]);
  }
  setFormation(regs, f) {
    for (const r of regs) {
      r.formation = f;
      if (r.order.kind === 'hold' || r.order.kind === 'move') {
        const ax = r.order.kind === 'move' ? r.ax : r.cx, ay = r.order.kind === 'move' ? r.ay : r.cy;
        this.b.applyOrder(r, { kind: 'move', x: ax, y: ay, fx: r.fx, fy: r.fy, formation: f, width: f === 'column' ? 3 : r.width });
      }
    }
    const name = FORMS.find(x => x[0] === f)[1];
    this.toast(`Строй: ${name}` + (f === 'shield' ? ' — стрелы держат щиты, но медленно' : f === 'loose' ? ' — меньше потерь от камней и стрел' : f === 'wedge' ? ' — удар с разбега сильнее' : ''), 'info');
    this.refreshPanels(true);
  }
  // What a right click on `p` would do with the current selection: {text, ok, run}
  plan(p, shift, alt) {
    const b = this.b, regs = this.selRegs(), engs = this.selEngines();
    const N = b.N;
    if (!regs.length && !engs.length) {
      if (this.o.planHook) return this.o.planHook(this, p, shift);
      return null;
    }
    if (engs.length && !regs.length) {
      const e = engs[0];
      const tx = p.x, ty = p.y;
      if (e.type === 'catapult') {
        let tgt = null, label = '';
        if (p.struct && p.struct.alive) { tgt = { kind: 'struct', s: p.struct, cell: p.cell }; label = p.struct.kind === 'gate' ? 'ворота' : p.struct.kind === 'tower' ? 'башню' : 'стену'; }
        else if (p.unit && p.unit.side === 1) { tgt = { kind: 'unit', u: p.unit }; label = p.unit.T.name.toLowerCase(); }
        else if (p.engine && p.engine.side === 1) { tgt = { kind: 'engine', e: p.engine }; label = 'машину'; }
        else if (alt) { tgt = { kind: 'point', x: tx, y: ty }; label = 'точку'; }
        if (tgt) {
          const pos = b.enginePos(tgt), d = hyp(e.x, e.y, pos.x, pos.y), D = e.D;
          const ok = d >= D.min && d <= D.max;
          return { ok, text: ok ? `ПКМ: катапульта бьёт ${label} — ${d.toFixed(1)} кл., разброс ±${b.catDispersion(e, pos.x, pos.y).toFixed(1)}` : `Цель вне дальности: ${d.toFixed(1)} кл. (можно ${D.min}–${D.max}). Подвезите ближе`,
            run: () => { for (const c of engs) if (c.type === 'catapult') b.engineOrder(c, { kind: 'target', target: tgt }); this.toast(ok ? 'Катапульта: цель задана' : 'Цель задана, но вне дальности — подвиньте катапульту', ok ? 'info' : 'bad'); } };
        }
      }
      if (e.type === 'ram' && p.struct && (p.struct.kind === 'gate' || p.struct.kind === 'wall') && p.struct.alive) {
        return { ok: true, text: `ПКМ: таран к ${p.struct.kind === 'gate' ? 'воротам' : 'стене'} (в ${p.struct.kind === 'gate' ? 6 : 5} раз сильнее мечей)`, run: () => { for (const x of engs) if (x.type === 'ram') b.engineOrder(x, { kind: 'target', target: { kind: 'struct', s: p.struct } }); } };
      }
      if (e.type === 'tower' && p.struct && p.struct.kind === 'wall' && p.struct.alive) {
        return { ok: true, text: 'ПКМ: подвести башню к этому участку стены и опустить мост', run: () => b.engineOrder(e, { kind: 'target', target: { kind: 'struct', s: p.struct, cell: p.cell } }) };
      }
      const s = b.snap(0, tx, ty, 3);
      if (!s) return { ok: false, text: 'Сюда машина не проедет', run: () => {} };
      if (b.insideFort(tx, ty) && b.gate.alive) return { ok: false, text: 'Внутрь крепости машину не провести: ворота целы', run: () => {} };
      return { ok: true, text: `ПКМ: ${engs.length > 1 ? 'машины едут' : e.name.toLowerCase() + ' едет'} сюда` + (e.type === 'catapult' ? ' (на ходу разобрана)' : ''), run: () => {
        engs.forEach((x, i) => b.engineOrder(x, { kind: 'move', x: s.x + (i % 3) * 1.5 - 1.5, y: s.y + Math.floor(i / 3) * 1.5 }));
        this.flash(s.x, s.y, '#f0d48a');
      } };
    }
    // regiments
    const names = regs.length === 1 ? regs[0].name : `${regs.length} полка`;
    if (p.engine && p.engine.side === 0 && p.engine.D.crew) {
      const e = p.engine;
      return { ok: true, text: `ПКМ: ${names} — дать людей в расчёт «${e.name}» (${e.crew.filter(u => !u.dead).length}/${e.D.crew})`, run: () => b.crewEngine(regs[0], e) };
    }
    if ((p.unit && p.unit.side === 1 && p.unit.reg) || (p.engine && p.engine.side === 1)) {
      const t = p.unit ? p.unit.reg : p.engine;
      const reach = this.reachable(regs[0], b.nodeOf(p.unit || { x: t.x, y: t.y, layer: 0 }));
      return { ok: reach, text: reach ? `ПКМ: атаковать «${t.name}»` + (p.unit && p.unit.layer === 1 ? ' (на стене: нужен путь наверх)' : '') : `Не дойти до «${t.name}»: ` + (p.unit && p.unit.layer === 1 ? 'враг на стене, нужны лестницы, башня или пролом' : 'нет пути'),
        run: () => { this.orderAll(regs, { kind: 'attack', target: t }, shift); this.flash(t.cx ?? t.x, t.cy ?? t.y, '#ff6b5e'); } };
    }
    if (p.struct && p.struct.kind === 'gate') {
      if (p.struct.alive) return { ok: true, text: 'ПКМ: рубить ворота мечами — медленно (таран в 6 раз быстрее и под крышей)', run: () => this.orderAll(regs, { kind: 'hitGate' }, shift) };
      return { ok: true, text: 'ПКМ: штурм через выбитые ворота к залу вождя', run: () => this.orderAll(regs, { kind: 'storm' }, shift) };
    }
    if (p.rubble) return { ok: true, text: 'ПКМ: штурм через пролом к залу вождя', run: () => this.orderAll(regs, { kind: 'storm' }, shift) };
    if (p.struct && (p.struct.kind === 'wall' || p.struct.kind === 'tower') && p.struct.alive) {
      let cell = p.cell;
      if (p.struct.kind === 'tower') { const n = this.nearestWall(p.x, p.y); if (n >= 0) cell = n; }
      const r0 = regs[0];
      const viaLink = this.reachable(r0, N + cell);
      const lad = regs.reduce((a, r) => a + r.ladders, 0);
      if (!viaLink && !lad) return { ok: false, text: 'Не взойти: нет лестниц у полка. Постройте их в обозе или подведите осадную башню', run: () => this.toast('Нет лестниц: обоз строит их за 4 с (6 дерева)', 'bad') };
      return { ok: true, text: viaLink ? 'ПКМ: на стену по готовому пути (башня, лестница или пролом)' : `ПКМ: штурм стены по лестницам (${lad} шт.) — лезут по одному, наверху их встречают`,
        run: () => { for (const r of regs) this.giveOrder(r, { kind: 'assault', cells: [cell] }, shift); } };
    }
    if (b.insideFort(p.x, p.y)) {
      const s = b.snap(0, p.x, p.y, 2);
      const reach = s && this.reachable(regs[0], s.c);
      return { ok: !!reach, text: reach ? 'ПКМ: штурмовать сюда' : 'Внутрь не пройти: ворота закрыты. Таран, пролом, лестницы или башня', run: () => { if (s) this.orderAll(regs, { kind: 'storm', node: s.c }, shift); } };
    }
    const s = b.snap(0, p.x, p.y, 3);
    if (!s) return { ok: false, text: 'Сюда не пройти', run: () => {} };
    return { ok: true, text: `ПКМ: ${names} — идти сюда строем` + (shift ? ' (в очередь)' : '') + (this.signalMode ? ` по сигналу ${this.signalMode === 'A' ? 'А' : 'Б'}` : ''), run: () => this.groupMove(regs, s.x, s.y, shift) };
  }
  reachable(reg, node) {
    const f = this.b.field([node]);
    return reg.alive.some(u => f[this.b.nodeOf(u)] < Infinity);
  }
  nearestWall(x, y) {
    const b = this.b; let best = -1, bd = 1e9;
    for (const s of b.structs) if (s.kind === 'wall' && s.alive) { const d = hyp(s.x, s.y, x, y); if (d < bd) { bd = d; best = s.cells[0]; } }
    return best;
  }
  rightClick(sx, sy, shift, alt) {
    if (this.o.onRightClick && this.o.onRightClick(this, sx, sy, shift)) return;
    const p = this.pick(sx, sy);
    const pl = this.plan(p, shift, alt);
    if (!pl) return;
    if (!pl.ok) { this.toast(pl.text, 'bad'); }
    pl.run();
    if (this.o.onOrder) this.o.onOrder(this);
    this.refreshPanels(true);
  }
  flash(x, y, c) { this.flashes = this.flashes || []; this.flashes.push({ x, y, c, t: performance.now() }); }
  groupMove(regs, x, y, queue) {
    const b = this.b;
    let gx = 0, gy = 0; for (const r of regs) { gx += r.cx; gy += r.cy; } gx /= regs.length; gy /= regs.length;
    let fx = x - gx, fy = y - gy; const l = Math.hypot(fx, fy);
    if (l < 1.5) { fx = regs[0].fx; fy = regs[0].fy; } else { fx /= l; fy /= l; }
    const rx = -fy, ry = fx;
    const sorted = regs.slice().sort((a, c) => ((a.cx - gx) * rx + (a.cy - gy) * ry) - ((c.cx - gx) * rx + (c.cy - gy) * ry));
    const widths = sorted.map(r => r.width * 0.85 + 1.4);
    const total = widths.reduce((a, w) => a + w, 0);
    let off = -total / 2;
    sorted.forEach((r, i) => {
      const c = off + widths[i] / 2; off += widths[i];
      const back = CR.UNITS[r.type].ranged && regs.length > 1 && regs.some(q => !CR.UNITS[q.type].ranged) ? 0 : 0;
      this.giveOrder(r, { kind: 'move', x: x + rx * c - fx * back, y: y + ry * c - fy * back, fx, fy, width: r.width, formation: r.formation }, queue);
    });
    this.flash(x, y, '#f0d48a');
  }
  dragLine(d) {
    const a = this.r.s2tile(d.x0, d.y0, 0), c = this.r.s2tile(d.x1, d.y1, 0);
    return { a, c };
  }
  dragPlan(d) {
    const regs = this.selRegs(); if (!regs.length) return null;
    const { a, c } = this.dragLine(d);
    let dx = c.x - a.x, dy = c.y - a.y; const L = Math.hypot(dx, dy) || 0.01; dx /= L; dy /= L;
    let fx = -dy, fy = dx;
    let gx = 0, gy = 0; for (const r of regs) { gx += r.cx; gy += r.cy; } gx /= regs.length; gy /= regs.length;
    const mx = (a.x + c.x) / 2, my = (a.y + c.y) / 2;
    if ((mx - gx) * fx + (my - gy) * fy < 0) { fx = -fx; fy = -fy; }
    const tot = regs.reduce((s, r) => s + r.count, 0);
    const sorted = regs.slice().sort((p, q) => ((p.cx - gx) * dx + (p.cy - gy) * dy) - ((q.cx - gx) * dx + (q.cy - gy) * dy));
    let off = 0; const out = [];
    for (const r of sorted) {
      const seg = L * r.count / tot, sp = r.formation === 'loose' ? 1.35 : r.formation === 'shield' ? 0.62 : 0.85;
      const width = Math.max(2, Math.min(r.count, Math.round(seg / sp)));
      const cx = a.x + dx * (off + seg / 2), cy = a.y + dy * (off + seg / 2);
      off += seg;
      out.push({ r, x: cx, y: cy, fx, fy, width });
    }
    return out;
  }
  dragOrder(d, queue) {
    const pl = this.dragPlan(d); if (!pl) return;
    for (const q of pl) this.giveOrder(q.r, { kind: 'move', x: q.x, y: q.y, fx: q.fx, fy: q.fy, width: q.width, formation: q.r.formation }, queue);
    this.toast(`Строй по линии: ${pl.map(q => q.width).join(' / ')} в ширину`, 'info');
    if (this.o.onOrder) this.o.onOrder(this);
  }

  // ------------------------------------------------------------ ring of orders
  ringItems() {
    const it = [
      { id: 'hold', t: 'Держать', k: 'H', ic: 'hold' }, { id: 'attack', t: 'Атака', k: 'Q', ic: 'attack' },
      { id: 'wall', t: 'На стену', k: 'T', ic: 'wall' }, { id: 'gate', t: 'Ворота', k: 'G', ic: 'gate' },
      { id: 'crew', t: 'В расчёт', k: 'C', ic: 'crew' }, { id: 'form', t: 'Строй', k: 'F', ic: 'formation' },
      { id: 'retreat', t: 'Отступить', k: 'X', ic: 'retreat' }
    ];
    return this.o.ringItems ? this.o.ringItems(this, it) : it;
  }
  openRing(sx, sy, fromKey) {
    const items = this.ringItems(), ring = $('#ring');
    this.ringOpen = true; this.ringItem = null; this.ringAt = { sx, sy, t: this.r.s2tile(sx, sy, 0) };
    if (this.drag) this.drag.ringFromKey = fromKey;
    const R = 112, n = items.length;
    const regs = this.selRegs();
    ring.innerHTML = `<div class="ring-c"><b>${regs.reduce((a, r) => a + r.count, 0)} бойцов</b><span>${regs.length} полк${regs.length > 1 ? 'а' : ''}</span></div>`;
    items.forEach((x, i) => {
      const a = -Math.PI / 2 - i / n * Math.PI * 2;
      const el = h('div', 'ri', `<div class="med">${CR.iconImg(x.ic, 3)}</div><div class="lab">${x.t} ${kc(x.k)}</div>`);
      el.style.left = Math.round(Math.cos(a) * R) + 'px'; el.style.top = Math.round(Math.sin(a) * R) + 'px';
      el.onmouseenter = () => { this.ringItem = x; ring.querySelectorAll('.ri').forEach(q => q.classList.remove('on')); el.classList.add('on'); };
      el.onmouseleave = () => { if (this.ringItem === x) { this.ringItem = null; el.classList.remove('on'); } };
      el.onclick = () => { if (!this.ringOpen) return; this.runRing(x); this.closeRing(); };
      ring.appendChild(el);
    });
    ring.style.left = sx + 'px'; ring.style.top = sy + 'px';
    ring.classList.remove('hidden');
  }
  ringHover(e) {}
  closeRing() { this.ringOpen = false; this.ringItem = null; $('#ring').classList.add('hidden'); }
  runRing(x) {
    const b = this.b, regs = this.selRegs();
    if (!regs.length) return;
    const at = x.x != null ? { x: x.x, y: x.y } : (this.ringAt ? this.ringAt.t : this.mouseTile());
    if (this.o.runRing && this.o.runRing(this, x, at)) return;
    switch (x.id) {
      case 'hold': this.orderAll(regs, { kind: 'hold' }); this.toast('Держать', 'info'); break;
      case 'retreat': for (const r of regs) this.giveOrder(r, { kind: 'retreat', x: r.rally.x, y: r.rally.y, fx: -1, fy: -1 }); this.toast('Отступить к лагерю', 'info'); break;
      case 'form': this.cycleFormation(regs); break;
      case 'attack': {
        let best = null, bd = 1e9;
        for (const r of b.regs) if (!r.dead && r.side === 1 && r.state !== 'rout' && r.count) { const d = hyp(r.cx, r.cy, at.x, at.y) + (r.alive[0] && r.alive[0].layer ? 6 : 0); if (d < bd) { bd = d; best = r; } }
        if (best) { this.orderAll(regs, { kind: 'attack', target: best }); this.toast(`Атака: «${best.name}»`, 'info'); }
        break;
      }
      case 'wall': {
        const c = this.nearestWall(at.x, at.y);
        if (c >= 0) { const pl = this.plan({ struct: b.structAt(c), cell: c, x: at.x, y: at.y }); if (pl) { if (!pl.ok) this.toast(pl.text, 'bad'); else this.toast(pl.text.replace('ПКМ: ', ''), 'info'); pl.run(); } }
        break;
      }
      case 'gate': {
        const pl = this.plan({ struct: b.gate, cell: b.gate.cells[0], x: b.gate.x, y: b.gate.y });
        if (pl) { this.toast(pl.text.replace('ПКМ: ', ''), 'info'); pl.run(); }
        break;
      }
      case 'crew': {
        let best = null, bd = 1e9;
        for (const e of b.engines) if (!e.dead && e.side === 0 && e.D.crew && e.crew.filter(u => !u.dead).length < e.D.crew) { const d = hyp(e.x, e.y, regs[0].cx, regs[0].cy); if (d < bd) { bd = d; best = e; } }
        if (best) b.crewEngine(regs[0], best); else this.toast('Всем машинам хватает расчёта', 'info');
        break;
      }
    }
    this.refreshPanels(true);
  }

  // ------------------------------------------------------------ overlays drawn in the world
  drawGround(ctx, r) {
    const b = this.b, now = performance.now();
    if (this.dangerOn || (this.f.danger && this.paused && this.o.dangerOnPause)) this.drawDanger(ctx, r);
    // orders of the selected regiments
    for (const it of this.sel) {
      if (!it.isReg || it.dead) continue;
      if (it.pending) { const t = CR.orderPoint(b, it, it.pending); if (t) { r.dotLine(ctx, [{ x: it.cx, y: it.cy }, t], '#f0b04a', 5); r.groundRing(ctx, t.x, t.y, 0.8, '#f0b04a', true); } }
      const o = it.order;
      if (o.kind === 'move' || o.kind === 'retreat') {
        r.dotLine(ctx, [{ x: it.cx, y: it.cy }, { x: it.ax, y: it.ay }], '#f0d48a', 4);
        for (const u of it.alive) if (u.slot && !u.crewOf) r.ghost(ctx, u.slot.x, u.slot.y, 'rgba(240,212,138,0.5)');
      } else if (o.kind === 'attack' && !o.target.dead) {
        r.dotLine(ctx, [{ x: it.cx, y: it.cy }, { x: o.target.cx ?? o.target.x, y: o.target.cy ?? o.target.y }], '#ff6b5e', 3);
        r.groundRing(ctx, o.target.cx ?? o.target.x, o.target.cy ?? o.target.y, 1.6, '#ff6b5e', true);
      } else if (o.kind === 'assault' && it.assault) {
        for (const s of it.assault.spots) { r.tileHi(ctx, s.foot, 'rgba(240,212,138,0.35)'); r.dotLine(ctx, [{ x: it.cx, y: it.cy }, { x: s.foot % b.W + 0.5, y: Math.floor(s.foot / b.W) + 0.5 }], '#f0d48a', 4); }
      } else if (o.kind === 'storm' || o.kind === 'hitGate') {
        r.dotLine(ctx, [{ x: it.cx, y: it.cy }, { x: o.kind === 'hitGate' ? b.gate.x + 1 : b.hall.x, y: o.kind === 'hitGate' ? b.gate.y : b.hall.y }], '#ffb15e', 4);
      }
      let px = it.ax, py = it.ay;
      for (const q of it.queue) if (q.kind === 'move') { r.dotLine(ctx, [{ x: px, y: py }, { x: q.x, y: q.y }], 'rgba(240,212,138,0.6)', 5); r.groundRing(ctx, q.x, q.y, 0.6, 'rgba(240,212,138,0.8)'); px = q.x; py = q.y; }
    }
    // engines
    for (const it of this.sel) {
      if (!it.isEngine || it.dead) continue;
      if (it.type === 'catapult') {
        r.groundRing(ctx, it.x, it.y, it.D.max, 'rgba(240,212,138,0.55)', true);
        r.groundRing(ctx, it.x, it.y, it.D.min, 'rgba(255,107,94,0.55)', true);
        const p = b.enginePos(it.target);
        if (p) { const d = b.catDispersion(it, p.x, p.y); r.groundDisc(ctx, p.x, p.y, d, 'rgba(255,177,94,0.22)', p.z); r.groundRing(ctx, p.x, p.y, d, '#ffb15e', false, p.z); r.arc(ctx, it.x, it.y, 14, p.x, p.y, p.z, 50 + hyp(it.x, it.y, p.x, p.y) * 7, 'rgba(255,240,200,0.85)'); }
      }
      if (it.goal) r.dotLine(ctx, [{ x: it.x, y: it.y }, it.goal], '#f0d48a', 4);
      if (it.type === 'wagon') r.groundRing(ctx, it.x, it.y, 5, 'rgba(127,211,154,0.6)', true);
      if (it.type === 'tower' && it.wall != null) r.tileHi(ctx, it.wall, 'rgba(240,212,138,0.4)', 16);
    }
    // hover preview for catapult targeting
    const engs = this.selEngines();
    if (this.mouse.in && engs.length && engs[0].type === 'catapult' && this.hoverPick) {
      const e = engs[0], p = this.hoverPick;
      const tgt = p.struct && p.struct.alive ? { kind: 'struct', s: p.struct, cell: p.cell } : p.unit && p.unit.side === 1 ? { kind: 'unit', u: p.unit } : null;
      if (tgt) {
        const pos = b.enginePos(tgt), d = hyp(e.x, e.y, pos.x, pos.y), ok = d >= e.D.min && d <= e.D.max, disp = b.catDispersion(e, pos.x, pos.y);
        r.groundDisc(ctx, pos.x, pos.y, disp, ok ? 'rgba(127,211,154,0.18)' : 'rgba(255,107,94,0.2)', pos.z);
        r.groundRing(ctx, pos.x, pos.y, disp, ok ? '#7fd39a' : '#ff6b5e', true, pos.z);
        r.arc(ctx, e.x, e.y, 14, pos.x, pos.y, pos.z, 50 + d * 7, ok ? 'rgba(127,211,154,0.9)' : 'rgba(255,107,94,0.9)');
      }
    }
    // formation drag preview
    const d = this.drag;
    if (d && d.btn === 2 && d.moved && !this.ringOpen && this.f.drag) {
      const pl = this.dragPlan(d);
      if (pl) for (const q of pl) {
        const n = q.r.alive.filter(u => !u.crewOf).length;
        for (const s of b.slotPositions(q.r, q.x, q.y, q.fx, q.fy, q.width, q.r.formation, 0, n)) r.ghost(ctx, s.x, s.y, 'rgba(240,212,138,0.85)');
        r.dotLine(ctx, [{ x: q.x, y: q.y }, { x: q.x + q.fx * 2, y: q.y + q.fy * 2 }], '#f0d48a', 2);
      }
    }
    if (this.flashes) {
      this.flashes = this.flashes.filter(f => now - f.t < 600);
      for (const f of this.flashes) r.groundRing(ctx, f.x, f.y, 0.3 + (now - f.t) / 400, f.c);
    }
    if (this.o.groundHook) this.o.groundHook(ctx, r, this);
  }
  drawDanger(ctx, r) {
    const b = this.b;
    if (!this.dangerGrid || b.tick - this.dangerTick > 10) {
      this.dangerTick = b.tick;
      const g = this.dangerGrid = new Uint8Array(b.N);
      const shooters = b.units.filter(u => !u.dead && u.side === 1 && u.T.ranged);
      const f = b.fort;
      for (let y = f.y0 - 13; y <= f.y1 + 13; y++) for (let x = f.x0 - 13; x <= f.x1 + 13; x++) {
        if (!b.inb(x, y) || b.insideFort(x + 0.5, y + 0.5)) continue;
        let n = 0;
        for (const s of shooters) if (hyp(s.x, s.y, x + 0.5, y + 0.5) <= s.T.range + (s.layer ? 1.5 : 0)) n++;
        g[b.idx(x, y)] = Math.min(255, n);
      }
    }
    const g = this.dangerGrid;
    for (let c = 0; c < b.N; c++) if (g[c] && b.kind[c] === 0) r.tileHi(ctx, c, `rgba(255,70,50,${Math.min(0.42, 0.05 + g[c] * 0.025)})`);
    for (const s of b.structs) if (s.ballista && s.alive) r.groundRing(ctx, s.x, s.y, 15.5, 'rgba(255,107,94,0.9)', true);
    if (b.gate.alive && b.cauldronManned()) for (const c of b.gate.front) r.tileHi(ctx, c, 'rgba(255,160,40,0.55)');
  }
  drawScreen(m, r) {
    const d = this.drag;
    if (d && d.btn === 0 && d.moved) {
      m.strokeStyle = '#f0d48a'; m.lineWidth = 1; m.fillStyle = 'rgba(240,212,138,0.08)';
      const x = Math.min(d.x0, d.x1), y = Math.min(d.y0, d.y1), w = Math.abs(d.x1 - d.x0), hh = Math.abs(d.y1 - d.y0);
      m.fillRect(x, y, w, hh); m.strokeRect(x + 0.5, y + 0.5, w, hh);
    }
    if (this.o.screenHook) this.o.screenHook(m, r, this);
  }

  // ------------------------------------------------------------ panels
  refreshPanels(force) {
    const b = this.b;
    $('#clock').textContent = `${String(Math.floor(b.tick / 600)).padStart(2, '0')}:${String(Math.floor(b.tick / 10) % 60).padStart(2, '0')}`;
    const a0 = b.aliveCount(0, true), a1 = b.aliveCount(1);
    $('#cnt0').textContent = a0; $('#cnt1').textContent = a1;
    $('#baro').style.width = Math.round(100 * a0 / Math.max(1, a0 + a1)) + '%';
    const dbt = $('#dangerBtn'); if (dbt) dbt.classList.toggle('on', this.dangerOn);
    const abt = $('#apBtn'); if (abt) abt.classList.toggle('on', this.autoPause);
    document.querySelectorAll('.sig').forEach(bt => bt.classList.toggle('done', !!b.signals[bt.dataset.s]));
    // hint line
    if (this.mouse.in && !this.drag) {
      const p = this.hoverPick = this.pick(this.mouse.x, this.mouse.y);
      const pl = this.plan(p, this.keys.has('ShiftLeft') || this.keys.has('ShiftRight'), this.keys.has('AltLeft'));
      const hl = $('#hintline');
      const base = this.o.hintBase ? this.o.hintBase(this) : '';
      hl.innerHTML = pl ? `<span class="${pl.ok ? '' : 'bad'}">${pl.text}</span>` : base;
      hl.classList.toggle('show', !!(pl || base));
      this.r.hoverReg = p.unit && p.unit.reg ? p.unit.reg : this.inspect || null;
    }
    this.renderLeft(force);
    this.renderSel(force);
    this.renderCard(force);
    if (this.f.stages) this.renderStages();
    if (this.o.panels) this.o.panels(this, force);
  }
  renderLeft(force) {
    const b = this.b, el = $('#left');
    const regs = b.regs.filter(r => r.side === 0);
    const key = regs.map(r => [r.id, r.count, r.state, Math.round(r.morale / 5), this.sel.has(r), r.dead, r.signalWait, r.blocked ? 1 : 0, r.order.kind].join(':')).join('|') + this.selEngines().map(e => e.id).join(',');
    if (!force && key === this.leftKey) return;
    this.leftKey = key;
    el.innerHTML = `<div class="dl-h">ПОЛКИ</div>` + regs.map(r => `
      <div class="dl-r ${this.sel.has(r) ? 'on' : ''} ${r.dead ? 'dead' : ''} st-${r.state}" data-id="${r.id}" title="${r.name}: ${r.count}/${r.startCount}, мораль ${Math.round(r.morale)}">
        <div class="flag" style="background:${r.color}"><b>${r.num || ''}</b></div>
        <div class="dl-m"><div class="dl-n">${CR.iconImg(r.icon === 'archer' ? 'volley' : r.icon === 'spear' ? 'wedge' : 'attack', 1)} ${r.name}</div>
        <div class="bars"><i class="hp" style="width:${Math.round(100 * r.count / r.startCount)}%"></i></div>
        <div class="bars mo"><i style="width:${Math.max(0, Math.round(r.morale))}%"></i></div></div>
        <div class="dl-c">${r.dead ? '—' : r.count}<span>${r.state === 'rout' ? 'бегут' : r.pending ? 'ждут ' + (r.pending.signal === 'A' ? 'А' : 'Б') : r.blocked ? 'нет пути' : r.state === 'waver' ? 'дрогнули' : ordName(r)}</span></div>
      </div>`).join('') + this.engineRows();
    el.querySelectorAll('.dl-r').forEach(row => {
      row.onclick = (e) => { const r = b.regs.find(x => x.id === +row.dataset.id); if (r && !r.dead) this.select([r], e.shiftKey); };
      row.ondblclick = () => { const r = b.regs.find(x => x.id === +row.dataset.id); if (r) this.r.centerOn(r.cx, r.cy); };
    });
    el.querySelectorAll('.dl-e').forEach(row => {
      row.onclick = (e) => { const x = b.engines.find(q => q.id === +row.dataset.id); if (x && !x.dead) this.select([x], e.shiftKey); };
      row.ondblclick = () => { const x = b.engines.find(q => q.id === +row.dataset.id); if (x) this.r.centerOn(x.x, x.y); };
    });
  }
  engineRows() {
    const es = this.b.engines.filter(e => e.side === 0 && e.type !== 'ladder');
    if (!es.length) return '';
    return `<div class="dl-h">МАШИНЫ ${kc('E')}</div>` + es.map(e => {
      const why = e.dead ? [] : this.b.diagnose(e), bad = why.find(w => !w.ok);
      return `<div class="dl-e ${this.sel.has(e) ? 'on' : ''} ${e.dead ? 'dead' : ''}" data-id="${e.id}">${CR.iconImg(e.type === 'wagon' ? 'wagon' : e.type, 2)}<div class="dl-m"><div class="dl-n">${e.name}</div><div class="bars"><i class="hp" style="width:${Math.round(100 * e.hp / e.maxHp)}%"></i></div></div><div class="dl-c">${e.dead ? '<span class="bad">разбит</span>' : bad ? '<span class="bad">' + shortWhy(bad.text) + '</span>' : '<span class="good">' + engState(e) + '</span>'}</div></div>`;
    }).join('');
  }
  renderSel(force) {
    const el = $('#selp'), regs = this.selRegs(), units = this.selUnits();
    if (this.o.renderSel && this.o.renderSel(this, el, force)) return;
    if (!regs.length) { el.classList.add('hidden'); this.selKey = null; return; }
    const key = regs.map(r => [r.id, r.count, r.state, Math.round(r.morale), r.formation, r.order.kind, r.ladders, r.blocked, r.signalWait].join(':')).join('|') + this.signalMode;
    if (!force && key === this.selKey) return;
    this.selKey = key;
    el.classList.remove('hidden');
    const n = regs.reduce((a, r) => a + r.count, 0), n0 = regs.reduce((a, r) => a + r.startCount, 0);
    const mor = regs.reduce((a, r) => a + r.morale * r.count, 0) / Math.max(1, n);
    let hp = 0, hpm = 0; for (const r of regs) for (const u of r.alive) if (!u.crewOf) { hp += u.hp; hpm += u.maxHp; }
    const comp = {}; for (const r of regs) comp[r.type] = (comp[r.type] || 0) + r.count;
    const compT = Object.entries(comp).map(([t, c]) => `${CR.UNITS[t].name.toLowerCase()} ${c}`).join(' · ');
    const lad = regs.reduce((a, r) => a + r.ladders, 0);
    const blocked = regs.find(r => r.blocked);
    const orders = this.o.selOrders ? this.o.selOrders(this, regs) : [
      ['hold', 'Держать', 'H'], ['attack', 'Атака', 'Q'], ['wall', 'На стену', 'T'], ['gate', 'Ворота', 'G'], ['crew', 'В расчёт', 'C'], ['retreat', 'Отступить', 'X']
    ];
    el.innerHTML = `
      <div class="sp-l"><div class="sp-t">${regs.length === 1 ? regs[0].name : regs.length + ' полка'} <span>${n}/${n0}</span></div>
        <div class="sp-s">${compT}${lad ? ` · лестниц ${lad}` : ''}</div>
        ${blocked ? `<div class="sp-why">${blocked.blocked}</div>` : ''}</div>
      <div class="sp-m">
        <div class="sp-bar"><label>Здоровье</label><div class="bar"><i class="hp" style="width:${Math.round(100 * hp / Math.max(1, hpm))}%"></i></div><b>${Math.round(100 * hp / Math.max(1, hpm))} %</b></div>
        <div class="sp-bar"><label>Мораль</label><div class="bar"><i class="mo ${mor < 15 ? 'bad' : mor < 35 ? 'warn' : ''}" style="width:${Math.round(mor)}%"></i></div><b>${regs.some(r => r.state === 'rout') ? 'бегут' : regs.some(r => r.state === 'waver') ? 'дрогнули' : 'стоят'}</b></div>
        <div class="sp-forms">${FORMS.map(f => `<button class="fb ${regs.every(r => r.formation === f[0]) ? 'on' : ''}" data-f="${f[0]}" title="${f[1]}">${CR.iconImg(f[2], 2)}</button>`).join('')}<span class="sp-fl">${FORMS.find(f => f[0] === regs[0].formation)[1]} ${kc('F')}</span></div>
      </div>
      <div class="sp-o">${orders.map(o => `<button class="ob" data-o="${o[0]}" title="${o[1]}">${CR.iconImg(o[3] || (o[0] === 'wall' ? 'wall' : o[0] === 'retreat' ? 'retreat' : o[0] === 'gate' ? 'gate' : o[0] === 'crew' ? 'crew' : o[0] === 'attack' ? 'attack' : o[0] === 'hold' ? 'hold' : 'flag'), 2)}<span>${o[1]}</span>${kc(o[2])}</button>`).join('')}
      ${this.f.signals ? `<button class="ob sigm ${this.signalMode ? 'on' : ''}" data-o="sigmode" title="Следующие приказы ждут сигнала">${CR.iconImg('horn', 2)}<span>${this.signalMode ? 'по сигналу ' + (this.signalMode === 'A' ? 'А' : 'Б') : 'сразу'}</span>${kc('V')}</button>` : ''}</div>`;
    el.querySelectorAll('.fb').forEach(bt => bt.onclick = () => this.setFormation(this.selRegs(), bt.dataset.f));
    el.querySelectorAll('.ob').forEach(bt => bt.onclick = () => {
      const id = bt.dataset.o;
      if (id === 'sigmode') { this.signalMode = this.signalMode === null ? 'A' : this.signalMode === 'A' ? 'B' : null; this.refreshPanels(true); return; }
      const c = this.selRegs()[0]; this.runRing({ id, x: c.cx, y: c.cy });
    });
  }
  renderCard(force) {
    const el = $('#card'), engs = this.selEngines();
    const e = engs[0];
    if (!e || engs.length > 1) { el.classList.add('hidden'); this.cardKey = null; return; }
    const why = this.b.diagnose(e);
    const key = e.id + ':' + e.hp + ':' + why.map(w => w.ok + w.text).join('|') + e.queue.length + (e.queue[0] ? Math.floor(e.queue[0].p / 10) : '') + e.wood + e.stones + e.ammo;
    if (!force && key === this.cardKey) return;
    this.cardKey = key;
    el.classList.remove('hidden');
    const bad = why.find(w => !w.ok), wrn = why.find(w => w.warn);
    let actions = '';
    if (e.type === 'wagon') {
      const tgt = this.lastRegForLadders();
      actions = `<div class="cd-h">Строить у обоза</div><div class="cd-build">` + ['ladder', 'mantlet', 'ram', 'catapult', 'tower'].map(t => {
        const D = CR.ENGINES[t], c = D.cost || {};
        const can = (c.wood || 0) <= e.wood && (c.stone || 0) <= e.stones;
        return `<button class="bb ${can ? '' : 'no'}" data-t="${t}" title="${D.name}: ${(D.build / 10).toFixed(0)} с">${CR.iconImg(t === 'ladder' ? 'wall' : t, 2)}<span>${D.name}</span><em>${c.wood ? c.wood + ' дер.' : ''}${c.stone ? ' ' + c.stone + ' кам.' : ''}</em></button>`;
      }).join('') + `</div><div class="cd-note">Лестница уходит полку «${tgt ? tgt.name : '—'}» (последний выбранный пеший полк). Очередь: ${e.queue.map(q => CR.ENGINES[q.type].name).join(', ') || 'пусто'}</div>`;
    } else if (e.D.crew) {
      actions = `<div class="cd-row">${e.type === 'catapult' ? `<button class="btn sm" data-a="untarget">Сбросить цель</button>` : ''}<button class="btn sm" data-a="release">Распустить расчёт</button></div>
        <div class="cd-note">Людей в расчёт: выделите полк и ПКМ по машине (или ${kc('C')}).${e.type === 'catapult' ? ' Цель: ПКМ по стене, башне, воротам или врагу; Alt+ПКМ — по точке.' : e.type === 'ram' ? ' Цель: ПКМ по воротам.' : e.type === 'tower' ? ' Цель: ПКМ по участку стены.' : ''}</div>`;
    }
    el.innerHTML = `
      <div class="cd-top">${CR.iconImg(e.type === 'wagon' ? 'wagon' : e.type, 3)}<div><div class="cd-t">${e.name}</div><div class="cd-s">${e.type === 'catapult' ? `камни ${e.ammo}/${e.ammoMax} · ${e.D.min}–${e.D.max} клеток · расчёт ${e.D.crew}` : e.type === 'ram' ? `удар 45–60 по воротам · расчёт ${e.D.crew} · крыша от стрел` : e.type === 'tower' ? `мост на стену · 3 бойца разом · расчёт ${e.D.crew}` : e.type === 'mantlet' ? 'щит от стрел · толкает 1' : e.type === 'wagon' ? 'камни, дерево, мастерская' : ''}</div></div></div>
      <div class="cd-hp"><div class="bar"><i class="hp" style="width:${Math.round(100 * e.hp / e.maxHp)}%"></i></div><b>${e.hp}/${e.maxHp}</b></div>
      <div class="cd-state ${bad ? 'bad' : wrn ? 'warn' : 'good'}">${bad ? 'Не работает: ' + bad.text : 'Работает: ' + engState(e) + (wrn ? ' · внимание' : '')}</div>
      <ul class="why">${why.map(w => `<li class="${!w.ok ? 'no' : w.warn ? 'wa' : 'ok'}">${w.text}</li>`).join('')}</ul>
      ${actions}`;
    el.querySelectorAll('[data-a]').forEach(bt => bt.onclick = () => {
      if (bt.dataset.a === 'untarget') { e.target = null; }
      if (bt.dataset.a === 'release') { this.b.releaseCrew(e); this.toast('Расчёт вернулся в полки', 'info'); }
      this.refreshPanels(true);
    });
    el.querySelectorAll('.bb').forEach(bt => bt.onclick = () => { this.b.queueBuild(e, bt.dataset.t, this.lastRegForLadders()); this.pumpMsgs(); this.refreshPanels(true); });
  }
  lastRegForLadders() {
    const regs = this.b.regs.filter(r => r.side === 0 && !r.dead && !CR.UNITS[r.type].ranged);
    return regs.find(r => r === this.lastFoot) || regs[0];
  }
  renderStages() {
    const el = $('#stagebar');
    const st = (this.o.stages || CR.defaultStages)(this.b, this);
    el.classList.remove('hidden');
    el.innerHTML = st.map((s, i) => `<div class="stg ${s.done ? 'done' : s.now ? 'now' : ''}" title="${s.tip || ''}"><i>${s.done ? '✓' : i + 1}</i><div><b>${s.t}</b><span>${s.s || ''}</span></div></div>`).join('<div class="stg-sep"></div>');
  }

  // ------------------------------------------------------------ minimap
  buildMinimap() {
    const b = this.b, c = document.createElement('canvas'); c.width = 260; c.height = 140;
    const x = c.getContext('2d');
    const s = 2;
    this.mmS = s; this.mmOX = 130; this.mmOY = 6;
    for (let yy = 0; yy < b.H; yy++) for (let xx = 0; xx < b.W; xx++) {
      const cc = b.idx(xx, yy), t = b.terrain[cc], k = b.kind[cc];
      x.fillStyle = k === K.WALL || k === K.TOWER || k === K.GATE ? '#a8743f' : k === K.HALL || k === K.HUT ? '#7a5a3a' : t === 2 ? '#2f5f2c' : t === 1 ? '#8d7650' : '#4f8a35';
      const px = this.mmOX + (xx - yy) * s, py = this.mmOY + (xx + yy) * s / 2;
      x.fillRect(px - s, py, s * 2, s);
    }
    this.mmBase = c;
    const mc = $('#minic');
    const go = (e) => { const r = mc.getBoundingClientRect(); const mx = (e.clientX - r.left) * 260 / r.width, my = (e.clientY - r.top) * 140 / r.height; const a = (mx - this.mmOX) / s, bb = (my - this.mmOY) / (s / 2); this.r.centerOn((a + bb) / 2, (bb - a) / 2); };
    mc.addEventListener('mousedown', e => { go(e); this.mmDrag = true; });
    mc.addEventListener('mousemove', e => { if (this.mmDrag) go(e); });
    root.addEventListener('mouseup', () => { this.mmDrag = false; });
  }
  drawMinimap() {
    const b = this.b, x = $('#minic').getContext('2d'), s = this.mmS;
    x.clearRect(0, 0, 260, 140); x.drawImage(this.mmBase, 0, 0);
    const P = (tx, ty) => [this.mmOX + (tx - ty) * s, this.mmOY + (tx + ty) * s / 2];
    for (const st of b.structs) if (!st.alive && st.kind !== 'gate') { x.fillStyle = '#e0c070'; for (const c of st.cells) { const [px, py] = P(c % b.W, Math.floor(c / b.W)); x.fillRect(px - 1, py, 3, 2); } }
    for (const u of b.units) { if (u.dead) continue; const [px, py] = P(u.x, u.y); x.fillStyle = u.side ? '#ff6b5e' : (u.reg && this.sel.has(u.reg) ? '#fff2c0' : '#8fb8ea'); x.fillRect(px, py, 1, 1); }
    for (const e of b.engines) { if (e.dead || e.type === 'ladder') continue; const [px, py] = P(e.x, e.y); x.fillStyle = '#f0d48a'; x.fillRect(px - 1, py - 1, 3, 3); }
    const r = this.r, cs = [[0, 0], [r.cssW, 0], [r.cssW, r.cssH], [0, r.cssH]].map(([sx, sy]) => { const t = r.s2tile(sx, sy, 0); return P(t.x, t.y); });
    x.strokeStyle = 'rgba(240,212,138,0.9)'; x.lineWidth = 1; x.beginPath(); cs.forEach(([px, py], i) => i ? x.lineTo(px, py) : x.moveTo(px, py)); x.closePath(); x.stroke();
  }
}
function ordName(r) {
  const k = r.order.kind;
  return { hold: 'держат', move: 'идут', retreat: 'отходят', attack: 'атакуют', attackMove: 'наступают', assault: 'штурм стены', storm: 'штурм', hitGate: 'рубят ворота', follow: 'за вождём' }[k] || k;
}
function shortWhy(t) { return t.split(/[:—(]/)[0].trim().slice(0, 22); }
function engState(e) {
  if (e.type === 'catapult') return e.moving ? 'едет' : e.assembled < 1 ? 'сборка' : e.target ? (e.cd > 0 ? 'заряжает' : 'стреляет') : 'ждёт цель';
  if (e.type === 'ram') return e.moving ? 'едет' : e.target ? 'бьёт' : 'ждёт';
  if (e.type === 'tower') return e.state === 'docked' ? 'мост опущен' : e.state === 'docking' ? 'мост' : e.moving ? 'едет' : 'ждёт';
  if (e.type === 'wagon') return e.queue.length ? 'строит' : 'стоит';
  return e.moving ? 'едет' : 'стоит';
}
CR.ordName = ordName; CR.engState = engState;
// Where an order leads (for plan lines): a point in tiles or null.
CR.orderPoint = function (b, reg, o) {
  if (!o) return null;
  if (o.kind === 'move' || o.kind === 'retreat') return { x: o.x, y: o.y };
  if (o.kind === 'assault' && o.cells && o.cells.length) { const c = o.cells[0], f = b.outerFoot(c); const cc = f >= 0 ? f : c; return { x: cc % b.W + 0.5, y: Math.floor(cc / b.W) + 0.5 }; }
  if (o.kind === 'storm') { if (o.node != null) return { x: o.node % b.W + 0.5, y: Math.floor(o.node / b.W) + 0.5 }; return { x: b.hall.x, y: b.hall.y }; }
  if (o.kind === 'hitGate') return { x: b.gate.x + 1, y: b.gate.y };
  if (o.kind === 'attack' && o.target && !o.target.dead) return { x: o.target.cx ?? o.target.x, y: o.target.cy ?? o.target.y };
  return null;
};
CR.defaultStages = function (b) {
  const bal = b.structs.find(s => s.ballista);
  const breach = b.structs.some(s => !s.alive && (s.kind === 'wall' || s.kind === 'tower')) || !b.gate.alive || b.engines.some(e => e.type === 'tower' && e.state === 'docked' && !e.dead) || b.engines.some(e => e.type === 'ladder' && e.state === 'up' && !e.dead);
  const inside = b.units.filter(u => !u.dead && u.side === 0 && (u.layer === 1 || b.insideFort(u.x, u.y))).length;
  const st = [
    { t: 'Подготовка', s: 'машины на позициях', done: b.catShots > 0 || b.tick > 900 },
    { t: 'Обстрел', s: bal && bal.alive ? 'баллиста бьёт по машинам' : 'баллиста снесена', done: bal && !bal.alive },
    { t: 'Пролом', s: !b.gate.alive ? 'ворота выбиты' : breach ? 'путь открыт' : 'ворота, стена, лестницы или башня', done: breach },
    { t: 'Штурм', s: inside ? `внутри ${inside}` : 'войти в крепость', done: inside >= 15 },
    { t: 'Зал вождя', s: b.hallHold ? `удержание ${Math.round(b.hallHold / 50 * 100)} %` : 'удержать 5 с', done: !!b.over && b.over.win }
  ];
  const first = st.findIndex(s => !s.done); if (first >= 0) st[first].now = true;
  return st;
};
CR.Game = Game;

// ------------------------------------------------------------ scripted run for screenshots and smoke checks (?auto=N)
CR.autoplayRun = function (g, script, n0, after) {
  const b = g.b, q = new URLSearchParams(location.search);
  const n = +(q.get('auto')) || n0 || 600;
  for (let i = 0; i < n && !b.over; i++) {
    if (script[b.tick]) script[b.tick](b, g);
    b.step();
    if (i < n - 40) { b.fx.length = 0; }
    g.pumpMsgs();
  }
  if (after) after(b, g);
  g.refreshPanels(true);
};
// ------------------------------------------------------------ smoke test through the real input paths (?smoke)
CR.smoke = function (g) {
  const b = g.b, r = g.r, log = [], el = document.getElementById('errlog');
  let steps = 0;
  const S = (x, y, z) => r.w2s(x, y, z || 0);
  const run = (name, fn) => { steps++; try { fn(); } catch (e) { log.push(name + ': ' + e.message + ' ' + (e.stack || '').split('\n')[1]); } };
  const key = (code, extra) => g.onKey(Object.assign({ code, preventDefault() {}, shiftKey: false, ctrlKey: false, metaKey: false, altKey: false, target: document.body }, extra || {}));
  const own = b.regs.filter(x => x.side === 0 && !x.dead);
  const foe = b.units.find(u => !u.dead && u.side === 1 && u.layer === 0) || b.units.find(u => !u.dead && u.side === 1);
  const wall = b.structs.find(s => s.kind === 'wall' && s.alive);
  r.centerOn(40, 32); r.zoom = 2; r.fitBuffer();
  run('render', () => r.render(0.5, 16));
  if (own.length) {
    const p = S(own[0].cx, own[0].cy);
    run('leftClick reg', () => g.leftClick(p.x, p.y - 8, false));
    run('select all', () => g.select(own));
    const gp = S(44, 40);
    run('rightClick ground', () => g.rightClick(gp.x, gp.y, false, false));
    run('rightClick ground queue', () => g.rightClick(gp.x + 30, gp.y + 10, true, false));
    if (wall) { const wp = S(wall.x, wall.y, 16); run('rightClick wall', () => g.rightClick(wp.x, wp.y, false, false)); }
    const gt = S(b.gate.x, b.gate.y, 10); run('rightClick gate', () => g.rightClick(gt.x, gt.y, false, false));
    if (foe) { const fp = S(foe.x, foe.y, foe.z); run('rightClick foe', () => g.rightClick(fp.x, fp.y - 6, false, false)); }
    const inside = S(24, 26); run('rightClick inside', () => g.rightClick(inside.x, inside.y, false, false));
    run('drag order', () => { g.select(own.slice(0, 3)); g.dragOrder({ x0: gp.x - 120, y0: gp.y, x1: gp.x + 120, y1: gp.y + 20 }, false); });
    run('box select', () => g.boxSelect({ x0: 0, y0: 0, x1: r.cssW, y1: r.cssH }, false));
    run('ring', () => { g.select(own.slice(0, 2)); g.openRing(gp.x, gp.y); for (const it of g.ringItems()) g.runRing(it); g.closeRing(); });
    for (const f of CR.FORMS) run('formation ' + f[0], () => g.setFormation(own.slice(0, 2), f[0]));
    const eng = b.engines.find(e => e.side === 0 && !e.dead && e.D.crew);
    if (eng) { const ep = S(eng.x, eng.y); run('crew engine', () => { g.select([own[0]]); g.rightClick(ep.x, ep.y - 10, false, false); }); }
  }
  const keys = ['KeyH', 'KeyX', 'KeyF', 'KeyQ', 'KeyT', 'KeyG', 'KeyC', 'KeyE', 'KeyO', 'KeyV', 'KeyV', 'KeyV', 'KeyZ', 'KeyB', 'KeyR', 'Escape', 'Digit1', 'Digit2', 'Digit3', 'Digit4', 'Digit5', 'Digit0', 'KeyW', 'Space', 'Space', 'BracketLeft', 'BracketRight', 'Equal', 'Minus', 'Tab', 'Home', 'KeyM'];
  for (const k of keys) run('key ' + k, () => { if (own.length) g.select(own.slice(0, 2)); key(k); g.keys.delete(k); });
  run('key ctrl+A', () => key('KeyA', { ctrlKey: true }));
  if (g.ringOpen) g.closeRing();
  for (const e of b.engines.filter(x => x.side === 0 && !x.dead)) {
    run('engine ' + e.type, () => {
      g.select([e]);
      g.refreshPanels(true);
      const tw = b.structs.find(s => s.kind === 'tower' && s.alive) || wall;
      if (tw) { const tp = S(tw.x, tw.y, tw.h * 8); g.rightClick(tp.x, tp.y, false, false); }
      if (wall) { const wp = S(wall.x, wall.y, 16); g.rightClick(wp.x, wp.y, false, false); }
      const gt = S(b.gate.x, b.gate.y, 10); g.rightClick(gt.x, gt.y, false, false);
      const gp = S(e.x - 2, e.y - 1); g.rightClick(gp.x, gp.y, false, true);
      if (e.type === 'wagon') for (const t of ['ladder', 'mantlet', 'ram', 'catapult', 'tower']) b.queueBuild(e, t, own[0]);
      document.querySelectorAll('#card [data-a]').forEach(bt => bt.click());
    });
  }
  run('fire signals', () => { if (g.f.signals) { g.fireSignal('A'); g.fireSignal('B'); } });
  run('help', () => { g.showHelp(); g.closeModal(); });
  run('steps', () => { for (let i = 0; i < 600 && !b.over; i++) { b.step(); g.pumpMsgs(); if (i % 20 === 0) { g.refreshPanels(true); r.render(0.5, 16); g.drawMinimap(); } } });
  run('end screen', () => { b.over = b.over || { win: true, text: 'проверка' }; g.showEnd(); g.closeModal(); });
  el.style.display = 'block';
  el.textContent = (log.length ? 'SMOKE FAIL\n' + log.join('\n') : 'SMOKE OK') + ` steps=${steps} tick=${b.tick} units=${b.units.length}\n` + el.textContent;
  document.title = (log.length ? 'SMOKE FAIL: ' + log.join(' | ') : 'SMOKE OK') + ` steps=${steps} tick=${b.tick} errlog=${(el.textContent.match(/ERR:/g) || []).length}`;
};
// ------------------------------------------------------------ common army builder
CR.COLORS = ['#3c64b4', '#b84a3a', '#c9a43a', '#3a8a7a', '#8a4ab0', '#4a9a3a', '#c06a2a', '#5a7ab8', '#a83a6a', '#6a8a3a', '#3a6a9a', '#9a6a3a'];
CR.armyAt = function (b, list, ox, oy) {
  const out = [];
  list.forEach((o, i) => {
    const r = b.addReg(Object.assign({ side: 0, fx: -0.7, fy: -0.7, rally: { x: 54, y: 55 }, color: CR.COLORS[i % CR.COLORS.length], num: i + 1 }, o, { x: o.x ?? ox, y: o.y ?? oy }));
    out.push(r);
  });
  return out;
};
})(window);
