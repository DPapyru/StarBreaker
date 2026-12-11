#nullable enable

using System;
using Microsoft.Xna.Framework;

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
                if (kind == InputHoldTargetKind.Action && actionMask != 0u)
                {
                        Kind = InputHoldTargetKind.Action;
                        ActionMask = actionMask;
                        WorldDirection = InputDirection8.Neutral;
                        RelativeDirection = RelativeInputDirection.Neutral;
                        return;
                }

                if (kind == InputHoldTargetKind.WorldDirection && worldDirection != InputDirection8.Neutral)
                {
                        Kind = InputHoldTargetKind.WorldDirection;
                        ActionMask = 0u;
                        WorldDirection = worldDirection;
                        RelativeDirection = RelativeInputDirection.Neutral;
                        return;
                }

                if (kind == InputHoldTargetKind.RelativeDirection && relativeDirection != RelativeInputDirection.Neutral)
                {
                        Kind = InputHoldTargetKind.RelativeDirection;
                        ActionMask = 0u;
                        WorldDirection = InputDirection8.Neutral;
                        RelativeDirection = relativeDirection;
                        return;
                }

                Kind = InputHoldTargetKind.None;
                ActionMask = 0u;
                WorldDirection = InputDirection8.Neutral;
                RelativeDirection = RelativeInputDirection.Neutral;
        }

        public static InputHoldTarget FromActionMask(uint actionMask)
        {
                return actionMask == 0u
                        ? None
                        : new InputHoldTarget(
                                InputHoldTargetKind.Action,
                                actionMask,
                                InputDirection8.Neutral,
                                RelativeInputDirection.Neutral
                        );
        }

        public static InputHoldTarget FromWorldDirection(InputDirection8 direction)
        {
                return direction == InputDirection8.Neutral
                        ? None
                        : new InputHoldTarget(
                                InputHoldTargetKind.WorldDirection,
                                0u,
                                direction,
                                RelativeInputDirection.Neutral
                        );
        }

        public static InputHoldTarget FromRelativeDirection(RelativeInputDirection direction)
        {
                return direction == RelativeInputDirection.Neutral
                        ? None
                        : new InputHoldTarget(
                                InputHoldTargetKind.RelativeDirection,
                                0u,
                                InputDirection8.Neutral,
                                direction
                        );
        }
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

public static class InputDirectionHelper
{
        public static readonly byte[] CardinalMasks = [0, 1, 3, 2, 6, 4, 12, 8, 9];

        public static int NormalizeFacingX(int facingX) => facingX < 0 ? -1 : 1;

        public static InputDirection8 FromVector(Vector2 move, float deadzone = 0.25f)
        {
                float clampedDeadzone = deadzone > 0f ? deadzone : 0f;
                float lengthSquared = move.LengthSquared();
                if (!float.IsFinite(lengthSquared) || lengthSquared <= 0f || lengthSquared < clampedDeadzone * clampedDeadzone)
                {
                        return InputDirection8.Neutral;
                }

                float stepFloat = (MathF.Atan2(move.Y, move.X) + (MathF.PI * 0.5f)) / (MathF.PI * 0.25f);
                int step = (int)MathF.Round(stepFloat, MidpointRounding.AwayFromZero) & 7;
                return (InputDirection8)(step + 1);
        }

        public static int ToStepIndex(InputDirection8 direction)
        {
                int value = (int)direction;
                return value is >= 1 and <= 8 ? value - 1 : -1;
        }

        public static int SignedDeltaSteps(InputDirection8 from, InputDirection8 to)
        {
                int fromStep = ToStepIndex(from);
                int toStep = ToStepIndex(to);
                if (fromStep < 0 || toStep < 0)
                {
                        return 0;
                }

                int delta = (toStep - fromStep + 8) & 7;
                if (delta == 0 || delta == 4)
                {
                        return 0;
                }

                return delta > 4 ? delta - 8 : delta;
        }

        public static bool MatchesRelative(
                InputDirection8 worldDirection,
                RelativeInputDirection relative,
                int facingX,
                bool allowDiagonalTolerance = true
        )
        {
                if (relative == RelativeInputDirection.Neutral)
                {
                        return worldDirection == InputDirection8.Neutral;
                }

                InputDirection8 targetCardinal = ResolveRelativeCardinal(relative, facingX);
                if (targetCardinal == InputDirection8.Neutral)
                {
                        return false;
                }

                return allowDiagonalTolerance
                        ? HasWorldDirectionComponent(worldDirection, targetCardinal)
                        : worldDirection == targetCardinal;
        }

        public static InputDirection8 ResolveRelativeCardinal(RelativeInputDirection relative, int facingX)
        {
                int normalizedFacing = NormalizeFacingX(facingX);
                return relative switch
                {
                        RelativeInputDirection.Forward => normalizedFacing > 0 ? InputDirection8.E : InputDirection8.W,
                        RelativeInputDirection.Back => normalizedFacing > 0 ? InputDirection8.W : InputDirection8.E,
                        RelativeInputDirection.Up => InputDirection8.N,
                        RelativeInputDirection.Down => InputDirection8.S,
                        _ => InputDirection8.Neutral,
                };
        }

        public static bool HasWorldDirectionComponent(InputDirection8 current, InputDirection8 target)
        {
                if (current == InputDirection8.Neutral || target == InputDirection8.Neutral)
                {
                        return false;
                }

                byte currentMask = GetCardinalMask(current);
                byte targetMask = GetCardinalMask(target);
                return targetMask != 0 && (currentMask & targetMask) == targetMask;
        }

        public static byte GetCardinalMask(InputDirection8 direction)
        {
                int index = (int)direction;
                return (uint)index < (uint)CardinalMasks.Length ? CardinalMasks[index] : (byte)0;
        }
}
