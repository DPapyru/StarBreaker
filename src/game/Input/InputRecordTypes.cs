#nullable enable

namespace StarBreaker.Input;

public enum InputDirection8 : byte
{
        Neutral = 0,
        N = 1,
        NE = 2,
        E = 3,
        SE = 4,
        S = 5,
        SW = 6,
        W = 7,
        NW = 8,
}

public enum RelativeInputDirection : byte
{
        Neutral = 0,
        Forward = 1,
        Back = 2,
        Up = 3,
        Down = 4,
}

public enum InputHoldTargetKind : byte
{
        None = 0,
        Action = 1,
        WorldDirection = 2,
        RelativeDirection = 3,
}

public readonly record struct InputHoldTarget
{
        public static readonly InputHoldTarget None;

        public InputHoldTargetKind Kind { get; }
        public uint ActionMask { get; }
        public InputDirection8 WorldDirection { get; }
        public RelativeInputDirection RelativeDirection { get; }
        public bool IsNone => Kind == InputHoldTargetKind.None;

        public InputHoldTarget(
                InputHoldTargetKind kind,
                uint actionMask,
                InputDirection8 worldDirection,
                RelativeInputDirection relativeDirection
        )
        {
                (Kind, ActionMask, WorldDirection, RelativeDirection) = kind switch
                {
                        InputHoldTargetKind.Action when actionMask != 0u =>
                                (kind, actionMask, InputDirection8.Neutral, RelativeInputDirection.Neutral),
                        InputHoldTargetKind.WorldDirection when worldDirection != InputDirection8.Neutral =>
                                (kind, 0u, worldDirection, RelativeInputDirection.Neutral),
                        InputHoldTargetKind.RelativeDirection when relativeDirection != RelativeInputDirection.Neutral =>
                                (kind, 0u, InputDirection8.Neutral, relativeDirection),
                        _ => (InputHoldTargetKind.None, 0u, InputDirection8.Neutral, RelativeInputDirection.Neutral),
                };
        }

        public static InputHoldTarget FromActionMask(uint actionMask) =>
                new(InputHoldTargetKind.Action, actionMask, InputDirection8.Neutral, RelativeInputDirection.Neutral);

        public static InputHoldTarget FromWorldDirection(InputDirection8 direction) =>
                new(InputHoldTargetKind.WorldDirection, 0u, direction, RelativeInputDirection.Neutral);

        public static InputHoldTarget FromRelativeDirection(RelativeInputDirection direction) =>
                new(InputHoldTargetKind.RelativeDirection, 0u, InputDirection8.Neutral, direction);
}

public readonly record struct InputFrameRecord(
        long SequenceId,
        float Time,
        InputDirection8 WorldDirection,
        int FacingX,
        uint HeldActions,
        uint PressedActions,
        uint ReleasedActions
);

public readonly record struct InputMatchResult(
        bool Matched,
        long ConsumedSequenceId,
        uint TriggerActionMask,
        float MatchedTime
)
{
        public static readonly InputMatchResult None;
}
