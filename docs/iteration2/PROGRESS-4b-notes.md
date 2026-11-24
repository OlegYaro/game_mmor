# Волна 4b: заметки к PROGRESS

## Поток 4b-1 «Грамоты и таверна» (Г2, Г4, Г9; 24.11.2026)

Решения — ADR 0037 (статус «предложено», разделы 4b-2 и 4b-3 оставлены пустыми). Ответы владельца на вопросы 6 и «05 Q3» не получены: взяты рекомендованные варианты 06 §5.1 и §5.2.

- **W4B1-1. Грамоты ратуши (Г2).** `CharterRules` и команда `choose_charter`: выбор с эры `town`, первая бесплатно и сразу, смена 300 золота, старые эффекты гаснут сразу, новые через 7 дней. «Крепкие стены»: полная прочность стен и башен игрока +20 % (`Fortifications.FullHp`), котёл без материалов, навеска баллисты вдвое быстрее, отряд на стене +50 морали. «Вольные дружины»: припасы 5 дней, марш +20 %, разведка игрока стареет вдвое медленнее. `charters.json` стал обязательным.
- **W4B1-2. Таверна (Г4).** `TavernRules`, команды `buy_rumour` и `hire_veteran`, числа в новой секции `buildings.json tavern.levels[0].tavern`. Слух за 80 раз в день разведывает ближайшие неизвестные руины (чертёж не продаётся). Ветеран 180 (город) / 250 (крепость) раз в 3 дня: житель, сразу мечник ближайшей казармы с местом, меч со склада.
- **W4B1-3. Ветеран вне порога жителей.** `Construction.EraPopulation` (жители без ветеранов) читают эра по населению, требование `population` ратуши и предел эпохи для пришлых (`Arrivals`). Ветеран попадает в список до пересчёта `ReachedEra` (`ResidentRules.SpawnVeteran`).
- **W4B1-4. Пир эпохи (Г9).** `EdictDef.eraFeast` у «Праздника»: при новой эпохе он выпускается в обход отдыха и предела указов, один раз на эпоху (`EdictRules.EraFeastOpen`, `EraFeastState`).
- **W4B1-5. Сохранение.** Три хвостовых блока v25 без новой версии формата: `charter`, `tavern`, `eraFeast`; каждый пишется, только когда использован, и не попадает в хэш до того. Хэши: грамота и пир — подсистема `pois` после вождя, таверна — `economy`. Такты — две строки в `ChiefSystem`.
- **W4B1-6. Тесты.** `Buildings/CharterTests` (8), `Economy/TavernTests` (7), `Heroes/EdictTests` (+2), `Save/SaveGuardTests` (новые команды и блоки). Сохранение посреди задержки смены грамоты и сразу после найма ветерана (он идёт в казарму) идёт тик в тик.
- **W4B1-6а. Проверки.** Сборка 0 предупреждений; `--filter "Category!=Simulation&Category!=Benchmark"`: 2884 зелёных, 23 красных, 6 пропущено. Красные: 22 эталона Replay/Golden (`GoldenReplayTests`, `M2/M3a/M4Raid/M4Siege/ResidentScenarioTests`) — `contentHash` 24db68c7cbeca7b3 → 99e77ea9906621a3 из-за новых полей данных (`tavern`, `eraFeast`), пересоздаёт основной поток; `CivilizationContentTests.EraLimitsGrowWithTheErasAndUpperLevelsCostGold` — красный с 4a-0 (`scout_lodge` 0/1/1/1, см. `numbers_map`). `tools/smoke.sh` — OK.
- **W4B1-7. Вне списка владения тронуто:** `src/Core/Siege/Fortifications.cs` (`FullHp`), `src/Core/Siege/SiegeWorks.cs` (`CauldronCost`), `src/Core/Siege/Engines/BallistaFits.cs` (`FitTicks`), `src/Core/Combat/Squads.cs` (мораль на стене), `src/Core/Raids/CampaignRules*.cs`, `CampaignEstimate.cs` (`SupplyDays`, `MarchTicks`), `src/Core/Raids/Intel.cs` (старение), `src/Core/Residents/ResidentRules.cs` (`SpawnVeteran`), `src/Core/Simulation/GameWorld.cs`, `Systems.cs`, `src/Core/Heroes/ChiefRules.cs` (виды событий), `src/Core/Content/*Definitions.cs`, `ContentCatalog.cs`, `data/balance/chief.json` (`eraFeast`), `data/buildings/buildings.json` (секция таверны), схемы `buildings`, `chief`, `tests/Core.Tests/Content/TestPaths.cs`, `CivilizationContentTests.cs`.
- **W4B1-8. Не сделано.** Интерфейс (4b-4), боты лестницы (4b-5). `cauldron_free` снимает всю цену котла (8 досок и 12 дерева), а не только доски — [выбрано], записано в `numbers_map`.

### Как подключить хвостовые блоки 4b-2 и 4b-3 (для основного потока)

По образцу блоков 4b-1 (класс состояния с `IsDefault`, `WriteState`, `Write`, статическим `Read(Simulation, Dto?)`):

1. `src/Core/Simulation/GameWorld.cs`: свойство `public <Ns>.<X>State <X> { get; } = new();`.
2. `src/Core/Simulation/Simulation.cs`: `World?.<X>.WriteState(w);` в адаптер нужной подсистемы (`_poisState`, `_economyState` или `_combatState`; блоки фракций — в `FactionTable.WriteState`).
3. `src/Core/Save/SaveDtos.cs`: в конец `SaveBodyDto` (или `FactionsDto`) — `[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] <Ns>.<X>Dto? <X> = null`.
4. `src/Core/Save/SaveGame.cs`: в `ToBytes` — `<X> = world.<X>.Write(...)` рядом с `Charter = …`; в `ReadChecked` — `?? <Ns>.<X>State.Read(simulation, bodyDto.<X>)` в цепочку блоков 4b-1.
5. `tests/Core.Tests/Save/SaveGuardTests.cs`: запись `["SaveBodyDto.<x>"] = "…"` в `_dtoOnly`; команды — в `_mapped`, `CommandsRoundTripThroughDtos`, `CommandDtos.cs` (`JsonDerivedType`, `FromCommand`, DTO).
6. Такт: строка в `ChiefSystem.Update` (`src/Core/Simulation/Systems.cs`) после строк 4b-1 или своя система (тогда поправить списки систем в `SimulationTests` и `M4FrameworkTests`).
