using Core.Buildings;
using Core.Content;
using Core.Economy;
using Core.Entities;
using Core.Residents;
using Core.Sim;

namespace Core.Jobs;

/// <summary>
/// The workshop job (<see cref="JobKind.Craft"/>, M3b, FR-ECO-02, ADR 0009): a worker holds a work slot of a workshop
/// whose product is short of its stock limit "hold N" (<see cref="WorkshopRules.CyclesWanted"/>, step 2 wave 2.3в) and either
/// runs the recipe or fetches an input for it.
/// </summary>
/// <remarks>
/// <para>Choice: among the workshops with a free slot, cycles wanted and something to do, the one with the lowest
/// <see cref="JobBoard.Weight"/> (walk to it plus one cycle at the recipe skill's speed), ties to the lower entity
/// index. A storage must take the output. A cycle comes first: a worker goes to run one when the buffer holds a free
/// input set (one per worker already running a cycle, plus one) and a cycle is wanted that nobody runs yet. Otherwise it
/// fetches the first input of which the buffer and the inputs on their way hold fewer than
/// min(<see cref="WorkshopRules.BufferSets"/>, cycles wanted) sets (the cycles wanted less the input sets the other workshops
/// of the good hold, since one hold serves them all): it reserves that much stock (at most the free stock and
/// <see cref="EconomyBalanceDef.CarryCapacity"/>) in the storage nearest to the workshop that has it
/// (<see cref="ReservationLayer.Stock"/>) and walks there (<see cref="JobPhase.ToSource"/>).</para>
/// <para>Fetching: at the storage the worker takes what is still there of the reserved amount (the stock reservation is
/// used up and released, the work slot stays), carries it to the workshop (<see cref="JobPhase.ToTarget"/>) and puts it
/// into the buffer; then it runs a cycle at once if it may, otherwise the job ends and it looks again.</para>
/// <para>Cycle: <see cref="RecipeDef.CycleTicks"/> at the worker's speed for the recipe's skill. The inputs stay in the
/// buffer while it runs (a cancelled cycle loses nothing); at the end one input set is consumed
/// (<see cref="LedgerFlow.Consumed"/>) and the output goes into the worker's own load (<see cref="LedgerFlow.Produced"/>).
/// The worker runs the next cycle while it may and one more output fits, then leaves the slot and delivers its load like a
/// farmer (<see cref="JobKind.Deliver"/>).</para>
/// <para>Nothing waits forever: the product at its hold, no input in any storage, no storage that takes the output, no free slot: no
/// craft job is given (not even a fetch). A workshop that stops working (demolished, upgraded, moved) and a source
/// storage that is no longer available end the job in the tick it happens; the worker keeps its load and delivers it.
/// Leaving, a priority of 0 and a profession change end it the same way.</para>
/// </remarks>
internal static partial class JobRules
{
    /// <summary>
    /// Ends every craft job at <paramref name="building"/> (its recipe changed, P-76): the workers keep their loads and
    /// deliver them, and look for work at once.
    /// </summary>
    internal static void EndCraftAt(Simulation sim, GameWorld world, EntityId building, string why)
    {
        ReadOnlySpan<EntityId> owners = world.Jobs.Entities;
        for (int i = 0; i < owners.Length; i++)
        {
            ref ResidentJob job = ref world.Jobs.Get(owners[i]);
            if (job.Kind == JobKind.Craft && job.Building == building)
            {
                End(sim, world, owners[i], ref job, why);
            }
        }
    }

    // `only`: the workshop the resident is assigned to (its crew looks there first), or None for every workshop.
    private static bool TryStartCraft(Simulation sim, GameWorld world, EntityId entity, Resident resident, Spot at, ref ResidentJob job,
        EntityId only = default)
    {
        EntityId best = EntityId.None;
        long bestWeight = long.MaxValue;
        int bestGoal = -1;
        int slots = 0;
        CraftStep step = default;
        ReadOnlySpan<EntityId> shops = world.Workshops.Entities;
        for (int i = 0; i < shops.Length; i++)
        {
            if ((only != EntityId.None && shops[i] != only)
                || !TryGetWorkshop(sim, world, shops[i], out Building building, out WorkDef? work, out Workshop shop, out RecipeDef? recipe))
            {
                continue;
            }

            ReservationTarget slot = ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, shops[i]);
            if (WorkshopRules.CyclesWanted(sim, recipe) == 0 || !HasOpenSlot(world, shops[i], entity, work.Slots) || world.Reservations.IsBanned(entity, slot, sim.Tick)
                || !MayCraft(sim, resident, recipe))
            {
                continue;
            }

            int goal = JobSearch.ApproachTile(sim.Content, world, building, at.X, at.Y, at.Component);
            long weight = goal < 0 ? long.MaxValue
                : JobBoard.Weight(sim, CraftSpeedPermille(sim, resident, building, recipe), at.DistanceTo(world, goal), recipe.CycleTicks);
            if (weight >= bestWeight || NextCraftStep(sim, world, entity, shops[i], building, shop, recipe, at) is not { } next)
            {
                continue;
            }

            (best, bestWeight, bestGoal, slots, step) = (shops[i], weight, goal, work.Slots, next);
        }

        if (best == EntityId.None)
        {
            return false;
        }

        ReservationTarget workSlot = ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, best);
        var slotRequest = new ReservationRequest(workSlot, default, 1, slots);
        if (step.Source == EntityId.None)
        {
            if (!TryPlanAndReserve(sim, world, entity, bestGoal, workSlot, [slotRequest]))
            {
                return false;
            }

            job = job with { Kind = JobKind.Craft, Phase = JobPhase.ToTarget, Building = best, TargetTile = -1, Storage = EntityId.None, GoalTile = bestGoal, WorkLeft = 0 };
            return true;
        }

        ReservationTarget stock = ReservationTarget.OfBuilding(ReservationLayer.Stock, step.Source);
        var stockRequest = new ReservationRequest(stock, step.Item, step.Amount, world.Reservations.AmountReserved(stock) + step.Amount);
        if (!TryPlanAndReserve(sim, world, entity, step.SourceGoal, stock, [slotRequest, stockRequest]))
        {
            return false;
        }

        job = job with { Kind = JobKind.Craft, Phase = JobPhase.ToSource, Building = best, TargetTile = -1, Storage = step.Source, GoalTile = step.SourceGoal, WorkLeft = 0 };
        return true;
    }

    // What a worker would do at the workshop now: run a cycle (no source), fetch an input, or nothing (null).
    private static CraftStep? NextCraftStep(Simulation sim, GameWorld world, EntityId entity, EntityId workshop, Building building, Workshop shop,
        RecipeDef recipe, Spot at)
    {
        // Like gathering and farming: nothing is made (or fetched for) that no storage could take, nor what reached its stock
        // limit (wave 1b, CTRL-022; step 2 wave 2.3в: the limit is the workshop's only order).
        DefId product = WorkshopRules.OutputOf(sim.Content, recipe);
        if (!StockLimits.IsWanted(sim, product) || Storages.FindNearest(sim, at.X, at.Y, product, entity, StorageScope.Main, out _) == EntityId.None)
        {
            return null;
        }

        if (CanRunCycle(sim, world, entity, workshop, recipe))
        {
            return new CraftStep(EntityId.None, -1, default, 0);
        }

        int[] incoming = Incoming(sim, world, workshop, recipe);
        int sets = Math.Min(WorkshopRules.BufferSets, CyclesLeftTo(sim, world, workshop, recipe));
        if (!WorkshopRules.TryFindMissingInput(sim.Content, recipe, shop.Buffer, sets, incoming, out DefId item, out int missing))
        {
            return null;
        }

        // The inputs come from the main storages only (28.10.2026): an outpost's stock is its cart's to carry (OutpostCarts).
        EntityId source = Storages.FindNearestHolding(sim, building.X, building.Y, item, entity, StorageScope.Main, out int available);
        if (source == EntityId.None)
        {
            return null;
        }

        int goal = JobSearch.ApproachTile(sim.Content, world, world.Buildings.Get(source), at.X, at.Y, at.Component);
        return goal < 0 ? null : new CraftStep(source, goal, item, Math.Min(Math.Min(missing, available), sim.Content.Economy.CarryCapacity));
    }

    // At the source storage: what is still there of the reserved amount goes into the load, the stock reservation is used
    // up; the worker carries the input to the workshop.
    private static void TakeInput(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job)
    {
        ReservationTarget stock = ReservationTarget.OfBuilding(ReservationLayer.Stock, job.Storage);
        if (!world.Reservations.TryGet(entity, stock, out Reservation reserved))
        {
            End(sim, world, entity, ref job, "its stock reservation is gone");
            return;
        }

        int taken = Storages.Withdraw(sim, job.Storage, reserved.Item, reserved.Amount);
        world.Reservations.Release(entity, stock);
        if (taken == 0)
        {
            End(sim, world, entity, ref job, "the input was taken meanwhile");
            return;
        }

        job = job with { Phase = JobPhase.ToTarget, Storage = EntityId.None, CarryItem = reserved.Item, CarryCount = taken };
        if (!TryPlanTo(sim, world, entity, job.Building, out int goal))
        {
            Fail(sim, world, entity, ref job, ReservationTarget.OfBuilding(ReservationLayer.WorkSlot, job.Building));
            return;
        }

        job = job with { GoalTile = goal };
    }

    // At the workshop: a carried input goes into the buffer; then a cycle starts if one may.
    private static void ArriveAtWorkshop(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job)
    {
        RecipeDef recipe = RecipeAt(sim, world, job.Building);
        bool handedIn = job.IsCarrying;
        if (handedIn)
        {
            int left = job.CarryCount - WorkshopRules.AddInput(sim, job.Building, job.CarryItem, job.CarryCount);
            job = left == 0 ? job with { CarryItem = default, CarryCount = 0 } : job with { CarryCount = left };
            if (left > 0)
            {
                End(sim, world, entity, ref job, "the workshop has no room for the input");
                return;
            }
        }

        if (CanRunCycle(sim, world, entity, job.Building, recipe))
        {
            job = job with { Phase = JobPhase.Working, WorkLeft = recipe.CycleTicks * JobBoard.BaseSpeedPermille };
        }
        else
        {
            End(sim, world, entity, ref job, handedIn ? "the input is handed in" : "there is nothing to make");
        }
    }

    // A cycle is done: one input set is consumed, the output goes into the load; the next cycle runs while it may and one
    // more output fits, else the worker delivers the load.
    private static void FinishCycle(Simulation sim, GameWorld world, EntityId entity, ref ResidentJob job)
    {
        RecipeDef recipe = RecipeAt(sim, world, job.Building);
        WorkshopRules.ConsumeSet(sim, job.Building, recipe);
        DefId output = WorkshopRules.OutputOf(sim.Content, recipe);
        int made = recipe.Output.Count;
        job = job with { CarryItem = output, CarryCount = job.CarryCount + made, WorkLeft = 0 };
        world.Ledger.Add(LedgerFlow.Produced, output, made);
        if (job.CarryCount + made <= sim.Content.Economy.CarryCapacity && CanRunCycle(sim, world, entity, job.Building, recipe)
            && StockLimits.IsWanted(sim, output))
        {
            job = job with { WorkLeft = recipe.CycleTicks * JobBoard.BaseSpeedPermille };
            return;
        }

        LeaveToDeliver(sim, world, entity, ref job, "no storage has room for the product, or it reached its stock limit");
    }

    // True when `entity` may start a cycle at `workshop` now: the product's hold (the stock short of it, the loads already made
    // counted) wants a cycle that the other workshops of the good and the other running workers here do not cover, the buffer
    // holds one input set more than they work on, and one output fits into an empty load.
    private static bool CanRunCycle(Simulation sim, GameWorld world, EntityId entity, EntityId workshop, RecipeDef recipe)
    {
        Workshop shop = world.Workshops.Get(workshop);
        int others = CountWorking(world, workshop, entity);
        return CyclesLeftTo(sim, world, workshop, recipe) > others && recipe.Output.Count <= sim.Content.Economy.CarryCapacity
            && WorkshopRules.HasInputSets(sim.Content, recipe, shop.Buffer, others + 1);
    }

    // The cycles of the product's hold that `workshop` may plan (step 2 wave 2.3в: one hold serves every workshop of a good): the
    // cycles wanted less those the other workshops of the good hold in hand, the whole input sets in their buffers and on their
    // way to them. Without them two sawmills under a hold of one board would both make one.
    private static int CyclesLeftTo(Simulation sim, GameWorld world, EntityId workshop, RecipeDef recipe)
    {
        int wanted = WorkshopRules.CyclesWanted(sim, recipe);
        if (wanted is 0 or int.MaxValue)
        {
            return wanted;
        }

        DefId output = WorkshopRules.OutputOf(sim.Content, recipe);
        ReadOnlySpan<EntityId> shops = world.Workshops.Entities;
        Span<Workshop> values = world.Workshops.Values;
        for (int i = 0; i < shops.Length && wanted > 0; i++)
        {
            if (shops[i] != workshop && sim.Content.Get(values[i].Recipe) is RecipeDef other && WorkshopRules.OutputOf(sim.Content, other) == output)
            {
                wanted -= WorkshopRules.SetsInHand(sim.Content, other, values[i].Buffer, Incoming(sim, world, shops[i], other));
            }
        }

        return Math.Max(0, wanted);
    }

    // Residents running a cycle at `workshop`, `except` not counted.
    private static int CountWorking(GameWorld world, EntityId workshop, EntityId except)
    {
        int count = 0;
        ReadOnlySpan<EntityId> owners = world.Jobs.Entities;
        Span<ResidentJob> jobs = world.Jobs.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            count += jobs[i] is { Kind: JobKind.Craft, Phase: JobPhase.Working } && jobs[i].Building == workshop && owners[i] != except ? 1 : 0;
        }

        return count;
    }

    // Inputs on their way to `workshop`, aligned with the recipe's inputs: the stock reserved by workers walking to a
    // source and the loads of workers carrying an input to it.
    private static int[] Incoming(Simulation sim, GameWorld world, EntityId workshop, RecipeDef recipe)
    {
        var incoming = new int[recipe.Inputs.Count];
        ReadOnlySpan<EntityId> owners = world.Jobs.Entities;
        Span<ResidentJob> jobs = world.Jobs.Values;
        for (int i = 0; i < owners.Length; i++)
        {
            ResidentJob j = jobs[i];
            if (j.Kind != JobKind.Craft || j.Building != workshop)
            {
                continue;
            }

            if (j.Phase == JobPhase.ToSource
                && world.Reservations.TryGet(owners[i], ReservationTarget.OfBuilding(ReservationLayer.Stock, j.Storage), out Reservation reserved))
            {
                AddIncoming(sim, recipe, incoming, reserved.Item, reserved.Amount);
            }
            else if (j.Phase == JobPhase.ToTarget && j.IsCarrying)
            {
                AddIncoming(sim, recipe, incoming, j.CarryItem, j.CarryCount);
            }
        }

        return incoming;
    }

    private static void AddIncoming(Simulation sim, RecipeDef recipe, int[] incoming, DefId item, int count)
    {
        int index = WorkshopRules.InputIndex(sim.Content, recipe, item);
        if (index >= 0)
        {
            incoming[index] += count;
        }
    }

    // A recipe for a specialist is worked only by a resident of that profession.
    private static bool MayCraft(Simulation sim, Resident resident, RecipeDef recipe) =>
        recipe.Specialist is not { } specialist || (sim.Content.TryGetId(specialist, out DefId profession) && resident.Profession == profession);

    // Work speed of a cycle at `workshop`: the recipe's skill, times the craft speed of the workshop's level (25.10.2026:
    // an upgrade makes the same recipes faster). Read every tick, so a cycle runs at the level the workshop has.
    private static int CraftSpeedPermille(Simulation sim, GameWorld world, Resident resident, EntityId workshop) =>
        CraftSpeedPermille(sim, resident, world.Buildings.Get(workshop), RecipeAt(sim, world, workshop));

    internal static int CraftSpeedPermille(Simulation sim, Resident resident, Building workshop, RecipeDef recipe) =>
        WorkshopRules.SpeedPermille(JobBoard.SkillSpeedPermille(sim, resident, SkillIndex(recipe.Skill)), WorkshopRules.SpeedPercentOf(sim.Content, workshop));

    private static int SkillIndex(string skill)
    {
        for (int i = 0; i < SkillNames.All.Count; i++)
        {
            if (string.Equals(SkillNames.All[i], skill, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private static RecipeDef RecipeAt(Simulation sim, GameWorld world, EntityId workshop) =>
        sim.Content.Get<RecipeDef>(world.Workshops.Get(workshop).Recipe);

    // An active workshop of the player's settlement where residents craft, with its component and recipe.
    private static bool TryGetWorkshop(Simulation sim, GameWorld world, EntityId entity, out Building building,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out WorkDef? work, out Workshop shop,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out RecipeDef? recipe)
    {
        shop = default;
        recipe = null;
        if (!TryGetWorkplace(sim, world, entity, JobKind.Craft, out building, out work) || !world.Workshops.TryGet(entity, out shop))
        {
            work = null;
            return false;
        }

        recipe = sim.Content.Get<RecipeDef>(shop.Recipe);
        return true;
    }

    // Checked every tick: the workshop still works, and a source storage can still be taken from.
    private static bool IsCraftTargetValid(Simulation sim, GameWorld world, ResidentJob job) =>
        TryGetWorkshop(sim, world, job.Building, out _, out _, out _, out _)
        && (job.Phase != JobPhase.ToSource || Storages.IsAvailableStorage(sim, job.Storage));

    // A saved craft job: a working workshop; walking to a source empty-handed, carrying an input to the workshop (or
    // going there empty-handed), or running a cycle with empty hands or a load of the output.
    private static bool IsCraftShapeValid(Simulation sim, GameWorld world, ResidentJob job)
    {
        if (!TryGetWorkshop(sim, world, job.Building, out _, out _, out _, out RecipeDef? recipe))
        {
            return false;
        }

        return job.Phase switch
        {
            JobPhase.ToSource => job.CarryCount == 0,
            JobPhase.ToTarget => job.CarryCount == 0 || WorkshopRules.IsInput(sim.Content, recipe, job.CarryItem),
            // Live play starts a cycle only while one more output fits; a save made with a larger carryCapacity may hold
            // more, and the worker delivers once the cycle ends (FinishCycle).
            JobPhase.Working => job.CarryCount == 0 || job.CarryItem == WorkshopRules.OutputOf(sim.Content, recipe),
            _ => false,
        };
    }

    // After the jobs are loaded: every workshop holds the input sets of the cycles running in it.
    private static void CheckRunningCycles(Simulation sim, GameWorld world, WorldState state)
    {
        ReadOnlySpan<EntityId> shops = world.Workshops.Entities;
        for (int i = 0; i < shops.Length; i++)
        {
            Workshop shop = world.Workshops.Get(shops[i]);
            int running = CountWorking(world, shops[i], EntityId.None);
            if (!WorkshopRules.HasInputSets(sim.Content, sim.Content.Get<RecipeDef>(shop.Recipe), shop.Buffer, running))
            {
                throw new ArgumentException($"Workshop {shops[i]} runs {running} cycles without their inputs.", nameof(state));
            }
        }
    }

    // A craft step: a source storage, the tile next to it, the input and how many to fetch; no source to run a cycle.
    private readonly record struct CraftStep(EntityId Source, int SourceGoal, DefId Item, int Amount);
}
