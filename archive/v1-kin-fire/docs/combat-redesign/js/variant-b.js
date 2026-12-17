/* Variant B: the chief and his retinue. The player steers the hero (WASD + mouse), uses abilities,
 * and gives the banners short high-level orders. About 90 fighters in 5 banners. */
(function () {
'use strict';
const CR = window.CR, kc = CR.kc, hyp = CR.hyp;
let hero = null, follow = true;
const AB = [
  { id: 'cry', key: '1', t: 'Клич', ic: 'rally', cd: 300, tip: 'Свои в 8 клетках: +25 морали, бегущие собираются, +2 к атаке на 10 с' },
  { id: 'charge', key: '2', t: 'Натиск', ic: 'charge', cd: 150, tip: 'Рывок к курсору: сбивает и ранит всех на пути, их полк теряет мораль' },
  { id: 'volley', key: '3', t: 'Залп', ic: 'volley', cd: 200, tip: 'Все стрелки в 13 клетках от курсора дают залп по кругу у курсора' },
  { id: 'shield', key: '4', t: 'Стена щитов', ic: 'shield', cd: 250, tip: 'Дружины в 8 клетках: 60 % стрел в щит 12 с, но шаг медленнее' }
];
const ready = {};
function setup() {
  const b = CR.makeSiege({ seed: 23, defenders: { archersE: 10, archersS: 10, wallE: 10, wallS: 10, gate: 14, reserve: 14, guard: 8, wolves: 8 } });
  CR.armyAt(b, [
    { type: 'sword', count: 18, name: 'Дружина Эдрика', ladders: 2, x: 45, y: 41, width: 6 },
    { type: 'sword', count: 18, name: 'Дружина Гаррика', ladders: 2, x: 42, y: 44, width: 6 },
    { type: 'spear', count: 18, name: 'Копья Тобина', x: 48, y: 38.5, width: 6 },
    { type: 'archer', count: 20, name: 'Стрелки Уистана', x: 46.5, y: 45.5, width: 10 },
    { type: 'archer', count: 16, name: 'Стрелки Делии', x: 50, y: 42, width: 8 }
  ]);
  hero = b.addUnit('hero', 0, 47, 43.5, null);
  hero.ctrl = { vx: 0, vy: 0, dash: 0 }; hero.fx = -0.7; hero.fy = -0.7;
  b.addEngine('ram', 0, 49, 36, { crew: 4, name: 'Таран' });
  b.addEngine('catapult', 0, 46, 34, { crew: 3, name: 'Катапульта' });
  b.addEngine('mantlet', 0, 44.5, 38.5, { crew: 1, name: 'Мантелет' });
  b.addEngine('wagon', 0, 51, 47, { name: 'Обоз' });
  for (const a of AB) ready[a.id] = 0;
  return b;
}
function targets(g) { const s = g.selRegs(); return s.length ? s : g.b.regs.filter(r => r.side === 0 && !r.dead); }
function melee(g) { return targets(g).filter(r => !CR.UNITS[r.type].ranged); }
function useAbility(g, id) {
  const b = g.b, a = AB.find(x => x.id === id);
  if (hero.dead) return;
  if (b.tick < ready[id]) { g.toast(`${a.t}: ещё ${Math.ceil((ready[id] - b.tick) / 10)} с`, 'bad'); return; }
  const m = g.mouseTile();
  if (id === 'cry') {
    let n = 0;
    for (const r of b.regs) if (r.side === 0 && !r.dead && hyp(r.cx, r.cy, hero.x, hero.y) < 8) {
      r.morale = Math.min(100, r.morale + 25); n++;
      if (r.state === 'rout') { r.state = 'ok'; b.applyOrder(r, { kind: 'hold' }); }
      b.addBuff(r.alive, 'rally', 100);
    }
    g.r.float(hero.x, hero.y, 30, 'ЗА МНОЙ, БРАТЬЯ!', '#f0d48a', true);
    g.r.burst(hero.x, hero.y, 10, 24, { c: '#f0d48a', kind: 'spark', sp: 0.12, g: 0.02, max: 30 });
    if (!n) g.toast('Клич: рядом (8 клеток) нет дружин', 'bad');
  } else if (id === 'charge') {
    let dx = m.x - hero.x, dy = m.y - hero.y; const l = Math.hypot(dx, dy) || 1;
    hero.ctrl.dash = 7; hero.ctrl.dx = dx / l; hero.ctrl.dy = dy / l; hero.dashHit = new Set();
    g.r.burst(hero.x, hero.y, 0, 10, { c: '#a99577', kind: 'dust', sp: 0.06, g: -0.02, max: 30, s: 2 });
  } else if (id === 'volley') {
    const sh = b.units.filter(u => !u.dead && u.side === 0 && u.T.ranged && !u.crewOf && hyp(u.x, u.y, m.x, m.y) <= 13 && !(u.reg && u.reg.state === 'rout'));
    if (!sh.length) {
      let best = 1e9; for (const u of b.units) if (!u.dead && u.side === 0 && u.T.ranged) best = Math.min(best, hyp(u.x, u.y, m.x, m.y));
      g.toast(`Залп не выйдет: стрелки далеко (ближайший в ${best < 1e8 ? best.toFixed(0) : '—'} кл., нужно 13). Подведите их (Q или E)`, 'bad'); return;
    }
    b.volley(0, m.x, m.y, 2.2, sh, [6, 10]);
    g.toast(`Залп! ${sh.length} стрел`, 'good');
  } else if (id === 'shield') {
    let n = 0;
    for (const r of b.regs) if (r.side === 0 && !r.dead && hyp(r.cx, r.cy, hero.x, hero.y) < 8) { b.addBuff(r.alive, 'shield', 120); n++; }
    b.addBuff([hero], 'shield', 120);
    g.r.float(hero.x, hero.y, 30, 'ЩИТЫ!', '#cfd5df', true);
    if (!n) g.toast('Стена щитов: рядом нет дружин, щит поднял только вождь', 'info');
  }
  ready[id] = b.tick + a.cd;
}
function heroTick(g) {
  const b = g.b, k = g.keys;
  if (hero.dead) {
    if (!hero.downNoted) { hero.downNoted = true; g.toast('Вождь ранен и унесён с поля: аура и умения потеряны, дружины дрогнули', 'bad'); }
    return;
  }
  let vx = 0, vy = 0;
  if (k.has('KeyW')) { vx -= 1; vy -= 1; } if (k.has('KeyS')) { vx += 1; vy += 1; }
  if (k.has('KeyA')) { vx -= 1; vy += 1; } if (k.has('KeyD')) { vx += 1; vy -= 1; }
  const c = hero.ctrl;
  if (c.dash > 0) {
    c.vx = c.dx; c.vy = c.dy;
    b.near(hero.x, hero.y, 1.2, u => {
      if (u.dead || u.side === 0 || hero.dashHit.has(u) || b.tlayer(u) !== hero.layer) return;
      hero.dashHit.add(u);
      b.hurt(u, b.rint(18, 26), hero, 'melee');
      if (u.reg) u.reg.morale -= 3;
      const px = -c.dy * 0.6, py = c.dx * 0.6, sgn = ((u.x - hero.x) * px + (u.y - hero.y) * py) >= 0 ? 1 : -1;
      if (b.canStand(u.layer, u.x + px * sgn, u.y + py * sgn)) { u.x += px * sgn; u.y += py * sgn; }
    });
    hero.atkTick = b.tick;
  } else { c.vx = vx; c.vy = vy; }
}
function strike(g) {
  const b = g.b;
  if (hero.dead || hero.cd > 0 || hero.trans) return;
  const m = g.mouseTile();
  let dx = m.x - hero.x, dy = m.y - hero.y; const l = Math.hypot(dx, dy) || 1; dx /= l; dy /= l;
  hero.fx = dx; hero.fy = dy; hero.cd = 8; hero.atkTick = b.tick; hero.face = (dx - dy) >= 0 ? 1 : -1;
  let n = 0;
  for (const u of b.units) {
    if (u.dead || u.side === 0 || n >= 3) continue;
    const vx = u.x - hero.x, vy = u.y - hero.y, d = Math.hypot(vx, vy);
    if (d > 1.9 || (b.tlayer(u) !== hero.layer && !(u.trans && d < 1.4))) continue;
    if ((vx * dx + vy * dy) / (d || 1) < 0.3) continue;
    b.hurt(u, b.rint(15, 23), hero, 'melee'); n++;
  }
}
function climb(g) {
  const b = g.b, N = b.N, here = b.nodeOf(hero);
  const cx = Math.floor(hero.x), cy = Math.floor(hero.y);
  for (let dy = -1; dy <= 1; dy++) for (let dx = -1; dx <= 1; dx++) {
    const n = here + dy * b.W + dx; const ls = b.linkMap.get(n);
    if (!ls) continue;
    for (const e of ls) {
      const L = e.L; if (L.ref && (L.ref.dead || (L.kind === 'ladder' && L.ref.state !== 'up'))) continue;
      hero.x = (n % N) % b.W + 0.5; hero.y = Math.floor((n % N) / b.W) + 0.5;
      b.startTrans(hero, L, e.to);
      if (hero.trans) { g.toast(L.kind === 'ladder' ? 'Вождь лезет по лестнице' : L.kind === 'bridge' ? 'Вождь идёт по мосту башни' : 'Вождь меняет ярус', 'info'); return; }
    }
  }
  g.toast('Рядом нет лестницы, моста, ступеней или пролома (F — у подножия)', 'bad');
  void cx; void cy;
}
function order(g, kind) {
  const b = g.b, m = g.mouseTile();
  if (kind === 'follow') {
    targets(g).forEach((r, i) => b.order(r, { kind: 'follow', unit: hero, rank: i }));
    g.toast('За мной! Дружины идут следом', 'info');
  } else if (kind === 'hold') {
    const regs = targets(g);
    let fx = m.x - hero.x, fy = m.y - hero.y; const l = Math.hypot(fx, fy) || 1;
    g.groupMove(regs, m.x, m.y, false);
    void fx; void fy; void l;
    g.toast('Встать здесь', 'info');
  } else if (kind === 'attack') {
    let best = null, bd = 1e9;
    for (const r of b.regs) if (!r.dead && r.side === 1 && r.state !== 'rout' && r.count) { const d = hyp(r.cx, r.cy, m.x, m.y) + (r.alive[0] && r.alive[0].layer ? 5 : 0); if (d < bd) { bd = d; best = r; } }
    if (best) { for (const r of melee(g)) b.order(r, { kind: 'attack', target: best }); g.toast(`В атаку на «${best.name}»`, 'info'); }
  } else if (kind === 'wall') {
    const c = g.nearestWall(m.x, m.y);
    const regs = melee(g).filter(r => r.ladders > 0 || g.reachable(r, b.N + c));
    if (!regs.length) { g.toast('Штурм: у дружин нет лестниц (обоз строит их за 4 с)', 'bad'); return; }
    for (const r of regs.slice(0, 2)) b.order(r, { kind: 'assault', cells: [c] });
    g.toast('На стену! Лестницы несут ' + regs.slice(0, 2).map(r => r.name).join(' и '), 'info');
  } else if (kind === 'gate') {
    for (const r of melee(g)) b.order(r, { kind: b.gate.alive ? 'hitGate' : 'storm' });
    g.toast(b.gate.alive ? 'Рубить ворота (медленно, таран быстрее)' : 'В пролом ворот!', 'info');
  } else if (kind === 'ram') {
    const e = b.engines.find(x => x.type === 'ram' && !x.dead);
    if (!e) { g.toast('Тарана нет', 'bad'); return; }
    b.engineOrder(e, { kind: 'target', target: { kind: 'struct', s: b.gate } });
    const why = b.diagnose(e).find(w => !w.ok);
    g.toast('Таран — к воротам!' + (why && why.text.startsWith('Расчёт') ? ' Но: ' + why.text : ''), why && why.text.startsWith('Расчёт') ? 'bad' : 'info');
  } else if (kind === 'cat') {
    const e = b.engines.find(x => x.type === 'catapult' && !x.dead);
    if (!e) { g.toast('Катапульты нет', 'bad'); return; }
    const p = g.pick(g.mouse.x, g.mouse.y);
    const tgt = p.struct && p.struct.alive ? { kind: 'struct', s: p.struct, cell: p.cell } : p.unit && p.unit.side === 1 ? { kind: 'unit', u: p.unit } : { kind: 'point', x: m.x, y: m.y };
    b.engineOrder(e, { kind: 'target', target: tgt });
    const pos = b.enginePos(tgt), d = hyp(e.x, e.y, pos.x, pos.y);
    g.toast(d > e.D.max ? `Катапульта: цель в ${d.toFixed(0)} кл., бьёт до ${e.D.max}. Подкатите ближе` : d < e.D.min ? 'Слишком близко для катапульты' : 'Катапульта: цель по метке', d > e.D.max || d < e.D.min ? 'bad' : 'good');
  }
}
const help = `
  <p>Вы — вождь на поле. Вы сами ходите и рубите, а дружины слушают короткие команды и держатся вашей ауры (8 клеток: мораль растёт, потери бьют по ней слабее).</p>
  <table class="keys">
    <tr><td>${kc('W')}${kc('A')}${kc('S')}${kc('D')}</td><td>идти вождём (камера следует, ${kc('Tab')} — свободная камера, стрелки двигают её)</td></tr>
    <tr><td>ЛКМ по земле или врагу</td><td>удар мечом в сторону курсора (до трёх врагов в дуге)</td></tr>
    <tr><td>${kc('1')} ${kc('2')} ${kc('3')} ${kc('4')}</td><td>Клич, Натиск (рывок к курсору), Залп стрелков по курсору, Стена щитов</td></tr>
    <tr><td>${kc('Q')}</td><td>«За мной!» — дружины идут колонной за вождём</td></tr>
    <tr><td>${kc('E')}</td><td>«Встать здесь» — строй у курсора</td></tr>
    <tr><td>${kc('R')}</td><td>«В атаку!» — пешие дружины на ближайший к курсору отряд врага</td></tr>
    <tr><td>${kc('T')} ${kc('G')}</td><td>штурм стены у курсора по лестницам / рубить ворота (или в пролом)</td></tr>
    <tr><td>${kc('V')} ${kc('C')}</td><td>«Таран — к воротам!» / катапульта бьёт по метке под курсором</td></tr>
    <tr><td>${kc('F')}</td><td>вождь лезет по лестнице, мосту, ступеням (стоя у подножия)</td></tr>
    <tr><td>ЛКМ по своему бойцу, рамка, ${kc('F1')}…${kc('F5')} нет — клик по знамени слева</td><td>выбрать дружину; команды Q/E/R/T/G тогда только ей, ПКМ — приказ по месту</td></tr>
  </table>
  <p>Если вождь падёт, его уносят с поля: все дружины теряют 25 морали, умения и аура пропадают, бой продолжается без него.</p>`;
const intro = `<h2>B · Вождь и дружина</h2>
  <p class="lead">Активный герой в центре боя: вы ведёте вождя сами (WASD), рубите, кричите клич и даёте пяти дружинам короткие команды. Ближе к Mount &amp; Blade и Kingdom Come: меньше микроконтроля, больше личного участия.</p>
  <div class="goal">${CR.iconImg('hero', 2)}<div><b>Цель:</b> взять крепость (удержать зал вождя или разбить гарнизон). Вождя берегите: павшего уносят, и дружины теряют дух. У врага ≈ 85 орков, котёл над воротами, баллиста и волчья вылазка.</div></div>
  <ul><li>${kc('Q')} — дружины за вами. Подойдите к стене и нажмите ${kc('T')}: дружины понесут лестницы.</li>
  <li>${kc('V')} — таран к воротам. ${kc('3')} — залп стрелков по защитникам над воротами (котёл замолчит).</li>
  <li>${kc('1')} — клич, если дружина дрогнула.</li></ul>`;
function abilBar(g, el) {
  const b = g.b;
  const hp = Math.max(0, hero.hp) / hero.maxHp;
  const key = AB.map(a => Math.max(0, Math.ceil((ready[a.id] - b.tick) / 10))).join(',') + Math.round(hp * 50) + follow + (hero.trans ? 1 : 0);
  if (el.dataset.k === key) return;
  el.dataset.k = key;
  const cmds = [['follow', 'За мной', 'Q', 'flag'], ['hold', 'Встать', 'E', 'hold'], ['attack', 'В атаку', 'R', 'attack'], ['wall', 'На стену', 'T', 'wall'], ['gate', 'Ворота', 'G', 'gate'], ['ram', 'Таран!', 'V', 'ram'], ['cat', 'Катапульта', 'C', 'catapult']];
  el.innerHTML = `<div class="hero-p">${CR.iconImg('hero', 3)}<div><b>Вождь Алден</b><div class="bar" style="width:120px"><i class="hp" style="width:${Math.round(hp * 100)}%"></i></div><span>${Math.max(0, hero.hp)}/${hero.maxHp} · аура 8 кл.${hero.trans ? ' · лезет' : ''}</span></div></div>
    <div class="ab-sep"></div>
    ${AB.map(a => { const left = Math.max(0, ready[a.id] - b.tick); return `<button class="ob ${left ? 'cool' : ''}" data-a="${a.id}" title="${a.tip}">${CR.iconImg(a.ic, 2)}<span>${a.t}</span>${kc(a.key)}${left ? `<i class="cd" style="transform:scaleX(${1 - left / a.cd})"></i><em class="cdt">${Math.ceil(left / 10)}</em>` : ''}</button>`; }).join('')}
    <div class="ab-sep"></div>
    ${cmds.map(c => `<button class="ob" data-c="${c[0]}" title="${c[1]}">${CR.iconImg(c[3], 2)}<span>${c[1]}</span>${kc(c[2])}</button>`).join('')}`;
  el.querySelectorAll('[data-a]').forEach(bt => bt.onclick = () => useAbility(g, bt.dataset.a));
  el.querySelectorAll('[data-c]').forEach(bt => bt.onclick = () => order(g, bt.dataset.c));
}
const script = {
  1: (b, g) => { targets(g).forEach((r, i) => b.order(r, { kind: 'follow', unit: hero, rank: i })); hero.ctrl.vx = -1; hero.ctrl.vy = -0.6; },
  35: (b) => { hero.ctrl.vx = 0; hero.ctrl.vy = 0; },
  120: (b) => { b.engineOrder(b.engines.find(e => e.type === 'ram'), { kind: 'target', target: { kind: 'struct', s: b.gate } }); },
  160: (b) => { const sh = b.units.filter(u => !u.dead && u.side === 0 && u.T.ranged); b.volley(0, 34.5, 23, 2.2, sh, [6, 10]); },
  200: (b) => { b.order(b.regs[0], { kind: 'assault', cells: [b.idx(34, 27)] }); }
};
new CR.Game({
  title: 'B · Вождь и дружина', sub: 'активный герой, умения, 90 бойцов в 5 дружинах',
  setup, help, intro, camera: { x: 46, y: 42 }, zoom: 3,
  features: { ring: false, drag: false, wasd: false, digits: false },
  selectableUnit: () => false,
  onKey(g, e) {
    const c = e.code;
    if (/^Digit[1-4]$/.test(c)) { useAbility(g, AB[+c.slice(5) - 1].id); return true; }
    const map = { KeyQ: 'follow', KeyE: 'hold', KeyR: 'attack', KeyT: 'wall', KeyG: 'gate', KeyV: 'ram', KeyC: 'cat' };
    if (map[c]) { order(g, map[c]); return true; }
    if (c === 'KeyF') { climb(g); return true; }
    if (c === 'Tab') { follow = !follow; g.toast(follow ? 'Камера за вождём' : 'Свободная камера: стрелки, средняя кнопка', 'info'); return true; }
    if (c === 'KeyH' || c === 'KeyX') return true;
    return false;
  },
  onLeftClick(g, sx, sy) {
    const p = g.pick(sx, sy);
    if ((p.unit && p.unit.side === 0 && p.unit !== hero) || (p.engine && p.engine.side === 0)) return false;
    strike(g);
    return true;
  },
  onRightClick(g, sx, sy) {
    if (g.selRegs().length || g.selEngines().length) return false;
    const p = g.pick(sx, sy);
    const s = g.b.snap(0, p.x, p.y, 3);
    if (s) { g.groupMove(g.b.regs.filter(r => r.side === 0 && !r.dead), s.x, s.y, false); g.toast('Все дружины — сюда', 'info'); }
    return true;
  },
  onTick(g) { heroTick(g); },
  cameraTick(g, dt) {
    if (!follow || hero.dead) return;
    const r = g.r, m = g.mouse.in ? { x: (g.mouse.x - r.cssW / 2) / r.zoom * 0.18, y: (g.mouse.y - r.cssH / 2) / r.zoom * 0.18 } : { x: 0, y: 0 };
    const tx = r.wx(r.lerp(hero, 'x'), r.lerp(hero, 'y')) + m.x, ty = r.wy(r.lerp(hero, 'x'), r.lerp(hero, 'y'), r.lerp(hero, 'z')) + m.y;
    const k = Math.min(1, dt * 0.006);
    r.cx += (tx - r.cx) * k; r.cy += (ty - r.cy) * k;
  },
  renderSel(g, el) { el.classList.add('hidden'); return true; },
  panels(g) {
    let el = document.getElementById('abil');
    if (!el) { el = document.createElement('div'); el.id = 'abil'; el.className = 'abil'; document.body.appendChild(el); }
    abilBar(g, el);
  },
  hintBase() { return `${kc('WASD')} вождь · ЛКМ удар · ${kc('1')}–${kc('4')} умения · ${kc('Q')} за мной · ${kc('T')} на стену · ${kc('V')} таран · ${kc('F')} лезть`; },
  groundHook(ctx, r, g) {
    if (hero.dead) return;
    const hx = r.lerp(hero, 'x'), hy = r.lerp(hero, 'y');
    r.groundRing(ctx, hx, hy, 8, 'rgba(240,212,138,0.45)', true, hero.layer ? 16 : 0);
    if (g.mouse.in) {
      const m = g.mouseTile();
      r.dotLine(ctx, [{ x: hx, y: hy }, { x: hx + (m.x - hx) * Math.min(1, 1.8 / (hyp(hx, hy, m.x, m.y) || 1)), y: hy + (m.y - hy) * Math.min(1, 1.8 / (hyp(hx, hy, m.x, m.y) || 1)) }], 'rgba(255,240,200,0.9)', 2);
      if (g.b.tick >= ready.volley) r.groundRing(ctx, m.x, m.y, 2.2, 'rgba(143,184,234,0.6)', true);
    }
  },
  ringItems: null,
  autoplay(g) {
    CR.autoplayRun(g, script, 420, (b, gg) => { gg.r.centerOn(hero.x - 2, hero.y - 2); });
  },
  afterSetup(g) {
    const st = document.createElement('style');
    st.textContent = `.hero-p{display:flex;gap:8px;align-items:center;min-width:220px}.hero-p b{font:700 16px var(--f-head);color:var(--gold-l)}.hero-p span{display:block;font-size:12px;color:var(--hud-muted);margin-top:3px}
      .ab-sep{width:1px;background:var(--hud-line-strong);margin:0 4px}.ob .cdt{position:absolute;top:4px;right:6px;font:700 12px var(--f-ui);font-style:normal;color:var(--gold-l)}#hintline{bottom:122px}`;
    document.head.appendChild(st);
  }
});
})();
