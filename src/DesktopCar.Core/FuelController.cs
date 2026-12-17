using static DesktopCar.Core.SimulationTime;
using System;
using System.Collections.Generic;
using System.Drawing;
using static DesktopCar.Core.SimulationTuning;
using static DesktopCar.Core.SimulationMath;
namespace DesktopCar.Core
{
    internal sealed class FuelController
    {
        private readonly SimulationContext c;
        private SimulationState s => c.State;
        internal FuelController(SimulationContext context) { c = context; }
        internal void UpdateFuelSystem(TimeSpan now)
        {
            var deltaSeconds = Math.Max(Elapsed(now, s._lastFuelUpdateAt).TotalSeconds, 0.0);
            s._lastFuelUpdateAt = now;
            if (deltaSeconds <= 0.0)
            {

                return;
            }

            if (c.Coordinator.State == PetState.Charging)
            {
                s._fuel = Math.Min(MaxFuel, s._fuel + (FuelChargePerSecond * deltaSeconds));
                if (s._fuel >= ChargeResumeFuelThreshold)
                {
                    c.Coordinator.FinishCharging();
                }
            }
            else
            {
                s._fuel = Math.Max(0.0, s._fuel - (GetFuelDrainRate() * deltaSeconds));
            }

            if (c.Coordinator.State == PetState.SeekingCharge)
            {
                s._chargeTarget = GetChargingTarget();
                s._target = s._chargeTarget;
                if (Distance(s._position, s._chargeTarget) <= ChargeArrivalDistance)
                {
                    c.Coordinator.BeginCharging();
                }
            }
            else if (!c.Coordinator.ChargeCycleActive && s._fuel <= CriticalFuelThreshold)
            {
                c.Coordinator.BeginSeekingCharge();
            }

        }

        internal double GetFuelDrainRate()
        {
            var movingState = c.Coordinator.State == PetState.Roaming ||
                c.Coordinator.State == PetState.GoToTarget ||
                c.Coordinator.State == PetState.PerformingAction ||
                c.Coordinator.State == PetState.Reacting ||
                c.Coordinator.State == PetState.SeekingCharge;
            return movingState ? FuelDrainActivePerSecond : FuelDrainIdlePerSecond;
        }

        internal bool IsFuelLow()
        {
            return s._fuel <= LowFuelThreshold;
        }

        internal bool IsFuelCritical()
        {
            return s._fuel <= CriticalFuelThreshold;
        }

        internal PointF GetChargingTarget()
        {
            var screen = c.GetWorkArea(Point.Round(c.Motion.GetCarCenterOnScreen()));
            var target = new PointF(
                screen.Right - c.Options.CarSize.Width - ChargeTargetOffsetX,
                screen.Bottom - c.Options.CarSize.Height - ChargeTaskbarGap);
            return c.Motion.ClampTargetToWorkArea(target);
        }







    }
}
