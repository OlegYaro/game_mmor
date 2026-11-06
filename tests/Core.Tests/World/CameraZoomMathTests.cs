using System.Text.Json;
using System.Text.Json.Nodes;
using Core.Tests.Content;
using Game.World;
using Json.Schema;

namespace Core.Tests.World;

/// <summary>
/// The arithmetic of the world camera's zoom (iteration 2, И8, ADR 0031): data/ui/camera.json against its schema; the steps in the
/// logarithm; the world point under the cursor held within a pixel through every frame of a glide; the glide lands exactly on the
/// step in at most 0.3 s; ten wheel events of 0.1 make one step; a pinch settles on the step it was meant for; the rest position
/// on the 1/zoom grid; the map limits below zoom 1 leave at most a tenth of the screen void.
/// </summary>
public sealed class CameraZoomMathTests(ITestOutputHelper output)
{
    private const float Frame = 1f / 60f;
    private const float Width = 1920f;
    private const float Height = 1080f;

    private static readonly float[] _chosenSteps = [0.5f, 1f, 2f, 3f, 4f];

    private static string DataPath => Path.Combine(TestPaths.Data, CameraFile.Folder, CameraFile.FileName);

    private static CameraFile Data { get; } = CameraFile.Parse(File.ReadAllText(DataPath));

    private static string Changed(Action<JsonObject> change)
    {
        JsonObject root = JsonNode.Parse(File.ReadAllText(DataPath))!.AsObject();
        change(root);
        return root.ToJsonString();
    }

    [Fact]
    [Trait("Req", "FR-UI-05")]
    public void TheDataMatchesItsSchemaHasTheChosenStepsAndStaysOutOfTheContent()
    {
        JsonSchema schema = JsonSchema.Build(JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.Data, "schema", CameraFile.SchemaFileName))).RootElement);
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(DataPath));
        Assert.True(schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.Flag }).IsValid);

        // The owner's answer to question 1 of docs/iteration2/06_plan.md §5.1 (variant a): 0.5, 1, 2, 3, 4; zoom 2 to start.
        Assert.Equal(_chosenSteps, Data.Steps);
        Assert.Equal(2f, Data.DefaultStep);
        Assert.Equal(2, Data.DefaultIndex);
        Assert.InRange(Data.EaseSeconds, 0.2f, 0.3f);
        Assert.Equal(0.5f, Data.LodBelow);
        Assert.DoesNotContain(TestPaths.LoadDataSource().GetFiles(), f => f.Path == CameraFile.Folder + "/" + CameraFile.FileName);
    }

    [Fact]
    public void TheParserRefusesFallingStepsAForeignDefaultAndAStepOutOfRange()
    {
        Assert.Throws<InvalidDataException>(() => CameraFile.Parse(Changed(r => r["steps"] = new JsonArray(1, 0.5, 2))));
        Assert.Throws<InvalidDataException>(() => CameraFile.Parse(Changed(r => r["defaultStep"] = 1.5)));
        Assert.Throws<InvalidDataException>(() => CameraFile.Parse(Changed(r => r["steps"] = new JsonArray(0.5, 2, 32))));
        Assert.Throws<InvalidDataException>(() => CameraFile.Parse(Changed(r => r["steps"] = new JsonArray())));
    }

    [Theory]
    [InlineData(0.7f, 0)]
    [InlineData(1.40f, 1)]
    [InlineData(1.42f, 2)]
    [InlineData(2.44f, 2)]
    [InlineData(2.46f, 3)]
    [InlineData(9f, 4)]
    [InlineData(0.01f, 0)]
    public void TheNearestStepIsNearestInTheLogarithm(float zoom, int step) =>
        Assert.Equal(step, CameraZoomMath.NearestStep(Data.Steps, zoom));

    [Theory]
    [InlineData(2, 3)]
    [InlineData(3, 2)]
    [InlineData(2, 0)]
    [InlineData(0, 4)]
    public void TheGlideLandsExactlyOnTheStepWithinAQuarterSecondAndRisesSteadilyInTheLogarithm(int from, int to)
    {
        var motion = new ZoomMotion(Data.Steps, from, Data.EaseSeconds);
        Assert.True(motion.GoTo(to));
        float seconds = 0f;
        float previous = motion.Current;
        while (motion.IsMoving)
        {
            float zoom = motion.Advance(Frame);
            seconds += Frame;
            Assert.True(to > from ? zoom >= previous : zoom <= previous, $"the glide turned back at {zoom}");
            Assert.InRange(zoom, Math.Min(Data.Steps[from], Data.Steps[to]), Math.Max(Data.Steps[from], Data.Steps[to]));
            previous = zoom;
            Assert.True(seconds < 1f, "the glide does not end");
        }

        Assert.Equal(Data.Steps[to], motion.Current);
        Assert.Equal(to, motion.Target);
        Assert.True(seconds <= 0.3f + 1e-4f, $"the glide took {seconds} s");
    }

    [Fact]
    public void TheWorldPointUnderTheCursorStaysWithinAPixelThroughEveryFrame()
    {
        // Anchors all over the screen, the glides in and out over every pair of neighbouring steps and the widest jump.
        var anchors = new (float X, float Y)[] { (100, 80), (1800, 1000), (960, 540), (333, 777), (1500, 200) };
        (int From, int To)[] glides = [(2, 3), (3, 2), (0, 1), (1, 0), (3, 4), (4, 0), (0, 4)];
        foreach ((float ax, float ay) in anchors)
        {
            foreach ((int from, int to) in glides)
            {
                var motion = new ZoomMotion(Data.Steps, from, Data.EaseSeconds);
                (float cx, float cy) = (12_345.6f, 7_890.1f);
                float worldX = cx + ((ax - (Width / 2)) / motion.Current);
                float worldY = cy + ((ay - (Height / 2)) / motion.Current);
                motion.GoTo(to);
                while (motion.IsMoving)
                {
                    float zoom = motion.Advance(Frame);
                    cx = CameraZoomMath.CenterForAnchor(worldX, ax, Width, zoom);
                    cy = CameraZoomMath.CenterForAnchor(worldY, ay, Height, zoom);
                    Assert.InRange(CameraZoomMath.ScreenOf(worldX, cx, Width, zoom) - ax, -1f, 1f);
                    Assert.InRange(CameraZoomMath.ScreenOf(worldY, cy, Height, zoom) - ay, -1f, 1f);
                }

                // At rest the drawn centre moves onto the 1/zoom grid: still within a pixel.
                float zoomAtRest = motion.Current;
                float sx = CameraZoomMath.ScreenOf(worldX, CameraZoomMath.SnapToPixel(cx, zoomAtRest), Width, zoomAtRest);
                float sy = CameraZoomMath.ScreenOf(worldY, CameraZoomMath.SnapToPixel(cy, zoomAtRest), Height, zoomAtRest);
                Assert.InRange(sx - ax, -1f, 1f);
                Assert.InRange(sy - ay, -1f, 1f);
            }
        }
    }

    [Fact]
    public void TenWheelEventsOfATenthMakeOneStepAndAPauseOrATurnDropsThePart()
    {
        var wheel = new WheelAccumulator(Data.WheelResetSeconds);
        for (int i = 0; i < 9; i++)
        {
            Assert.Equal(0, wheel.Add(+1, 0.1f));
        }

        Assert.Equal(1, wheel.Add(+1, 0.1f));
        Assert.Equal(0f, wheel.Pending);

        // A classic notch (factor 1), a platform without factors (0) and a fast spin (more than one) each make one step.
        Assert.Equal(1, wheel.Add(+1, 1f));
        Assert.Equal(-1, wheel.Add(-1, 0f));
        Assert.Equal(-1, wheel.Add(-1, 3f));

        // A turn of the wheel drops the part gathered the other way.
        wheel.Add(+1, 0.6f);
        Assert.Equal(0, wheel.Add(-1, 0.6f));
        Assert.Equal(-0.6f, wheel.Pending, 4);

        // A pause drops the part step; a short wait does not.
        wheel.Tick(Data.WheelResetSeconds / 2);
        Assert.NotEqual(0f, wheel.Pending);
        wheel.Tick(Data.WheelResetSeconds);
        Assert.Equal(0f, wheel.Pending);
        Assert.Equal(0, wheel.Add(0, 1f));
    }

    [Fact]
    public void ManyWheelStepsGoOnFromTheTargetAndStopAtTheClosestStep()
    {
        var motion = new ZoomMotion(Data.Steps, 2, Data.EaseSeconds);
        Assert.True(motion.Step(+1));
        motion.Advance(Frame * 3);
        Assert.True(motion.Step(+1));
        Assert.Equal(4, motion.Target);
        Assert.False(motion.Step(+1));
        float seconds = 0f;
        while (motion.IsMoving)
        {
            motion.Advance(Frame);
            seconds += Frame;
        }

        Assert.Equal(4f, motion.Current);
        Assert.True(seconds <= 0.3f + 1e-4f);
        Assert.False(motion.Step(+5));
        Assert.True(motion.Step(-9));
        Assert.Equal(0, motion.Target);
    }

    [Theory]
    [InlineData(2, 2.1f, 2)]  // a twitch goes back
    [InlineData(2, 2.3f, 3)]  // a third of the way on: the next step
    [InlineData(2, 2.6f, 3)]  // nearer to 3 anyway
    [InlineData(2, 1.5f, 1)]  // out as well
    [InlineData(2, 1.9f, 2)]
    [InlineData(1, 4f, 4)]    // a long pinch ends where it is
    public void APinchSettlesOnTheStepItWasMeantFor(int start, float end, int settled)
    {
        var motion = new ZoomMotion(Data.Steps, start, Data.EaseSeconds);
        motion.Pinch(end / Data.Steps[start]);
        Assert.True(motion.IsPinching);
        Assert.Equal(end, motion.Current, 4);

        // Held between the steps while the fingers move: nothing glides.
        Assert.Equal(motion.Current, motion.Advance(1f));
        motion.Settle(Data.PinchCommitShare);
        Assert.Equal(settled, motion.Target);
        while (motion.IsMoving)
        {
            motion.Advance(Frame);
        }

        Assert.Equal(Data.Steps[settled], motion.Current);
    }

    [Fact]
    public void APinchStaysBetweenTheWidestAndTheClosestStepAndTheWheelTakesOverFromIt()
    {
        var motion = new ZoomMotion(Data.Steps, 2, Data.EaseSeconds);
        motion.Pinch(100f);
        Assert.Equal(4f, motion.Current);
        motion.Pinch(0.0001f);
        Assert.Equal(0.5f, motion.Current);
        motion.Pinch(2.4f);
        Assert.Equal(1.2f, motion.Current, 4);

        // The wheel during a pinch steps from the step nearest to the fingers' zoom.
        Assert.True(motion.Step(+1));
        Assert.False(motion.IsPinching);
        Assert.Equal(2, motion.Target);
        motion.Jump(0);
        Assert.Equal(0.5f, motion.Current);
        Assert.False(motion.IsMoving);
    }

    [Fact]
    public void AtRestEveryWorldPixelKeepsItsPlaceAmongTheScreenPixels()
    {
        // At zoom 0.5 two world pixels share a screen pixel: with the centre on the grid of 2 world pixels, which half of a
        // pair lands where depends only on the world pixel, never on where the camera came from (no shimmer while panning).
        foreach (float zoom in Data.Steps)
        {
            for (float position = -37.3f; position < 64f; position += 0.37f)
            {
                float snapped = CameraZoomMath.SnapToPixel(position, zoom);
                Assert.True(MathF.Abs(snapped - position) <= (0.5f / zoom) + 1e-4f);
                float screen = CameraZoomMath.ScreenOf(0f, snapped, Width, zoom);
                Assert.Equal(MathF.Round(screen), screen, 3);
            }
        }

        Assert.Equal(102f, CameraZoomMath.SnapToPixel(101.3f, 0.5f));
        Assert.Equal(101.25f, CameraZoomMath.SnapToPixel(101.3f, 4f));
        Assert.Equal(7f, CameraZoomMath.SnapToPixel(7f, 0f));
    }

    [Fact]
    public void BelowZoomOneTheLimitsLeaveAtMostATenthOfTheScreenVoid()
    {
        // A 2048² map: the diamond's half sizes are 16 and 8 world pixels per tile.
        const float HalfWidth = 16f * 2048;
        const float HalfHeight = 8f * 2048;
        float zoom = Data.Steps[0];
        float limit = CameraZoomMath.CenterLimit(zoom, Data.Steps[0], Width, Height, HalfWidth, HalfHeight, Data.EdgeVoidShare);
        Assert.InRange(limit, 0.5f, 0.99f);
        float worst = 0f;
        for (float u = -1.5f; u <= 1.5f; u += 0.125f)
        {
            for (float v = -1.5f; v <= 1.5f; v += 0.125f)
            {
                (float dx, float dy) = CameraZoomMath.ClampToDiamond(u * HalfWidth, v * HalfHeight, HalfWidth, HalfHeight, limit);
                worst = Math.Max(worst, VoidShare(dx, dy, zoom, HalfWidth, HalfHeight));
            }
        }

        // The corner triangle estimate holds within the sampling error of the measure.
        Assert.True(worst <= Data.EdgeVoidShare + 0.02f, $"up to {worst:P1} of the screen is void");
        Assert.True(worst >= Data.EdgeVoidShare / 2, $"the limit is tighter than needed ({worst:P1})");
        output.WriteLine($"limit {limit:F3} of the diamond, the most void {worst:P1} of the screen");

        // At zoom 1 and closer the centre only stays on the map, as before; the limit grows towards it without a jump.
        Assert.Equal(1f, CameraZoomMath.CenterLimit(1f, Data.Steps[0], Width, Height, HalfWidth, HalfHeight, Data.EdgeVoidShare));
        Assert.Equal(1f, CameraZoomMath.CenterLimit(4f, Data.Steps[0], Width, Height, HalfWidth, HalfHeight, Data.EdgeVoidShare));
        float nearOne = CameraZoomMath.CenterLimit(0.999f, Data.Steps[0], Width, Height, HalfWidth, HalfHeight, Data.EdgeVoidShare);
        Assert.InRange(nearOne, 0.999f, 1f);

        // A map smaller than the screen: the centre stays in its middle.
        Assert.Equal(0f, CameraZoomMath.CenterLimit(zoom, Data.Steps[0], Width, Height, 16f * 64, 8f * 64, Data.EdgeVoidShare));
    }

    [Fact]
    public void TheDiamondClampKeepsInnerPointsAndStopsOuterOnesAtTheRim()
    {
        (float dx, float dy) = CameraZoomMath.ClampToDiamond(10f, -20f, 1000f, 500f, 1f);
        Assert.Equal(10f, dx, 3);
        Assert.Equal(-20f, dy, 3);
        (dx, dy) = CameraZoomMath.ClampToDiamond(5000f, 0f, 1000f, 500f, 1f);
        Assert.Equal(1000f, dx, 2);
        Assert.Equal(0f, dy, 2);
        (dx, dy) = CameraZoomMath.ClampToDiamond(0f, -900f, 1000f, 500f, 0.5f);
        Assert.Equal(0f, dx, 2);
        Assert.Equal(-250f, dy, 2);
        Assert.Equal((0f, 0f), CameraZoomMath.ClampToDiamond(300f, 300f, 1000f, 500f, 0f));
    }

    [Fact]
    public void TheLogarithmicLerpAndTheEaseMeetTheirEnds()
    {
        Assert.Equal(1f, CameraZoomMath.LogLerp(0.5f, 2f, 0.5f), 4);
        Assert.Equal(0.5f, CameraZoomMath.LogLerp(0.5f, 2f, -1f), 4);
        Assert.Equal(2f, CameraZoomMath.LogLerp(0.5f, 2f, 2f), 4);
        Assert.Equal(0f, CameraZoomMath.EaseOut(0f));
        Assert.Equal(1f, CameraZoomMath.EaseOut(1f));
        Assert.True(CameraZoomMath.EaseOut(0.5f) > 0.5f);
        Assert.Throws<ArgumentException>(() => new ZoomMotion([], 0, 0.25f));
    }

    // The share of the screen (a grid of samples) that shows no map, for a centre (dx, dy) from the diamond's middle.
    private static float VoidShare(float dx, float dy, float zoom, float halfWidth, float halfHeight)
    {
        const int Columns = 64;
        const int Rows = 36;
        int outside = 0;
        float hw = Width / (2f * zoom);
        float hh = Height / (2f * zoom);
        for (int i = 0; i < Columns; i++)
        {
            for (int j = 0; j < Rows; j++)
            {
                float x = dx - hw + ((i + 0.5f) * 2f * hw / Columns);
                float y = dy - hh + ((j + 0.5f) * 2f * hh / Rows);
                if ((MathF.Abs(x) / halfWidth) + (MathF.Abs(y) / halfHeight) > 1f)
                {
                    outside++;
                }
            }
        }

        return outside / (float)(Columns * Rows);
    }
}
