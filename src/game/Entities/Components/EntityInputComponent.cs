#nullable enable

using System;
using Microsoft.Xna.Framework;
using StarBreaker.Input;

namespace StarBreaker.Entities.Components;

[Flags]
public enum EntityActionIntent : uint
{
        None = 0,
        Attack = 1u << 0,
        Attack2 = 1u << 1,
        SpecialAttack = 1u << 2,
        Jump = 1u << 3,
        Interact = 1u << 4,
}

public sealed partial class EntityInputComponent
{
        public const int DefaultHistoryCapacity = 128;
        public const float DefaultBufferSeconds = 0.15f;
        public const int ActionSlotCount = 5;

        public Vector2 MoveIntent;
        public Vector2 AimIntent;
        public uint HeldActions;
        public uint PreviousActions;
        public int _facingX = 1;
        public float _elapsedTime;
        public long _consumedSequenceId;
        public InputDirection8 _currentWorldDirection;

        public int FacingX => _facingX;
        public float ElapsedTime => _elapsedTime;
        public long ConsumedSequenceId => _consumedSequenceId;
        public InputDirection8 CurrentWorldDirection => _currentWorldDirection;

        public EntityInputComponent()
                : this(DefaultHistoryCapacity)
        {
        }

        public EntityInputComponent(int historyCapacity)
        {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(historyCapacity);
                _history = new InputFrameRecord[historyCapacity];
                _historyFrameStartTimes = new float[historyCapacity];
        }

        public void BeginFrame()
        {
                PreviousActions = HeldActions;
                HeldActions = 0;
                MoveIntent = Vector2.Zero;
        }

        public void SetMoveIntent(Vector2 move, bool clampMagnitude = true)
        {
                if (clampMagnitude && move.LengthSquared() > 1f)
                {
                        move.Normalize();
                }

                MoveIntent = move;
        }

        public void SetAction(EntityActionIntent action, bool active)
        {
                SetActionMask((uint)action, active);
        }

        public void SetActionMask(uint mask, bool active)
        {
                if (active)
                {
                        HeldActions |= mask;
                        return;
                }

                HeldActions &= ~mask;
        }

        public void SetFacingX(int facingX)
        {
                _facingX = InputDirectionHelper.NormalizeFacingX(facingX);
        }

        public void UpdateFrame(
                float dt,
                Vector2 moveIntent,
                uint heldActions,
                int? facingX = null,
                bool clampMagnitude = true
        )
        {
                if (!float.IsFinite(dt) || dt < 0f)
                {
                        throw new ArgumentOutOfRangeException(nameof(dt));
                }

                BeginFrame();
                SetMoveIntent(moveIntent, clampMagnitude);
                HeldActions = heldActions;
                if (facingX is int requestedFacingX)
                {
                        SetFacingX(requestedFacingX);
                }

                CommitFrame(dt);
        }

        public void CommitFrame(float dt)
        {
                if (!float.IsFinite(dt) || dt < 0f)
                {
                        throw new ArgumentOutOfRangeException(nameof(dt));
                }

                _elapsedTime += dt;
                InputDirection8 worldDirection = InputDirectionHelper.FromVector(MoveIntent);
                _currentWorldDirection = worldDirection;
                UpdateHoldDurations(dt, worldDirection);
                RecordFrameHistory(worldDirection, dt);
        }

        public bool IsHeld(EntityActionIntent action) => IsHeldMask((uint)action);

        public bool IsPressed(EntityActionIntent action) => IsPressedMask((uint)action);

        public bool IsReleased(EntityActionIntent action) => IsReleasedMask((uint)action);

        public bool IsHeldMask(uint mask) => (HeldActions & mask) != 0;

        public bool IsPressedMask(uint mask) => (HeldActions & ~PreviousActions & mask) != 0;

        public bool IsReleasedMask(uint mask) => (~HeldActions & PreviousActions & mask) != 0;

        public void Reset()
        {
                MoveIntent = Vector2.Zero;
                AimIntent = Vector2.Zero;
                HeldActions = 0;
                PreviousActions = 0;
                _facingX = 1;
                _elapsedTime = 0f;
                _consumedSequenceId = 0;
                _currentWorldDirection = InputDirection8.Neutral;
                ResetHistoryAndHolds();
        }
}
