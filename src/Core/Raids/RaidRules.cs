using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;

namespace Core.Raids;

/// <summary>
/// Raids on the map (FR-WAR-05, FR-WAR-16, ADR 0014; slice C3): the <c>raid</c> system, the retreat of a party and the
/// console's forced raid. The decision is <see cref="RaidDecision"/>, the strategic layer <see cref="RaidParty"/>, the
/// party on the map <see cref="RaidTactics"/>, the alarm <see cref="AlarmRules"/>.
/// </summary>
public static class RaidRules
{
    /// <summary>
    /// The <c>raid</c> system (<see cref="RaidSystem"/>): returns at once unless a party is on the map, the alarm is on or the
    /// hero walks to a shelter; then the parties (<see cref="RaidTactics"/>), then the alarm (<see cref="AlarmRules"/>).
    /// </summary>
    internal static void Update(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return;
        }

        bool onMap = RaidTactics.AnyOnMap(world);
        bool playerRaid = PlayerRaidRules.HasParty(world);
        bool siege = Siege.LadderOrders.HasWork(world);
        bool raze = RazeRules.HasWork(world);
        bool sortie = SortieRules.HasWork(sim, world);
        if (!onMap && !playerRaid && !siege && !raze && !sortie && !AlarmRules.HasWork(world))
        {
            return;
        }

        if (siege)
        {
            Siege.LadderOrders.Update(sim, world); // wave 5b-1: the player's ladders and gate storms
        }

        if (raze)
        {
            RazeRules.Update(sim, world); // wave 5b-2: the huts of a camp razed
        }

        if (sortie)
        {
            SortieRules.Update(sim, world); // wave 5b-1: a camp sorties against an engine at its gate
        }

        if (playerRaid)
        {
            PlayerRaidRules.Update(sim, world); // slice C6: the player's own raid
        }

        if (onMap)
        {
            RaidTactics.Update(sim, world);
        }

        AlarmRules.Update(sim, world);
    }

    /// <summary>The number of the party <paramref name="entity"/> fights for, or 0 when it is in none.</summary>
    public static int PartyOf(GameWorld world, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.PartyMembers.TryGet(entity, out PartyMember member) ? member.Party : 0;
    }

    /// <summary>
    /// Turns party <paramref name="party"/> (engaged on the player's map) to retreat with its loot (<see cref="RaidTactics"/>);
    /// true when it did, false when it is not engaged.
    /// </summary>
    public static bool BeginRetreat(Simulation sim, int party)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && RaidTactics.BeginRetreat(sim, world, party);
    }

    /// <summary>
    /// Executes <see cref="DevForceRaidCommand"/>: <paramref name="faction"/> (empty: the first faction whose race raids)
    /// decides a raid at once, past the grace period, the cooldown and the anger, with <paramref name="points"/> raid points
    /// (0: the formula's). The party gathers, marches and warns as any other (<see cref="RaidParty"/>).
    /// </summary>
    internal static void DevForce(Simulation sim, string faction, int points)
    {
        if (sim.World is not { } world || !world.Factions.IsSetUp)
        {
            Refuse(sim, "the simulation has no world or its factions are not set up");
            return;
        }

        byte id = 0;
        if (string.IsNullOrEmpty(faction))
        {
            for (int f = FactionIds.Player + 1; f < FactionIds.Count(sim.Content) && id == 0; f++)
            {
                id = FactionIds.RaceOf(sim.Content, f).Raids ? (byte)f : (byte)0;
            }
        }
        else if (!FactionIds.TryParse(sim.Content, faction, out id))
        {
            id = 0;
        }

        if (!FactionIds.IsAi(sim.Content, id))
        {
            Refuse(sim, $"'{faction}' is not a faction that can raid");
            return;
        }

        if (!RaidParty.TryLaunch(sim, world, id, PartyKind.Raid, Math.Max(0, points), 0, out _, out string? reason))
        {
            Refuse(sim, reason ?? "no raid is possible");
        }
    }

    /// <summary>The sides <see cref="DevTestRaidCommand"/> takes: n, e, s, w, or auto (towards the faction's nearest settlement).</summary>
    public static IReadOnlyList<string> TestRaidSides { get; } = ["n", "e", "s", "w", "auto"];

    /// <summary>
    /// Executes <see cref="DevTestRaidCommand"/> (see there): the first faction whose race raids sends <paramref name="count"/>
    /// fighters (archers by <see cref="TestRaidDef.ArcherPermille"/>, rounded down, the rest warriors; a ram with
    /// <paramref name="ram"/>) from <paramref name="side"/>, announced now and on the map after its warning time (<see cref="RaidParty.TryLaunchTest"/>).
    /// </summary>
    internal static void DevTestRaid(Simulation sim, int count, string side, bool ram, string habit = "", int catapults = 0)
    {
        if (sim.World is not { } world || !world.Factions.IsSetUp)
        {
            Refuse(sim, DevTestRaidCommand.KindName, "the simulation has no world or its factions are not set up");
            return;
        }

        int sideIndex = TestRaidSides.ToList().IndexOf(side ?? string.Empty);
        if (count < 1 || count > sim.Content.Raids.MaxFighters || sideIndex < 0)
        {
            Refuse(sim, DevTestRaidCommand.KindName, $"{count} fighters from '{side}': 1..{sim.Content.Raids.MaxFighters} fighters from n, e, s, w or auto");
            return;
        }

        int maxCatapults = sim.Content.Raids.TestRaidRules.MaxCatapults;
        if (catapults < 0 || catapults > maxCatapults)
        {
            Refuse(sim, DevTestRaidCommand.KindName, $"{catapults} catapults: 0..{maxCatapults}");
            return;
        }

        byte faction = FirstRaidingFaction(sim);
        if (faction == 0)
        {
            Refuse(sim, DevTestRaidCommand.KindName, "no faction raids");
            return;
        }

        TestRaidDef test = sim.Content.Raids.TestRaidRules;
        int archers = (int)((long)count * test.ArcherPermille / 1000);
        var counts = new SortedDictionary<int, int>();
        Add(sim, counts, test.Warrior, count - archers);
        Add(sim, counts, test.Archer, archers);
        Add(sim, counts, test.Ram, ram ? 1 : 0);
        Add(sim, counts, test.Catapult, catapults);
        PartyUnitCount[] composition = [.. counts.Select(c => new PartyUnitCount(new Content.DefId(c.Key), c.Value))];
        CompassDirection? direction = sideIndex switch
        {
            0 => CompassDirection.North,
            1 => CompassDirection.East,
            2 => CompassDirection.South,
            3 => CompassDirection.West,
            _ => null,
        };

        RaidHabit chosen = RaidHabit.None;
        if (habit.Length > 0 && (!RaidHabits.TryParse(habit, out chosen) || chosen == RaidHabit.None))
        {
            Refuse(sim, DevTestRaidCommand.KindName, $"'{habit}' is no habit: direct or weak_wall");
            return;
        }

        if (!RaidParty.TryLaunchTest(sim, world, faction, composition, direction, out _, out string? reason, chosen))
        {
            Refuse(sim, DevTestRaidCommand.KindName, reason ?? "no test raid is possible");
        }
    }

    // The first AI faction (by number) whose race raids; 0 without one.
    private static byte FirstRaidingFaction(Simulation sim)
    {
        for (int f = FactionIds.Player + 1; f < FactionIds.Count(sim.Content); f++)
        {
            if (FactionIds.RaceOf(sim.Content, f).Raids)
            {
                return (byte)f;
            }
        }

        return 0;
    }

    private static void Add(Simulation sim, SortedDictionary<int, int> counts, string unit, int count)
    {
        if (count > 0 && sim.Content.TryGetId(unit, out Content.DefId id))
        {
            counts[id.Value] = counts.GetValueOrDefault(id.Value) + count;
        }
    }

    private static void Refuse(Simulation sim, string why) => Refuse(sim, DevForceRaidCommand.KindName, why);

    private static void Refuse(Simulation sim, string kind, string why)
    {
        sim.Log.Write(sim.Tick, LogLevel.Warning, RaidDecision.LogCategory, "{kind} ignored: {why}", LogField.Of("kind", kind), LogField.Of("why", why));
        sim.World?.AddCombatEvent(sim.Tick, CombatEventKind.CommandRejected, EntityId.None, EntityId.None, kind, AlarmRules.RefusedReason, -1, -1);
    }
}
