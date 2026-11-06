using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Determinism;
using Core.Entities;
using Core.Factions;
using Core.Jobs;
using Core.Raids;
using Core.Residents;
using Core.Sim;
using Core.Tests.Factions;
using Core.Tests.Jobs;
using static Core.Tests.War.CombatTestWorld;
using static Core.Tests.War.SiegeTestWorld;

namespace Core.Tests.War;

/// <summary>What the orcs bring: warriors, archers and wolf riders.</summary>
internal readonly record struct OrcGroup(int Warriors, int Archers, int Wolves = 0)
{
    public int Count => Warriors + Archers + Wolves;

    public override string ToString() => Wolves > 0 ? $"{Warriors}w+{Archers}a+{Wolves}r" : $"{Warriors}w+{Archers}a";
}

/// <summary>The defenders: guards (melee), archers, their skill, the forge level and whether the archers stand on a tower.</summary>
internal readonly record struct Garrison(int Guards, int Archers, int Skill, int Forge = 0, bool Tower = false)
{
    public int Count => Guards + Archers;

    public override string ToString() => $"{Guards}g+{Archers}a s{Skill} f{Forge}{(Tower ? " tower" : string.Empty)}";
}

/// <summary>How one fight ended.</summary>
/// <param name="DefendersLost">Defenders killed.</param>
/// <param name="Defenders">Defenders at the start.</param>
/// <param name="OrcsLost">Orcs killed.</param>
/// <param name="Orcs">Orcs at the start.</param>
/// <param name="HpLostPermille">Health the defenders lost (the dead count with all of theirs), in thousandths of their total.</param>
/// <param name="Ticks">Ticks the fight took.</param>
internal readonly record struct BattleOutcome(int DefendersLost, int Defenders, int OrcsLost, int Orcs, int HpLostPermille, long Ticks)
{
    /// <summary>The defenders won: the orcs lost at least half of their fighters (a raid retreats then) while a defender stood.</summary>
    public bool Won => OrcsLost * 1000 >= Orcs * 500 && DefendersLost < Defenders;

    public int LostPermille => Defenders == 0 ? 0 : DefendersLost * 1000 / Defenders;
}

/// <summary>
/// The guard balance stand (ADR 0014 «Баланс боя 25.10.2026», owner's complaint of 25.10.2026): fights of a garrison of the
/// player against orcs, measured over several rolls of the combat stream.
/// <list type="bullet">
/// <item><see cref="Field"/>: an open field, the defenders on posts with the alarm's stance «defend», the orcs walking at
/// them with a raid's objective; the fight ends when half of the orcs fell (a raid retreats then) or the defenders are gone.</item>
/// <item><see cref="Raid"/>: the real thing on the 512² test map: a village with a barracks whose guards are recruited for
/// swords and drill and patrol, archers on a tower next to it, and a test raid (the console's <c>raidtest</c>, the real
/// alarm and tactics of slice C3).</item>
/// </list>
/// </summary>
internal static class GuardBattle
{
    /// <summary>Combat draws skipped per roll before the fight.</summary>
    public const int DrawsPerSeed = 7;

    private static readonly int _melee = SkillNames.All.ToList().IndexOf("melee");
    private static readonly int _shooting = SkillNames.All.ToList().IndexOf("shooting");

    /// <summary>An open-field fight of <paramref name="garrison"/> against <paramref name="orcs"/> with the combat stream shifted by <paramref name="seed"/>.</summary>
    public static BattleOutcome Field(Garrison garrison, OrcGroup orcs, int seed) => Field(garrison, orcs, seed, null);

    /// <summary><see cref="Field(Garrison, OrcGroup, int)"/> with <paramref name="onStep"/> called after every tick (defenders, raiders).</summary>
    public static BattleOutcome Field(Garrison garrison, OrcGroup orcs, int seed, Action<Simulation, List<EntityId>, List<EntityId>>? onStep)
    {
        Simulation sim = NewSiege();
        Shift(sim, seed);
        GameWorld world = sim.World!;
        if (garrison.Forge > 0)
        {
            (int fx, int fy) = FlatArea(sim, 5, 5, level: false);
            Fort(sim, "forge", fx + 1, fy + 1, level: garrison.Forge);
        }

        (int x0, int y0) = FlatArea(sim, 11, 11, level: false);
        int cx = x0 + 5;
        int front = y0 + 6;
        var defenders = new List<EntityId>();
        for (int i = 0; i < garrison.Guards; i++)
        {
            defenders.Add(Defender(sim, "guard", garrison.Skill, cx - 3 + (i % 7), front - (i / 7), CombatStance.Defend));
        }

        for (int i = 0; i < garrison.Archers; i++)
        {
            defenders.Add(Defender(sim, "archer", garrison.Skill, cx - 3 + (i % 7), front - 2 - (i / 7), CombatStance.Hold));
        }

        var raiders = new List<EntityId>();
        string[] units = [.. Enumerable.Repeat("orc_warrior", orcs.Warriors), .. Enumerable.Repeat("wolf_rider", orcs.Wolves), .. Enumerable.Repeat("orc_archer", orcs.Archers)];
        for (int i = 0; i < units.Length; i++)
        {
            (int rx, int ry) = PassableNear(sim, cx - 3 + (i % 7), Math.Min(world.Size - 2, front + 12 + (i / 7)));
            raiders.Add(Spawn(sim, units[i], Orc, rx, ry));
        }

        int objective = Tile(sim, cx, front);
        foreach (EntityId raider in raiders)
        {
            Assert.True(CombatRules.SetOrder(sim, raider, new CombatOrder(CombatOrderKind.Objective, objective, EntityId.None, CombatStance.Aggressive, sim.Tick)));
        }

        Dictionary<EntityId, int> maxHp = MaxHp(sim, defenders);
        long start = sim.Tick;
        for (int i = 0; i < 6000; i++)
        {
            sim.Step();
            onStep?.Invoke(sim, defenders, raiders);
            int orcsLost = Lost(sim, raiders);
            if (orcsLost * 2 >= raiders.Count || Lost(sim, defenders) == defenders.Count)
            {
                break;
            }
        }

        return Outcome(sim, maxHp, Lost(sim, raiders), raiders.Count, sim.Tick - start);
    }

    /// <summary>
    /// The exchange of <paramref name="archers"/> archers of the player (skill 0, no forge) holding a line against
    /// <paramref name="orcs"/> walking at them, on a palisade (<paramref name="onWall"/>) or on the ground at the same tiles,
    /// with the combat stream shifted by <paramref name="seed"/>: the health the orcs lost (the dead with all of theirs) and the
    /// health the archers lost, after <paramref name="ticks"/> ticks or once one side is gone (wave 2, 03_plan §D п. 1).
    /// </summary>
    public static (long OrcsHpLost, long ArchersHpLost) Archers(int archers, OrcGroup orcs, int seed, bool onWall, int ticks = 1500)
    {
        Simulation sim = NewSiege();
        Shift(sim, seed);
        // The player's archers shoot the arrows of the storages (wave 3, К10): without them the stand compared 0 with 0 (B1, step 3a-4).
        CombatTestWorld.StockArrows(sim, 100);
        (int x0, int y0) = FlatArea(sim, 11, 11, level: false);
        int front = y0 + 6;
        if (onWall)
        {
            WallLine(sim, x0, x0 + 10, front);
        }

        var defenders = new List<EntityId>();
        for (int i = 0; i < archers; i++)
        {
            int x = x0 + 4 + i;
            EntityId archer = Soldier(sim, "archer", x, front);
            SetSkill(sim, archer, 0);
            Assert.True(CombatRules.SetOrder(sim, archer, new CombatOrder(CombatOrderKind.Hold, Tile(sim, x, front), EntityId.None, CombatStance.Hold, sim.Tick)));
            defenders.Add(archer);
        }

        GameWorld world = sim.World!;
        var raiders = new List<EntityId>();
        string[] units = [.. Enumerable.Repeat("orc_warrior", orcs.Warriors), .. Enumerable.Repeat("orc_archer", orcs.Archers)];
        for (int i = 0; i < units.Length; i++)
        {
            (int rx, int ry) = PassableNear(sim, x0 + 3 + (i % 5), Math.Min(world.Size - 2, front + 12 + (i / 5)));
            raiders.Add(Spawn(sim, units[i], Orc, rx, ry));
        }

        int objective = Tile(sim, x0 + 5, front + 1);
        foreach (EntityId raider in raiders)
        {
            Assert.True(CombatRules.SetOrder(sim, raider, new CombatOrder(CombatOrderKind.Objective, objective, EntityId.None, CombatStance.Aggressive, sim.Tick)));
        }

        Dictionary<EntityId, int> archerHp = MaxHp(sim, defenders);
        Dictionary<EntityId, int> orcHp = MaxHp(sim, raiders);
        for (int i = 0; i < ticks && Lost(sim, defenders) < defenders.Count && Lost(sim, raiders) < raiders.Count; i++)
        {
            sim.Step();
        }

        return (HpLost(sim, orcHp), HpLost(sim, archerHp));
    }

    // The health the fighters lost since the start (a dead one counts with all of its health).
    private static long HpLost(Simulation sim, Dictionary<EntityId, int> maxHp) =>
        maxHp.Sum(p => CombatRules.IsAlive(sim, p.Key) ? (long)Math.Max(0, p.Value - sim.World!.Combatants.Get(p.Key).Hp) : p.Value);

    /// <summary>
    /// A test raid of <paramref name="orcs"/> on a village of the 512² test map defended by <paramref name="garrison"/>
    /// (guards of a barracks, archers of a tower next to it), with the combat stream shifted by <paramref name="seed"/>.
    /// The soldiers drill and patrol for <paramref name="settleTicks"/> before the raid comes; the raid comes like the console's
    /// <c>raidtest</c>: announced (the alarm) <c>testRaid.warningTicks</c> before its fighters appear 40 tiles away.
    /// </summary>
    public static BattleOutcome Raid(Garrison garrison, OrcGroup orcs, int seed, int settleTicks = 1200) => Raid(garrison, orcs, seed, null, settleTicks);

    /// <summary><see cref="Raid(Garrison, OrcGroup, int, int)"/> with <paramref name="onStep"/> called after every tick of the fight (defenders, raiders).</summary>
    public static BattleOutcome Raid(Garrison garrison, OrcGroup orcs, int seed, Action<Simulation, List<EntityId>, List<EntityId>>? onStep, int settleTicks = 1200)
    {
        Simulation sim = FactionTestWorld.NewRealGame();
        GameWorld world = sim.World!;
        Buildings.BuildingTestWorld.Build(sim, "campfire");
        EntityId storage = Buildings.BuildingTestWorld.Build(sim, "storage");
        Buildings.BuildingTestWorld.Build(sim, "house");
        Buildings.BuildingTestWorld.Build(sim, "house");
        JobTestWorld.Fill(sim, storage, "berries", 300);
        Village(sim);
        EntityId barracks = Buildings.BuildingTestWorld.Build(sim, "barracks");
        if (garrison.Forge > 0)
        {
            (int fx, int fy) = FlatArea(sim, 5, 5, level: false);
            Fort(sim, "forge", fx + 1, fy + 1, level: garrison.Forge);
        }

        var defenders = new List<EntityId>();
        if (garrison.Archers > 0)
        {
            EntityId tower = garrison.Tower ? Buildings.BuildingTestWorld.Build(sim, "tower", minDistance: 3) : EntityId.None;
            ArmBows(sim, garrison.Archers);

            // The archers shoot the storages' arrows (wave 3, К10): without boards in the storage the tower's two archers never shot,
            // and the stand measured four guards alone (step 3a-4, like B1 of the archers' stand).
            StockArrows(sim, 100);
            for (int i = 0; i < garrison.Archers; i++)
            {
                EntityId recruit = JobTestWorld.Spawn(sim, "farmer");
                Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, recruit, "archer")).Result);
                if (tower != EntityId.None)
                {
                    Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new AssignWorkerCommand(tower, 1)).Result);
                }

                defenders.Add(recruit);
            }
        }

        Arm(sim, garrison.Guards);
        for (int i = 0; i < garrison.Guards; i++)
        {
            EntityId recruit = JobTestWorld.Spawn(sim, "farmer");
            Assert.Equal(BuildResult.Ok, Buildings.BuildingTestWorld.Order(sim, new RecruitSoldierCommand(barracks, recruit, "guard")).Result);
            defenders.Add(recruit);
        }

        for (int i = 0; i < settleTicks; i++)
        {
            sim.Step();
        }

        foreach (EntityId d in defenders)
        {
            SetSkill(sim, d, garrison.Skill);
        }

        Shift(sim, seed);
        List<PartyUnitCount> composition = [];
        AddUnit(sim, composition, "orc_warrior", orcs.Warriors);
        AddUnit(sim, composition, "orc_archer", orcs.Archers);
        AddUnit(sim, composition, "wolf_rider", orcs.Wolves);
        composition.Sort((a, b) => a.Unit.Value.CompareTo(b.Unit.Value));
        Assert.True(RaidParty.TryLaunchTest(sim, world, Orc, composition, null, out PartyRecord? party, out string? reason), reason);

        // Launched between two ticks (the console's command runs inside one, before the factions system): the warning and
        // the arrival come one tick later.
        world.Factions.PartiesList[0] = party = party! with { WarnTick = party.WarnTick + 1, ArriveTick = party.ArriveTick + 1 };
        while (world.Factions.Parties[0].State == PartyState.Marching)
        {
            sim.Step(); // the test raid's warning time (raids.json testRaid.warningTicks)
        }

        List<EntityId> raiders = RaidTactics.MembersOf(world, party.Id);
        Assert.Equal(orcs.Count, raiders.Count);
        Dictionary<EntityId, int> maxHp = MaxHp(sim, defenders);
        long start = sim.Tick;
        // Raiders that walk off the map are gone too: the killed ones are counted from the events, tick by tick.
        var killed = new HashSet<EntityId>();
        long seen = -1;
        for (int i = 0; i < 20_000 && world.Factions.Parties.Count > 0 && world.Factions.Parties[0].State != PartyState.Returning; i++)
        {
            sim.Step();
            onStep?.Invoke(sim, defenders, raiders);
            foreach (CombatEvent e in world.CombatEvents)
            {
                if (e.Sequence > seen && e.Kind == CombatEventKind.EnemyKilled && raiders.Contains(e.Subject))
                {
                    killed.Add(e.Subject);
                }
            }

            seen = world.CombatEvents.Count > 0 ? world.CombatEvents[^1].Sequence : seen;
        }

        return Outcome(sim, maxHp, killed.Count, raiders.Count, sim.Tick - start);
    }

    /// <summary>
    /// The duel of one fighter of the player (<paramref name="player"/> at weapon <paramref name="tier"/> and fighting skill
    /// <paramref name="skill"/>) against one <paramref name="enemy"/>: the seconds the enemy needs to kill it over the seconds
    /// it needs to kill the enemy (above 1: the player's fighter wins), from the mean damage of a blow over the uniform roll.
    /// </summary>
    public static double Duel(ContentCatalog content, string player, int tier, int skill, string enemy)
    {
        (int hp, int attack, int defense, int min, int max, int cooldown) p = Stats(content, player, tier);
        p.attack += skill / content.Combat.SkillDivisor;
        (int hp, int attack, int defense, int min, int max, int cooldown) e = Stats(content, enemy, 0);
        double deals = Dps(content, p.attack, e.defense, p.min, p.max, p.cooldown);
        double takes = Dps(content, e.attack, p.defense, e.min, e.max, e.cooldown);
        return p.hp / takes / (e.hp / deals);
    }

    private static (int Hp, int Attack, int Defense, int Min, int Max, int Cooldown) Stats(ContentCatalog content, string unitId, int tier)
    {
        UnitDef unit = content.Get<UnitDef>(content.TryGetId(unitId, out DefId id) ? id : throw new KeyNotFoundException(unitId));
        (int attack, int min, int max) = (unit.Attack, unit.DamageMin, unit.DamageMax);
        if (unit.Weapon is { } w && content.TryGet(w, out WeaponDef weapon))
        {
            WeaponTierDef t = weapon.Tiers[unit.WeaponTier ?? tier];
            (min, max, attack) = (t.DamageMin, t.DamageMax, attack + t.AttackBonus);
        }

        return (unit.Hp, attack, unit.Defense, min, max, unit.CooldownTicks);
    }

    private static double Dps(ContentCatalog content, int attack, int defense, int min, int max, int cooldown)
    {
        double sum = 0;
        for (int roll = min; roll <= max; roll++)
        {
            sum += DamageFormula.Damage(content.Combat, roll, attack, defense);
        }

        return sum / (max - min + 1) * content.Time.TicksPerSecond / cooldown;
    }

    /// <summary>A summary of <paramref name="outcomes"/>: wins, defenders lost, orcs lost and health lost on average.</summary>
    public static string Summary(IReadOnlyList<BattleOutcome> outcomes) =>
        $"wins {outcomes.Count(o => o.Won)}/{outcomes.Count}, defenders lost {outcomes.Average(o => o.DefendersLost):F1}/{outcomes[0].Defenders} "
        + $"({MeanLost(outcomes)}‰), orcs lost {outcomes.Average(o => o.OrcsLost):F1}/{outcomes[0].Orcs}, hp lost {(int)outcomes.Average(o => o.HpLostPermille)}‰, "
        + $"{(int)outcomes.Average(o => o.Ticks)} ticks";

    public static int MeanLost(IReadOnlyList<BattleOutcome> outcomes) => (int)outcomes.Average(o => o.LostPermille);

    public static int Wins(IReadOnlyList<BattleOutcome> outcomes) => outcomes.Count(o => o.Won);

    private static void Shift(Simulation sim, int seed)
    {
        Xoshiro256StarStar combat = sim.Rng[RngStreamId.Combat];
        for (int i = 0; i < seed * DrawsPerSeed; i++)
        {
            combat.NextUInt64();
        }
    }

    private static EntityId Defender(Simulation sim, string profession, int skill, int x, int y, CombatStance stance)
    {
        (int px, int py) = PassableNear(sim, x, y);
        EntityId fighter = Soldier(sim, profession, px, py);
        SetSkill(sim, fighter, skill);
        Assert.True(CombatRules.SetOrder(sim, fighter, new CombatOrder(CombatOrderKind.Hold, Tile(sim, px, py), EntityId.None, stance, sim.Tick)));
        return fighter;
    }

    private static void SetSkill(Simulation sim, EntityId resident, int skill)
    {
        ref Resident r = ref sim.World!.Residents.Get(resident);
        r = r with { Skills = r.Skills.With(_melee, skill).With(_shooting, skill) };
    }

    private static void AddUnit(Simulation sim, List<PartyUnitCount> composition, string unit, int count)
    {
        if (count > 0)
        {
            composition.Add(new PartyUnitCount(Id(sim, unit), count));
        }
    }

    private static int Lost(Simulation sim, List<EntityId> fighters) => fighters.Count(f => !CombatRules.IsAlive(sim, f));

    // The full health of every defender, taken before the fight (a fallen resident's entity is gone afterwards).
    private static Dictionary<EntityId, int> MaxHp(Simulation sim, List<EntityId> defenders) =>
        defenders.ToDictionary(d => d, d => sim.Content.Get<UnitDef>(sim.World!.Combatants.Get(d).Unit).Hp);

    private static BattleOutcome Outcome(Simulation sim, Dictionary<EntityId, int> maxHp, int orcsLost, int orcs, long ticks)
    {
        long total = 0;
        long lost = 0;
        int fallen = 0;
        foreach ((EntityId d, int max) in maxHp)
        {
            total += max;
            bool alive = CombatRules.IsAlive(sim, d);
            fallen += alive ? 0 : 1;
            lost += alive ? Math.Max(0, max - sim.World!.Combatants.Get(d).Hp) : max;
        }

        return new BattleOutcome(fallen, maxHp.Count, orcsLost, orcs, total == 0 ? 0 : (int)(lost * 1000 / total), ticks);
    }
}
