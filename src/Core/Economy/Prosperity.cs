using Core.Buildings;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Residents;
using Core.Sim;
using Core.Tiles;

namespace Core.Economy;

/// <summary>The parts of prosperity (<see cref="ProsperityBalanceDef.PartNames"/>, the data's <c>kind</c>).</summary>
public enum ProsperityPart
{
    /// <summary>Days of stored food at today's need.</summary>
    Food = 0,

    /// <summary>Residents under a roof, in thousandths.</summary>
    Housing = 1,

    /// <summary>Kinds of food in store (at least <see cref="ProsperityBalanceDef.VarietyMinUnits"/> of each).</summary>
    Variety = 2,

    /// <summary>The mean service points that reach the houses (the well, the market, the tavern, the chapel).</summary>
    Services = 3,

    /// <summary>The mean share of the houses by a trail or a road, trodden or built, in thousandths.</summary>
    Roads = 4,

    /// <summary>The mean decor points that reach the houses (the well and the market, a good road by the door).</summary>
    Decor = 5,
}

/// <summary>One part of prosperity as it stands now.</summary>
/// <param name="Part">The part.</param>
/// <param name="Points">The points it gives now (0 to <paramref name="Max"/>).</param>
/// <param name="Max">The most it gives (its weight in the data).</param>
/// <param name="Value">Its measure now (days, thousandths, kinds or mean points as the part says; capped per house where it counts houses).</param>
/// <param name="Full">The measure at which it gives <paramref name="Max"/>.</param>
public readonly record struct ProsperityTerm(ProsperityPart Part, int Points, int Max, long Value, long Full)
{
    /// <summary>Points the part still lacks of its weight.</summary>
    public int Missing => Max - Points;
}

/// <summary>The town's prosperity now: the total and every part of it in the data's order.</summary>
/// <param name="Total">The sum of the parts, 0 to <see cref="Prosperity.Max"/>.</param>
/// <param name="Terms">The parts in the data's order.</param>
public sealed record ProsperityScore(int Total, IReadOnlyList<ProsperityTerm> Terms)
{
    /// <summary>The term of <paramref name="part"/>, or null when the data has no such part.</summary>
    public ProsperityTerm? Of(ProsperityPart part)
    {
        foreach (ProsperityTerm term in Terms)
        {
            if (term.Part == part)
            {
                return term;
            }
        }

        return null;
    }
}

/// <summary>
/// Step 3a, wave 3а.3 (A1-09 «Достаток», P-222/Р4: the town grows from its prosperity, not from the chief's fame): a number from 0 to
/// <see cref="Max"/> worked out from the state whenever it is read — it is never saved or hashed, so nothing can drift. The parts and their
/// weights are <see cref="ProsperityBalanceDef"/> (<c>data/balance/prosperity.json</c>): the food in store, the roofs, the kinds of food, the
/// services and the decor that reach the houses (<see cref="Amenities"/>) and the roads by their doors. A part gives
/// <c>weight × min(measure, full) / full</c>, rounded down; the parts that count houses take each house's points up to <c>full</c> and the
/// mean over the houses. Integer only.
/// </summary>
/// <remarks>
/// Prosperity opens the town hall's levels II and III (the requirement <c>prosperity</c> of <c>data/buildings/buildings.json</c>,
/// <see cref="Construction.ProsperityRequirement"/>) and lifts the morning's chance of the newcomers a little
/// (<see cref="EconomyBalanceDef.ArrivalProsperityChancePermille"/>, <see cref="Residents.Arrivals"/>).
/// </remarks>
public static class Prosperity
{
    /// <summary>The highest prosperity.</summary>
    public const int Max = 1000;

    /// <summary>The prosperity now (the total of <see cref="Compute"/>).</summary>
    public static int Of(Simulation sim) => Compute(sim).Total;

    /// <summary>The prosperity now, part by part.</summary>
    public static ProsperityScore Compute(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ProsperityBalanceDef def = sim.Content.Prosperity;
        var terms = new ProsperityTerm[def.Parts.Count];
        if (sim.World is not { } world)
        {
            for (int i = 0; i < terms.Length; i++)
            {
                terms[i] = new ProsperityTerm(PartOf(def.Parts[i].Kind), 0, def.Parts[i].Weight, 0, def.Parts[i].Full);
            }

            return new ProsperityScore(0, terms);
        }

        HouseMeasures houses = MeasureHouses(sim, world, def);
        int total = 0;
        for (int i = 0; i < terms.Length; i++)
        {
            ProsperityPartDef part = def.Parts[i];
            ProsperityPart kind = PartOf(part.Kind);
            (long value, long sum, long count) = kind switch
            {
                ProsperityPart.Food => Single(FoodDays(sim)),
                ProsperityPart.Housing => Single(HousedPermille(world)),
                ProsperityPart.Variety => Single(FoodKinds(sim, world, def.VarietyMinUnits)),
                ProsperityPart.Services => HouseMeasures.Mean(houses.Service, part.Full),
                ProsperityPart.Roads => HouseMeasures.Mean(houses.Roads, part.Full),
                _ => HouseMeasures.Mean(houses.Decor, part.Full),
            };
            long full = part.Full;

            // A single measure gives weight × min(value, full) / full; a measure over the houses (sum of the capped points of each house)
            // gives weight × sum / (full × houses).
            long points = count == 0 ? (long)part.Weight * Math.Min(value, full) / full
                : (long)part.Weight * sum / (full * count);
            int clamped = (int)Math.Clamp(points, 0, part.Weight);
            terms[i] = new ProsperityTerm(kind, clamped, part.Weight, value, full);
            total += clamped;
        }

        return new ProsperityScore(Math.Min(Max, total), terms);
    }

    /// <summary>
    /// The prosperity <paramref name="level"/> asks for (its <see cref="Construction.ProsperityRequirement"/>; the highest when several), or 0
    /// when it asks for none.
    /// </summary>
    public static int RequiredBy(BuildingLevelDef level)
    {
        ArgumentNullException.ThrowIfNull(level);
        int need = 0;
        foreach (RequirementDef requirement in level.Requirements)
        {
            if (requirement.Kind == Construction.ProsperityRequirement)
            {
                need = Math.Max(need, requirement.Count ?? 0);
            }
        }

        return need;
    }

    /// <summary>The part named <paramref name="kind"/> in the data.</summary>
    public static ProsperityPart PartOf(string kind)
    {
        int index = -1;
        for (int i = 0; i < ProsperityBalanceDef.PartNames.Count; i++)
        {
            index = string.Equals(ProsperityBalanceDef.PartNames[i], kind, StringComparison.Ordinal) ? i : index;
        }

        return index < 0 ? throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown prosperity part.") : (ProsperityPart)index;
    }

    /// <summary>The data's name of <paramref name="part"/> (the text keys <c>ui.prosperity.part.&lt;name&gt;</c>).</summary>
    public static string NameOf(ProsperityPart part) => ProsperityBalanceDef.PartNames[(int)part];

    private static (long Value, long Sum, long Count) Single(long value) => (value, 0, 0);

    // Days of stored food at today's need (nobody eating: an empty camp has no prosperity, so 0).
    private static long FoodDays(Simulation sim)
    {
        long need = FoodSupply.DailyNeed(sim);
        return need == 0 ? 0 : FoodSupply.Stored(sim) / need;
    }

    // Residents under a roof (those leaving left out), in thousandths; none without residents.
    private static long HousedPermille(GameWorld world)
    {
        int residents = 0;
        int homeless = 0;
        foreach (Resident resident in world.Residents.Values)
        {
            if (resident.State == ResidentState.Leaving)
            {
                continue;
            }

            residents++;
            homeless += resident.Home == EntityId.None ? 1 : 0;
        }

        return residents == 0 ? 0 : (long)(residents - homeless) * 1000 / residents;
    }

    // Kinds of food in the available storages with at least `min` of each.
    private static long FoodKinds(Simulation sim, GameWorld world, int min)
    {
        var counts = new Dictionary<DefId, long>();
        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (!Construction.IsAvailableStorage(world, owners[i], buildings[i]))
            {
                continue;
            }

            foreach (ItemSlot slot in world.Inventories.Get(owners[i]).Backpack)
            {
                if (!slot.IsEmpty && sim.Content.Get<ItemDef>(slot.Item).FoodValue > 0)
                {
                    counts[slot.Item] = counts.GetValueOrDefault(slot.Item) + slot.Count;
                }
            }
        }

        long kinds = 0;
        foreach (long count in counts.Values)
        {
            kinds += count >= min ? 1 : 0;
        }

        return kinds;
    }

    // The houses' points: each finished house of the player (a building with places), its service and decor points and its road share.
    private static HouseMeasures MeasureHouses(Simulation sim, GameWorld world, ProsperityBalanceDef def)
    {
        IReadOnlyList<AmenitySource> sources = Amenities.Sources(sim);
        var measures = new HouseMeasures();
        bool roads = world.Tiles.HasRoads;

        // Step 3a, wave 3а.5 (A1-26): a house in the posad (outside the walls that close the center in) has room around it.
        WalledArea? walled = def.PosadDecor > 0 ? Enclosure.Walled(sim) : null;
        foreach (Building building in world.Buildings.Values)
        {
            if (building.Settlement != Building.PlayerSettlement || building.State == BuildingState.Constructing
                || Housing.CapacityOf(sim.Content, building) <= 0)
            {
                continue;
            }

            AmenityPoints points = Amenities.ForBuilding(sim, sources, building);
            (int width, int height) = Construction.FootprintOf(Construction.DefOf(sim.Content, building), building.Rotation);
            RoadClass road = roads ? Amenities.BestAround(world, building.X, building.Y, width, height, built: false) : RoadClass.None;
            measures.Service.Add(points.Service);
            measures.Decor.Add(points.Decor + (Enclosure.InPosad(sim, walled, building) ? def.PosadDecor : 0));
            measures.Roads.Add(road switch
            {
                RoadClass.None => 0,
                RoadClass.Trail => def.TrailPermille,
                _ => 1000,
            });
        }

        return measures;
    }

    // Every house's points of the three parts that count houses.
    private sealed class HouseMeasures
    {
        internal List<int> Service { get; } = [];

        internal List<int> Decor { get; } = [];

        internal List<int> Roads { get; } = [];

        // The mean of the points (shown) and the sum of each house's points capped at `full` with the number of houses (counted).
        internal static (long Value, long Sum, long Count) Mean(List<int> points, long full)
        {
            if (points.Count == 0)
            {
                return (0, 0, 0);
            }

            long raw = 0;
            long capped = 0;
            foreach (int p in points)
            {
                raw += p;
                capped += Math.Min(p, full);
            }

            // Count is never 0 here, so the caller divides by the houses (no house: the part gives nothing, as Single(0)).
            return (raw / points.Count, capped, points.Count);
        }
    }
}
