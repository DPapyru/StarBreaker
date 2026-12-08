#nullable enable

using System;
using Microsoft.Xna.Framework;

namespace StarBreaker.Entities.Components;

[Flags]
public enum EntityActionIntent : uint
{
        None = 0,
        Primary = 1u << 0,
        Secondary = 1u << 1,
        Interact = 1u << 2,
        Jump = 1u << 3,
        Dash = 1u << 4,
}

public sealed class EntityInputComponent
{
        public Vector2 MoveIntent;
        public Vector2 AimIntent;
        public uint HeldActions;
        public uint PreviousActions;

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
        }
}
