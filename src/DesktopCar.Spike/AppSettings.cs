using System;

namespace DesktopCar.Spike
{
    internal sealed class AppSettings
    {
        public string CarModel { get; set; } = "Misket";

        public bool IsMuted { get; set; }

        public string BehaviorMode { get; set; }

        public string PersonalityProfile { get; set; }
    }

}
