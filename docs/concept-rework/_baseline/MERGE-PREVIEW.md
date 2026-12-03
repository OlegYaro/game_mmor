# Пробное слияние `parallel-fight-visuals` → `iteration-2` (03.12.2026, утро, обновлённая проба)

> **Устарело.** Вместо полного слияния в `iteration-2` слит только шаг 1 (коммиты второй до `4a9710b9`, коммит слияния `476b4dfc`), см. `STEP1-REPORT.md`, раздел «Слияние боя и красоты». Ветку `merge-preview` в `iteration-2` не вливать: остальная работа второй сливается потом заново от `iteration-2`.

Коротко: слияние обновлено до вершины второй ветки **`72976b77`** (Q1–Q26) и лежит в ветке `merge-preview`, коммит **`affeb57b`**. Ветка `iteration-2` не тронута (`07c9f901`). Новый конфликт был один, в `src/Game/Sim/UserSettings.cs`, решён без потерь. Сборка без предупреждений, смоук проходит, основной прогон тестов полностью зелёный. Красный один, давний (W3A5-1), в Simulation.

Где лежит: worktree `/Users/krip/Gemini/Games/1/.claude/worktrees/merge-preview`, ветка `merge-preview`. История поверх прошлой пробы (`ac39b780`):

| Коммит | Что |
|---|---|
| `33e87ec4` | `Merge branch 'iteration-2' into merge-preview`: подтянут `07c9f901` (только документы `_baseline/*`), без конфликтов |
| `affeb57b` | `merge: ветка parallel-fight-visuals (Q1–Q26) в iteration-2 (обновлённая проба)`, родители `33e87ec4` и `72976b77` |

`merge-preview` — потомок и `iteration-2` (`07c9f901`), и `parallel-fight-visuals` (`72976b77`), проверено `git merge-base --is-ancestor`. Поэтому в основном чекауте она вливается `--ff-only`.

## Что добавилось из второй ветки с прошлой пробы (5 коммитов после `1b4b8599`)

| Коммит | Что |
|---|---|
| `d2a9f0bf` | погода как вид: дождь, гроза, метель, с выключателем (VIS-19, Q22) |
| `8539101c` | голоса толпы, лошади, телеги, пожар, свой рог (VIS-36, Q23) |
| `ed104a15` | знамения перед набегом: дым на горизонте и вороны (VIS-37, Q24) |
| `36885422` | «Тряска и вспышки» в настройках, свой знак «плохо» в строке состояния (UX-30, Q25) |
| `72976b77` | момент славы: альбом снимков в летописи и фоторежим F12 (VIS-34, Q26) |

Остальные 12 коммитов второй ветки (до `1b4b8599`) вошли ещё в прошлую пробу, их список был в прошлой версии этого отчёта (коммит `07c9f901`). Всего относительно `iteration-2`: 169 файлов, +9434 / −142. Вторая ветка по-прежнему не трогает `src/Core`, `tests/Core.Tests/Golden`, `tests/Core.Tests/Simulation`. Из данных она меняет только `data/ui/*.json`, `data/schema/ui_*.schema.json`, `data/art/atlas.json` и теперь ещё `data/audio/ambience.json`, `data/audio/sounds.json`. Единственный файл в итоге, который отличается от `iteration-2` и при этом не менялся во второй ветке, — моя починка `PngContentTests.cs` (см. ниже).

## Конфликты и решения

| Файл | Итог | Решение |
|---|---|---|
| `src/Game/Sim/UserSettings.cs` | **конфликт**, 3 куска | Обе стороны дописали настройку в одни и те же места: `iteration-2` — `WarpBrakeKey` / `WarpBrakeOnConstruction` (тормоз ×8 на стройке), вторая — `WeatherKey` / `Weather` (Q22) и `ShakeKey` / `Shake` (Q25). Во всех трёх местах (объявление ключа, чтение из конфига, запись) оставлены обе стороны подряд: сначала строка iteration-2, потом две строки второй ветки. |
| `locale/strings.csv` | слилось само | Вторая ветка дописала 15 строк (погода, знамения, тряска, альбом). Дублей ключей нет (`cut -d, -f1 \| sort \| uniq -d` даёт только `{3}"` — хвост многострочного значения, он был и раньше). |
| `src/Game/Gameplay/GameRoot.cs` | слилось само | Есть «Пойти по следу» и ×8 (iteration-2), `StreetLife` со звуком (Q23) и `WeatherFx` (Q22). |
| `src/Game/Smoke/MenuSmoke.cs` | слилось само | Есть обе стороны: «Разведка» (iteration-2), перепривязка клавиш и новые проверки настроек второй ветки. |
| `tests/Core.Tests/Core.Tests.csproj` | слилось само | Добавлены `WeatherRules`, `RaidOmenRules`, `ShakeRules`, `AlbumRules`; всё прежнее (`TrackText` из iteration-2 и 16 файлов второй ветки) на месте. |

## Починка теста `PngContentTests` (одна строка)

`Art.PngContentTests.TheCommittedAtlasesAreCompressed` был красным с `1b4b8599`: коммит «живой улицы» добавил атлас `src/Game/art/atlas_street.png`, а список `AtlasPaths()` в `tests/Core.Tests/Art/PngContentTests.cs` не дополнил. Вторая сессия поправить не может (лимит), поэтому я поправил прямо в коммите слияния `affeb57b`: в `AtlasPaths()` добавлен `StreetArt.AtlasPath` (после `PortraitArt.AtlasPath`). Тест зелёный. Если вторая сессия потом сделает ту же правку у себя, при следующем слиянии будет конфликт в одной строке, решается выбором любой из двух одинаковых строк.

## Что пересоздано (ничего не изменилось)

- **Атласы.** `CONFIGURATION=Release tools/artgen.sh`: все PNG, `data/art/atlas.json` и `data/art/atlas.schema.json` вышли побайтно теми же, git изменений не видит.
- **Эталоны.** `UPDATE_GOLDEN=1 CONFIGURATION=Release tools/test.sh --filter "FullyQualifiedName~Core.Tests.Replay"` — 54 теста зелёные, ни один файл в `tests/Core.Tests/Golden/` не изменился: `contentHash`, хэши подсистем и bot-CSV те же. Новые `data/audio/*.json` в хэш содержимого не входят. В коммите эталонов нет.

## Результаты проверок (на `affeb57b`)

| Проверка | Итог |
|---|---|
| `CONFIGURATION=Release tools/build.sh` | собрано, **0 предупреждений, 0 ошибок** |
| `CONFIGURATION=Release tools/test.sh --filter "Category!=Simulation&Category!=Benchmark"` | **3115 прошли, 0 упало, 6 пропущено** (всего 3121) |
| Simulation: `BotSimulationTests`, `OwnerRequestsEndToEndTests`, `DelegateScenarioTests`, `ForestBalanceTests` | **14 прошли, 1 упал** (всего 15) |
| `tools/smoke.sh` | **OK** |

Прошлая проба (`ac39b780`) давала 3098 / 1 / 6 и те же 14 / 1. Прогоны шли под замками `.tools/locks/tests` и `.tools/locks/godot`, замки сняты.

## Что красное и почему

1. **`BotSimulationTests.OrcsRaidTheSettlementOnTheirOwnAndMatchTheGolden(residents: 12)`**: «Soldiers were alive at the end of 3 of 8 raids». Давний известный красный (`docs/iteration2/_blockers.md`, W3A5-1 / W3B1-4), нужна перекалибровка сценария S8. `src/Core`, Simulation-тесты и данные ядра после слияния те же, что в `iteration-2`, поэтому там он падает так же. От слияния не зависит.

## Чего в слиянии НЕТ

- **Q17 «дворы»** (`YardLayer`, `YardRules`, правки `DecorArt`, `ObjectArt`, `atlas_objects.png` и др.). Это незакоммиченная работа второй сессии. По данным основного потока, Q17 меняет `contentHash`, так что после её коммита пробу надо повторить и эталоны пересоздать.
- **Незакоммиченные `.cs.uid`**, которые Godot создал для новых файлов второй ветки: `BattleDelegate`, `DelegateRun`, `SceneAim`, `CommandMode.Delegate`, `PlateCrowd`, `BattleCallouts`, `BuildingBadges`, `HitShake`, `RuinFire`, а теперь ещё `AlbumRules`, `PhotoAlbum`, `PhotoMode`. Во второй ветке они тоже не закоммичены, я их не добавлял, чтобы потом не было конфликта add/add. Закоммиченные во второй ветке `.uid` (`WeatherFx`, `WeatherRules`, `RaidOmenRules`, `ShakeRules`) вошли со слиянием как есть.
- **N-сводки** и прочая незакоммиченная работа второй сессии в её worktree.
- Всё, что вторая сессия закоммитит после `72976b77`.

## Как слить утром

Сначала проверить, что ни одна ветка не ушла вперёд:

```
cd /Users/krip/Gemini/Games/1
git log --oneline -1 iteration-2            # должно быть 07c9f901
git log --oneline -1 parallel-fight-visuals # должно быть 72976b77
```

**Если обе на месте**, в основном чекауте (там стоит `iteration-2`):

```
cd /Users/krip/Gemini/Games/1
git merge --ff-only merge-preview
```

Потом убрать временный worktree и ветку:

```
git worktree remove --force .claude/worktrees/merge-preview
git branch -d merge-preview
```

`--force` нужен из-за симлинка `.tools`, неотслеживаемых `.uid` и артефактов сборки.

Перед `git merge` посмотрите `git status` в основном чекауте. Там незакоммичены `docs/concept-rework/_coord/*`, `docs/concept-rework/_screens/`, `docs/ui-redesign/*` и этот отчёт. Слияние этих путей не трогает, кроме самого отчёта: `merge-preview` содержит его прошлую версию из `07c9f901`, а она совпадает с той, что лежит в `iteration-2`, так что fast-forward пройдёт и правки в рабочей копии сохранятся. Если git всё же откажет из-за этого файла, закоммитьте отчёт в `iteration-2` после слияния или временно отложите его копию.

**Когда пробу надо повторить.**

- `iteration-2` ушла вперёд от `07c9f901` (fast-forward не получится). В worktree `merge-preview` сделать `git merge iteration-2`, затем build, тесты, smoke. Если новые коммиты `iteration-2` трогают код или данные, а не только документы, проверить ещё `UPDATE_GOLDEN=1` по `Core.Tests.Replay`.
- `parallel-fight-visuals` ушла вперёд от `72976b77`. `merge-preview` можно влить как есть, а новые коммиты домержить отдельно, но чище повторить: в worktree `merge-preview` выполнить `git merge --no-ff parallel-fight-visuals`, затем artgen, build, тесты, smoke. Если в новых коммитах есть Q17, обязательно `UPDATE_GOLDEN=1` (меняется `contentHash`) и проверка, что `*.hashes.txt` и bot-CSV не поменялись.
