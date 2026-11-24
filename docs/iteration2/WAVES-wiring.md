# Подключение в общих файлах (итерация 2)

Потоки, которым нельзя править общие места (`Simulation.cs`, `Save*`, `GameRoot`), пишут сюда, какие строки и куда вставить владельцу.

## 2-D «Производство»: `Workshop.Keep` и окно «Производство»

Код готов в ветке `iteration-2-w2d-prod`: поле `Workshop.Keep` (хэшируется хвостом с маркером −291 только при `Keep ≠ 0`), команда `SetWorkshopKeepCommand` (`set_workshop_keep`), класс `Core.Economy.WorkshopKeepState` (`Write`/`Read`, DTO `WorkshopKeepDto` и `SetWorkshopKeepCommandDto` лежат в том же файле). Своего `Tick` у «держать N» нет: работа ремесла читает запас, когда ищет дело (`WorkshopKeepState.CyclesWanted` в `JobRules.Craft.cs`), поэтому в `Simulation.cs` ничего не подключается.

До подключения красные: `SaveGuardTests.EveryCommandHasADtoWithItsKind`, `SaveGuardTests.EveryStateMemberIsSavedOrExcluded`; `Keep` не попадает в файл сохранения (новая мастерская после загрузки остаётся без «держать N»).

### 3a-2, `Save*` (формат v24 без бампа, поле с естественным умолчанием, ADR 0028)

1. `src/Core/Save/SaveDtos.cs`, `ComponentsDto` — последним параметром после `GarrisonOrder`:
   ```csharp
   [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<WorkshopKeepDto>? WorkshopKeep = null
   ```
   (в `<param>` описания: «Iteration 2 (В5): the «держать N» of the workshops that have one, ascending; a v24 field with a natural default, absent: every keep 0»). Нужен `using Core.Economy;`, если его нет.
2. `src/Core/Save/SaveMapper.cs`, сборка `new ComponentsDto(...)` (строка ~134): последним аргументом
   `WorkshopKeep: world is null ? null : WorkshopKeepState.Write(world.Workshops)`.
3. `src/Core/Save/SaveMapper.cs`, `new WorldState(...)` (строка ~491): вместо
   `components.Workshop.Select(w => ToWorkshop(w, content)).ToArray(),` —
   `WorkshopKeepState.Read(components.Workshop.Select(w => ToWorkshop(w, content)).ToArray(), components.WorkshopKeep),`
   (`Read` бросает `InvalidDataException` на неверную запись; «держать» вместе с заказом отвергает `WorkshopRules.Restore`).
4. Проверка «тело без мира пустое» (`SaveMapper.cs` ~442, где `components.Workshop.Count != 0`): добавить `|| (components.WorkshopKeep?.Count ?? 0) != 0`.
5. `src/Core/Save/CommandDtos.cs`: атрибут `[JsonDerivedType(typeof(Core.Economy.SetWorkshopKeepCommandDto), SetWorkshopKeepCommand.KindName)]` в конец списка и ветка в `FromCommand` перед `_ =>`:
   `SetWorkshopKeepCommand c => new Core.Economy.SetWorkshopKeepCommandDto(c.Building.Index, c.Building.Generation, c.Count),`
6. `tests/Core.Tests/Save/SaveGuardTests.cs`:
   - `_mapped`: `["Workshop.Keep"] = ["WorkshopKeepDto.keep"]`; запись ключуется сущностью мастерской, поэтому `"WorkshopKeepDto.index"` — в список `["EntityId.Index"]`, `"WorkshopKeepDto.generation"` — в `["EntityId.Generation"]`;
   - команды: `["SetWorkshopKeepCommand.Kind"] = ["CommandDto.kind"]`, `["SetWorkshopKeepCommand.Building"] = ["SetWorkshopKeepCommandDto.index", "SetWorkshopKeepCommandDto.generation"]`, `["SetWorkshopKeepCommand.Count"] = ["SetWorkshopKeepCommandDto.count"]`; `"SetWorkshopKeepCommandDto.index"`/`.generation` — в списки `EntityId.Index`/`EntityId.Generation`;
   - `_excluded`: `["Workshop.HasOrder"] = "Derived from Ordered and Keep."`, `["Workshop.IsKeeping"] = "Derived from Keep."`;
   - `CommandsRoundTripThroughDtos`: `new SetWorkshopKeepCommand(new Core.Entities.EntityId(12, 3), 20),`.
7. Тест сохранения посреди «держать N» уже есть (`Economy/WorkshopKeepTests.ASaveInTheMiddleOfAKeepContinuesLikeTheUninterruptedGame`): после подключения из него можно убрать ручной перенос `Write`/`Read` — `SaveGame.Read` вернёт `Keep` сам. Образец `save_v24.sav` и все сохранения без «держать N» остаются байт в байт.

### 2-A / владелец `GameRoot` (окно «Производство», клавиша P)

1. `src/Game/Gameplay/GameRoot.tscn`: узел рядом с `StorageWindow`:
   ```
   [ext_resource type="Script" path="res://Ui/ProductionWindow.cs" id="NN_prodwin"]
   [node name="ProductionWindow" type="PanelContainer" parent="Ui/Root"]
   script = ExtResource("NN_prodwin")
   ```
2. `src/Game/Gameplay/GameRoot.cs`, `WireWindows`: `var production = GetNode<ProductionWindow>("Ui/Root/ProductionWindow");`, `production.Bind(host);`, и в каждую строку `X.Opened += () => { ... }` добавить `production.Close();`, плюс `production.Opened += () => { residents.Close(); storage.Close(); factions.Close(); trade.Close(); hero.Close(); };`. Кнопка окна (иконка `win_production` уже в `icons.json`) — у 2-F в `WindowButtons.cs`: событие `ProductionRequested += production.Toggle`.
3. `MomentDirector.cs:652` и `TopBarSmoke.cs:141` (списки окон) — добавить `"Ui/Root/ProductionWindow"`.
4. Снимки: сцена `UI_SHOTS_SCENE=production` сейчас сама создаёт окно под `UiRoot`; после подключения `UiShots.Production.cs` может брать узел `Ui/Root/ProductionWindow`.

# Строки подключения в чужих общих файлах (итерация 2, ядро 3a)

Каждый поток, которому нужна строка в чужом общем файле (`Simulation.cs`, `Save*`, `GameRoot`, файлы другого потока), пишет её здесь: куда, что и зачем. Вносит владелец файла или основной поток при слиянии.

## Поток 3a-6 «Театр боя: Core» (Б21, ADR 0038)

Всё ниже уже есть в коде 3a-6 как API; пока строки не внесены, театр не открывается и игра ведёт себя как до 3a-6 (тесты 3a-6 сами зовут систему после шага: `tests/Core.Tests/Battle/BattleTestWorld.Step`; после подключения системы хелпер это видит и сам звать перестаёт).

### 1. Система `battle` — поток 3a-1, `src/Core/Simulation/Simulation.cs`

В `CreateDefaultSystems()` сразу после `new CombatSystem(),` (до `new LairSystem(),`):

```csharp
        new Battle.BattleSystem(),
```

Тесты порядка систем — добавить `"battle"` между `"combat"` и `"lairs"`:
- `tests/Core.Tests/Simulation/SimulationTests.cs:32`;
- `tests/Core.Tests/War/M4FrameworkTests.cs:89`.

Хэш: подсистема `combat` пишет театры (маркер −380) только после первого открытого театра, так что строка сама по себе эталонов не меняет.

### 2. Павшие поимённо — поток 3a-1, `src/Core/Combat/CombatRules.cs`

В `Kill(...)` первой строкой после `c = c with { Hp = 0, ... };` (жертва ещё жива в хранилищах, имя жителя доступно), с видом удара, которым 3a-1 уже владеет по Б2 (`HitKind` из `CombatHit`):

```csharp
        Battle.BattleRules.OnFell(sim, entity, killer, cause);
```

Для этого `Kill` получает параметр `HitKind cause` (его знают вызовы: ближний удар, стрела, камень, болт, таран, масло, падение). Без строки список павших в `BattleResult` пуст. Герой без сознания — не павший: `OnFell` его пропускает сам.

### 3. Хвостовой блок театров v24 — поток 3a-2, `src/Core/Save/*`

`SaveDtos.cs`, в конец `SaveBodyDto(...)` поле с естественным умолчанием:

```csharp
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Core.Battle.BattleTheatresDto? Battles = null
```

`SaveGame.ToBytes`, вместо `SaveMapper.ToBody(state, simulation.Content)`:

```csharp
SaveMapper.ToBody(state, simulation.Content) with { Battles = simulation.World?.Combat.Battles.Write(simulation.Content) }
```

`SaveGame.Read`, шаг 5, сразу после `Simulation simulation = Simulation.Restore(content, state, log);`:

```csharp
            if (Core.Battle.BattleTheatreState.Read(simulation, bodyDto.Battles) is { } battles)
            {
                return new SaveLoadResult(null, headerDto, version, new SaveError(SaveErrorKind.InvalidState, $"Save describes an invalid state: {battles}"));
            }
```

`SaveJsonContext` новых атрибутов не требует (типы блока вложены в `SaveBodyDto`). Блок пишется только после первого театра: `save_v24.sav` и фикстура `town_army_march_v24.sav` остаются байт в байт. В v25 (3b-1) блок переезжает в формат как есть.

Команда «К обороне» (`battle_prepare`). Сама команда не добавлена в 3a-6: `SaveGuardTests` требует DTO на каждую команду, а DTO живут в `Save*`. Правило уже есть — `Battle.BattleRules.Prepare(sim)` (вид — `BattleRules.PrepareKind`). 3a-2 добавляет запись команды рядом с прочими командами обороны (`src/Core/Simulation/DefenceCommands.cs`) и её DTO:

```csharp
/// <summary>«К обороне» (iteration 2, Б21, <see cref="Battle.BattleRules.Prepare"/>): the city's defence in its threat deploys now.</summary>
public sealed record PrepareBattleCommand : ISimCommand
{
    /// <summary>Value of <see cref="Kind"/>.</summary>
    public const string KindName = Battle.BattleRules.PrepareKind;

    /// <inheritdoc />
    public string Kind => KindName;

    /// <inheritdoc />
    public void Execute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        Battle.BattleRules.Prepare(sim);
    }

    /// <summary>Writes nothing: the command has no fields.</summary>
    public void WriteState(StateWriter writer) => ArgumentNullException.ThrowIfNull(writer);
}
```

`CommandDtos.cs`:

```csharp
[JsonDerivedType(typeof(PrepareBattleCommandDto), PrepareBattleCommand.KindName)]
...
            PrepareBattleCommand => new PrepareBattleCommandDto(),
...
/// <summary>DTO of <see cref="PrepareBattleCommand"/> (iteration 2, Б21).</summary>
public sealed record PrepareBattleCommandDto : CommandDto
{
    /// <inheritdoc />
    public override ISimCommand ToCommand() => new PrepareBattleCommand();
}
```

и строку в `SaveGuardTests.CommandsRoundTripThroughDtos` (`new PrepareBattleCommand()`).

### 4. Открытие театров — поток 3a-2

- `src/Core/Raids/RaidParty.cs`, `Warn(...)`, сразу перед `AlarmRules.Raise(sim, AlarmReason.Raid);` — набег на город (и Орда):

  ```csharp
          Battle.BattleRules.OpenDefense(sim, party.Id);
  ```

  Так театр открыт в тот же тик, что и тревога, и система `raid` этого тика уже не прячет селян (Q3 (б)). Для тестового набега (`warningTicks` 300 < `deployLeadTicks` 375) театр открывается сразу в расстановке.
- `src/Core/Raids/CampaignRules.Phases.cs`, переход похода в фазу `Camp` (лагерь разбит): `Battle.BattleRules.OpenAssault(sim, party.Id);`. Остальные фазы штурма театр берёт из записи похода сам.
- Пока театр обороны открыт (`Battle.BattleRules.TheatreOfParty(world, party.Id) is not null`), `RaidTactics.Finish` больше не пишет «последний набег» (`RecordLastRaid`), адаптацию (`AdaptPermille`; кулдаун и злость — как прежде, `RaidDecision.Adapt` звать ради `rest`) и славу (`ChiefRules.OnDeed(Raid)`), а `RaidParty.Return` — могущество (`CampGrowth.Add`): всё это пишет `BattleOutcomeRules.Apply` на итоге. Трофеи, вехи цели и пленные остаются в `Finish`.
- `RaidTactics` против порта (`Battle.BattleRules.City(sim)`): `TakeLoot` → цикл `TryTakeLoot(member, storage, out ItemSlot)` по `StacksPerFighter`; `TakeGold` → `TakeGold(member, Math.Min(GoldLeft, GoldPerRaider))`, затем `GoldTaken` записи; `OnFighterKilled` → `ReturnLoot(EntityId.None, slot)` на каждый слот (возвращает, сколько вернулось, — для события `LootReturned`); `LeaveTrophies.Store` → `Deliver`. Тогда строки добычи попадут в журнал, и белый список `BattleBoundaryTests` для `RaidTactics.cs` сократится (`tests/Core.Tests/Architecture/BattleBoundary.allow.txt`).

### 5. Что ещё зовёт API театра позже

- Пленные (волна 6, `CaptiveRules`): `Battle.BattleRules.OnCaptive(sim, captive, fromFaction, toFaction)`.
- Мораль (3b-1): `Battle.BattleRules.OnRouted(sim, settlement, side, causeKey)` при бегстве отряда.
- Урон постройкам через порт (3a-1, `Fortifications`, машины Б14): `BattleRules.City(sim).DamageBuilding(building, amount, cause)` вместо прямого `Fortifications.Damage` — тогда в итоге будут и постройки вне укреплений.
- Game (Б22): режим выводится из `BattleRules.Theatres(world)` (показанный театр в фазе `Deploy` и дальше), карточка итога — `BattleRules.ResultOf(sim, theatre)` в фазе `Result`, «К обороне» — `PrepareBattleCommand` (после §3).

## Поток 3a-7 «Режим боя: оборона» (Б22 часть 1)

Режим, HUD, камера, вход и выход уже подключены в `GameRoot` (`GameRoot.Battle.cs`). Не подключена только кнопка «К обороне» в блоке набега: `RaidPanel.cs` принадлежит потоку 3a-3. Строка для `src/Game/Ui/RaidPanel.cs`, метод `_Ready`, сразу после `row.AddChild(_militia);`:

```csharp
        row.AddChild(new Battle.RaidBattleButton { HostSource = () => _host }); // iteration 2 (Б22): «К обороне» in the threat
```

Кнопка сама показывается только в фазе «Угроза» театра обороны и шлёт `PrepareBattleCommand`; `BattleModeSmoke` проверяет её отдельно.

## Поток 4b-3 «Финал и цели» (Г7): блок Орды — `Save*`, владелец 4b-1

Тик и хэш уже подключены в самом потоке (как у роста лагерей 4a-2): `HordeRules.Tick` — в `FactionRules.Update` перед `RaidParty.UpdateStrategic`, `Horde.WriteState` — последней строкой `FactionTable.WriteState` (маркер −473, только после первого объявления). В `Simulation.cs` ничего не вносится. Нужен только хвостовой блок v25 (естественное умолчание «Орды не было», без бампа формата):

1. `src/Core/Save/SaveDtos.cs`, `FactionsDto` — последним параметром после `CampGrowth`:
   ```csharp
   [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Core.Factions.HordeDto? Horde = null
   ```
   (в `<param name="Horde">`: «Wave 4b (Г7): the Great Horde (<see cref="Core.Factions.HordeState"/>); a tail block of v25 written only once a Horde was declared, a file without it reads as a game without one.»).
2. `src/Core/Save/SaveGame.cs`, `ToBytes`, строка `Factions = bodyDto.Factions with { ... }` — дописать в инициализатор:
   `, Horde = world.Factions.Horde.Write()`.
3. `src/Core/Save/SaveGame.cs`, `Read`, шаг 5 — в цепочку проверок блоков фракций после `CampGrowthState.Read(...)`:
   `?? Core.Factions.HordeState.Read(simulation, bodyDto.Factions.Horde)`.
4. `tests/Core.Tests/Save/SaveGuardTests.cs`, `_dtoOnly`:
   `["FactionsDto.horde"] = "The Great Horde lives outside SimulationState: Core.Factions.HordeState writes and reads its own v25 tail block (ADR 0037).",`
5. После подключения в `tests/Core.Tests/Factions/HordeRulesTests.TheHordeGoesThroughItsSaveBlockAndHashesAlike` строку `Assert.Null(HordeState.Read(copy, dto));` можно заменить на `Assert.Equal(dto, copy.World!.Factions.Horde.Write());` — блок вернёт сам `SaveGame.Read`. Сохранения без Орды остаются байт в байт.
