#nullable enable

using System;
using Microsoft.Xna.Framework;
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
}
