using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Core.WorldGen;
using Game.Sim;
using Game.Ui.Kit;
using Godot;
using CoreSimulation = Core.Sim.Simulation;

namespace Game.Ui;

/// <summary>
/// What the building card's hold block and «Назначения» share about workshops (iteration 2, В5; UI v2 wave 4; step 2 wave 2.3в: the
/// four order modes are gone, a workshop follows the «держать N» of its product): what that hold means now, the time in game hours,
/// the raw materials of one cycle, the icons, and the one reason a building with work makes nothing. Everything is read from Core; the
/// card only sends commands.
/// </summary>
public static class WorkshopUi
{
    // Raw materials for fewer cycles than the two input sets a workshop's buffer holds are «мало».
    private const int LowSets = 2;

    private static readonly Dictionary<string, AtlasTexture> _icons = new(StringComparer.Ordinal);

    /// <summary>
    /// What the hold <paramref name="hold"/> of the product of <paramref name="recipe"/> means now: «Держать на складе 140» with «есть
    /// 60, доделать 80» (days of food for the food limit), «Держать 0 — мастерская стоит», or «Без предела».
    /// </summary>
    public static (string Text, string Detail) HoldWords(Node owner, CoreSimulation sim, StockLimitView view, int hold, RecipeDef recipe)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(recipe);
        string item = BuildingText.ItemName(owner, sim.Content, recipe.Output.Item);
        if (hold < 0)
        {
            return (BuildingText.Format(owner, "ui.card.hold.none", item), owner.Tr("ui.card.hold.none.detail"));
        }

        if (hold == 0)
        {
            return (BuildingText.Format(owner, "ui.card.hold.off", item), owner.Tr("ui.card.hold.off.detail"));
        }

        string text = BuildingText.Format(owner, view.Def.IsFoodDays ? "ui.card.hold.days" : "ui.card.hold.on", hold, item);
        long missing = view.Target < 0 ? 0 : Math.Max(0, view.Target - view.Stored);
        string detail = view.Def.IsFoodDays
            ? BuildingText.Format(owner, "ui.card.hold.days.detail", Math.Max(0, FoodSupply.DaysLeft(sim)))
            : BuildingText.Format(owner, "ui.card.hold.detail", view.Stored, missing);
        return (text, detail);
    }

    /// <summary>The ticks of one cycle of <paramref name="recipe"/> at the speed of <paramref name="b"/>'s level.</summary>
    public static long CycleTicks(ContentCatalog content, Building b, RecipeDef recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        int percent = Construction.LevelOf(content, b).Work?.CraftSpeedPercent ?? 100;
        return (long)recipe.CycleTicks * 100 / Math.Max(1, percent);
    }

    /// <summary>A span of ticks in game hours and minutes («4 ч 48 мин», «4 ч», «20 мин»; at least a minute).</summary>
    public static string Duration(Node owner, CoreSimulation sim, long ticks)
    {
        ArgumentNullException.ThrowIfNull(owner);
        long perHour = Math.Max(1, sim.Calendar.TicksPerDay / Core.Sim.Calendar.HoursPerDay);
        long minutes = Math.Max(1, ((ticks * 60) + perHour - 1) / perHour);
        long hours = minutes / 60;
        minutes %= 60;
        return hours == 0 ? BuildingText.Format(owner, "ui.time.minutes", minutes)
            : minutes == 0 ? BuildingText.Format(owner, "ui.time.hours", hours)
            : BuildingText.Format(owner, "ui.time.hours_minutes", hours, minutes);
    }

    /// <summary>The icon of item <paramref name="itemId"/> from the icon atlas, or null.</summary>
    public static Texture2D? ItemIcon(string itemId) => IconAtlas.Icons is { } icons ? Icon(IconsFile.Lookup(icons.Items, itemId)) : null;

    /// <summary>The symbol of building type <paramref name="buildingId"/> from the icon atlas, or null.</summary>
    public static Texture2D? BuildingIcon(string buildingId) => IconAtlas.Icons is { } icons ? Icon(IconsFile.Lookup(icons.Buildings, buildingId)) : null;

    /// <summary>The icon of window <paramref name="window"/> from the icon atlas, or null.</summary>
    public static Texture2D? WindowIcon(string window) => IconAtlas.Icons is { } icons ? Icon(IconsFile.Lookup(icons.Windows, window)) : null;

    /// <summary>
    /// The key suffix (<c>ui.inspector.work.idle.*</c>) of the one reason a building with work makes nothing now, or null when
    /// someone works there or the reason is not known for sure (an input that the storages hold in too small amounts is not
    /// reported). A workshop whose product is at its «держать N» says <c>limit_reached</c> (not a problem: the filter «стоят»
    /// leaves it out).
    /// </summary>
    public static string? IdleReason(CoreSimulation sim, EntityId entity, Building building, JobKind kind, int crew, RecipeDef? recipe, Workshop shop)
    {
        GameWorld world = sim.World!;
        ContentCatalog content = sim.Content;
        if (IsWorkedNow(world, entity))
        {
            return null;
        }

        string? output;
        if (kind == JobKind.Craft)
        {
            if (recipe is null)
            {
                return null;
            }

            // Wave 1b (CTRL-022), step 2 wave 2.3в: the product reached its "hold N" (the loads on their way counted).
            if (JobBoard.CyclesWanted(sim, recipe) == 0)
            {
                return "limit_reached";
            }

            output = recipe.Output.Item;
        }
        else if (kind == JobKind.Mine)
        {
            (ResourceKind vein, _) = Mines.VeinUnder(content, world, building);
            if (vein == ResourceKind.None)
            {
                return "vein_empty";
            }

            output = WorldNames.VeinName(vein);
        }
        else
        {
            output = Construction.LevelOf(content, building).Work?.Item;
        }

        // A field or a mine whose item reached its stock limit (wave 1b): its people rest or do hands work.
        if (kind != JobKind.Craft && output is not null && content.TryGetId(output, out DefId gathered) && !StockLimits.IsWanted(sim, gathered))
        {
            return "limit_reached";
        }

        if (crew == 0)
        {
            return "no_workers";
        }

        if (output is not null && content.TryGetId(output, out DefId outputId)
            && Storages.FindNearest(sim, building.X, building.Y, outputId, EntityId.None, StorageScope.Main, out _) == EntityId.None)
        {
            return "storage_full";
        }

        return recipe is not null && LacksInput(sim, building, recipe, shop) ? "no_inputs" : null;
    }

    /// <summary>The phrase of <see cref="IdleReason"/> (a workshop names the input it waits for), or null for no reason.</summary>
    public static string? IdleText(Node owner, CoreSimulation sim, EntityId entity, string? reason)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (reason is null)
        {
            return null;
        }

        if (reason == "no_inputs" && BuildingStatuses.Of(sim, entity) is { Kind: BuildingStatusKind.WaitsForInput } waits
            && sim.Content.TryGet(waits.Item, out ItemDef missing))
        {
            return BuildingText.Format(owner, "ui.inspector.work.idle.no_input_item", owner.Tr(missing.EffectiveNameKey));
        }

        return owner.Tr("ui.inspector.work.idle." + reason);
    }

    /// <summary>The item a workshop waits for (<see cref="BuildingStatusKind.WaitsForInput"/>), or null.</summary>
    public static string? WaitedItem(CoreSimulation sim, EntityId entity) =>
        BuildingStatuses.Of(sim, entity) is { Kind: BuildingStatusKind.WaitsForInput } waits ? waits.Item : null;

    /// <summary>The raw materials of one cycle: missing (with the number), low (less than the buffer's two sets) or there.</summary>
    public static (StatusKind Kind, string Text) Raw(Node owner, CoreSimulation sim, Workshop shop, RecipeDef recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        ContentCatalog content = sim.Content;
        (StatusKind kind, string item, long have, long need) = (StatusKind.Good, string.Empty, 0, 0);
        foreach (ItemAmountDef input in recipe.Inputs)
        {
            if (!content.TryGetId(input.Item, out DefId id))
            {
                continue;
            }

            long stock = InMainStorages(sim, id) + shop.Buffer.Count(id);
            StatusKind here = stock < input.Count ? StatusKind.Bad : stock < (long)input.Count * LowSets ? StatusKind.Warn : StatusKind.Good;
            if (item.Length == 0 || here > kind)
            {
                (kind, item, have, need) = (here, input.Item, stock, input.Count);
            }
        }

        string name = item.Length == 0 ? string.Empty : BuildingText.ItemName(owner, content, item);
        return kind switch
        {
            StatusKind.Bad => (kind, BuildingText.Format(owner, "ui.production.raw.none", name, have, need)),
            StatusKind.Warn => (kind, BuildingText.Format(owner, "ui.production.raw.low", name, have)),
            _ => (kind, BuildingText.Format(owner, "ui.production.raw.ok", name, have)),
        };
    }

    // What the player's main storages hold of `item` for the workshops (the inputs come from there only).
    private static long InMainStorages(CoreSimulation sim, DefId item)
    {
        GameWorld world = sim.World!;
        long count = 0;
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (buildings[i].Settlement == Building.PlayerSettlement && StorageScope.Main.Covers(sim.Content, buildings[i]))
            {
                count += Storages.AvailableFrom(sim, owners[i], item);
            }
        }

        return count;
    }

    // True when a resident has a job at `building` (it fetches, makes or carries something for it).
    private static bool IsWorkedNow(GameWorld world, EntityId building)
    {
        Span<ResidentJob> jobs = world.Jobs.Values;
        for (int i = 0; i < jobs.Length; i++)
        {
            if (jobs[i].Kind != JobKind.None && jobs[i].Building == building)
            {
                return true;
            }
        }

        return false;
    }

    // True when an input of one cycle is neither in the buffer nor in any storage.
    private static bool LacksInput(CoreSimulation sim, Building building, RecipeDef recipe, Workshop shop)
    {
        foreach (ItemAmountDef input in recipe.Inputs)
        {
            if (sim.Content.TryGetId(input.Item, out DefId id) && shop.Buffer.Count(id) < input.Count
                && Storages.FindNearestHolding(sim, building.X, building.Y, id, EntityId.None, StorageScope.Main, out _) == EntityId.None)
            {
                return true;
            }
        }

        return false;
    }

    private static AtlasTexture? Icon(string? iconId)
    {
        if (iconId is null || IconAtlas.Texture is not { } atlas || !IconAtlasLayout.Has(iconId))
        {
            return null;
        }

        if (!_icons.TryGetValue(iconId, out AtlasTexture? icon))
        {
            icon = new AtlasTexture { Atlas = atlas, Region = IconAtlas.Region(iconId) };
            _icons[iconId] = icon;
        }

        return icon;
    }
}
