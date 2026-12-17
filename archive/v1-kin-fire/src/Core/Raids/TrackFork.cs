using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;

namespace Core.Raids;

/// <summary>One way at a fork as the scout tells it (step 3b, wave 3б.14, A2-07, <see cref="TrackFork.WaysOf"/>).</summary>
/// <param name="Way"><see cref="TrackFork.Onward"/> or <see cref="TrackFork.Aside"/> (the argument of the answer).</param>
/// <param name="Direction">Where the way leads from the fork (towards its end).</param>
/// <param name="Walkers">How many walked it.</param>
/// <param name="Packs">True when they carried loot (their marks show packs).</param>
/// <param name="Strength">The strength of its first mark past the fork now (the stronger way is the one the scout takes himself).</param>
public readonly record struct ForkWay(int Way, CompassDirection Direction, int Walkers, bool Packs, int Strength);

/// <summary>
/// The fork of a raid's way back and the scout's letter at it (concept rework step 3b, wave 3б.14, A2-07; <see cref="TrailForkDef"/>,
/// <c>raids.json fork</c>, <see cref="TrailFork"/>): a couple of times in a search the scout writes «the trail forks: two walked north light, four east
/// with packs — which way?», so the search stays the player's own without micromanagement.
/// </summary>
/// <remarks>
/// <para><b>The split</b> (<see cref="Split"/>, from <see cref="TrailRules.LayRetreat"/>): when at least <see cref="TrailForkDef.MinSurvivors"/> walk home
/// and a hash roll of the raid is below <see cref="TrailForkDef.Permille"/>, some of them (1 … all but one, a roll) split off at the halt nearest the middle
/// of the way and walk to another place: from a stand to its camp, else to the abandoned site (WLD-05) nearest the fork, no farther from it than the
/// raid's source, else (AX60, decided (в)) to the camp of the same race nearest the fork that is not the source or its home — no place, no fork. Both ways are real (A2-08, false trails, is out); the side way leads away from the source. The loot goes with the
/// bigger group; each way is as strong as its walkers make it (<see cref="TrailRules.RetreatStrengthOf"/>), the trail before the fork stays as it was.</para>
/// <para><b>At the fork</b> (<see cref="Reach"/>, from <see cref="TrackReading.Step"/>): the scout who stands at it and reads on writes
/// (<see cref="ForkReached"/>, at most <see cref="TrailForkDef.MaxLetters"/> letters about one fork) and waits <see cref="TrailForkDef.WaitHours"/>
/// game hours (<see cref="ScoutMode.AwaitingBranch"/>). The answer (<see cref="ScoutOrderCommand"/> with <see cref="ScoutOrder.Branch"/>) sends him on at
/// once: <see cref="Onward"/>, <see cref="Aside"/> or <see cref="Self"/> («Решай сам»: the stronger way). With no answer, or past the letters, he takes the
/// stronger way himself (<see cref="ForkTaken"/>). Once somebody walked the side way to its end, the scouts know it leads astray and go on without asking.</para>
/// <para><b>The side way's end</b> (<see cref="SideEnd"/>): he looks around it (the fog opens, so the search crosses the place out) and walks back to the
/// fork (<see cref="ForkAstraySite"/>, <see cref="ForkAstrayCamp"/>), then reads on along the trail.</para>
/// <para>Integers only; the rolls are hashes of the seed, a salt, the raid and the tick its way back was laid, so no random stream moves.</para>
/// </remarks>
public static class TrackFork
{
    /// <summary>The answer «Решай сам»: the scout takes the stronger way.</summary>
    public const int Self = 0;

    /// <summary>The answer: on along the trail.</summary>
    public const int Onward = 1;

    /// <summary>The answer: the side way.</summary>
    public const int Aside = 2;

    /// <summary>
    /// Event reason (<see cref="FactionEventKind.RaidTrack"/>): the scout stands at a fork and waits for the player's word (the direction: the fork's side of
    /// the town; <see cref="FactionEvent.AtTick"/> the tick he decides himself).
    /// </summary>
    public const string ForkReached = "fork";

    /// <summary>Event reason: no word came (or no letter was left) and the scout took the stronger way himself (the direction: where it leads).</summary>
    public const string ForkTaken = "fork_taken";

    /// <summary>Event reason: the side way led to an abandoned site; he walks back to the fork (the direction: the site's side; AtTick: back at the fork).</summary>
    public const string ForkAstraySite = "fork_site";

    /// <summary>Event reason: the side way led to another camp (a stand's own camp, or another camp of the race), not the source; he walks back to the fork.</summary>
    public const string ForkAstrayCamp = "fork_camp";

    /// <summary>Refusal of the answer: the scout does not wait at a fork.</summary>
    public const string NotAtFork = "not_at_fork";

    /// <summary>Refusal of the answer: no such way.</summary>
    public const string UnknownWay = "unknown_way";

    private const int Permille = 1000;

    // Salts of the split's rolls (odd constants, fixed for the saves' sake): whether the way back forks, and how many split off.
    private const ulong SplitSalt = 0x1F83_D9AB_FB41_BD6BUL;
    private const ulong WalkersSalt = 0x5BE0_CD19_137E_2179UL;

    /// <summary>The scout waiting at a fork now (the first in entity order), or null.</summary>
    public static ScoutTrip? Waiting(GameWorld world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Scouting.Trips.FirstOrDefault(t => t.OnTrack && t.Mode == ScoutMode.AwaitingBranch);
    }

    /// <summary>
    /// The trail of the fork the letters about camp <paramref name="settlement"/> tell: the trail of the scout waiting at a fork of it, else the newest
    /// trail of the camp that forks; null for none.
    /// </summary>
    public static RaidTrail? ForkedTrailOf(GameWorld world, int settlement)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (world.Scouting.Trips.FirstOrDefault(t => t.OnTrack && t.Settlement == settlement && t.Mode == ScoutMode.AwaitingBranch) is { } trip
            && world.Factions.Trails.TryGet(trip.TrailId, out RaidTrail waited) && waited.Fork is not null)
        {
            return waited;
        }

        return world.Factions.Trails.All.LastOrDefault(t => t.Source == settlement && t.Fork is not null);
    }

    /// <summary>
    /// The two ways at the fork of <paramref name="trail"/> (none when it does not fork), in the order of their directions (north first, clockwise), so the
    /// order tells nothing of which leads to the source.
    /// </summary>
    public static IReadOnlyList<ForkWay> WaysOf(Simulation sim, RaidTrail trail)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(trail);
        if (trail.Fork is not { } fork || sim.World is not { } world || sim.Content.Raids.Trail is not { } rules)
        {
            return [];
        }

        int size = world.Size;
        int from = trail.Marks[fork.At].Tile;
        IReadOnlyList<TrailMark> onward = trail.Marks;
        CompassDirection onwardTo = DirectionOf(from, onward[^1].Tile, size);
        CompassDirection asideTo = DirectionOf(from, fork.Marks[^1].Tile, size);
        if (onwardTo == asideTo)
        {
            // Both ends lie the same way: the first steps tell them apart.
            onwardTo = DirectionOf(from, onward[fork.At + 1].Tile, size);
            asideTo = DirectionOf(from, fork.Marks[1].Tile, size);
        }

        long tick = sim.Tick;
        long day = sim.Calendar.TicksPerDay;
        var ways = new List<ForkWay>
        {
            new(Onward, onwardTo, fork.MainWalkers, Carries(onward.Skip(fork.At + 1)), TrailRules.StrengthAt(rules, trail, onward[fork.At + 1], tick, day)),
            new(Aside, asideTo, fork.Walkers, Carries(fork.Marks.Skip(1)), TrailRules.StrengthAt(rules, trail, fork.Marks[1], tick, day)),
        };
        return [.. ways.OrderBy(w => (int)w.Direction).ThenBy(w => w.Way)];
    }

    /// <summary>The stronger way at the fork of <paramref name="trail"/> now (<see cref="Aside"/> only when strictly stronger, else <see cref="Onward"/>).</summary>
    public static int Stronger(Simulation sim, RaidTrail trail)
    {
        IReadOnlyList<ForkWay> ways = WaysOf(sim, trail);
        int onward = ways.FirstOrDefault(w => w.Way == Onward).Strength;
        int aside = ways.FirstOrDefault(w => w.Way == Aside).Strength;
        return ways.Count == 2 && aside > onward ? Aside : Onward;
    }

    /// <summary>
    /// Why the answer <paramref name="way"/> of <paramref name="scout"/> would be refused now: <see cref="Scouting.NoTrip"/>, <see cref="NotAtFork"/>,
    /// <see cref="UnknownWay"/>; null when it goes.
    /// </summary>
    public static string? WhyNot(Simulation sim, EntityId scout, int way)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || world.Scouting.Trips.FirstOrDefault(t => t.Scout == scout) is not { } trip)
        {
            return Scouting.NoTrip;
        }

        if (!trip.OnTrack || trip.Mode != ScoutMode.AwaitingBranch)
        {
            return NotAtFork;
        }

        return way is Self or Onward or Aside ? null : UnknownWay;
    }

    /// <summary>Executes the answer at a fork (see the class remarks), or refuses it with an event.</summary>
    internal static void Answer(Simulation sim, EntityId scout, int way)
    {
        if (WhyNot(sim, scout, way) is { } why)
        {
            sim.Log.Write(sim.Tick, LogLevel.Warning, Scouting.LogCategory, "{kind} ignored: {why}", LogField.Of("kind", ScoutOrderCommand.KindName), LogField.Of("why", why));
            sim.World?.AddCombatEvent(sim.Tick, Combat.CombatEventKind.CommandRejected, scout, EntityId.None, ScoutOrderCommand.KindName, why, -1, -1);
            return;
        }

        GameWorld world = sim.World!;
        ScoutTrip trip = world.Scouting.Trips.First(t => t.Scout == scout);
        if (!world.Factions.Trails.TryGet(trip.TrailId, out RaidTrail trail) || trail.Fork is null)
        {
            // The trail is gone meanwhile: his next step loses it (TrackReading.Step).
            world.Scouting.Set(trip with { Mode = ScoutMode.Reading, NextTick = sim.Tick + 1 });
            return;
        }

        Decide(sim, world, trail, trip, way, answered: true);
    }

    /// <summary>True when the scout of <paramref name="trip"/> stands at the fork of <paramref name="trail"/> (on the trail, not on the side way).</summary>
    internal static bool StandsAt(RaidTrail trail, ScoutTrip trip) => !trip.Branch && trail.Fork is { } fork && trip.MarkIndex == fork.At;

    /// <summary>
    /// The scout stands at the fork and reads on (see the class remarks): on along the trail once the side way is known to lead astray; else he writes and
    /// waits while letters are left, or takes the stronger way himself.
    /// </summary>
    internal static void Reach(Simulation sim, GameWorld world, RaidTrail trail, ScoutTrip trip)
    {
        TrailFork fork = trail.Fork!;
        if (fork.KnownAstray || sim.Content.Raids.Fork is not { } rules)
        {
            TrackReading.ReadOn(sim, world, trail, trip);
            return;
        }

        if (fork.Letters >= rules.MaxLetters)
        {
            Decide(sim, world, trail, trip, Self, answered: false);
            return;
        }

        world.Factions.Trails.Set(trail with { Fork = fork with { Letters = fork.Letters + 1 } });
        long until = sim.Tick + ((long)rules.WaitHours * TicksPerHour(sim));
        ScoutTrip waiting = trip with { Mode = ScoutMode.AwaitingBranch, Misses = 0, NextTick = until };
        world.Scouting.Set(waiting);
        if (StrategicSettlements.TryGet(world, trip.Settlement, out SettlementRecord camp))
        {
            Scouting.TrackEvent(sim, world, camp, ForkReached, waiting, until, trail.Marks[fork.At].Tile);
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, Scouting.LogCategory, "Scout {scout} stands at the fork of trail {trail} (mark {mark}) and waits for word until {tick}",
            LogField.Of("scout", trip.Scout.ToString()), LogField.Of("trail", trail.Id), LogField.Of("mark", fork.At), LogField.Of("tick", until));
    }

    /// <summary>
    /// The scout at the fork takes way <paramref name="way"/> now (<see cref="Self"/>: the stronger) and reads its next mark; one who decided himself
    /// (<paramref name="answered"/> false) tells it.
    /// </summary>
    internal static void Decide(Simulation sim, GameWorld world, RaidTrail trail, ScoutTrip trip, int way, bool answered)
    {
        int chosen = way == Self ? Stronger(sim, trail) : way;
        if (!answered && StrategicSettlements.TryGet(world, trip.Settlement, out SettlementRecord camp))
        {
            // The direction is the side of the town the chosen way's end lies on.
            Scouting.TrackEvent(sim, world, camp, ForkTaken, trip, sim.Tick, chosen == Aside ? trail.Fork!.Marks[^1].Tile : trail.Marks[^1].Tile);
        }

        ScoutTrip on = chosen == Aside
            ? trip with { Branch = true, MarkIndex = 0, Mode = ScoutMode.Reading, Misses = 0 }
            : trip with { Mode = ScoutMode.Reading, Misses = 0 };
        world.Scouting.Set(on);
        sim.Log.Write(sim.Tick, LogLevel.Info, Scouting.LogCategory, "Scout {scout} takes the {way} way at the fork of trail {trail}{self}",
            LogField.Of("scout", trip.Scout.ToString()), LogField.Of("way", chosen == Aside ? "side" : "onward"), LogField.Of("trail", trail.Id),
            LogField.Of("self", answered ? string.Empty : " by himself"));
        TrackReading.ReadOn(sim, world, trail, on);
    }

    /// <summary>
    /// The scout reached the end of the side way (see the class remarks): he looks around it, tells where it led, and walks back to the fork.
    /// </summary>
    internal static void SideEnd(Simulation sim, GameWorld world, ScoutingDef rules, RaidTrail trail, ScoutTrip trip)
    {
        TrailFork fork = trail.Fork!;
        int size = world.Size;
        int end = fork.Marks[^1].Tile;
        TrackReading.ExploreAround(world, trip, end, rules.Tracking.FogRadiusTiles);
        int back = trail.Marks[fork.At].Tile;
        long there = sim.Tick + TrackReading.WalkTicks(rules, Distance(end, back, size), trip.Lodge != EntityId.None);
        ScoutTrip walking = trip with { Branch = false, MarkIndex = fork.At, Mode = ScoutMode.ToTrail, Misses = 0, NextTick = there };
        world.Scouting.Set(walking);
        bool camp = SearchRules.SettlementAt(world, end % size, end / size) != 0;
        if (StrategicSettlements.TryGet(world, trip.Settlement, out SettlementRecord source))
        {
            Scouting.TrackEvent(sim, world, source, camp ? ForkAstrayCamp : ForkAstraySite, walking, there, end);
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, Scouting.LogCategory, "Scout {scout} reaches the end of the side way of trail {trail} at tile {tile} ({what}) and walks back to the fork",
            LogField.Of("scout", trip.Scout.ToString()), LogField.Of("trail", trail.Id), LogField.Of("tile", end), LogField.Of("what", camp ? "a camp" : "an abandoned site"));
    }

    /// <summary>
    /// The way back <paramref name="trail"/> of a raid from <paramref name="source"/>, just laid for <paramref name="survivors"/> survivors, may fork (see the
    /// class remarks); <paramref name="loot"/>, <paramref name="repelled"/> and <paramref name="cloth"/> (the rags' bonus, 0 without) are the way back's.
    /// </summary>
    internal static void Split(Simulation sim, GameWorld world, RaidTrailDef trails, RaidTrail trail, SettlementRecord source, int survivors, bool loot,
        bool repelled, int cloth)
    {
        if (sim.Content.Raids.Fork is { } rules && survivors >= rules.MinSurvivors
            && TrackReading.Roll(sim.Seed, trail.Party, trail.LaidTick, 0, SplitSalt, Permille) < rules.Permille)
        {
            SplitNow(sim, world, trails, trail, source, survivors, loot, repelled, cloth);
        }
    }

    /// <summary>
    /// Screenshots and dev checks only (not a rule of the game; no command reaches it): forks the way back <paramref name="trailId"/> now as a split of
    /// <paramref name="survivors"/> survivors with loot would, whatever its roll. False when it cannot: no such trail or source, no fork data, a forked
    /// trail, a way too short, no place for the side way to lead to. A tile <paramref name="to"/> (≥ 0) is where the side way leads instead of the rule's
    /// place (a screenshot needs a short side way where the abandoned sites lie far).
    /// </summary>
    public static bool ForceSplit(Simulation sim, int trailId, int survivors, int to = -1)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || sim.Content.Raids.Trail is not { } trails || sim.Content.Raids.Fork is null || survivors < 2
            || !world.Factions.Trails.TryGet(trailId, out RaidTrail trail) || trail.Fork is not null
            || !StrategicSettlements.TryGet(world, trail.Source, out SettlementRecord source))
        {
            return false;
        }

        SplitNow(sim, world, trails, trail, source, survivors, loot: true, repelled: false, cloth: 0, to < 0 || to >= world.Size * world.Size ? -1 : to);
        return world.Factions.Trails.TryGet(trailId, out RaidTrail forked) && forked.Fork is not null;
    }

    // The split itself, the roll passed (see Split); `place` (≥ 0) instead of the rule's place.
    private static void SplitNow(Simulation sim, GameWorld world, RaidTrailDef trails, RaidTrail trail, SettlementRecord source, int survivors, bool loot,
        bool repelled, int cloth, int place = -1)
    {
        if (trail.Marks.Count < 3 || trail.Fork is not null)
        {
            return;
        }

        int at = ForkMark(trails, trail.LastMark);
        int from = trail.Marks[at].Tile;
        int to = place >= 0 ? place : PlaceOf(world, source, from, (source.Y * world.Size) + source.X);
        if (to < 0 || to == from)
        {
            return;
        }

        int aside = 1 + TrackReading.Roll(sim.Seed, trail.Party, trail.LaidTick, 1, WalkersSalt, survivors - 1);
        int onward = survivors - aside;
        bool onwardCarries = onward >= aside;
        int onwardStrength = TrailRules.WithHand(sim, source.Id, TrailRules.RetreatStrengthOf(trails, onward, loot && onwardCarries, repelled) + cloth);
        int asideStrength = TrailRules.WithHand(sim, source.Id, TrailRules.RetreatStrengthOf(trails, aside, loot && !onwardCarries, repelled));
        TrailMarkKind asideKind = repelled ? TrailMarkKind.Blood : loot && !onwardCarries ? TrailMarkKind.Pack : TrailMarkKind.Path;
        List<TrailMark> side = TrailRules.MarksOf(trails, TrailRules.RouteOf(sim, world, from, to), asideStrength, asideKind);
        if (side.Count < 2)
        {
            return;
        }

        side[0] = side[0] with { Tile = from };
        var marks = new List<TrailMark>(trail.Marks);
        for (int i = at + 1; i < marks.Count; i++)
        {
            marks[i] = marks[i] with { Kind = marks[i].Kind == TrailMarkKind.Pack && !onwardCarries ? TrailMarkKind.Path : marks[i].Kind, Strength = onwardStrength };
        }

        world.Factions.Trails.Set(trail with { Marks = marks, Fork = new TrailFork(at, side, 0, aside, onward, 0) });
        sim.Log.Write(sim.Tick, LogLevel.Info, RaidDecision.LogCategory, "The way back {trail} forks at mark {mark}: {aside} walk to tile {to}, {onward} on to camp {camp}",
            LogField.Of("trail", trail.Id), LogField.Of("mark", at), LogField.Of("aside", aside), LogField.Of("to", to), LogField.Of("onward", onward),
            LogField.Of("camp", source.Id));
    }

    /// <summary>
    /// The mark a way back of <paramref name="last"/> + 1 marks forks at: the halt (<see cref="RaidTrailDef.HaltEveryMarks"/>) nearest its middle (the
    /// lower on a tie), else the middle mark; never its first or last.
    /// </summary>
    public static int ForkMark(RaidTrailDef rules, int last)
    {
        ArgumentNullException.ThrowIfNull(rules);
        int every = Math.Max(1, rules.HaltEveryMarks);
        int best = -1;
        for (int i = 1; i < last; i++)
        {
            if (i % every == 0 && (best < 0 || Math.Abs((2 * i) - last) < Math.Abs((2 * best) - last)))
            {
                best = i;
            }
        }

        return best > 0 ? best : Math.Max(1, last / 2);
    }

    // Where the side way leads from the fork `from` (see the class remarks): a stand's camp, else the nearest abandoned site no farther than the source
    // itself (`home`, its tile: the way may be cut short of it); -1 for none.
    private static int PlaceOf(GameWorld world, SettlementRecord source, int from, int home)
    {
        int size = world.Size;
        if (source.IsStand)
        {
            return StrategicSettlements.TryGet(world, source.Owner, out SettlementRecord camp) && camp.State != SettlementState.Destroyed
                ? (camp.Y * size) + camp.X : -1;
        }

        int reach = Distance(from, home, size);
        int best = -1;
        int bestDistance = int.MaxValue;
        foreach (int index in SearchRules.AbandonedSites(world))
        {
            WorldGen.SettlementSite site = world.Map.SettlementSites[index];
            int tile = (site.Y * size) + site.X;
            int distance = Distance(from, tile, size);
            if (distance <= reach && distance < bestDistance)
            {
                (best, bestDistance) = (tile, distance);
            }
        }

        if (best >= 0)
        {
            return best;
        }

        // AX60 (в): no abandoned site that near — another camp of the race (not a stand, not the source or its home, not destroyed), the nearest.
        int owner = StrategicSettlements.HomeOf(world, source.Id);
        return StrategicSettlements.TryGetNearest(world, source.Faction, from % size, from / size, out SettlementRecord other,
            s => !s.IsStand && s.Id != source.Id && s.Id != owner && s.State != SettlementState.Destroyed)
            ? (other.Y * size) + other.X : -1;
    }

    // True when a mark of `marks` shows packs (the loot went that way).
    private static bool Carries(IEnumerable<TrailMark> marks) => marks.Any(m => m.Kind == TrailMarkKind.Pack);

    private static CompassDirection DirectionOf(int from, int to, int size) =>
        RaidParty.DirectionOf((to % size) - (from % size), (to / size) - (from / size));

    private static long TicksPerHour(Simulation sim) => Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);

    private static int Distance(int a, int b, int size) => Math.Max(Math.Abs((a % size) - (b % size)), Math.Abs((a / size) - (b / size)));
}
