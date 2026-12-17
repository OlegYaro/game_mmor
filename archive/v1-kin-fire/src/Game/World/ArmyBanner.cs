using Core.Travel;
using Godot;

namespace Game.World;

/// <summary>
/// The banner of an army on the world map (step 4, wave 4.9, A3-17, UX-28): the atlas cell <c>war_banner</c> standing on its tile with the
/// number of fighters on a plate at its foot, in the colour of whose army it is. Drawn on the canvas of the minimap and of the window «Мир».
/// Only a look: nothing here touches the simulation.
/// </summary>
public static class ArmyBanner
{
    /// <summary>The art id of the banner's cell (ArtGen's campaign cells).</summary>
    public const string CellId = "war_banner";

    // [на глаз] The plate under the banner: its colour by kind, the number's colour, the plate's half width and height in pixels per scale unit.
    private static readonly Color _heroPlate = new(0.78f, 0.62f, 0.16f, 0.95f);
    private static readonly Color _campaignPlate = new(0.20f, 0.42f, 0.74f, 0.95f);
    private static readonly Color _enemyPlate = new(0.66f, 0.17f, 0.14f, 0.95f);
    private static readonly Color _enemyTint = new(1f, 0.55f, 0.5f);
    private const float PlateHalfHeight = 6f;

    private static AtlasCell? _cell;
    private static Texture2D? _atlas;
    private static bool _tried;

    /// <summary>The plate colour of an army of <paramref name="kind"/>.</summary>
    public static Color PlateColor(MapArmyKind kind) => kind switch
    {
        MapArmyKind.Hero => _heroPlate,
        MapArmyKind.Campaign => _campaignPlate,
        _ => _enemyPlate,
    };

    /// <summary>The colour of the route's line of an army of <paramref name="kind"/>.</summary>
    public static Color LineColor(MapArmyKind kind) => PlateColor(kind) with { A = 1f };

    /// <summary>True when the atlas cell can be drawn (loaded once; false when the art is missing, the plate is drawn alone).</summary>
    public static bool Available => Load();

    /// <summary>
    /// Draws the banner of <paramref name="army"/> with its foot at <paramref name="at"/>: <paramref name="size"/> pixels tall, the number of
    /// <see cref="MapArmy.Fighters"/> on a plate under it; step 4, wave 4.10 (A3-19): with <paramref name="stripes"/> the train's two stripes under
    /// the plate (<see cref="DrawStripes"/>).
    /// </summary>
    public static void Draw(CanvasItem canvas, Vector2 at, float size, MapArmy army, double clock, Core.Raids.WagonStripes? stripes = null,
        Core.Raids.CampaignPlan? plan = null, int stageCount = 0)
    {
        if (plan is not null && stageCount > 0)
        {
            DrawStages(canvas, at + new Vector2(0f, -size - Math.Max(5f, size * 0.3f)), Math.Max(5f, size * 0.25f), plan, stageCount);
        }

        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(army);
        if (Load() && _cell is { } cell && _atlas is { } atlas)
        {
            float scale = size / cell.Region.Size.Y;
            Vector2 origin = new Vector2(cell.Origin.X, cell.Origin.Y) * scale;
            var target = new Rect2(at - origin, new Vector2(cell.Region.Size.X, cell.Region.Size.Y) * scale);
            canvas.DrawTextureRectRegion(atlas, target, CellAnimation.FrameRegion(cell, CellAnimation.FrameAt(cell, clock)),
                army.Kind == MapArmyKind.Enemy ? _enemyTint : Colors.White);
        }

        // The number on the plate at the foot of the pole.
        Font font = ThemeDB.FallbackFont;
        int fontSize = Math.Max(10, (int)(size * 0.45f));
        string text = army.Fighters.ToString(System.Globalization.CultureInfo.InvariantCulture);
        float width = font.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize).X + 6f;
        float half = Math.Max(width, 12f) / 2f;
        float height = PlateHalfHeight * (size / 28f) * 2f;
        var plate = new Rect2(at + new Vector2(-half, 1f), new Vector2(half * 2f, Math.Max(11f, height)));
        canvas.DrawRect(plate.Grow(1f), Colors.Black with { A = 0.8f });
        canvas.DrawRect(plate, PlateColor(army.Kind));
        float baseline = plate.Position.Y + ((plate.Size.Y + fontSize) / 2f) - 2f;
        canvas.DrawString(font, new Vector2(plate.Position.X, baseline), text, HorizontalAlignment.Center, plate.Size.X, fontSize, Colors.White);
        if (stripes is not null)
        {
            DrawStripes(canvas, new Vector2(plate.Position.X, plate.End.Y + 2f), Math.Max(plate.Size.X, size * 0.9f), Math.Max(2.5f, size * 0.1f), stripes);
        }
    }

    // [на глаз] The stripes' colours: the food green, amber under a third, red while hungry; the stock the brown of wood.
    private static readonly Color _foodFull = new(0.36f, 0.72f, 0.30f);
    private static readonly Color _foodLow = new(0.90f, 0.66f, 0.18f);
    private static readonly Color _hungry = new(0.86f, 0.20f, 0.16f);
    private static readonly Color _stock = new(0.66f, 0.50f, 0.32f);

    /// <summary>
    /// Step 4, wave 4.10 (A3-19): the two stripes of a campaign's train, <paramref name="width"/> wide from <paramref name="topLeft"/>, each
    /// <paramref name="height"/> tall — the days of food left against those loaded, the siege stock left against the stock loaded. On the map's
    /// banner and on the battle's flag of the army. Only a look.
    /// </summary>
    public static void DrawStripes(CanvasItem canvas, Vector2 topLeft, float width, float height, Core.Raids.WagonStripes stripes)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(stripes);
        float food = stripes.HungryHours >= 0 ? 1f : Math.Clamp(stripes.FoodTenths / (10f * Math.Max(1, stripes.FoodDays)), 0f, 1f);
        Color foodColor = stripes.HungryHours >= 0 ? _hungry : food * 3f < 1f ? _foodLow : _foodFull;
        float stock = stripes.StockMax <= 0 ? 0f : Math.Clamp(stripes.Stock / (float)stripes.StockMax, 0f, 1f);
        Stripe(canvas, new Rect2(topLeft, new Vector2(width, height)), food, foodColor);
        Stripe(canvas, new Rect2(topLeft + new Vector2(0f, height + 1f), new Vector2(width, height)), stock, _stock);
    }

    // [на глаз] The pips of the stages: met green, missed red, the stage now gold, the stages ahead grey.
    private static readonly Color _stageMet = new(0.36f, 0.72f, 0.30f);
    private static readonly Color _stageMissed = new(0.80f, 0.22f, 0.18f);
    private static readonly Color _stageNow = new(0.95f, 0.78f, 0.25f);
    private static readonly Color _stageAhead = new(0.30f, 0.30f, 0.30f, 0.9f);

    /// <summary>
    /// Step 4, wave 4.15 (A3-04): a row of <paramref name="count"/> pips centred on <paramref name="centre"/>, each <paramref name="pip"/> pixels — a pip a
    /// stage of the campaign (Разведка, Подготовка, Осада, Штурм, Зал вождя): met, missed, now, ahead. On the map's banner and at the top of the battle.
    /// Only a look.
    /// </summary>
    public static void DrawStages(CanvasItem canvas, Vector2 centre, float pip, Core.Raids.CampaignPlan plan, int count)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(plan);
        float gap = Math.Max(1f, pip * 0.35f);
        float width = (count * pip) + ((count - 1) * gap);
        var left = new Vector2(centre.X - (width / 2f), centre.Y - (pip / 2f));
        for (int i = 0; i < count; i++)
        {
            var stage = (Core.Raids.CampaignStage)(i + 1);
            Color color = plan.IsMet(stage) ? _stageMet : plan.IsMissed(stage) ? _stageMissed : plan.Stage == stage ? _stageNow : _stageAhead;
            var rect = new Rect2(left + new Vector2(i * (pip + gap), 0f), new Vector2(pip, pip));
            canvas.DrawRect(rect.Grow(1f), Colors.Black with { A = 0.85f });
            canvas.DrawRect(rect, color);
        }
    }

    private static void Stripe(CanvasItem canvas, Rect2 rect, float share, Color color)
    {
        canvas.DrawRect(rect.Grow(1f), Colors.Black with { A = 0.8f });
        canvas.DrawRect(rect, new Color(0.12f, 0.12f, 0.12f, 0.9f));
        canvas.DrawRect(new Rect2(rect.Position, new Vector2(rect.Size.X * share, rect.Size.Y)), color);
    }

    private static bool Load()
    {
        if (!_tried)
        {
            _tried = true;
            if (WorldArt.TryGetShared(out WorldArt art, out _) && art.Table.TryGet(CellId, out AtlasCell cell))
            {
                _atlas = CellAnimation.LoadAtlas(art.Table, cell.Atlas);
                _cell = _atlas is null ? null : cell;
            }
        }

        return _cell is not null;
    }
}
