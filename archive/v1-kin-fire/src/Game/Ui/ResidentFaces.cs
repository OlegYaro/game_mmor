using Core.Content;
using Core.Entities;
using Core.Jobs;
using Core.Residents;
using Core.Sim;
using Game.Ui.Kit;
using Godot;

namespace Game.Ui;

/// <summary>
/// What every face of a resident shows (UI v2 wave 4: the building card, «Назначения», the plates on the map): its name from the list
/// Core draws names from, its portrait (<see cref="PortraitAtlasLayout.For"/> by the name's index and the profession, so the same face
/// everywhere), its level in the skill a building's work goes by, and the drawing of a portrait cut round. Read from Core only.
/// </summary>
public static class ResidentFaces
{
    private const string NameListId = "human_names";

    // Corners of the round cut of a portrait.
    private const int RoundSteps = 24;

    /// <summary>The resident's name, or «?».</summary>
    public static string NameOf(Simulation sim, EntityId resident)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Residents.TryGet(resident, out Resident r))
        {
            return "?";
        }

        foreach (NameListDef list in sim.Content.Names)
        {
            if (string.Equals(list.Id, NameListId, StringComparison.Ordinal) && (uint)r.Name < (uint)list.Names.Count)
            {
                return list.Names[r.Name];
            }
        }

        return "?";
    }

    /// <summary>The portrait id of the resident (its name's index and profession pick the face).</summary>
    public static string? PortraitOf(Simulation sim, EntityId resident)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Residents.TryGet(resident, out Resident r)
            ? PortraitAtlasLayout.For(r.Name, sim.Content.Get(r.Profession).Id)
            : null;
    }

    /// <summary>The resident's profession id, or empty.</summary>
    public static string ProfessionOf(Simulation sim, EntityId resident)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.World is { } world && world.Residents.TryGet(resident, out Resident r) ? sim.Content.Get(r.Profession).Id : string.Empty;
    }

    /// <summary>
    /// The resident's level in the skill of the work at <paramref name="building"/> (a workshop's recipe skill, else the skill of the
    /// resident's profession), or the best of melee and shooting for a garrison; 0 when there is none.
    /// </summary>
    public static int SkillAt(Simulation sim, EntityId resident, EntityId building)
    {
        ArgumentNullException.ThrowIfNull(sim);
        if (sim.World is not { } world || !world.Residents.TryGet(resident, out Resident r))
        {
            return 0;
        }

        string? skill = null;
        if (world.Workshops.TryGet(building, out Core.Economy.Workshop shop))
        {
            skill = sim.Content.Get<RecipeDef>(shop.Recipe).Skill;
        }
        else if (world.Buildings.TryGet(building, out Core.Buildings.Building b) && Core.Buildings.Construction.LevelOf(sim.Content, b).Garrison is not null)
        {
            return FightOf(r);
        }

        skill ??= sim.Content.Get(r.Profession) is ProfessionDef profession ? profession.Skill : null;
        int index = skill is null ? -1 : IndexOf(skill);
        return index < 0 ? 0 : r.Skills.Get(index);
    }

    /// <summary>The fighting skill: the better of melee and shooting.</summary>
    public static int FightOf(Resident resident) =>
        Math.Max(resident.Skills.Get(IndexOf("melee")), resident.Skills.Get(IndexOf("shooting")));

    /// <summary>True when the resident has a soldier's profession.</summary>
    public static bool IsSoldier(Simulation sim, Resident resident)
    {
        ArgumentNullException.ThrowIfNull(sim);
        return sim.Content.Get(resident.Profession) is ProfessionDef profession && WorkPriorities.IsSoldier(profession);
    }

    /// <summary>
    /// Draws <paramref name="portraitId"/> cut round: a disc of <paramref name="radius"/> around <paramref name="centre"/> showing the
    /// portrait at <paramref name="scale"/> screen pixels per art pixel (24 × 24), centred a little high so the face sits in the ring.
    /// </summary>
    public static void DrawRound(CanvasItem item, string? portraitId, Vector2 centre, float radius, float scale, Color tint)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (portraitId is null || PortraitAtlas.Texture is not { } atlas || !PortraitAtlasLayout.Has(portraitId))
        {
            return;
        }

        Rect2 region = PortraitAtlas.Region(portraitId);
        Vector2 size = atlas.GetSize();
        float shown = PortraitAtlasLayout.Logical * scale;
        var points = new Vector2[RoundSteps];
        var uvs = new Vector2[RoundSteps];
        var colors = new Color[RoundSteps];
        for (int i = 0; i < RoundSteps; i++)
        {
            float a = i * Mathf.Tau / RoundSteps;
            var offset = new Vector2(MathF.Cos(a) * radius, MathF.Sin(a) * radius);
            points[i] = centre + offset;

            // The portrait's square, centred on the disc and raised by a twelfth of its side.
            Vector2 local = (offset + new Vector2(shown / 2, (shown / 2) - (shown / 12))) / shown;
            uvs[i] = (region.Position + (local.Clamp(Vector2.Zero, Vector2.One) * region.Size)) / size;
            colors[i] = tint;
        }

        item.DrawPolygon(points, colors, uvs, atlas);
    }

    /// <summary>A portrait in a ring: the well, the face cut round, the ring in <paramref name="ring"/>.</summary>
    public static void DrawFramed(CanvasItem item, string? portraitId, Vector2 centre, float radius, float scale, Color ring, float ringWidth = 2f)
    {
        ArgumentNullException.ThrowIfNull(item);
        item.DrawCircle(centre, radius, Tok.SurfaceInset);
        DrawRound(item, portraitId, centre, radius - 1, scale, Colors.White);
        item.DrawArc(centre, radius - (ringWidth / 2), 0, Mathf.Tau, RoundSteps * 2, ring, ringWidth, true);
    }

    private static int IndexOf(string skill)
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
}
