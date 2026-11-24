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

---

# Числа волн 4a и 4b: число → файл.поле

Шаг 0 волны 4a (поток 4a-0 «Данные», `06_plan.md` §2.7; он вносит записи 4a **и 4b**, чтобы логика не ждала данных). Все значения `provisional`; калибруют стенды и боты (P1–P14). Логики Core здесь нет: потоки 4a-1, 4a-2, 4b-1…4b-3 читают числа из каталога. Записи сдвигают `DefId` и `contentHash`; эталоны Golden пересоздаёт основной поток после слияния.

Пометки: **[план]** число взято из `03`, `05` или `06`; **[выбрано]** числа в документах нет, значение поставлено потоком 4a-0 с обоснованием; **[логика]** поле нужно потоку логики, чтобы заработать.

## Здания — `data/buildings/buildings.json`

| Число | Файл.поле | Источник |
|---|---|---|
| `siege_workshop`: ратуша II (эра `town`), `eraLimits` 0/0/1/2 | `buildings.json siege_workshop.eraLimits`, `.levels[0].requirements` | [план] Б13, 03 §6.1 |
| `siege_workshop`: 40 досок + 20 камня + 100 золота | `siege_workshop.levels[0].cost` (`lumber` 40, `stone` 20, `gold` 100) | [план] Б13 |
| `siege_workshop`: отпечаток 3×3 | `siege_workshop.footprint` | [план] Б13 |
| `siege_workshop`: стройка 300 тиков, переезд 100 | `siege_workshop.levels[0].buildTicks / moveTicks` | [выбрано] как казарма (300/100) |
| `scout_lodge`: `eraLimits` 0/1/1/1, эра `village` | `scout_lodge.eraLimits`, `.levels[0].requirements` | [план] Г3, 05 §3.2 |
| `scout_lodge`: 30 досок + 10 камня + 40 золота | `scout_lodge.levels[0].cost` | [план] Г3 |
| `scout_lodge`: отпечаток 2×2, стройка 150 тиков | `scout_lodge.footprint`, `.levels[0].buildTicks` | [выбрано] малая хижина, вдвое быстрее таверны по цене |
| `stable`: `eraLimits` 0/0/1/2, эра `town` | `stable.eraLimits`, `.levels[0].requirements` | [план] Г5 |
| `stable`: 40 досок + 20 блоков + 150 золота | `stable.levels[0].cost` (`lumber` 40, `stone_block` 20, `gold` 150) | [план] Г5 |
| `stable`: отпечаток 3×2 с поворотом, стройка 300 тиков | `stable.footprint`, `.rotatable`, `.levels[0].buildTicks` | [выбрано] как казарма |
| три здания в вкладке «Военное» меню стройки | `data/ui/build_menu.json tabs[military].buildings` | [выбрано] (в `contentHash` не входит) |

Рабочие места (один ремесленник у мастерской, 1–2 следопыта, один конюх) в данные **не внесены**: нужны типы работы для не-ремесленного труда (`JobTypes.Pattern` — логика) и профессия следопыта. **[логика] 4a-1 / 4b-2.**

## Машины — `data/combat/units.json`, `data/balance/siege.json`

| Число | Файл.поле | Источник |
|---|---|---|
| Мантелет: здоровье 250, Защита 6, шаг 6 тиков, укрытие от стрел 600 ‰, экипаж 1 | `units.json siege_mantlet.hp / defense / stepTicks / arrowCoverPermille / crewMin` | [план] Б14 |
| Мантелет не бьёт (тег `unarmed`, `structuresOnly`, урон 1–1 раз в 40 тиков) | `siege_mantlet.attackTag / structuresOnly / damageMin / cooldownTicks` | [выбрано]: у `UnitDef` урон ≥ 1; по таблице `unarmed` → постройки 0, на других целях ударов нет (`structuresOnly`) |
| Мантелет: цена 20 досок, стройка 450 тиков, не больше 4 | `siege.json engines[siege_mantlet].cost / buildTicks / maxCount` | цена [план] Б14; 450 и 4 [выбрано]: дешевле баллисты, ≈ по одному на лестницу |
| Мантелет: укрытие дугой 3 клетки, отряд толкающих −30 % скорости | `siege.json mantlet.coverArcTiles` 3, `.pushSpeedPermille` 700 | [план] Б14, В5 |
| Баллиста: 150 здоровья, Защита 4, Атака 6, болт 30–40 раз в 5 с (50 тиков), дальность 16 | `units.json siege_ballista.hp / defense / attack / damageMin / damageMax / cooldownTicks / range` | [план] Б14, К3 |
| Баллиста: экипаж 2, сборка 250 тиков, шаг 6 | `siege_ballista.crewMin / packTicks / stepTicks` | [план] Б14 |
| Баллиста: обзор 18 клеток | `siege_ballista.sightTiles` | [выбрано]: дальность 16 + 2, чтобы видеть цель до выстрела |
| Баллиста: 25 досок + 2 слитка, стройка 600 тиков, не больше 2 | `siege.json engines[siege_ballista]` | цена [план] Б14; 600 и 2 [выбрано]: между мантелетом и катапультой, потолок по бюджету тиков (С5) |
| Катапульта: 200 здоровья, Защита 4, Атака 4, камень 40–60 раз в 8 с (80 тиков), дальность 4–14, разлёт 1 клетка | `units.json siege_catapult.hp / defense / attack / damageMin / damageMax / cooldownTicks / range / minRange / splashTiles` | [план] Б14 |
| Катапульта: экипаж 3, сборка 375 тиков, шаг 8 | `siege_catapult.crewMin / packTicks / stepTicks` | [план] Б14 |
| Катапульта: обзор 16 клеток | `siege_catapult.sightTiles` | [выбрано] |
| Катапульта: 40 досок + 4 слитка + 20 камня, стройка 900 тиков, не больше 2 | `siege.json engines[siege_catapult].cost / buildTicks / maxCount` | цена [план] Б14; 900 и 2 [выбрано] |
| Катапульта: ратуша III (эра `fortress`) и чертёж | `siege.json engines[siege_catapult].era` = `fortress`, `.requiresBlueprint` = true | [план] Б14, В4 |
| Катапульта: 1 камень на выстрел | `siege.json engines[siege_catapult].shotCost` (`stone` 1) | [план] Б14. Поле `UnitDef.ammoItem` не использовано: оно про стрелков игрока из складов (К10) |
| Очки набега (цена машины для лагеря) мантелет 60, баллиста 90, катапульта 200 | `units.json siege_*.power` | [выбрано]: по ряду таран 120 (цена 40 дерева + 10 досок); катапульта дороже всех. Калибрует 4a-2 |
| `wallDurability` | `siege.json wallDurability` остаётся `false` | **[логика] 4a-1** включает его вместе с катапультой (и числами прочности стен); сейчас включение сдвинуло бы все осады |

### Навеска баллисты на башню — `data/balance/siege.json ballistaFit` (Б15)

| Число | Поле | Источник |
|---|---|---|
| башня II, не ниже | `ballistaFit.tower` = `tower`, `.towerLevel` 2 | [план] Б15 |
| `eraLimits` 0/0/1/2 (город — одна, крепость — две) | `ballistaFit.eraLimits` | [план] Б15, Г1 |
| 25 досок + 2 слитка | `ballistaFit.fitCost` | [план] Б15 |
| дальность башни +3 | `ballistaFit.rangeBonus` | [план] Б15 |
| экипаж — 2 лучника поста | `ballistaFit.crewMin` | [план] Б15 |
| сборка 375 тиков (грамота «Крепкие стены» вдвое быстрее, 187) | `ballistaFit.fitTicks` | [выбрано]: как котёл (`oil.fitTicks` 375) и сборка катапульты; грамота — `charters.json ballista_fit_ticks_permille` 500 |
| стреляет болтом юнита `siege_ballista` | `ballistaFit.unit` | [выбрано]: один набор чисел болта на обе баллисты |

Решение: навеска записана секцией `siege.json ballistaFit`, а не записью `buildings.json` (в задаче стояла среди зданий): у неё нет отпечатка, места и рабочего, как у котла `oil`, а `eraLimits` она держит сама. **[логика] 4a-1** читает `SiegeBalanceDef.BallistaFit`.

## Таблица контр — `data/balance/combat.json counters` (Б14, К3, В4)

Теги атаки `bolt` и `stone` добавлены в `attackTags` (как обещал раздел «Бой» выше). Тег цели **`gate`** добавлен в `targetTags`: нужен, чтобы камень по воротам был 1000 ‰, а по стенам и башням 3000 ‰ (В4); ворота сейчас несут `structure`. **[логика] 4a-1**: перевести ворота на тег `gate` (в `CountersDef` только один `structureTag`); строки `melee`, `arrow`, `beast`, `unarmed`, `ram` против `gate` уже повторяют строки против `structure`, поведение не меняется.

| Число | Поле | Источник |
|---|---|---|
| болт по пехоте, стрелкам, ополчению 400 | `counters.table[bolt → infantry / ranged / militia]` | [план] Б14, К3 |
| болт по всадникам 1500, по машинам 3000 | `counters.table[bolt → cavalry / engine]` | [план] Б14, К3 |
| болт по постройкам 0 | `counters.table[bolt → structure / gate]` | [выбрано]: баллиста против машин и людей, не против стен (иначе сценарий 11 сломан); 0 по образцу `ram` |
| камень по бойцам 500 (разлёт) | `counters.table[stone → infantry / ranged / militia / cavalry / civilian]` | [план] Б14 |
| камень по машинам 2000 | `counters.table[stone → engine]` | [план] Б14 |
| камень по стенам и башням 3000 | `counters.table[stone → structure]` | [план] Б14, В4 |
| камень по воротам 1000 | `counters.table[stone → gate]` | [план] Б14, В4 |
| итоговый множитель — клэмп 300…3000 (стена II: 50 × 0,8 × 3 = 120 за камень, 8 камней) | `combat.json minMultiplierPermille / maxMultiplierPermille` (были) | [план] Б14, В4 |
| пролом зарастает за 2250 тиков | `siege.json gateRestoreTicks` 2250 (был, один на ворота и пролом) | [план] Б14 |

## Чертёж катапульты — `data/balance/loot.json engineBlueprints`

| Число | Поле | Источник |
|---|---|---|
| чертёж открывает `siege_catapult` | `engineBlueprints[].unit` | [план] Б14, 05 §9 п. 6 |
| из руин: шанс 250 ‰ (пока не изучен) | `engineBlueprints[].ruinsChancePermille` | [выбрано]: чуть реже чертежей снаряжения (`blueprintChancePermille` 350), слух таверны (80 золота) подсказывает руины |
| трофей взятого лагеря, который знает машину | `engineBlueprints[].trophyFromCamps` true | [план] Б20, 05 §9 п. 6 |
| покупка 300 золота у союзника (≥ 50), один раз | `engineBlueprints[].buyGold` 300, `.buyMinRelation` 50 | [план] 06 §5.2 «03 Q6», В3 |

**[логика] 4a-1:** `GearRules`/`PlunderRules` читают `LootBalanceDef.EngineBlueprints` и `EngineDef.RequiresBlueprint`; «чертёж при полном списке — 25 золота» (06 §5.2, 01 B4) остаётся прежним `chief.json duplicateGearGold`.

## Рост и технологии лагерей — `data/races/races.json` (Б16, Г6)

| Число | Поле (раса `orc`) | Источник |
|---|---|---|
| бюджет лагеря 900 ‰ от `treasuryPerDay` (20 / 40 / 80) | `campBudgetPermille` 900 | [план] Г6, 05 §4.2 |
| рост 500 ‰, ремесло 400 ‰ | `growthPermille` 500, `craftPermille` 400 | [план] Г6, 03 §8.1 (сумма не больше бюджета, проверяется при загрузке) |
| `might` ≤ 20 очков роста в день | `mightGrowthCapPerDay` 20 | [план] Г6, крит. М10 |
| порог 2-го уровня 200 очков, 3-го 600 | `settlementLevels[].growthPoints` | [план] Г6 |
| пол: боевой лагерь с 18-го дня, твердыня с 36-го | `settlementLevels[].floorDay` 18 / 36 | [план] Г6 |
| потолок: 32-й и 55-й день | `settlementLevels[].fromDay` 32 / 55 (были) | [план] Г6 |
| `siege_ram` 120 (ур. 2), `siege_mantlet` 80 (ур. 2), `wolf_riders` 100 (ур. 2), `siege_catapult` 400 (ур. 3, после `siege_ram`), `fire_arrows` 150 (ур. 2, только с огнём) | `techOrder[].id / cost / minLevel / requires / needs` | [план] Б16, 03 §8.1 |
| веса от разведки: ворота II → таран ×2; ≥ 4 стрелка → мантелет ×2; камень → катапульта ×2; много солдат в поле → волки ×1,5 | `techOrder[].weights[].signal / permille` (`gate_stage_2` 2000, `archers_on_wall_4` 2000, `stone_walls` 2000, `soldiers_in_field` 1500) | [план] Б16; имена сигналов [выбрано] |

**[логика] 4a-2:** `CampGrowth` читает `growthPoints`, `floorDay`, бюджеты; хвостовой блок технологий (очки ремесла, изученное) — свой класс. В `army` орков **не добавлены** мантелет и катапульта: машины попадают в набег по плану (03 §8.2), не по весу, а вес в `RaidParty.Compose` сейчас выбирал бы их без тактики; запись `army` с `technology` делает 4a-2 вместе с планом. Подчинённый не исследует, разграбленный теряет половину очков — логика 4a-2 (числа 500 ‰ — `campaign.json`/`factions.json plunderRecoveryDays`, есть).

## Всадник — `data/combat/units.json unit_rider`, `data/balance/combat.json riders` (Г5)

| Число | Поле | Источник |
|---|---|---|
| здоровье 90, Атака 3, Защита 3, урон 5–8, шаг 2 тика | `units.json unit_rider.hp / attack / defense / damageMin / damageMax / stepTicks` | [план] Г5, 05 §3.2 |
| натиск и погоня 50 тиков | `combat.json squads.chargeUnits / pursueUnits` содержат `unit_rider`; `pursueTicks` 50 (был) | [план] Г5 |
| мораль в начале 600 | `combat.json morale.starts[unit_rider]` | [выбрано]: как у волчьего всадника |
| 4 места, всадник = мечник + 150 золота + 2 золота в день | `combat.json riders.places / goldCost / upkeepGoldPerDay`, `.from` = `unit_guard`, `.building` = `stable`, `.unit` = `unit_rider` | [план] Г5, вопрос 8 (а) |
| обзор 10, цена в очках набега 0 (юнит игрока) | `unit_rider.sightTiles / power` | [выбрано] |

**[логика] 4b-2:** секция `riders`, превращение мечника, содержание 2 золота в день, конюх (рабочее место), `eraLimits` конюшни.

### Логика 4b-2 (всадники, 24.11.2026)

| Число | Поле | Источник |
|---|---|---|
| профессия всадника `rider` (солдатская: `train`, навык `melee`) | `professions.json rider`, `units.json unit_rider.profession` | [выбрано]: житель-солдат, как мечник и лучник; превращение — смена профессии |
| конюшня — казарма всадников на 4 места | `buildings.json stable.levels[0].garrison` (`professions` = `rider`, `slots` 4 = `riders.places`; равенство проверяет загрузка данных) | [план] Г5 |
| содержание 2 золота в день | `combat.json riders.upkeepGoldPerDay` (был), идёт вместе с жалованьем солдат (`FoodSupply.WagesPerDay`) | [план] Г5 |

Конюх (рабочее место) не сделан: нужен тип работы для не-ремесленного труда в `Jobs` (как ремесленник мастерской 4a-1).

## Следопыты — `data/balance/campaign.json scouting` (Г3, логика 4b-2)

| Число | Поле | Источник |
|---|---|---|
| здание следопытов | `scouting.building` = `scout_lodge` | [план] Г3 |
| 1–2 следопыта: не больше 2 в пути от одной хижины | `scouting.scoutsPerLodge` 2 | [план] Г3 |
| шаг вне карты 3 тика на клетку в каждую сторону (Чебышёв от хижины до центра лагеря) | `scouting.ticksPerTile` 3 | [выбрано]: шаг жителя `unit_villager.stepTicks` 3 |
| наблюдение у лагеря 375 тиков (час игры) | `scouting.lookTicks` 375 | [выбрано] |
| следопыт не вернётся: 100 ‰, при сборе набега лагеря 400 ‰ | `scouting.lossPermille` 100, `.gatheringLossPermille` 400 | [выбрано]: «может не вернуться под вылазку», риск выше, когда лагерь готовит набег |

## Грамоты — `data/balance/charters.json` (новый файл, схема `charters.schema.json`, Г2)

| Число | Поле | Источник |
|---|---|---|
| одна пара на ратуше II (эра `town`) | `charters.era` | [план] Г2 |
| первая бесплатно | `charters.firstFree` true | [план] Г2 |
| смена 300 золота | `charters.switchGold` 300 | [план] Г2 |
| новые бонусы через 7 дней, старые гаснут сразу | `charters.delayDays` 7 | [план] Г2 |
| «Крепкие стены» (`sturdy_walls`): стены и башни +20 % прочности | `wall_hp_permille` 200, `tower_hp_permille` 200 | [план] Г2 |
| ... котёл без досок | `cauldron_free` 1 | [план] Г2 |
| ... навеска баллисты вдвое быстрее | `ballista_fit_ticks_permille` 500 | [план] Г2 |
| ... гарнизон за стеной +50 морали | `garrison_morale_start` 50 | [план] Г2 |
| «Вольные дружины» (`free_companies`): припасы 3 → 5 дней | `march_supply_days` +2 | [план] Г2 (абсолютные 5 = 3 + 2) |
| ... марш +20 % | `march_speed_permille` 200 | [план] Г2 |
| ... разведка стареет вдвое медленнее | `intel_age_permille` 500 | [план] Г2 |

Идентификаторы грамот [выбрано]. **4b-1 (24.11.2026):** `cauldron_free` снимает всю цену навески котла (8 досок и 12 дерева), а не только доски: [выбрано], чтобы не писать id предмета в коде. **[логика] 4b-1:** выбор, смена, задержка, чтение эффектов; файл пока не обязателен для каталога (`ContentCatalog.Charters` может быть `null`, чтобы тесты на подмножестве файлов не ломались): 4b-1 делает его обязательным и правит `TestPaths`.

## Таверна — `data/buildings/buildings.json tavern.levels[0].tavern` (Г4, поток 4b-1)

| Число | Поле | Источник |
|---|---|---|
| слух «где руины с чертежом» 80 золота | `tavern.rumourGold` 80 | [план] Г4 |
| не чаще раза в день | `tavern.rumourCooldownDays` 1 | [план] Г4, крит. п. 5.7 |
| разведывает круг 8 клеток вокруг руин | `tavern.rumourRevealTiles` 8 | [выбрано]: меньше следа набега (`raids.json trackRevealTiles` 12), руины видны с запасом |
| ветеран: город 180, крепость 250, в лагере и деревне нет | `tavern.veteranGoldByEra` [0, 0, 180, 250] | [план] Г4; 0 в деревне [выбрано] по плану «180 (город) / 250 (крепость)» |
| раз в 3 дня | `tavern.veteranCooldownDays` 3 | [план] Г4 |
| ветеран — мечник | `tavern.veteranProfession` `guard` | [план] Г4, 05 §9 п. 5 |

## Пир эпохи — `data/balance/chief.json edicts[feast].eraFeast` (Г9, поток 4b-1)

| Число | Поле | Источник |
|---|---|---|
| «Праздник» при новой эпохе вне очереди, раз на эпоху | `edicts[feast].eraFeast` true | [план] Г9; «раз на эпоху» [выбрано] |

## Великая орда — `data/balance/chief.json horde` (Г7)

| Число | Поле | Источник |
|---|---|---|
| потолок 80 | `horde.cap` | [план] Г7, М4 |
| объявляет вождь при отношении ≤ −50 | `horde.declareRelationAtMost` -50 | [план] Г7, OD-A12 |
| 45-й день — нижняя граница | `horde.minDay` 45 | [план] Г7 |
| письмо за 5 дней | `horde.warnDays` 5 | [план] Г7 |
| гарнизоны × 600 ‰ | `horde.garrisonSharePermille` 600 | [план] Г7 |
| подчинённые с отношением < −30 идут в Орду | `horde.subjectRelationBelow` -30 | [план] Г7, К5 |
| отбитая Орда ослабляет твердыню на 60 % на 5 дней | `horde.weakenPermille` 600, `horde.weakenDays` 5 | [план] Г7 |
| мягкое поражение, если не отбита | `chief.json defeat` (был) | [план] Г7 |

«Порог злости или `might`» вождя (05 §4.4) отдельным числом не записан: твердыня сама требует `might` 150 (`races.json orc_stronghold`), порог злости читается из `raids.json`. Размер: «плюс машины твердыни» — без числа. **[логика] 4b-3:** `HordeRules`.

## Что осталось за потоками логики и оформления

- **4a-1:** секции `siege.json mantlet`, `ballistaFit`, `engines[].era / requiresBlueprint / shotCost`; тег `gate` для ворот; `wallDurability`; `loot.json engineBlueprints`; рабочее место ремесленника в мастерской.
- **4a-2:** `techOrder`, `growthPoints`, `floorDay`, `campBudgetPermille`, `growthPermille`, `craftPermille`, `mightGrowthCapPerDay`; машины в `army` и план набега.
- **4b-1:** `charters.json`; **4b-2:** `riders`, `scout_lodge`, `stable` (работники, приказ «Разведать»); **4b-3:** `horde`.
- **Тексты и арт (не в этом потоке):** ключи `building.{scout_lodge,siege_workshop,stable}.name / .desc` в `locale/strings.csv`, имена юнитов и грамот; процедурные картинки меню стройки и спрайты зданий и машин (`tools/artgen.sh`, `data/art/atlas.json`).
- **Тест, который меняет правило:** `CivilizationContentTests.EraLimitsGrowWithTheErasAndUpperLevelsCostGold` требует, чтобы лимит крепости был выше лимита деревни (кроме `luxury`); план задаёт `scout_lodge` 0/1/1/1, поэтому тест краснеет. Либо правило теста смягчают для хижины, либо план меняет лимиты на 0/1/1/2 (решает основной поток).
