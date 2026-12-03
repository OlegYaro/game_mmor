/* Variant D (recommended hybrid): the settlement musters for war (barracks, siege workshop, supply train),
 * the army is led by regiments with drag formations, active pause, signals and a siege stage bar;
 * engines are first-class with a readiness checklist; the chief is a banner with two calls, not a duelist. ≈230 fighters. */
(function () {
'use strict';
const CR = window.CR, kc = CR.kc, hyp = CR.hyp;
let hero = null;
const ROSTER = [
  { id: 's1', type: 'sword', count: 24, name: '1-й полк мечников', ladders: 2, x: 45, y: 39, src: 'Казарма III', on: true },
  { id: 's2', type: 'sword', count: 24, name: '2-й полк мечников', ladders: 2, x: 41.5, y: 42.5, src: 'Казарма III', on: true },
  { id: 's3', type: 'sword', count: 24, name: '3-й полк мечников', ladders: 2, x: 48.5, y: 35.5, src: 'Казарма II', on: true },
  { id: 'm1', type: 'sword', count: 24, name: 'Ополчение лесорубов', ladders: 1, x: 38.5, y: 46, src: 'Ополчение: −24 работника', on: true, morale: 55 },
  { id: 'p1', type: 'spear', count: 24, name: 'Копейщики Ярра', x: 47.5, y: 42.5, src: 'Казарма II', on: true },
  { id: 'p2', type: 'spear', count: 24, name: 'Копейщики Гаррика', x: 44, y: 46, src: 'Казарма II', on: true },
  { id: 'a1', type: 'archer', count: 24, name: 'Лучники Уистана', x: 50.5, y: 46.5, src: 'Стрельбище', on: true },
  { id: 'a2', type: 'archer', count: 24, name: 'Лучники Ровена', x: 46.5, y: 50, src: 'Стрельбище', on: true },
  { id: 'a3', type: 'archer', count: 24, name: 'Лучники Делии', x: 53.5, y: 43, src: 'Ополчение охотников', on: true }
];
const SHOP = [
  { id: 'catapult', n: 2, max: 3, pos: [[46.5, 33.5], [41, 40], [44, 37]], name: ['Катапульта «Гром»', 'Катапульта «Молот»', 'Катапульта «Буря»'], cost: '40 досок, 4 слитка, 20 камня', days: 2 },
  { id: 'ram', n: 1, max: 2, pos: [[49.5, 30], [50.5, 32]], name: ['Таран', 'Таран 2'], cost: '40 дерева, 10 досок', days: 1 },
  { id: 'tower', n: 1, max: 1, pos: [[37.5, 47.5]], name: ['Осадная башня'], cost: '90 досок, 6 слитков', days: 3 },
  { id: 'mantlet', n: 3, max: 4, pos: [[45, 37.5], [42, 40.5], [39, 43.5], [47.5, 34]], name: ['Мантелет 1', 'Мантелет 2', 'Мантелет 3', 'Мантелет 4'], cost: '20 досок', days: 1 }
];
const TRAIN = [{ t: 'Малый', stones: 20, wood: 60, food: 2 }, { t: 'Средний', stones: 40, wood: 120, food: 3 }, { t: 'Большой', stones: 70, wood: 180, food: 5 }];
let trainI = 1;
function setup() {
  return CR.makeSiege({ seed: 41, stones: 40, wood: 120, defenders: { archersE: 14, archersS: 14, archersN: 6, wallE: 14, wallS: 14, gate: 22, reserve: 24, guard: 10, wolves: 14 } });
}
function muster(g) {
  const b = g.b;
  const pick = ROSTER.filter(r => r.on);
  if (!pick.length) pick.push(ROSTER[0]);
  const regs = CR.armyAt(b, pick.map(r => ({ type: r.type, count: r.count, name: r.name, ladders: r.ladders || 0, x: r.x, y: r.y, width: 8, morale: r.morale })));
  for (const s of SHOP) for (let i = 0; i < s.n; i++) b.addEngine(s.id, 0, s.pos[i][0], s.pos[i][1], { crew: CR.ENGINES[s.id].crew, name: s.name[i] });
  const tr = TRAIN[trainI];
  const w = b.addEngine('wagon', 0, 52, 49, { name: 'Обоз' }); w.stones = tr.stones; w.wood = tr.wood;
  hero = b.addUnit('hero', 0, 49, 44.5, null);
  hero.ctrl = { vx: 0, vy: 0 }; hero.fx = -0.7; hero.fy = -0.7;
  hero.cry = 0; hero.fwd = 0;
  g.refreshPanels(true);
  g.toast(`Войско выступило: ${regs.reduce((a, r) => a + r.count, 0)} бойцов, ${b.engines.filter(e => e.side === 0).length - 1} машин, обоз «${tr.t}»`, 'good');
}
function musterHtml() {
  const total = () => ROSTER.filter(r => r.on).reduce((a, r) => a + r.count, 0);
  return `<h2>D · Полководец: сборы войска</h2>
  <p class="lead">Поселение переключается на войну: казармы и ополчение дают полки, мастерская осадных машин — машины, склад — обоз. Всё, что уходит в поход, городу недоступно до возвращения.</p>
  <div class="muster">
    <div class="mcol"><h4>КАЗАРМЫ И ОПОЛЧЕНИЕ</h4>${ROSTER.map(r => `<label class="mline"><input type="checkbox" id="mu-${r.id}" ${r.on ? 'checked' : ''} data-n="${r.count}">${CR.iconImg(r.type === 'archer' ? 'volley' : r.type === 'spear' ? 'wedge' : 'attack', 1.5)} ${r.name}<b>${r.count}</b></label><div class="msub">${r.src}${r.ladders ? ` · лестниц ${r.ladders}` : ''}</div>`).join('')}
      <div class="mline mtot">В походе<b id="mu-total">${total()}</b></div><div class="msub">Потолок похода по эпохе (предложение): деревня 60, город 120, крепость 240.</div></div>
    <div class="mcol"><h4>МАСТЕРСКАЯ ОСАДНЫХ МАШИН</h4>${SHOP.map(s => `<div class="mline">${CR.iconImg(s.id, 2)} ${CR.ENGINES[s.id].name}<span class="mctl"><button data-s="${s.id}" data-d="-1">−</button><b id="sh-${s.id}">${s.n}</b><button data-s="${s.id}" data-d="1">+</button></span></div><div class="msub">${s.cost} · ${s.days} дн. работы · расчёт ${CR.ENGINES[s.id].crew}</div>`).join('')}
      <div class="msub" style="margin-top:8px">В бою обоз ещё строит лестницы, мантелеты и машины из своего дерева.</div></div>
    <div class="mcol"><h4>ОБОЗ И ГОРОД</h4>${TRAIN.map((t, i) => `<label class="mline"><input type="radio" name="tr" value="${i}" ${i === trainI ? 'checked' : ''}>${CR.iconImg('wagon', 2)} ${t.t}<b>${t.stones} камня</b></label><div class="msub">дерево ${t.wood} · хлеб на ${t.food} дн. · камни катапультам</div>`).join('')}
      <div class="msub" style="margin-top:10px">Дома остаются: 34 жителя из 58, работа мастерских −40 %, стража стен 12. Пока войско в походе, набег на город опаснее.</div>
      <div class="goal" style="margin-top:12px">${CR.iconImg('flag', 2)}<div><b>Цель:</b> взять орочью крепость: 150 орков, баллиста, котёл, вылазка волков.</div></div></div>
  </div>`;
}
function selHero(g) { return g.sel.has(hero) && hero && !hero.dead; }
function cry(g) {
  const b = g.b;
  if (b.tick < hero.cry) { g.toast(`Клич: ещё ${Math.ceil((hero.cry - b.tick) / 10)} с`, 'bad'); return; }
  let n = 0;
  for (const r of b.regs) if (r.side === 0 && !r.dead && hyp(r.cx, r.cy, hero.x, hero.y) < 10) {
    r.morale = Math.min(100, r.morale + 30); n++;
    if (r.state === 'rout') { r.state = 'ok'; b.applyOrder(r, { kind: 'hold' }); }
  }
  hero.cry = b.tick + 350;
  g.r.float(hero.x, hero.y, 34, 'КЛИЧ ВОЖДЯ', '#f0d48a', true);
  g.toast(n ? `Клич: ${n} полк(ов) воспряли` : 'Клич: в 10 клетках нет полков — подведите знамя ближе', n ? 'good' : 'bad');
}
function forward(g) {
  const b = g.b;
  if (b.tick < hero.fwd) { g.toast(`«Вперёд!»: ещё ${Math.ceil((hero.fwd - b.tick) / 10)} с`, 'bad'); return; }
  let n = 0;
  for (const r of b.regs) if (r.side === 0 && !r.dead && hyp(r.cx, r.cy, hero.x, hero.y) < 10) { b.addBuff(r.alive, 'haste', 100); b.addBuff(r.alive, 'rally', 100); n++; }
  hero.fwd = b.tick + 450;
  g.r.float(hero.x, hero.y, 34, 'ВПЕРЁД!', '#f0d48a', true);
  g.toast(n ? `«Вперёд!»: ${n} полк(ов) бегом и злее 10 с` : 'Рядом нет полков', n ? 'good' : 'bad');
}
const help = `
  <p>Полк (24 бойца) — единица управления. Строй протяжкой, активная пауза, сигналы для одновременного штурма, полоса этапов осады сверху. Машины — со своим расчётом и карточкой «почему не работает». Вождь — знамя: стоит позади, даёт ауру морали и два клича.</p>
  <table class="keys">
    <tr><td>ЛКМ, рамка, ${kc('1')}…${kc('9')}, двойной клик</td><td>выбрать полк, несколько, все такого рода</td></tr>
    <tr><td>ПКМ / ПКМ и тянуть</td><td>приказ по месту / развернуть строй по линии (ширина и сторона)</td></tr>
    <tr><td>Удерживать ПКМ, ${kc('R')}</td><td>кольцо приказов</td></tr>
    <tr><td>Shift+ПКМ</td><td>добавить в очередь</td></tr>
    <tr><td>${kc('Пробел')}</td><td>активная пауза: приказы можно отдавать на паузе</td></tr>
    <tr><td>${kc('V')}, ${kc('Y')} ${kc('U')}</td><td>приказы «по сигналу» и подать сигнал А / Б</td></tr>
    <tr><td>${kc('O')}</td><td>карта угроз (куда бьют лучники и баллиста)</td></tr>
    <tr><td>${kc('E')}</td><td>следующая машина; ПКМ машиной — ехать или цель</td></tr>
    <tr><td>Клик по вождю (золотой шлем), ${kc('Z')} ${kc('B')}</td><td>выбрать вождя: ПКМ — куда встать, Z — клич (мораль +30), B — «Вперёд!» (бегом и +2 атаки 10 с)</td></tr>
    <tr><td>${kc('H')} ${kc('Q')} ${kc('T')} ${kc('G')} ${kc('C')} ${kc('X')} ${kc('F')}</td><td>держать, атака, на стену, ворота, в расчёт, отступить, строй</td></tr>
  </table>
  <h3>Машины</h3>
  <ul><li>Катапульта: расчёт 3, 4…16 клеток, круг разброса сужается от пристрелки, камни из обоза в 5 клетках.</li>
  <li>Таран: 4 толкающих, крыша от стрел; котёл над воротами — снимите защитников над воротами.</li>
  <li>Башня: 6 толкающих, мост на целую стену, по мосту трое разом; баллиста бьёт машины на 15 клеток.</li>
  <li>Обоз строит лестницы (4 с), мантелеты, тараны, катапульты, башни прямо в поле.</li></ul>`;
const script = {
  1: (b, g) => {
    const R = n => b.regs.find(r => r.num === n), E = n => b.engines.find(e => e.name === n);
    b.engineOrder(E('Катапульта «Гром»'), { kind: 'target', target: { kind: 'struct', s: b.structAt(b.idx(34, 32)), cell: b.idx(34, 32) } });
    b.engineOrder(E('Катапульта «Молот»'), { kind: 'target', target: { kind: 'struct', s: b.structAt(b.idx(34, 27)), cell: b.idx(34, 27) } });
    b.order(R(7), { kind: 'move', x: 42.5, y: 35, fx: -0.7, fy: -0.7, width: 12, formation: 'loose' });
    b.order(R(5), { kind: 'move', x: 46, y: 31, fx: -0.3, fy: -1, width: 12 });
    b.order(R(1), { kind: 'assault', cells: [b.idx(34, 28)], signal: 'A' });
    b.order(R(2), { kind: 'assault', cells: [b.idx(30, 32)], signal: 'A' });
  },
  200: (b) => { b.engineOrder(b.engines.find(e => e.type === 'ram'), { kind: 'target', target: { kind: 'struct', s: b.gate } }); b.engineOrder(b.engines.find(e => e.type === 'tower'), { kind: 'target', target: { kind: 'struct', s: b.structAt(b.idx(27, 32)), cell: b.idx(27, 32) } }); }
};
new CR.Game({
  title: 'D · Полководец', sub: 'рекомендуемый гибрид: сборы, полки, пауза, сигналы, ≈230 бойцов',
  setup, help, intro: musterHtml, startLabel: 'Выступить', camera: { x: 41, y: 38 }, zoom: 2,
  features: { ring: true, drag: true, signals: true, danger: true, stages: true },
  onStart(g) { muster(g); },
  selectableUnit: (u) => u === hero,
  planHook(g, p) {
    if (!selHero(g)) return null;
    const s = g.b.snap(hero.layer, p.x, p.y, 3);
    if (!s) return { ok: false, text: 'Сюда вождю не пройти', run: () => {} };
    return { ok: true, text: 'ПКМ: вождь встаёт здесь (аура 8 клеток: мораль растёт, потери бьют слабее)', run: () => { hero.moveTo = { x: s.x, y: s.y }; g.flash(s.x, s.y, '#f0d48a'); } };
  },
  onKey(g, e) {
    if (!hero) return false;
    if (e.code === 'KeyZ') { cry(g); return true; }
    if (e.code === 'KeyB') { forward(g); return true; }
    if (e.code === 'Digit0') { g.select([hero]); g.r.centerOn(hero.x, hero.y); return true; }
    return false;
  },
  onTick(g) {
    if (!hero || hero.dead) return;
    const m = hero.moveTo;
    if (m) {
      const d = hyp(hero.x, hero.y, m.x, m.y);
      if (d < 0.2) { hero.moveTo = null; hero.ctrl.vx = hero.ctrl.vy = 0; }
      else { hero.ctrl.vx = (m.x - hero.x) / d; hero.ctrl.vy = (m.y - hero.y) / d; }
    } else { hero.ctrl.vx = hero.ctrl.vy = 0; }
  },
  renderSel(g, el, force) {
    if (!selHero(g) || g.selRegs().length) return false;
    const b = g.b, key = 'hero' + hero.hp + Math.max(0, hero.cry - b.tick) + Math.max(0, hero.fwd - b.tick);
    if (!force && el.dataset.k === key) return true;
    el.dataset.k = key;
    el.classList.remove('hidden');
    const cd = (t, c) => { const l = Math.max(0, t - b.tick); return l ? `<i class="cd" style="transform:scaleX(${1 - l / c})"></i>` : ''; };
    el.innerHTML = `<div class="sp-l"><div class="sp-t">Вождь Алден <span>знамя войска</span></div><div class="sp-s">Не рубится в первых рядах: стоит за полками. Аура 8 клеток — мораль растёт, потери бьют по ней на 40 % слабее.</div></div>
      <div class="sp-m"><div class="sp-bar"><label>Здоровье</label><div class="bar"><i class="hp" style="width:${Math.round(100 * hero.hp / hero.maxHp)}%"></i></div><b>${hero.hp}</b></div>
      <div class="sp-bar"><label>Полков рядом</label><b style="width:auto;text-align:left">${b.regs.filter(r => r.side === 0 && !r.dead && hyp(r.cx, r.cy, hero.x, hero.y) < 8).length}</b></div></div>
      <div class="sp-o"><button class="ob ${hero.cry > b.tick ? 'cool' : ''}" data-h="cry">${CR.iconImg('rally', 2)}<span>Клич</span>${kc('Z')}${cd(hero.cry, 350)}</button>
      <button class="ob ${hero.fwd > b.tick ? 'cool' : ''}" data-h="fwd">${CR.iconImg('charge', 2)}<span>Вперёд!</span>${kc('B')}${cd(hero.fwd, 450)}</button></div>`;
    el.querySelectorAll('[data-h]').forEach(bt => bt.onclick = () => (bt.dataset.h === 'cry' ? cry(g) : forward(g)));
    return true;
  },
  groundHook(ctx, r, g) {
    if (!hero || hero.dead) return;
    r.groundRing(ctx, r.lerp(hero, 'x'), r.lerp(hero, 'y'), 8, selHero(g) ? 'rgba(240,212,138,0.6)' : 'rgba(240,212,138,0.25)', true);
    if (hero.moveTo) r.dotLine(ctx, [{ x: hero.x, y: hero.y }, hero.moveTo], '#f0d48a', 4);
  },
  endNote(g) {
    const b = g.b, back = b.aliveCount(0, true);
    return `<p>Домой вернутся ${back} бойцов. Ополчение снова выйдет на работу; погибшие ополченцы — минус работники в городе. Добыча и трофейные машины поедут обозом.</p>`;
  },
  autoplay(g) {
    CR.autoplayRun(g, script, 700, (b, gg) => { gg.select([b.regs.find(r => r.num === 7)]); gg.r.centerOn(40, 33); });
  },
  afterSetup(g) {
    const st = document.createElement('style');
    st.textContent = `.msub{font-size:12px;color:var(--hud-muted);margin:-2px 0 6px 26px}.mtot{margin-top:6px;border-top:1px solid var(--hud-line-strong);font-weight:600}
      .mctl{margin-left:auto;display:flex;align-items:center;gap:6px}.mctl button{width:24px;height:24px;border-radius:3px;border:1px solid rgba(255,255,255,.18);background:rgba(255,255,255,.05);color:#eef1f5;cursor:pointer}
      .mctl b{min-width:16px;text-align:center}.modal.intro .mbox{width:min(1180px,96vw)}`;
    document.head.appendChild(st);
    const m = document.getElementById('modal');
    m.addEventListener('change', e => {
      const t = e.target;
      if (t.name === 'tr') trainI = +t.value;
      if (t.id && t.id.startsWith('mu-')) { const r = ROSTER.find(x => 'mu-' + x.id === t.id); if (r) r.on = t.checked; const tot = document.getElementById('mu-total'); if (tot) tot.textContent = ROSTER.filter(x => x.on).reduce((a, x) => a + x.count, 0); }
    });
    m.addEventListener('click', e => {
      const t = e.target.closest('[data-s]'); if (!t) return;
      const s = SHOP.find(x => x.id === t.dataset.s); s.n = Math.max(0, Math.min(s.max, s.n + +t.dataset.d));
      document.getElementById('sh-' + s.id).textContent = s.n;
    });
  }
});
})();
