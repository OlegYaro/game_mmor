using System.Globalization;
using Core.Buildings;
using Core.Factions;
using Core.Raids;
using Core.Sim;
using Core.WorldGen;
using Game.Cinema;
using Game.World;

namespace Game.Ui;

/// <summary>What a clue card of the board draws as its mark (step 3b wave 3б.5, A2-04).</summary>
public enum SearchGlyph
{
    /// <summary>An arrow along the clue's direction (the side, the trail, the lost trail).</summary>
    Compass = 0,

    /// <summary>A ruler: how far.</summary>
    Distance = 1,

    /// <summary>A leaf: the ground.</summary>
    Biome = 2,

    /// <summary>A shield: the clan's brand, the camp found.</summary>
    Brand = 3,

    /// <summary>A ring: nothing stands at the places the fog opened.</summary>
    Empty = 4,

    /// <summary>A flag: another clan's camp stands there.</summary>
    Other = 5,
}

/// <summary>One clue of the board, in words.</summary>
/// <param name="Kind">What the clue says.</param>
/// <param name="Glyph">The mark of its card.</param>
/// <param name="ArrowX">The east-west part of the direction of a <see cref="SearchGlyph.Compass"/> clue (tile steps from the town's center; 0 for the others).</param>
/// <param name="ArrowY">The north-south part of that direction (down is positive, as on the map).</param>
/// <param name="Text">«Дозорный, день 3: набег пришёл с севера.»: who brought it, the day, what it says.</param>
/// <param name="Crossed">The places it crossed out in words («Вычеркнуто мест: 3 (север ×2, юг)»), or empty when it crossed none.</param>
/// <param name="Places">The tiles it speaks of (the places it crossed out, else the ones still left): what «Показать» takes the camera to.</param>
public sealed record SearchClueView(ClueKind Kind, SearchGlyph Glyph, int ArrowX, int ArrowY, string Text, string Crossed, IReadOnlyList<(int X, int Y)> Places);

/// <summary>The board of the clues in words (<see cref="SearchText.Of"/>): what the player knows of the camp of a raid, and what he can do.</summary>
/// <param name="Id">The investigation's number.</param>
/// <param name="Open">True while it gathers clues.</param>
/// <param name="Level">What the player knows now, 0 to 4 (<see cref="Investigation"/>).</param>
/// <param name="Title">«Кто напал на нас 12-го дня?», or the clan and its chief once the camp is found.</param>
/// <param name="LevelName">The name of <paramref name="Level"/>.</param>
/// <param name="Left">The places still left.</param>
/// <param name="Total">The places the investigation started with.</param>
/// <param name="LeftText">«Осталось мест: 3 из 12», or empty once the camp is found.</param>
/// <param name="Next">What the next level gives («Найдём — сможем выступить»).</param>
/// <param name="Clues">The clues, in the order they came.</param>
/// <param name="Places">The places «Показать на карте» takes the camera to: the ones still left, the camp once it is found.</param>
/// <param name="TrackShown">True when «Послать по следу» is offered: the investigation is open and it is the last raid's.</param>
/// <param name="TrackRefusal">Why «Послать по следу» cannot go now (in words), or null when it can.</param>
/// <param name="AskCaptive">
/// Step 3b, wave 3б.6 (A2-20): the captive of this raid «Допросить пленного» opens in the embassies (one not asked yet first), or −1 when the
/// open investigation holds none.
/// </param>
/// <param name="AskFaction">The faction of <paramref name="AskCaptive"/>.</param>
/// <param name="AskRefusal">Why it cannot be asked (asked already, its answer to come), or null when it can.</param>
public sealed record SearchBoardView(int Id, bool Open, int Level, int Left, int Total, string Title, string LevelName, string LeftText, string Next,
    IReadOnlyList<SearchClueView> Clues, IReadOnlyList<(int X, int Y)> Places, bool TrackShown, string? TrackRefusal, int AskCaptive = -1, int AskFaction = -1,
    string? AskRefusal = null);

/// <summary>
/// The words of the board of the clues (concept rework step 3b wave 3б.5, A2-04), Godot-free so the tests read what the card says: which
/// investigation it shows, the title with the day of the raid or the clan once the camp is found, the level and what the next one gives, every
/// clue with who brought it, the day and the places it crossed out, and what the buttons do. It decides nothing: the investigation is Core's
/// (<see cref="SearchRules"/>), the track Core's command (<see cref="TrackRaidCommand"/>).
/// </summary>
public static class SearchText
{
    /// <summary>Levels of the board (<see cref="Investigation.Nothing"/> to <see cref="Investigation.Scouted"/>).</summary>
    public const int Levels = Investigation.Scouted;

    /// <summary>The key of the name of level <paramref name="level"/> (<c>ui.search.level.*</c>).</summary>
    public static string LevelKey(int level) => "ui.search.level." + Math.Clamp(level, Investigation.Nothing, Investigation.Scouted).ToString(CultureInfo.InvariantCulture);

    /// <summary>The key of what the level after <paramref name="level"/> gives (<c>ui.search.next.*</c>).</summary>
    public static string NextKey(int level) => "ui.search.next." + Math.Clamp(level, Investigation.Nothing, Investigation.Scouted).ToString(CultureInfo.InvariantCulture);

    /// <summary>The key of who brought a clue (<c>ui.search.from.*</c>).</summary>
    public static string FromKey(ClueFrom from) => "ui.search.from." + InvestigationNames.Sources[(int)from];

    /// <summary>The key of the words of a clue of <paramref name="kind"/> (<c>ui.search.clue.*</c>).</summary>
    public static string ClueKey(ClueKind kind) => "ui.search.clue." + InvestigationNames.Kinds[(int)kind];

    /// <summary>The key of the name of a ground (<c>ui.search.biome.*</c>).</summary>
    public static string BiomeKey(Biome biome) => "ui.search.biome." + biome.ToString().ToLowerInvariant();

    /// <summary>The investigation the board shows: the newest open one, else the newest kept (a found camp keeps its board); null when none was opened.</summary>
    public static Investigation? Pick(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return null;
        }

        IReadOnlyList<Investigation> all = world.Investigations.All;
        for (int i = all.Count - 1; i >= 0; i--)
        {
            if (all[i].IsOpen)
            {
                return all[i];
            }
        }

        return all.Count > 0 ? all[^1] : null;
    }

    /// <summary>True while an investigation is open: the board offers itself on the world map then.</summary>
    public static bool HasOpen(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Investigations.All.Any(i => i.IsOpen);
    }

    /// <summary>True when the board has an investigation to show (a letter's «Розыск» is offered then).</summary>
    public static bool HasAny(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return Pick(sim) is not null;
    }

    /// <summary>The level of <paramref name="investigation"/> now: counted again, so a camp found after it closed, or scouted, shows.</summary>
    public static int LevelNow(Simulation sim, Investigation investigation)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(investigation);
        return sim.World is { } world && sim.Content.Campaign.Scouting?.Search is { } rules
            ? Math.Max(investigation.Level, SearchRules.LevelOf(world, investigation, rules))
            : investigation.Level;
    }

    /// <summary>
    /// The board of investigation <paramref name="id"/> (0: the one <see cref="Pick"/> names) in the words of <paramref name="tr"/>, or null
    /// when there is none.
    /// </summary>
    public static SearchBoardView? Of(Simulation sim, int id, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(tr);
        if (sim.World is not { } world || sim.Content.Campaign.Scouting?.Search is not { } rules)
        {
            return null;
        }

        Investigation? picked = id == 0 ? Pick(sim) : world.Investigations.TryGet(id, out Investigation found) ? found : null;
        if (picked is not { } investigation)
        {
            return null;
        }

        int level = LevelNow(sim, investigation);
        (int cx, int cy) = CenterOf(sim, world);
        var clues = new List<SearchClueView>();
        foreach (Clue clue in investigation.Clues)
        {
            clues.Add(ClueView(sim, world, investigation, clue, cx, cy, tr));
        }

        bool found3 = level >= Investigation.Found;
        List<(int X, int Y)> places = [];
        if (found3 && StrategicSettlements.TryGet(world, investigation.Source, out SettlementRecord camp))
        {
            places.Add((camp.X, camp.Y));
        }
        else
        {
            for (int i = 0; i < investigation.Candidates.Count; i++)
            {
                if (investigation.IsAlive(i) && SearchRules.TryTileOf(world, investigation.Candidates[i], out (int X, int Y) at))
                {
                    places.Add(at);
                }
            }
        }

        bool track = investigation.IsOpen && !found3 && Scouting.TrackSource(sim) == investigation.Source;
        string next = level >= Investigation.Scouted ? tr(NextKey(level))
            : Format(tr(NextKey(level)), rules.AreaMax);
        int ask = investigation.IsOpen && !found3 ? CaptiveOf(world, investigation) : -1;
        return new SearchBoardView(investigation.Id, investigation.IsOpen, level, investigation.AliveCount, investigation.Candidates.Count,
            TitleOf(sim, investigation, level, tr), tr(LevelKey(level)),
            found3 ? string.Empty : Format(tr("ui.search.left"), investigation.AliveCount, investigation.Candidates.Count), next, clues, places, track,
            track ? TrackText.Refusal(sim, tr) : null, ask, investigation.Faction,
            ask < 0 || FactionsText.CanBeAsked(sim, ask) ? null : FactionsText.AskTip(sim, ask, tr));
    }

    /// <summary>
    /// Step 3b, wave 3б.6 (A2-20): the captive of the raid of <paramref name="investigation"/> held now — the first not asked yet, else the first —
    /// or −1 when none is held.
    /// </summary>
    public static int CaptiveOf(GameWorld world, Investigation investigation)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(investigation);
        int first = -1;
        foreach (CaptiveRecord c in world.Factions.Captives)
        {
            if (c.Source != investigation.Source)
            {
                continue;
            }

            if (c.Way == InterrogationWay.None)
            {
                return c.Id;
            }

            first = first < 0 ? c.Id : first;
        }

        return first;
    }

    /// <summary>
    /// «Кто напал на нас 12-го дня?»; once the camp is found «Налёт 12-го дня: клан «Чёрный Брод», вождь Гхаш Одноухий» (the faction's name when its
    /// camp has no clan).
    /// </summary>
    public static string TitleOf(Simulation sim, Investigation investigation, int level, Func<string, string> tr)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(investigation);
        ArgumentNullException.ThrowIfNull(tr);
        string day = DayOf(sim, investigation.OpenedTick).ToString(CultureInfo.InvariantCulture);
        if (level < Investigation.Found)
        {
            return Format(tr("ui.search.title"), day);
        }

        return CampNames.Of(sim, investigation.Source) is { } name
            ? Format(tr("ui.search.title.found"), day, tr(MomentText.ClanKey(name.Clan)), tr(MomentText.ChiefKey(name.Chief)))
            : Format(tr("ui.search.title.found_plain"), day, tr(MomentText.FactionKey(FactionIds.NameOf(sim.Content, investigation.Faction))));
    }

    /// <summary>
    /// The direction on the isometric screen (a unit vector, y down) of the tile step (<paramref name="x"/>, <paramref name="y"/>): the way an arrow of
    /// a clue's card points so it agrees with the map; straight up for no step.
    /// </summary>
    public static (float X, float Y) ScreenStep(int x, int y)
    {
        float sx = x - y;
        float sy = (x + y) * 0.5f;
        float length = MathF.Sqrt((sx * sx) + (sy * sy));
        return length < 0.0001f ? (0f, -1f) : (sx / length, sy / length);
    }

    /// <summary>The game day (from 1) of <paramref name="tick"/>.</summary>
    public static long DayOf(Simulation sim, long tick)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return (tick / Math.Max(1, sim.Calendar.TicksPerDay)) + 1;
    }

    private static SearchClueView ClueView(Simulation sim, GameWorld world, Investigation investigation, Clue clue, int cx, int cy, Func<string, string> tr)
    {
        (SearchGlyph glyph, string body) = Describe(sim, clue, tr);
        string text = Format(tr("ui.search.clue.line"), tr(FromKey(clue.From)), DayOf(sim, clue.Tick), body);
        bool compass = glyph == SearchGlyph.Compass;
        var crossed = new List<(int X, int Y)>();
        var left = new List<(int X, int Y)>();
        var sides = new SortedDictionary<int, int>();
        for (int i = 0; i < investigation.Candidates.Count; i++)
        {
            if (!SearchRules.TryTileOf(world, investigation.Candidates[i], out (int X, int Y) at))
            {
                continue;
            }

            if ((clue.Excluded & (1UL << i)) != 0)
            {
                crossed.Add(at);
                int side = (int)RaidParty.DirectionOf(at.X - cx, at.Y - cy);
                sides[side] = sides.GetValueOrDefault(side) + 1;
            }
            else if (investigation.IsAlive(i))
            {
                left.Add(at);
            }
        }

        string summary = crossed.Count == 0 ? string.Empty
            : Format(tr("ui.search.crossed"), crossed.Count, string.Join(", ", sides.Select(s => s.Value > 1
                ? Format(tr("ui.search.side_times"), tr(RaidTrailRules.SideKey((CompassDirection)s.Key)), s.Value)
                : tr(RaidTrailRules.SideKey((CompassDirection)s.Key)))));
        return new SearchClueView(clue.Kind, glyph, compass ? clue.A : 0, compass ? clue.B : 0, text, summary, crossed.Count > 0 ? crossed : left);
    }

    // The mark and the words of what a clue says (without who and when).
    private static (SearchGlyph Glyph, string Body) Describe(Simulation sim, Clue clue, Func<string, string> tr)
    {
        switch (clue.Kind)
        {
            case ClueKind.Direction:
                return (SearchGlyph.Compass, Format(tr(ClueKey(clue.Kind)), tr(MomentText.FromKey(RaidParty.DirectionOf(clue.A, clue.B)))));
            case ClueKind.TrailDirection or ClueKind.LostSector or ClueKind.Bearing:
                // Wave 3б.15 (A2-39): a bearing's arrow is the way from the tower or the chief to the smoke.
                return (SearchGlyph.Compass, Format(tr(ClueKey(clue.Kind)), tr(RaidTrailRules.SideKey(RaidParty.DirectionOf(clue.A, clue.B)))));
            case ClueKind.Distance:
                // Step 3b, wave 3б.6 (A2-20): the captive's «so many hours away» with its band; a cunning clan's word is not taken as checked.
                string words = clue.B > 0 ? Format(tr("ui.search.clue.distance_band"), clue.A, FactionsText.PercentOf(clue.B)) : Format(tr(ClueKey(clue.Kind)), clue.A);
                return (SearchGlyph.Distance, Unverified(clue, words, tr));
            case ClueKind.Biome:
                // Wave 3б.6: a captive names the land around its camp; the trophies' mud is the other source of the same clue.
                string land = tr(BiomeKey(Enum.IsDefined((Biome)clue.A) ? (Biome)clue.A : Biome.None));
                return (SearchGlyph.Biome, Unverified(clue, Format(tr(clue.From == ClueFrom.Captive ? "ui.search.clue.biome_captive" : ClueKey(clue.Kind)), land), tr));
            case ClueKind.Brand:
                CampName? name = CampNames.Of(sim, clue.A);
                string clan = name is { } n ? tr(MomentText.ClanKey(n.Clan)) : string.Empty;
                bool sealedClue = clue.C == 1 && clue.From != ClueFrom.Captive;
                string key = clue.From == ClueFrom.Captive ? clan.Length > 0 ? "ui.search.clue.brand_captive" : "ui.search.clue.brand_captive_plain"
                    : sealedClue ? clan.Length > 0 ? "ui.search.clue.found" : "ui.search.clue.found_plain"
                    : clan.Length > 0 ? ClueKey(clue.Kind) : "ui.search.clue.brand_plain";
                return (SearchGlyph.Brand, Format(tr(key), clan));
            case ClueKind.SiteEmpty:
                return (SearchGlyph.Empty, Format(tr(ClueKey(clue.Kind)), clue.A));
            default:
                return (SearchGlyph.Other, Format(tr(ClueKey(clue.Kind)), clue.A));
        }
    }

    // The words of a clue with «the captive's words, not checked» after them when it is one (SearchRules.IsUnverified).
    private static string Unverified(Clue clue, string body, Func<string, string> tr) =>
        SearchRules.IsUnverified(clue) ? body + " " + tr("ui.search.clue.unverified") : body;

    // The town's center, as Core's search takes it (the start without a town).
    private static (int X, int Y) CenterOf(Simulation sim, GameWorld world) =>
        Construction.GetTerritory(sim) is { } territory ? (territory.CenterX, territory.CenterY) : (world.Map.Start.X, world.Map.Start.Y);

    private static string Format(string pattern, params object[] args) => string.Format(CultureInfo.InvariantCulture, pattern, args);
}
