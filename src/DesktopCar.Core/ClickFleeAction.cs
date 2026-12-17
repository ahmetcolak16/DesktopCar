using static DesktopCar.Core.SimulationMath;
using static DesktopCar.Core.SimulationTime;

namespace DesktopCar.Core;

internal sealed class ClickFleeAction : PetAction
{
    public override string Name => "ClickFlee";
    public override void Begin(ActionContext pet) => pet.BeginClickFlee();
    public override bool IsComplete(ActionContext pet, TimeSpan now)
        => IsDue(now, pet.StateEndsAt) || Distance(pet.Target, pet.Position) < 14;
}
