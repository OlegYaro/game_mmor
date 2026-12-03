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
/// What the building card's order block and «Назначения» share about workshops (iteration 2, В5; UI v2 wave 4): the four order modes
/// («Сделать N / Держать N / Бесконечно / Стоп») and the command of each, the time in game hours, the raw materials of one cycle, the
/// icons, and the one reason a building with work makes nothing. Everything is read from Core; the card only sends commands.
/// </summary>
public static class WorkshopUi
{
    /// <summary>«Сделать N»: an order of N cycles (<see cref="SetWorkshopOrderCommand"/>).</summary>
    public const int ModeMake = 0;

    /// <summary>«Держать N»: keep N in the main storages (<see cref="SetWorkshopKeepCommand"/>).</summary>
    public const int ModeKeep = 1;

    /// <summary>«Бесконечно»: an unlimited order, stopped only by the storages and their stock limit.</summary>
    public const int ModeUnlimited = 2;

    /// <summary>«Стоп»: no order.</summary>
    public const int ModeStop = 3;

    /// <summary>The number an order starts with (the last one the player chose stays).</summary>
    public const int DefaultAmount = 10;

    /// <summary>The largest number of an order.</summary>
    public const int MaxAmount = 999;

    /// <summary>The reason key of a workshop keeping its stock (not a problem: the filter «стоят» leaves it out).</summary>
    public const string KeepReached = "keep_reached";

    // Raw materials for fewer cycles than the two input sets a workshop's buffer holds are «мало».
    private const int LowSets = 2;

    private static readonly Dictionary<string, AtlasTexture> _icons = new(StringComparer.Ordinal);

    /// <summary>The mode <paramref name="shop"/> is in: a keep, an unlimited order, an order (also a finished one), or none.</summary>
    public static int ModeOf(Workshop shop) =>
        shop.IsKeeping ? ModeKeep : shop.IsUnlimited ? ModeUnlimited : shop.Ordered > 0 ? ModeMake : ModeStop;

    /// <summary>The command that puts <paramref name="building"/> into <paramref name="mode"/> with the number <paramref name="amount"/>.</summary>
    public static ISimCommand CommandFor(EntityId building, int mode, long amount)
    {
        int count = (int)Math.Clamp(amount, 1, MaxAmount);
        return mode switch
        {
            ModeMake => new SetWorkshopOrderCommand(building, count),
            ModeKeep => new SetWorkshopKeepCommand(building, count),
            ModeUnlimited => new SetWorkshopOrderCommand(building, Workshop.Unlimited),
            _ => new SetWorkshopOrderCommand(building, 0),
        };
    }

    /// <summary>Sends the command of <paramref name="mode"/> with <paramref name="amount"/> for <paramref name="building"/>.</summary>
    public static void Send(SimulationHost? host, EntityId building, int mode, long amount)
    {
        if (host is { IsRunning: true } && building != EntityId.None)
        {
            host.Send(CommandFor(building, mode, amount));
        }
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
    /// reported). A workshop that keeps its stock says <see cref="KeepReached"/>.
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

            if (!shop.IsUnlimited && !shop.IsKeeping && shop.Remaining == 0)
            {
                return "no_order";
            }

            if (shop.IsKeeping && WorkshopKeepState.CyclesWanted(sim, shop, recipe) == 0)
            {
                return KeepReached;
            }

            output = recipe.Output.Item;

            // Wave 1b (CTRL-022): the product reached its "hold N".
            if (content.TryGetId(output, out DefId product) && !StockLimits.IsWanted(sim, product))
            {
                return "limit_reached";
            }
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

    /// <summary>
    /// The phrase of <see cref="IdleReason"/> (a workshop names the input it waits for, a keep its number and stock), or null for
    /// no reason.
    /// </summary>
    public static string? IdleText(Node owner, CoreSimulation sim, EntityId entity, string? reason, Workshop shop, RecipeDef? recipe)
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

        if (reason == KeepReached && recipe is not null && sim.Content.TryGetId(recipe.Output.Item, out DefId output))
        {
            return BuildingText.Format(owner, "ui.inspector.work.idle.keep_reached", shop.Keep, WorkshopKeepState.Stocked(sim, output));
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

            long stock = WorkshopKeepState.Stocked(sim, id) + shop.Buffer.Count(id);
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
