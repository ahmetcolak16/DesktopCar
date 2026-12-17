using System;
using DesktopCar.Core;

namespace DesktopCar.Spike
{
    internal static class SettingsValidator
    {
        internal const BehaviorMode DefaultBehaviorMode = BehaviorMode.Playful;
        internal const PersonalityProfile DefaultPersonalityProfile = PersonalityProfile.Balanced;

        internal static BehaviorMode ParseBehaviorMode(string value)
            => ParseDefinedEnum(value, DefaultBehaviorMode);

        internal static PersonalityProfile ParsePersonalityProfile(string value)
            => ParseDefinedEnum(value, DefaultPersonalityProfile);

        internal static bool TryParseSoundCue(string value, out SoundCue cue)
            => TryParseDefinedEnum(value, out cue);

        internal static TEnum ParseDefinedEnum<TEnum>(string value, TEnum defaultValue)
            where TEnum : struct, Enum
        {
            return TryParseDefinedEnum(value, out TEnum parsed) ? parsed : defaultValue;
        }

        internal static bool TryParseDefinedEnum<TEnum>(string value, out TEnum result)
            where TEnum : struct, Enum
        {
            if (!string.IsNullOrWhiteSpace(value) &&
                Enum.TryParse<TEnum>(value.Trim(), ignoreCase: true, out var parsed) &&
                Enum.IsDefined(parsed))
            {
                result = parsed;
                return true;
            }

            result = default;
            return false;
        }
    }
}
