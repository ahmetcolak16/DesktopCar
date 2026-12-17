using static DesktopCar.Core.SimulationTime;
using System;
using System.Collections.Generic;
using System.Drawing;
using static DesktopCar.Core.SimulationTuning;
using static DesktopCar.Core.SimulationMath;
namespace DesktopCar.Core
{
    internal sealed class PresentationController
    {
        private readonly SimulationContext c;
        private SimulationState s => c.State;
        internal PresentationController(SimulationContext context) { c = context; }
        internal void TryShowEmotionBubble(EmotionCategory category, bool force)
        {
            if (c.Input.IsDragging || c.Input.IsMenuOpen || c.Options.AvailableBubbleIcons.Count == 0)
            {
                return;
            }

            var now = c.Now;
            if (!force && IsBefore(now, s._nextBubbleAllowedAt))
            {
                return;
            }

            List<string> candidates;
            if (!c.Options.EmotionIcons.TryGetValue(category, out candidates) || candidates.Count == 0)
            {
                return;
            }

            var validCandidates = new List<string>(candidates.Count);
            foreach (var candidate in candidates)
            {
                if (c.Options.AvailableBubbleIcons.Contains(candidate))
                {
                    validCandidates.Add(candidate);
                }
            }

            if (validCandidates.Count == 0)
            {
                return;
            }

            string selected = null;
            for (var attempt = 0; attempt < 4; attempt++)
            {
                var candidate = validCandidates[c.Random.Next(validCandidates.Count)];
                selected = candidate;
                if (!string.Equals(selected, s._lastBubbleIcon, StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }
            }

            if (selected == null)
            {
                return;
            }

            s._activeBubbleIcon = selected;
            s._lastBubbleIcon = selected;
            s._bubbleEndsAt = now.AddSeconds(force ? BubbleDefaultDurationSeconds * 1.15 : BubbleDefaultDurationSeconds);
            s._nextBubbleAllowedAt = now.AddSeconds(force ? BubbleDefaultCooldownSeconds * 0.45 : BubbleDefaultCooldownSeconds);
            c.Emit(SimulationEffectKind.Bubble, selected);
        }

        internal void ClearExpiredBubble(TimeSpan now)
        {
            if (s._activeBubbleIcon != null && IsDue(now, s._bubbleEndsAt))
            {
                s._activeBubbleIcon = null;
                c.Emit(SimulationEffectKind.Bubble, null);
            }
        }

        internal void TraceManualAvoidance(string message)
        {
            var now = c.Now;
            if (IsBefore(now, s._nextManualAvoidanceDebugAt)) return;
            s._nextManualAvoidanceDebugAt = now.AddMilliseconds(220);
            c.Emit(SimulationEffectKind.Log, message, "ManualAvoidance");
        }

        internal void TryQueueIdleSound(TimeSpan now)
        {
            if (c.Coordinator.State != PetState.Idle || IsBefore(now, s._nextIdleSoundAt))
            {
                return;
            }

            s._nextIdleSoundAt = now.AddSeconds(c.Motion.RandomBetween(7.0, 16.0));
            if (c.Random.NextDouble() < IdleSoundChance)
            {
                QueueSound(SoundCue.Idle);
            }
        }

        internal void QueueSound(SoundCue cue)
        {
            if (s._pendingSoundCue == SoundCue.None || cue == SoundCue.Click || cue == SoundCue.Panic)
            {
                s._pendingSoundCue = cue;
            }
        }

        internal void TryPlayQueuedSound()
        {
            if (c.IsMuted)
            {
                s._pendingSoundCue = SoundCue.None;
                return;
            }

            if (s._pendingSoundCue == SoundCue.None)
            {
                return;
            }

            var now = c.Now;
            if (Elapsed(now, s._lastSoundAt).TotalMilliseconds < 650)
            {
                return;
            }

            var cue = s._pendingSoundCue;
            s._pendingSoundCue = SoundCue.None;
            s._lastSoundAt = now;
            c.Emit(SimulationEffectKind.Sound, cue.ToString());
        }

        internal void TraceCircleAction(string message)
        {
            c.Emit(SimulationEffectKind.Log, message, "CircleAction");
        }

        internal void TraceCursorBehavior(string message)
        {
            c.Emit(SimulationEffectKind.Log, message, "CursorBehavior");
        }

    }
}
