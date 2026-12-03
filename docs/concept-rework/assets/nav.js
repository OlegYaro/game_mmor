/* Верхняя навигация и «вперёд/назад» для страниц docs/concept-rework. Подключается в конце <body>.
   На странице: <body data-page="s1"> и <main class="wrap">…</main>. */
(function () {
  var pages = [
    { id: 'simple', href: 'simple.html', t: 'Простыми словами' },
    { id: 'plan', href: 'plan.html', t: 'План по шагам' },
    { id: 'roadmap', href: 'roadmap.html', t: 'Роадмап (все идеи)' },
    { id: 'index', href: 'index.html', t: 'Главная' },
    { id: 'audit', href: 'audit.html', t: 'Как игра работает сейчас' },
    { id: 'backbone', href: 'backbone.html', t: 'Общее для всех' },
    { sep: true },
    { id: 's1', href: 's1-reform.html', t: 'S1 Быстрая починка' },
    { id: 's2', href: 's2-tracker.html', t: 'S2 Розыск' },
    { id: 's3', href: 's3-city.html', t: 'S3 Живой город' },
    { id: 's4', href: 's4-commander.html', t: 'S4 Большая армия' },
    { id: 's5', href: 's5-world.html', t: 'S5 Враги с лицом' },
    { id: 's6', href: 's6-year.html', t: 'S6 Структура партии' },
    { id: 's7', href: 's7-simple.html', t: 'S7 Упрощение' },
    { sep: true },
    { id: 'compare', href: 'compare.html', t: 'Сравнение' },
    { id: 'reco', href: 'reco.html', t: 'Рекомендация' },
    { id: 'ideas', href: 'ideas.html', t: 'Каталог идей' }
  ];
  var cur = document.body.getAttribute('data-page') || 'index';
  var nav = document.createElement('div');
  nav.className = 'topnav';
  var h = '<div class="in"><span class="brand">Летопись рода · переработка</span>';
  pages.forEach(function (p) {
    if (p.sep) { h += '<span class="sep"></span>'; return; }
    h += '<a href="' + p.href + '"' + (p.id === cur ? ' class="cur"' : '') + '>' + p.t + '</a>';
  });
  nav.innerHTML = h + '</div>';
  document.body.insertBefore(nav, document.body.firstChild);

  var flat = pages.filter(function (p) { return !p.sep; });
  var i = flat.findIndex(function (p) { return p.id === cur; });
  var main = document.querySelector('main');
  if (main && i >= 0) {
    var pg = document.createElement('div');
    pg.className = 'pager';
    pg.innerHTML = (i > 0 ? '<a href="' + flat[i - 1].href + '">← ' + flat[i - 1].t + '</a>' : '<span></span>') +
      (i < flat.length - 1 ? '<a href="' + flat[i + 1].href + '">' + flat[i + 1].t + ' →</a>' : '<span></span>');
    main.appendChild(pg);
  }
})();
