#nullable enable

using System;
using Microsoft.Xna.Framework;
using StarBreaker.Entities.Components;
using StarBreaker.States;

namespace StarBreaker.Input;

public static partial class PlayerInputBridge
{
        public static bool IsBindingCapturedByUi(GameSettings settings, BindableAction action)
        {
                ArgumentNullException.ThrowIfNull(settings);
                return settings.GetBinding(action).Kind switch
                {
                        InputBindingKind.Keyboard => InputSystem.UiCapturedKeyboard,
                        InputBindingKind.Mouse => InputSystem.UiCapturedMouse,
                        _ => false,
                };
        }

        public static bool IsGameplayActionDown(GameSettings settings, BindableAction action)
        {
                return !IsBindingCapturedByUi(settings, action) && settings.IsActionDown(action);
        }

        public static bool IsGameplayActionPressed(GameSettings settings, BindableAction action)
        {
                return !IsBindingCapturedByUi(settings, action) && settings.IsActionPressed(action);
        }

        public static bool IsGameplayActionReleased(GameSettings settings, BindableAction action)
        {
                return !IsBindingCapturedByUi(settings, action) && settings.IsActionReleased(action);
        }

        public static float ReadActionAxis(
                GameSettings settings,
                BindableAction negativeAction,
                BindableAction positiveAction
        )
        {
                float value = 0f;
                if (IsGameplayActionDown(settings, negativeAction))
                {
                        value -= 1f;
                }

                if (IsGameplayActionDown(settings, positiveAction))
                {
                        value += 1f;
                }

                return value;
        }

        public static Vector2 ReadMoveAxis(GameSettings settings)
        {
                return new Vector2(
                        ReadActionAxis(settings, BindableAction.MoveLeft, BindableAction.MoveRight),
                        ReadActionAxis(settings, BindableAction.MoveUp, BindableAction.MoveDown)
                );
        }

        public static uint SampleActions(GameSettings settings)
        {
                ArgumentNullException.ThrowIfNull(settings);
                uint mask = 0u;
                if (IsGameplayActionDown(settings, BindableAction.Attack))
                {
                        mask |= (uint)EntityActionIntent.Attack;
                }

                if (IsGameplayActionDown(settings, BindableAction.Attack2))
                {
                        mask |= (uint)EntityActionIntent.Attack2;
                }

                if (IsGameplayActionDown(settings, BindableAction.SpecialAttack))
                {
                        mask |= (uint)EntityActionIntent.SpecialAttack;
                }

                if (IsGameplayActionDown(settings, BindableAction.Jump))
                {
                        mask |= (uint)EntityActionIntent.Jump;
                }

                return mask;
        }

        public static int ResolveFacingX(Vector2 moveAxis, int currentFacingX)
        {
                if (moveAxis.X < 0f)
                {
                        return -1;
                }

                if (moveAxis.X > 0f)
                {
                        return 1;
                }

                return InputDirectionHelper.NormalizeFacingX(currentFacingX);
        }

        public static void SampleInto(GameSettings settings, EntityInputComponent input, float dt)
        {
                SampleInto(settings, input, dt, lockFacing: false);
        }

        public static void SampleInto(
                GameSettings settings,
                EntityInputComponent input,
                float dt,
                bool lockFacing
        )
        {
                ArgumentNullException.ThrowIfNull(settings);
                ArgumentNullException.ThrowIfNull(input);

                Vector2 moveAxis = ReadMoveAxis(settings);
                uint heldActions = SampleActions(settings);
                int facingX = lockFacing
                        ? InputDirectionHelper.NormalizeFacingX(input.FacingX)
                        : ResolveFacingX(moveAxis, input.FacingX);
                input.UpdateFrame(dt, moveAxis, heldActions, facingX);
        }
}
