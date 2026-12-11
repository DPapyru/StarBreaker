#nullable enable

using System;
using Microsoft.Xna.Framework.Input;
using StarBreaker.Input;

namespace StarBreaker.States;

public enum BindableAction
{
        MoveUp = 0,
        MoveDown = 1,
        MoveLeft = 2,
        MoveRight = 3,
        Jump = 4,
        Attack = 5,
        Attack2 = 6,
        SpecialAttack = 7,
}

public enum InputBindingKind
{
        None = 0,
        Keyboard = 1,
        Mouse = 2,
}

public readonly record struct InputBinding
{
        public static readonly InputBinding None;

        public InputBindingKind Kind { get; }
        public Keys Key { get; }
        public MouseButton MouseButton { get; }
        public bool IsNone => Kind == InputBindingKind.None;

        public InputBinding(InputBindingKind kind, Keys key, MouseButton mouseButton)
        {
                if (kind == InputBindingKind.Keyboard && key != Keys.None)
                {
                        Kind = InputBindingKind.Keyboard;
                        Key = key;
                        MouseButton = default;
                        return;
                }

                if (kind == InputBindingKind.Mouse)
                {
                        Kind = InputBindingKind.Mouse;
                        Key = Keys.None;
                        MouseButton = mouseButton;
                        return;
                }

                Kind = InputBindingKind.None;
                Key = Keys.None;
                MouseButton = default;
        }

        public static InputBinding FromKey(Keys key)
        {
                return key == Keys.None
                        ? None
                        : new InputBinding(InputBindingKind.Keyboard, key, default);
        }

        public static InputBinding FromMouse(MouseButton button)
        {
                return new InputBinding(InputBindingKind.Mouse, Keys.None, button);
        }

        public string ToDisplayString()
        {
                return Kind switch
                {
                        InputBindingKind.Keyboard => Key.ToString(),
                        InputBindingKind.Mouse => $"Mouse{MouseButton}",
                        _ => "None",
                };
        }
}

// TODO(#27): 测试期设置仅在当前运行内存生效，后续接入本地配置文件持久化
public sealed class GameSettings
{
        public const int Fps30 = 30;
        public const int Fps60 = 60;
        public const int DefaultTargetFps = Fps60;

        public static readonly BindableAction[] AllActions = Enum.GetValues<BindableAction>();

        public readonly InputBinding[] _bindings = new InputBinding[AllActions.Length];
        public int _targetFps = DefaultTargetFps;

        public GameSettings()
        {
                ResetToDefaults();
        }

        public int TargetFps
        {
                get => _targetFps;
                set => SetTargetFps(value);
        }

        public TimeSpan TargetElapsedTime => GetTargetElapsedTime(_targetFps);
        public bool VSyncEnabled { get; set; } = true;
        public bool FrameSkipEnabled { get; set; } = true;

        public static void ValidateTargetFps(int fps)
        {
                if (fps != Fps30 && fps != Fps60)
                {
                        throw new ArgumentOutOfRangeException(nameof(fps), fps, "TargetFps must be 30 or 60.");
                }
        }

        public static TimeSpan GetTargetElapsedTime(int fps)
        {
                ValidateTargetFps(fps);
                return TimeSpan.FromTicks((long)Math.Round(TimeSpan.TicksPerSecond / (double)fps));
        }

        public static int GetActionIndex(BindableAction action)
        {
                if (!Enum.IsDefined(action))
                {
                        throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown bindable action.");
                }

                return (int)action;
        }

        public static InputBinding GetDefaultBinding(BindableAction action)
        {
                return action switch
                {
                        BindableAction.MoveUp => InputBinding.FromKey(Keys.W),
                        BindableAction.MoveDown => InputBinding.FromKey(Keys.S),
                        BindableAction.MoveLeft => InputBinding.FromKey(Keys.A),
                        BindableAction.MoveRight => InputBinding.FromKey(Keys.D),
                        BindableAction.Jump => InputBinding.FromKey(Keys.Space),
                        BindableAction.Attack => InputBinding.FromMouse(MouseButton.Left),
                        BindableAction.Attack2 => InputBinding.FromMouse(MouseButton.Right),
                        // TODO(#41): 待确定特殊攻击默认键位并接入动作系统
                        BindableAction.SpecialAttack => InputBinding.None,
                        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown bindable action."),
                };
        }

        public void SetTargetFps(int fps)
        {
                ValidateTargetFps(fps);
                _targetFps = fps;
        }

        public int ToggleTargetFps()
        {
                _targetFps = _targetFps == Fps60 ? Fps30 : Fps60;
                return _targetFps;
        }

        public bool ToggleVSync()
        {
                VSyncEnabled = !VSyncEnabled;
                return VSyncEnabled;
        }

        public bool ToggleFrameSkip()
        {
                FrameSkipEnabled = !FrameSkipEnabled;
                return FrameSkipEnabled;
        }

        public InputBinding GetBinding(BindableAction action)
        {
                return _bindings[GetActionIndex(action)];
        }

        public void SetBinding(BindableAction action, InputBinding binding)
        {
                int targetIndex = GetActionIndex(action);
                if (!binding.IsNone)
                {
                        ClearConflictingBindings(targetIndex, binding);
                }

                _bindings[targetIndex] = binding;
        }

        public void BindKey(BindableAction action, Keys key)
        {
                SetBinding(action, InputBinding.FromKey(key));
        }

        public void BindMouseButton(BindableAction action, MouseButton button)
        {
                SetBinding(action, InputBinding.FromMouse(button));
        }

        public void ClearBinding(BindableAction action)
        {
                SetBinding(action, InputBinding.None);
        }

        public void ResetBindingsToDefaults()
        {
                for (int i = 0; i < AllActions.Length; ++i)
                {
                        BindableAction action = AllActions[i];
                        _bindings[(int)action] = GetDefaultBinding(action);
                }
        }

        public void ResetToDefaults()
        {
                _targetFps = DefaultTargetFps;
                VSyncEnabled = true;
                FrameSkipEnabled = true;
                ResetBindingsToDefaults();
        }

        public bool IsActionDown(BindableAction action)
        {
                InputBinding binding = GetBinding(action);
                return binding.Kind switch
                {
                        InputBindingKind.Keyboard => InputSystem.IsKeyDown(binding.Key),
                        InputBindingKind.Mouse => InputSystem.IsMouseDown(binding.MouseButton),
                        _ => false,
                };
        }

        public bool IsActionPressed(BindableAction action)
        {
                InputBinding binding = GetBinding(action);
                return binding.Kind switch
                {
                        InputBindingKind.Keyboard => InputSystem.IsKeyPressed(binding.Key),
                        InputBindingKind.Mouse => InputSystem.IsMousePressed(binding.MouseButton),
                        _ => false,
                };
        }

        public bool IsActionReleased(BindableAction action)
        {
                InputBinding binding = GetBinding(action);
                return binding.Kind switch
                {
                        InputBindingKind.Keyboard => InputSystem.IsKeyReleased(binding.Key),
                        InputBindingKind.Mouse => InputSystem.IsMouseReleased(binding.MouseButton),
                        _ => false,
                };
        }

        public void ClearConflictingBindings(int targetIndex, InputBinding binding)
        {
                for (int i = 0; i < _bindings.Length; ++i)
                {
                        if (i != targetIndex && _bindings[i] == binding)
                        {
                                _bindings[i] = InputBinding.None;
                        }
                }
        }
}
