namespace DesktopCar.Core;

// Composition and shared state stay inside the assembly. No platform object enters this context.
internal sealed class SimulationContext
{
    internal readonly SimulationState State = new();
    internal readonly BehaviorCoordinator Coordinator;
    internal readonly ISimulationClock Clock;
    internal readonly IRandomSource Random;
    internal readonly IObstacleProvider Obstacles;
    internal readonly SimulationOptions Options;
    internal readonly MotionController Motion;
    internal readonly BehaviorController Behavior;
    internal readonly FuelController Fuel;
    internal readonly ActionScheduler Actions;
    internal readonly PresentationController Presentation;
    internal readonly List<SimulationEffect> Effects = new();
    internal SimulationInput Input;
    internal bool IsMuted;
    internal TimeSpan Now;
    internal IWorkAreaProvider Screens;
    private IReadOnlyList<System.Drawing.Rectangle> cachedWorkAreas;
    private bool hasCachedWorkAreas;
    private bool screensImplementsAllWorkAreas = true;
    private bool hasCachedSingleFallback;
    private System.Drawing.Rectangle cachedSingleFallbackArea;
    private readonly List<System.Drawing.Rectangle> fallbackWorkAreas = new(2);

    internal void InvalidateWorkAreasCache()
    {
        hasCachedWorkAreas = false;
        cachedWorkAreas = null;
        hasCachedSingleFallback = false;
    }

    internal System.Drawing.Rectangle GetWorkArea(System.Drawing.Point point)
        => Screens?.GetWorkArea(point) ?? Input.WorkArea;

    internal bool TryGetSingleMonitorWorkArea(System.Drawing.Point carCenter, out System.Drawing.Rectangle singleArea)
    {
        if (Screens == null)
        {
            singleArea = Input.WorkArea;
            return true;
        }

        if (!hasCachedWorkAreas && screensImplementsAllWorkAreas)
        {
            RefreshAllWorkAreasCache();
        }

        if (cachedWorkAreas != null)
        {
            if (cachedWorkAreas.Count == 1)
            {
                singleArea = cachedWorkAreas[0];
                return true;
            }

            singleArea = default;
            return false;
        }

        // Legacy IWorkAreaProvider without GetAllWorkAreas override
        if (!hasCachedSingleFallback)
        {
            cachedSingleFallbackArea = Screens.GetWorkArea(carCenter);
            hasCachedSingleFallback = true;
        }

        singleArea = cachedSingleFallbackArea;
        return true;
    }

    private void RefreshAllWorkAreasCache()
    {
        var reported = Screens.GetAllWorkAreas();
        if (reported == null || reported.Count == 0)
        {
            screensImplementsAllWorkAreas = false;
            cachedWorkAreas = null;
            hasCachedWorkAreas = true;
            return;
        }

        var validCount = 0;
        for (var i = 0; i < reported.Count; i++)
        {
            if (reported[i].Width > 0 && reported[i].Height > 0) validCount++;
        }

        if (validCount == reported.Count)
        {
            cachedWorkAreas = reported;
        }
        else if (validCount > 0)
        {
            var filtered = new List<System.Drawing.Rectangle>(validCount);
            for (var i = 0; i < reported.Count; i++)
            {
                if (reported[i].Width > 0 && reported[i].Height > 0) filtered.Add(reported[i]);
            }
            cachedWorkAreas = filtered;
        }

        hasCachedWorkAreas = true;
    }

    internal IReadOnlyList<System.Drawing.Rectangle> GetWorkAreasForNavigation(
        System.Drawing.Point carCenter,
        System.Drawing.Point? targetCenter = null)
    {
        if (Screens == null)
        {
            fallbackWorkAreas.Clear();
            fallbackWorkAreas.Add(Input.WorkArea);
            return fallbackWorkAreas;
        }

        if (!hasCachedWorkAreas && screensImplementsAllWorkAreas)
        {
            RefreshAllWorkAreasCache();
        }

        if (cachedWorkAreas != null && cachedWorkAreas.Count > 0)
        {
            return cachedWorkAreas;
        }

        // Fallback for custom IWorkAreaProvider implementations that only implement GetWorkArea(Point).
        if (!hasCachedSingleFallback)
        {
            cachedSingleFallbackArea = Screens.GetWorkArea(carCenter);
            hasCachedSingleFallback = true;
        }

        if (targetCenter == null)
        {
            if (fallbackWorkAreas.Count != 1 || fallbackWorkAreas[0] != cachedSingleFallbackArea)
            {
                fallbackWorkAreas.Clear();
                fallbackWorkAreas.Add(cachedSingleFallbackArea);
            }
            return fallbackWorkAreas;
        }

        var targetArea = Screens.GetWorkArea(targetCenter.Value);
        fallbackWorkAreas.Clear();
        fallbackWorkAreas.Add(cachedSingleFallbackArea);
        if (targetArea != cachedSingleFallbackArea && targetArea.Width > 0 && targetArea.Height > 0)
        {
            fallbackWorkAreas.Add(targetArea);
        }

        return fallbackWorkAreas;
    }

    internal SimulationContext(SimulationOptions options, SimulationInput input,
        ISimulationClock clock, IRandomSource random, IObstacleProvider obstacles)
    {
        Options = options;
        Input = input;
        Clock = clock;
        Random = random;
        Obstacles = obstacles;
        IsMuted = options.IsMuted;
        Coordinator = new(this);
        Motion = new(this);
        Behavior = new(this);
        Fuel = new(this);
        Actions = new(this);
        Presentation = new(this);
    }

    internal void Emit(SimulationEffectKind kind, string value, string channel = null)
        => Effects.Add(new(kind, value, channel, Clock.LocalNow));
}
