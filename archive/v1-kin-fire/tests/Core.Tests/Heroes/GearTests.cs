using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Heroes;
using Core.Sim;
using Core.Tests.Jobs;
using Core.Tests.Sim;
using static Core.Tests.Heroes.HeroTestWorld;

namespace Core.Tests.Heroes;

/// <summary>
/// The hero's gear (wave 5a, MOT-009, CON-015, AP11; ADR 0026): nine slots and the armory; a piece is worn at once when its slot is
/// empty or it is better, else it goes to the armory; a piece owned already is gold; the player swaps by hand; a repelled raid leaves
/// a trophy; gear adds to the hero's stats.
/// </summary>
public sealed class GearTests
{
    private static DefId Id(Simulation sim, string id) => sim.Content.TryGetId(id, out DefId found) ? found : throw new KeyNotFoundException(id);

    private static int SlotOf(Simulation sim, string slot) => sim.Content.Hero.EquipmentSlots.ToList().IndexOf(slot);

    [Fact]
    [Trait("Req", "FR-HERO-04")]
    public void TheGearDataFillsTheNineSlotsAndEveryPieceCanBeFound()
    {
        ContentCatalog content = SimTestData.Real;
        Assert.Equal(["amulet", "body", "hands", "head", "legs", "ring", "shield", "weapon"], content.Gear.Select(g => g.Slot).Distinct().Order(StringComparer.Ordinal));
        Assert.InRange(content.Gear.Count, 10, 15);

        // Step 2, wave 2.2 (CUT-09): no forge, so every piece comes from a chest or ruins, a place of power or a trophy.
        HashSet<string> sources = [.. content.Loot.Tables.SelectMany(t => t.Items).Select(i => i.Item), .. content.Chief.Trophies];
        sources.UnionWith(content.Loot.Lairs?.Kinds.Select(k => k.Cache.Gear).OfType<string>() ?? []);
        Assert.All(content.Gear, g => Assert.Contains(g.Id, sources));
        Assert.All(content.Chief.Trophies, t => Assert.Contains(content.Gear, g => g.Id == t));
        Assert.True(GearSlots.Fits("ring", "ring1") && GearSlots.Fits("ring", "ring2") && GearSlots.Fits("head", "head"));
        Assert.False(GearSlots.Fits("ring", "amulet"));
        GearDef sword = content.Gear.Single(g => g.Id == "gear_chief_sword");
        Assert.Equal(4L * content.Chief.GearScore.Attack, sword.ScoreBy(content.Chief.GearScore));
    }

    [Fact]
    [Trait("Req", "FR-HERO-04")]
    public void APieceIsWornWhenBetterElseGoesToTheArmoryAndAPieceOwnedIsGold()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        int weapon = SlotOf(sim, "weapon");
        GearRules.Give(sim, Id(sim, "gear_boar_spear"), "chest");
        Assert.Equal("gear_boar_spear", GearRules.WornIn(sim, weapon)!.Id);
        GearRules.Give(sim, Id(sim, "gear_chief_sword"), "ruins");
        Assert.Equal("gear_chief_sword", GearRules.WornIn(sim, weapon)!.Id);
        Assert.Equal([Id(sim, "gear_boar_spear")], world.Chief.Armory);
        GearRules.Give(sim, Id(sim, "gear_orc_cleaver"), "trophy"); // worse than the sword: to the armory
        Assert.Equal("gear_chief_sword", GearRules.WornIn(sim, weapon)!.Id);
        Assert.Equal(2, world.Chief.Armory.Count);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.GearFound && e.Name == "gear_orc_cleaver" && e.Amount == 0);

        // Two rings fill both ring slots; a third, owned already, is gold for the treasury.
        GearRules.Give(sim, Id(sim, "gear_silver_ring"), "chest");
        GearRules.Give(sim, Id(sim, "gear_seal_ring"), "ruins");
        Assert.Equal(("gear_silver_ring", "gear_seal_ring"), (GearRules.WornIn(sim, SlotOf(sim, "ring1"))!.Id, GearRules.WornIn(sim, SlotOf(sim, "ring2"))!.Id));
        int gold = world.Treasury;
        GearRules.Give(sim, Id(sim, "gear_silver_ring"), "chest");
        Assert.Equal(gold + sim.Content.Chief.DuplicateGearGold, world.Treasury);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.GearDuplicate && e.Name == "gear_silver_ring");
        Assert.False(GearRules.TryGive(sim, "wood", "chest"));
        Assert.Null(GearRules.WornIn(sim, 99));
    }

    [Fact]
    [Trait("Req", "FR-HERO-04")]
    [Trait("Req", "FR-HERO-05")]
    public void GearAddsToTheHerosStatsAndAHandSwapKeepsTheHealthInBounds()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        EntityId hero = Hero(sim);
        FighterStats bare = WeaponTiers.StatsOf(sim, hero, world.Combatants.Get(hero), 1);
        int maxHp = Combatants.MaxHp(sim, hero);
        foreach (string gear in new[] { "gear_chief_sword", "gear_mail_shirt", "gear_road_boots", "gear_fur_hat" })
        {
            GearRules.Give(sim, Id(sim, gear), "test");
        }

        FighterStats geared = WeaponTiers.StatsOf(sim, hero, world.Combatants.Get(hero), 1);
        Assert.Equal((bare.Attack + 4, bare.Defense + 5), (geared.Attack, geared.Defense));
        Assert.Equal(maxHp + 25, Combatants.MaxHp(sim, hero));
        Assert.Equal(new HeroBonus(4, 5, 25, 2, 150), ChiefRules.Bonus(sim));

        // Full health with the mail shirt; it comes off by hand: the health falls to the new maximum.
        ref Combatant c = ref world.Combatants.Get(hero);
        c = c with { Hp = maxHp + 25 };
        int body = SlotOf(sim, "body");
        sim.Enqueue(new UnequipGearCommand(body));
        sim.Step();
        Assert.Null(GearRules.WornIn(sim, body));
        Assert.Contains(Id(sim, "gear_mail_shirt"), world.Chief.Armory);
        Assert.Equal(maxHp, world.Combatants.Get(hero).Hp);

        // And back on; a piece cannot go where it does not fit, nor one not in the armory.
        sim.Enqueue(new EquipGearCommand("gear_mail_shirt", SlotOf(sim, "head")));
        sim.Enqueue(new EquipGearCommand("gear_orc_fang", body));
        sim.Enqueue(new UnequipGearCommand(SlotOf(sim, "shield")));
        sim.Step();
        Assert.Equal(3, world.ChiefEvents.Count(e => e.Kind == ChiefEventKind.Refused));
        sim.Enqueue(new EquipGearCommand("gear_mail_shirt", body));
        sim.Step();
        Assert.Equal("gear_mail_shirt", GearRules.WornIn(sim, body)!.Id);
        Assert.DoesNotContain(Id(sim, "gear_mail_shirt"), world.Chief.Armory);

        // Swapping a worn piece for one of the armory puts the worn one there.
        GearRules.Give(sim, Id(sim, "gear_wolf_cloak"), "test"); // worse: armory
        sim.Enqueue(new EquipGearCommand("gear_wolf_cloak", body));
        sim.Step();
        Assert.Equal("gear_wolf_cloak", GearRules.WornIn(sim, body)!.Id);
        Assert.Contains(Id(sim, "gear_mail_shirt"), world.Chief.Armory);
    }

    [Fact]
    [Trait("Req", "FR-HERO-04")]
    [Trait("Req", "FR-NPC-14")]
    public void APieceFoundWithoutAForgeIsWornAtOnceAndOneClickSwapsItBack()
    {
        // Step 2, wave 2.2 (CUT-09): the forge makes no gear any more; a piece from a chest, ruins, a place or a trophy is worn at once
        // without a forge or a smith, and the player swaps it with one command.
        (Simulation sim, _) = JobTestWorld.NewSettlement(SimTestData.Real);
        GameWorld world = sim.World!;
        Assert.DoesNotContain(world.Buildings.Values.ToArray(), b => sim.Content.Get(b.Def).Id == sim.Content.Combat.ForgeBuilding);
        int head = SlotOf(sim, "head");
        Assert.True(GearRules.TryGive(sim, "gear_iron_helm", "ruins"));
        Assert.Equal("gear_iron_helm", GearRules.WornIn(sim, head)!.Id);
        Assert.Contains(world.ChiefEvents, e => e.Kind == ChiefEventKind.GearFound && e.Name == "gear_iron_helm" && e.Reason == "ruins" && e.Amount == 1);

        GearRules.Give(sim, Id(sim, "gear_fur_hat"), "chest"); // worse: the armory
        sim.Enqueue(new EquipGearCommand("gear_fur_hat", head));
        sim.Step();
        Assert.Equal("gear_fur_hat", GearRules.WornIn(sim, head)!.Id);
        Assert.Equal([Id(sim, "gear_iron_helm")], world.Chief.Armory);
    }

    [Fact]
    [Trait("Req", "FR-HERO-04")]
    [Trait("Req", "FR-WAR-05")]
    public void EachRepelledRaidLeavesTheNextTrophyUntilThereAreNoMore()
    {
        Simulation sim = NewGame();
        IReadOnlyList<string> trophies = sim.Content.Chief.Trophies;
        for (int i = 0; i < trophies.Count + 1; i++)
        {
            GearRules.GiveTrophy(sim);
        }

        Assert.Equal(trophies.Count, sim.World!.Chief.TrophiesGiven);
        Assert.All(trophies, t => Assert.True(GearRules.Owns(sim, Id(sim, t))));
        Assert.Equal(trophies.Count, sim.World.ChiefEvents.Count(e => e.Kind == ChiefEventKind.GearFound && e.Reason == "trophy"));
    }

    [Fact]
    [Trait("Req", "FR-HERO-04")]
    [Trait("Req", "FR-WORLD-07")]
    public void AChestsGearGoesToTheHeroNotTheStoragesAndOpeningIsFame()
    {
        Simulation sim = NewGame();
        GameWorld world = sim.World!;
        LootTableDef table = sim.Content.Loot.TableOf("chest")!;
        Core.Loot.LootRules.Grant(sim, world, Hero(sim), [("gear_fur_hat", 1), ("ingot", 2)], "chest", 1, 1);
        Assert.Equal("gear_fur_hat", GearRules.WornIn(sim, SlotOf(sim, "head"))!.Id);
        Assert.Equal(0, InventoryOf(sim).Count(Id(sim, "gear_fur_hat")));
        Assert.Equal(2, InventoryOf(sim).Count(Id(sim, "ingot")));
        Assert.Contains(table.Items, i => sim.Content.Gear.Any(g => g.Id == i.Item));
    }
}
