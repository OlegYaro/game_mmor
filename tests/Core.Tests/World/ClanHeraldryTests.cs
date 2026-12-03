using Core.Factions;
using Core.Sim;
using Core.Tests.War;
using Game.World;

namespace Core.Tests.World;

/// <summary>
/// The arms of the orc camps (Q28, VIS-26): a camp keeps its arms for a seed, neighbouring camps never share a totem or a paint, every
/// totem and paint occurs over the seeds, the totem always stands out from its field, and a raid, its letter and its banner all point to
/// the camp it came from — while the player and the human towns have no arms.
/// </summary>
public sealed class ClanHeraldryTests
{
    [Fact]
    [Trait("Req", "FR-VIS")]
    public void ACampKeepsItsArmsAndItsNeighboursLookDifferent()
    {
        for (ulong seed = 1; seed <= 40; seed++)
        {
            for (int camp = 1; camp <= 12; camp++)
            {
                ClanHeraldry arms = ClanCrest.Of(seed, camp);
                Assert.Equal(arms, ClanCrest.Of(seed, camp));
                Assert.InRange(arms.Field, 0, ClanCrest.FieldCount - 1);
                Assert.InRange(arms.Paint, 0, ClanCrest.PaintCount - 1);
                for (int other = camp + 1; other < camp + ClanCrest.TotemCount; other++)
                {
                    Assert.NotEqual(arms.Totem, ClanCrest.Of(seed, other).Totem);
                }

                for (int other = camp + 1; other < camp + ClanCrest.PaintCount; other++)
                {
                    Assert.NotEqual(arms.Paint, ClanCrest.Of(seed, other).Paint);
                }
            }
        }
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void EveryTotemAndPaintOccursAndTheTotemStandsOutFromItsField()
    {
        HashSet<ClanTotem> totems = [];
        HashSet<int> paints = [];
        HashSet<ShieldDivision> divisions = [];
        for (ulong seed = 1; seed <= 64; seed++)
        {
            ClanHeraldry arms = ClanCrest.Of(seed, 3);
            totems.Add(arms.Totem);
            paints.Add(arms.Paint);
            divisions.Add(arms.Division);
        }

        Assert.Equal(ClanCrest.TotemCount, totems.Count);
        Assert.Equal(ClanCrest.PaintCount, paints.Count);
        Assert.Equal(ClanCrest.DivisionCount, divisions.Count);
        for (int field = 0; field < ClanCrest.FieldCount; field++)
        {
            for (int paint = 0; paint < ClanCrest.PaintCount; paint++)
            {
                foreach (ClanTotem totem in Enum.GetValues<ClanTotem>())
                {
                    var arms = new ClanHeraldry(totem, field, ShieldDivision.Plain, paint);
                    float contrast = MathF.Abs(ClanCrest.Luma(ClanCrest.TotemColourOf(arms)) - ClanCrest.Luma(ClanCrest.FieldOf(field)));
                    Assert.True(contrast >= 0.2f, $"{totem} paint {paint} on field {field}: {contrast}");
                }
            }
        }
    }

    [Fact]
    [Trait("Req", "FR-VIS")]
    public void ARaidAndItsLetterPointToTheCampItCameFrom()
    {
        (Simulation sim, _) = RaidTestWorld.NewTown(guards: 1);
        RaidTestWorld.EndGrace(sim);
        int camp = sim.World!.Factions.Settlements[^1].Id;
        Assert.Equal(ClanCrest.Of(sim.Seed, camp), ClanCrest.OfSettlement(sim, camp));
        Assert.Null(ClanCrest.OfSettlement(sim, Core.Buildings.Building.PlayerSettlement));
        Assert.False(ClanCrest.IsRaidingCamp(sim, FactionIds.Player));
        int town = RaidTestWorld.AddCamp(sim, RaidTestWorld.Human);
        Assert.Null(ClanCrest.OfSettlement(sim, town));

        Assert.Null(ClanCrest.OfRaidOnPlayer(sim, sim.Tick, 0));
        PartyRecord party = RaidTestWorld.ForceRaid(sim);
        Assert.Equal(camp, party.Source);
        ClanHeraldry? arms = ClanCrest.OfParty(sim, party.Id);
        Assert.Equal(ClanCrest.Of(sim.Seed, camp), arms);
        Assert.Equal(arms, ClanCrest.OfRaidOnPlayer(sim, sim.Tick, 0));
        Assert.Equal(arms, ClanCrest.OfRaidOnPlayer(sim, sim.Tick, party.ArriveTick));
        Assert.Null(ClanCrest.OfParty(sim, party.Id + 100));
    }
}
