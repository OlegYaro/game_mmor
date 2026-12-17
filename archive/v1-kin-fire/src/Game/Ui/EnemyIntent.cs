using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Raids;
using Core.Sim;

namespace Game.Ui;

/// <summary>
/// «Замысел врага» (iteration 2, Б17, 03_combat_design §8.3): what a raid on the town is up to, read from what the player can see —
/// the camp's character (the messenger names it in the letter), the engines it brings, and once it is on the map the roles of its
/// fighters shown there (ladders carried to a stretch of wall, the ram to the gate, climbers, the cover, the reserve), never the
/// commander's hidden plan. Without Godot so the tests can drive it; the raid panel words it.
/// </summary>
public static class EnemyIntent
{
    /// <summary>Step 3b, wave 3б.7 (A2-26): the key of the raid block's head line for a raid on step <paramref name="tier"/> of the ladder of threats.</summary>
    public static string TierHeadKey(string tier) => "ui.raid.tier." + tier + ".head";

    /// <summary>
    /// Step 3b, wave 3б.7 (A2-26): the key of the intent of a step that goes for <paramref name="objective"/> (the edge or a storage): thieves and a
    /// foray have no plan of storm, only what they go for.
    /// </summary>
    public static string TargetKey(RaidObjective objective) => "ui.raid.intent." + RaidTiers.Objectives[(int)objective];

    /// <summary>What a part of the intent says. Ordered as it is told.</summary>
    public enum Kind : byte
    {
        /// <summary>An announced raid brings a ram (its composition has one).</summary>
        RamComing = 0,

        /// <summary>A ram on the map heads for the gate.</summary>
        Ram = 1,

        /// <summary>Fighters at the gate beside the ram, or breaking it themselves.</summary>
        Gate = 2,

        /// <summary>Ladders carried to the wall on one side (<see cref="Part.Count"/> ladders, <see cref="Part.Direction"/> the side).</summary>
        Ladders = 3,

        /// <summary>Fighters go in through a breach.</summary>
        Breach = 4,

        /// <summary>Fighters climb the ladders.</summary>
        Climbers = 5,

        /// <summary>Shooters cover the stormers from outside.</summary>
        Cover = 6,

        /// <summary>Fighters wait in the reserve at the entry.</summary>
        Reserve = 7,

        /// <summary>Fighters head for the town's centre (no walls in their way, or no role yet).</summary>
        Center = 8,

        /// <summary>The raid withdraws.</summary>
        Retreat = 9,
    }

    /// <summary>One part of the intent: what, how many, and the side of the town for ladders.</summary>
    /// <param name="What">What the part says.</param>
    /// <param name="Count">How many (ladders, fighters, rams).</param>
    /// <param name="Direction">The side of the town (for ladders), else north.</param>
    public readonly record struct Part(Kind What, int Count, CompassDirection Direction);

    /// <summary>The intent of <paramref name="party"/>: its camp's character (the personality id) and the parts in telling order.</summary>
    /// <param name="Character">Id of the commander's personality (<c>assault.json personalities</c>).</param>
    /// <param name="Parts">What it is seen doing, in the order of <see cref="Kind"/>.</param>
    public sealed record Line(string Character, IReadOnlyList<Part> Parts);

    /// <summary>The intent of <paramref name="party"/> as the player can see it now.</summary>
    public static Line Of(Simulation sim, PartyRecord party)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(party);
        string character = RaidTactics.PersonalityOf(sim, party).Id;
        var parts = new List<Part>();
        if (sim.World is not { } world)
        {
            return new Line(character, parts);
        }

        if (party.State is PartyState.Gathering or PartyState.Marching or PartyState.Scheduled)
        {
            int rams = party.Composition.Where(c => sim.Content.Get<UnitDef>(c.Unit).Engine == "ram").Sum(c => c.Count);
            if (rams > 0)
            {
                parts.Add(new Part(Kind.RamComing, rams, CompassDirection.North));
            }

            return new Line(character, parts);
        }

        if (party.State == PartyState.Retreating)
        {
            parts.Add(new Part(Kind.Retreat, 0, CompassDirection.North));
            return new Line(character, parts);
        }

        if (party.State != PartyState.Engaged)
        {
            return new Line(character, parts);
        }

        Seen(sim, world, party, parts);
        return new Line(character, parts);
    }

    // The roles of the party's fighters shown on the map (the fog not unknown at their tile, as the combat layer draws them).
    private static void Seen(Simulation sim, GameWorld world, PartyRecord party, List<Part> parts)
    {
        int rams = 0;
        int gate = 0;
        int breach = 0;
        int climbers = 0;
        int cover = 0;
        int reserve = 0;
        int center = 0;
        var ladders = new SortedDictionary<CompassDirection, HashSet<int>>();
        ReadOnlySpan<EntityId> members = world.PartyMembers.Entities;
        Span<PartyMember> roles = world.PartyMembers.Values;
        for (int i = 0; i < members.Length; i++)
        {
            EntityId fighter = members[i];
            if (roles[i].Party != party.Id || !world.Combatants.TryGet(fighter, out Combatant combatant) || combatant.Hp <= 0
                || !sim.Positions.TryGet(fighter, out Position at) || world.Fog.GetState(at.TileX, at.TileY) == FogState.Unknown)
            {
                continue;
            }

            switch (roles[i].Role)
            {
                case PartyRole.LadderCarrier:
                    int tile = world.CombatOrders.TryGet(fighter, out CombatOrder order) && order.Kind == CombatOrderKind.Ladder && order.Tile >= 0
                        ? order.Tile
                        : (at.TileY * world.Size) + at.TileX;
                    CompassDirection side = RaidParty.DirectionFromCenter(sim, world, tile);
                    if (!ladders.TryGetValue(side, out HashSet<int>? tiles))
                    {
                        tiles = [];
                        ladders[side] = tiles;
                    }

                    tiles.Add(tile);
                    break;
                case PartyRole.Crew when sim.Content.Get<UnitDef>(combatant.Unit).Engine == "ram":
                    rams++;
                    break;
                case PartyRole.Crew:
                    break;
                case PartyRole.RamEscort:
                    gate++;
                    break;
                case PartyRole.Breacher:
                    breach++;
                    break;
                case PartyRole.Climber:
                    climbers++;
                    break;
                case PartyRole.Cover:
                    cover++;
                    break;
                case PartyRole.Reserve:
                    reserve++;
                    break;
                default:
                    center++;
                    break;
            }
        }

        if (rams > 0)
        {
            parts.Add(new Part(Kind.Ram, rams, CompassDirection.North));
        }

        Add(parts, Kind.Gate, gate);
        foreach ((CompassDirection side, HashSet<int> tiles) in ladders)
        {
            parts.Add(new Part(Kind.Ladders, tiles.Count, side));
        }

        Add(parts, Kind.Breach, breach);
        Add(parts, Kind.Climbers, climbers);
        Add(parts, Kind.Cover, cover);
        Add(parts, Kind.Reserve, reserve);
        Add(parts, Kind.Center, center);
    }

    private static void Add(List<Part> parts, Kind what, int count)
    {
        if (count > 0)
        {
            parts.Add(new Part(what, count, CompassDirection.North));
        }
    }
}
