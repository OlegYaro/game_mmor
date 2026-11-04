using Core.Content;
using Core.Jobs;
using Core.Tests.Sim;
using Core.WorldGen;

namespace Core.Tests.Jobs;

/// <summary>Job types and work priorities (FR-NPC-06): names match the data, priorities pack into one word, professions give the defaults.</summary>
public sealed class JobKindTests
{
    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void JobTypeNamesAreTheDataNamesAndParseBack()
    {
        Assert.Equal(JobKinds.Count + 1, JobKinds.Names.Count);
        for (int k = 1; k <= JobKinds.Count; k++)
        {
            Assert.True(JobKinds.TryParse(JobKinds.Names[k], out JobKind kind));
            Assert.Equal((JobKind)k, kind);
            Assert.Equal(JobKinds.Names[k], JobKinds.NameOf(kind));
            Assert.Equal(JobKinds.IsWorkType(kind), JobTypes.IsValid(JobKinds.Names[k])); // the data names only the board's types
            Assert.Equal(JobKinds.IsWorkType(kind), JobKinds.TryParseWorkType(JobKinds.Names[k], out JobKind work));
            Assert.Equal(JobKinds.IsWorkType(kind) ? kind : JobKind.None, work);
        }

        Assert.False(JobKinds.TryParse("none", out _));
        Assert.False(JobKinds.TryParse(null, out _));
        // "haul" was format v4's name of deliver (renamed by the v4 -> v5 migration); since v16 it is the soldiers' haul, no board job.
        Assert.True(JobKinds.TryParse("haul", out JobKind haul));
        Assert.Equal(JobKind.Haul, haul);
        Assert.False(JobKinds.IsWorkType(JobKind.Haul));
        Assert.False(JobTypes.IsValid("haul"));
        Assert.Equal("deliver", JobKinds.NameOf(JobKind.Deliver));
        Assert.False(JobKinds.IsWorkType(JobKind.Deliver));
        Assert.False(JobKinds.IsWorkType(JobKind.None));
        Assert.Throws<ArgumentOutOfRangeException>(() => JobKinds.NameOf((JobKind)40));
        Assert.Equal(JobKinds.Count - 4, JobKinds.WorkTypes.Distinct().Count()); // not deliver, haul and the hands work (wave 1b)
        Assert.False(JobKinds.IsWorkType(JobKind.Build));
        Assert.False(JobKinds.IsWorkType(JobKind.Tidy));
        Assert.Equal(["build", "tidy"], new[] { JobKinds.NameOf(JobKind.Build), JobKinds.NameOf(JobKind.Tidy) });
        Assert.DoesNotContain(JobKind.Deliver, JobKinds.WorkTypes);
        Assert.DoesNotContain(JobKind.Haul, JobKinds.WorkTypes);
        Assert.Equal(JobKinds.WorkTypes, JobKinds.TierOrder);
        Assert.Equal([JobKind.Farm, JobKind.Craft, JobKind.Forage, JobKind.Chop, JobKind.Quarry, JobKind.Mine, JobKind.Plant, JobKind.Train], JobKinds.TierOrder); // food, then orders, then raw materials, soldiers last
        Assert.Equal("train", JobKinds.NameOf(JobKind.Train)); // 24.10.2026, format v11
        Assert.Equal(Enum.GetValues<JobPhase>().Length, JobKinds.PhaseNames.Count);
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void GatheringJobsMatchTheirNodesAndTheSkillComesFromTheProfessionThatListsTheJob()
    {
        Assert.Equal(JobKind.Chop, JobKinds.GatherJobFor(ResourceKind.Tree));
        Assert.Equal(JobKind.Quarry, JobKinds.GatherJobFor(ResourceKind.Stone));
        Assert.Equal(JobKind.Forage, JobKinds.GatherJobFor(ResourceKind.BerryBush));
        Assert.Equal(JobKind.None, JobKinds.GatherJobFor(ResourceKind.None));
        foreach (JobKind kind in new[] { JobKind.Chop, JobKind.Quarry, JobKind.Forage })
        {
            Assert.Equal(kind, JobKinds.GatherJobFor(JobKinds.ResourceOf(kind)));
            Assert.True(JobKinds.IsGathering(kind));
        }

        Assert.False(JobKinds.IsGathering(JobKind.Farm));
        Assert.Equal(ResourceKind.None, JobKinds.ResourceOf(JobKind.Deliver));

        ContentCatalog content = SimTestData.Real;
        List<string> skills = [.. SkillNames.All];
        Assert.Equal(-1, JobKinds.SkillOf(content, JobKind.Deliver)); // no profession lists it
        Assert.Equal(skills.IndexOf("mining"), JobKinds.SkillOf(content, JobKind.Quarry));
        Assert.Equal(skills.IndexOf("farming"), JobKinds.SkillOf(content, JobKind.Farm));
        Assert.Equal(skills.IndexOf("crafting"), JobKinds.SkillOf(content, JobKind.Craft)); // the craftsman's; a cycle uses its recipe's skill
        Assert.Equal(skills.IndexOf("mining"), JobKinds.SkillOf(content, JobKind.Mine)); // the miner's
        Assert.False(JobKinds.IsGathering(JobKind.Mine)); // a building job, not a node
        Assert.Equal("mine", JobKinds.NameOf(JobKind.Mine));
    }

    [Fact]
    [Trait("Req", "FR-NPC-06")]
    public void PrioritiesPackThreeBitsPerJobTypeAndProfessionsGiveOneToTheirJobs()
    {
        WorkPriorities priorities = default(WorkPriorities).With(JobKind.Farm, 4).With(JobKind.Chop, 2).With(JobKind.Chop, 3);

        Assert.Equal(3, priorities.Get(JobKind.Chop));
        Assert.Equal(4, priorities.Get(JobKind.Farm));
        Assert.Equal(0, priorities.Get(JobKind.Plant));
        Assert.Equal(0, priorities.Get(JobKind.Deliver));
        Assert.True(priorities.IsValid());
        Assert.False(new WorkPriorities(5 << 6).IsValid()); // plant = 5
        Assert.False(new WorkPriorities(1).IsValid()); // deliver = 1: deliver never has a priority
        Assert.Throws<ArgumentOutOfRangeException>(() => priorities.With(JobKind.Deliver, 1));
        Assert.True(new WorkPriorities(4 << 18).IsValid()); // craft = 4
        Assert.True(new WorkPriorities(4 << 21).IsValid()); // mine = 4
        Assert.True(new WorkPriorities(4 << 24).IsValid()); // train = 4, the last job type (24.10.2026)
        Assert.False(new WorkPriorities(1 << 27).IsValid()); // a bit past the last job type
        Assert.False(new WorkPriorities(-1).IsValid());
        Assert.Throws<ArgumentOutOfRangeException>(() => priorities.With(JobKind.Chop, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => priorities.With(JobKind.None, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => priorities.Get(JobKind.None));

        Assert.True(SimTestData.Real.TryGet("farmer", out ProfessionDef farmer));
        WorkPriorities defaults = WorkPriorities.ForProfession(farmer);
        Assert.Equal(1, defaults.Get(JobKind.Farm));
        Assert.Equal(1, defaults.Get(JobKind.Forage));
        Assert.Equal(0, defaults.Get(JobKind.Deliver)); // not a board job
        // Wave 1b (CTRL-005): no foreign work by default; a resident without work of its own does hands work.
        Assert.Equal(0, WorkPriorities.OtherWorkDefault);
        Assert.All(new[] { JobKind.Chop, JobKind.Plant, JobKind.Quarry, JobKind.Mine }, k => Assert.Equal(0, defaults.Get(k)));
        Assert.True(SimTestData.Real.TryGet("miner", out ProfessionDef miner));
        Assert.Equal(1, WorkPriorities.ForProfession(miner).Get(JobKind.Mine));

        // A profession without job types (a specialist too) has no board work at all (wave 1b): a laborer does hands work.
        Assert.True(SimTestData.Real.TryGet("blacksmith", out ProfessionDef smith));
        Assert.Empty(smith.JobTypes);
        WorkPriorities any = WorkPriorities.ForProfession(smith);
        Assert.All(JobKinds.TierOrder, k => Assert.Equal(0, any.Get(k)));
        Assert.Equal(0, any.Get(JobKind.Train)); // nobody trains as foreign work
        Assert.Equal(0, any.Get(JobKind.Farm)); // nobody but a farmer works a field
        Assert.True(SimTestData.Real.TryGet("lumberjack", out ProfessionDef lumberjack));
        Assert.True(SimTestData.Real.TryGet("stonemason", out ProfessionDef stonemason));
        foreach (ProfessionDef other in new[] { lumberjack, stonemason, miner })
        {
            WorkPriorities own = WorkPriorities.ForProfession(other);
            Assert.False(WorkPriorities.IsFarmer(other));
            Assert.False(WorkPriorities.Allows(other, JobKind.Farm));
            Assert.Equal(0, own.Get(JobKind.Farm));
            Assert.Equal(0, own.Get(JobKind.Forage)); // berries are hands work while the food is short (wave 1b)
        }

        Assert.True(WorkPriorities.IsFarmer(farmer));
        Assert.True(any.IsValid());
        Assert.Equal(0, defaults.Get(JobKind.Train));

        // A soldier's profession (it lists train, 24.10.2026) does nothing else.
        Assert.True(SimTestData.Real.TryGet("guard", out ProfessionDef guard));
        Assert.True(SimTestData.Real.TryGet("archer", out ProfessionDef archer));
        Assert.True(WorkPriorities.IsSoldier(guard));
        Assert.True(WorkPriorities.IsSoldier(archer));
        Assert.False(WorkPriorities.IsSoldier(farmer));
        foreach (ProfessionDef soldier in new[] { guard, archer })
        {
            WorkPriorities own = WorkPriorities.ForProfession(soldier);
            Assert.All(JobKinds.TierOrder, k => Assert.Equal(k == JobKind.Train ? 1 : 0, own.Get(k)));
        }
    }

    [Fact]
    [Trait("Req", "FR-ECO-01")]
    public void ItemCategoriesMapToFilterBitsAndUncategorizedItemsPassEveryFilter()
    {
        Assert.Equal(0b1111, ItemCategories.AllMask);
        Assert.Equal(1, ItemCategories.BitOf("resource"));
        Assert.Equal(8, ItemCategories.BitOf(ItemCategories.Currency));
        Assert.Equal(0, ItemCategories.BitOf(null));
        Assert.Equal(0, ItemCategories.BitOf("gems"));

        var filter = new Core.Economy.StorageFilter(ItemCategories.BitOf(ItemCategories.Food));
        Assert.True(filter.Allows(new ItemDef("bread", 10, 1, Category: "food", FoodValue: 1)));
        Assert.False(filter.Allows(new ItemDef("plank", 10, 1, Category: "material")));
        Assert.True(filter.Allows(new ItemDef("trinket", 10, 1)));
    }
}
