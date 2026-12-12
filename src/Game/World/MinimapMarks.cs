using Core.Buildings;
using Core.Combat;
using Core.Entities;
using Core.Factions;
using Core.Fog;
using Core.Jobs;
using Core.Raids;
using Core.Siege;
using Core.Sim;

namespace Game.World;

/// <summary>What a mark of the minimap stands for (third night list, Q19, UX-27).</summary>
public enum MinimapMarkKind
{
    /// <summary>A fighter of the player: a member of a squad, an engine, a guard on command.</summary>
    Own,

    /// <summary>The hero.</summary>
    Hero,

    /// <summary>A fighter of a faction at war with the player, on a tile the player sees now.</summary>
    Enemy,

    /// <summary>A building of the player that stands still for a reason the town can mend (the badge of UX-07).</summary>
    Problem,

    /// <summary>A building of the player broken to the ground (a gate, a wall, a tower).</summary>
    Breach,

    /// <summary>Step 3b (A2-06): a scout of the player on the raid's track, where he stands now (<see cref="ScoutTrip.Tile"/>).</summary>
    Scout,
}

/// <summary>A mark of the minimap: its tile index (<c>y × size + x</c>) and what it stands for.</summary>
public readonly record struct MinimapMark(int Tile, MinimapMarkKind Kind);

/// <summary>
/// Step 3b, wave 3б.10 (A2-17): a raid stand the player has explored for the map: its settlement number, its tile, the camp that pitched it (the
/// arms on its mark are that camp's) and whether it is ashes (left or taken).
/// </summary>
public readonly record struct MinimapStand(int Settlement, int Tile, int Camp, bool Ashes);

/// <summary>
/// Step 3b (A2-06): a scout on the raid's track for the map: where he stands, what he does (<see cref="ScoutMode"/>), and the tiles he walked
/// (the dashed line), and who he is (wave 3б.6: a click on his token opens his card with «Вернуть»).
/// </summary>
public readonly record struct MinimapScout(int Tile, ScoutMode Mode, IReadOnlyList<int> Path, EntityId Scout);

/// <summary>
/// Step 3b (A2-03): a place of an open investigation the fog still hides, for the map's «?»: its tile, the investigation's number, and the kind
/// of the clue that crossed it out (null while it is still left).
/// </summary>
public readonly record struct MinimapSearchMark(int Tile, int Investigation, ClueKind? Excluded)
{
    /// <summary>True while the place is still left.</summary>
    public bool Alive => Excluded is null;
}

/// <summary>
/// The minimap as a desk (Q19, UX-27): the marks of the player's fighters, of the enemies it sees, and of the problems of its
/// town, read from Core at the tick. Enemies stand only on tiles the player sees now (the fog keeps what it hides); peaceful
/// strangers are no enemies (<see cref="FactionRules.IsHostile"/>). A problem is a building whose badge is up
/// (<see cref="BuildingBadges.StateOf"/>) or a fortification broken to the ground. Godot-free, so it is tested.
/// </summary>
public static class MinimapMarks
{
    /// <summary>
    /// Step 4 wave 4.1 (P-324): where a place's name of <paramref name="width"/> × <paramref name="height"/> pixels goes on the big map so it
    /// covers no name already placed and no other place's mark (a camp's or a stand's tent with its shield) in <paramref name="blocking"/>:
    /// above the mark at (<paramref name="atX"/>, <paramref name="atY"/>), else below it (past its <paramref name="radius"/>). Returns the
    /// plate's box (x, y, width, height; 2 px round the text) and the text's baseline origin, or null when both sides are taken (the name is
    /// skipped). Touching edges do not overlap.
    /// </summary>
    public static ((float X, float Y, float W, float H) Box, float TextX, float TextY)? NamePlace(float atX, float atY, float radius, float width,
        float height, IReadOnlyList<(float X, float Y, float W, float H)> blocking)
    {
        ArgumentNullException.ThrowIfNull(blocking);
        foreach (float baseline in new[] { -9f, radius + height })
        {
            (float tx, float ty) = (atX - (width / 2), atY + baseline);
            (float x, float y, float w, float h) = (tx - 2, ty - height + 2, width + 4, height + 4);
            bool free = true;
            foreach ((float ox, float oy, float ow, float oh) in blocking)
            {
                free &= !(x < ox + ow && ox < x + w && y < oy + oh && oy < y + h);
            }

            if (free)
            {
                return ((x, y, w, h), tx, ty);
            }
        }

        return null;
    }

    /// <summary>Puts the marks of <paramref name="sim"/> into <paramref name="into"/> (cleared first); returns their number.</summary>
    public static int Collect(Simulation sim, List<MinimapMark> into)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        if (sim.World is not { } world)
        {
            return 0;
        }

        int size = world.Size;
        var squadded = new HashSet<EntityId>();
        foreach (SquadRecord squad in Squads.All(sim))
        {
            if (squad.Faction == FactionIds.Player)
            {
                squadded.UnionWith(squad.Members);
            }
        }

        var hostile = new Dictionary<byte, bool>();

        // Step 4 wave 4.9: whoever is away on a travel or a campaign's trip stands on the map as the army's banner, not at the place left.
        HashSet<EntityId> away = Core.Travel.MapArmies.OffMapMembers(sim);
        ReadOnlySpan<EntityId> entities = world.Combatants.Entities;
        Span<Combatant> combatants = world.Combatants.Values;
        for (int i = 0; i < entities.Length; i++)
        {
            EntityId entity = entities[i];
            Combatant combatant = combatants[i];
            if (combatant.Hp <= 0 || away.Contains(entity) || !sim.Positions.TryGet(entity, out Position p) || p.TileX < 0 || p.TileY < 0 || p.TileX >= size || p.TileY >= size)
            {
                continue;
            }

            int tile = (p.TileY * size) + p.TileX;
            if (combatant.Faction == FactionIds.Player)
            {
                if (world.Heroes.Has(entity))
                {
                    into.Add(new MinimapMark(tile, MinimapMarkKind.Hero));
                }
                else if (squadded.Contains(entity) || !world.Residents.Has(entity))
                {
                    into.Add(new MinimapMark(tile, MinimapMarkKind.Own));
                }

                continue;
            }

            if (world.Fog.GetState(p.TileX, p.TileY) != FogState.Visible)
            {
                continue;
            }

            if (!hostile.TryGetValue(combatant.Faction, out bool war))
            {
                war = FactionRules.IsHostile(sim, FactionIds.Player, combatant.Faction);
                hostile[combatant.Faction] = war;
            }

            if (war)
            {
                into.Add(new MinimapMark(tile, MinimapMarkKind.Enemy));
            }
        }

        ReadOnlySpan<EntityId> buildings = world.Buildings.Entities;
        Span<Building> values = world.Buildings.Values;
        for (int i = 0; i < buildings.Length; i++)
        {
            Building b = values[i];
            if (b.Settlement != Building.PlayerSettlement || b.X < 0 || b.Y < 0 || b.X >= size || b.Y >= size)
            {
                continue;
            }

            int tile = (b.Y * size) + b.X;
            if (b.State == BuildingState.Active && world.Durabilities.TryGet(buildings[i], out Durability durability) && durability.Hp <= 0)
            {
                into.Add(new MinimapMark(tile, MinimapMarkKind.Breach));
            }
            else if (BuildingBadges.StateOf(BuildingStatuses.Of(sim, buildings[i])) is not null)
            {
                into.Add(new MinimapMark(tile, MinimapMarkKind.Problem));
            }
        }

        foreach (MinimapScout scout in Scouts(sim))
        {
            into.Add(new MinimapMark(scout.Tile, MinimapMarkKind.Scout));
        }

        return into.Count;
    }

    /// <summary>Step 3b (A2-06): the scouts on the raid's track now, in the order they left (a travelling scout has no position of his own).</summary>
    public static IReadOnlyList<MinimapScout> Scouts(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return [];
        }

        int tiles = world.Size * world.Size;
        var scouts = new List<MinimapScout>();
        foreach (ScoutTrip trip in world.Scouting.Trips)
        {
            if (trip.OnTrack && trip.Tile >= 0 && trip.Tile < tiles)
            {
                scouts.Add(new MinimapScout(trip.Tile, trip.Mode, trip.PathTiles, trip.Scout));
            }
        }

        return scouts;
    }

    /// <summary>
    /// Step 3b (A2-01): the marks of the last raid's trail the player has explored, from the town's end, with their strength now
    /// (<see cref="TrailRules.StrengthAt"/>: the map draws a cooler mark fainter); the fog keeps the rest. Wave 3б.6 (A2-21): the trail of a
    /// captive set free shows too while a scout follows it.
    /// </summary>
    public static IReadOnlyList<(int Tile, int Strength)> TrailMarksSeen(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || sim.Content.Raids.Trail is not { } rules)
        {
            return [];
        }

        var trails = new List<RaidTrail>();
        if (TrailRules.OfLastRaid(world) is { } last)
        {
            trails.Add(last);
        }

        foreach (ScoutTrip trip in world.Scouting.Trips)
        {
            if (trip.OnTrack && world.Factions.Trails.TryGet(trip.TrailId, out RaidTrail followed) && followed.Leg == TrailLeg.Released
                && !trails.Exists(t => t.Id == followed.Id))
            {
                trails.Add(followed);
            }
        }

        var seen = new List<(int, int)>();
        foreach (RaidTrail trail in trails)
        {
            // Step 3b, wave 3б.14 (A2-07): the side way of a fork shows too, where explored.
            foreach (TrailMark mark in trail.Fork is { } fork ? trail.Marks.Concat(fork.Marks.Skip(1)) : trail.Marks)
            {
                if (world.Fog.IsExplored(mark.Tile % world.Size, mark.Tile / world.Size))
                {
                    seen.Add((mark.Tile, TrailRules.StrengthAt(rules, trail, mark, sim.Tick, sim.Calendar.TicksPerDay)));
                }
            }
        }

        return seen;
    }

    /// <summary>
    /// Step 3b wave 3б.3 (WLD-11): the worn war paths of the camps (<see cref="WarPathRules.IsWorn"/>: at least <c>wornAt</c> wear, which
    /// takes a second raid of the camp) as runs of explored tiles, each run in order from the camp's end; the fog keeps what the player has not seen.
    /// A node whose tile is unexplored ends the run, so a path seen only near the town shows only there.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<int>> WornWarPaths(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || sim.Content.Raids.WarPaths is not { } rules)
        {
            return [];
        }

        var runs = new List<IReadOnlyList<int>>();
        foreach (WarPath path in world.Factions.WarPaths.All)
        {
            if (!WarPathRules.IsWorn(rules, path))
            {
                continue;
            }

            var run = new List<int>();
            foreach (int node in path.Nodes)
            {
                if (world.Fog.IsExplored(node % world.Size, node / world.Size))
                {
                    run.Add(node);
                    continue;
                }

                if (run.Count > 1)
                {
                    runs.Add(run);
                }

                run = [];
            }

            if (run.Count > 1)
            {
                runs.Add(run);
            }
        }

        return runs;
    }

    /// <summary>
    /// Step 3b (WLD-05): the camps of the evil factions whose center the player has explored — the settlement records of the faction table
    /// (<see cref="StrategicSettlements"/>), not the generator's sites, so an empty site is never marked as a camp.
    /// </summary>
    public static IReadOnlyList<int> CampsSeen(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return [];
        }

        var camps = new List<int>();
        foreach (SettlementRecord camp in StrategicSettlements.All(world))
        {
            // Step 3b, wave 3б.10 (A2-17): a raid's stand has a mark of its own (StandsSeen), never a camp's.
            if (!camp.IsStand && FactionIds.IsEvil(sim.Content, camp.Faction) && world.Fog.IsExplored(camp.X, camp.Y))
            {
                camps.Add((camp.Y * world.Size) + camp.X);
            }
        }

        return camps;
    }

    /// <summary>
    /// Step 3b, wave 3б.10 (A2-17): the raid stands of the evil factions whose place the player has explored, standing or left, in number order: the
    /// tile, the camp whose arms the stand bears, and whether it is ashes now (left by its clan, or plundered or burnt by the player).
    /// </summary>
    public static IReadOnlyList<MinimapStand> StandsSeen(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return [];
        }

        var stands = new List<MinimapStand>();
        foreach (SettlementRecord s in StrategicSettlements.All(world))
        {
            if (s.IsStand && FactionIds.IsEvil(sim.Content, s.Faction) && world.Fog.IsExplored(s.X, s.Y))
            {
                stands.Add(new MinimapStand(s.Id, (s.Y * world.Size) + s.X, s.Owner, s.State == SettlementState.Destroyed));
            }
        }

        return stands;
    }

    /// <summary>Step 3b, wave 3б.10: translation key of a standing stand's name on the big map («Стоянка клана»).</summary>
    public const string StandKey = "ui.map.site.stand";

    /// <summary>Step 3b, wave 3б.10: translation key of a left or burnt stand's name on the big map («Пепелище стоянки»).</summary>
    public const string StandAshesKey = "ui.map.site.stand_ashes";

    /// <summary>Step 3b (WLD-05): the explored settlement sites of the evil races where no camp stands (<see cref="SearchRules.AbandonedSites"/>).</summary>
    public static IReadOnlyList<int> AbandonedSeen(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return [];
        }

        var abandoned = new List<int>();
        foreach (int index in SearchRules.AbandonedSites(world))
        {
            Core.WorldGen.SettlementSite site = world.Map.SettlementSites[index];
            if (world.Fog.IsExplored(site.X, site.Y))
            {
                abandoned.Add((site.Y * world.Size) + site.X);
            }
        }

        return abandoned;
    }

    /// <summary>
    /// Step 3b (A2-03): the places of the open investigations the fog still hides (an explored place shows what stands there instead), in the order
    /// of the investigations and their places; a tile two investigations share once, left when either still has it.
    /// </summary>
    public static IReadOnlyList<MinimapSearchMark> SearchMarks(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return [];
        }

        var marks = new List<MinimapSearchMark>();
        foreach (Investigation investigation in world.Investigations.All)
        {
            if (!investigation.IsOpen)
            {
                continue;
            }

            for (int i = 0; i < investigation.Candidates.Count; i++)
            {
                if (!SearchRules.TryTileOf(world, investigation.Candidates[i], out (int X, int Y) at) || world.Fog.IsExplored(at.X, at.Y))
                {
                    continue;
                }

                int tile = (at.Y * world.Size) + at.X;
                var mark = new MinimapSearchMark(tile, investigation.Id, investigation.IsAlive(i) ? null : investigation.ExcludedBy(i)?.Kind);
                int known = marks.FindIndex(m => m.Tile == tile);
                if (known < 0)
                {
                    marks.Add(mark);
                }
                else if (mark.Alive && !marks[known].Alive)
                {
                    marks[known] = mark;
                }
            }
        }

        return marks;
    }

    /// <summary>Step 3b (WLD-05): translation key of an abandoned camp's name on the big map.</summary>
    public const string AbandonedKey = "ui.map.site.abandoned";

    /// <summary>Step 3b (A2-03): translation key of the name of a place of the search («Может быть, лагерь налётчиков»).</summary>
    public const string SearchKey = "ui.map.search.candidate";

    /// <summary>Step 3b (A2-03): translation key of what is known of a place of the search still left.</summary>
    public const string SearchAliveKey = "ui.map.search.alive";

    /// <summary>Step 3b (A2-03): the translation key of why a place was crossed out by a clue of <paramref name="kind"/> («исключено: …»).</summary>
    public static string ExcludedKey(ClueKind kind) => "ui.map.search.excluded." + InvestigationNames.Kinds[(int)kind];

    /// <summary>
    /// The tile a minimap point stands on: the flat tile under world pixel (<paramref name="px"/>, <paramref name="py"/>),
    /// or null off the map (a right click outside the diamond orders nothing).
    /// </summary>
    public static (int X, int Y)? TileAt(int px, int py, int size)
    {
        (int x, int y) = Core.Geometry.IsoProjection.TileAtPixel(px, py);
        return x >= 0 && y >= 0 && x < size && y < size ? (x, y) : null;
    }
}
