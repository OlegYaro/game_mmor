using System.Text.Json;
using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Factions;
using Core.Jobs;
using Core.Residents;
using Core.Sim;

namespace Game.Goals;

/// <summary>One condition of a goal as it stands now.</summary>
/// <param name="Condition">The condition.</param>
/// <param name="Current">What the settlement has (residents, buildings, days of food, permille of the storage…).</param>
/// <param name="Target">What the condition needs.</param>
/// <param name="Met">True when it holds.</param>
public readonly record struct ConditionState(GoalCondition Condition, long Current, long Target, bool Met);

/// <summary>A goal on the panel with every condition as it stands now.</summary>
/// <param name="Def">The goal.</param>
/// <param name="Conditions">Its conditions, in data order.</param>
public sealed record GoalState(GoalDef Def, IReadOnlyList<ConditionState> Conditions)
{
    /// <summary>True when every condition holds.</summary>
    public bool Met => Conditions.All(c => c.Met);
}

/// <summary>A goal that was on the panel and got done (the panel ticks it off, the bell rings).</summary>
/// <param name="Id">The goal.</param>
/// <param name="Horizon">Its line.</param>
/// <param name="PartyDone">True when it was the last milestone of the goal of the game (the party is won).</param>
public readonly record struct GoalCompletion(string Id, GoalHorizon Horizon, bool PartyDone);

/// <summary>
/// The goals panel's logic (wave 1a, docs/audit/03_plan.md §2.A, ONB-001, MOT-001, MOT-005): three lines — the next step of the
/// first minutes (then what the settlement lacks right now), the economy's way to the next era (wave 1b of the concept rework, A1-32:
/// workshops, bread, iron, homes; the war comes as plans shown only when the army is ready), and the goal of the game with its
/// milestone. A step done stays done for the game; a later step done first marks the earlier ones done (the player found his own
/// way, nothing nags him; on the middle line only a later era reached does, wave 1b); a reactive warning comes back whenever its
/// condition fails again. Everything is read from the
/// simulation (Core) and nothing is changed: the panel only shows it. The goal of the game is the party's goal of Core (wave 5b,
/// <c>PartyRules</c>, ADR 0027: chosen at the start, its milestones and the victory are game state, saved with it); the done steps of
/// the two other lines are written to a small file next to the saves (<see cref="ToJson"/>, <see cref="Load"/>; cut to the loaded tick
/// like the chronicle). Godot-free: the tests and the bot "novice who follows the hints" run it on real simulations.
/// </summary>
public sealed class GoalBoard
{
    private static readonly JsonSerializerOptions _json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly Dictionary<string, long> _done = new(StringComparer.Ordinal);
    private readonly GoalState?[] _lines = new GoalState?[3];
    private readonly string?[] _shown = new string?[3];
    private readonly List<GoalCompletion> _completed = [];
    private Simulation? _seen;
    private bool _primed;
    private int _partySeen = -1;

    /// <summary>Creates the board for the goals of <paramref name="data"/>.</summary>
    public GoalBoard(GoalsFile data) => Data = data ?? throw new ArgumentNullException(nameof(data));

    /// <summary>The goals.</summary>
    public GoalsFile Data { get; }

    /// <summary>The goal of the short line now, or null.</summary>
    public GoalState? ShortGoal => _lines[(int)GoalHorizon.Short];

    /// <summary>The goal of the middle line now, or null when every one is done.</summary>
    public GoalState? MediumGoal => _lines[(int)GoalHorizon.Medium];

    /// <summary>The milestone of the goal of the game now, or null when the goal of the game is reached.</summary>
    public GoalState? LongGoal => _lines[(int)GoalHorizon.Long];

    /// <summary>The goal of <paramref name="horizon"/> now, or null.</summary>
    public GoalState? Line(GoalHorizon horizon) => _lines[(int)horizon];

    /// <summary>Milestones of the goal of the game done so far (the party goal is reached at <see cref="PartySteps"/>).</summary>
    public int PartyStep { get; private set; }

    /// <summary>Milestones of the goal of the game.</summary>
    public int PartySteps { get; private set; } = 1;

    /// <summary>The id of the party's goal (the text keys <c>goal.party.&lt;id&gt;.*</c>); empty before the first update.</summary>
    public string PartyGoalId { get; private set; } = string.Empty;

    /// <summary>The file next to the saves that keeps the board of the game of <paramref name="seed"/> on a map of <paramref name="mapSize"/>.</summary>
    public static string FileName(ulong seed, int mapSize) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"goals_{seed}_{mapSize}.json");

    /// <summary>True when the step <paramref name="id"/> is done for good (a reactive goal never is).</summary>
    public bool IsDone(string id) => _done.ContainsKey(id);

    /// <summary>The goals that were shown and got done since the last call (the panel ticks them off), oldest first.</summary>
    public IReadOnlyList<GoalCompletion> TakeCompleted()
    {
        if (_completed.Count == 0)
        {
            return [];
        }

        GoalCompletion[] taken = [.. _completed];
        _completed.Clear();
        return taken;
    }

    /// <summary>
    /// Starts on <paramref name="sim"/> (a new game or a load): forgets the old game, then reads <paramref name="saved"/> (the
    /// board file of this seed and map; null for none) without what happened after the loaded tick. Nothing that is true already
    /// rings the bell.
    /// </summary>
    public void Adopt(Simulation sim, string? saved)
    {
        ArgumentNullException.ThrowIfNull(sim);
        _done.Clear();
        _completed.Clear();
        Array.Clear(_lines);
        Array.Clear(_shown);
        _seen = sim;
        _primed = false;
        _partySeen = -1;
        PartyStep = 0;
        if (saved is not null && sim.Tick > 0)
        {
            Load(saved, sim.Tick);
        }
    }

    /// <summary>Reads the events since the last call and works out the three lines (call it a few times a second, or each decision).</summary>
    public void Update(Simulation sim)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (!ReferenceEquals(sim, _seen))
        {
            Adopt(sim, null);
        }

        if (sim.World is not { } world)
        {
            return;
        }

        Evaluate(sim, GoalHorizon.Short);
        Evaluate(sim, GoalHorizon.Medium);
        EvaluateParty(sim, world);
        _primed = true;
    }

    /// <summary>The state of every condition of <paramref name="goal"/> now.</summary>
    public static GoalState StateOf(Simulation sim, GoalDef goal)
    {
        ArgumentNullException.ThrowIfNull(sim);
        ArgumentNullException.ThrowIfNull(goal);
        var states = new ConditionState[goal.Conditions.Count];
        for (int i = 0; i < states.Length; i++)
        {
            states[i] = Measure(sim, goal.Conditions[i]);
        }

        return new GoalState(goal, states);
    }

    /// <summary>The board's memory as JSON (the done steps, each with its tick).</summary>
    public string ToJson() => JsonSerializer.Serialize(new BoardFile(
        [.. _done.OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => new DoneEntry(d.Key, d.Value))]), _json);

    /// <summary>Reads <paramref name="json"/> (from <see cref="ToJson"/>), leaving out what happened after <paramref name="tick"/>.</summary>
    public void Load(string json, long tick)
    {
        ArgumentNullException.ThrowIfNull(json);
        BoardFile file = JsonSerializer.Deserialize<BoardFile>(json, _json) ?? throw new InvalidDataException("The goals file is empty.");
        foreach (DoneEntry entry in file.Done ?? [])
        {
            if (entry.Tick <= tick && Data.Goals.Any(g => g.Id == entry.Id && !g.Reactive))
            {
                _done[entry.Id] = entry.Tick;
            }
        }
    }

    // Wave 5b: the long line is the next milestone of the party's goal of Core (its progress as one condition); a milestone reached
    // since the last look is ticked off (the last one with the party won).
    private void EvaluateParty(Simulation sim, GameWorld world)
    {
        Core.Content.PartyGoalDef goal = Core.Heroes.PartyRules.Goal(sim);
        PartyGoalId = goal.Id;
        PartySteps = goal.Milestones.Count;
        PartyStep = world.Chief.Milestone;
        int h = (int)GoalHorizon.Long;
        if (_primed && _partySeen >= 0 && PartyStep > _partySeen)
        {
            for (int i = _partySeen; i < PartyStep && i < goal.Milestones.Count; i++)
            {
                _completed.Add(new GoalCompletion(goal.Milestones[i].Id, GoalHorizon.Long, world.Chief.Outcome == Core.Heroes.PartyRules.Victory && i == goal.Milestones.Count - 1));
            }
        }

        _partySeen = PartyStep;
        if (Core.Heroes.PartyRules.NextMilestone(sim) is not { } next || world.Chief.Outcome != Core.Heroes.PartyRules.None)
        {
            _lines[h] = null;
            _shown[h] = null;
            return;
        }

        Core.Heroes.MilestoneProgress progress = Core.Heroes.PartyRules.Progress(sim, next);
        var condition = new GoalCondition(GoalConditionKind.Milestone, (int)Math.Min(int.MaxValue, progress.Target));
        _lines[h] = new GoalState(new GoalDef(next.Id, GoalHorizon.Long, [condition]),
            [new ConditionState(condition, progress.Current, progress.Target, progress.Met)]);
        _shown[h] = next.Id;
    }

    /// <summary>
    /// True when <paramref name="goal"/> is a plan of the middle line (a step with a <c>when</c>, wave 1b of the concept rework, A1-32):
    /// shown only while its <c>when</c> holds, done only by its own conditions.
    /// </summary>
    public static bool IsPlan(GoalDef goal)
    {
        ArgumentNullException.ThrowIfNull(goal);
        return !goal.Reactive && goal.When is not null;
    }

    /// <summary>True when the plan <paramref name="goal"/> may be shown now (its <c>when</c> holds); always true for a plain step.</summary>
    public static bool IsReady(Simulation sim, GoalDef goal) => !IsPlan(goal) || Applies(sim, goal);

    // One line: the first step of the chain not done whose plan is ready (a later step done marks the earlier ones done, plans aside),
    // then on the short line the first reactive warning whose condition fails. A goal shown last time and done now is reported once.
    // Wave 1b of the concept rework: on the middle line only a later era reached sweeps the steps before it — a storage II or a house
    // III built early (the warnings ask for them) ticks off neither the town nor the bread or the iron of the way; the first steps of
    // the short line are swept by any later step, as before.
    private void Evaluate(Simulation sim, GoalHorizon horizon)
    {
        GoalDef[] chain = [.. Data.Of(horizon).Where(g => !g.Reactive)];
        bool laterDone = false;
        bool laterEraDone = false;
        string? eraReached = null;
        var states = new GoalState[chain.Length];
        for (int i = chain.Length - 1; i >= 0; i--)
        {
            states[i] = StateOf(sim, chain[i]);
            bool plan = IsPlan(chain[i]);
            bool era = !plan && chain[i].Conditions.Any(c => c.Kind == GoalConditionKind.Era);
            bool marked = !plan && (horizon == GoalHorizon.Medium ? laterEraDone : laterDone);
            if (!_done.ContainsKey(chain[i].Id) && (states[i].Met || marked))
            {
                _done[chain[i].Id] = sim.Tick;

                // Wave 1b: an era reached rings its bell even while the line still showed a step of the way before it.
                eraReached ??= era && states[i].Met ? chain[i].Id : null;
            }

            laterDone |= !plan && _done.ContainsKey(chain[i].Id);
            laterEraDone |= era && _done.ContainsKey(chain[i].Id);
        }

        GoalState? line = null;
        for (int i = 0; i < chain.Length && line is null; i++)
        {
            if (!_done.ContainsKey(chain[i].Id) && IsReady(sim, chain[i]))
            {
                line = states[i];
            }
        }

        if (line is null && horizon == GoalHorizon.Short)
        {
            foreach (GoalDef warning in Data.Of(horizon).Where(g => g.Reactive))
            {
                GoalState state = StateOf(sim, warning);
                if (!state.Met && Applies(sim, warning))
                {
                    line = state;
                    break;
                }
            }
        }

        int h = (int)horizon;
        string? before = _shown[h];
        if (_primed && before is not null && before != line?.Def.Id && GoalDone(sim, before))
        {
            _completed.Add(new GoalCompletion(before, horizon, false));
        }

        if (_primed && eraReached is not null && eraReached != before)
        {
            _completed.Add(new GoalCompletion(eraReached, horizon, false));
        }

        _lines[h] = line;
        _shown[h] = line?.Def.Id;
    }

    // A reactive warning's "when": every condition holds (none: always).
    private static bool Applies(Simulation sim, GoalDef goal) => goal.When is null || goal.When.All(c => Measure(sim, c).Met);

    // A step is done for good; a reactive warning is done while its condition holds again (or no longer applies).
    private bool GoalDone(Simulation sim, string id)
    {
        if (_done.ContainsKey(id))
        {
            return true;
        }

        GoalDef? def = Data.Goals.FirstOrDefault(g => g.Id == id);
        return def is { Reactive: true } && StateOf(sim, def).Met && Applies(sim, def);
    }

    private static ConditionState Measure(Simulation sim, GoalCondition c)
    {
        ContentCatalog content = sim.Content;
        GameWorld? world = sim.World;
        long current;
        long target = c.Count;
        bool met;
        switch (c.Kind)
        {
            case GoalConditionKind.Item:
                current = world is not null && content.TryGetId(c.Id!, out DefId item) ? Construction.CountAvailable(sim, item) : 0;
                met = current >= target;
                break;
            case GoalConditionKind.Building:
                current = c.Level <= 1 ? Construction.CountFinished(sim, c.Id!) : world is null ? 0 : CountAtLevel(sim, world, c.Id!, c.Level);
                met = current >= target;
                break;
            case GoalConditionKind.Population:
                current = world?.Residents.Count ?? 0;
                met = current >= target;
                break;
            case GoalConditionKind.Era:
                EraDef? wanted = content.Eras.FirstOrDefault(e => e.Id == c.Id);
                current = world is null ? 0 : Construction.CurrentEra(sim).Order;
                target = wanted?.Order ?? int.MaxValue;
                met = current >= target;
                break;
            case GoalConditionKind.Soldiers:
                current = world is null ? 0 : CountSoldiers(content, world);
                met = current >= target;
                break;
            case GoalConditionKind.FreePlaces:
                current = world is null ? 0 : Math.Max(0, Housing.TotalFreePlaces(sim) - Housing.CountHomeless(world));
                met = current >= target;
                break;
            case GoalConditionKind.StorageBelow:
                StorageFill fill = StorageFill.Capture(sim);
                current = fill.Permille;
                met = fill.Capacity == 0 || current < target;
                break;
            case GoalConditionKind.FoodDays:
                long need = FoodSupply.DailyNeed(sim);
                current = need == 0 ? long.MaxValue : FoodSupply.Stored(sim) / need;
                met = need == 0 || current >= target;
                break;
            case GoalConditionKind.Workers:
                current = world is null ? 0 : CountWorkers(sim, world, c.Id!);
                met = current >= target;
                break;
            case GoalConditionKind.Places:
                current = world is null ? 0 : PlacesOf(sim, world, c.Id!);
                target = world is null || !content.TryGetId(c.Id!, out DefId trade) ? 0 : Wants.CountOf(world, trade);
                met = current >= target;
                break;
            case GoalConditionKind.Want:
                target = world is null ? 1 : Math.Max(1, ((world.Residents.Count * (long)c.Count) + 999) / 1000);
                current = world is null ? 0 : WantOf(sim, c.Id!);
                met = current >= target;
                break;
            case GoalConditionKind.BelowLimit:
                current = world is null ? 0 : Construction.CountOwned(sim, c.Id!);
                target = world is null || !content.TryGet(c.Id!, out BuildingDef limited) ? -1 : Construction.EraLimitOf(sim, limited);
                met = target < 0 || current < target;
                break;
            case GoalConditionKind.Harvest:
                // Step 2, wave 2.3a: advice only (no gate of the newcomers any more): in a season with harvest the fields and
                // bakeries should feed everyone with one more mouth, else the stock melts.
                current = FoodSupply.HarvestPerDay(sim);
                target = world is null ? 0 : FoodSupply.NeedOf(sim, FoodSupply.Eaters(world) + 1, FoodSupply.Soldiers(sim));
                met = !Seasons.FieldsGrow(sim) || current >= target;
                break;
            case GoalConditionKind.Firewood:
                (current, target) = FirewoodFor(sim);
                met = !Seasons.IsCold(sim) && current >= target;
                break;
            case GoalConditionKind.WinterFood:
                (current, target) = WinterFoodFor(sim);
                met = current >= target;
                break;
            case GoalConditionKind.HeroLevel:
                current = world is null ? 0 : Core.Heroes.ChiefRules.Level(sim);
                met = current >= target;
                break;
            case GoalConditionKind.Guarded:
                // Step 2, wave 2.3a: advice only (the wanderers' fear is gone): a raid ended within the condition's count of days
                // and not one soldier stands guard.
                current = Core.Economy.FoodSupply.Soldiers(sim);
                target = 1;
                met = current >= target || !Core.Raids.RaidDecision.RaidEndedWithin(sim, c.Count);
                break;
            case GoalConditionKind.Ordered:
                int finished = 0;
                current = world is null ? 0 : CountOrdered(sim, world, c.Id!, out finished);
                target = finished;
                met = current >= target;
                break;
            case GoalConditionKind.Milestone:
                Core.Heroes.MilestoneProgress progress = Core.Heroes.PartyRules.NextMilestone(sim) is { } next
                    ? Core.Heroes.PartyRules.Progress(sim, next)
                    : new Core.Heroes.MilestoneProgress(1, 1, true);
                (current, target, met) = (progress.Current, progress.Target, progress.Met);
                break;
            case GoalConditionKind.Scouted:
                // Only the war camps of the evil races: a human town looked at is no camp scouted.
                current = world?.Factions.Intel.Records.Count(r => r.Observer == FactionIds.Player && r.Settlement != Building.PlayerSettlement
                    && world.Factions.Settlements.Any(s => s.Id == r.Settlement && FactionIds.IsEvil(content, s.Faction))) ?? 0;
                met = current >= target;
                break;
            case GoalConditionKind.CampTaken:
                current = world?.Factions.Settlements.Count(s => FactionIds.IsEvil(content, s.Faction) && s.Level + 1 >= c.Level
                    && (s.State is SettlementState.Plundered or SettlementState.Destroyed || s.IsSubjugated)) ?? 0;
                met = current >= target;
                break;
            case GoalConditionKind.Blueprint:
                current = Core.Siege.Engines.EngineRules.KnowsBlueprint(sim, c.Id!) ? 1 : 0;
                target = 1;
                met = current >= target;
                break;
            case GoalConditionKind.HordeBeaten:
                current = HordeRules.IsBeaten(sim) ? 1 : 0;
                target = 1;
                met = current >= target;
                break;
            case GoalConditionKind.StrongholdTaken:
                current = HordeRules.StrongholdTaken(sim) ? 1 : 0;
                target = 1;
                met = current >= target;
                break;
            case GoalConditionKind.Militia:
                // Concept rework 1b: raiders fight at the settlement — the villagers with pitchforks beside the soldiers.
                current = world?.Combat.Militia is null ? 0 : 1;
                target = 1;
                met = world is null || current >= target
                    || !world.Factions.Parties.Any(p => p.Target == Building.PlayerSettlement && p.State == PartyState.Engaged)
                    || Core.Raids.AlarmRules.QuoteMilitia(sim).Refusal is not null;
                break;
            default:
                throw new InvalidDataException($"Unknown goal condition {c.Kind}.");
        }

        return new ConditionState(c, current, target, met);
    }

    // Wave 3: the firewood in the storages against what the winter asks: in winter the rest of it, within a season of it the whole of
    // it, else nothing (always enough).
    private static (long Have, long Need) FirewoodFor(Simulation sim)
    {
        int until = Seasons.DaysUntilWinter(sim);
        if (until < 0 || until > sim.Content.Time.DaysPerSeason || !sim.Content.TryGetId(sim.Content.Time.FirewoodItem, out DefId wood))
        {
            return (0, 0);
        }

        SeasonDef winter = until == 0 ? Seasons.Current(sim) : Seasons.OfDay(sim, sim.Now.Day + until);
        int days = until == 0 ? Seasons.DaysLeft(sim) : sim.Content.Time.DaysPerSeason;
        return (Construction.CountAvailable(sim, wood), Seasons.FirewoodPerDay(sim, winter) * days);
    }

    // Wave 3: the food in the storages against the days without harvest ahead (the rest of a winter, or the whole coming one).
    private static (long Have, long Need) WinterFoodFor(Simulation sim)
    {
        int until = Seasons.DaysUntilWinter(sim);
        if (until < 0 || until > sim.Content.Time.DaysPerSeason)
        {
            return (0, 0);
        }

        int days = until == 0 ? Seasons.DaysLeft(sim) : sim.Content.Time.DaysPerSeason;
        return (FoodSupply.Stored(sim), FoodSupply.DailyNeed(sim) * days);
    }

    // Finished workshops of the type with an order, and how many are finished.
    private static int CountOrdered(Simulation sim, GameWorld world, string buildingId, out int finished)
    {
        finished = 0;
        int ordered = 0;
        if (!sim.Content.TryGetId(buildingId, out DefId id))
        {
            return 0;
        }

        ReadOnlySpan<EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (buildings[i].Def == id && buildings[i].Settlement == Building.PlayerSettlement && world.Workshops.TryGet(owners[i], out Workshop shop))
            {
                finished++;
                ordered += shop.HasOrder ? 1 : 0;
            }
        }

        return ordered;
    }

    // Finished buildings of the type at the level or higher (an upgrade under way counts at its old level).
    private static int CountAtLevel(Simulation sim, GameWorld world, string buildingId, int level)
    {
        if (!sim.Content.TryGetId(buildingId, out DefId id))
        {
            return 0;
        }

        int count = 0;
        foreach (Building building in world.Buildings.Values)
        {
            count += building.Def == id && building.Settlement == Building.PlayerSettlement && building.State != BuildingState.Constructing
                && building.Level >= level ? 1 : 0;
        }

        return count;
    }

    // Work slots of the player's finished buildings whose work makes residents of `profession` (fields for farmers).
    private static int PlacesOf(Simulation sim, GameWorld world, string profession)
    {
        int places = 0;
        foreach (Building building in world.Buildings.Values)
        {
            if (building.Settlement == Building.PlayerSettlement && building.State == BuildingState.Active
                && WorkCrews.TryGetWork(sim.Content, building, out JobKind kind, out int slots)
                && WorkCrews.TryGetProfessionFor(sim.Content, kind, out DefId trade) && sim.Content.Get(trade).Id == profession)
            {
                places += slots;
            }
        }

        return places;
    }

    // The "want N" of the trade in the residents window (0 for a trade without a want).
    private static int WantOf(Simulation sim, string profession)
    {
        foreach (WantView view in Wants.Capture(sim))
        {
            if (view.Profession == profession)
            {
                return view.Want;
            }
        }

        return 0;
    }

    // Workers assigned to the finished buildings of the type, together.
    private static int CountWorkers(Simulation sim, GameWorld world, string buildingId)
    {
        if (!sim.Content.TryGetId(buildingId, out DefId id))
        {
            return 0;
        }

        int count = 0;
        ReadOnlySpan<Core.Entities.EntityId> owners = world.Buildings.Entities;
        Span<Building> buildings = world.Buildings.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            if (buildings[i].Def == id && buildings[i].Settlement == Building.PlayerSettlement && buildings[i].State != BuildingState.Constructing)
            {
                count += WorkCrews.Of(world, owners[i]).Count;
            }
        }

        return count;
    }

    private static int CountSoldiers(ContentCatalog content, GameWorld world)
    {
        int count = 0;
        foreach (Resident resident in world.Residents.Values)
        {
            count += WorkPriorities.IsSoldier(content.Get<ProfessionDef>(resident.Profession)) ? 1 : 0;
        }

        return count;
    }

    // The board file: the done steps with their ticks (so a load cuts what came later). A file of an older game may also hold the
    // raids beaten and the camps plundered of the old long line (before wave 5b): they are ignored.
    private sealed record BoardFile(List<DoneEntry>? Done);

    private sealed record DoneEntry(string Id, long Tick);
}
