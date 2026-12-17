using System.Drawing;
using DesktopCar.Core;
using Xunit;
using static DesktopCar.Core.Tests.SimulationTests;

namespace DesktopCar.Core.Tests;

public sealed class LogThrottlingTests
{
    [Fact]
    public void RoamingStepsWithoutManualTargetDoNotEmitManualAvoidanceLogs()
    {
        var (car, clock) = Create();
        var manualLogs = 0;

        for (var i = 0; i < 1000; i++)
        {
            Step(car, clock);
            manualLogs += car.DrainEffects()
                .Count(e => e.Kind == SimulationEffectKind.Log && e.Channel == "ManualAvoidance");
        }

        Assert.Equal(0, manualLogs);
    }

    [Fact]
    public void ManualAvoidanceLowSpeedLogsAreThrottledEvenAcrossClearCalls()
    {
        var (car, clock) = Create();
        car.Execute(new(SimulationCommandKind.GoToPoint, new(1500, 700)));
        var manualLogs = 0;

        for (var i = 0; i < 20; i++)
        {
            car.SetPosition(new(500, 500));
            Step(car, clock);
            manualLogs += car.DrainEffects()
                .Count(e => e.Kind == SimulationEffectKind.Log && e.Channel == "ManualAvoidance");
        }

        // 20 * 16 ms = 320 ms; 220 ms throttle ile en fazla 2 kayıt üretilmelidir.
        Assert.InRange(manualLogs, 1, 2);
    }

    [Fact]
    public void FleeCursorWatchingDoesNotEmitPerFrameTurnRateLog()
    {
        var (car, clock) = Create();
        car.Execute(new(SimulationCommandKind.FleeCursor));
        car.DrainEffects();
        var watchingTurnLogs = 0;

        for (var i = 0; i < 1000; i++)
        {
            Step(car, clock);
            watchingTurnLogs += car.DrainEffects()
                .Count(e => e.Kind == SimulationEffectKind.Log
                    && e.Channel == "CursorBehavior"
                    && e.Value == "watching turn rate applied");
        }

        Assert.InRange(watchingTurnLogs, 0, 2);
    }

    [Fact]
    public void CursorTriggerBlockedLogsAreThrottledDuringSustainedCloseCursor()
    {
        var (car, clock) = Create();
        var closeCursor = Input with { CursorPosition = new Point(960, 520) };
        var blockedLogs = 0;

        // İlk tetiklemeyi başlat, sonra imleci reset mesafesinin içinde tut (200 * 16 ms = 3.2 s).
        for (var i = 0; i < 200; i++)
        {
            Step(car, clock, closeCursor);
            blockedLogs += car.DrainEffects()
                .Count(e => e.Kind == SimulationEffectKind.Log
                    && e.Channel == "CursorBehavior"
                    && e.Value.StartsWith("cursor trigger blocked", StringComparison.Ordinal));
        }

        // 3.2 saniyede 1 saniyelik throttle ile en fazla birkaç kayıt üretilmelidir (her kare ~200 değil).
        Assert.InRange(blockedLogs, 0, 10);
    }
}
