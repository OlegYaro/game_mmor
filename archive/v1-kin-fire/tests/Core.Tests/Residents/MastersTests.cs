using System.Text.Json.Nodes;
using Core.Buildings;
using Core.Combat;
using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Save;
using Core.Sim;
using Core.Tests.Buildings;
using Core.Tests.Content;
using Core.Tests.Jobs;
using static Core.Tests.Buildings.BuildingTestWorld;

namespace Core.Tests.Residents;

/// <summary>
/// The specialists learn in their building (step 2 wave 2.4б, CUT-13, row 11 of the step 2 plan, P-268; <see cref="Masters"/>): the
/// forge's worker becomes its blacksmith, a free laborer the healer at the barracks, one master per finished school, in
/// <see cref="ProfessionDef.LearnDays"/> days counted at the start of each day.
/// </summary>
[Collection(BuildingTestWorld.Collection)]
public sealed class MastersTests
{
    [Fact]
    [Trait("Req", "FR-NPC-14")]
    [Trait("Req", "FR-NPC-05")]
    public void TheForgesWorkerBecomesItsBlacksmithAndKeepsWorkingThere()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        JobTestWorld.Fill(sim, storage, "bread", 60);
        UnlockEraOf(sim, "forge");
        EntityId forge = Build(sim, "forge");
        EntityId worker = JobTestWorld.Spawn(sim, "craftsman");
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(forge, 1)).Result);
        Assert.Equal([worker], WorkCrews.Of(world, forge));
        int days = LearnDays(sim, "blacksmith");
        Assert.True(days >= 2, "the test watches the days in between");

        // Before the first morning the card names the apprentice on its first day.
        Assert.Equal(new SchoolView("blacksmith", false, worker, 1, days), Masters.SchoolOf(sim, forge));
        for (int day = 1; day < days; day++)
        {
            NextMorning(sim);
            Assert.Equal(("craftsman", day), (ProfessionOf(sim, worker), world.Residents.Get(worker).TrainCycles));
            Assert.Equal(new SchoolView("blacksmith", false, worker, day + 1, days), Masters.SchoolOf(sim, forge));
        }

        NextMorning(sim);
        Assert.Equal(("blacksmith", 0), (ProfessionOf(sim, worker), world.Residents.Get(worker).TrainCycles));
        Assert.Equal([worker], WorkCrews.Of(world, forge)); // it stays at the forge as its smith
        ResidentEvent learned = world.ResidentEvents.Last(e => e.Kind == ResidentEventKind.ProfessionChanged);
        Assert.Equal((worker, "blacksmith", "craftsman", ProfessionChange.Learned), (learned.Resident, learned.Profession, learned.FormerProfession, learned.Change));
        Assert.Equal(new SchoolView("blacksmith", true, EntityId.None, 0, days), Masters.SchoolOf(sim, forge));

        // One master per forge: nobody else learns, and the smith does the forge's work.
        EntityId laborer = JobTestWorld.SpawnIdle(sim, JobTestWorld.Laborer);
        NextMorning(sim);
        Assert.Equal((JobTestWorld.Laborer, 0), (ProfessionOf(sim, laborer), world.Residents.Get(laborer).TrainCycles));
        Assert.Equal(1, CountOf(sim, "blacksmith"));
        Assert.NotEqual(BuildingStatusKind.NoSmith, BuildingStatuses.Of(sim, forge).Kind);
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    public void WithoutAFinishedForgeNobodyLearns()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        JobTestWorld.Fill(sim, storage, "bread", 60);
        EntityId laborer = JobTestWorld.SpawnIdle(sim, JobTestWorld.Laborer);
        EntityId craftsman = JobTestWorld.SpawnIdle(sim, "craftsman");
        for (int day = 0; day < 3; day++)
        {
            NextMorning(sim);
        }

        Assert.Equal((0, 0), (sim.World!.Residents.Get(laborer).TrainCycles, sim.World.Residents.Get(craftsman).TrainCycles));
        Assert.Equal((0, 0), (CountOf(sim, "blacksmith"), CountOf(sim, "healer")));
        Assert.Null(Masters.SchoolOf(sim, storage)); // a storage teaches nothing
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    public void ASecondForgeTrainsASecondSmithFromAFreeLaborer()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        JobTestWorld.Fill(sim, storage, "bread", 80);
        UnlockEraOf(sim, "forge");
        EntityId first = Build(sim, "forge");
        EntityId second = Build(sim, "forge");
        EntityId worker = JobTestWorld.Spawn(sim, "craftsman");
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(first, 1)).Result);
        EntityId laborer = JobTestWorld.SpawnIdle(sim, JobTestWorld.Laborer);
        EntityId spare = JobTestWorld.SpawnIdle(sim, JobTestWorld.Laborer);

        // The crew's worker goes first, then the laborer of the lower entity (equal days and skill), one per missing master.
        (EntityId a, EntityId b) = Lower(laborer, spare) == laborer ? (laborer, spare) : (spare, laborer);
        world.Residents.Get(b) = world.Residents.Get(b) with { Skills = world.Residents.Get(a).Skills };
        Assert.Equal(worker, Masters.SchoolOf(sim, first)!.Apprentice);
        Assert.Equal(a, Masters.SchoolOf(sim, second)!.Apprentice);
        for (int day = 0; day < LearnDays(sim, "blacksmith"); day++)
        {
            NextMorning(sim);
        }

        Assert.Equal(("blacksmith", "blacksmith", JobTestWorld.Laborer), (ProfessionOf(sim, worker), ProfessionOf(sim, a), ProfessionOf(sim, b)));
        Assert.Equal(0, world.Residents.Get(b).TrainCycles);
        Assert.Equal(EntityId.None, WorkCrews.WorkplaceOf(world, a)); // a learned laborer has no crew to keep
        Assert.True(Masters.SchoolOf(sim, second)!.HasMaster);
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    [Trait("Req", "FR-WAR-01")]
    public void AFreeLaborerLearnsTheHealerAtTheBarracks()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        JobTestWorld.Fill(sim, storage, "bread", 60);
        UnlockEraOf(sim, "barracks");
        EntityId barracks = Build(sim, "barracks");
        EntityId laborer = JobTestWorld.SpawnIdle(sim, JobTestWorld.Laborer);
        int days = LearnDays(sim, "healer");
        Assert.Equal(new SchoolView("healer", false, laborer, 1, days), Masters.SchoolOf(sim, barracks));
        for (int day = 0; day < days; day++)
        {
            NextMorning(sim);
        }

        Assert.Equal("healer", ProfessionOf(sim, laborer));
        Assert.True(Healing.IsHealer(sim, laborer));
        Assert.Equal(new SchoolView("healer", true, EntityId.None, 0, days), Masters.SchoolOf(sim, barracks));
        Assert.Equal(ProfessionChange.Learned, world.ResidentEvents.Last(e => e.Kind == ResidentEventKind.ProfessionChanged).Change);
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    [Trait("Req", "FR-SAVE-04")]
    public void TheDaysLearnedSurviveASaveTickForTick()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        JobTestWorld.Fill(sim, storage, "bread", 60);
        UnlockEraOf(sim, "forge");
        EntityId forge = Build(sim, "forge");
        EntityId worker = JobTestWorld.Spawn(sim, "craftsman");
        Assert.Equal(BuildResult.Ok, Order(sim, new AssignWorkerCommand(forge, 1)).Result);
        NextMorning(sim);
        Assert.Equal(1, sim.World!.Residents.Get(worker).TrainCycles);

        SaveLoadResult loaded = SaveGame.Read(SaveGame.ToBytes(sim), sim.Content);
        Assert.True(loaded.Succeeded, loaded.Error?.Message);
        Simulation copy = loaded.Simulation!;
        Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.Equal(1, copy.World!.Residents.Get(worker).TrainCycles);
        for (int day = 1; day < LearnDays(sim, "blacksmith"); day++)
        {
            NextMorning(sim);
            NextMorning(copy);
        }

        Assert.Equal(sim.Tick, copy.Tick);
        Assert.Null(copy.ComputeHashes().FindFirstMismatch(sim.ComputeHashes()));
        Assert.Equal(("blacksmith", "blacksmith"), (ProfessionOf(sim, worker), ProfessionOf(copy, worker)));
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    [Trait("Req", "FR-WAR-01")]
    public void ARecruitedApprenticeStartsItsDrillFromNothing()
    {
        (Simulation sim, EntityId storage) = JobTestWorld.NewSettlement();
        GameWorld world = sim.World!;
        JobTestWorld.Fill(sim, storage, "bread", 60);
        UnlockEraOf(sim, "barracks");
        EntityId barracks = Build(sim, "barracks");
        EntityId laborer = JobTestWorld.SpawnIdle(sim, JobTestWorld.Laborer);
        NextMorning(sim);
        Assert.Equal(1, world.Residents.Get(laborer).TrainCycles);

        // A change of trade drops the days learned: the new soldier has no drill it did not do.
        War.CombatTestWorld.Arm(sim, 1);
        Assert.Equal(BuildResult.Ok, Order(sim, new RecruitSoldierCommand(barracks, laborer, "guard")).Result);
        Assert.Equal(("guard", 0), (ProfessionOf(sim, laborer), world.Residents.Get(laborer).TrainCycles));
    }

    [Theory]
    [Trait("Req", "FR-NPC-14")]
    [InlineData("craftsman", "forge", 2, "$.items[7].school")] // only a specialist is learned
    [InlineData("blacksmith", "no_such_building", 2, "$.items[8].school")] // the school is a building
    [InlineData("blacksmith", "wood", 2, "$.items[8].school")] // an item is no building
    public void TheSchoolIsABuildingOfASpecialist(string profession, string school, int days, string path)
    {
        ContentLoadResult result = LoadWithProfession(profession, p =>
        {
            p["school"] = school;
            p["learnDays"] = days;
        });
        Assert.Null(result.Catalog);
        ContentError error = Assert.Single(result.Errors);
        Assert.Equal(("professions/professions.json", path), (error.File, error.JsonPath));
    }

    [Fact]
    [Trait("Req", "FR-NPC-14")]
    public void ASchoolNeedsItsDaysAndAtLeastOne()
    {
        ContentLoadResult noDays = LoadWithProfession("healer", p => p.Remove("learnDays"));
        Assert.Null(noDays.Catalog);
        Assert.Equal("$.items[9].school", Assert.Single(noDays.Errors).JsonPath);

        ContentLoadResult zero = LoadWithProfession("healer", p => p["learnDays"] = 0);
        Assert.Null(zero.Catalog);
        Assert.Contains(zero.Errors, e => e.File == "professions/professions.json");
    }

    // Steps to the first tick after the next day's start (the day's learning has run).
    private static void NextMorning(Simulation sim) => sim.Step((int)(sim.Calendar.FirstTickOf(sim.Now.Day + 1, 0) - sim.Tick) + 1);

    private static int LearnDays(Simulation sim, string profession) =>
        sim.Content.TryGet(profession, out ProfessionDef def) ? def.LearnDays!.Value : throw new InvalidOperationException(profession);

    private static string ProfessionOf(Simulation sim, EntityId resident) => sim.Content.Get(sim.World!.Residents.Get(resident).Profession).Id;

    private static int CountOf(Simulation sim, string profession) =>
        sim.World!.Residents.Values.ToArray().Count(r => sim.Content.Get(r.Profession).Id == profession);

    private static EntityId Lower(EntityId a, EntityId b) => a.Index < b.Index || (a.Index == b.Index && a.Generation < b.Generation) ? a : b;

    // The real data with one profession edited.
    private static ContentLoadResult LoadWithProfession(string id, Action<JsonObject> edit)
    {
        InMemoryContentSource source = new();
        foreach (string path in Directory.GetFiles(TestPaths.Data, "*.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string relative = Path.GetRelativePath(TestPaths.Data, path).Replace('\\', '/');
            if (relative.StartsWith("schema/", StringComparison.Ordinal) || relative.StartsWith("audio/", StringComparison.Ordinal)
                || relative.StartsWith("ui/", StringComparison.Ordinal))
            {
                continue;
            }

            string text = File.ReadAllText(path);
            if (relative == "professions/professions.json")
            {
                JsonObject root = JsonNode.Parse(text)!.AsObject();
                edit(root["items"]!.AsArray().Single(i => i!["id"]!.GetValue<string>() == id)!.AsObject());
                text = root.ToJsonString();
            }

            source.Add(relative, text);
        }

        return ContentCatalog.Load(source);
    }
}
