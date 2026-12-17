using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Diagnostics;

namespace DesktopCar.Core;

public interface ISimulationClock
{
    TimeSpan Elapsed { get; }
    DateTime LocalNow { get; }
}

public sealed class SystemSimulationClock : ISimulationClock
{
    private readonly Stopwatch stopwatch = Stopwatch.StartNew();
    public TimeSpan Elapsed => stopwatch.Elapsed;
    public DateTime LocalNow => DateTime.Now;
}

public interface IRandomSource
{
    double NextDouble();
    [SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "Matches System.Random.Next public API")]
    int Next(int maximum);
    [SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "Matches System.Random.Next public API")]
    int Next(int minimum, int maximum);
}

public sealed class SystemRandomSource : IRandomSource
{
    private readonly Random random;
    public SystemRandomSource() : this(new Random()) { }
    public SystemRandomSource(Random random) { this.random = random; }
    public double NextDouble() => random.NextDouble();
    public int Next(int maximum) => random.Next(maximum);
    public int Next(int minimum, int maximum) => random.Next(minimum, maximum);
}

public readonly record struct Obstacle(Rectangle Bounds, string ClassName);
public interface IObstacleProvider
{
    IEnumerable<Obstacle> GetObstacles();
}

public sealed class EmptyObstacleProvider : IObstacleProvider
{
    public IEnumerable<Obstacle> GetObstacles() => Array.Empty<Obstacle>();
}

public interface IWorkAreaProvider
{
    Rectangle GetWorkArea(Point screenPoint);
    IReadOnlyList<Rectangle> GetAllWorkAreas() => Array.Empty<Rectangle>();
}

public readonly record struct SimulationInput(
    Point CursorPosition, Rectangle WorkArea,
    bool IsPaused = false, bool IsMenuOpen = false, bool IsDragging = false);

public sealed record SimulationOptions
{
    public Size CarSize { get; init; } = new Size(96, 96);
    public IReadOnlyDictionary<EmotionCategory, List<string>> EmotionIcons { get; init; }
        = new Dictionary<EmotionCategory, List<string>>();
    public IReadOnlySet<string> AvailableBubbleIcons { get; init; } = new HashSet<string>();
    public BehaviorMode BehaviorMode { get; init; } = BehaviorMode.Playful;
    public PersonalityProfile PersonalityProfile { get; init; } = PersonalityProfile.Balanced;
    public bool IsMuted { get; init; }
}

public enum SimulationCommandKind
{
    ClickInteraction, Relocate, SpeedUp, BeginTargetSelection, GoToPoint,
    FollowCursor, FleeCursor, ResumeRoaming, HalfCircle, FullCircle
}

// Target is an absolute screen point (the selected point, not the car's top-left).
public readonly record struct SimulationCommand(SimulationCommandKind Kind, PointF Target = default);
public enum SimulationEffectKind { Sound, Bubble, Log, StopSound, SettingsChanged }
public sealed record SimulationEffect(SimulationEffectKind Kind, string Value, string Channel, DateTime Timestamp);

public sealed record SimulationSnapshot(
    PointF Position, PointF Velocity, PointF Target, float Heading, float VisualHeading,
    double Fuel, PetState State, ReactionKind Reaction, InteractionState Interaction,
    BehaviorMode BehaviorMode, PersonalityProfile PersonalityProfile, PetMood Mood,
    float VisualScale, float VisualTiltDegrees, PointF VisualDrawOffset, PointF VisualJitter,
    string ActiveBubbleIcon, TimeSpan BubbleRemaining, string CurrentAction, int QueuedActionCount,
    bool IsMuted, BehaviorOwner BehaviorOwner, bool CanAcceptMovementCommands);
