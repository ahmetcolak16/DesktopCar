namespace DesktopCar.Core
{
    public enum PetState
    {
        Idle,
        Roaming,
        ObservingCursor,
        Bored,
        SeekingCharge,
        Charging,
        GoToTarget,
        PerformingAction,
        Reacting
    }

    public enum ReactionKind
    {
        None,
        Curious,
        Panic
    }

    public enum BehaviorMode
    {
        Calm,
        Playful,
        Shy
    }

    public enum PersonalityProfile
    {
        Aloof,
        Balanced,
        Playful,
        Clingy,
        Curious
    }

    public enum PetMood
    {
        Calm,
        Curious,
        Skittish
    }

    public enum InteractionState
    {
        Passive,
        SeekAttention,
        SoftDisengage,
        Sulking,
        ReEngage,
        Rewarded
    }

    public enum EmotionCategory
    {
        Neutral,
        Attention,
        Happy,
        Love,
        Annoyed,
        ConfusedThinking
    }

    public enum SulkReactionKind
    {
        None,
        TurnAway,
        FreezeThenMove,
        SideStep
    }

    public enum RewardVariantKind
    {
        None,
        TightCircle,
        QuickArcReturn,
        BurstStop
    }

    public enum SoundCue
    {
        None,
        Click,
        Curious,
        Panic,
        Idle
    }

    public enum PlayfulStuntKind
    {
        HalfCircle = 0,
        FullCircle = 1,
        Random = 2
    }

    internal sealed class PersonalityTuning
    {
        public double AttentionTimeoutMultiplier { get; set; }
        public double SeekDurationMultiplier { get; set; }
        public double DisengageDurationMultiplier { get; set; }
        public double SulkDurationMultiplier { get; set; }
        public double ReEngageDurationMultiplier { get; set; }
        public double RewardDurationMultiplier { get; set; }
        public double OrbitRadiusMultiplier { get; set; }
        public double CursorComfortRadiusMultiplier { get; set; }
        public double CursorAttentionRadiusMultiplier { get; set; }
        public double CursorCloseObserveRadiusMultiplier { get; set; }
        public double CursorTriggerCooldownMultiplier { get; set; }
        public double ObservationCooldownMultiplier { get; set; }
        public double BoredomTimeoutMultiplier { get; set; }
        public double SeekSpeedMultiplier { get; set; }
        public double ReEngageSkipChance { get; set; }
        public double LookBackChance { get; set; }
        public double HesitationChance { get; set; }
        public double RewardIntensity { get; set; }
        public double SulkTurnAwayWeight { get; set; }
        public double SulkFreezeWeight { get; set; }
        public double SulkSideStepWeight { get; set; }
    }

    public enum CursorTriggerSource
    {
        None,
        Observe,
        CuriousReaction,
        PassiveReaction,
        PanicReaction
    }

}
