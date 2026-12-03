/* Variant C: tactical pause and plan. Fewer fighters (≈70), every order can wait for a signal,
 * the siege is a puzzle with a live calculator: threats overlay, shots to breach, arrival times, auto-pause on events. */
(function () {
'use strict';
const CR = window.CR, kc = CR.kc, hyp = CR.hyp;
function setup() {
  const b = CR.makeSiege({ seed: 31, defenders: { archersE: 8, archersS: 8, archersN: 3, wallE: 8, wallS: 8, gate: 10, reserve: 10, guard: 6, wolves: 6 } });
  CR.armyAt(b, [
    { type: 'sword', count: 12, name: 'Штурм Эдрика', ladders: 2, x: 44, y: 40, width: 6 },
    { type: 'sword', count: 12, name: 'Штурм Гаррика', ladders: 2, x: 41, y: 43, width: 6 },
    { type: 'spear', count: 12, name: 'Охрана машин', x: 47.5, y: 38, width: 6 },
    { type: 'archer', count: 12, name: 'Стрелки Уистана', x: 46.5, y: 44.5, width: 6 },
    { type: 'archer', count: 12, name: 'Стрелки Делии', x: 43, y: 47, width: 6 },
    { type: 'sword', count: 10, name: 'Резерв Силаса', x: 49.5, y: 45, width: 5 }
  ]);
  b.addEngine('catapult', 0, 46.5, 34.5, { crew: 3, name: 'Катапульта 1' });
  b.addEngine('catapult', 0, 42.5, 39, { crew: 3, name: 'Катапульта 2' });
  b.addEngine('ram', 0, 48, 31, { crew: 4, name: 'Таран' });
  b.addEngine('tower', 0, 38.5, 45.5, { crew: 6, name: 'Осадная башня' });
  b.addEngine('mantlet', 0, 45, 38, { crew: 1, name: 'Мантелет 1' });
  b.addEngine('mantlet', 0, 41.5, 42, { crew: 1, name: 'Мантелет 2' });
  b.addEngine('wagon', 0, 51, 46.5, { name: 'Обоз' });
  return b;
}
function etaTo(b, e, x, y) {
  const f = b.field([b.cellOf(x, y)]);
  const d = f[b.cellOf(e.x, e.y)];
  if (d === Infinity) return null;
  const sp = e.D.speed * Math.min(1, e.present / Math.max(1, e.D.crew));
  return sp > 0 ? d / sp / 10 : Infinity;
}
function calc(g) {
  const b = g.b, rows = [];
  const row = (ok, t, s) => rows.push(`<li class="${ok === true ? 'ok' : ok === 'warn' ? 'wa' : 'no'}"><b>${t}</b> ${s}</li>`);
  for (const e of b.engines) {
    if (e.dead || e.side !== 0) continue;
    if (e.type === 'catapult') {
      const p = b.enginePos(e.target);
      if (!p) { row(false, e.name + ':', 'нет цели — ПКМ по стене или башне'); continue; }
      const d = hyp(e.x, e.y, p.x, p.y), r = b.catDispersion(e, p.x, p.y), hit = Math.min(1, 0.5625 / (r * r));
      const inR = d >= e.D.min && d <= e.D.max;
      const hp = p.s ? p.s.hp : 0, shots = p.s ? Math.ceil(hp / 67 / Math.max(0.15, hit)) : 0;
      const t = shots * e.D.cd / 10 + (e.assembled < 1 ? e.D.assemble * (1 - e.assembled) / 10 : 0);
      row(inR && e.present >= 3 && shots <= e.ammo ? true : !inR || e.present < 3 ? false : 'warn', e.name + ':',
        inR ? `${p.s ? (p.s.kind === 'tower' ? 'башня' : p.s.kind === 'gate' ? 'ворота' : 'стена') : 'цель'} в ${d.toFixed(1)} кл., попадание ${Math.round(hit * 100)} %, ${p.s ? `пролом ≈ ${shots} камней (есть ${e.ammo}), ≈ ${Math.round(t)} с` : ''}${e.present < 3 ? ' · нет расчёта' : ''}`
          : `цель вне дальности (${d.toFixed(1)} из ${e.D.min}–${e.D.max})`);
    } else if (e.type === 'ram') {
      if (!e.target) { row(false, 'Таран:', 'нет цели — ПКМ тараном по воротам'); continue; }
      const eta = e.goal ? etaTo(b, e, e.goal.x, e.goal.y) : 0;
      const hits = Math.ceil(b.gate.hp / 52), caul = b.gate.alive && b.cauldronManned();
      row(e.present >= 4 && !caul ? true : e.present < 4 ? false : 'warn', 'Таран:', `${eta == null ? 'нет пути' : eta === Infinity ? 'стоит без расчёта' : eta > 1 ? `до ворот ≈ ${Math.round(eta)} с, ` : 'у ворот, '}ворота ${b.gate.hp} — ≈ ${hits} ударов (${Math.round(hits * 3.4)} с)${caul ? ' · котёл не подавлен!' : ''}`);
    } else if (e.type === 'tower') {
      const bal = b.structs.find(s => s.ballista && s.alive);
      if (e.state === 'docked') { row(true, 'Башня:', 'мост опущен — ведите отряды на этот участок'); continue; }
      if (e.wall == null) { row(false, 'Башня:', 'нет цели — ПКМ башней по участку стены'); continue; }
      const eta = e.goal ? etaTo(b, e, e.goal.x, e.goal.y) : 0;
      row(bal ? 'warn' : true, 'Башня:', `${eta == null ? 'нет пути' : eta === Infinity ? 'стоит без расчёта' : eta < 1 ? 'у стены, опускает мост' : `к стене ≈ ${Math.round(eta)} с`}${bal ? ` · баллиста: ≈ ${Math.ceil(e.hp / 52)} попаданий до гибели` : ''}`);
    }
  }
  const lad = b.regs.filter(r => r.side === 0 && !r.dead).reduce((a, r) => a + r.ladders, 0);
  const wallS = b.units.filter(u => !u.dead && u.side === 1 && u.layer === 1 && u.y > 31).length, wallE = b.units.filter(u => !u.dead && u.side === 1 && u.layer === 1 && u.x > 33).length;
  row(lad ? true : 'warn', 'Лестницы:', `${lad} шт. · на южной стене ${wallS} защитников, на восточной ${wallE}`);
  const waitA = b.regs.filter(r => r.side === 0 && !r.dead && r.pending && r.pending.signal === 'A').map(r => r.name);
  const waitB = b.regs.filter(r => r.side === 0 && !r.dead && r.pending && r.pending.signal === 'B').map(r => r.name);
  row(true, 'Сигнал А:', waitA.length ? 'ждут ' + waitA.join(', ') : b.signals.A ? 'подан' : 'никто не ждёт');
  row(true, 'Сигнал Б:', waitB.length ? 'ждут ' + waitB.join(', ') : b.signals.B ? 'подан' : 'никто не ждёт');
  return rows.join('');
}
const help = `
  <p>Бой можно ставить на паузу в любой момент, и на паузе удобно строить план: путь из точек, приказы «по сигналу», цели машин. Игра сама ставит паузу на важных событиях (выключается кнопкой «Автопауза»).</p>
  <table class="keys">
    <tr><td>${kc('Пробел')}</td><td>пауза / дальше. На паузе видны планы всех отрядов и карта угроз</td></tr>
    <tr><td>ЛКМ, рамка, ${kc('1')}…${kc('6')}</td><td>выбрать отряд или машину</td></tr>
    <tr><td>ПКМ, Shift+ПКМ</td><td>приказ по месту / добавить точку в маршрут</td></tr>
    <tr><td>ПКМ и тянуть</td><td>строй по линии</td></tr>
    <tr><td>${kc('V')}</td><td>режим «по сигналу»: следующие приказы ждут сигнала А или Б (знамя пишет «ждут А»)</td></tr>
    <tr><td>${kc('Y')} ${kc('U')}</td><td>подать сигнал А / Б — все ждущие выступают разом</td></tr>
    <tr><td>${kc('O')}</td><td>карта угроз: красным — куда достают лучники стены, круг — баллиста, оранжевым — котёл</td></tr>
    <tr><td>${kc('H')} ${kc('Q')} ${kc('T')} ${kc('G')} ${kc('C')} ${kc('X')} ${kc('F')}</td><td>держать, атака, на стену, ворота, в расчёт, отступить, строй</td></tr>
  </table>
  <h3>Головоломка осады</h3>
  <ul><li>Баллиста на угловой башне бьёт по машинам на 15 клеток — пока она цела, башня и таран тают.</li>
  <li>Котёл над воротами работает, пока над воротами стоят защитники: снимите их стрелками — таран выживет.</li>
  <li>Лестницы отталкивают, если наверху нет своих: давайте сигнал штурму, когда лучники прижали стену.</li>
  <li>Справа «Расчёт осады» считает попадания, камни до пролома и время подхода — план можно проверить до начала.</li></ul>`;
const intro = `<h2>C · Пауза и план</h2>
  <p class="lead">Тактическая пауза в духе Door Kickers, Frozen Synapse и осад Total War на паузе: меньше бойцов (≈70), зато каждый приказ точный, а осада — головоломка с понятными числами.</p>
  <div class="goal">${CR.iconImg('horn', 2)}<div><b>Сейчас фаза плана:</b> игра стоит. Задайте цели машинам, маршруты отрядам, повесьте штурм на сигнал А, резерв — на сигнал Б. Потом ${kc('Пробел')}.</div></div>
  <ul><li>Справа «Расчёт осады» показывает, сколько камней нужно до пролома и когда дойдёт таран.</li>
  <li>Красная заливка — куда достают лучники со стены; круг — дальность баллисты.</li>
  <li>Игра сама встанет на паузу, если оттолкнут лестницу, падут ворота или дрогнет отряд.</li></ul>`;
const script = {
  1: (b, g) => {
    const E = n => b.engines.find(e => e.name === n);
    b.engineOrder(E('Катапульта 1'), { kind: 'target', target: { kind: 'struct', s: b.structAt(b.idx(34, 32)), cell: b.idx(34, 32) } });
    b.engineOrder(E('Катапульта 2'), { kind: 'target', target: { kind: 'struct', s: b.structAt(b.idx(30, 32)), cell: b.idx(30, 32) } });
    b.order(b.regs.find(r => r.name === 'Стрелки Уистана'), { kind: 'move', x: 42, y: 33, fx: -0.7, fy: -0.7, width: 6 });
    b.order(b.regs.find(r => r.name === 'Охрана машин'), { kind: 'move', x: 45, y: 32, fx: -0.2, fy: -1, width: 6 });
    b.order(b.regs.find(r => r.name === 'Штурм Эдрика'), { kind: 'assault', cells: [b.idx(34, 28)], signal: 'A' });
    b.order(b.regs.find(r => r.name === 'Резерв Силаса'), { kind: 'storm', signal: 'B' });
  }
};
new CR.Game({
  title: 'C · Пауза и план', sub: 'план на паузе, сигналы, расчёт осады, ≈70 бойцов',
  setup, help, intro, camera: { x: 40, y: 35 }, zoom: 2,
  startPaused: true, dangerDefault: true, autoPauseDefault: true, dangerOnPause: true,
  features: { ring: true, drag: true, signals: true, danger: true, stages: true, autopause: true },
  startLabel: 'К плану',
  onStart(g) { g.toast('Фаза плана: игра стоит. Отдайте приказы и нажмите Пробел', 'info'); },
  panels(g) {
    let el = document.getElementById('calc');
    if (!el) { el = document.createElement('div'); el.id = 'calc'; el.className = 'sidep calcp'; document.body.appendChild(el); }
    el.innerHTML = `<h4>РАСЧЁТ ОСАДЫ</h4><ul class="why plan">${calc(g)}</ul><div class="cd-note">Числа — те же формулы, что в бою: разброс, урон камня, скорость с расчётом. ${kc('Пробел')} — ${g.paused ? 'дальше' : 'пауза'}.</div>`;
  },
  groundHook(ctx, r, g) {
    if (!g.paused) return;
    const b = g.b;
    for (const reg of b.regs) {
      if (reg.side !== 0 || reg.dead || g.sel.has(reg)) continue;
      const o = reg.pending || reg.order, col = reg.pending ? 'rgba(240,176,74,0.9)' : 'rgba(240,212,138,0.55)';
      const t = CR.orderPoint(b, reg, o);
      if (t) r.dotLine(ctx, [{ x: reg.cx, y: reg.cy }, t], col, 5);
    }
    for (const e of b.engines) if (!e.dead && e.side === 0 && e.goal && !g.sel.has(e)) r.dotLine(ctx, [{ x: e.x, y: e.y }, e.goal], 'rgba(240,212,138,0.5)', 5);
    for (const e of b.engines) if (!e.dead && e.side === 0 && e.type === 'catapult' && e.target && !g.sel.has(e)) {
      const p = b.enginePos(e.target); if (p) r.arc(ctx, e.x, e.y, 14, p.x, p.y, p.z, 50 + hyp(e.x, e.y, p.x, p.y) * 7, 'rgba(255,240,200,0.5)');
    }
  },
  screenHook(m, r, g) {
    if (!g.paused) return;
    const b = g.b;
    m.font = '700 12px Inter, -apple-system, sans-serif'; m.textAlign = 'center';
    for (const reg of b.regs) {
      if (reg.side !== 0 || reg.dead || !reg.pending) continue;
      const p = r.w2s(reg.cx, reg.cy, 0);
      m.fillStyle = 'rgba(14,17,23,0.85)'; m.fillRect(p.x - 40, p.y + 6, 80, 18);
      m.fillStyle = '#f0b04a'; m.fillText('по сигналу ' + (reg.pending.signal === 'A' ? 'А' : 'Б'), p.x, p.y + 19);
    }
  },
  autoplay(g) {
    CR.autoplayRun(g, script, 260, (b, gg) => { gg.setPaused(true); gg.select([b.regs.find(r => r.name === 'Штурм Эдрика')]); gg.r.centerOn(40, 32); });
  },
  afterSetup(g) {
    const st = document.createElement('style');
    st.textContent = `.dockl{bottom:auto;max-height:46vh}.calcp{left:8px;right:auto;top:auto;bottom:12px;width:420px;max-height:42vh;overflow-y:auto}.calcp .why li{font-size:13px}.calcp .why li b{color:var(--gold-l);font-weight:600}
      .selp{left:calc(50% + 120px)}#hintline{left:calc(50% + 120px)}`;
    document.head.appendChild(st);
  }
});
})();
