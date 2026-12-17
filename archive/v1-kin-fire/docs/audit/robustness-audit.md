# Аудит устойчивости, производительности и безопасности

Дата: 30.10.2026. Состояние: `main` на коммите `d4ddf97` (формат сохранений v21). Только чтение кода: тесты и сборки не запускались, замеры взяты из готовых логов (`/private/tmp/claude-501/.../scratchpad/bench.log`, `mem.log`, `cov.log`) и из `docs/PROGRESS.md`.

## 0. Как читать

Приоритеты: **P0** блокирует публичный релиз или грозит потерей данных игрока; **P1** надо закрыть до закрытой беты; **P2** улучшение, можно после беты; **P3** замечание.

Оценки сложности «O(...)» и «мс» в разделе 2 — расчёт по коду, а не замер. Где замер есть, это сказано явно.

Что прочитано целиком: `src/Core/Save/*` (ключевые части), `Replay/*`, `DevConsole/DevConsole.cs`, `CommandLineParser.cs`, команды `save`/`load`/`give`, `Simulation.Step/Restore`, `JobRules` (Update, Haul, Garrison, Outposts), `Outposts`, `Storages`, `SettlementMaterializer` (Update, Wander), `CaravanRules.Update`, `FogRunLength`, `SimulationHost`, `CrashGuard`, `ExceptionLogger`, `ResourceBar`, `Hud`, `MinimapView.Refresh`, `tools/*.sh`, `ci.yml`. Остальной Core (около 55 тысяч строк) просмотрен выборочно через grep. `TownMarkets`, `TravelRules`, `AStarSearch`, `AgentMovement.Update`, `FogOfWar.Update` в деталях не разбирались: их оценки опираются на бенчмарки из PROGRESS.

## 1. Сводка

| № | Приоритет | Что | Где |
| --- | --- | --- | --- |
| 1 | P0 | Любое необработанное исключение в тике или в любом UI-узле закрывает игру без диалога, без аварийного сохранения и без отчёта (seed, тик, хвост лога) | `src/Game/CrashGuard.cs:52-66`, `Sim/SimulationHost.cs:204-243` |
| 2 | P0 | Ротация автосохранений необратима до записи нового файла: при устойчивом сбое записи (диск полон, нет прав) за M дней все автосохранения будут стёрты | `src/Core/Save/SaveSlots.cs:209-245` |
| 3 | P1 | Загрузка повреждённого сохранения может бросить исключение вне списка перехвата (`IndexOutOfRange`, `NullReference`, `KeyNotFound`, `Format`, `Overflow`) и уронить игру из меню вместо тоста | `src/Core/Save/SaveGame.cs:232`, `SaveMigrations.cs`, `Simulation.cs:305-313` |
| 4 | P1 | Защита от «бомбы распаковки» слишком мягкая: 512 МиБ после Brotli превращаются в многие гигабайты `JsonNode`; нет предела размера файла; список слотов парсит все тела целиком | `SaveGame.cs:18,98`, `SaveSlots.cs:332,377` |
| 5 | P1 | Позиции сущностей из сохранения не проверяются на попадание в карту | `Simulation.cs:305-313`, `ResidentRules.cs:203-239` |
| 6 | P1 | Консоль разработчика (`give`, `spawn`, `reveal`, `load`) доступна в релизной сборке по клавише `~` | `src/Game/Ui/DevConsolePanel.cs:67-75` |
| 7 | P1 | Кроссплатформенный детерминизм не доказан: Windows CI красный (G1), `FastNoiseLite` считает на `float` внутри, а ADR 0005 п.4 говорит о `double` | `docs/open-questions.md` G1, `WorldGen/Noise/FastNoiseLite.cs` |
| 8 | P1 | Худший тик не проверяется (бенчмарки утверждают только среднее); в PROGRESS зафиксированы худшие тики 10–24 мс против порога 8 мс; нет бенчмарков для аванпостов, конвоев, караванов, ожившего города | `tests/Core.Tests/*/*BenchmarkTests.cs`, `docs/PROGRESS.md` строки 166, 184 |
| 9 | P1 | Миникарта 2048²: полная перезаливка текстуры 16 МиБ + мипмапы при любом изменении тумана | `src/Game/World/MinimapView.cs:183-239` |
| 10 | P1 | Нет файла лицензии проекта и перечня сторонних лицензий; Godot, .NET, FastNoiseLite, JsonSchema.Net требуют уведомлений в поставке | корень репозитория |
| 11 | P2 | Горячие проходы по всем зданиям и жителям каждый тик: `WatchOutposts`, `ReconcileGarrisons`, `DispatchConvoys`, `Wander` | см. раздел 2 |
| 12 | P2 | Архитектурный тест проверяет только «нет ссылок на Godot»; остальной детерминизм держится на `BannedSymbols.txt` и дисциплине | `tests/Core.Tests/ArchitectureTests.cs` |
| 13 | P2 | CI: нет дымового теста на macOS и Windows, нет `permissions:`, нет `timeout-minutes`, действия не закреплены по SHA | `.github/workflows/ci.yml` |
| 14 | P2 | `tools/setup.sh` выполняет скачанный `dotnet-install.sh` без проверки хэша и без закрепления версии | `tools/setup.sh:46-48` |

## 2. Детерминизм

### 2.1 Что проверил и что нашёл

Результат положительный: нарушений правил ADR 0005 в логике не найдено.

| Проверка | Результат |
| --- | --- |
| `float`/`double`/`decimal`/`MathF` | Только `WorldGen` (`FastNoiseLite.cs`, `HeightStep.cs:114-129`, `ClimateStep.cs:37-38`, `ResourceStep.cs:216-223`, `GridOps.cs:13-25`). В остальном Core нет ни одного. |
| `DateTime`, `Stopwatch`, `Environment.*`, `Guid`, `System.Random`, `Parallel`, `async`, `Task` | Не найдено. Единственные упоминания времени: `CultureInfo.InvariantCulture` в форматировании и `DateTimeOffset` файловой системы в `SaveSlots` (время файла, не игры). |
| Культура | Везде `InvariantCulture` или `StringComparison.Ordinal`; культурно-зависимых `ToLower()`, `StartsWith("...")`, `string.Compare(` нет. |
| Итерация `Dictionary`/`HashSet` в логике | Все хранилища компонентов плотные (`Span<T>` по порядку id). Хэш-коллекции используются как множества и поиск (`taken`, `seen`, `components`, `standing`, `workplaces`, `rosters`), по ним не итерируют в порядке хэша. `WallLayer.Tiles` отдаёт `OrderBy(Key)`, замена слоя идёт через `SortedSet` (`WallLayer.cs:119`). Счётчики набегов — `SortedDictionary`. |
| Нестабильные сортировки | У всех `List.Sort` с лямбдой есть полный порядок (тай-брейк по тайлу, id, индексу): `AlarmRules.cs:390`, `RaidTactics.cs:275`, `JobRules.Train.cs:460,495,566`, `JobRules.Garrison.cs:261`, `SiegeHooks.cs:324,586`, `Arrivals.cs:245`, `VeinStep.cs:96,166`. `Sort()` без лямбды только по `int`. |
| Статические изменяемые поля | `Combat/CommandOrders.cs:160` `[ThreadStatic] _taken` (очищается перед использованием, строка 245); `Jobs/JobRules.Train.cs:538` `_circles` (чистый кэш геометрии под `lock`); `RaidTactics.cs:53` `_loot` и `CombatRules.cs:36` `_caches` (`ConditionalWeakTable` по `GameWorld`). Кэш `_loot` помечен как «не сохраняется, не хэшируется» (презентация), `_caches` производный. Влияния на состояние не нашёл. |
| Скрытое несохраняемое состояние в `GameWorld` | `_refusalWarningDays`, `_fullOutposts` (`GameWorld.cs:152-155`): презентация. После загрузки событие «аванпост полон» повторится один раз. Не нарушение, но возможный повод для «призрачного» тоста. |

### 2.2 Замечания

**P1. `FastNoiseLite` считает внутри на `float`, ADR 0005 п.4 этого не описывает.**
`WorldGen/Noise/FastNoiseLite.cs:126-146` (поля `float`), `544` (`(float)Math.Sqrt(f)`), `FNLfloat = double` (строка 55). ADR говорит: «шум на `double`, только `+ − × ÷ √`». Фактически градиенты, интерполяции и фрактальные суммы идут на `float`, потом результат умножается на `double`. Базовые операции IEEE детерминированы на x64 и arm64, пока JIT не сливает умножение со сложением в FMA. Сейчас .NET этого не делает, но гарантии в языке нет, а кросс-платформенной проверки нет (Windows CI красный, G1). Предложение: (а) закрыть G1 и зафиксировать в CI совпадение эталонных хэшей карты 512/1024/2048 на обеих ОС; (б) дополнить ADR 0005 п.4 фразой про `float` внутри `FastNoiseLite`; (в) для страховки перевести `FastNoiseLite` на `FNLfloat`/`double` целиком (сменит `contentHash`/эталоны карт: версия генератора, `WorldGenVersion`).

**P2. Архитектурный тест слабый.**
`tests/Core.Tests/ArchitectureTests.cs` проверяет одно: у сборки Core нет ссылок на `Godot*`. Остальное ловит только `BannedApiAnalyzers` (RS0030) по списку `BannedSymbols.txt`. Не ловится и не запрещено:

- любой `float`/`double` вне `WorldGen` (тип не запрещён);
- итерация `Dictionary`/`HashSet`, нестабильные `Sort` (правило проекта, анализатора нет);
- `Environment.ProcessorCount`, `Thread`, `Task.Run`, `System.Threading.Timer`;
- `System.Numerics.Vector*`, `System.Runtime.Intrinsics` (результат зависит от железа);
- `object.GetHashCode()`/`RuntimeHelpers.GetHashCode` (идентичность объекта);
- `RandomNumberGenerator`;
- `Math.Round/Floor/Ceiling` и `(int)` над double вне `WorldGen`.

Предложения: добавить в `BannedSymbols.txt` строки для `P:System.Environment.ProcessorCount`, `T:System.Threading.Thread`, `T:System.Numerics.Vector`, `T:System.Runtime.Intrinsics.Vector128`, `T:System.Security.Cryptography.RandomNumberGenerator`; добавить в `ArchitectureTests` рефлексивный тест «в Core вне пространства `Core.WorldGen` нет полей, параметров и локалей типов `float`/`double`» (через метаданные сигнатур) и тест «все статические поля Core — `readonly` или в белом списке». Это дёшево и ловит самую вероятную будущую регрессию.

**P3. Эталоны детерминизма есть, но запускаются только в `Category!=Benchmark&Category!=Simulation` на двух ОС.** Реплеи, хэши по подсистемам, «сохранить → загрузить → продолжить» работают (покрытие 85,6 %). Хороший слой. Слабое место ровно одно: Windows.

## 3. Производительность

### 3.1 Замеры против бюджета NFR-02 (тик ≤ 8 мс)

| Замер | Значение | Источник |
| --- | --- | --- |
| 1024², 100 жителей, 401 боец, средний тик | 0,23 мс (0,54 мс с покрытием/нагрузкой) | `mem.log`, `bench.log` |
| 2048², те же | 0,86 мс | `mem.log` |
| 100 жителей за работой 1024², средний / худший тик | 0,25–0,38 / 10–24 мс (повторный поиск пути после застревания, H3) | PROGRESS:166, :184 |
| 60 на 60 у частокола, p99 / худший | 1,1 / 4,6 мс | PROGRESS:878 |
| Генерация 2048² | до 6 с (бюджет 8 с) | `bench.log` `SaveSizeAndTime(2048) [6 s]`, `World2048StaysWithinTheBudget` |
| Куча 2048² | 109 МиБ; рабочий набор процесса тестов 194–234 МиБ (1090 МиБ вместе с приёмочными) | `mem.log` |

Среднее с запасом в 10 раз. Но:

**P1. Бенчмарки утверждают только среднее.** `Jobs/JobBenchmarkTests.cs:92`, `Simulation/TickBenchmarkTests.cs:39,88` — `Assert.InRange(average, ...)`. Худший тик печатается, но не проверяется. NFR-02 говорит «один тик ≤ 8 мс», а в PROGRESS есть худшие тики 10–24 мс. На ×4 допускается 4 тика за кадр (`TickScheduler`): при худшем тике 24 мс кадр может занять до 96 мс. Предложение: утверждать p99 ≤ 8 мс и худший ≤ 25 мс для Release; Debug не утверждать.

**P1. Нет бенчмарков для M5.** Ни один `*BenchmarkTests` не создаёт аванпост, конвой, караван, ожившее поселение людей (`SettlementMaterializer`), путешествие (проверено `grep -il "outpost|convoy|materializ"` по файлам бенчмарков: пусто). Все ниже перечисленные проходы работают именно там. Предложение: сценарий «аванпост с 20 жителями-шахтёрами и конвоем + 3 ожившие стоянки + 300 жителей + 2048²» с p99/worst.

### 3.2 Горячие пути тика (расчёт по коду)

Обозначения: R — жители (цель 100–300), B — все здания на карте, включая здания ожививших фракций (`world.Buildings` общий, не только игрока), C — ящики бригад, S — поселения, K — бойцы (R + орки, до 400+).

| Место | Что делает | Стоимость | Приоритет |
| --- | --- | --- | --- |
| `Jobs/JobRules.Garrison.cs:481` `ReconcileGarrisons` (вызов `JobRules.cs:56`, каждый тик) | `new Dictionary` для `rosters` и ещё один через `WorkplaceMap` (`:604`), `Content.Get<ProfessionDef>` на каждого жителя каждый тик | O(R) + 2 аллокации/тик. При R=300 около 30 КиБ мусора за тик, 300 КиБ/с | P2 |
| `JobRules.Garrison.cs:534` `WatchOutposts` (каждый тик) | цикл по всем зданиям, `Construction.DefOf` на каждое | O(B) каждый тик | P2 |
| `JobRules.Haul.cs:283` `DispatchConvoys` (каждый тик) | всегда проход по всем работам `world.Jobs.Values`; пока конвой ждёт — `IsAnyMemberExpected` → `ConvoyMembers` (`:79`) → для каждого ящика `Outposts.OfWorkplace` → `HasAny` O(B) + `At` O(B), затем на каждого члена `HasLoadFor` → `TryPlanHaul` → `Storages.FindNearest` O(B) | O(R) всегда; при ожидании O(C·B + M·B) за тик (M — члены конвоя). Пример: C=60, M=20, B=600 даёт порядка 50 тыс. итераций за тик | P2 |
| `JobRules.Haul.cs:206` `IsCalledByConvoy` | условие `sim.Tick % ThinkIntervalTicks == 0` совпадает у всех работающих жителей: все R жителей проверяют конвой в один и тот же тик раз в 10 тиков. Это синхронный всплеск, не усреднённая нагрузка. Каждая проверка: `ConvoyOutpostOf` → `HasAny` O(B), при аванпосте ещё `ConvoyCalls` → `ConvoyMembers` и `HaulsOf` O(R) | R·(B + C·B) в одном тике | P2, вероятный источник худших тиков после M5 |
| `JobRules.Haul.cs:378` `IsHaulValid` | на каждого носильщика каждый тик → `ConvoyOutpostOf` → `HasAny` O(B) | M·B | P2 |
| `Buildings/Outposts.cs:153` `HomeOf` (через `JobRules.Outposts.cs:15,20`, `JobRules.Haul.cs:75`) | `HasAny` (полный проход) + `At` (ещё один с `TryGetZone` на каждое здание) | 2·O(B) на вызов; вызывается из `Think`, парковки, выбора склада | P2 |
| `Economy/Storages.cs:74` `FindNearest`, `FindNearestHolding`, `RefusalOf` | линейный проход по всем зданиям, из них отсеиваются чужие уже внутри цикла | O(B) на каждую сдачу груза и каждый поиск склада. При 300 жителях с циклом работы около 10–30 с получается 10–30 вызовов в секунду, то есть около 20 тыс. итераций/с: терпимо, но B растёт с ожившими городами | P2 |
| `Factions/SettlementMaterializer.Life.cs:74` `Wander` (вызов `SettlementMaterializer.cs:127`, каждый тик) | при любом ожившем поселении с гражданскими: проход по всем боевым единицам (K до 400+), `new Dictionary` и `new List` каждый тик, `Content.Get<UnitDef>` на каждого | O(K) + 2 аллокации/тик | P2 |
| `SettlementMaterializer.Update` | O(S) за тик, `IsTargeted`, `IsQuiet` | мало | P3 |
| `DevConsole`, `TownMarkets.TryFindTown` | O(B) по запросу из UI | мало | P3 |

Что уже сделано хорошо: поиск работы ограничен бюджетом `JobSearch.TilesPerTick = 32768`, простаивающий житель удваивает интервал до 640 тиков, `PathRequestScheduler` ограничивает поиски путей за тик, туман пересчитывается по чанкам с версиями, `CombatRules` держит `TargetIndex` по корзинам.

Предложения по оптимизации (в порядке выгоды/риска):

1. **`Outposts.HasAny` в `GameWorld`.** Хранить счётчик аванпостов игрока в `GameWorld` (обновлять в `BuildingRules` при постройке/сносе/смене владельца), либо кэшировать на тик: `world.OutpostCountTick`. Это убирает O(B) из `HomeOf`, `OfWorkplace`, `ConvoyOutpostOf`, `IsHaulValid` и из ранних выходов. Файлы: `Buildings/Outposts.cs:212`. Производное состояние, в хэш не входит, эталоны не меняются.
2. **Список складов игрока.** Держать в `GameWorld` отсортированный по id массив индексов зданий-складов игрока (инвалидируется при изменении зданий). `FindNearest`, `FindNearestHolding`, `RefusalOf` (`Storages.cs:74-250`) идут только по нему. Складов десятки, а не сотни.
3. **`ReconcileGarrisons` и `WatchOutposts`.** Запускать при изменении (флаг «здания/бригады/жители изменились» в `GameWorld`) или раз в `ThinkIntervalTicks`, но не каждый тик. Поведение «каждый тик» описано в комментарии (`JobRules.Garrison.cs:478-480`), поэтому менять осознанно: событийные эталоны сдвинутся на несколько тиков. Минимум: переиспользуемые буферы вместо `new Dictionary` (поле в `GameWorld` или `ThreadStatic`, как `_taken`).
4. **Размазать `IsCalledByConvoy`.** Смещение `(sim.Tick + entity.Index) % ThinkIntervalTicks` вместо общего `Tick % N` (`JobRules.Haul.cs:206`). Меняет момент проверки у каждого жителя: детерминированно, но сдвинет эталоны. Вместе с п.1 всплеск исчезает.
5. **`DispatchConvoys`.** Собирать список конвоев один раз за тик и считать `ConvoyMembers` один раз на аванпост, а не на каждого члена (`IsAnyMemberExpected` → `HasLoadFor` на каждого).
6. **`Wander`.** Ранний выход, если нет ни одного бродящего гражданского; аллокации `spotsOf`/`moves` вынести в поля.

Всё это даёт выгоду только после появления бенчмарка из 3.1: сначала замерить, потом менять.

### 3.3 Масштабирование на 100–300 жителей и 2048²

- Среднее на 2048² при 100 жителях 0,86 мс. Рост ожидается линейным по R для проходов «все жители» и по R·B для `HomeOf`/конвоя. При R=300, B=600 оценка (не замер) 2–5 мс в тике с конвоем, всплески раз в 10 тиков выше. Бюджет 8 мс на среднем железе, а не на слабом (G3 открыт).
- Загрузка сохранения заново генерирует карту (`Simulation.cs:284`): на 2048² это до 2–6 с на главном потоке, без индикатора прогресса. P2: добавить экран «Загрузка…» и/или асинхронную загрузку `Restore` вне кадра.
- Автосохранение `Slots.Autosave` (`SimulationHost.cs:178-192`) сериализует и сжимает Brotli (качество 5) на главном потоке. Сейчас сохранения по 17 КиБ, проблемы нет; при росте тайловых изменений и тумана размер вырастет. P3: замерить после M6, при необходимости кодировать в фоне (состояние уже снимается синхронно через `CaptureState`).
- Размер сохранения как функция времени игры не замерян (замеры только на старте). P2: добавить в `LargeMapMeasureTests` замер после 100 игровых дней бот-симуляции.

### 3.4 Game-слой

**P1. Миникарта на 2048².** `MinimapView.cs:183-239`: текстура `size×size` RGBA (`:655`, 16 МиБ при 2048², плюс `_baseColors` 12 МиБ). При изменении версии любого чанка тумана: перепись пикселей чанка, затем `_image.SetData(...)` всего массива, `GenerateMipmaps()` и `_texture.Update(_image)`. Герой в движении открывает новые чанки почти каждый кадр. Это десятки миллисекунд на кадр в худшем случае (оценка, FPS в Godot на 2048² не мерили, open-questions AE5). Предложения: ограничить размер миникарты (например, 512×512 с усреднением), обновлять не чаще 4–5 раз в секунду, обновлять регион (`ImageTexture.UpdatePartial` в Godot 4.x, если доступен) вместо всей картинки, не пересчитывать мипмапы на каждом обновлении.

**P2. Мелочи в `_Process`.**
- `World/MinimapView.cs:130` `RaidMarks(Simulation, null)` каждый кадр: обход боевых единиц. Достаточно раз за тик.
- `Ui/ResourceBar.cs:77-105` каждые 6 кадров: 14 вызовов `Construction.CountAvailable`, каждый обходит все здания (`Construction.cs:332-354`) и считает ячейки. Один проход по складам с накоплением по предметам даст то же за O(B).
- `Ui/Hud.cs:118-150` каждые 6 кадров `CountPlaces` + `FoodSupply.DaysLeft`: O(R + B), безвредно. Кэш по тику (`sim.Tick` не изменился: пропуск) убирает все эти проходы на паузе.
- Частые `string.Create` в `Hud.cs:140` для ключа обновления: аллокация на каждый опрос, терпимо.

**P3.** `ResidentLayer._Process` перебирает `Dictionary<EntityId, Slot>` (порядок хэша), но это отрисовка, детерминизм не затрагивается.

## 4. Безопасность загрузки (сохранения, реплеи, консоль)

Сильные стороны: заголовок ограничен 4096 байтами (`SaveFormat.MaxHeaderBytes`), JSON парсится с запретом комментариев, хвостовых запятых и дубликатов, `MaxDepth` по умолчанию 64, DTO строгие (`UnmappedMemberHandling.Disallow`, `RespectRequiredConstructorParameters`), версия проверяется до миграций, неизвестный кодек, версия генератора и хэш карты дают отказ с причиной, `Restore` проверяет ссылки на сущности, слоты, профессии, дома (`RestoreHomes`), инвентари, пути движения, запечатанные запасы `FogRunLength.Decode` (использует `long` для суммы), порядок отложенных команд. Это сильно выше среднего.

### 4.1 Дефекты

**P1. Список перехвата при загрузке уже, чем набор возможных исключений.**
`SaveGame.cs:232` ловит `InvalidDataException`, `ArgumentException`, `InvalidOperationException`; `:206` на этапе миграций — `JsonException`, `NotSupportedException`, `InvalidOperationException`. Не ловятся `IndexOutOfRangeException`, `NullReferenceException`, `KeyNotFoundException`, `FormatException`, `OverflowException` (есть `checked` в `Position.FromTile`), `InvalidCastException`, `DivideByZeroException`, `OutOfMemoryException`. Код `SaveMigrations.cs` (1517 строк) работает с `JsonNode` и приведениями типов; `SaveSlots.TryReadInfo` (`:319`) уже ловит `FormatException`, а `SaveGame.Read` нет. Fuzz-тестов нет: `grep -i fuzz` по `tests` и `docs/PROGRESS.md` пусто, единственный тест повреждения — `SaveGameTests.CorruptedOrTruncatedBodyIsReported` (`:187`) с XOR каждого седьмого байта. Следствие: сохранение, которое парсится, но ломает `Restore` или миграцию иначе, чем перечислено, роняет игру из обработчика кнопки; `CrashGuard` закрывает процесс (см. P0 ниже).
Предложение: в `SaveGame.Read` для шагов 3 и 5 перехватывать `Exception` с фильтром «кроме `OutOfMemoryException`» и возвращать `SaveErrorKind.CorruptBody`/`InvalidState` с `ex.GetType().Name`. Добавить fuzz-тест: взять образцы v2…v21 из `Golden`, мутировать (флип битов, обрезка, замена чисел на `int.MaxValue`/`-1`/`0`, удаление и дублирование элементов массивов, замена `null`) тысячами итераций, утверждать «никогда не бросает, всегда `Succeeded` или `Error`».

**P1. Бомба распаковки и нет предела размера файла.**
- `SaveGame.cs:18` `MaxBodyBytes = 512 МиБ`. `JsonNode.Parse` на тело 512 МиБ строит дерево, которое в памяти больше исходного JSON в 10–30 раз (оценка): это порядка 5–15 ГиБ, то есть `OutOfMemoryException` или своппинг раньше, чем сработает любая проверка. Реальное сохранение сейчас 17 КиБ.
- `SaveGame.cs:98` и `SaveSlots.cs:332` `File.ReadAllBytes(path)` без проверки длины файла. `SaveGame.Read(Stream)` (`:70-85`) копирует поток целиком без предела.
- `SaveSlots.List()` (`SaveSlots.cs:326-341`) для каждого слота читает файл целиком, распаковывает и парсит всё тело как `JsonNode` только ради поля `tick`. Меню «Загрузить» с одним враждебным файлом `autosave_1.sav` зависнет или уронит игру до выбора слота.
- `Decompress` делает `data.ToArray()` лишней копией.
Предложение: (а) предел файла 64 МиБ (`new FileInfo(path).Length`) до чтения; (б) `MaxBodyBytes` 128 МиБ, а лучше 64 МиБ с запасом в 100 раз к текущему размеру; (в) `TryReadInfo` читать `tick` и карту из заголовка (добавить `tick`, `mapSize`, `difficulty` в заголовок v22) или `Utf8JsonReader` без построения дерева; (г) `MemoryStream` над `ReadOnlySpan` без копии.

**P1. Позиции из сохранения не проверяются на карту.**
`Simulation.cs:305-313`: для каждой позиции проверяется только `IsAlive`. `ResidentRules.Restore` (`:203-239`) проверяет наличие позиции и мувера, но не координаты; `AgentMovement.IsValidMover` (`AgentMovement.cs:371`) проверяет пути, но не `Position`. Позиция вне карты (например `X = int.MaxValue`, `Y = -1`) проходит, а затем `TileX/TileY` идут в индексы сетки проходимости, тумана, индексов целей. Подтверждение именно падения я не получил (код не запускал); отсутствие проверки подтверждено чтением. Предложение: в `Simulation.Restore` для игры с миром проверять `0 <= TileX,TileY < world.Size` для каждой позиции; то же для `Revealer`, зданий (есть `CheckFootprint`), `Mover` (путь уже проверяется) и всех сохранённых тайлов (`TargetTile`, `GoalTile` в `ResidentJob`, `EntryTile` отрядов: уже есть `t.TargetTile >= 0 && < tiles` в `FactionTable.cs:587`, но не везде).

**P2. Нет пределов на размеры коллекций.** Число жителей, зданий, отложенных команд, путей, записей лога, `Reservations` в сохранении не ограничено ничем, кроме размера файла. Команды из файла выполняются в тике с параметрами из DTO: количества (`GiveItemCommand.Count` и другие) проверяются при выполнении, но общий разбор «что будет при `int.MaxValue`» не сделан. Предложение: добавить в fuzz-тест пункт «числа на границах» и пределы: жителей ≤ 10 000, зданий ≤ 100 000, отложенных команд ≤ 10 000 (в `Restore`, рядом с проверкой порядка, `Simulation.cs:346-356`).

**P2. Реплеи.** `ReplayFile.Parse` (`ReplayFile.cs:~150-200`) без пределов размера строки и числа команд; `EndTick` — `long` без верхней границы: `ReplayPlayer.RunToEnd` (`ReplayPlayer.cs:107`) на файле с `endTick = long.MaxValue` крутится практически бесконечно. Реплеи в Game не используются (`grep ReplayRecorder src/Game` пусто), это артефакты тестов и отладки, поэтому P2. Предложение: предел `EndTick` (например 10 млн тиков) и размера файла в `Parse`, чтобы будущий «отчёт о падении с реплеем» не стал вектором.

**P2. Атомарность записи.** `AtomicFile.cs` корректна: файл `.tmp` в том же каталоге, `Flush(flushToDisk: true)`, `File.Move(overwrite: true)`. Не делается: `fsync` каталога после переименования (POSIX), очистка остаточных `*.sav.tmp` при старте (накапливаются после падений), проверка свободного места. Фиксированное имя `.tmp` безопасно при одном процессе, но две копии игры на одном профиле затрут друг друга. P3: очищать `*.tmp` при `Initialize`.

**P3. Консоль: ввод.** `DevConsole.Execute` перехватывает все исключения команд (`DevConsole.cs`, `catch (Exception ex)` с `#pragma warning disable CA1031`), имена сохранений проверяются `TryValidName` (буквы, цифры, `_`, `-`, до 64 символов): обхода каталога нет. Числа разбираются `TryParseInt` с `InvariantCulture`; `give` не ограничивает `count` сверху (`BuiltInCommands.cs:373-397`), берётся «сколько влезет». Парсер строки корректен. Замечание: консоль перетирает слоты игрока командой `save slot_1` (имя допустимо).

### 4.2 Консоль в релизе

**P1.** `Ui/DevConsolePanel.cs:67-75` открывается по `Key.Quoteleft` в любой сборке; проверок `OS.IsDebugBuild()` или `OS.HasFeature("editor")` нет. Читерские команды (`give`, `spawn`, `reveal`, `setprofession`, `raid`, `dev_caravan`) попадут к игрокам, а `load` подменяет симуляцию. Если это сознательное решение (`NFR-07` не оговаривает), нужно записать его в open-questions; иначе закрыть за флагом `--dev` или `OS.IsDebugBuild()`. Это же уберёт поверхность для краша из ввода игрока.

## 5. Устойчивость

**P0. Исключения закрывают игру без следа для игрока.**
Цепочка: исключение в `Holder.Current.Step()` (`SimulationHost.cs:228-231`) или в `_Process` любого узла → Godot ловит, логирует → `ExceptionLogger._LogError` (`ExceptionLogger.cs`) → `CrashGuard.ReportFailure` (`CrashGuard.cs:52-66`) → `tree.Quit(1)` отложенным вызовом. Нет: диалога игроку (`OS.Alert` не используется нигде, `grep` пусто), аварийного сохранения, файла отчёта, записи seed, тика, версии игры, `contentHash`, хвоста `SimLog`. Журнал `SimLog` живёт только в памяти (1024 события, `SimLog.cs:16`). Игрок теряет всё с последнего ежедневного автосохранения (до одного игрового дня), а разработчик получает только строку стека в `godot.log`.
Дополнительно: политика «любое исключение фатально» применяется и к косметическому коду (подсказки, тосты, миникарта, анимации): ошибка в иконке завершает сессию.
Предложения:
1. `SimulationHost._Process`: `try { Step } catch (Exception ex)` с вызовом `CrashReport.Write(ex, sim)` и показом модального окна с текстом «Игра остановлена. Автосохранение от дня N цело. Лог: <путь>» и кнопками «К меню» / «Выйти».
2. Отчёт `user://crashes/<номер>.txt`: версия игры и формата, `contentHash`, seed, размер карты, сложность, тик, исключение, хвост `SimLog` (последние 200 событий), ОС и версия Godot/.NET. Без имени пользователя и абсолютных путей (G2, чек-лист релиза п.8).
3. Состояние после исключения в тике «рваное» (`Tick++` уже выполнен, часть систем отработала): не сохранять его поверх автосохранений. Автосохранение предыдущего дня остаётся единственной точкой возврата.
4. Исключения вне симуляции (UI): логировать, считать, показывать тост, завершать только после N подряд за секунду.
5. Включить `ReplayRecorder` в Game (сейчас не используется) и класть реплей последних дней в отчёт: детерминизм Core позволяет воспроизвести падение у разработчика.

**P0. Ротация автосохранений.** `SaveSlots.cs:209-245`: состояние кодируется заранее (хорошо), но затем в `Guard` (1) удаляется самый старый `autosave_M`, (2) цепочка переименований сдвигает `1..M-1` вверх, (3) только потом `AtomicFile.WriteAllBytes` пишет `autosave_1`. Если шаг 3 падает (диск полон, антивирус держит файл на Windows, нет прав), `autosave_1` остаётся пустым, а на следующий день шаги 1–2 сдвинут и удалят ещё один. `AutosavePolicy.Poll` фиксирует день до записи и не повторяет (`SaveSlots.cs:390-405`), поэтому при постоянной ошибке цепочка уменьшается на один файл в игровой день, пока не исчезнут все. Сохранённые данные игрока потеряются при ошибке записи, о которой игрок узнаёт только из тоста «автосохранение не удалось».
Предложение: сначала записать `autosave_new.sav.tmp` целиком (что `AtomicFile` и так делает под именем `autosave_1.sav.tmp`), затем делать ротацию (удалить последний, сдвинуть, `File.Move(tmp, autosave_1)`). Если запись нового файла не удалась, ничего не удаляется.

**P1. Загрузка и «Продолжить».** `SimulationHost.LoadSlot` (`:140-158`) не ловит исключения (см. раздел 4). «Продолжить» выбирает самый новый слот по `Info` из заголовка (`FindNewest` по `FileTime`, `SaveSlots.cs:181`), а не по результату `Restore`; если тело повреждено, а заголовок цел, игрок получает «не удалось загрузить» без отката на следующий по возрасту слот. Предложение: цикл «пробовать слоты от нового к старому, пока не загрузится», с тостом «загружен резервный слот».

**P1. Ошибка контента при старте.** `SimulationHost.Initialize` (`:97-115`): при ошибке загрузки данных `GD.PushError` и `Quit(1)`: игрок видит исчезающее окно. Предложение: `OS.Alert` с текстом ошибки и путём лога (это один вызов).

**P2. Права записи и каталог.** `GameSettings.SaveDirectory` = `user://saves`; запись обёрнута (`Guard` ловит `IOException` и `UnauthorizedAccessException`), ошибка идёт в тост. Отсутствует проверка «каталог доступен для записи» при старте и предупреждение игроку заранее; `SaveSlots.List` молча покажет пустой список. `UserSettings` корректно переживает отсутствие файла (`ConfigFile.Load` с кодом ошибки).

**P2. Логирование и приватность (G2).** Не задано в `project.godot`: `debug/file_logging/*`; применяется умолчание Godot (проверить на целевых сборках). Сообщения `GD.PushWarning($"Cannot load {id}: {result.Error?.Message}")` содержат полный путь (`SaveGame.ReadFile`, `$"Cannot read save '{path}': ..."`), а он включает имя пользователя ОС. Для критерия релиза п.8 (приватных данных в логах нет) нужно обрезать путь до имени слота. Предложение G2: локальный отчёт, который игрок прикладывает сам (так и записано в open-questions), плюс кнопка «Открыть папку отчётов».

**P3.** `RunTravelFrame` (`SimulationHost.cs:245-273`) корректно ограничен бюджетом 12 мс и 3000 тиками, а `Scheduler.Advance` — 4 тиками на кадр. После падения через ×4 цикл `for (int i = 0; i < ticks; i++) Step()` не имеет обработки: см. P0.

## 6. Зависимости и лицензии

| Компонент | Версия | Где | Лицензия | Замечание |
| --- | --- | --- | --- | --- |
| .NET SDK | 10.0.402 (`global.json`, `rollForward: latestFeature`) | сборка | MIT | `setup.sh` ставит канал 10.0 без закрепления версии |
| Godot (mono) | 4.7.2 | движок, экспорт | MIT | в поставку нужно включить уведомления Godot (`COPYRIGHT.txt`, лицензии сторонних библиотек движка, FreeType, HarfBuzz и т.д.); сейчас этого нет |
| System.IO.Hashing | 10.0.13 | Core | MIT | нужен для XxHash3, пакет Microsoft |
| Microsoft.CodeAnalysis.BannedApiAnalyzers | 5.6.0 | Core (только сборка, `PrivateAssets=all`) | MIT | в поставку не попадает |
| JsonSchema.Net | 9.4.1 | `Core.Tests` (в `Directory.Packages.props` помечен «Core», но Core его не использует) | MIT | только тесты; метка группы в файле путает |
| xunit.v3.mtp-off 4.0.2, xunit.runner.visualstudio 4.0.1, Microsoft.NET.Test.Sdk 18.11.0, coverlet.collector 10.1.0 | | тесты | Apache-2.0 / MIT | не в поставке |
| dotnet-reportgenerator-globaltool | 5.5.11 (`.config/dotnet-tools.json`) | CI | Apache-2.0 | не в поставке |
| FastNoiseLite | исходник в `WorldGen/Noise/FastNoiseLite.cs` | Core | MIT, заголовок сохранён | в поставке нужно уведомление об авторе (Jordan Peck): сейчас лицензия лежит только внутри исходника |
| Шрифты | не найдены (`.ttf/.otf/.woff` в репозитории нет; используется встроенный шрифт Godot) | | Godot по умолчанию: Open Sans (Apache-2.0) | подтвердить, что экспортированная сборка не подтягивает системных шрифтов |
| Арт | процедурный (`tools/ArtGen`, `src/Game/art/atlas_*.png`) | | собственный | зафиксировать в документе, что внешних ассетов нет |
| Звук | не найден (`UserSettings`: «звука пока нет») | | | при появлении звука заводить `docs/licenses` с записью на каждый файл |

Известные уязвимости по имени и версии определить без сетевого доступа нельзя; все пакеты свежие (10.x, 5.x). `NuGetAudit` включён по умолчанию в .NET 10; в `Core.csproj` `TreatWarningsAsErrors=true`, поэтому известная уязвимость в пакете Core роняет сборку (NU1901–NU1904 как ошибка). В `Game.csproj` предупреждения не ошибки (ADR 0002), поэтому уязвимость зависимости Game не остановит сборку. Файлов блокировки (`packages.lock.json`) нет: `RestorePackagesWithLockFile` не включён; восстановление зависит от `nuget.org` на момент сборки.

**P1.** Нет `LICENSE` проекта, нет `THIRD-PARTY-NOTICES`. Для публичной игры нужно: файл лицензий в корне и в экспорте (`include_filter` добавить), уведомление Godot (требование MIT и сторонних частей движка), FastNoiseLite, Microsoft-пакеты в экспорте, если они лежат в `.dll`. Чек-лист релиза п.12 («лицензии проверены») сейчас не выполним без этого файла.

**P2.** Закрепить версии: `RestorePackagesWithLockFile` + `packages.lock.json`; `global.json` на точную версию с `rollForward: disable` для релизной сборки; CI-шаг `dotnet list package --vulnerable --include-transitive`.

## 7. Сборка, экспорт, CI

### 7.1 Скрипты `tools/*.sh`

Все `.sh`, кроме `env.sh` (его только подключают), начинаются с `set -euo pipefail` (`hook-build.sh` с `set -uo pipefail` намеренно: хук должен вернуть код 2). Кавычки и `"$ROOT"` расставлены аккуратно; `sync-data.sh` обходит файлы через `-print0`/`read -d ''`. Паритет `.ps1`: есть для каждого `.sh`, кроме `setup.sh` («только bash» заявлено в CLAUDE.md). Расхождения и замечания:

- **P2** `tools/export.sh:19` `godot_run --import >/dev/null 2>&1 || true` проглатывает ошибки импорта; после `--export-release` нет проверки, что файлы `out/macos/Game.zip` и `out/windows/Game.exe` появились и не пусты. Windows-вариант (`export.ps1`) код возврата проверяет, bash-вариант полагается на `set -e` и код выхода Godot. Предложение: `test -s` для обоих файлов.
- **P2** `tools/setup.sh:46-48`: `curl ... dot.net/v1/dotnet-install.sh | bash` без проверки хэша и без `--version`. Версия SDK из `global.json` и версия, которую поставит канал 10.0, могут разойтись. Godot и шаблоны проверяются по SHA-512 (хорошо). Предложение: `--version 10.0.402` из `global.json`, скрипт скачивать с закреплённого адреса и проверять хэш.
- **P2** `tools/smoke.sh:32` `--import ... || true`: нормально для первого запуска, но при реальной ошибке импорта причина видна только в `import.out`; вывод не печатается. Достаточно `tail` при `FAIL`.
- **P3** `tools/env.sh` жёстко пропишет `Godot_mono.app` для macOS; запуск на Linux в CI идёт через ветку `CI` и `GODOT_BIN`. Для Windows `env.ps1` отдельный.
- **P3** `export_presets.cfg`: `bundle_identifier="com.example.game"`, `codesign=0`, `notarization=0`, для Windows `modify_resources=false` (нет значка и данных версии). Для публичного релиза обязательны: нормальный идентификатор, подпись и нотаризация macOS (без них Gatekeeper блокирует запуск), значок и метаданные Windows.
- **P3** `Game.csproj` без `TreatWarningsAsErrors` (решение ADR 0002 из-за диагностик Godot): предупреждения Game не блокируют, можно включить `WarningsAsErrors` для выбранных кодов (CS8600-серия, CA2000).

### 7.2 CI (`.github/workflows/ci.yml`)

Что реально проверяется:

| Задание | ОС | Что |
| --- | --- | --- |
| `core` | macOS, Windows | сборка Release `Game.sln`, тесты без `Benchmark` и `Simulation` с покрытием, актуальность схем (`git diff --exit-code data/schema`), порог покрытия 70 % (только macOS) |
| `benchmarks` | macOS, Windows | бенчмарки, **`continue-on-error: true`**: информационно, красными не станут |
| `simulation` | macOS, Windows | бот-симуляции с эталонными CSV, обязательное |
| `smoke` | только `ubuntu-latest` | запуск Godot headless, `tools/smoke.sh` |

Замечания:

- **P1** Дымовой тест игры идёт только на Linux, которого нет в MVP (NFR-05: macOS и Windows). Экспорт под macOS и Windows в CI не собирается и не запускается. Игра на целевых ОС проверяется только руками на macOS. Предложение: добавить `smoke` для `macos-latest` и `windows-latest` (на Windows нужен `tools/smoke.ps1`, он есть) и job `export` с артефактом.
- **P1** Windows красный (`quality-plan.md` раздел 1 и G1 в open-questions); причина не установлена. Это блокирует чек-лист релиза п.1 и п.3.
- **P2** Нет блока `permissions:` (по умолчанию токену выдаются права репозитория); для публичного репозитория ограничить `contents: read`. Нет `timeout-minutes`, нет `concurrency` (повторные коммиты запускают параллельные прогоны). Действия закреплены по тегам (`actions/checkout@v7`, `setup-dotnet@v6`, `upload-artifact@v7`, `chickensoft-games/setup-godot@v2.4.3`), а не по SHA. `setup-godot` — сторонний действие, его стоит закрепить по SHA в первую очередь.
- **P2** `benchmarks` с `continue-on-error` не защищает NFR-02/03 от регрессии. Предложение: оставить информационным по времени, но сделать обязательным вариант с «щадящим» порогом (в 3 раза выше локального) и утверждением p99.
- **P2** Нет шага проверки уязвимостей (`dotnet list package --vulnerable`), нет проверки форматирования (`dotnet format --verify-no-changes`), нет запуска тестов на Linux (ради проверки кроссплатформенности и будущего v1).
- **P3** Покрытие считается и порог проверяется только на macOS-задании; Windows-покрытие собирается, но не проверяется.

## 8. Быстрые правки (тривиальные и однозначные)

Каждый пункт можно сделать отдельным небольшим коммитом без изменения эталонов.

1. `SaveSlots.Autosave`: писать новый файл во временное имя до ротации (раздел 5, P0). Тест: имитировать недоступную запись, убедиться, что прежние автосохранения целы.
2. `SaveGame.cs:98` и `SaveSlots.cs:332`: проверять `new FileInfo(path).Length` против предела 64 МиБ до `ReadAllBytes`.
3. `SaveGame.cs:18`: снизить `MaxBodyBytes` с 512 МиБ до 64–128 МиБ.
4. `SaveGame.cs:232` и шаг миграций `:206`: расширить перехват до `Exception` кроме `OutOfMemoryException`, возвращать `CorruptBody`/`InvalidState` с типом исключения.
5. `Simulation.Restore`: проверка `0 <= TileX,TileY < world.Size` для каждой позиции и ревилера; тест на позицию вне карты.
6. `SimulationHost.Initialize`: `OS.Alert` перед `Quit(1)`.
7. `SimulationHost.LoadSlot`: обернуть вызов в `try/catch (Exception)`, возвращать `ui.toast.load_failed`.
8. `DevConsolePanel._UnhandledInput` (`:67-75`): ничего не делать вне `OS.IsDebugBuild()` или без флага `--dev` (если владелец подтвердит).
9. `GD.PushWarning` в `LoadSlot`/`SaveToSlot` (`SimulationHost.cs:147,166`): писать `id`, а не путь из `Error.Message`; в `SaveGame.ReadFile` (`:101`) заменить `'{path}'` на имя файла.
10. `BannedSymbols.txt`: добавить `P:System.Environment.ProcessorCount`, `T:System.Threading.Thread`, `T:System.Numerics.Vector`, `T:System.Security.Cryptography.RandomNumberGenerator`.
11. `ci.yml`: `permissions: contents: read`, `timeout-minutes: 30` у каждого задания, `concurrency` с `cancel-in-progress`.
12. `ci.yml` smoke: добавить `macos-latest` и `windows-latest` в матрицу (после зелёного Windows `core`).
13. `tools/export.sh`: после экспорта `test -s "$out/macos/Game.zip" && test -s "$out/windows/Game.exe"`.
14. `tools/setup.sh`: `--version` из `global.json`.
15. `Directory.Packages.props`: метку группы `Label="Core"` разделить на `Core` и `Tests` (JsonSchema.Net тестовый).
16. Корень: добавить `LICENSE` и `THIRD-PARTY-NOTICES.md` (Godot, FastNoiseLite, пакеты .NET), включить в `export_presets.cfg` `include_filter`.
17. `ArchitectureTests`: добавить рефлексивную проверку «нет `float`/`double` в Core вне `Core.WorldGen`».
18. `ReplayFile.Parse`: предел `EndTick` и размера входа.
19. PROGRESS/ADR 0005 п.4: дописать, что `FastNoiseLite` использует `float` внутри.
20. Очистка `*.sav.tmp` в каталоге сохранений при старте.

## 9. Чего нет, что стоит добавить в план качества

- Fuzz сохранений и реплеев (в `quality-plan.md` «Fuzz» значится как слой для M3; фактически его нет).
- Бенчмарк M5 с p99 и худшим тиком (раздел 3.1).
- Нагрузочный замер Godot (FPS при NFR-01 на 1024², память процесса с рендером, AE5): Game-слой без единого замера производительности под нагрузкой жителей; `tools/bench-render.sh` есть, результат в PROGRESS не отражён.
- Тест «сохранение v21 после 100 игровых дней бота загружается и продолжается с теми же хэшами» (есть для сценариев M5 в `M5AcceptanceTests`, но не для долгой бот-игры).
- Матрица ОС для проверки эталонных хэшей карты (G1).
