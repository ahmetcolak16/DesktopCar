using System.Drawing;
using System.Text.Json;
using DesktopCar.Core;
using Xunit;

namespace DesktopCar.Core.Tests;

public sealed class GoldenTraceTests
{
    private static readonly JsonSerializerOptions FixtureJsonOptions = new()
    {
        IncludeFields = true,
        PropertyNameCaseInsensitive = true
    };

    private static Dictionary<int, SimulationSnapshot> LoadReference(string fileName, bool legacyUtcBubble)
    {
        var json = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName));
        using var document = JsonDocument.Parse(json);
        var epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        return document.RootElement.EnumerateArray().ToDictionary(
            e => e.GetProperty("frame").GetInt32(),
            e =>
            {
                var frame = e.GetProperty("frame").GetInt32();
                var state = e.GetProperty("state");
                var snapshot = state.Deserialize<SimulationSnapshot>(FixtureJsonOptions)!;
                if (!legacyUtcBubble)
                {
                    return snapshot;
                }

                var deadline = state.GetProperty("BubbleEndsAtUtc").GetDateTime();
                var remaining = deadline - epoch - TimeSpan.FromMilliseconds((frame + 1) * 16);
                return snapshot with { BubbleRemaining = remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero };
            });
    }

    private static void RunScenario(int totalFrames, Action<int, SimulationSnapshot> onFrame)
    {
        const int seed = 42;
        var clock = new FakeClock();
        var options = new SimulationOptions
        {
            CarSize = new(96, 96),
            EmotionIcons = Enum.GetValues<EmotionCategory>().ToDictionary(k => k, _ => new List<string> { "a.png", "b.png" }),
            AvailableBubbleIcons = new HashSet<string> { "a.png", "b.png" }
        };
        var input = new SimulationInput(new Point(20, 20), new Rectangle(0, 0, 1920, 1040));
        var current = new CarSimulation(options, input, clock, new SystemRandomSource(new Random(seed)));
        current.Start();

        for (var frame = 0; frame < totalFrames; frame++)
        {
            clock.Advance(.016);
            var paused = frame is >= 200 and < 240;
            var menu = frame is >= 400 and < 450;
            var dragging = frame is >= 600 and < 650;
            var cursor = frame % 1800 < 500
                ? Point.Round(current.Snapshot.Position + new SizeF(90, 90))
                : new Point((frame * 7) % 1800 + 20, (frame * 3) % 900 + 20);
            input = input with { CursorPosition = cursor, IsPaused = paused, IsMenuOpen = menu, IsDragging = dragging };
            if (frame == 200 || frame == 240) { current.SetPaused(paused); }
            if (frame == 600) { current.SetPosition(new(400, 350)); }
            SimulationCommandKind? command = frame switch
            {
                10 => SimulationCommandKind.GoToPoint,
                100 => SimulationCommandKind.FollowCursor,
                300 => SimulationCommandKind.SpeedUp,
                500 => SimulationCommandKind.FleeCursor,
                700 => SimulationCommandKind.ResumeRoaming,
                800 => SimulationCommandKind.HalfCircle,
                810 => SimulationCommandKind.FullCircle,
                1700 => SimulationCommandKind.ResumeRoaming,
                1900 => SimulationCommandKind.ClickInteraction,
                2200 => SimulationCommandKind.Relocate,
                2400 => SimulationCommandKind.GoToPoint,
                2700 => SimulationCommandKind.FollowCursor,
                3200 => SimulationCommandKind.ResumeRoaming,
                _ => null
            };
            if (command != null)
            {
                current.Execute(new(command.Value, new(1350, 700)));
            }
            if (frame == 3500) { current.SetBehaviorMode(BehaviorMode.Shy); }
            if (frame == 3700) { current.SetPersonalityProfile(PersonalityProfile.Clingy); }
            if (frame == 3900) { current.SetMuted(true); }
            if (frame == 4000) { current.SetMuted(false); }
            var actual = current.Update(input);
            current.DrainEffects();
            onFrame(frame, actual);
        }
    }

    [Fact]
    public void RecordedLegacySequenceIsPreserved()
    {
        var reference = LoadReference("legacy-seed42.json", legacyUtcBubble: true);
        RunScenario(1900, (frame, actual) =>
        {
            if (!reference.TryGetValue(frame, out var expected))
            {
                return;
            }

            var actualNormalized = actual with { BehaviorOwner = default, CanAcceptMovementCommands = false };
            if (frame <= 360)
            {
                Assert.True(expected == actualNormalized, $"Legacy reference mismatch at frame {frame}.\nExpected: {expected}\nActual: {actual}");
                return;
            }

            // Frame 361 sonrası legacy-seed42, ShortestAngleDelta negatif-modülo hatası nedeniyle
            // VisualHeading'i ±360° katları kadar geri sıçratmıştı. Fizik ve durum alanları birebir korunur;
            // VisualHeading ise aynı açıyı (mod 360) sürekli sararak izler.
            var actualWithLegacyVisual = actualNormalized with
            {
                VisualHeading = expected.VisualHeading,
                VisualDrawOffset = expected.VisualDrawOffset
            };
            Assert.True(expected == actualWithLegacyVisual, $"Physics/state divergence from legacy reference at frame {frame}.\nExpected: {expected}\nActual: {actual}");

            var angularDifference = Math.Abs(SimulationMath.ShortestAngleDelta(expected.VisualHeading, actual.VisualHeading));
            Assert.True(angularDifference < 0.1f, $"Normalized VisualHeading diverged modulo 360 at frame {frame}: delta={angularDifference}");
            Assert.True(Math.Abs(actual.VisualDrawOffset.X - expected.VisualDrawOffset.X) < 0.001f, $"VisualDrawOffset.X diverged at frame {frame}");
            Assert.True(Math.Abs(actual.VisualDrawOffset.Y - expected.VisualDrawOffset.Y) < 0.001f, $"VisualDrawOffset.Y diverged at frame {frame}");
        });
    }

    [Fact]
    public void NormalizedAngleGoldenSequenceIsPreserved()
    {
        var reference = LoadReference("normalized-angle-seed42.json", legacyUtcBubble: false);
        RunScenario(1900, (frame, actual) =>
        {
            if (reference.TryGetValue(frame, out var expected))
            {
                Assert.True(expected == actual, $"Normalized golden mismatch at frame {frame}.\nExpected: {expected}\nActual: {actual}");
            }
        });
    }
}
