# Пробное слияние `parallel-fight-visuals` → `iteration-2` (03.12.2026, ночь)

Коротко: слияние готово в отдельной ветке `merge-preview`, коммит **`ac39b780`**. Ветка `iteration-2` не тронута (по-прежнему `f12b07e3`). Конфликт был один, в `locale/strings.csv`, решён без потерь. Сборка без предупреждений, смоук проходит. Красных тестов два, оба не от слияния: один давний (W3A5-1), второй пришёл с последним коммитом второй ветки (`1b4b8599`).

Где лежит: worktree `/Users/krip/Gemini/Games/1/.claude/worktrees/merge-preview`, ветка `merge-preview`. Родители коммита слияния: `f12b07e3` (iteration-2) и `1b4b8599` (parallel-fight-visuals).

## Что входит из второй ветки (12 коммитов, от `4d4609d`)

| Коммит | Что |
|---|---|
| `dc7f37af` | «Доверить командиру» на R, тряска камеры от ударов по зданиям |
| `484f927e` | огонь и дым на развалинах разорённых хижин |
| `e237a6ab` | дым на развалинах не сбрасывается каждый кадр |
| `12f33236` | вести без ложных галочек, тревожные поднимаются в «важное» (UX-16) |
| `d2a570df` | «Улучшить» в карточке здания всегда видна (UX-32) |
| `4a9710b9` | надписи над местом, сцены Рог и Эпоха, значки зданий, ×4 под командиром (UX-21) |
| `40574617` | плашки толпы только у тех, о ком надо знать (UX-37) |
| `981220cb` | шпаргалка клавиш, курсор-глагол, сочность стройки, боевой HUD UI v2, обрушение ворот |
| `f0375f12` | цвета отрядов: туника и знамя (VIS-20) |
| `2866d292` | миникарта как пульт, ПКМ — приказ идти (UX-27, Q19) |
| `8961865f` | вкладка «Управление» в настройках, перепривязка клавиш (UX-04, Q20) |
| `1b4b8599` | живая улица: дети, собака, загоны, тачки (VIS-16, Q21) |

Всего относительно `iteration-2`: 102 файла, +6333 / −122 строки. Вторая ветка не меняла `src/Core`, баланс и эталоны. Из данных она трогала только `data/ui/*.json`, `data/schema/ui_*.schema.json` и `data/art/atlas.json`.

`1b4b8599` появился, пока я делал первую пробу (тогда вершиной был `8961865f`). Пробу я отменил и повторил уже на `1b4b8599`, чтобы коммит слияния был один.

## Файлы, которые правили обе стороны, и как решено

| Файл | Итог | Решение |
|---|---|---|
| `locale/strings.csv` | **конфликт** | Обе стороны дописали свои ключи в одно место конца файла. Оставлены оба блока подряд: сначала ключи iteration-2 (`ui.track.*`, `clan.*`, `letter.track.*`, `ui.newgame.scouting*` и др., 93 строки), потом ключи второй ветки (`ui.battle2.*`, `ui.fx.*`, 87 строк). Дублей ключей нет: проверил `cut -d, -f1 \| sort \| uniq -d`. Единственный «дубль» `{3}"` — хвост многострочного значения, он был и в iteration-2. Правки iteration-2 в старых строках (`ui.hud.speed_tooltip`, `letter.raid_warning.body`, `goal.scout_camp.why`, `ui.hint.raid_result`) сохранены. |
| `tests/Core.Tests/Core.Tests.csproj` | слилось само | Есть обе части: `TrackText.cs` (iteration-2) и `PlateCrowd`, `KeySheet`, `CursorVerb`, `BuildJuice`, `CollapseFx`, `SquadColors`, `MinimapMarks`, `StreetRules`, `SceneAim`, `KeyRebind`, `BattleDelegate`, `DelegateRun`, `HitShake`, `RuinFire`, `BattleCallouts`, `BuildingBadges`. |
| `src/Game/Gameplay/GameRoot.cs` | слилось само | Есть обе правки: «Пойти по следу» и тормоз ×8 (iteration-2), миникарта-приказ и `StreetLife` (вторая). |
| `src/Game/Sim/UserSettings.cs` | слилось само | Есть оба: `WarpBrakeOnConstruction` (iteration-2) и секция `keys` с перепривязкой (вторая). |
| `src/Game/Smoke/MenuSmoke.cs` | слилось само | Есть обе проверки: «Разведка» (iteration-2) и перепривязка клавиш (вторая). |
| `src/Game/Ui/ToastHost.cs` | слилось само | Есть оба: счётчик `ImportantShown` (iteration-2) и место ленты в бою внизу справа, значки по `IconOf` (вторая). Правки не пересекаются по смыслу. |

`SimulationHost.cs`, `src/Game/Cinema/*`, `data/ui/*.json` и атласы правила только вторая ветка, поэтому конфликтов в них нет.

## Что пересоздано

- **Атласы.** PNG взяты из второй ветки (конфликта не было). Потом прогнал `CONFIGURATION=Release tools/artgen.sh`: все атласы и `data/art/atlas.json` вышли побайтно такими же, git изменений не видит.
- **Эталоны.** `UPDATE_GOLDEN=1 tools/test.sh --filter "FullyQualifiedName~Core.Tests.Replay"` (54 теста зелёные) не изменил ни одного файла в `tests/Core.Tests/Golden/`. `contentHash` тот же, хэши подсистем и bot-CSV тоже: вторая ветка не трогала данные, которые входят в хэш. Пересоздавать нечего, в коммите эталонов нет.
- Сверил, что `src/Core`, `tests/Core.Tests/Simulation`, `DelegateScenarioTests.cs`, `Golden` и `data/` (кроме `data/ui`, `data/schema/ui_*`, `data/art`) после слияния побайтно совпадают с `iteration-2`.

## Результаты проверок (на `ac39b780`)

| Проверка | Итог |
|---|---|
| `CONFIGURATION=Release tools/build.sh` | собрано, **0 предупреждений, 0 ошибок** |
| `CONFIGURATION=Release tools/test.sh --filter "Category!=Simulation&Category!=Benchmark"` | **3098 прошли, 1 упал, 6 пропущено** (всего 3105) |
| Simulation: `BotSimulationTests`, `OwnerRequestsEndToEndTests`, `DelegateScenarioTests`, `ForestBalanceTests` | **14 прошли, 1 упал** (всего 15) |
| `tools/smoke.sh` | **OK** |

Первая проба (вершина `8961865f`, без «живой улицы») давала 3095 / 0 / 6 и те же 14 / 1 в Simulation.

## Что красное и почему

1. **`Art.PngContentTests.TheCommittedAtlasesAreCompressed`**. Красный пришёл с `1b4b8599` второй ветки и от слияния не зависит. Коммит добавил новый атлас `src/Game/art/atlas_street.png`, а список атласов в тесте (`AtlasPaths()` в `tests/Core.Tests/Art/PngContentTests.cs`) не дополнил. Этот тест не правила ни одна сторона, так что на самой `1b4b8599` он красный так же. Починка в одну строку: добавить `StreetArt.AtlasPath` в `AtlasPaths()`. Я её **не** делал. Пусть поправит вторая сессия в своей ветке, иначе её будущая правка может столкнуться с моей. В рабочей копии второй сессии сейчас незакоммичены правки `AtlasTests.cs`, но `PngContentTests.cs` среди них нет.
2. **`BotSimulationTests.OrcsRaidTheSettlementOnTheirOwnAndMatchTheGolden(12)`**: «Soldiers were alive at the end of 3 of 8 raids». Давний известный красный (`docs/iteration2/_blockers.md`, W3A5-1 / W3B1-4), нужна перекалибровка сценария S8. Ядро, тесты и данные после слияния те же, что в `iteration-2`, поэтому там он падает точно так же.

## Чего в слиянии НЕТ

- **Q17 «дворы»** (`YardLayer`, `YardRules`, `YardRulesTests`, правки `DecorArt`, `ObjectArt`, `atlas_objects.png`, `SettingsPanel`, `UserSettings`, `MenuSmoke`, `BuildingRenderSmoke` и др.). Это незакоммиченная работа в worktree второй сессии. По данным основного потока, Q17 меняет `contentHash`, так что после её коммита пробу надо повторить и эталоны пересоздать.
- Всё, что вторая сессия закоммитит после `1b4b8599`.
- Сгенерированные Godot `.uid` для девяти новых файлов второй ветки (`BattleDelegate.cs.uid`, `DelegateRun.cs.uid`, `SceneAim.cs.uid`, `CommandMode.Delegate.cs.uid`, `PlateCrowd.cs.uid`, `BattleCallouts.cs.uid`, `BuildingBadges.cs.uid`, `HitShake.cs.uid`, `RuinFire.cs.uid`). Во второй ветке они тоже не закоммичены. Я их не добавлял, чтобы не было конфликта «add/add», когда их закоммитит вторая сессия.

## Как слить утром

Сначала проверить, что ни одна ветка не ушла вперёд:

```
cd /Users/krip/Gemini/Games/1
git log --oneline -1 iteration-2            # должно быть f12b07e3
git log --oneline -1 parallel-fight-visuals # должно быть 1b4b8599
```

**Если обе на месте**, в основном чекауте (там стоит `iteration-2`):

```
cd /Users/krip/Gemini/Games/1
git merge --ff-only merge-preview
```

Потом убрать временный worktree:

```
git worktree remove --force .claude/worktrees/merge-preview
git branch -d merge-preview
```

`--force` нужен из-за симлинка `.tools`, неотслеживаемых `.uid` и артефактов сборки.

Перед `git merge` в основном чекауте посмотрите `git status`. Сейчас там незакоммичены файлы `docs/concept-rework/_coord/*`, `docs/ui-redesign/*` и этот отчёт. Слияние их не трогает (вторая ветка этих путей не меняет), fast-forward пройдёт.

**Если `iteration-2` ушла вперёд**, fast-forward не получится. Тогда пробу надо повторить: удалить worktree и ветку `merge-preview` (команды выше), заново выполнить шаги этой пробы от новой вершины `iteration-2`. Можно и прямо в основном чекауте: `git merge --no-ff parallel-fight-visuals`, конфликт в `strings.csv` решить так же (оба блока), затем build, test, smoke.

**Если вперёд ушла `parallel-fight-visuals`** (например, закоммичен Q17), `merge-preview` можно влить как есть, а новые коммиты второй ветки домержить отдельно. Чище повторить пробу целиком. Для Q17 обязательно `UPDATE_GOLDEN=1` (меняется `contentHash`) и проверка, что `*.hashes.txt` и bot-CSV не поменялись.
