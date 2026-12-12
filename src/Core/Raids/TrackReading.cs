using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Logging;
using Core.Sim;
using Core.WorldGen;

namespace Core.Raids;

/// <summary>
/// The scout on the raid's trail (concept rework step 3b, A2-06, A2-05; <see cref="TrackingDef"/>): the steps of a trip on the track
/// (<see cref="ScoutTrip"/>, <see cref="ScoutMode"/>), each at the trip's <see cref="ScoutTrip.NextTick"/>, wired from <see cref="Scouting.Tick"/>.
/// </summary>
/// <remarks>
/// <para><b>To the trail.</b> The scout walks <see cref="ScoutingDef.TrackTicksPerTile"/> a tile (Chebyshev; a resident without a lodge
/// <see cref="ScoutingDef.TrackLaborerPacePermille"/> as long) to the near end of the last raid's trail, or to the furthest mark somebody read on
/// it, and starts reading there: the fog opens <see cref="TrackingDef.FogRadiusTiles"/> around every mark he stands at.</para>
/// <para><b>Reading.</b> After <see cref="TrackingDef.ReadHoursMin"/>…<see cref="TrackingDef.ReadHoursMax"/> game hours (a roll) he tries the next
/// mark: a roll of 0…999 below <see cref="ChanceOf"/> — the mark's strength now (<see cref="TrailRules.StrengthAt"/>) × his skill
/// (<see cref="TrackingDef.LodgeSkillPermille"/>, <see cref="TrackingDef.AloneSkillPermille"/>) × the ground of the mark's tile
/// (<see cref="TerrainOf"/>), in thousandths, and <see cref="TrackingDef.WarPathBonusPermille"/> more of it for a mark on the camp's worn war path
/// (<see cref="WarPathRules.IsOnWornPath"/>). A success takes him to the mark (the walk there plus the next reading's hours until his next step;
/// the trail remembers the furthest mark read). A miss sends him walking circles around the last mark he read, one game hour each, of
/// <see cref="TrackingDef.CircleRadii"/> tiles (the fog opens over each), at <see cref="TrackingDef.CircleChancePermille"/> of the chance; a circle
/// that finds the trail goes on as a success. After <see cref="TrackingDef.MissesToLose"/> circles in vain in a row the track is lost: the event
/// <see cref="Scouting.TrackLostTrail"/> names where it went, and he walks home (<see cref="ScoutingDef.TicksPerTile"/> a tile) — the next scout
/// starts at the furthest mark read.</para>
/// <para><b>At the camp</b> (the trail's last mark) he walks into an ambush with the chance of a look at a camp
/// (<see cref="ScoutingDef.LossPermille"/>, a resident on his own <see cref="ScoutingDef.TrackLaborerLossPermille"/>, while the camp gathers a war
/// party at least <see cref="ScoutingDef.GatheringLossPermille"/>): he is wounded, not killed ([предложение], P-306; a look at a camp still kills),
/// the event <see cref="Scouting.TrackWounded"/>, and he comes home with <see cref="TrackingDef.WoundHpPermille"/> of his health for the healer.
/// Otherwise the camp is found at once (<see cref="Scouting.IsFound"/>: its center and the circle of <see cref="RaidBalanceDef.TrackRevealTiles"/>
/// are explored, the event <see cref="Scouting.TrackFound"/>), and what he saw goes home with him as the player's intel. A camp gone by then is
/// <see cref="Scouting.TrackNothing"/>.</para>
/// <para>Integers only; every roll is a hash of the seed, a salt, the scout, the tick the trip left and the tick of the step
/// (<see cref="Roll"/>), so no random stream moves.</para>
/// </remarks>
public static class TrackReading
{
    private const int Permille = 1000;

    // Salts of the rolls of a trip on the track (odd constants, fixed for the saves' sake): the reading, its hours, the ambush at the camp.
    private const ulong ReadSalt = 0x3C6E_F372_FE94_F82BUL;
    private const ulong HoursSalt = 0x6A09_E667_F3BC_C909UL;
    private const ulong AmbushSalt = 0x510E_527F_ADE6_82D1UL;

    /// <summary>
    /// The chance, in thousandths (0…1000), that a scout reads a mark of <paramref name="strength"/> on ground of
    /// <paramref name="terrainPermille"/>: the strength × the skill of a lodge's scout (<paramref name="fromLodge"/>) or of a resident on his own ×
    /// the ground, in thousandths; a mark on its camp's worn war path (<paramref name="onWornPath"/>, step 3b, WLD-11) with
    /// <see cref="TrackingDef.WarPathBonusPermille"/> more of it.
    /// </summary>
    public static int ChanceOf(TrackingDef rules, int strength, bool fromLodge, int terrainPermille, bool onWornPath = false)
    {
        ArgumentNullException.ThrowIfNull(rules);
        long skill = fromLodge ? rules.LodgeSkillPermille : rules.AloneSkillPermille;
        long chance = (long)Math.Max(0, strength) * skill / Permille * Math.Max(0, terrainPermille) / Permille;
        if (onWornPath)
        {
            chance = chance * (Permille + rules.WarPathBonusPermille) / Permille;
        }

        return (int)Math.Clamp(chance, 0, Permille);
    }

    /// <summary>
    /// The next mode after a roll (see the class remarks): reading or circling with <paramref name="chance"/> (a circle at
    /// <see cref="TrackingDef.CircleChancePermille"/> of it) against <paramref name="roll"/> (0…999). Advance: the next mark is read (mode
    /// <see cref="ScoutMode.Reading"/>, no misses). Otherwise a reading starts the circles; a circle in vain counts a miss, and the
    /// <see cref="TrackingDef.MissesToLose"/>-th loses the track (mode <see cref="ScoutMode.Returning"/>).
    /// </summary>
    public static (ScoutMode Mode, int Misses, bool Advance) Next(TrackingDef rules, ScoutMode mode, int misses, int chance, int roll)
    {
        ArgumentNullException.ThrowIfNull(rules);
        bool circling = mode == ScoutMode.Circling;
        int needed = circling ? (int)((long)chance * rules.CircleChancePermille / Permille) : chance;
        if (roll < needed)
        {
            return (ScoutMode.Reading, 0, true);
        }

        if (!circling)
        {
            return (ScoutMode.Circling, 0, false);
        }

        return misses + 1 >= rules.MissesToLose ? (ScoutMode.Returning, misses + 1, false) : (ScoutMode.Circling, misses + 1, false);
    }

    /// <summary>The game hours the reading of a mark takes for <paramref name="roll"/> (0…999): <see cref="TrackingDef.ReadHoursMin"/>…<see cref="TrackingDef.ReadHoursMax"/>.</summary>
    public static int ReadHours(TrackingDef rules, int roll)
    {
        ArgumentNullException.ThrowIfNull(rules);
        int span = Math.Max(0, rules.ReadHoursMax - rules.ReadHoursMin) + 1;
        return rules.ReadHoursMin + (Math.Clamp(roll, 0, Permille - 1) * span / Permille);
    }

    /// <summary>The radius of the circle walked after <paramref name="misses"/> circles in vain (the last radius repeats).</summary>
    public static int CircleRadius(TrackingDef rules, int misses)
    {
        ArgumentNullException.ThrowIfNull(rules);
        IReadOnlyList<int> radii = rules.CircleRadii;
        return radii.Count == 0 ? 0 : radii[Math.Clamp(misses, 0, radii.Count - 1)];
    }

    /// <summary>Ticks of a walk of <paramref name="tiles"/> tiles on the track (at least one tile): <see cref="ScoutingDef.TrackTicksPerTile"/> each, slower without a lodge.</summary>
    public static long WalkTicks(ScoutingDef rules, int tiles, bool fromLodge)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return Pace(rules, (long)Math.Max(1, tiles) * rules.TrackTicksPerTile, fromLodge);
    }

    /// <summary>Ticks of the walk home of <paramref name="tiles"/> tiles (at least one tile): <see cref="ScoutingDef.TicksPerTile"/> each, slower without a lodge.</summary>
    public static long HomeTicks(ScoutingDef rules, int tiles, bool fromLodge)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return Pace(rules, (long)Math.Max(1, tiles) * rules.TicksPerTile, fromLodge);
    }

    /// <summary>
    /// The ground of <paramref name="tile"/> for the reading, in thousandths (<see cref="TrackTerrainDef"/>): a river is a ford, a stone outcrop
    /// or ore is stone, else its biome (water reads as a ford).
    /// </summary>
    public static int TerrainOf(Simulation sim, int tile)
    {
        ArgumentNullException.ThrowIfNull(sim);
        TrackTerrainDef? ground = sim.Content.Campaign.Scouting?.Tracking.Terrain;
        if (ground is null || sim.World is not { } world || tile < 0 || tile >= world.Size * world.Size)
        {
            return Permille;
        }

        int x = tile % world.Size;
        int y = tile / world.Size;
        TerrainMap terrain = world.Map.Terrain;
        if (terrain.IsRiver(x, y))
        {
            return ground.Ford;
        }

        if (world.Map.GetResource(x, y) is ResourceKind.Stone or ResourceKind.Ore or ResourceKind.OreVein)
        {
            return ground.Stone;
        }

        return terrain.GetBiome(x, y) switch
        {
            Biome.Meadow => ground.Meadow,
            Biome.Forest => ground.Forest,
            Biome.Mountain => ground.Mountain,
            Biome.Wasteland => ground.Wasteland,
            _ => ground.Ford,
        };
    }

    /// <summary>0…<paramref name="range"/>−1 from the seed, a salt, the scout's entity index, the tick his trip left and the tick of the step.</summary>
    public static int Roll(ulong seed, int scout, long startTick, long step, ulong salt, int range) =>
        (int)(SplitMix64.Mix(seed ^ SplitMix64.Mix(salt ^ ((ulong)(uint)scout * SplitMix64.Gamma) ^ (ulong)startTick ^ SplitMix64.Mix((ulong)step)))
            % (ulong)Math.Max(1, range));

    /// <summary>The salt of the reading's roll (for the tests that walk a trail with the pure functions).</summary>
    public static ulong ReadRollSalt => ReadSalt;

    /// <summary>The salt of the roll of a reading's hours.</summary>
    public static ulong HoursRollSalt => HoursSalt;

    /// <summary>
    /// About how many game hours <paramref name="trip"/> still needs until he is home (at least 1): while he searches, the walk to and along the
    /// rest of the trail, the mean reading of every mark left and the walk home from the camp, as if every mark were read at the first try;
    /// once he turned home, the hours until he is back.
    /// </summary>
    public static int EstimateHours(Simulation sim, ScoutTrip trip)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(trip);
        long perHour = TicksPerHour(sim);
        long ticks;
        if (trip.Mode == ScoutMode.Watching)
        {
            // Step 3b, wave 3б.13 (A2-24): a watch — until it ends (on his way there: the walk and the whole watch), then the walk home.
            long days = (long)(sim.Content.Raids.SearchRewards?.WatchDays ?? 0) * sim.Calendar.TicksPerDay;
            long end = trip.WatchEndTick == FactionTable.Never ? trip.NextTick + days : trip.WatchEndTick;
            long walk = sim.World is { } w && sim.Content.Campaign.Scouting is { } scouting && StrategicSettlements.TryGet(w, trip.Settlement, out SettlementRecord place)
                ? HomeTicks(scouting, Distance((place.Y * w.Size) + place.X, Scouting.HomeTile(sim, w, trip), w.Size), trip.Lodge != EntityId.None) : 0;
            ticks = end - sim.Tick + walk;
        }
        else if (!trip.Searching || sim.World is not { } world || sim.Content.Campaign.Scouting is not { } rules
            || !world.Factions.Trails.TryGet(trip.TrailId, out RaidTrail trail) || trip.MarkIndex >= MarksOf(trail, trip).Count)
        {
            ticks = trip.OnTrack && !trip.Searching ? trip.HomeTick - sim.Tick : trip.NextTick - sim.Tick;
        }
        else
        {
            bool fromLodge = trip.Lodge != EntityId.None;
            int size = world.Size;
            ticks = Math.Max(0, trip.NextTick - sim.Tick);
            IReadOnlyList<TrailMark> marks = MarksOf(trail, trip);
            int at = trip.Mode == ScoutMode.ToTrail ? marks[trip.MarkIndex].Tile : trip.Tile;

            // Step 3b, wave 3б.14 (A2-07): on the side way, the rest of it, the walk back to the fork and the trail on from there.
            var ahead = new List<int>();
            for (int i = trip.MarkIndex + 1; i < marks.Count; i++)
            {
                ahead.Add(marks[i].Tile);
            }

            int from = trip.MarkIndex;
            if (trip.Branch && trail.Fork is { } fork)
            {
                ahead.Add(trail.Marks[fork.At].Tile);
                from = fork.At;
                for (int i = fork.At + 1; i <= trail.LastMark; i++)
                {
                    ahead.Add(trail.Marks[i].Tile);
                }
            }

            foreach (int tile in ahead)
            {
                ticks += WalkTicks(rules, Distance(at, tile, size), fromLodge);
                at = tile;
            }

            // A reading before every mark left but the camp's; the one under way now is in NextTick already (not so on the way to the trail or at a fork).
            int left = (trip.Branch ? marks.Count - 1 - trip.MarkIndex : 0) + trail.LastMark - from;
            long meanRead = (long)(rules.Tracking.ReadHoursMin + rules.Tracking.ReadHoursMax) * perHour / 2;
            ticks += Math.Max(0, trip.Mode is ScoutMode.ToTrail or ScoutMode.AwaitingBranch ? left : left - 1) * meanRead;
            ticks += HomeTicks(rules, Distance(at, Scouting.HomeTile(sim, world, trip), size), fromLodge);
        }

        return (int)Math.Max(1, Math.Min(int.MaxValue, (Math.Max(0, ticks) + perHour - 1) / perHour));
    }

    /// <summary>
    /// A step of <paramref name="trip"/>, a scout on the track who still searches (see the class remarks): he reaches the trail, reads or circles,
    /// loses the track, or stands at the camp. A trip whose trail is gone loses the track.
    /// </summary>
    internal static void Step(Simulation sim, GameWorld world, ScoutTrip trip)
    {
        if (sim.Content.Campaign.Scouting is not { } rules || sim.Content.Raids.Trail is not { } trails || !world.Factions.Trails.TryGet(trip.TrailId, out RaidTrail trail)
            || (trip.Branch && trail.Fork is null) || trip.MarkIndex > MarksOf(trail, trip).Count - 1)
        {
            Lose(sim, world, trip, sim.Content.Campaign.Scouting);
            return;
        }

        if (trip.Mode == ScoutMode.AwaitingBranch)
        {
            if (trail.Fork is null)
            {
                Lose(sim, world, trip, rules);
                return;
            }

            TrackFork.Decide(sim, world, trail, trip, TrackFork.Self, answered: false); // step 3b, wave 3б.14 (A2-07): no word came
        }
        else if (trip.Mode == ScoutMode.ToTrail)
        {
            Arrive(sim, world, rules, trail, trip);
        }
        else if (trip.Branch && trip.MarkIndex >= trail.Fork!.LastMark)
        {
            TrackFork.SideEnd(sim, world, rules, trail, trip); // wave 3б.14: the side way led astray
        }
        else if (!trip.Branch && trip.MarkIndex >= trail.LastMark && trail.Leg == TrailLeg.Released && !EndsAtCamp(world, trail))
        {
            Deceived(sim, world, rules, trail, trip);
        }
        else if (!trip.Branch && trip.MarkIndex >= trail.LastMark)
        {
            AtCamp(sim, world, rules, trip);
        }
        else if (trip.Mode == ScoutMode.Reading && TrackFork.StandsAt(trail, trip))
        {
            TrackFork.Reach(sim, world, trail, trip); // wave 3б.14: he stands at the fork
        }
        else
        {
            Read(sim, world, rules, trails, trail, trip);
        }
    }

    /// <summary>
    /// Step 3b, wave 3б.14 (A2-07): the marks the scout of <paramref name="trip"/> reads — the side way of the fork while he is on it, else the trail's.
    /// </summary>
    public static IReadOnlyList<TrailMark> MarksOf(RaidTrail trail, ScoutTrip trip)
    {
        ArgumentNullException.ThrowIfNull(trail);
        ArgumentNullException.ThrowIfNull(trip);
        return trip.Branch && trail.Fork is { } fork ? fork.Marks : trail.Marks;
    }

    /// <summary>Step 3b, wave 3б.14 (A2-07): the scout of <paramref name="trip"/> reads (or circles for) the next mark of his way now (<see cref="TrackFork"/>).</summary>
    internal static void ReadOn(Simulation sim, GameWorld world, RaidTrail trail, ScoutTrip trip)
    {
        if (sim.Content.Campaign.Scouting is not { } rules || sim.Content.Raids.Trail is not { } trails || trip.MarkIndex >= MarksOf(trail, trip).Count - 1)
        {
            world.Scouting.Set(trip with { NextTick = sim.Tick + 1 }); // nothing to read: the next step decides (the camp, the side way's end)
            return;
        }

        Read(sim, world, rules, trails, trail, trip);
    }

    // He reached the mark he walked to: the fog opens around it and he starts reading (at the camp's mark, he stands at the camp next tick).
    private static void Arrive(Simulation sim, GameWorld world, ScoutingDef rules, RaidTrail trail, ScoutTrip trip)
    {
        IReadOnlyList<TrailMark> marks = MarksOf(trail, trip);
        TrailMark mark = marks[trip.MarkIndex];
        Explore(world, trip, mark.Tile, rules.Tracking.FogRadiusTiles);
        long wait = trip.MarkIndex >= marks.Count - 1 ? 1 : ReadHours(rules.Tracking, Roll(sim.Seed, trip.Scout.Index, trip.StartTick, sim.Tick, HoursSalt, Permille)) * TicksPerHour(sim);
        world.Scouting.Set(trip with { Tile = mark.Tile, Path = Passed(trip, mark.Tile), Mode = ScoutMode.Reading, Misses = 0, NextTick = sim.Tick + Math.Max(1, wait) });
    }

    // A reading or a circle: the roll against the next mark's chance now.
    private static void Read(Simulation sim, GameWorld world, ScoutingDef rules, RaidTrailDef trails, RaidTrail trail, ScoutTrip trip)
    {
        TrackingDef reading = rules.Tracking;
        if (trip.Mode == ScoutMode.Circling)
        {
            Explore(world, trip, trip.Tile, CircleRadius(reading, trip.Misses));
        }

        TrailMark next = MarksOf(trail, trip)[trip.MarkIndex + 1];
        bool fromLodge = trip.Lodge != EntityId.None;
        int strength = TrailRules.StrengthAt(trails, trail, next, sim.Tick, sim.Calendar.TicksPerDay);
        int chance = ChanceOf(reading, strength, fromLodge, TerrainOf(sim, next.Tile), WarPathRules.IsOnWornPath(sim, world, trail.Source, next.Tile));
        if (trail.Leg == TrailLeg.Released && !trip.Branch)
        {
            chance = FollowChance(sim.Content.Captives, chance); // wave 3б.6 (A2-21): one walker, followed close behind
        }

        int roll = Roll(sim.Seed, trip.Scout.Index, trip.StartTick, sim.Tick, ReadSalt, Permille);
        (ScoutMode mode, int misses, bool advance) = Next(reading, trip.Mode, trip.Misses, chance, roll);
        if (advance)
        {
            Advance(sim, world, rules, trail, trip);
        }
        else if (mode == ScoutMode.Returning)
        {
            Lose(sim, world, trip, rules);
        }
        else
        {
            world.Scouting.Set(trip with { Mode = mode, Misses = misses, NextTick = sim.Tick + TicksPerHour(sim) });
        }
    }

    // The next mark is read: he walks to it, the fog opens around it, the trail remembers it, and the next reading starts once he is there.
    private static void Advance(Simulation sim, GameWorld world, ScoutingDef rules, RaidTrail trail, ScoutTrip trip)
    {
        int to = trip.MarkIndex + 1;
        IReadOnlyList<TrailMark> marks = MarksOf(trail, trip);
        TrailMark mark = marks[to];
        Explore(world, trip, mark.Tile, rules.Tracking.FogRadiusTiles);
        if (trip.Branch && trail.Fork is { } fork)
        {
            if (to > fork.FurthestRead)
            {
                world.Factions.Trails.Set(trail with { Fork = fork with { FurthestRead = to } }); // wave 3б.14: the side way remembers its own
            }
        }
        else if (to > trail.FurthestRead)
        {
            world.Factions.Trails.Set(trail with { FurthestRead = to });
        }

        long wait = WalkTicks(rules, Distance(trip.Tile, mark.Tile, world.Size), trip.Lodge != EntityId.None);
        if (to < marks.Count - 1)
        {
            wait += ReadHours(rules.Tracking, Roll(sim.Seed, trip.Scout.Index, trip.StartTick, sim.Tick, HoursSalt, Permille)) * TicksPerHour(sim);
        }

        world.Scouting.Set(trip with { MarkIndex = to, Tile = mark.Tile, Path = Passed(trip, mark.Tile), Mode = ScoutMode.Reading, Misses = 0, NextTick = sim.Tick + Math.Max(1, wait) });
    }

    // He stands at the camp: an ambush wounds him, else the camp is found; a camp gone shows nothing. He turns home.
    private static void AtCamp(Simulation sim, GameWorld world, ScoutingDef rules, ScoutTrip trip)
    {
        if (!StrategicSettlements.TryGet(world, trip.Settlement, out SettlementRecord camp) || camp.State == SettlementState.Destroyed
            || SettlementMaterializer.TemplateOf(sim.Content, camp) is null)
        {
            ScoutTrip empty = TurnHome(sim, world, rules, trip, ScoutMode.Returning, null);
            if (StrategicSettlements.TryGet(world, trip.Settlement, out SettlementRecord gone))
            {
                Scouting.TrackEvent(sim, world, gone, Scouting.TrackNothing, empty, empty.HomeTick, -1);
            }

            return;
        }

        int loss = trip.Lodge == EntityId.None ? rules.TrackLaborerLossPermille : rules.LossPermille;
        if ((Intel.PrepOf(world, camp) & IntelFlags.Gathering) != 0)
        {
            loss = Math.Max(loss, rules.GatheringLossPermille);
        }

        if (Roll(sim.Seed, trip.Scout.Index, trip.StartTick, sim.Tick, AmbushSalt, Permille) < loss)
        {
            ScoutTrip hurt = TurnHome(sim, world, rules, trip, ScoutMode.Wounded, null);
            Scouting.TrackEvent(sim, world, camp, Scouting.TrackWounded, hurt, hurt.HomeTick, -1);
            sim.Log.Write(sim.Tick, LogLevel.Info, Scouting.LogCategory, "Scout {scout} is ambushed at camp {camp} and walks home wounded",
                LogField.Of("scout", trip.Scout.ToString()), LogField.Of("camp", camp.Id));
            return;
        }

        bool news = !Scouting.IsFound(world, camp);
        Scouting.ExploreCamp(sim, world, camp);
        ScoutTrip found = TurnHome(sim, world, rules, trip, ScoutMode.FoundReturning, Scouting.Look(sim, camp));
        if (news)
        {
            Scouting.TrackEvent(sim, world, camp, Scouting.TrackFound, found, found.HomeTick, -1);
        }

        SearchRules.OnFound(sim, world, camp.Id, ClueFrom.Scout); // step 3b (A2-03): the scout's word closes the camp's investigations

        sim.Log.Write(sim.Tick, LogLevel.Info, Scouting.LogCategory, "Scout {scout} finds camp {camp} on its trail, {hours} game hours after he left",
            LogField.Of("scout", trip.Scout.ToString()), LogField.Of("camp", camp.Id), LogField.Of("hours", (sim.Tick - trip.StartTick) / TicksPerHour(sim)));
    }

    /// <summary>
    /// Step 3b, wave 3б.6 (A2-21): the chance of reading a mark of a captive's way home, <paramref name="chance"/> with
    /// <see cref="CaptivesBalanceDef.FollowBonusPermille"/> more of it, at most 1000.
    /// </summary>
    public static int FollowChance(CaptivesBalanceDef rules, int chance)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return (int)Math.Clamp((long)Math.Max(0, chance) * (Permille + rules.FollowBonusPermille) / Permille, 0, Permille);
    }

    /// <summary>
    /// Step 3b, wave 3б.6 (A2-05): «Вернуть» — the scout of <paramref name="trip"/>, who still searches, turns home now from where he is (on his way
    /// to the trail, from the share of the walk behind him), with what he read: the event <see cref="Scouting.TrackRecalled"/>, and, once he read a mark,
    /// the sector towards it for the investigation (<see cref="SearchRules.OnTrailLost"/>). The trail keeps the furthest mark read.
    /// </summary>
    internal static void Recall(Simulation sim, GameWorld world, ScoutTrip trip)
    {
        ScoutingDef rules = sim.Content.Campaign.Scouting!;
        ScoutTrip at = trip.Mode == ScoutMode.ToTrail ? trip with { Tile = OnTheWay(sim, world, trip) } : trip;
        ScoutTrip home = TurnHome(sim, world, rules, at, ScoutMode.Returning, null);
        if (StrategicSettlements.TryGet(world, trip.Settlement, out SettlementRecord camp))
        {
            Scouting.TrackEvent(sim, world, camp, Scouting.TrackRecalled, home, home.HomeTick, trip.Tile);
        }

        if (trip.Mode != ScoutMode.ToTrail)
        {
            SearchRules.OnTrailLost(sim, world, trip);
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, Scouting.LogCategory, "Scout {scout} is called back from the trail of camp {camp} at mark {mark}; back at {tick}",
            LogField.Of("scout", trip.Scout.ToString()), LogField.Of("camp", trip.Settlement), LogField.Of("mark", trip.MarkIndex), LogField.Of("tick", home.HomeTick));
    }

    // Where a scout walking to the trail stands now: the share of the walk behind him along the line from where he set out to the mark.
    private static int OnTheWay(Simulation sim, GameWorld world, ScoutTrip trip)
    {
        if (!world.Factions.Trails.TryGet(trip.TrailId, out RaidTrail trail) || trip.MarkIndex > trail.LastMark || trip.NextTick <= trip.StartTick)
        {
            return trip.Tile;
        }

        int size = world.Size;
        int to = trail.Marks[trip.MarkIndex].Tile;
        long done = Math.Clamp(sim.Tick - trip.StartTick, 0, trip.NextTick - trip.StartTick);
        long total = trip.NextTick - trip.StartTick;
        int x = (trip.Tile % size) + (int)(((to % size) - (trip.Tile % size)) * done / total);
        int y = (trip.Tile / size) + (int)(((to / size) - (trip.Tile / size)) * done / total);
        return (y * size) + x;
    }

    // True when the last mark of `trail` lies at the center of its camp.
    private static bool EndsAtCamp(GameWorld world, RaidTrail trail) =>
        trail.Marks.Count > 0 && StrategicSettlements.TryGet(world, trail.Source, out SettlementRecord camp) && trail.Marks[^1].Tile == (camp.Y * world.Size) + camp.X;

    // Wave 3б.6 (A2-21): the captive he followed noticed him and led him to an empty place or an abandoned site: he looks around it (the fog opens, so
    // an abandoned site is crossed out by the search), the letter says he was deceived, and he walks home.
    private static void Deceived(Simulation sim, GameWorld world, ScoutingDef rules, RaidTrail trail, ScoutTrip trip)
    {
        int end = trail.Marks[^1].Tile;
        Explore(world, trip, end, rules.Tracking.FogRadiusTiles);
        ScoutTrip home = TurnHome(sim, world, rules, trip, ScoutMode.Returning, null);
        if (StrategicSettlements.TryGet(world, trip.Settlement, out SettlementRecord camp))
        {
            Scouting.TrackEvent(sim, world, camp, Scouting.TrackDeceived, home, home.HomeTick, end);
        }

        sim.Log.Write(sim.Tick, LogLevel.Info, Scouting.LogCategory, "Scout {scout} followed the captive of camp {camp} to tile {tile}: it led him astray",
            LogField.Of("scout", trip.Scout.ToString()), LogField.Of("camp", trip.Settlement), LogField.Of("tile", end));
    }

    // The track is lost (or its trail is gone): the event names where it went, and he walks home.
    private static void Lose(Simulation sim, GameWorld world, ScoutTrip trip, ScoutingDef? rules)
    {
        ScoutTrip home = rules is null ? trip with { Mode = ScoutMode.Returning, WatchEndTick = sim.Tick, HomeTick = sim.Tick + 1, NextTick = sim.Tick + 1 }
            : TurnHome(sim, world, rules, trip, ScoutMode.Returning, null);
        world.Scouting.Set(home);
        if (StrategicSettlements.TryGet(world, trip.Settlement, out SettlementRecord camp))
        {
            Scouting.TrackEvent(sim, world, camp, Scouting.TrackLostTrail, home, home.HomeTick, trip.Tile);
        }

        SearchRules.OnTrailLost(sim, world, trip); // step 3b (A2-03): where he lost it narrows the search

        sim.Log.Write(sim.Tick, LogLevel.Info, Scouting.LogCategory, "Scout {scout} lost the trail of camp {camp} at mark {mark}; back at {tick}",
            LogField.Of("scout", trip.Scout.ToString()), LogField.Of("camp", trip.Settlement), LogField.Of("mark", trip.MarkIndex), LogField.Of("tick", home.HomeTick));
    }

    // He turns home now in `mode` with `report`: the walk home from where he stands.
    private static ScoutTrip TurnHome(Simulation sim, GameWorld world, ScoutingDef rules, ScoutTrip trip, ScoutMode mode, IntelRecord? report)
    {
        int from = trip.Tile >= 0 ? trip.Tile : trip.FromTile;
        long home = sim.Tick + HomeTicks(rules, Distance(from, Scouting.HomeTile(sim, world, trip), world.Size), trip.Lodge != EntityId.None);
        ScoutTrip turned = trip with { Mode = mode, Report = report, WatchEndTick = sim.Tick, HomeTick = home, NextTick = home, Branch = false };
        world.Scouting.Set(turned);
        return turned;
    }

    /// <summary>A scout wounded on the track is home: his health is <see cref="TrackingDef.WoundHpPermille"/> of his most (at least 1), for the healer.</summary>
    internal static void Wound(Simulation sim, GameWorld world, EntityId scout)
    {
        if (sim.Content.Campaign.Scouting is not { } rules || !world.Combatants.Has(scout))
        {
            return;
        }

        ref Combatant fighter = ref world.Combatants.Get(scout);
        int hp = (int)Math.Max(1, (long)Combatants.MaxHp(sim, scout) * rules.Tracking.WoundHpPermille / Permille);
        fighter = fighter with { Hp = Math.Min(fighter.Hp, hp) };
    }

    // The tiles passed with `tile` added (the newest MostPathTiles kept; the same tile twice in a row once).
    private static IReadOnlyList<int> Passed(ScoutTrip trip, int tile)
    {
        IReadOnlyList<int> path = trip.PathTiles;
        if (path.Count > 0 && path[^1] == tile)
        {
            return path;
        }

        var passed = new List<int>(Math.Min(ScoutTrip.MostPathTiles, path.Count + 1));
        passed.AddRange(path.Skip(Math.Max(0, path.Count + 1 - ScoutTrip.MostPathTiles)));
        passed.Add(tile);
        return passed;
    }

    /// <summary>Step 3b, wave 3б.14: the fog opens <paramref name="radius"/> around <paramref name="tile"/>, short of the center of the trip's camp.</summary>
    internal static void ExploreAround(GameWorld world, ScoutTrip trip, int tile, int radius) => Explore(world, trip, tile, radius);

    // The fog opens `radius` around `tile`, short of the center of the trip's camp: the camp is found only when he stands at it (AtCamp).
    private static void Explore(GameWorld world, ScoutTrip trip, int tile, int radius)
    {
        if (StrategicSettlements.TryGet(world, trip.Settlement, out SettlementRecord camp))
        {
            radius = Math.Min(radius, Distance(tile, (camp.Y * world.Size) + camp.X, world.Size) - 1);
        }

        world.Fog.Explore(tile % world.Size, tile / world.Size, radius);
    }

    private static long Pace(ScoutingDef rules, long ticks, bool fromLodge) =>
        Math.Max(1, fromLodge ? ticks : ticks * rules.TrackLaborerPacePermille / Permille);

    private static long TicksPerHour(Simulation sim) => Math.Max(1, sim.Calendar.TicksPerDay / Calendar.HoursPerDay);

    private static int Distance(int a, int b, int size) => Math.Max(Math.Abs((a % size) - (b % size)), Math.Abs((a / size) - (b / size)));
}
