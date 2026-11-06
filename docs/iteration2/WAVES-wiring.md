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
