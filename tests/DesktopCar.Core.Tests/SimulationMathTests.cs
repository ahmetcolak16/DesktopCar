using System.Drawing;
using DesktopCar.Core;
using Xunit;
using static DesktopCar.Core.Tests.SimulationTests;

namespace DesktopCar.Core.Tests;

public sealed class SimulationMathTests
{
    [Theory]
    [InlineData(0f, 90f, 90f)]
    [InlineData(359f, 1f, 2f)]
    [InlineData(1f, 359f, -2f)]
    [InlineData(600f, 0f, 120f)]
    [InlineData(720f, 10f, 10f)]
    [InlineData(0f, -600f, 120f)]
    [InlineData(-720f, 350f, -10f)]
    [InlineData(1080f, -1080f, 0f)]
    [InlineData(-540f, 360f, 180f)] // -180 or +180 equivalent; handled below
    public void ShortestAngleDeltaNormalizesMultiTurnAndNegativeAngles(float from, float to, float expected)
    {
        var actual = SimulationMath.ShortestAngleDelta(from, to);
        Assert.InRange(actual, -180f, 180f);
        if (Math.Abs(expected) == 180f)
        {
            Assert.Equal(180f, Math.Abs(actual), 3);
        }
        else
        {
            Assert.Equal(expected, actual, 3);
        }
    }

    [Theory]
    [InlineData(600f, 0f, 0.5, 660f)]
    [InlineData(720f, 10f, 0.5, 725f)]
    [InlineData(359f, 1f, 0.5, 360f)]
    [InlineData(1f, 359f, 0.5, 0f)]
    public void LerpAngleTakesShortestPathAcrossMultiTurnAngles(float from, float to, double amount, float expected)
    {
        var actual = SimulationMath.LerpAngle(from, to, amount);
        Assert.Equal(expected, actual, 3);
    }

    [Fact]
    public void PresentationControllerFiltersMissingIconsSoValidIconsAlwaysShow()
    {
        var options = new SimulationOptions
        {
            CarSize = new Size(96, 96),
            EmotionIcons = new Dictionary<EmotionCategory, List<string>>
            {
                [EmotionCategory.Annoyed] = new List<string>
                {
                    "missing1.png", "missing2.png", "missing3.png", "missing4.png", "missing5.png",
                    "missing6.png", "missing7.png", "missing8.png", "missing9.png", "missing10.png",
                    "only_present.png"
                }
            },
            AvailableBubbleIcons = new HashSet<string> { "only_present.png" }
        };
        var c = new SimulationContext(options, Input, new FakeClock(), new SystemRandomSource(new Random(42)), new EmptyObstacleProvider());

        for (var i = 0; i < 200; i++)
        {
            c.Now += TimeSpan.FromSeconds(10);
            c.State._activeBubbleIcon = null;
            c.Presentation.TryShowEmotionBubble(EmotionCategory.Annoyed, force: true);
            Assert.Equal("only_present.png", c.State._activeBubbleIcon);
        }
    }
}
