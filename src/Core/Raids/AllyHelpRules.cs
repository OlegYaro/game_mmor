using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Heroes;
using Core.Logging;
using Core.Pathfinding;
using Core.Residents;
using Core.Sim;

namespace Core.Raids;

/// <summary>An ally's help as the raid warning and the factions window show it (wave 6, <see cref="AllyHelpRules.Views"/>).</summary>
/// <param name="Faction">The allied faction.</param>
/// <param name="RaceId">Its race id.</param>
/// <param name="State">Where its help stands (<see cref="AllyHelpState.Home"/> while none is out).</param>
/// <param name="Settlement">The town that sent the help out, or the one that would send it now; 0 without one.</param>
/// <param name="ArriveTick">Tick the guards come onto the map (coming), or −1.</param>
/// <param name="Guards">Guards coming (the data's count), on the map (here, leaving), or that it would send (home and ready); 0 otherwise.</param>
/// <param name="Fallen">Guards of the help out killed so far.</param>
/// <param name="ReadyTick">First tick it may send help again (its cooldown after the last one); 0 when it has never sent any.</param>
/// <param name="Ready">True when it would answer a raid announced now: an ally at home, the cooldown over and a town to send from.</param>
public sealed record AllyHelpView(byte Faction, string RaceId, AllyHelpState State, int Settlement, long ArriveTick, int Guards, int Fallen, long ReadyTick, bool Ready);

/// <summary>
/// The help of an ally (wave 6, plan «Замирить край» п. 5, <see cref="AllyHelpDef"/> in <c>data/balance/factions.json</c>): when a raid
/// against the player is announced (<see cref="RaidParty"/>'s warning), every allied faction (<see cref="FriendPerks.IsAlly"/>) whose last
/// help was sent at least <see cref="AllyHelpDef.CooldownTicks"/> ago sends <see cref="AllyHelpDef.GuardCount"/> guards from its town once
/// for that raid. The state is the faction table's <see cref="FactionTable.AllyHelps"/> (<see cref="AllyHelp"/>, a record per faction from
/// its first help on).
/// </summary>
/// <remarks>
/// <para><b>The model.</b> The guards are the player's fighters (faction 0) of the data's <see cref="AllyHelpDef.Unit"/>, without a resident,
/// like the player's ram: hostility in this game is a relation between two factions (<see cref="FactionRules.IsHostile"/>), and fighters
/// of the ally's own faction would neither fight the raiders (the humans and the orcs are not at war) nor stay apart from the town's
/// garrison of the same faction (<see cref="SettlementMaterializer.GarrisonOf"/>). As the player's fighters they fight every raider and are
/// fought by it, and nothing else changes. They are «allied guards»: the player gives them no orders
/// (<see cref="CommandOrders.Foreign"/>), they are no squad's, they hold no job and are no residents.</para>
/// <para><b>The way.</b> The town is the faction's settlement nearest to the player's centre that is neither destroyed, subjugated,
/// recovering from a plunder nor the player's raid's target. The guards march on the strategic layer like a raid
/// (<see cref="RaidParty.TravelTicks"/> to the entry tile towards the town, <see cref="RaidParty.FindEntryTile"/>), come onto the map
/// there at the arrival tick (around the entry, one per tile) and each holds a post next to the centre (the meeting tiles, spread over
/// them) in the <see cref="CombatStance.Defend"/> stance: it fights what comes within the leash of the post and walks back to it.</para>
/// <para><b>Home.</b> Once the raid they answered is over (its party has left the map or is gone), the guards walk back to the entry tile
/// without fighting (<see cref="CombatOrderKind.Retreat"/>) and leave the map there — or where they stand when the way is blocked. A raid
/// over before they arrive turns them back on the way. A guard killed counts among the help's fallen; the town loses nothing (its strategic
/// garrison is not touched). Events: <see cref="FactionEventKind.AllyHelpSent"/>, <see cref="FactionEventKind.AllyArrived"/>,
/// <see cref="FactionEventKind.AllyLeft"/>. Nothing is rolled.</para>
/// </remarks>
public static class AllyHelpRules
{
    /// <summary>Log category of the allies' help.</summary>
    public const string LogCategory = "allies";

    /// <summary><see cref="FactionEvent.Reason"/> of <see cref="FactionEventKind.AllyLeft"/>: the guards went home after the raid.</summary>
    public const string WentHome = "home";

    /// <summary><see cref="FactionEvent.Reason"/> of <see cref="FactionEventKind.AllyLeft"/>: the raid was over before the guards arrived.</summary>
    public const string TurnedBack = "turned_back";

    /// <summary>The help record of <paramref name="faction"/>; false while it has never sent help.</summary>
    public static bool TryGet(GameWorld world, int faction, out AllyHelp help)
    {
        ArgumentNullException.ThrowIfNull(world);
        int index = IndexOf(world, faction);
        help = index >= 0 ? world.Factions.AllyHelpsList[index] : null!;
        return index >= 0;
    }

    /// <summary>True when <paramref name="entity"/> is a guard of an ally's help on the map.</summary>
    public static bool IsGuard(GameWorld world, EntityId entity)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (AllyHelp help in world.Factions.AllyHelpsList)
        {
            foreach (EntityId guard in help.Guards)
            {
                if (guard == entity)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>The first tick <paramref name="faction"/> may send help again: its last help's tick plus the cooldown; 0 when it has never sent any.</summary>
    public static long ReadyTick(Simulation sim, int faction)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && TryGet(world, faction, out AllyHelp help) ? help.SentTick + sim.Content.Factions.AllyHelp.CooldownTicks : 0;
    }

    /// <summary>
    /// True when <paramref name="faction"/> would send help against a raid announced now, with its town in <paramref name="town"/>: an ally
    /// (<see cref="FriendPerks.IsAlly"/>) with no help out, its cooldown over, and a town to send from (see the class remarks).
    /// </summary>
    public static bool WouldHelp(Simulation sim, int faction, out SettlementRecord town)
    {
        ArgumentNullException.ThrowIfNull(sim);
        town = default;
        if (sim.World is not { } world || !world.Factions.IsSetUp || !FriendPerks.IsAlly(sim, faction))
        {
            return false;
        }

        if (TryGet(world, faction, out AllyHelp help) && (help.IsOut || sim.Tick < ReadyTick(sim, faction)))
        {
            return false;
        }

        return TryGetTown(sim, world, faction, out town);
    }

    /// <summary>
    /// The help of every AI faction that is an ally now or has help out, in faction order (the raid warning and the factions window say
    /// from it whether help is coming); empty without a world.
    /// </summary>
    public static IReadOnlyList<AllyHelpView> Views(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Factions.IsSetUp)
        {
            return [];
        }

        var views = new List<AllyHelpView>();
        int count = sim.Content.Factions.AllyHelp.GuardCount;
        for (int faction = FactionIds.Player + 1; faction < FactionIds.Count(sim.Content); faction++)
        {
            bool known = TryGet(world, faction, out AllyHelp help);
            if (known && help.IsOut)
            {
                int guards = help.State == AllyHelpState.Coming ? count : help.Guards.Count;
                long arrive = help.State == AllyHelpState.Coming ? help.ArriveTick : -1;
                views.Add(new AllyHelpView((byte)faction, FactionIds.RaceOf(sim.Content, faction).Id, help.State, help.Settlement, arrive, guards, help.Fallen,
                    ReadyTick(sim, faction), false));
            }
            else if (FriendPerks.IsAlly(sim, faction))
            {
                bool ready = WouldHelp(sim, faction, out SettlementRecord town);
                if (!ready)
                {
                    TryGetTown(sim, world, faction, out town);
                }

                views.Add(new AllyHelpView((byte)faction, FactionIds.RaceOf(sim.Content, faction).Id, AllyHelpState.Home, town.Id, -1, ready ? count : 0, 0,
                    ReadyTick(sim, faction), ready));
            }
        }

        return views;
    }

    /// <summary>
    /// Called by the raid's warning (<see cref="RaidParty"/>): every ally that would help (<see cref="WouldHelp"/>; not the raiding faction
    /// itself) sends its guards against <paramref name="party"/>, in faction order. Nothing when the party is not against the player or
    /// there is no tile to enter from towards the town.
    /// </summary>
    internal static void OnRaidWarned(Simulation sim, GameWorld world, PartyRecord party)
    {
        if (party.Target != Building.PlayerSettlement)
        {
            return;
        }

        for (int faction = FactionIds.Player + 1; faction < FactionIds.Count(sim.Content); faction++)
        {
            if (faction != party.Faction && WouldHelp(sim, faction, out SettlementRecord town))
            {
                Send(sim, world, (byte)faction, town, party);
            }
        }
    }

    /// <summary>
    /// The allies' part of the <c>factions</c> system, every tick while help is out (called by <see cref="FactionRules"/> after the raid
    /// parties): the guards come onto the map at their tick, keep their posts while the raid goes on, walk off once it is over and leave the
    /// map at the entry tile (see the class remarks).
    /// </summary>
    internal static void Update(Simulation sim, GameWorld world)
    {
        List<AllyHelp> helps = world.Factions.AllyHelpsList;
        for (int i = 0; i < helps.Count; i++)
        {
            AllyHelp help = helps[i];
            bool over = IsRaidOver(world, help.Raid);
            switch (help.State)
            {
                case AllyHelpState.Coming when over:
                    helps[i] = help.AtHome();
                    Left(sim, world, help, TurnedBack);
                    break;
                case AllyHelpState.Coming when sim.Tick >= help.ArriveTick:
                    helps[i] = Arrive(sim, world, help);
                    break;
                case AllyHelpState.Here when over:
                    helps[i] = help with { State = AllyHelpState.Leaving };
                    foreach (EntityId guard in help.Guards)
                    {
                        CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Retreat, help.EntryTile, EntityId.None, CombatStance.Hold, sim.Tick));
                    }

                    sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The guards of {faction} turn home: raid {raid} is over",
                        LogField.Of("faction", FactionIds.NameOf(sim.Content, help.Faction)), LogField.Of("raid", help.Raid));
                    break;
                case AllyHelpState.Here:
                    KeepPosts(sim, world, help);
                    break;
                case AllyHelpState.Leaving:
                    helps[i] = WalkOff(sim, world, help);
                    break;
            }
        }
    }

    /// <summary>True while an ally's help is out (the factions system then runs <see cref="Update"/>).</summary>
    internal static bool AnyOut(GameWorld world) => world.Factions.AllyHelpsList.Exists(h => h.IsOut);

    /// <summary>
    /// A fighter that is neither the hero nor a resident died (called by <see cref="CombatRules"/> before it is removed): a guard of an
    /// ally's help leaves its list and counts among its fallen.
    /// </summary>
    internal static void OnFighterKilled(GameWorld world, EntityId entity)
    {
        List<AllyHelp> helps = world.Factions.AllyHelpsList;
        for (int i = 0; i < helps.Count; i++)
        {
            AllyHelp help = helps[i];
            if (help.Guards.Contains(entity))
            {
                helps[i] = help with { Guards = [.. help.Guards.Where(g => g != entity)], Fallen = help.Fallen + 1 };
                return;
            }
        }
    }

    /// <summary>
    /// Checks the allies' help of a loaded game against its fighters (the faction table checked the rest): every guard is a living fighter of
    /// the player on the map that is neither the hero, a resident nor a party's member. The first problem, or null.
    /// </summary>
    internal static string? CheckOnLoad(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        GameWorld world = sim.World!;
        foreach (AllyHelp help in world.Factions.AllyHelps)
        {
            foreach (EntityId guard in help.Guards)
            {
                if (!sim.Entities.IsAlive(guard) || !world.Combatants.TryGet(guard, out Combatant c) || c.Faction != FactionIds.Player || c.Hp <= 0
                    || world.Heroes.Has(guard) || world.Residents.Has(guard) || world.PartyMembers.Has(guard) || !sim.Positions.Has(guard) || !world.Movers.Has(guard))
                {
                    return $"guard {guard} of the help of faction {help.Faction} is no living fighter of the player on the map";
                }
            }
        }

        return null;
    }

    // The help goes out: the record (in faction order), the event and the log.
    private static void Send(Simulation sim, GameWorld world, byte faction, SettlementRecord town, PartyRecord party)
    {
        int entry = RaidParty.FindEntryTile(sim, world, town.X, town.Y);
        if (entry < 0)
        {
            return;
        }

        long arrive = sim.Tick + RaidParty.TravelTicks(sim, world, town.Id, entry);
        var help = new AllyHelp(faction, AllyHelpState.Coming, sim.Tick, town.Id, party.Id, arrive, entry, 0, 0, []);
        List<AllyHelp> helps = world.Factions.AllyHelpsList;
        int index = IndexOf(world, faction);
        if (index >= 0)
        {
            helps[index] = help;
        }
        else
        {
            int at = 0;
            while (at < helps.Count && helps[at].Faction < faction)
            {
                at++;
            }

            helps.Insert(at, help);
        }

        int count = sim.Content.Factions.AllyHelp.GuardCount;
        world.AddFactionEvent(sim.Tick, FactionEventKind.AllyHelpSent, faction, town.Id, string.Empty, count, party.Id, RaidParty.DirectionFromCenter(sim, world, entry),
            arrive);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "{faction} send {count} guards from town {town} against raid {raid}; they arrive at tick {tick}",
            LogField.Of("faction", FactionIds.NameOf(sim.Content, faction)), LogField.Of("count", count), LogField.Of("town", town.Id), LogField.Of("raid", party.Id),
            LogField.Of("tick", arrive));
    }

    // The guards come onto the map around the entry tile (one per tile while the tiles last) and each takes its post.
    private static AllyHelp Arrive(Simulation sim, GameWorld world, AllyHelp help)
    {
        AllyHelpDef rules = sim.Content.Factions.AllyHelp;
        sim.Content.TryGetId(rules.Unit, out DefId unit);
        List<int> tiles = RaidParty.SpawnTiles(world, help.EntryTile, rules.GuardCount, PathSide.Player);
        IReadOnlyList<int> posts = Arrivals.MeetingTiles(sim);
        var guards = new List<EntityId>(rules.GuardCount);
        for (int n = 0; n < rules.GuardCount; n++)
        {
            EntityId guard = CombatRules.Spawn(sim, unit, FactionIds.Player, tiles[n % tiles.Count]);
            if (guard != EntityId.None)
            {
                guards.Add(guard);
            }
        }

        AllyHelp here = help with { State = AllyHelpState.Here, Sent = guards.Count, Guards = guards };
        for (int k = 0; k < guards.Count; k++)
        {
            TakePost(sim, world, here, k, posts);
        }

        world.AddFactionEvent(sim.Tick, FactionEventKind.AllyArrived, help.Faction, help.Settlement, string.Empty, guards.Count, help.Raid,
            RaidParty.DirectionFromCenter(sim, world, help.EntryTile), help.ArriveTick);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "{count} guards of {faction} arrive at {x},{y} to defend the settlement",
            LogField.Of("count", guards.Count), LogField.Of("faction", FactionIds.NameOf(sim.Content, help.Faction)),
            LogField.Of("x", help.EntryTile % world.Size), LogField.Of("y", help.EntryTile / world.Size));
        return here;
    }

    // Guard `k` holds its post (the meeting tiles spread over the guards; the entry tile without a centre) in the defend stance and walks there.
    private static void TakePost(Simulation sim, GameWorld world, AllyHelp help, int k, IReadOnlyList<int> posts)
    {
        EntityId guard = help.Guards[k];
        int post = posts.Count == 0 ? help.EntryTile : posts[(int)((long)k * posts.Count / Math.Max(1, help.Guards.Count))];
        if (CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Hold, post, EntityId.None, CombatStance.Defend, sim.Tick))
            && AgentMovement.TryPlan(sim, world, guard, post, 0, sprint: false, out Mover planned))
        {
            world.Movers.Get(guard) = planned;
        }
    }

    // While the raid goes on every guard keeps its post: the end of an alarm (the bell) takes the alarm's orders of the player's fighters away.
    private static void KeepPosts(Simulation sim, GameWorld world, AllyHelp help)
    {
        IReadOnlyList<int>? posts = null;
        for (int k = 0; k < help.Guards.Count; k++)
        {
            if (!world.CombatOrders.Has(help.Guards[k]))
            {
                posts ??= Arrivals.MeetingTiles(sim);
                TakePost(sim, world, help, k, posts);
            }
        }
    }

    // The guards walk to the entry tile and leave the map once they stand next to it or have stopped (arrived, or the way is blocked); the
    // help is home when the last has left.
    private static AllyHelp WalkOff(Simulation sim, GameWorld world, AllyHelp help)
    {
        int size = world.Size;
        var staying = new List<EntityId>(help.Guards.Count);
        foreach (EntityId guard in help.Guards)
        {
            bool ordered = world.CombatOrders.TryGet(guard, out CombatOrder order) && order.Kind == CombatOrderKind.Retreat;
            if (!ordered)
            {
                // The alarm's end took the order away: give it again (it plans the way at once).
                CombatRules.SetOrder(sim, guard, new CombatOrder(CombatOrderKind.Retreat, help.EntryTile, EntityId.None, CombatStance.Hold, sim.Tick));
                staying.Add(guard);
                continue;
            }

            Position at = sim.Positions.Get(guard);
            bool there = AgentMovement.Distance(at.TileX, at.TileY, help.EntryTile % size, help.EntryTile / size) <= 1;
            if (there || !world.Movers.Get(guard).IsMoving)
            {
                sim.Buffer.Destroy(guard);
            }
            else
            {
                staying.Add(guard);
            }
        }

        if (staying.Count > 0)
        {
            return staying.Count == help.Guards.Count ? help : help with { Guards = staying };
        }

        Left(sim, world, help, WentHome);
        return help.AtHome();
    }

    // The help is back home (or turned back): the event (the guards that went home and those that fell) and the log.
    private static void Left(Simulation sim, GameWorld world, AllyHelp help, string why)
    {
        int home = help.Sent - help.Fallen;
        world.AddFactionEvent(sim.Tick, FactionEventKind.AllyLeft, help.Faction, help.Settlement, why, home, help.Fallen,
            RaidParty.DirectionFromCenter(sim, world, help.EntryTile), 0);
        sim.Log.Write(sim.Tick, LogLevel.Info, LogCategory, "The guards of {faction} are gone ({why}): {home} went home, {fallen} fell",
            LogField.Of("faction", FactionIds.NameOf(sim.Content, help.Faction)), LogField.Of("why", why), LogField.Of("home", home),
            LogField.Of("fallen", help.Fallen));
    }

    // The raid the help answers is over: its party is gone from the table or walks home off the map.
    private static bool IsRaidOver(GameWorld world, int raid)
    {
        foreach (PartyRecord party in world.Factions.Parties)
        {
            if (party.Id == raid)
            {
                return party.State == PartyState.Returning;
            }
        }

        return true;
    }

    // The town of `faction` that sends help: its settlement nearest to the player's centre (ties: the lower number) that is neither
    // destroyed, subjugated, recovering from a plunder nor the target of the player's raid.
    private static bool TryGetTown(Simulation sim, GameWorld world, int faction, out SettlementRecord town)
    {
        town = default;
        if (Construction.GetTerritory(sim) is not { } territory)
        {
            return false;
        }

        long now = sim.Tick;
        return StrategicSettlements.TryGetNearest(world, faction, territory.CenterX, territory.CenterY, out town,
            s => s.State != SettlementState.Destroyed && !s.IsSubjugated && (s.StateUntilTick == FactionTable.Never || now >= s.StateUntilTick)
                && !PlayerRaidRules.IsTargeted(world, s.Id));
    }

    private static int IndexOf(GameWorld world, int faction) => world.Factions.AllyHelpsList.FindIndex(h => h.Faction == faction);
}
