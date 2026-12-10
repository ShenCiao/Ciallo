using System.Numerics;
using Ciallo.Geometry;
using InkStrokeModeler;

namespace Ciallo.Tests;

public class StrokeModelingTests
{
    [Fact]
    public void PredictionDoesNotChangeSubsequentStrokeSamples()
    {
        var parameters = StrokeModelParams.CreateCialloDefault() with { Prediction = new PredictionParams.StrokeEnd() };
        StrokeModeler predicted = new(), direct = new();
        predicted.Reset(parameters);
        direct.Reset(parameters);
        ModelerInput[] inputs =
        [
            new(InputEventType.Down, new(0, 0), TimeSpan.Zero, .4f),
            new(InputEventType.Move, new(10, 5), TimeSpan.FromSeconds(.02), .6f),
            new(InputEventType.Move, new(20, 15), TimeSpan.FromSeconds(.04), .8f)
        ];
        foreach (var input in inputs)
        {
            Assert.Equal(direct.Update(input), predicted.Update(input));
            _ = predicted.Predict();
        }
    }

    [Fact]
    public void InteractiveStrokeSurvivesInputStallAndCommitsAlignedFiniteSamples()
    {
        var generator = new PolylineInteractiveGenerator();
        generator.Start(new CursorButtonData
        {
            WorldPosition = Vector2.Zero, ScreenPosition = Vector2.Zero, Pressure = .5f
        });
        generator.Update(new CursorMotionData
        {
            WorldPosition = new(10, 0), WorldDelta = new(10, 0),
            ScreenPosition = new(10, 0), ScreenDelta = new(10, 0),
            Pressure = .6f, Tilt = new(.2f, .1f), TimeDelta = TimeSpan.FromSeconds(.016)
        });
        generator.Update(new CursorMotionData
        {
            WorldPosition = new(400, 300), WorldDelta = new(390, 300),
            ScreenPosition = new(400, 300), ScreenDelta = new(390, 300),
            Pressure = .8f, Tilt = new(.3f, .2f), TimeDelta = TimeSpan.FromSeconds(5)
        });
        generator.End(new CursorButtonData
        {
            WorldPosition = new(400, 300), ScreenPosition = new(400, 300), Pressure = .8f, Tilt = new(.3f, .2f)
        });

        var samples = generator.CurrentSamples;
        Assert.NotEmpty(samples.Positions);
        Assert.Equal(samples.Count, samples.Pressures.Count);
        Assert.Equal(samples.Count, samples.Tilts.Count);
        Assert.All(samples.Positions, p => Assert.True(float.IsFinite(p.X) && float.IsFinite(p.Y)));
        Assert.All(samples.Pressures, p => Assert.InRange(p, 0, 1));
        Assert.InRange(Vector2.Distance(samples.Positions[^1], new(400, 300)), 0, 1);
    }
}
