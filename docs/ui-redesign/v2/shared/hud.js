/* ==========================================================================
   Shared HUD builder (top bar + left dock), identical markup in both styles.
   HUD.topbar({ need: { wood: 'ok', stone: 'lack' }, tag: { stone: 'блоки 8 из 15' }, open: 'food', speed: 2 })
   HUD.dock({ hub: 'town', tip: 'people', hover: 'stock' })
   Data: brief A.3 (Лучники 3/4, караван уходит через 17 ч 40 мин).
   ========================================================================== */
(function () {
  'use strict';
  var A = '../../../assets/icons/';
  function ic(n) { return A + n + '.png'; }

  var RES = [
    { id: 'food', icon: 'group_food', v: '412', d: '+18', extra: '9 дн.', tip: 'Еда' },
    { id: 'wood', icon: 'group_wood', v: '343', d: '+42', tip: 'Дерево' },
    { id: 'stone', icon: 'group_stone', v: '215', d: '+12', tip: 'Камень' },
    { id: 'metal', icon: 'group_metal', v: '6', d: '−2', dn: 1, attn: 1, tip: 'Металл' },
    { id: 'weapon', icon: 'group_weapon', v: '7', d: '+1', tip: 'Оружие' },
    { id: 'gold', icon: 'group_money', v: '640', d: '+16', tip: 'Золото' },
    { sep: 1 },
    { id: 'people', icon: 'group_residents', v: '30', small: '/28', d: '2 без дома', mu: 1, attn: 1, tip: 'Жители' },
    { id: 'storage', icon: 'group_storage', v: '49', small: '/60', bar: 82, attn: 1, tip: 'Склады' }
  ];

  function sun() {
    return '<svg width="22" height="16" viewBox="0 0 22 16" aria-hidden="true">' +
      '<path d="M2 14 A9 9 0 0 1 20 14" fill="none" stroke="var(--hud-line-strong)" stroke-width="1.2" stroke-dasharray="1.5 2"/>' +
      '<path d="M2 14 A9 9 0 0 1 11.6 5.1" fill="none" stroke="var(--hud-accent)" stroke-width="1.2"/>' +
      '<line x1="0" y1="14.5" x2="22" y2="14.5" stroke="var(--hud-line-strong)" stroke-width="1"/>' +
      '<circle cx="11.6" cy="5.1" r="4.2" fill="var(--hud-sun-glow)"/><circle cx="11.6" cy="5.1" r="2.6" fill="var(--hud-sun)"/></svg>';
  }
  function pauseIcon() { return '<svg width="10" height="12" viewBox="0 0 10 12"><rect x="1" y="1" width="3" height="10" fill="currentColor"/><rect x="6" y="1" width="3" height="10" fill="currentColor"/></svg>'; }

  function topbar(o) {
    o = o || {};
    var need = o.need || {}, tag = o.tag || {}, sp = o.speed == null ? 2 : o.speed;
    var res = RES.map(function (r) {
      if (r.sep) return '<span class="sep"></span>';
      var n = need[r.id], cls = 'rs' + (r.attn && !n ? ' attn' : '') + (n ? ' need-' + n : '') + (o.open === r.id ? ' open' : '');
      var val = '<span class="v">' + r.v + (r.small ? '<small>' + r.small + '</small>' : '') + '</span>';
      var d = r.bar != null
        ? '<span class="mini"><i style="width:' + r.bar + '%"></i></span><span class="d mu">' + r.bar + ' %</span>'
        : '<span class="d ' + (r.mu ? 'mu' : r.dn ? 'dn' : 'up') + '">' + r.d + '</span>' + (r.extra ? '<span class="d mu">· ' + r.extra + '</span>' : '');
      var t = tag[r.id] ? '<span class="tag ' + n + '">' + (n === 'lack' ? '<i class="hud-cross"></i>' : '<i class="hud-tick"></i>') + tag[r.id] + '</span>' : '';
      return '<div class="' + cls + '" data-res="' + r.id + '" title="' + r.tip + '"><img src="' + ic(r.icon) + '" alt="">' + val + d + t + '</div>';
    }).join('');
    var speeds = [pauseIcon(), '×1', '×2', '×4'].map(function (s, i) { return '<b class="' + (i === sp ? 'on' : '') + '"' + (i === 0 ? ' title="Пауза: Пробел"' : '') + '>' + s + '</b>'; }).join('');
    return '<div class="tb" id="topbar">' +
      '<div class="tb-clock">' + sun() + '<span class="tm">14:20</span><span class="dy">День 23 · Лето, 5-й</span></div>' +
      '<span class="sep"></span><div class="tb-speed">' + speeds + '</div><span class="sep"></span>' +
      '<div class="tb-res">' + res + '</div>' +
      '<span class="grow"></span>' +
      '<div class="tb-right">' +
      '<span class="tb-btn">Вести <span class="cnt">4</span></span>' +
      '<span class="tb-btn">Письма <span class="cnt">1</span></span>' +
      '<span class="tb-btn sq" title="Справка">?</span>' +
      '<span class="tb-btn sq" title="Меню: Esc"><svg width="14" height="10" viewBox="0 0 14 10"><rect y="0" width="14" height="1.6" fill="currentColor"/><rect y="4.2" width="14" height="1.6" fill="currentColor"/><rect y="8.4" width="14" height="1.6" fill="currentColor"/></svg></span>' +
      '</div></div>';
  }

  var HUBS = [
    { id: 'town', icon: 'win_build', k: 'B', name: 'Город' },
    { id: 'people', icon: 'win_residents', k: 'J', name: 'Люди' },
    { id: 'stock', icon: 'win_stocks', k: 'K', name: 'Склад и торговля', badge: '17 ч', info: 1, div: 1 },
    { id: 'world', icon: 'win_map', k: 'M', name: 'Мир и войско', div: 1 },
    { id: 'hero', icon: 'win_hero', k: 'C', name: 'Вождь', badge: '!' }
  ];
  function dock(o) {
    o = o || {};
    var top = 48 + 4, y = top, tipY = null;
    var h = HUBS.map(function (x) {
      var s = '<div class="hb3' + (o.hub === x.id ? ' on' : '') + (o.hover === x.id ? ' hov' : '') + '" title="' + x.name + ' (' + x.k + ')">' +
        '<img src="' + ic(x.icon) + '" alt=""><span class="kc">' + x.k + '</span>' +
        (x.badge ? '<span class="bd' + (x.info ? ' info' : '') + '">' + x.badge + '</span>' : '') + '</div>';
      if (o.tip === x.id) tipY = y + 6;
      y += 44;
      if (x.div) { s += '<div class="div"></div>'; y += 9; }
      return s;
    }).join('');
    var tip = '';
    if (tipY != null) { var hb = HUBS.filter(function (x) { return x.id === o.tip; })[0]; tip = '<div class="dk-tip" style="top:' + tipY + 'px">' + hb.name + '<span class="kc">' + hb.k + '</span></div>'; }
    return '<nav class="dk" id="dock">' + h + '</nav>' + tip;
  }

  window.HUD = { topbar: topbar, dock: dock, RES: RES, HUBS: HUBS };
})();
