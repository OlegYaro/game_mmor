#!/usr/bin/env python3
"""Генератор roadmap.html: полный роадмап. Каждая идея раскрывается на месте.
Источники: _ideas/*.json, assets/fate-data.js. Запуск: python3 _ideas/build_roadmap.py"""
import html
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
E = html.escape

ideas = {}
for f in sorted((ROOT / "_ideas").glob("*.json")):
    for it in json.loads(f.read_text(encoding="utf-8")):
        ideas[it["id"]] = it
fate = json.loads((ROOT / "assets" / "fate-data.js").read_text(encoding="utf-8").split("=", 1)[1].strip().rstrip(";"))

LENS = {
    "A1": "Стройка и рост города", "A2": "Набеги и розыск", "A3": "Война и армия", "UX": "Управление и интерфейс",
    "VIS": "Красота и звук", "WLD": "Мир и враги", "PAC": "Ритм партии и истории", "CUT": "Уборка и упрощение",
}
LENS_ORDER = ["A1", "UX", "CUT", "A2", "WLD", "A3", "VIS", "PAC"]

def prefix(i):
    return i.split("-")[0]

dups_by = {}
for i, v in fate.items():
    if v["s"] == "dup":
        dups_by.setdefault(v.get("by", ""), []).append(i)

# ------------------------------------------------------------ решения Р1–Р15 (берём из backbone.html) и привязка идей
import re

STEP_ORDER = ["0", "1", "2", "3а", "3б", "4", "5"]
BACKBONE = (ROOT / "backbone.html").read_text(encoding="utf-8")
ANCHORED = {i for i, v in fate.items() if v["s"] != "dup"}

def relink(s):
    """Ссылки на идеи внутри роадмапа ведут на якоря этой же страницы."""
    return re.sub(r'ideas\.html#([A-Z0-9]+-\d+)', lambda m: ('#' + m.group(1)) if m.group(1) in ANCHORED else m.group(0), s)

DEC = {}
for m in re.finditer(r'<details class="idea" id="r(\d+)"><summary><span class="iid">[^<]*</span><span>(.*?)</span>.*?<div class="body">(.*?)</div></details>', BACKBONE, re.S):
    num = int(m.group(1))
    body = m.group(3)
    rec = re.search(r'<b>Рекомендация:</b>\s*(.*?)(?:<b>Зависят|</p>)', body, re.S)
    DEC["Р%d" % num] = dict(anchor="r%d" % num, title=re.sub(r'<[^>]+>', '', m.group(2)), body=relink(body),
                            rec=relink(rec.group(1).strip()) if rec else "смотрите таблицу вариантов внутри решения")
assert len(DEC) == 15, "не найдены все 15 решений в backbone.html: %d" % len(DEC)
DEC["ПАЛИТРА"] = dict(anchor="r-palette", title="Пресет красок по умолчанию",
    body="<p>Сейчас по умолчанию пресет «тёплая плёнка» (<code>warm_film</code>, насыщенность 0,86): он «съедает» краски. Есть яркий «героический» (<code>heroic_bright</code>, 1,06). В плане атмосферы вы просили оба и переключатель.</p><table><thead><tr><th>Вариант</th><th>Суть</th></tr></thead><tbody><tr><td>(а) Оставить «тёплую плёнку»</td><td>Кинематографично, но серовато</td></tr><tr><td>(б) «Героический» по умолчанию, «плёнка» в настройках</td><td>Ярче и красочнее сразу</td></tr></tbody></table>",
    rec="(б): ярче по умолчанию и переключатель в настройках.")
DEC["МАШИНЫ"] = dict(anchor="r-machines", title="Орочьи машины позже: этап «Война» (MVP:221)",
    body="<p>Сейчас лагерь орков «учит технологии сам»: таран и мантелет с уровня 2 (около 20-го дня), катапульта с уровня 3. Из-за этого машины появляются в набегах этапа 2. По концепции они должны прийти только в этапе «Война». Это пересматривает ваше решение MVP:221 и поправляет метрику P12 бот-аудита.</p><table><thead><tr><th>Вариант</th><th>Суть</th></tr></thead><tbody><tr><td>(а) Как сейчас</td><td>Машины в набегах с ~20-го дня</td></tr><tr><td>(б) Машины только на ступени «штурм» и в этапе «Война»</td><td>Малые набеги остаются простыми; нужен перенос порогов в данных</td></tr></tbody></table>",
    rec="(б).")

MANUAL_R = {
    "VIS-08": ["Р11"], "VIS-03": ["ПАЛИТРА"], "UX-01": ["Р8"], "VIS-21": ["Р10"], "CUT-20": ["Р15"], "CUT-29": ["Р2"],
    "A3-06": ["Р12"], "CUT-22": ["МАШИНЫ"], "A2-02": ["Р5"], "CUT-21": ["Р5"], "A1-12": ["Р4"], "A1-09": ["Р4"], "PAC-34": ["Р4"],
    "A1-18": ["Р7"], "A1-14": ["Р7"], "WLD-15": ["Р6"], "WLD-04": ["Р14"], "A3-22": ["Р1"], "UX-22": ["Р15"],
}
IDEA_R = {}
for i, v in fate.items():
    if v.get("r"):
        IDEA_R.setdefault(i, []).append(v["r"])
for i, rs in MANUAL_R.items():
    for r in rs:
        if r not in IDEA_R.setdefault(i, []):
            IDEA_R[i].append(r)
for i, rs in IDEA_R.items():
    for r in rs:
        assert r in DEC, "неизвестное решение %s у %s" % (r, i)
R_IDEAS = {}
for i, rs in IDEA_R.items():
    for r in rs:
        R_IDEAS.setdefault(r, []).append(i)

def r_links(i):
    return ", ".join('<a href="#%s">%s</a>' % (DEC[r]["anchor"], E(r)) for r in IDEA_R.get(i, []))

def earliest_step(r):
    steps = [fate[i].get("step", "") for i in R_IDEAS.get(r, []) if fate[i].get("step", "") in STEP_ORDER]
    return min(steps, key=STEP_ORDER.index) if steps else ""

ACT = {"1": ("Стройка", "a1"), "2": ("Набеги", "a2"), "3": ("Война", "a3"), "all": ("Все этапы", "all")}
COSTN = {"S": "малая", "M": "средняя", "L": "большая", "XL": "очень большая"}

def meter(n, cls=""):
    n = int(n)
    return '<span class="meter %s">' % cls + "".join('<i class="on"></i>' if k < n else "<i></i>" for k in range(5)) + "</span>"

def idea_block(i, role):
    it = ideas[i]
    f = fate[i]
    a = ACT.get(str(it["act"]), ACT["all"])
    badges = '<span class="tag %s">%s</span> <span class="tag cost">работа: %s</span>' % (a[1], a[0], COSTN.get(it["cost"], it["cost"]))
    if it.get("pick"):
        badges += ' <span class="tag pick">лучшая</span>'
    if it.get("bold"):
        badges += ' <span class="tag bold">смелая</span>'
    for r in IDEA_R.get(i, []):
        badges += ' <a class="tag pick" href="#%s" onclick="event.stopPropagation()">%s %s</a>' % (DEC[r]["anchor"], "ждёт решения" if f["s"] == "decision" else "нужно решение", E(r))
    body = []
    body.append("<dl>")
    body.append("<dt>Что меняется для игрока</dt><dd>%s</dd>" % E(it["summary"]))
    body.append("<dt>Как это сделаем</dt><dd>%s</dd>" % E(it["how"]))
    body.append("<dt>Зачем</dt><dd>%s</dd>" % E(it["why"]))
    if it.get("removes") and it["removes"].strip().lower() not in ("ничего", "ничего."):
        body.append("<dt>Что убирает или заменяет</dt><dd>%s</dd>" % E(it["removes"]))
    if it.get("deps"):
        body.append("<dt>Зависит от</dt><dd>%s</dd>" % E("; ".join(str(x) for x in it["deps"])))
    body.append("<dt>Оценка</dt><dd>польза для концепции %s · риск %s · работа: %s</dd>" % (meter(it["impact"]), meter(it["risk"], "r"), COSTN.get(it["cost"], it["cost"])))
    if it.get("touches"):
        body.append("<dt>Что затрагивает</dt><dd>%s</dd>" % ", ".join("<code>%s</code>" % E(str(t)) for t in it["touches"]))
    body.append("<dt>Решение по ней</dt><dd>%s</dd>" % E(f.get("why", "")))
    if IDEA_R.get(i):
        body.append("<dt>Зависит от вашего решения</dt><dd>%s (раскрыто в разделе «Решения» на этой странице)</dd>" % r_links(i))
    ds = dups_by.get(i, [])
    if ds:
        inner = "".join(
            '<details class="sub"><summary><span class="iid">%s</span> %s</summary><p>%s</p><p class="muted small">Как: %s</p></details>'
            % (E(d), E(ideas[d]["title"]), E(ideas[d]["summary"]), E(ideas[d]["how"])) for d in ds)
        body.append("<dt>Сюда же сведены (та же идея под другим номером)</dt><dd>%s</dd>" % inner)
    body.append("</dl>")
    return ('<details class="idea" id="%s"><summary><span class="iid">%s</span><span>%s</span><span>%s</span></summary><div class="body">%s</div></details>'
            % (E(i), E(i), E(it["title"]), badges, "".join(body)))

def group_blocks(ids, role):
    out = []
    for p in LENS_ORDER:
        sel = sorted(i for i in ids if prefix(i) == p)
        if not sel:
            continue
        out.append('<h4 class="grp">%s <span class="dim">· %d</span></h4>' % (E(LENS[p]), len(sel)))
        out.extend(idea_block(i, role) for i in sel)
    return "".join(out)

# ------------------------------------------------------------------ тексты шагов (вручную)
STEPS = [
 dict(id="0", title="Подготовка", cls="gold", size="самый малый шаг",
  goal="Получить честную точку отсчёта и зелёную основу, на которой можно безопасно менять игру.",
  gives=["Свежие замеры ботов на карте 2048: сколько дней до деревни и города, сколько жителей стоят без дела, сколько первых набегов отбито.",
         "Починенные красные проверки (22 теста повторов и 3 сценария ботов) и закоммиченный редизайн интерфейса отдельным коммитом.",
         "Один файл с новой концепцией вместо устаревших MVP.md и ROADMAP (около 40 устаревших мест).",
         "Ваши четыре решения, без которых нельзя начать следующий шаг."],
  service=["Снять прогон ботов на 2048 и записать «как сейчас» в документ.",
           "Починить 22 красных теста повторов (хэш контента изменился из-за правок боя) и 3 бот-сценария, не ослабляя пороги.",
           "Закоммитить редизайн UI v2 отдельным коммитом, чтобы следующие проверки видели только свои изменения.",
           "Создать <code>docs/CONCEPT.md</code> с тремя этапами игры и пометками [решено] / [предложение] / [открыто]; закрыть пропущенный ADR 0036.",
           "Зафиксировать решения в <code>gdd-change-proposals.md</code> и <code>open-questions.md</code> по правилам CLAUDE.md."],
  decide=[("Р4", "Ратуша без славы вождя?", "Советую «да»: иначе стройка зависит от войны. Нужно к шагу 1."),
          ("Р5", "Убрать автооткрытие лагеря и кнопку «Ответный поход»?", "Советую «да», но только вместе с «Пойти по следу» (шаг 1). Иначе кнопка останется и вернёт отказ."),
          ("Р2", "Сбросить старые форматы сохранений до релиза?", "Советую «да»: 24 миграции и 25 эталонных сохранений мешают каждой вещи. Нужно к шагу 2."),
          ("Р1", "Армия: город на 500 жителей или рекрутский набор?", "Советую рекрутов (4Б). Нужно к шагу 4, но лучше ответить сразу.")],
  look=["Сыграйте 30 минут на карте 2048 и запишите: сколько ждали, где не поняли, что бесило.",
        "Вспомните, какие экраны смотрели, какие ни разу не открыли."],
  clarify=["На какой карте и с какими привычками вы играете (ставите ли «хочу N», открываете ли сундуки)?",
           "Какие из уже сделанных систем вам жалко вырезать (позже, в шаге 2)?"],
  accept=["Замер ботов снят и записан в документ.", "Все тесты зелёные.", "Файл концепции создан и принят вами."]),
 dict(id="1", title="Быстрая починка", cls="a1", size="малый–средний",
  goal="Убрать главные раздражители правкой чисел и небольших кусков интерфейса, почти без нового кода.",
  gives=["Первые 14 дней партии перестают быть ожиданием: дерево и камень добываются сами, мастерские сами берут работника.",
         "Ратуша больше не требует военной славы: рост города не зависит от набегов.",
         "Лагерь после набега не открывается сам; вместо «Ответного похода» есть «Пойти по следу» (простая версия).",
         "Над зданиями значки «стоит, нет работника, нет сырья»; скорость ×8 и «ждать до…».",
         "«Доверить командиру» в бою, без английских надписей в арте, тряска и надписи «ВОРОТА ПАЛИ»."],
  service=["Снять «после» теми же ботами, что в шаге 0, и сравнить: дни до деревни и города, простой жителей, дерево у бота-новичка.",
           "Поправить бот-аудит там, где он прямо требует старого поведения (автооткрытие лагеря)."],
  decide=[("Р4, Р5", "Нужны именно здесь", "Без Р4 нельзя снять славу у ратуши, без Р5 нельзя снять автооткрытие.")],
  look=["Первые 15 игровых дней на ×1 и на ×8: идёт ли дерево, ждёте ли вы без дела?",
        "Строится ли ратуша II без набега?",
        "После первого набега: нет ли кнопки «Ответный поход», как работает «Пойти по следу», сколько реальных минут уходит?",
        "Читаются ли значки над зданиями, не мешают ли?"],
  clarify=["Сколько ожидания вы терпите: подходит ли «пара дней» на ×1 (≈ 30 минут) или нужен ×4 по умолчанию?",
           "Хватает ли простого «Пойти по следу» или уже хочется полного розыска (шаг 3б)?"],
  accept=["Бот-новичок держит больше 100 дерева на дни 5–13 (сейчас 1–46).", "Ратуша II строится без набега и без славы.",
          "Лагерь не открывается сам; «Пойти по следу» завершается за 12–32 минуты на ×1.", "Первых набегов отбито не меньше, чем раньше."]),
 dict(id="2", title="Уборка", cls="cut", size="средний",
  goal="Выкинуть лишнее и дублирующее, чтобы игру было проще понять и дальше развивать (средняя уборка, вариант Б).",
  gives=["Одна ручка «держать N» на товар вместо четырёх регуляторов производства.",
         "Три окна вместо пяти хабов и 18 клавиш с одним смыслом в городе (сейчас 44).",
         "Исчезают системы со слабой отдачей: грамоты, ковка вещей, стрелы из досок, порча еды, помощь союзника и др.",
         "Сброс формата сохранений: 24 миграции уходят.",
         "Проверка ботами вместо 45 минут занимает около 5."],
  service=["Составить финальный список вырезаемого и показать вам до удаления.",
           "Для каждой вырезки: флаг в данных, миграция (пока формат не сброшен), порядок.",
           "Новый бот-аудит из пяти метрик и около 15 ботов вместо 57."],
  decide=[("Р3", "Один стиль интерфейса или два?", "Решение владельца 28.11 было «Хрусталь + Пергамент». Советую «Хрусталь» для панелей, «Пергамент» только для бумаги."),
          ("Р2", "Сброс формата сохранений", "Должен быть решён до начала шага.")],
  look=["Список того, что исчезает: пройдитесь и вычеркните то, что жалко.",
        "Три окна и 18 клавиш: хватает ли, находите ли всё без справки?",
        "Игра в целом: стало ли проще, не стало ли беднее?"],
  clarify=["Какие вырезки вы не принимаете (например аванпост с конвоем, указы, часовня)?",
           "Нужен ли мягкий вариант (А): всё вырезать, но сохранить миграции?"],
  accept=["Быстрый бот-аудит идёт не дольше 5 минут.", "Игровых команд около 45 (было 70).", "Окон три, клавиш в городе 18.", "Новичок делает типовые действия в 5 кликов или меньше."]),
 dict(id="3а", title="Живой город", cls="a1", size="большой, много рисунков",
  goal="Город перестаёт быть «коробкой из четырёх стен»: растёт от достатка, имеет улицы, площадь, дворы и разные дома.",
  gives=["Рост от «Достатка» (сытость, жильё, дороги, ремёсла), а не от славы.",
         "«Староста» ведёт рутину; любую вещь можно закрепить вручную.",
         "Дороги прокладываете вы, есть площадь с колодцем и рынком, дворы заполняются сами.",
         "Три вида домов, обновление города при смене эпохи, стена одним жестом, посад за стеной."],
  service=["Стенд производительности: город на 250 жителей не должен превышать 8 мс на тик.",
           "Свежий замер простоя жителей и темпа роста ботами."],
  decide=[("Р7", "Дороги от игрока и кварталы", "Дороги да (пересматривает решение a6); кварталы только как мягкие бонусы слобод позже, не принудительные (a8 остаётся).")],
  look=["Город на 12, 100 и 250 жителях: перестал ли быть коробкой?",
        "Староста: не отнимает ли контроль, понятно ли, что он делает?",
        "Посад: хочется ли строить за стеной, понятен ли риск?"],
  clarify=["Нужны ли вам просьбы горожан в полном виде или хватит трёх простых?",
           "Какие из дорогих частей (слободы, мосты, мельницы) вам важны именно сейчас?"],
  accept=["Бот-новичок доходит до города без набега.", "Простой жителей меньше 30 %.", "Город на 250 жителях держит тик ≤ 8 мс.", "На скриншоте города видны улицы, площадь, дворы."]),
 dict(id="3б", title="Розыск", cls="a2", size="большой",
  goal="Ваша идея в полном виде: набег оставляет следы, разведчик идёт по ним и сам находит лагерь, а не нажатием кнопки.",
  gives=["Налётчики оставляют следы на карте: тропа, привал, брошенная вещь; следы остывают.",
         "Разведчик виден на карте, раскрывает туман, раз в игровой час «читает след»: может потерять, кружить, нарваться на засаду.",
         "Круг поиска, допрос пленных, имена и гербы кланов, передовая стоянка набега как цель этапа 2.",
         "Нападения растут ступенями: кража, налёт, набег, штурм; машины только на последней."],
  service=["Смоделировать поиск на ботах: доля успеха, время, тупики.", "Новые блоки сохранения (после сброса формата это дёшево)."],
  decide=[("Р8", "Герой в осаде и в розыске: вождь-знамя или аватар?", "Влияет на «вождь идёт по следу сам» и «вождь бьётся в малых нападениях».")],
  look=["Пройдите расследование три раза: интересно или «длинная кнопка»?", "Есть ли ощущение, что нашли сами?", "Застреваете ли вы, когда след потерян?"],
  clarify=["Допрос пленных и доска улик уже входят в основу шага. Нужны ли вам ложные следы, засады и выбор «кого послать» (они в добавках) сразу или позже?", "Не хотите ли, чтобы розыск был опциональным (быстрый путь рядом)?"],
  accept=["Свежий след приводит к стоянке в 90 % и больше за 11–16 минут на ×1.", "Нет тупиков: через 72 игровых часа округа известна всегда.", "Тик на карте 2048 не просел.", "Набеги и розыск не ломают друг друга."]),
 dict(id="4", title="Большая армия", cls="a3", size="самый большой, самый рискованный",
  goal="Большая красивая война: армия 150–240, поход виден на карте, осадные дни, обоз и еда, нападения-кампании.",
  gives=["Война приходит, когда город готов, а не по календарю.", "Полки по 24 (рекрутский набор), поход виден на карте колонной под знаменем.",
         "Обоз и еда, осадные дни, штурм, зал вождя, «взять» лагерь как форпост.", "Управление армией в четыре жеста, «Доверить командиру», раненые и именные полки.",
         "Красота боя: цвета полков, знамёна, следы на земле, траектории катапульт."],
  service=["Стенд производительности «200 на 150» в бюджете 8 мс.", "Пересоздать эталоны, переписать пороги бот-аудита под новую схему.",
           "Поправить бот-аудит P12, который требует ранние машины орков."],
  decide=[("Р1", "Рекруты (4Б) или город на 500 (4А)", "Советую 4Б, расширять до 4А, если стенд выдержит."), ("Р6", "Люди нападают?", "Пересматривает решение MVP e5; без этого осадные лагеря людей не делаем."),
          ("Р8", "Герой в осаде", "Вождь-знамя на командном пункте или аватар."), ("Р9", "Ночь и огонь", "Нужны для ночных вылазок и огня на осаде."),
          ("Р12", "Потолок армии", "Нужен для катапульты, Орды и похода."), ("Р15", "Малый набег без режима боя", "Пересматривает OD-E01.")],
  look=["Масштаб боя на 200 бойцов: читается ли, красиво ли?", "Поход на карте: видна ли колонна, понятен ли обоз?", "Осадные дни: понятно ли, что происходит с гарнизоном?",
        "Управление: хватает ли четырёх жестов?", "Хватает ли тика на 200 против 150?"],
  clarify=["Нужен ли огонь в этой итерации?", "Как вы относитесь к тому, что орочьи машины уходят в этот этап (пересматривает MVP:221)?"],
  accept=["Полный план берёт крепость, лобовой штурм без машин нет.", "Оборона отбивает не меньше 70 %.", "Тик ≤ 8 мс на 200 против 150.", "Великая Орда не меньше 20 бойцов; катапульта в поход доезжает."]),
 dict(id="5", title="Глубина", cls="wld", size="средний, по частям",
  goal="Дать игре причину играть дольше: враги с лицом, структура партии, события и финалы.",
  gives=["Кланы орков с именами и причиной набега (голод, месть, амбиции); больше лагерей на карте.", "Дипломатия одной карточкой, курултай вместо таймера Орды.",
         "Три главы летописи и четыре времени года со своей работой.", "События с выбором, поражение «Пепелище» вместо отката −50 %, три концовки."],
  service=["Слить две колоды событий (враги и главы) в одну.", "Новые потоки случайности одной волной."],
  decide=[("Р10, Р11, Р13", "Кровь, музыка, ИИ-арт", "Музыка и обложка зависят от вашей политики по ИИ-генерации и CC0.")],
  look=["Различимы ли кланы по облику и поведению?", "Не завалили ли события игрока письмами?", "Есть ли у партии начало, середина, конец?"],
  clarify=["Что из «глубины» брать первым: кланы, главы или события?"],
  accept=["Нет 14-дневных пустот в ритме партии.", "Три концовки достижимы.", "Письма не перекрывают панели."]),
]

step_ids = {s["id"] for s in STEPS}

def step_of(i):
    return fate[i].get("step", "")

def ids_for(step, kind):
    return sorted(i for i, v in fate.items() if v["s"] == kind and v.get("step", "") == step)

parts = []
P = parts.append
P("""<!doctype html>
<html lang="ru">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>Роадмап · Летопись рода</title>
<link rel="stylesheet" href="assets/style.css">
<style>
.rm-step { margin: 34px 0; border: 1px solid var(--line2); border-radius: 16px; background: var(--bg2); overflow: hidden; }
.rm-step > .hd { padding: 16px 22px; background: var(--panel2); display: flex; flex-wrap: wrap; gap: 6px 16px; align-items: baseline; }
.rm-step > .hd .no { font-size: 2.2rem; font-weight: 700; color: var(--gold2); min-width: 48px; }
.rm-step > .hd h2 { margin: 0; border: 0; padding: 0; }
.rm-step > .hd .sz { margin-left: auto; color: var(--muted); font-size: .9rem; }
.rm-step .in { padding: 8px 22px 22px; }
.rm-box { border-left: 4px solid var(--line2); background: var(--panel); border-radius: 0 10px 10px 0; padding: 10px 16px; margin: 12px 0; }
.rm-box.give { border-color: var(--good); } .rm-box.ask { border-color: var(--gold); } .rm-box.look { border-color: var(--info); } .rm-box.acc { border-color: var(--a3); }
.rm-box h4 { margin: 0 0 4px; } .rm-box ul { margin: 4px 0; }
.grp { margin: 22px 0 6px; padding-bottom: 4px; border-bottom: 1px dashed var(--line2); color: var(--gold2); }
.idea > summary { grid-template-columns: 72px 1fr auto; }
.idea dl { display: block; margin: 8px 0 0; } .idea dt { margin-top: 10px; color: var(--gold); font-size: .8rem; text-transform: uppercase; letter-spacing: .06em; } .idea dd { margin: 2px 0 0; }
details.sub { background: rgba(255,255,255,.04); border: 1px solid var(--line); border-radius: 8px; margin: 6px 0; padding: 6px 12px; } details.sub summary { cursor: pointer; }
.ctl { display: flex; flex-wrap: wrap; gap: 8px; margin: 10px 0; align-items: center; } .ctl button, .ctl input { background: var(--panel2); color: var(--text); border: 1px solid var(--line2); border-radius: 8px; padding: 6px 12px; font: inherit; cursor: pointer; } .ctl input { cursor: text; min-width: 260px; }
.rm-stop { border: 2px dashed var(--gold); border-radius: 14px; padding: 16px 22px; margin: 26px 0; background: rgba(226,185,92,.07); }
.rm-dir { display: grid; grid-template-columns: repeat(2, 1fr); gap: 14px; } @media (max-width:900px){ .rm-dir { grid-template-columns: 1fr; } }
</style>
</head>
<body data-page="roadmap">
<main class="wrap">
""")

# ------------------------------------------------------------ шапка и обзор
n = {k: sum(1 for v in fate.values() if v["s"] == k) for k in ("core", "extra", "dup", "later", "decision", "skip")}
P("""<div class="hero">
  <div class="eyebrow">Роадмап</div>
  <h1>Полный план развития игры: шаг за шагом</h1>
  <div class="motto">Каждый шаг: цель, что даёт, что решить, что посмотреть глазами, чем принимаем. Каждая идея раскрывается прямо здесь.</div>
  <p class="lead">Основа плана (шаги 0–5) даёт большой прирост играбельности. Всё остальное: добавки, запас, решения, которые ждут вас, и направления развития, собрано ниже, чтобы после основы мы провели большой аудит и выбрали, что делать дальше.</p>
  <div class="stats">
    <div class="stat"><b>%d</b><span>идей в основе плана</span></div>
    <div class="stat"><b>%d</b><span>добавок (по желанию)</span></div>
    <div class="stat"><b>%d</b><span>ждут вашего решения</span></div>
    <div class="stat"><b>%d</b><span>в запасе на потом</span></div>
    <div class="stat"><b>%d</b><span>не берём</span></div>
    <div class="stat"><b>%d</b><span>дубли (сведены в основные)</span></div>
  </div>
</div>
""" % (n["core"], n["extra"], n["decision"], n["later"], n["skip"], n["dup"]))

P("""<div class="callout bad"><b>Про сроки.</b>Здесь нет недель и месяцев. Размер шага указан словами («малый», «большой»), потому что реальный темп определяют число волн, долгие проверки и ваши остановки между шагами. Подробности: <a href="plan.html">План по шагам</a>.</div>
<div class="callout"><b>Как мы будем работать на каждом шаге.</b>
<ol><li>Я делаю шаг волнами (одна волна — законченный кусок с тестами).</li>
<li>В конце шага я показываю результат: снимки, цифры ботов, список изменённого.</li>
<li><b>Остановка:</b> вы смотрите глазами по списку «Что посмотреть», отвечаете на «Что решить» и «Что уточнить».</li>
<li>Если шаг принят по критериям, идём дальше; если нет, исправляем.</li>
<li>После основы плана большой аудит вместе: что взять из добавок, запаса и ждущих решений.</li></ol></div>
""")

P("<h2>Карта шагов</h2><div class=\"scroll\"><table><thead><tr><th>Шаг</th><th>Название</th><th>Размер</th><th>Идей в основе</th><th>Добавок</th><th>Ждут решения</th><th>Что даёт</th></tr></thead><tbody>")
for s in STEPS:
    P('<tr><td><b>%s</b></td><td><a href="#step-%s">%s</a></td><td>%s</td><td class="n">%d</td><td class="n">%d</td><td class="n">%d</td><td>%s</td></tr>' % (
        s["id"], s["id"], E(s["title"]), E(s["size"]), len(ids_for(s["id"], "core")), len(ids_for(s["id"], "extra")), len(ids_for(s["id"], "decision")), E(s["goal"])))
P("</tbody></table></div>")

P('<h2 id="decisions">Решения: что нужно решить и когда</h2><p>Каждое решение раскрывается: варианты, плюсы и минусы, моя рекомендация. Рядом указано, к какому шагу решение нужно впервые и какие идеи от него зависят. Три срочных: Р2, Р4, Р5.</p>')
P('<div class="scroll"><table><thead><tr><th>Решение</th><th>Вопрос</th><th>Моя рекомендация</th><th>Нужно к шагу</th><th>Идей зависит</th></tr></thead><tbody>')
for r in sorted(DEC, key=lambda r_: (0, int(re.match(r"Р(\d+)", r_).group(1))) if re.match(r"Р(\d+)", r_) else (1, r_)):
    d = DEC[r]
    e = earliest_step(r) or ("0" if r in ("Р1", "Р2", "Р4", "Р5", "Р14") else "—")
    P('<tr><td><a href="#%s"><b>%s</b></a></td><td>%s</td><td>%s</td><td>%s</td><td class="n">%d</td></tr>' % (d["anchor"], E(r), E(d["title"]), d["rec"], E(e), len(R_IDEAS.get(r, []))))
P("</tbody></table></div>")
for r in sorted(DEC, key=lambda r_: (0, int(re.match(r"Р(\d+)", r_).group(1))) if re.match(r"Р(\d+)", r_) else (1, r_)):
    d = DEC[r]
    ids_ = sorted(R_IDEAS.get(r, []))
    ilist = ""
    if ids_:
        ilist = '<p><b>Идеи, которые от этого зависят:</b> %s</p>' % ", ".join('<a href="#%s">%s</a> <span class="dim">(%s, шаг %s)</span>' % (x, x, {"core": "основа", "extra": "добавка", "decision": "ждёт решения", "later": "запас"}.get(fate[x]["s"], fate[x]["s"]), E(fate[x].get("step", "—") or "—")) for x in ids_)
    P('<details class="idea" id="%s"><summary><span class="iid">%s</span><span>%s</span><span><span class="tag pick">нужно к шагу %s</span></span></summary><div class="body">%s%s</div></details>' % (
        d["anchor"], E(r), E(d["title"]), E(earliest_step(r) or ("0" if r in ("Р1", "Р2", "Р4", "Р5", "Р14") else "—")), d["body"], ilist))

P("""<div class="ctl"><input id="rm-q" type="search" placeholder="Поиск по идеям: слово, номер, например A2-02 или «след»"><button id="rm-open">Раскрыть всё видимое</button><button id="rm-close">Свернуть всё</button><span id="rm-cnt" class="muted small"></span></div>
<p class="small muted">Обозначения: <span class="tag pick">лучшая</span> — отмечена как одна из лучших в своей группе; <span class="tag bold">смелая</span> — меняет привычные решения проекта; «работа» — малая, средняя, большая, очень большая. Номера вроде A2-02 — идентификаторы идей, их можно искать.</p>
""")

# ------------------------------------------------------------ шаги
for s in STEPS:
    sid = s["id"]
    P('<section class="rm-step" id="step-%s"><div class="hd"><span class="no">%s</span><h2>%s</h2><span class="sz">размер: %s</span></div><div class="in">' % (sid, sid, E(s["title"]), E(s["size"])))
    P('<p class="lead">%s</p>' % E(s["goal"]))
    P('<div class="rm-box give"><h4>Что это даёт</h4><ul>%s</ul></div>' % "".join("<li>%s</li>" % E(x) for x in s["gives"]))
    if s["service"]:
        P('<div class="rm-box"><h4>Служебные работы шага (без идей из каталога)</h4><ul>%s</ul></div>' % "".join("<li>%s</li>" % x for x in s["service"]))
    need = {}
    for r, idset in R_IDEAS.items():
        here = sorted(x for x in idset if fate[x].get("step", "") == sid)
        if here:
            need[r] = here
    if sid == "0":
        for r in ("Р1", "Р2", "Р4", "Р5", "Р14"):
            need.setdefault(r, [])
    def rkey(r):
        m_ = re.match(r"Р(\d+)", r)
        return (0, int(m_.group(1))) if m_ else (1, r)
    lis = []
    for r in sorted(need, key=rkey):
        d = DEC[r]
        e = earliest_step(r)
        when = ""
        if sid == "0" and e:
            when = " <span class=\"tag cost\">нужно к шагу %s</span>" % E(e)
        elif sid == "0":
            when = " <span class=\"tag cost\">лучше решить сразу</span>"
        elif e and e != sid and STEP_ORDER.index(e) < STEP_ORDER.index(sid):
            when = " <span class=\"tag cost\">было нужно уже к шагу %s</span>" % E(e)
        deps = ""
        if need[r]:
            deps = '<br><span class="small">Влияет на идеи этого шага: %s</span>' % ", ".join('<a href="#%s">%s</a>' % (x, x) for x in need[r])
        lis.append('<li><a href="#%s"><b>%s. %s</b></a>%s<br><span class="muted">Рекомендация: %s</span>%s</li>' % (d["anchor"], E(r), E(d["title"]), when, d["rec"], deps))
    P('<div class="rm-box ask"><h4>Что решить</h4><p class="small muted">Нажмите на решение: на этой странице раскроются варианты и последствия.</p><ul>%s</ul></div>' % "".join(lis))
    P('<div class="rm-box look"><h4>Что посмотреть глазами на остановке</h4><ul>%s</ul></div>' % "".join("<li>%s</li>" % E(x) for x in s["look"]))
    P('<div class="rm-box ask"><h4>Что уточнить или предложить</h4><ul>%s</ul></div>' % "".join("<li>%s</li>" % E(x) for x in s["clarify"]))
    P('<div class="rm-box acc"><h4>Шаг принят, если</h4><ul>%s</ul></div>' % "".join("<li>%s</li>" % E(x) for x in s["accept"]))
    core = ids_for(sid, "core")
    P('<h3>Идеи основы шага (%d)</h3>' % len(core))
    P(group_blocks(core, "core"))
    dec = ids_for(sid, "decision")
    if dec:
        P('<h3>Ждут вашего решения: войдут в шаг, если ответите «да» (%d)</h3>' % len(dec))
        P(group_blocks(dec, "decision"))
    ex = ids_for(sid, "extra")
    if ex:
        P('<h3>Добавки к шагу: по желанию, вне основного объёма (%d)</h3>' % len(ex))
        P(group_blocks(ex, "extra"))
    P("</div></section>")

# ------------------------------------------------------------ остановка
P("""<section class="rm-stop" id="audit"><h2 style="border:0;margin-top:0">Большая остановка: аудит с вами после основы</h2>
<p>Это место, где вы просили остановиться. После шагов 0–5 (или после шага 4, если шаг 5 вы пропускаете) мы вместе проверяем, что получилось, и решаем, что делать из того, что осталось.</p>
<div class="grid3">
<div class="card"><h4>Что принесу я</h4><ul><li>Свежие замеры ботов на 2048 против замеров шага 0.</li><li>Реальный темп: сколько волн и остановок ушло, пересчёт остальных оценок.</li><li>Повторный аудит 97 систем против фактического состояния.</li><li>Список того, что не получилось или отложено.</li></ul></div>
<div class="card"><h4>Что принесёте вы</h4><ul><li>Впечатления от игры по спискам «Что посмотреть» каждого шага.</li><li>Где стало скучно, где непонятно, где красиво.</li><li>Ответы на накопившиеся «Что уточнить».</li></ul></div>
<div class="card"><h4>Что решим вместе</h4><ul><li>Какие добавки, идеи из запаса и ждущие решения берём дальше.</li><li>Выбираем из «направлений развития» ниже.</li><li>Получаем новый план и новую оценку.</li></ul></div>
</div></section>
""")

# ------------------------------------------------------------ направления
P("""<h2 id="dirs">Направления развития после основы</h2>
<p>Это крупные ходы, которые не входят в основу, но могут стать следующим этапом. У каждого указаны идеи (кликните номер, чтобы открыть описание) и страница подробного сценария.</p>
<div class="rm-dir">
<div class="card a3"><h4>Полная «Большая армия» (город на 500 жителей, полк в Core)</h4><p>Вариант 4А вместо рекрутов, «вызов вождю» (игрок сам открывает большую войну), полевые бои армий, союзный полк. Городовой полк и крылья армии уже входят в основу шага 4. Идеи: <a href="#A3-23">A3-23</a>, <a href="#A3-02">A3-02</a>, <a href="#A3-18">A3-18</a>, <a href="#A3-32">A3-32</a>. Подробно: <a href="s4-commander.html">сценарий «Большая армия»</a>.</p></div>
<div class="card wld"><h4>Полный «Мир»: города как города, войны ИИ</h4><p>Генератор планировки поселений, рост модулями, города-государства людей, войны ИИ между собой, экспансия. Идеи: <a href="#WLD-06">WLD-06</a>, <a href="#WLD-07">WLD-07</a>, <a href="#WLD-14">WLD-14</a>, <a href="#WLD-23">WLD-23</a>, <a href="#WLD-25">WLD-25</a>. Подробно: <a href="s5-world.html">«Враги с лицом»</a>.</p></div>
<div class="card cut"><h4>Радикальное «Минимум»</h4><p>Вырезать ещё больше и оставить только то, что служит трём этапам. Идея: <a href="#CUT-40">CUT-40</a> (бот-аудит из пяти метрик уже входит в основу шага 2). Подробно: <a href="s7-simple.html">«Упрощение»</a>, варианты В и Г.</p></div>
<div class="card pac"><h4>«Род» и наследие</h4><p>Наследник принимает дело, великая постройка рода, родовая книга. Идеи: <a href="#PAC-19">PAC-19</a>, <a href="#PAC-28">PAC-28</a>. Подробно: <a href="s6-year.html">«Структура партии»</a>.</p></div>
<div class="card vis"><h4>Красота второго уровня</h4><p>Динамическая музыка, ключевой арт, сезоны картиной, погода, ночные сцены. Идеи: <a href="#VIS-35">VIS-35</a>, <a href="#VIS-40">VIS-40</a>, <a href="#VIS-18">VIS-18</a>, <a href="#VIS-19">VIS-19</a>.</p></div>
<div class="card a2"><h4>Расширенный розыск</h4><p>Ложные следы и звериные тропы, выбор «кого послать», письма с выбором от следопыта, соседи-осведомители. Допрос пленных и доска улик уже входят в основу шага 3б. Идеи: <a href="#A2-08">A2-08</a>, <a href="#A2-10">A2-10</a>, <a href="#A2-07">A2-07</a>, <a href="#A2-34">A2-34</a>.</p></div>
</div>
""")

# ------------------------------------------------------------ запас и не берём
later = sorted(i for i, v in fate.items() if v["s"] == "later")
skip = sorted(i for i, v in fate.items() if v["s"] == "skip")
P('<h2 id="later">В запасе: на потом (%d)</h2><p>Хорошие идеи, которые мы осознанно не взяли в основу: либо они дорогие, либо зависят от других, либо не спешат. Их причины написаны в каждой идее.</p>' % len(later))
P(group_blocks(later, "later"))
P('<h2 id="skip">Не берём (%d)</h2><p>Идеи, которые я предлагаю не делать, с причиной. Если не согласны, скажите на аудите.</p>' % len(skip))
P(group_blocks(skip, "skip"))

# ------------------------------------------------------------ дубли (индекс)
P('<h2 id="dups">Дубли: куда сведены (%d)</h2><p>Идеи, которые повторяют уже выбранные. Каждая раскрывается внутри основной идеи, но вот полный список «дубль → основная».</p><div class="scroll"><table><thead><tr><th>Дубль</th><th>Название</th><th>Сведена в</th></tr></thead><tbody>' % n["dup"])
for i in sorted(i for i, v in fate.items() if v["s"] == "dup"):
    by = fate[i].get("by", "")
    P('<tr><td><code>%s</code></td><td>%s</td><td><a href="#%s">%s</a> %s</td></tr>' % (E(i), E(ideas[i]["title"]), E(by), E(by), E(ideas.get(by, {}).get("title", ""))))
P("</tbody></table></div>")

P("""<div class="foot">Страница создана скриптом <code>_ideas/build_roadmap.py</code> из каталога идей и <code>assets/fate-data.js</code>. Размеры шагов относительные, не календарь.</div>
</main>
<script src="assets/nav.js"></script>
<script>
(function(){
  function openFor(id){var el=document.getElementById(id);if(!el)return;var p=el;while(p){if(p.tagName==='DETAILS')p.open=true;p=p.parentElement;}el.scrollIntoView({block:'start'});}
  window.addEventListener('hashchange',function(){openFor(location.hash.slice(1));});
  if(location.hash)setTimeout(function(){openFor(location.hash.slice(1));},50);
  var all=[].slice.call(document.querySelectorAll('details.idea'));
  var q=document.getElementById('rm-q'),cnt=document.getElementById('rm-cnt');
  function flt(){var s=q.value.trim().toLowerCase(),shown=0;all.forEach(function(d){var ok=!s||d.textContent.toLowerCase().indexOf(s)>=0;d.style.display=ok?'':'none';if(ok)shown++;});cnt.textContent=s?('найдено идей: '+shown):'';}
  q.addEventListener('input',flt);
  document.getElementById('rm-open').onclick=function(){var k=0;all.forEach(function(d){if(d.style.display!=='none'){d.open=true;k++;}});cnt.textContent='раскрыто идей: '+k;};
  document.getElementById('rm-close').onclick=function(){document.querySelectorAll('details').forEach(function(d){d.open=false;});};
})();
</script>
</body>
</html>
""")

out = ROOT / "roadmap.html"
full = "".join(parts)
# контроль: «направления развития» не ссылаются на идеи основы, и все ссылки ведут на существующие блоки
dirs_text = full[full.index('id="dirs"'):full.index('id="later"')]
for ref in set(re.findall(r'href="#([A-Z]+-\d+)"', dirs_text)):
    assert ref in ANCHORED, "в направлениях ссылка на несуществующий блок: %s" % ref
    assert fate[ref]["s"] != "core", "в направлениях идея основы: %s" % ref
# контроль: на странице нет сроков в неделях и месяцах
# (внутриигровые «каждые 2 недели» в описаниях идей — не сроки проекта, их не ловим)
bad_time = re.findall(r"(?:≈|около|за|в|на)\s*\d+(?:–\d+)?\s*(?:недел\w*|месяц\w*)", re.sub(r"<[^>]+>", " ", full))
assert not bad_time, "в роадмапе остались сроки: %s" % bad_time[:5]
out.write_text(full, encoding="utf-8")
# контроль: все 318 идей присутствуют
text = out.read_text(encoding="utf-8")
missing = [i for i in ideas if 'id="%s"' % i not in text]
print("written", out.name, len(text) // 1024, "KB; ideas as blocks:", len(ideas) - len(missing), "missing (dups nested):", len(missing))
bad = [i for i in missing if fate[i]["s"] != "dup"]
print("missing non-dup:", bad)
