namespace DesktopCar.Core;

public enum BehaviorOwner
{
    Autonomous,
    AutomaticPanic,
    UserCommand,
    Charging
}

internal enum ActionOrigin { User, Autonomous }
