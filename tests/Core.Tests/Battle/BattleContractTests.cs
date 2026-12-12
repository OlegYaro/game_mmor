using Core.Battle;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Heroes;

namespace Core.Tests.Battle;

/// <summary>
/// The contract of the battle theatre (iteration 2, Б21, step 3a-0, 03_combat_design §17.4): the shapes of <see cref="BattleSetup"/>
/// and <see cref="BattleResult"/>, their enums (append only) and the port <see cref="IBattleCity"/>, implemented here by a recording
/// fake as the battle arena of step 3a-6 will.
/// </summary>
public sealed class BattleContractTests
{
    private static EntityId Gate => new(7, 0);

    private static EntityId Raider => new(9, 1);

    private static EntityId Storage => new(3, 0);

    private static BattleSetup Setup(IReadOnlyList<EntityId> fortifications) =>
        new(1, BattleKind.Defense, 1200, 5000, 30, 25, 4800, 1, 0, BattleSetup.None, 4, [2, 3], [1], fortifications, [], 6, 120, 90, -1, 300);

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void ASetupHoldsItsReferencesAndStartingNumbers()
    {
        EntityId[] fortifications = [Gate];
        BattleSetup setup = Setup(fortifications);

        Assert.Equal((1, BattleKind.Defense, 1200L), (setup.Id, setup.Kind, setup.StartTick));
        Assert.Equal((5000, 30, 25, 4800), (setup.CenterTile, setup.HalfWidth, setup.HalfHeight, setup.EntryTile));
        Assert.Equal((1, 0, -1, 4), (setup.AttackerFaction, setup.DefenderFaction, setup.Settlement, setup.Party));
        Assert.Equal([2, 3], setup.AttackerSquads);
        Assert.Equal([Gate], setup.Fortifications);
        Assert.Empty(setup.Engines);
        Assert.Equal((6, 120, 90, -1, 300), (setup.MilitiaCap, setup.AttackerPower, setup.DefenderPower, setup.AttackerIntelAge, setup.DefenderIntelAge));
        Assert.True(setup.AtPlayerCity);
        Assert.False((setup with { Kind = BattleKind.Assault, Settlement = 12 }).AtPlayerCity);

        // A record: the same lists make an equal setup, a changed number does not.
        Assert.Equal(setup, Setup(fortifications) with { AttackerSquads = setup.AttackerSquads, DefenderSquads = setup.DefenderSquads, Engines = setup.Engines });
        Assert.NotEqual(setup, setup with { DefenderPower = 91 });
        Assert.Equal([0, 1, 2], Enum.GetValues<BattleKind>().Select(k => (int)k));
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void AResultListsWhatHappenedAndWhoWon()
    {
        DefId sword = new(5);
        BattleResult result = new(
            1, BattleOutcome.Held, 3400,
            [new Casualty(Raider, new DefId(40), BattleSide.Attacker, string.Empty, HitKind.Arrow)],
            [new EntityId(11, 0)],
            [new CaptiveMove(new EntityId(12, 0), 1, 0)],
            [new StackMove(Storage, Raider, sword, 1), new StackMove(Raider, Storage, sword, 1)],
            [new BuildingDamage(Gate, 400, 120, false, false)],
            [new EngineFate(new EntityId(13, 0), new DefId(41), BattleSide.Attacker, EngineFateKind.Captured)],
            [new ItemSpend(new DefId(6), 3)],
            15,
            [new RelationDelta(1, -5, "raid_repelled")],
            0,
            -50,
            ["morale.losses"]);

        Assert.Equal((BattleOutcome.Held, 3400L, 15, 0, -50), (result.Outcome, result.EndTick, result.Fame, result.Might, result.Adapt));
        Assert.Equal(HitKind.Arrow, Assert.Single(result.Fallen).Cause);
        Assert.Equal(2, result.Loot.Count);
        Assert.Equal(280, result.Damage[0].HpBefore - result.Damage[0].HpAfter);
        Assert.Equal(EngineFateKind.Captured, result.Engines[0].Fate);
        Assert.False(result.AttackersWon);
        Assert.True((result with { Outcome = BattleOutcome.Taken }).AttackersWon);
        Assert.True((result with { Outcome = BattleOutcome.DefendersRouted }).AttackersWon);
        Assert.False((result with { Outcome = BattleOutcome.TimeOut }).AttackersWon);

        // The parts are values: equal fields, equal parts and hashes.
        Assert.Equal(new Casualty(Raider, new DefId(40), BattleSide.Attacker, string.Empty, HitKind.Arrow), result.Fallen[0]);
        Assert.Equal(new BuildingDamage(Gate, 400, 120, false, false).GetHashCode(), result.Damage[0].GetHashCode());
        Assert.NotEqual(new StackMove(Storage, Raider, sword, 1), new StackMove(Storage, Raider, sword, 2));
        Assert.Equal(new RelationDelta(1, -5, "raid_repelled"), result.Relations[0]);
        Assert.Equal(new ItemSpend(new DefId(6), 3), result.Spent[0]);
        Assert.Equal(new CaptiveMove(new EntityId(12, 0), 1, 0), result.Captives[0]);

        Assert.Equal([0, 1, 2, 3, 4, 5], Enum.GetValues<BattleOutcome>().Select(o => (int)o));
        Assert.Equal([0, 1], Enum.GetValues<BattleSide>().Select(s => (int)s));
        Assert.Equal([0, 1, 2], Enum.GetValues<EngineFateKind>().Select(f => (int)f));
    }

    [Fact]
    [Trait("Req", "FR-COMBAT")]
    public void ThePortIsTheOneWayIntoTheCity()
    {
        RecordingCity city = new();
        IBattleCity port = city;

        Assert.True(port.TryTakeLoot(Raider, Storage, out ItemSlot taken));
        port.ReturnLoot(Storage, taken);
        Assert.Equal(20, port.TakeGold(Raider, 20));
        Assert.Equal(4, port.TakeSupplies(new DefId(8), 4));
        port.Shelter(true);
        IReadOnlyList<EntityId> militia = port.DraftMilitia(2);
        port.ReleaseMilitia(militia);
        port.DamageBuilding(Gate, 12, HitKind.Ram);

        Assert.Equal(
            ["loot 3", "return 3 x2", "gold 20", "supplies 4", "shelter True", "draft 2", "release 2", "damage 7 12 Ram"],
            city.Ledger);
    }

    // A fake port: every call writes a line, as the theatre's ledger will.
    private sealed class RecordingCity : IBattleCity
    {
        public List<string> Ledger { get; } = [];

        public bool TryTakeLoot(EntityId raider, EntityId storage, out ItemSlot taken)
        {
            taken = new ItemSlot(new DefId(5), 2);
            Ledger.Add($"loot {storage.Index}");
            return true;
        }

        public int ReturnLoot(EntityId storage, ItemSlot stack)
        {
            Ledger.Add($"return {storage.Index} x{stack.Count}");
            return stack.Count;
        }

        public int Deliver(DefId item, int count)
        {
            Ledger.Add($"deliver {count}");
            return count;
        }

        public int DeliverGold(int gold)
        {
            Ledger.Add($"deliver gold {gold}");
            return gold;
        }

        public int ReturnSupplies(DefId item, int count)
        {
            Ledger.Add($"supplies back {count}");
            return count;
        }

        public string NameOf(EntityId entity) => string.Empty;

        public bool IsResident(EntityId entity) => false;

        public bool IsCalledToArms(EntityId entity) => false;

        public bool IsAway(EntityId entity) => false;

        public EntityId HomeBarracksOf(EntityId entity) => EntityId.None;

        public bool IsSoldierInDebt(EntityId entity) => false;

        public bool IsStorage(EntityId building) => false;

        public bool IsField(EntityId building) => false;

        public int TakeGold(EntityId raider, int wanted)
        {
            Ledger.Add($"gold {wanted}");
            return wanted;
        }

        public int TakeSupplies(DefId item, int wanted)
        {
            Ledger.Add($"supplies {wanted}");
            return wanted;
        }

        public void Shelter(bool sheltered) => Ledger.Add($"shelter {sheltered}");

        public IReadOnlyList<EntityId> DraftMilitia(int count)
        {
            Ledger.Add($"draft {count}");
            return Enumerable.Range(20, count).Select(i => new EntityId(i, 0)).ToArray();
        }

        public void ReleaseMilitia(IReadOnlyList<EntityId> members) => Ledger.Add($"release {members.Count}");

        public void DamageBuilding(EntityId building, int amount, HitKind cause) => Ledger.Add($"damage {building.Index} {amount} {cause}");
    }
}
