using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Residents;

namespace Core.Army;

/// <summary>
/// A recruit of the levy in training at a barracks (concept rework step 4, wave 4.5, A3-22, <see cref="LevyRules"/>): its place in the barracks is
/// kept and its weapon taken; at <paramref name="ReadyTick"/> it comes out as a serviceman of <paramref name="Profession"/>.
/// </summary>
/// <param name="Barracks">The barracks that trains it and keeps its place.</param>
/// <param name="Profession">The soldier's profession it serves as (the levy's spearman, or a guard or an archer with the storage's weapon).</param>
/// <param name="ReadyTick">The tick it comes out.</param>
public readonly record struct LevyTrainee(EntityId Barracks, DefId Profession, long ReadyTick);

/// <summary>The save block of a trainee: the barracks by its id, the profession by its id.</summary>
/// <param name="BarracksIndex">Index of the barracks' entity.</param>
/// <param name="BarracksGeneration">Generation of the barracks' entity.</param>
/// <param name="Profession">Id of the profession.</param>
/// <param name="ReadyTick">The tick it comes out.</param>
public sealed record LevyTraineeDto(int BarracksIndex, int BarracksGeneration, string Profession, long ReadyTick);

/// <summary>The save block of the levy (<see cref="LevyState"/>): a tail block of format v105, written only once the levy is used.</summary>
/// <param name="Pool">Recruits waiting in the pool.</param>
/// <param name="Arrived">Recruits the countryside sent so far.</param>
/// <param name="Trained">Recruits that came out of a barracks as servicemen so far.</param>
/// <param name="Disbanded">Soldiers disbanded so far (servicemen and residents).</param>
/// <param name="Trainees">The recruits in training, in the order they were taken.</param>
/// <param name="Servicemen">The living servicemen as (index, generation) pairs, by ascending index.</param>
public sealed record LevyDto(int Pool, int Arrived, int Trained, int Disbanded, IReadOnlyList<LevyTraineeDto> Trainees, IReadOnlyList<int[]> Servicemen);

/// <summary>
/// The levy of the countryside (concept rework step 4, wave 4.5, A3-22, owner's decision Р1; <see cref="LevyRules"/>): the pool of recruits,
/// the recruits in training and the servicemen — soldiers who are residents' entities (they walk, work at their barracks, fight, march and heal
/// like any soldier) but no residents of the town: no house, no tax, outside the residents' limit, the era's population and the arrivals
/// (<see cref="Buildings.Construction.SettlementPopulation"/>). Part of the residents' hash after the residents, only while it is not at its
/// default (hash marker <see cref="HashMarker"/>); saved as its own tail block of format v105 (<see cref="Write"/>, <see cref="Read"/>).
/// </summary>
/// <remarks>
/// A serviceman who dies or leaves is forgotten at once (<see cref="ResidentRules"/>); one destroyed another way (the console) is dropped by the
/// next update. The hash, the save and the counts read only the living ones, so a stale id never shows.
/// </remarks>
public sealed class LevyState
{
    /// <summary>Marks the block in the residents' hash.</summary>
    public const int HashMarker = -500;

    private readonly List<LevyTrainee> _trainees = [];
    private readonly List<EntityId> _servicemen = [];

    /// <summary>Recruits waiting in the pool.</summary>
    public int Pool { get; internal set; }

    /// <summary>Recruits the countryside sent so far (the bots' journal).</summary>
    public int Arrived { get; internal set; }

    /// <summary>Recruits that came out of a barracks as servicemen so far.</summary>
    public int Trained { get; internal set; }

    /// <summary>Soldiers disbanded so far, servicemen and residents.</summary>
    public int Disbanded { get; internal set; }

    /// <summary>The recruits in training, in the order they were taken.</summary>
    public IReadOnlyList<LevyTrainee> Trainees => _trainees;

    /// <summary>The servicemen, by ascending entity index (stale ones until the next update).</summary>
    public IReadOnlyList<EntityId> Servicemen => _servicemen;

    /// <summary>True while the levy was never used: nothing in the pool, in training or in service, nothing counted.</summary>
    public bool IsDefault => Pool == 0 && Arrived == 0 && Trained == 0 && Disbanded == 0 && _trainees.Count == 0 && _servicemen.Count == 0;

    /// <summary>True when <paramref name="entity"/> is a serviceman (a living one, or a stale id until the next update).</summary>
    public bool IsServiceman(EntityId entity) => Find(entity) >= 0;

    /// <summary>The living servicemen among the residents <paramref name="residents"/>.</summary>
    public int CountLiving(ComponentStore<Resident> residents)
    {
        ArgumentNullException.ThrowIfNull(residents);
        int count = 0;
        foreach (EntityId serviceman in _servicemen)
        {
            count += residents.Has(serviceman) ? 1 : 0;
        }

        return count;
    }

    /// <summary>The recruits in training at <paramref name="barracks"/>.</summary>
    public int TrainingAt(EntityId barracks)
    {
        int count = 0;
        foreach (LevyTrainee trainee in _trainees)
        {
            count += trainee.Barracks == barracks ? 1 : 0;
        }

        return count;
    }

    /// <summary>
    /// Writes <see cref="HashMarker"/>, the pool, the three counts, the trainees and the living servicemen (of <paramref name="residents"/>);
    /// nothing while <see cref="IsDefault"/>.
    /// </summary>
    public void WriteState(StateWriter writer, ComponentStore<Resident> residents)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(residents);
        if (IsDefault)
        {
            return;
        }

        writer.WriteInt32(HashMarker);
        writer.WriteInt32(Pool);
        writer.WriteInt32(Arrived);
        writer.WriteInt32(Trained);
        writer.WriteInt32(Disbanded);
        writer.WriteInt32(_trainees.Count);
        foreach (LevyTrainee trainee in _trainees)
        {
            trainee.Barracks.WriteState(writer);
            writer.WriteInt32(trainee.Profession.Value);
            writer.WriteInt64(trainee.ReadyTick);
        }

        writer.WriteInt32(CountLiving(residents));
        foreach (EntityId serviceman in _servicemen)
        {
            if (residents.Has(serviceman))
            {
                serviceman.WriteState(writer);
            }
        }
    }

    /// <summary>The save block, or null while <see cref="IsDefault"/> (the file then has none).</summary>
    public LevyDto? Write(ContentCatalog content, ComponentStore<Resident> residents)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(residents);
        if (IsDefault)
        {
            return null;
        }

        return new LevyDto(Pool, Arrived, Trained, Disbanded,
            [.. _trainees.Select(t => new LevyTraineeDto(t.Barracks.Index, t.Barracks.Generation, content.Get(t.Profession).Id, t.ReadyTick))],
            [.. _servicemen.Where(residents.Has).Select(s => new[] { s.Index, s.Generation })]);
    }

    /// <summary>
    /// Loads the save block <paramref name="dto"/> into the levy of <paramref name="sim"/> after its world is restored; null for none (the levy
    /// never used). Refused, with the levy left at its default, when a number is below 0, a trainee names no soldier's profession or a tick
    /// below 0, or a serviceman is no living soldier, named twice or out of order.
    /// </summary>
    /// <returns>The first problem, or null when it was loaded.</returns>
    public static string? Read(Sim.Simulation sim, LevyDto? dto)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world)
        {
            return dto is null ? null : "the levy in a simulation without a world";
        }

        LevyState state = world.Levy;
        state.Clear();
        if (dto is null)
        {
            return null;
        }

        if (dto.Pool < 0 || dto.Arrived < 0 || dto.Trained < 0 || dto.Disbanded < 0 || dto.Trainees is null || dto.Servicemen is null)
        {
            return "the levy has a number below 0 or no lists";
        }

        var trainees = new List<LevyTrainee>(dto.Trainees.Count);
        foreach (LevyTraineeDto t in dto.Trainees)
        {
            if (t is null || t.ReadyTick < 0 || t.BarracksIndex < 0 || t.BarracksGeneration < 0 || !sim.Content.TryGetId(t.Profession, out DefId profession)
                || sim.Content.Get(profession) is not ProfessionDef def || !Jobs.WorkPriorities.IsSoldier(def))
            {
                return $"a recruit in training of the levy is invalid: {t}";
            }

            trainees.Add(new LevyTrainee(new EntityId(t.BarracksIndex, t.BarracksGeneration), profession, t.ReadyTick));
        }

        var servicemen = new List<EntityId>(dto.Servicemen.Count);
        foreach (int[] pair in dto.Servicemen)
        {
            if (pair is not { Length: 2 })
            {
                return "a serviceman of the levy is no (index, generation) pair";
            }

            var serviceman = new EntityId(pair[0], pair[1]);
            if (!sim.Entities.IsAlive(serviceman) || !world.Residents.TryGet(serviceman, out Resident resident)
                || !Jobs.WorkPriorities.IsSoldier(sim.Content.Get<ProfessionDef>(resident.Profession)) || resident.Home != EntityId.None
                || (servicemen.Count > 0 && servicemen[^1].Index >= serviceman.Index))
            {
                return $"serviceman {serviceman} of the levy is no living soldier without a house, or out of order";
            }

            servicemen.Add(serviceman);
        }

        state.Pool = dto.Pool;
        state.Arrived = dto.Arrived;
        state.Trained = dto.Trained;
        state.Disbanded = dto.Disbanded;
        state._trainees.AddRange(trainees);
        state._servicemen.AddRange(servicemen);
        return null;
    }

    /// <summary>A recruit starts its training.</summary>
    internal void AddTrainee(LevyTrainee trainee) => _trainees.Add(trainee);

    /// <summary>Takes out the trainees ready at <paramref name="tick"/>, in their order.</summary>
    internal List<LevyTrainee> TakeReady(long tick)
    {
        var ready = new List<LevyTrainee>();
        for (int i = 0; i < _trainees.Count; i++)
        {
            if (_trainees[i].ReadyTick <= tick)
            {
                ready.Add(_trainees[i]);
                _trainees.RemoveAt(i);
                i--;
            }
        }

        return ready;
    }

    /// <summary><paramref name="entity"/> serves from now on.</summary>
    internal void AddServiceman(EntityId entity)
    {
        _servicemen.RemoveAll(s => s.Index == entity.Index); // a stale id of a reused index
        int at = 0;
        while (at < _servicemen.Count && _servicemen[at].Index < entity.Index)
        {
            at++;
        }

        _servicemen.Insert(at, entity);
    }

    /// <summary><paramref name="entity"/> serves no more (dead, gone or disbanded); nothing when it never served.</summary>
    internal void Forget(EntityId entity)
    {
        int at = Find(entity);
        if (at >= 0)
        {
            _servicemen.RemoveAt(at);
        }
    }

    /// <summary>Drops every serviceman who is no living resident any more.</summary>
    internal void Prune(ComponentStore<Resident> residents) => _servicemen.RemoveAll(s => !residents.Has(s));

    private void Clear()
    {
        Pool = 0;
        Arrived = 0;
        Trained = 0;
        Disbanded = 0;
        _trainees.Clear();
        _servicemen.Clear();
    }

    private int Find(EntityId entity)
    {
        int lo = 0;
        int hi = _servicemen.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            EntityId at = _servicemen[mid];
            if (at.Index == entity.Index)
            {
                return at == entity ? mid : -1;
            }

            if (at.Index < entity.Index)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return -1;
    }
}
