using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Factions;
using Core.Jobs;
using Core.Sim;
using Core.Tests.Buildings;
using Core.Tests.Sim;
using Core.Trade;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Jobs;

/// <summary>
/// The specialists' work (wave 4, ECO-039, ECO-040, ECO-046, SIM-007, ADR 0025): the smith at the forge lets its level raise the
/// weapon tier, the healer walks to the wounded and treats them; the hunter and the armorer are hidden; poaching is cheaper
/// than hiring and costs the relation.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class SpecialistWorkTests
{
    private static SpecialistWorkDef Work => SimTestData.Real.Combat.Specialists!;

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    [Trait("Req", "FR-WAR-01")]
    public void AForgeAboveTheBaseTierArmsOnlyWithTheSmithAtIt()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        UnlockEraOf(sim, "forge");
        EntityId forge = Build(sim, "forge");
        Building built = world.Buildings.Get(forge);
        world.Buildings.Get(forge) = built with { Level = 3 };
        Assert.Equal((1, "blacksmith"), (Work.BaseTier, Work.Smith));
        Assert.Equal(Work.BaseTier, WeaponTiers.ForgeLevel(sim, Building.PlayerSettlement));

        // A craftsman at the forge does not change it; the status line says why.
        JobTestWorld.Spawn(sim, "craftsman");
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(forge, 1)).Result);
        JobTestWorld.Fill(sim, storage, "ingot", 4);
        sim.Enqueue(new SetWorkshopOrderCommand(forge, 1));
        sim.Step();
        Assert.Equal(Work.BaseTier, WeaponTiers.ForgeLevel(sim, Building.PlayerSettlement));
        Assert.Equal(new BuildingStatus(BuildingStatusKind.NoSmith, "blacksmith", Work.BaseTier), BuildingStatuses.Of(sim, forge));

        // The smith in the forge's crew (picked by the player) lifts the tier to the forge's level.
        EntityId craftsman = Assert.Single(WorkCrews.Of(world, forge));
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(forge, -1)).Result);
        EntityId smith = JobTestWorld.SpawnIdle(sim, "blacksmith");
        Assert.Contains(JobBoard.Candidates(sim, forge), c => c.Resident == smith);
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignResidentCommand(forge, smith)).Result);
        Assert.Equal([smith], WorkCrews.Of(world, forge));
        Assert.Equal("blacksmith", sim.Content.Get(world.Residents.Get(smith).Profession).Id); // a specialist keeps its trade
        Assert.Equal(3, WeaponTiers.ForgeLevel(sim, Building.PlayerSettlement));
        Assert.NotEqual(BuildingStatusKind.NoSmith, BuildingStatuses.Of(sim, forge).Kind);

        // The smith works the forge's recipe like its craftsman.
        HeroTestWorldSteps(sim, () => world.Ledger.Get(Core.Economy.LedgerFlow.Produced, JobTestWorld.Item(sim, "sword")) > 0, 20_000);

        // "−" lets it go (it stays a smith), and "+" takes it back before any laborer.
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(forge, -1)).Result);
        Assert.Equal(Work.BaseTier, WeaponTiers.ForgeLevel(sim, Building.PlayerSettlement));
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(forge, 1)).Result);
        Assert.Equal([smith], WorkCrews.Of(world, forge));
        Assert.NotEqual(craftsman, smith);
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    [Trait("Req", "FR-WAR-01")]
    public void TheHealerWalksToTheMostWoundedAndTreatsIt()
    {
        (Simulation sim, _) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        EntityId healer = JobTestWorld.SpawnIdle(sim, "healer");
        EntityId hurt = JobTestWorld.SpawnIdle(sim, "farmer");
        EntityId scratched = JobTestWorld.SpawnIdle(sim, "farmer");
        JobTestWorld.ForbidAllWork(sim, hurt);
        JobTestWorld.ForbidAllWork(sim, scratched);
        int max = Combatants.MaxHp(sim, hurt);
        ref Combatant a = ref world.Combatants.Get(hurt);
        a = a with { Hp = max / 4, LastDamageTick = 0 };
        ref Combatant b = ref world.Combatants.Get(scratched);
        b = b with { Hp = max * 3 / 4, LastDamageTick = 0 };
        sim.Step(sim.Content.Combat.HealDelayTicks + 1);
        Assert.True(Healing.IsHealer(sim, healer));
        Assert.True(Healing.IsWounded(sim, hurt));
        Assert.Equal(hurt, Healing.PatientOf(sim, healer));

        // It walks up to the most wounded and stands within reach.
        Core.Tests.Heroes.HeroTestWorld.StepUntil(sim, () =>
        {
            Position h = sim.Positions.Get(healer);
            Position p = sim.Positions.Get(hurt);
            return Math.Max(Math.Abs(h.TileX - p.TileX), Math.Abs(h.TileY - p.TileY)) <= Work.HealRangeTiles && !world.Movers.Get(healer).IsMoving;
        }, 3000);

        // At the next hour the patient regains its own share and the treatment on top of it.
        int hour = sim.Calendar.TicksPerDay / Calendar.HoursPerDay;
        int before = world.Combatants.Get(hurt).Hp;
        int own = CombatRules.HealPerHour(sim, hurt, world.Combatants.Get(hurt), max);
        sim.Step(hour - (int)(sim.Tick % hour));
        Assert.Equal(0, sim.Tick % hour);
        Assert.Equal(Math.Min(max, before + own + (max * Work.TreatPermillePerHour / 1000)), world.Combatants.Get(hurt).Hp);
        CombatEvent treated = world.CombatEvents.Last(e => e.Kind == CombatEventKind.Treated && e.Subject == hurt);
        Assert.Equal((healer, sim.Tick), (treated.Other, treated.Tick));

        // Nobody wounded: the healer parks like anyone; a healer does not treat itself.
        a = ref world.Combatants.Get(hurt);
        a = a with { Hp = max };
        b = ref world.Combatants.Get(scratched);
        b = b with { Hp = max };
        Assert.Equal(EntityId.None, Healing.PatientOf(sim, healer));
        Assert.Equal(0, Healing.TreatPerHour(sim, healer, max, [(healer, 0, 0)], out _));
    }

    [Fact]
    [Trait("Req", "FR-NPC-05")]
    public void TheHunterAndTheArmorerAreCutFromTheGame()
    {
        ContentCatalog content = SimTestData.Real;
        Assert.True(content.Professions.Single(p => p.Id == "hunter").Hidden);
        Assert.True(content.Professions.Single(p => p.Id == "armorer").Hidden);
        Assert.DoesNotContain(content.Trade.Specialists, s => s.Profession is "armorer" or "hunter");
        Assert.All(content.Loot.Lairs!.Captives, c => Assert.False(content.Professions.Single(p => p.Id == c).Hidden));

        (Simulation sim, _) = JobTestWorld.NewSettlement();
        EntityId farmer = JobTestWorld.SpawnIdle(sim, "farmer");
        Assert.NotNull(JobRules.ProfessionRefusal(sim, sim.World!, farmer, "hunter"));
        Assert.Null(JobRules.ProfessionRefusal(sim, sim.World!, farmer, "lumberjack"));
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    [Trait("Req", "FR-FAC-04")]
    public void PoachingIsCheaperThanHiringButCostsTheRelation()
    {
        TradeBalanceDef trade = SimTestData.Real.Trade;
        PoachingDef poaching = trade.Poaching!;
        TradeSpecialistDef blacksmith = trade.Specialists.Single(s => s.Profession == "blacksmith");
        var town = new SettlementRecord(2, 1, 0, 0, 0, 0, 0, SettlementState.Strategic, FactionTable.Never, AssaultMode.None, FactionTable.Never);
        foreach (int level in new[] { 0, 1, 2 })
        {
            int price = PoachRules.Price(poaching, blacksmith, town with { Level = level }, 0);
            Assert.Equal(blacksmith.Price * 70 / 100, price);
            Assert.True(price < trade.TownHirePrice(blacksmith) && price < trade.HirePrice(blacksmith));
        }

        Assert.Equal(blacksmith.Price * 70 / 100 * 150 / 100, PoachRules.Price(poaching, blacksmith, town, 2));
        Assert.True(SimTestData.Real.RelationModifiers.Single(r => r.Id == poaching.Reason).Delta < 0);
    }

    private static void HeroTestWorldSteps(Simulation sim, Func<bool> done, int limit) => Core.Tests.Heroes.HeroTestWorld.StepUntil(sim, done, limit);
}
