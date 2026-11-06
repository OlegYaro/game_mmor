# Числа ядра боя 3a: число → файл.поле

Шаг 0 ядра 3a (поток 3a-0, `06_plan.md` §2.4, приложение А; крит. В14). Здесь каждое новое число этого шага и где оно лежит. В коде этих чисел нет: потоки 3a-1, 3a-2 и 3a-6 читают их из каталога (`ContentCatalog.Combat`, `.Siege`, `.Raids`, `.Assault`, `.Battle`) или из `data/ui/battle.json` (Game). Все значения пока `provisional`, калибруют их стенды 3a-4.

Новые записи контента (`assault`, `battle`) сдвигают `DefId` и `contentHash`. Эталоны Golden пересоздаёт основной поток после слияния. `data/ui/battle.json` в `contentHash` не входит (ADR 0019).

## Командир штурма — `data/balance/assault.json` (новый файл, схема `assault.schema.json`)

| Число | Файл.поле | Источник |
|---|---|---|
| пересмотр раз в 25 тиков | `assault.json evaluateTicks` | 03 §7.1, Б4 |
| смена тактики при выигрыше ≥ 25 % | `assault.json switchGainPermille` 250 | 03 §7.1 |
| ... и не раньше 100 тиков удержания | `assault.json minHoldTicks` 100 | 03 §7.1 |
| пересмотр на событии «потери прошли 250 ‰» | `assault.json reviewLossPermille` 250 | 03 §7.1 |
| участок стены как фронт — 3 клетки | `assault.json frontSegmentTiles` 3 | 03 §7.1, Б4 |
| защитники фронта — в 6 клетках | `assault.json frontDefenderTiles` 6 | 03 §7.1, §7.3 (S8) |
| перевес 1500 ‰ → больше одного фронта | `assault.json multiFrontPowerPermille` 1500 | 03 §7.1 |
| до 3 фронтов | `assault.json maxFronts` 3 | 03 §7.1 |
| резерв 250 ‰ силы | `assault.json reservePermille` 250 | 03 §7.1, Б4 |
| по 2 носильщика на лестницу | `assault.json carriersPerLadder` 2 | 03 §7.2, Б4 |
| лестниц на участок 1–2 | `assault.json maxLaddersPerFront` 2 | 03 §7.2 |
| эскорт тарана в 2 клетках | `assault.json ramEscortTiles` 2 | 03 §7.2 |
| риск: защитник 10, башня 12, котёл 15 | `assault.json risk.defenderPoints / towerPoints / cauldronPoints` | 03 §7.1 |
| `riskTicks` в знаменателе `score` | `assault.json risk.riskTicks` 10 | 03 §7.1; значения в документах нет, **предварительно**, калибрует 3a-2/3a-4 |
| `dist × 2` в знаменателе `score` | `assault.json risk.distanceWeight` 2 | 03 §7.1, Б4 |
| пропускная способность: лестница 1, пролом 3, ворота 2 | `assault.json capacity.ladder / breach / gate` | 03 §7.1 (мост башни — v1) |
| отход при бегстве ≥ 600 ‰ силы | `assault.json withdraw.routedPermille` 600 | 03 §7.1, Б4 |
| характеры: «бешеный» Gate 1300, Storm 1200 | `assault.json personalities[furious].tactics` | 03 §7.5 |
| «хитрый» Escalade 1300, Reserve 1300 | `assault.json personalities[cunning].tactics` | 03 §7.5 |
| «осторожный» отходит раньше: Withdraw 1300 | `assault.json personalities[cautious].tactics.withdraw` | 03 §7.5; число **предварительно** |
| вес риска у характера 1000 ‰ | `assault.json personalities[].riskPermille` | 03 §7.1 `riskWeight`; у всех 1000, калибровка |
| вероятность характера при генерации лагеря 1 : 1 : 1 | `assault.json personalities[].weight` | 03 §7.5 «по seed» |
| старые повадки → характер (`direct` → furious, `weak_wall` → cunning) | `assault.json personalities[].habit` | 03 §10.3: `raids.json habits` меняет смысл, старое поле читается |
| наш «Штурм!» ведёт «осторожный» | `assault.json playerPersonality` | 03 §7.4 |

Отход по силе и по времени в `assault.json` не дублируется: он лежит в `raids.json` (ниже) рядом с `maxSiegeTicks`.

## Набег — `data/balance/raids.json`

| Число | Файл.поле | Источник |
|---|---|---|
| отход при силе < 600 ‰ силы защитников у фронтов | `raids.json retreatPowerPermille` 600 | 03 §7.1, Б4 |
| отход по времени | `raids.json maxSiegeTicks` 2250 (было) | 03 §7.1 |

## Бой — `data/balance/combat.json`

| Число | Файл.поле | Источник |
|---|---|---|
| ближних на одну цель ≤ 4 | `combat.json maxMeleePerTarget` 4 | Б1, 03 §11.4 |
| таблица контр (тег атакующего × тег цели, ‰) | `combat.json counters.table` | Б19, 03 §11.4, §16 п. 4 |
| теги атаки: `melee`, `arrow`, `beast`, `unarmed`, `ram` | `combat.json counters.attackTags`; у юнита `units.json attackTag` | Б19 |
| теги цели: `infantry`, `ranged`, `militia`, `cavalry`, `engine`, `civilian`, `structure` | `combat.json counters.targetTags`; у юнита `units.json targetTag` | Б19 |
| тег всех построек | `combat.json counters.structureTag` = `structure` | Б19 |
| клэмп итогового множителя 300…3000 | `combat.json minMultiplierPermille` 300, `maxMultiplierPermille` 3000 (были) | Б19, [GDD] MVP.md «0,3–3,0» |
| пара без строки в таблице | 1000 (тождество промилле, `CountersDef.Neutral`, не число баланса) | — |

### Перенос `structureDamagePermille` в `counters` (без изменения чисел)

| Юнит | `attackTag` → `structure` | Было `units.json structureDamagePermille` |
|---|---|---|
| `unit_villager`, `unit_guard`, `unit_hero`, `orc_warrior`, `wolf_rider`, `human_militia` | `melee` → 350 | 350 |
| `unit_archer`, `orc_archer`, `human_archer` | `arrow` → 350 | 350 |
| `wolf` | `beast` → 0 | 0 |
| `human_townsfolk`, `orc_peon` | `unarmed` → 0 | 0 |
| `orc_ram` | `ram` → 3000 | 3000 |

Таран по всем живым целям — 0 (он бьёт только постройки, `structuresOnly`), это записано в таблице и поведения не меняет. Совпадение проверяет тест `BattleContentTests.TheCountersCarryTheStructureDamageOfEveryUnitUnchanged`.

**Итог (поток 3a-1, 06.11.2026):** удары по воротам и залу считают по `counters` внутри клэмпа, поле `structureDamagePermille` и `UnitDef.StructureDamagePermille` удалены, тест держит числа таблицы против чисел поля этого шага (ADR 0033). Урон прыжка со стены — 250 ‰ от `ladderHp` (10), падение с лестницы — по-прежнему доля здоровья бойца.

**Решение по `units.json structureDamagePermille`.** Поле остаётся и читается: удары по воротам (`Fortifications.StrikeGate`, файл потока 3a-1) пока считают по нему. Удалить его сейчас нельзя, не трогая чужой файл. Поток 3a-1 переводит удары на `counters` (Б19, «применение внутри клэмпа»), после этого поле и `UnitDef.StructureDamagePermille` удаляются одной правкой данных (основной поток при слиянии или 3a-1 по согласованию). До этого тест выше держит числа в двух местах одинаковыми.

Что заметить потоку 3a-1. Сейчас множитель постройки умножается **после** клэмпа: `max(1, Damage(clamp(mult)) × 350 / 1000)`. По Б19 клэмп стоит **после** умножения: `clamp(mult × counter / 1000, 300, 3000)`. При равных Атаке и Защите итог тот же (350), но при Атаке на 3 ниже Защиты ворот 850 × 350 / 1000 = 297 ‰ станет 300 ‰, а таран с Атакой выше Защиты ворот упрётся в 3000. Это маленький сдвиг коридоров, его надо объяснить в PROGRESS. Счётчик 0 означает «не ранит вовсе», клэмп к нему не применяется (волк не ломает ворота).

Остальные числа таблицы 03 §11.4 (меч по стрелкам 1200, стрела по пехоте 700, натиск, болт, камень) в этом шаге **не внесены**. Сейчас бой «юнит против юнита» множителей не знает, и их запись изменила бы поведение до калибровки. Они входят вместе со стендом составов (сценарий 5, 3b) и машинами (4a); теги `bolt`, `stone`, `charge` добавятся тогда же. Натиск всадника будет отдельным тегом атаки на время разбега, поэтому `wolf_rider` пока `melee`.

## Осада — `data/balance/siege.json`

| Число | Файл.поле | Источник |
|---|---|---|
| спуск со стены до 2 ступеней | `siege.json maxDropTiles` 2 | Б5, 03 §7.3, §16 п. 16 (`PassabilityGrid.MaxDrop`) |
| шаг спуска ×3 | `siege.json dropStepPermille` 3000 | Б5, 03 §7.3 |
| урон при спуске 250 ‰ | `siege.json fallDamagePermille` 250 (поле было: урон при падении лестницы) | Б5. Одно поле на оба падения. В коде урон считается от наибольшего здоровья бойца (`LadderRules`), а в плане написано «от `ladderHp`»; для орка-воина это ≈ 18, для мечника ≈ 17, «≈ 10» из плана — это 250 ‰ от `ladderHp` 40. Какую базу брать, решает 3a-1; поле одно |

## Технологии рас — `data/races/races.json`

| Что | Где | Источник |
|---|---|---|
| технологии по уровню лагеря | `races.json startTechnologies` + `settlementLevels[].technologies` (были), читаются через `RaceDef.TechnologiesAt(level)` и `RaceDef.Knows(level, tech)` | Б6, 03 §8.1 (T4: поле никто не читал) |
| `siege_ram` у орков с 3-го уровня (индекс 2) | `races.json orc.settlementLevels[2].technologies` (было) | Б6 |

`techOrder`, очки ремесла и веса от разведки (Б16) — волна 4a, не этот шаг.

## Театр боя, Core — `data/balance/battle.json` (новый файл, схема `battle.schema.json`)

| Число | Файл.поле | Источник |
|---|---|---|
| не больше 2 театров | `battle.json maxTheatres` 2 | 03 §17.2, §17.10 |
| расстановка за 375 тиков (1 ч) до прихода | `battle.json deployLeadTicks` 375 | 03 §17.2, Q3 (б) |
| раненые — ниже 500 ‰ здоровья | `battle.json woundedHpPermille` 500 | 03 §17.4 |
| тревога снимается на итоге, если других набегов нет | `battle.json releaseOnResult` true | 03 §17.2 |
| зона расстановки у полевого лагеря 10 клеток | `battle.json deployZoneTiles` 10 | 03 §4.5, §17.2, §17.13 |
| в итоге три главные причины бегства на отряд | `battle.json routCausesShown` 3 | 03 §17.4 (`RoutCauses`) |

## Режим боя, Game — `data/ui/battle.json` (новый файл, схема `ui_battle.schema.json`, тип `Game.Battle.BattleViewFile`)

| Число | Файл.поле | Источник |
|---|---|---|
| границы камеры: театр + 12 клеток | `ui/battle.json marginTiles` 12 | 03 §17.5, 06 §5.2 |
| не меньше 40×40 | `ui/battle.json minBoundsTiles` 40 | 03 §17.5 |
| заставка 0,6 с | `ui/battle.json introSeconds` 0.6 | 03 §17.10 |
| камера едет к театру 0,4 с | `ui/battle.json enterCameraSeconds` 0.4 | 03 §17.5 |
| автопауза расстановки включена | `ui/battle.json autoPauseDeploy` true | 03 §17.10, Q5 |
| камера на событии выключена | `ui/battle.json eventCamera` false | 03 §17.5 |
| замедление ×0,5 в начале боя (включено) | `ui/battle.json slowStart` true, `slowStartScale` 0.5 | 06 §5.2 (03 Q5) |
| ×4 только с «Доверить командиру» | `ui/battle.json delegateMaxSpeed` 4 | 03 §17.3 |
| карточка итога сама уходит через 10 с | `ui/battle.json resultAutoCloseSeconds` 10 | 03 §17.2 («Город: … или через 10 с») |
| бюджет кадра быстрого прогона 12 000 мкс | `ui/battle.json fastFrameBudgetMicroseconds` 12000 | 03 §17.9 (как `TravelFrameBudgetMicroseconds`) |

## Контракты (типы без логики)

| Тип | Файл | Кто дальше пишет |
|---|---|---|
| `CombatHit`, `HitKind`, кольцо `CombatFeed` (2048 записей — размер буфера показа, не баланс) | `src/Core/Combat/CombatFeed.cs` | 3a-1 (запись ударов), 3a-показ (чтение) |
| `CombatEventKind` 23–30: `SquadCharged`, `SquadWavering`, `SquadRouted`, `SquadRallied`, `EngineFired`, `WallBreached`, `EnginePacked`, `EngineAssembled`; 31–33: `BattleOpened`, `BattlePhaseChanged`, `BattleClosed` | `src/Core/Combat/CombatEvent.cs` (в конец) | 3a-1, 3a-6, 3b, 4a. `TowerDocked` из 03 §9 не внесён: осадная башня — v1 |
| `BattleKind`, `BattleSetup` | `src/Core/Battle/BattleSetup.cs` | 3a-6 |
| `BattleOutcome`, `BattleSide`, `EngineFateKind`, `Casualty`, `CaptiveMove`, `StackMove`, `BuildingDamage`, `EngineFate`, `ItemSpend`, `RelationDelta`, `BattleResult` | `src/Core/Battle/BattleResult.cs` | 3a-6 |
| порт `IBattleCity`: `TryTakeLoot`, `ReturnLoot`, `TakeGold`, `TakeAmmo`, `TakeSupplies`, `Shelter`, `DraftMilitia`, `ReleaseMilitia`, `DamageBuilding` | `src/Core/Battle/IBattleCity.cs` | 3a-6 (реализация `CityPort`), 3a-2 (вызовы) |

К сигнатуре 03 §17.4 добавлены `TakeGold` (казна, `raids.json treasuryLoot`) и `TakeSupplies` (припасы похода, `CampaignRules.Supplies`): по Б21 оба вызова переходят на порт. Параметр `Shelter` называется `sheltered` (у `on` конфликт с ключевым словом, CA1716). Стек — `Core.Heroes.ItemSlot`, предмет — `DefId`.
