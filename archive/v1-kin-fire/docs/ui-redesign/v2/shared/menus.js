/* ==========================================================================
   Menu screens builder, same markup for both styles.
   <body data-style="crystal|parchment">  MENU.render('main'|'newgame'|'saves'|'settings'|'pause'|'credits'|'loading')
   Needs shared/sprites.js (icons, portraits). Pause also needs the style HUD
   (crystal: CR.hud, parchment: style.js with window.PAGE).
   Data: brief A.3 and locale/strings.csv (ui.menu.*, ui.newgame.*, party.mode.*, goal.party.*, ui.settings.*).
   ========================================================================== */
(function () {
  'use strict';
  var ST = document.body.getAttribute('data-style') || 'crystal';
  var PANEL = ST === 'parchment' ? 'm-sheet' : 'glass framed ticks big';
  var CARDP = ST === 'parchment' ? 'm-sheet sm' : 'glass framed ticks';
  function I(n, px) { return window.SPR ? SPR.img(n, px || 32) : ''; }
  function kc(k) { return '<span class="kc">' + k + '</span>'; }
  function add(html) { var d = document.createElement('div'); d.innerHTML = html; while (d.firstChild) document.body.appendChild(d.firstChild); }
  function card(ic, t, d, on, extra) {
    return '<div class="m-card' + (on ? ' on' : '') + (extra || '') + '">' + (ic ? '<span class="ic">' + I(ic, 32) + '</span>' : '') +
      '<div class="m-col m-grow"><span class="t">' + t + '</span>' + (d ? '<span class="d">' + d + '</span>' : '') + '</div></div>';
  }
  function seg(items, on) { return '<span class="m-seg">' + items.map(function (x, i) { return '<b' + (i === on ? ' class="on"' : '') + '>' + x + '</b>'; }).join('') + '</span>'; }
  function thumb(w, h, x, y, early) {
    // a crop of the 1920x1080 map picture at scale s so the crop fits w x h
    var s = w / 640;
    return '<span class="m-thumb' + (early ? ' early' : '') + '" style="width:' + w + 'px;height:' + h + 'px;background-size:' + Math.round(1920 * s) + 'px ' + Math.round(1080 * s) + 'px;background-position:' + Math.round(-x * s) + 'px ' + Math.round(-y * s) + 'px"></span>';
  }
  function head(icon, title, sub, key) {
    return '<div class="m-head">' + I(icon, 32) + '<span class="m-title" style="font-size:28px">' + title + '</span>' + (key ? kc(key) : '') +
      (sub ? '<span class="m-sub" style="margin-left:8px">' + sub + '</span>' : '') +
      '<span class="m-x"></span><span class="btn xs icon" title="Закрыть (Esc)">✕</span></div>';
  }
  var BG = '<div class="m-bg"></div><div class="m-scrim"></div><div class="m-vignette"></div>';

  var SCREENS = {
    /* ------------------------------------------------------------ 10 */
    main: function () {
      add(BG);
      add('<div class="m-panel mm-col ' + PANEL + '">' +
        '<div class="mm-logo">' + I('win_hero', 96) +
        '<span class="m-title">Летопись рода</span><span class="wn">рабочее название</span>' +
        '<span class="tg">Летопись ещё не начата. Род ищет новую землю.</span></div>' +
        '<div class="mm-list">' +
        '<span class="btn primary big">' + I('state_enter', 32) + '<span class="tx"><b>Продолжить</b><span>День 23, сложность: Обычная</span></span>' + kc('Enter') + '</span>' +
        '<span class="btn is-hover">' + I('order_follow', 32) + 'Новая игра' + kc('N') + '</span>' +
        '<span class="btn">' + I('win_chronicle', 32) + 'Загрузить' + kc('L') + '</span>' +
        '<span class="btn">' + I('ui_gear', 32) + 'Настройки' + kc('O') + '</span>' +
        '<span class="btn">' + I('order_rally', 32) + 'Титры</span>' +
        '<div class="m-hr" style="margin:8px 0"></div>' +
        '<span class="btn ghost danger">' + 'Выход' + kc('Alt F4') + '</span>' +
        '</div>' +
        '<div class="mm-ver">Сборка разработки · Godot 4.7 · 28.11.2026</div></div>');
      add('<div class="m-panel mm-last ' + CARDP + '">' +
        '<div class="m-label">последнее сохранение</div>' +
        '<div class="m-row" style="gap:12px">' + thumb(160, 90, 640, 300) +
        '<div class="m-col" style="gap:4px"><b style="font-size:17px">Автосохранение</b><span class="m-sub">день 23, 14:05 · Обычная</span>' +
        '<span class="m-sub">30 жителей · Деревня · Вождь ур. 3</span></div></div></div>');
    },

    /* ------------------------------------------------------------ 11 */
    newgame: function () {
      add(BG);
      add('<div class="m-panel m-win ' + PANEL + '" style="left:240px;top:164px;width:1440px;height:752px">' +
        head('order_follow', 'Новая игра', 'Мир, правила и цель · всё можно поменять в настройках партии до начала') +
        '<div class="m-body" style="display:grid;grid-template-columns:440px 440px 1fr;gap:28px">' +
        // column 1
        '<div class="m-col" style="gap:8px"><div class="m-label">сложность</div>' +
        card('state_home', 'Мирная', 'Набегов нет: строй и торгуй без угрозы') +
        card('order_hold', 'Обычная', 'Набеги по обычному расписанию', true) +
        card('layer_raid', 'Сложная', 'Набеги крупнее на 30 % и чаще') +
        '<div class="m-label" style="margin-top:16px">размер карты</div>' +
        '<div style="display:grid;grid-template-columns:1fr 1fr;gap:8px">' +
        card('', '1024 × 1024', 'Земли меньше: ближе до соседей и быстрее создание', true) +
        card('', '2048 × 2048', 'Широкие земли: больше места и дальние походы') + '</div></div>' +
        // column 2
        '<div class="m-col" style="gap:8px"><div class="m-label">цель партии</div>' +
        card('layer_camp', 'Покорить орков', 'Сломите орков: отбейтесь, сожгите лагерь, отбейте Великую орду и возьмите твердыню её вождя.', true) +
        card('win_hero', 'Стать государем', 'Вырастите лагерь в крепость: деревня, город, крепость. Титул — это эпоха.') +
        card('state_shield', 'Усмирить край', 'Подружитесь с добрыми соседями и подчините орков: пусть каждый лагерь платит дань, а не горит.') +
        '<div class="m-label" style="margin-top:16px">режим</div>' +
        '<div>' + seg(['Мягкий', 'Железный'], 0) + '</div>' +
        '<div class="m-sub" style="margin-top:4px;font-size:15px">Если ратуша пала и жителей не осталось, поселение отброшено: половина запасов и зданий пропадает, но игра идёт дальше. Конец — только если поселение пустует несколько дней.</div></div>' +
        // column 3: preview
        '<div class="m-col" style="gap:12px"><div class="m-label">мир</div>' +
        '<div style="position:relative;height:360px;border-radius:4px;overflow:hidden;box-shadow:inset 0 0 0 1px var(--m-line)">' + worldPreview() + '</div>' +
        '<div class="m-label" style="margin-top:4px">дополнительно: зерно мира</div>' +
        '<div class="m-row" style="gap:8px"><span class="m-input m-grow">8 413 207</span><span class="btn">' + I('state_rise', 16) + 'Случайное</span></div>' +
        '<div class="m-sub">Число или текст. Одно зерно — один и тот же мир.</div>' +
        '<div class="m-hr"></div>' +
        '<div class="m-row m-sub" style="gap:16px;flex-wrap:wrap"><span>' + I('state_check', 16) + ' Обычная</span><span>' + I('state_check', 16) + ' 1024 × 1024</span><span>' + I('state_check', 16) + ' Покорить орков · Мягкий</span></div>' +
        '</div></div>' +
        '<div class="m-foot"><span class="btn">Назад' + kc('Esc') + '</span><span class="m-grow"></span><span class="m-sub">Создание мира займёт около 10 секунд</span><span class="btn primary lg">Начать' + kc('Enter') + '</span></div></div>');
    },

    /* ------------------------------------------------------------ 12 */
    saves: function () {
      add(BG);
      var slots = [
        ['Автосохранение', 'день 23, 14:05', 'Обычная · Мягкий', '30 жителей · Деревня', 640, 300, false, true],
        ['Перед набегом', 'день 22, 09:40', 'Обычная · Мягкий', '29 жителей · Деревня', 420, 260, false],
        ['Начало', 'день 1, 06:00', 'Обычная · Мягкий', '6 жителей · Лагерь', 720, 360, true]
      ];
      var list = slots.map(function (s) {
        return '<div class="m-card' + (s[7] ? ' on' : '') + '" style="padding:8px;gap:16px;align-items:center">' + thumb(192, 108, s[4], s[5], s[6]) +
          '<div class="m-col" style="gap:4px"><span class="t">' + s[0] + '</span><span class="m-sub" style="font-size:15px">' + s[1] + '</span><span class="m-sub">' + s[2] + ' · ' + s[3] + '</span></div></div>';
      }).join('');
      add('<div class="m-panel m-win ' + PANEL + '" style="left:280px;top:164px;width:1360px;height:752px">' +
        head('win_chronicle', 'Сохранения', '', 'L') +
        '<div class="m-body" style="display:grid;grid-template-columns:560px 1fr;gap:28px">' +
        '<div class="m-col" style="gap:8px"><div class="m-row" style="gap:8px;margin-bottom:8px">' + seg(['Загрузить', 'Сохранить'], 0) + '<span class="m-grow"></span><span class="m-sub">3 записи</span></div>' + list +
        '<div class="m-sub" style="margin-top:8px">Автосохранение пишется на рассвете и перед набегом.</div></div>' +
        '<div class="m-col" style="gap:16px">' + thumb(720, 405, 640, 300) +
        '<div class="m-row" style="gap:12px"><span class="m-title" style="font-size:28px">Автосохранение</span><span class="m-sub">день 23, 14:05</span></div>' +
        '<div style="display:grid;grid-template-columns:1fr 1fr;gap:8px 24px">' +
        kv('Сложность', 'Обычная · Мягкий') + kv('Цель', 'Покорить орков · веха 1 из 3') +
        kv('Жители', '30 · мест 28') + kv('Эпоха', 'Деревня · Ратуша ур. 1') +
        kv('Вождь', 'ур. 3 · слава 64 из 90') + kv('Мир', '1024 × 1024 · зерно 8 413 207') + '</div>' +
        '</div></div>' +
        '<div class="m-foot"><span class="btn">Назад' + kc('Esc') + '</span><span class="m-grow"></span><span class="btn ghost danger">Удалить</span><span class="btn primary lg">Загрузить' + kc('Enter') + '</span></div></div>');
      function kv(k, v) { return '<div class="m-row" style="gap:12px;height:32px;border-bottom:1px solid var(--m-line)"><span class="m-sub" style="width:96px;font-size:15px">' + k + '</span><b style="font-weight:600">' + v + '</b></div>'; }
    },

    /* ------------------------------------------------------------ 13 */
    settings: function () {
      add(BG);
      var isC = ST !== 'parchment';
      var nav = [['ui_gear', 'Игра'], ['win_build', 'Интерфейс', 1], ['order_rally', 'Звук'], ['win_chronicle', 'Язык'], ['state_worker', 'Управление'], ['layer_view', 'Доступность']]
        .map(function (n) { return '<a class="' + (n[2] ? 'on' : '') + '">' + I(n[0], 32) + n[1] + '</a>'; }).join('');
      function styleCard(id, name, sub, on) {
        return '<div class="m-card' + (on ? ' on' : '') + '" style="flex-direction:column;gap:8px;padding:8px;width:336px">' +
          '<img class="m-shot" src="../' + id + '/01_town.png" width="320" height="180" alt="">' +
          '<div class="m-col" style="padding:0 4px 4px"><span class="t">' + name + '</span><span class="d">' + sub + '</span></div></div>';
      }
      function buildCard(src, pos, name, sub, on) {
        return '<div class="m-card' + (on ? ' on' : '') + '" style="flex-direction:column;gap:8px;padding:8px;width:336px">' +
          '<span class="m-shot" style="width:320px;height:120px;background:url(' + src + ') ' + pos + ' / 960px 540px no-repeat"></span>' +
          '<div class="m-col" style="padding:0 4px 4px"><span class="t">' + name + '</span><span class="d">' + sub + '</span></div></div>';
      }
      add('<div class="m-panel m-win ' + PANEL + '" style="left:232px;top:76px;width:1456px;height:928px">' +
        head('ui_gear', 'Настройки', '', 'O') +
        '<div class="m-body" style="display:grid;grid-template-columns:232px 1fr;gap:32px">' +
        '<div class="m-nav">' + nav + '</div>' +
        '<div class="m-col">' +
        '<div class="m-label">стиль интерфейса</div>' +
        '<div class="m-row" style="gap:16px;align-items:stretch">' +
        styleCard('crystal', 'Хрусталь и золото', 'Тёмное стекло и золото · по умолчанию', isC) +
        styleCard('parchment', 'Пергамент и чернила', 'Бумажные карточки, кожа и печати', !isC) +
        '<div class="m-col m-sub" style="gap:8px;padding:8px 0 0 8px;max-width:360px;font-size:15px"><span>Меняет только вид окон, полос и кнопок. Расположение, клавиши и числа одни и те же.</span><span>Применяется сразу, без перезапуска.</span></div></div>' +
        '<div class="m-label" style="margin-top:20px">меню стройки</div>' +
        '<div class="m-row" style="gap:16px;align-items:stretch">' +
        buildCard('../' + ST + '/03_build.png', '-300px -420px', 'Полка внизу', 'Категории и плитки зданий по центру внизу', true) +
        buildCard('../../schemes/B/B02_build_ring.png', '-330px -300px', 'Кольцо у курсора', 'B открывает кольцо категорий там, где мышь') +
        '<div class="m-col m-sub" style="gap:8px;padding:8px 0 0 8px;max-width:360px;font-size:15px"><span>Клавиша <span class="kc">B</span> и горячие клавиши <span class="kc">1</span>–<span class="kc">7</span> работают в обоих видах.</span></div></div>' +
        '<div class="m-label" style="margin-top:20px">экран</div>' +
        '<div class="m-set"><span class="n">Масштаб интерфейса</span>' + seg(['Авто', '100 %', '125 %', '150 %', '200 %'], 0) + '<span class="h">Размер текста, кнопок и окон. Мир не меняется.</span></div>' +
        '<div class="m-set"><span class="n">Кино</span>' + seg(['Полное: сцены и письма', 'Только письма', 'Выкл.: только глашатай'], 0) + '</div>' +
        '<div class="m-set"><span class="n">Пауза при вести о набеге</span><span class="m-tog on"></span><span class="h">Игра встанет, пока письмо открыто</span></div>' +
        '<div class="m-set"><span class="n">Текст сразу</span><span class="m-tog"></span><span class="h">Без печати по буквам</span></div>' +
        '</div></div>' +
        '<div class="m-foot"><span class="btn ghost">Сбросить вкладку</span><span class="m-grow"></span><span class="m-sub">Хранится в настройках, не в сохранении</span><span class="btn">Отмена' + kc('Esc') + '</span><span class="btn primary lg">Применить</span></div></div>');
    },

    /* ------------------------------------------------------------ 14 */
    pause: function () {
      add('<div class="m-scrim" style="background:var(--m-pause-scrim);backdrop-filter:blur(3px) saturate(.7);-webkit-backdrop-filter:blur(3px) saturate(.7);z-index:55"></div>');
      add('<div class="pz-band">' + '<svg width="10" height="12" viewBox="0 0 10 12"><rect x="1" y="1" width="3" height="10" fill="currentColor"/><rect x="6" y="1" width="3" height="10" fill="currentColor"/></svg>' + 'ПАУЗА</div>');
      add('<div class="m-panel pz ' + PANEL + '" style="z-index:60">' +
        '<div class="m-col" style="align-items:center;gap:6px;padding:24px 24px 16px">' + I('state_pause', 48) +
        '<span class="m-title" style="font-size:36px">Пауза</span><span class="m-sub">Игра остановлена · <span class="kc">Пробел</span> продолжить</span></div>' +
        '<div class="m-col" style="gap:8px;padding:0 24px">' +
        '<span class="btn primary">' + I('state_enter', 32) + 'Продолжить игру' + kc('Esc') + '</span>' +
        '<span class="btn is-hover">' + I('state_check', 32) + 'Сохранить игру' + kc('F5') + '</span>' +
        '<span class="btn">' + I('win_chronicle', 32) + 'Загрузить игру' + kc('F9') + '</span>' +
        '<span class="btn">' + I('ui_gear', 32) + 'Настройки</span>' +
        '<span class="btn">' + I('state_home', 32) + 'В главное меню</span>' +
        '<div class="m-hr"></div>' +
        '<span class="btn ghost danger">Выйти из игры</span></div>' +
        '<div class="m-row m-sub" style="gap:8px;padding:16px 24px 0;justify-content:center">' + I('state_clock', 16) + 'Последнее сохранение: Автосохранение · день 23, 14:05</div></div>');
    },

    /* ------------------------------------------------------------ 15 */
    credits: function () {
      add(BG);
      function it(t, a, l) { return '<div class="cr-item"><b>' + t + '</b><span>' + a + '</span>' + (l ? '<i>' + l + '</i>' : '') + '</div>'; }
      var roll =
        '<div class="cr-sec"><h3>игра</h3>' + it('Летопись рода', 'рабочее название · проект game_mmor') + '</div>' +
        '<div class="cr-sec"><h3>звуки</h3>' + it('Звуки, фоновые петли и слои тревоги (синтез)', 'Проект game_mmor, генератор tools/SfxGen', 'собственная работа проекта') + '</div>' +
        '<div class="cr-sec"><h3>движок</h3>' + it('Godot Engine', 'Juan Linietsky, Ariel Manzur and the Godot Engine contributors', 'MIT') + '</div>' +
        '<div class="cr-sec"><h3>шрифты</h3>' +
        it('Alegreya SC', 'Juan Pablo del Peral, Huerta Tipográfica (The Alegreya Project Authors)', 'OFL-1.1') +
        it('Alegreya Sans', 'Juan Pablo del Peral, Huerta Tipográfica (The Alegreya Sans Project Authors)', 'OFL-1.1') +
        it('Kurale', 'Eduardo Tunni (The Kurale Project Authors)', 'OFL-1.1') +
        it('Inter', 'Rasmus Andersson (The Inter Project Authors)', 'OFL-1.1') +
        it('Cormorant', 'Christian Thalmann (Catharsis Fonts)', 'OFL-1.1') +
        it('EB Garamond', 'Georg Duffner, Octavio Pardo', 'OFL-1.1') +
        it('Marck Script', 'Denis Masharov', 'OFL-1.1') + '</div>' +
        '<div class="cr-sec"><h3>&nbsp;</h3><b style="font:600 22px/1.3 var(--m-f-text)">Спасибо, что играете.</b></div>';
      add('<div class="m-panel cr ' + PANEL + '">' +
        '<div class="m-col" style="align-items:center;gap:8px;padding-top:28px">' + I('win_chronicle', 48) + '<span class="m-title" style="font-size:40px">Титры</span></div>' +
        '<div class="cr-roll"><div class="in">' + roll + roll + '</div></div>' +
        '<div class="m-foot" style="justify-content:center"><span class="btn">Назад' + kc('Esc') + '</span><span class="btn ghost">Лицензия движка Godot</span></div></div>');
    },

    /* ------------------------------------------------------------ 16 */
    loading: function () {
      add('<div class="m-bg early" style="--m-bg-blur:2px"></div><div class="m-scrim"></div><div class="m-vignette"></div>');
      add('<div class="m-col m-hero" style="position:absolute;left:0;right:0;top:248px;align-items:center;gap:8px;color:var(--m-hero-text)">' + I('win_hero', 96) +
        '<span class="m-title" style="font-size:64px">Летопись рода</span><span class="m-sub" style="letter-spacing:.2em;text-transform:uppercase;font-size:12px;color:var(--m-hero-muted)">рабочее название</span></div>');
      add('<div class="m-panel ld ' + PANEL + '">' +
        '<div class="m-row" style="gap:16px;margin-bottom:16px"><span class="ld-spin" style="display:inline-block">' + I('state_clock', 32) + '</span>' +
        '<span class="m-col m-grow"><b style="font-size:20px">Создание мира...</b><span class="m-sub">Зерно 8 413 207 · 1024 × 1024 · Обычная · Покорить орков</span></span><b class="num" style="font-size:24px">62 %</b></div>' +
        '<div class="ld-bar"><i></i></div>' +
        '<div class="ld-steps"><span class="ok"><i class="dot"></i>Рельеф и реки</span><span class="ok"><i class="dot"></i>Леса и луга</span><span class="now"><i class="dot"></i>Места и руины</span><span><i class="dot"></i>Соседи и лагеря</span><span><i class="dot"></i>Поселение рода</span></div></div>');
      add('<div class="m-panel ld-tip ' + CARDP + '">' + I('group_storage', 48) +
        '<div class="m-col" style="gap:4px"><span class="m-label" style="margin:0">совет</span><span style="font-size:16px">Лимит «держать N»: пока на складах столько или больше, добытчики не добывают, а помогают по хозяйству: стройка, разгрузка, поле.</span></div>' +
        '<span class="m-sub" style="margin-left:auto;white-space:nowrap">1 из 24 · <span class="kc">→</span></span></div>');
    }
  };

  function worldPreview() {
    return '<svg width="100%" height="100%" viewBox="0 0 560 360" preserveAspectRatio="xMidYMid slice">' +
      '<rect width="560" height="360" fill="var(--m-map-sea, #1c2a33)"/>' +
      '<polygon points="280,24 536,180 280,336 24,180" fill="#5d8a36" stroke="rgba(0,0,0,.4)" stroke-width="2"/>' +
      '<polygon points="280,24 536,180 520,190 280,44 40,190 24,180" fill="rgba(10,12,16,.45)"/>' +
      '<g fill="#3d6a28"><ellipse cx="200" cy="140" rx="60" ry="24"/><ellipse cx="350" cy="230" rx="70" ry="26"/><ellipse cx="420" cy="150" rx="40" ry="16"/></g>' +
      '<g fill="#2c4f1e"><circle cx="190" cy="134" r="6"/><circle cx="206" cy="142" r="6"/><circle cx="340" cy="226" r="7"/><circle cx="358" cy="232" r="6"/><circle cx="414" cy="148" r="5"/></g>' +
      '<path d="M120 240 C 200 230, 250 190, 300 200 S 420 260, 470 220" stroke="#5a8fb8" stroke-width="6" fill="none"/>' +
      '<g fill="#8b8f99"><polygon points="300,90 318,62 336,90"/><polygon points="324,96 340,72 356,96"/></g>' +
      '<rect x="262" y="168" width="14" height="12" fill="#d9b35c" stroke="#1b1508"/>' +
      '<circle cx="160" cy="120" r="7" fill="#d9442e" stroke="#2a0c05" stroke-width="2"/>' +
      '<circle cx="430" cy="160" r="6" fill="#4f84cc" stroke="#0c1426" stroke-width="2"/>' +
      '<text x="280" y="352" text-anchor="middle" fill="rgba(255,255,255,.7)" font-family="Inter, sans-serif" font-size="14">предпросмотр по зерну · обновляется сразу</text></svg>';
  }

  window.MENU = { render: function (id) { SCREENS[id](); } };
})();
