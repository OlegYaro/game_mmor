/* Variant A: regiments and formations (Total War / Mount & Blade style), 160 fighters in 8 regiments. */
(function () {
'use strict';
const CR = window.CR, kc = CR.kc;
function setup() {
  const b = CR.makeSiege({ seed: 11 });
  CR.armyAt(b, [
    { type: 'sword', count: 20, name: '1-й полк мечников', ladders: 2, x: 44, y: 39.5, width: 7 },
    { type: 'sword', count: 20, name: '2-й полк мечников', ladders: 2, x: 40, y: 43.5, width: 7 },
    { type: 'sword', count: 20, name: '3-й полк мечников', ladders: 2, x: 48, y: 36, width: 7 },
    { type: 'spear', count: 20, name: 'Копейщики Ярра', x: 47.5, y: 41.5, width: 7 },
    { type: 'spear', count: 20, name: 'Копейщики Гаррика', x: 43.5, y: 45.5, width: 7 },
    { type: 'archer', count: 20, name: 'Лучники Уистана', x: 46.5, y: 46.5, width: 10 },
    { type: 'archer', count: 20, name: 'Лучники Ровена', x: 51, y: 42, width: 10 },
    { type: 'archer', count: 20, name: 'Лучники Делии', x: 42, y: 50, width: 10 }
  ]);
  b.addEngine('catapult', 0, 46, 33.5, { crew: 3, name: 'Катапульта «Гром»' });
  b.addEngine('catapult', 0, 41.5, 39.5, { crew: 3, name: 'Катапульта «Молот»' });
  b.addEngine('ram', 0, 47, 29, { crew: 4, name: 'Таран' });
  b.addEngine('tower', 0, 38, 46, { crew: 6, name: 'Осадная башня' });
  b.addEngine('mantlet', 0, 45, 37.5, { crew: 1, name: 'Мантелет' });
  b.addEngine('mantlet', 0, 42, 41.5, { crew: 1, name: 'Мантелет' });
  b.addEngine('wagon', 0, 51, 47, { name: 'Обоз' });
  return b;
}
let lastR = 0;
const help = `
  <p>Вы командуете <b>полками</b> (по 20 бойцов), а не отдельными людьми. Полк держит строй, у него общие мораль и знамя. Машины — отдельные «юниты» со своим расчётом.</p>
  <table class="keys">
    <tr><td>ЛКМ по бойцу или знамени, ${kc('1')}…${kc('8')}</td><td>выбрать полк (Shift — добавить, двойной клик — все такого же рода на экране, ${kc('Ctrl')}+${kc('A')} — всё войско)</td></tr>
    <tr><td>ЛКМ рамкой</td><td>выбрать несколько полков (если в рамке только машины — машины)</td></tr>
    <tr><td>ПКМ</td><td>приказ по месту: земля — идти строем, враг — атака, стена — штурм по лестницам, ворота — рубить, своя машина — дать расчёт</td></tr>
    <tr><td>ПКМ и тянуть</td><td><b>развернуть строй по линии</b>: длина линии = ширина фронта, сторона — куда смотреть (призраки показывают места)</td></tr>
    <tr><td>Двойной ПКМ</td><td>бегом (быстрее 8 с, потом устают)</td></tr>
    <tr><td>Удерживать ПКМ, ${kc('R')}</td><td>кольцо приказов у курсора</td></tr>
    <tr><td>${kc('F')} и кнопки строя</td><td>линия, рассыпной (меньше потерь от камней и стрел), стена щитов (60 % стрел в щит), клин (удар с разбега ×1,3), колонна</td></tr>
    <tr><td>${kc('H')} ${kc('Q')} ${kc('T')} ${kc('G')} ${kc('C')} ${kc('X')}</td><td>держать, атака ближайшего, на стену у курсора, ворота, в расчёт ближайшей машины, отступить</td></tr>
    <tr><td>Shift + приказ</td><td>в очередь (путь из точек)</td></tr>
    <tr><td>${kc('E')}</td><td>следующая машина; ПКМ машиной — ехать или цель (катапульта: стена, башня, ворота, враг; Alt+ПКМ — точка)</td></tr>
  </table>
  <h3>Как работают машины</h3>
  <ul>
    <li><b>Катапульта</b>: нужен расчёт 3 рядом, стоит и собрана (3 с), камни есть, цель в 4…16 клетках. Разброс показан кругом и сужается с каждым выстрелом по той же цели (пристрелка). Камни подвозит обоз в 5 клетках.</li>
    <li><b>Таран</b>: 4 толкающих, бьёт ворота каждые 3,4 с. Под крышей стрелы почти не страшны, но котёл над воротами льёт масло — снимите защитников над воротами.</li>
    <li><b>Осадная башня</b>: 6 толкающих, подъезжает к целой стене, опускает мост — по нему идут трое разом. Баллиста на угловой башне бьёт по машинам на 15 клеток.</li>
    <li><b>Лестницы</b>: несут мечники (по 2 на полк), ставят за 3 с, лезут по одному. Если наверху нет своих, защитники отталкивают лестницу.</li>
    <li><b>Мантелет</b>: щит на колёсах, укрывает стоящих за ним от стрел.</li>
  </ul>`;
const intro = `<h2>A · Полки и строи</h2>
  <p class="lead">Классическая RTS-схема в духе Total War: 8 полков по 20 бойцов, строи рамкой и протяжкой, мораль полка, фланги и тыл. Машины ведутся как отдельные отряды.</p>
  <div class="goal">${CR.iconImg('flag', 2)}<div><b>Цель:</b> взять орочью крепость — удержать 6+ бойцами зал вождя 5 с или разбить гарнизон. У врага 110 орков, баллиста на угловой башне, котёл над воротами и волчьи всадники в засаде.</div></div>
  <ul><li>Выделите лучников рамкой, протяните ПКМ линию перед стеной — увидите призраки строя.</li>
  <li>Выберите катапульту (${kc('E')}) и наведите на угловую башню с баллистой — круг разброса и траектория покажут, попадёт ли.</li>
  <li>Если что-то не едет или не стреляет — карточка справа скажет почему.</li></ul>`;
const script = {
  1: (b) => {
    const R = (n) => b.regs.find(r => r.num === n && r.side === 0);
    const E = (name) => b.engines.find(e => e.name === name);
    b.engineOrder(E('Катапульта «Гром»'), { kind: 'target', target: { kind: 'struct', s: b.structAt(b.idx(34, 32)), cell: b.idx(34, 32) } });
    b.engineOrder(E('Катапульта «Молот»'), { kind: 'target', target: { kind: 'struct', s: b.structAt(b.idx(34, 28)), cell: b.idx(34, 28) } });
    b.order(R(4), { kind: 'move', x: 44, y: 34, fx: -0.6, fy: -0.8, width: 10, formation: 'line' });
    b.order(R(6), { kind: 'move', x: 42, y: 38, fx: -0.7, fy: -0.7, width: 10, formation: 'loose' });
  },
  250: (b) => { b.engineOrder(b.engines.find(e => e.type === 'ram'), { kind: 'target', target: { kind: 'struct', s: b.gate } }); },
  300: (b) => { b.engineOrder(b.engines.find(e => e.type === 'tower'), { kind: 'target', target: { kind: 'struct', s: b.structAt(b.idx(29, 32)), cell: b.idx(29, 32) } }); },
  420: (b) => { b.order(b.regs.find(r => r.num === 1), { kind: 'assault', cells: [b.idx(34, 29)] }); }
};
new CR.Game({
  title: 'A · Полки и строи', sub: 'RTS-полки, строй протяжкой, 160 бойцов',
  setup, help, intro, camera: { x: 40, y: 37 }, zoom: 2,
  features: { ring: true, drag: true },
  onRightClick(g, sx, sy) {
    const now = performance.now();
    if (now - lastR < 320 && g.selRegs().length) {
      for (const r of g.selRegs()) g.b.addBuff(r.alive, 'haste', 80);
      g.toast('Бегом! 8 секунд', 'info');
      lastR = 0;
    } else lastR = now;
    return false;
  },
  autoplay(g) {
    CR.autoplayRun(g, script, 560, (b, gg) => {
      gg.select([b.regs.find(r => r.num === 6), b.regs.find(r => r.num === 4)]);
      gg.r.centerOn(41, 33);
    });
  }
});
})();
