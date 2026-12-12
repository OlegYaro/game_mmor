using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Sim;

namespace Core.Buildings;

/// <summary>
/// Step 4, wave 4.7 (UX-40): «почему не работает» for a building of the player. <see cref="Of"/> reads, without changing anything, the
/// conditions a building needs to do its work, as an ordered list of <see cref="DiagnosisItem"/> (the key, ✓/◆/✕ and the fix link).
/// </summary>
/// <remarks>
/// The conditions, in this order, each only for the buildings it concerns: <c>building.built</c> (finished; else the list ends there),
/// <c>building.crew</c> (a field, mine or workshop has a worker), <c>building.input</c> (a workshop's recipe inputs are in the storages),
/// <c>building.hold</c> (the workshop's product hold is not reached), <c>building.room</c> (the storages have room for the product),
/// <c>building.garrison</c> (a barracks or a post has soldiers), <c>building.road</c> (a house, a market or a well stands by a built road
/// when the town has any). Integers and reads only.
/// </remarks>
public static class BuildingDiagnosis
{
    /// <summary>Why <paramref name="building"/> works or does not, as an ordered list; one failing <c>building.gone</c> line when it is no building of the player.</summary>
    public static IReadOnlyList<DiagnosisItem> Of(Simulation sim, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Buildings.TryGet(building, out Building b) || b.Settlement != Building.PlayerSettlement)
        {
            return [new DiagnosisItem("building.gone", DiagnosisState.Fail)];
        }

        if (b.State != BuildingState.Active)
        {
            return [new DiagnosisItem("building.built", DiagnosisState.Fail, null, Construction.ProgressPermille(sim.Content, b) / 10, 100)];
        }

        var list = new List<DiagnosisItem> { new("building.built", DiagnosisState.Ok, null, 100, 100) };
        BuildingDef def = Construction.DefOf(sim.Content, b);
        BuildingLevelDef level = Construction.LevelOf(sim.Content, b);
        if (WorkCrews.TryGetWork(sim.Content, b, out JobKind kind, out int slots))
        {
            int crew = WorkCrews.Of(world, building).Count;
            // A workshop has one worker; fields and mines may run with part of their slots.
            DiagnosisState state = crew == 0 ? DiagnosisState.Fail : crew < slots ? DiagnosisState.Warn : DiagnosisState.Ok;
            list.Add(new DiagnosisItem("building.crew", state, state == DiagnosisState.Ok ? null : "assign", crew, slots));
            if (kind == JobKind.Craft && world.Workshops.TryGet(building, out Workshop shop)
                && sim.Content.RecipesOf(def.Id).FirstOrDefault(r => sim.Content.TryGetId(r.Id, out DefId id) && id == shop.Recipe) is { } recipe)
            {
                AddWorkshop(sim, list, recipe);
            }
        }

        if (level.Garrison is { } garrison)
        {
            int soldiers = JobBoard.GarrisonCount(sim, building);
            list.Add(new DiagnosisItem("building.garrison", soldiers > 0 ? DiagnosisState.Ok : DiagnosisState.Warn, soldiers > 0 ? null : "recruit", soldiers, garrison.Slots));
        }

        if ((level.Capacity > 0 || level.Amenity is not null) && world.Tiles.BuiltRoadTiles > 0)
        {
            bool linked = Entrances.Of(sim.Content, world, b) is not null;
            list.Add(new DiagnosisItem("building.road", linked ? DiagnosisState.Ok : DiagnosisState.Warn, linked ? null : "road"));
        }

        return list;
    }

    private static void AddWorkshop(Simulation sim, List<DiagnosisItem> list, RecipeDef recipe)
    {
        ItemAmountDef? lacking = null;
        int have = 0;
        foreach (ItemAmountDef input in recipe.Inputs)
        {
            if (!sim.Content.TryGetId(input.Item, out DefId item))
            {
                continue;
            }

            int stock = Construction.CountAvailable(sim, item);
            if (stock < input.Count)
            {
                lacking = input;
                have = stock;
                break;
            }
        }

        list.Add(new DiagnosisItem("building.input", lacking is null ? DiagnosisState.Ok : DiagnosisState.Fail, lacking is null ? null : "stock", have, lacking?.Count ?? 0));
        bool holdReached = JobBoard.CyclesWanted(sim, recipe) <= 0;
        list.Add(new DiagnosisItem("building.hold", holdReached ? DiagnosisState.Warn : DiagnosisState.Ok, holdReached ? "hold" : null));
        bool room = Storages.HasRoom(sim, StorageScope.Any);
        list.Add(new DiagnosisItem("building.room", room ? DiagnosisState.Ok : DiagnosisState.Fail, room ? null : "storage"));
    }
}
