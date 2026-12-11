#nullable enable

using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using StarBreaker.Input;
using StarBreaker.States;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证 GameSettings 运行时设置、步长计算、动作键位冲突解决与 InputSystem 状态查询的单元测试。
/// </summary>
[Collection("StaticSystems")]
public sealed class GameSettingsTests
{
        /// <summary>
        /// 在每个测试前重置静态 InputSystem 状态。
        /// </summary>
        public GameSettingsTests()
        {
                InputSystem.Shutdown();
                InputSystem.Reset();
        }

        /// <summary>
        /// 验证 GameSettings 的默认帧率、垂直同步、跳帧与全部默认动作绑定。
        /// </summary>
        [Fact]
        public void Defaults_InitializeExpectedSettingsAndActionBindings()
        {
                var settings = new GameSettings();

                Assert.Equal(GameSettings.Fps60, settings.TargetFps);
                Assert.Equal(TimeSpan.FromTicks(166667), settings.TargetElapsedTime);
                Assert.True(settings.VSyncEnabled);
                Assert.True(settings.FrameSkipEnabled);

                Assert.Equal(8, GameSettings.AllActions.Length);
                Assert.Equal(InputBinding.FromKey(Keys.W), settings.GetBinding(BindableAction.MoveUp));
                Assert.Equal(InputBinding.FromKey(Keys.S), settings.GetBinding(BindableAction.MoveDown));
                Assert.Equal(InputBinding.FromKey(Keys.A), settings.GetBinding(BindableAction.MoveLeft));
                Assert.Equal(InputBinding.FromKey(Keys.D), settings.GetBinding(BindableAction.MoveRight));
                Assert.Equal(InputBinding.FromKey(Keys.Space), settings.GetBinding(BindableAction.Jump));
                Assert.Equal(InputBinding.FromMouse(MouseButton.Left), settings.GetBinding(BindableAction.Attack));
                Assert.Equal(InputBinding.FromMouse(MouseButton.Right), settings.GetBinding(BindableAction.Attack2));
                Assert.Equal(InputBinding.None, settings.GetBinding(BindableAction.SpecialAttack));
                Assert.True(settings.GetBinding(BindableAction.SpecialAttack).IsNone);

                Assert.Equal("W", settings.GetBinding(BindableAction.MoveUp).ToDisplayString());
                Assert.Equal("Space", settings.GetBinding(BindableAction.Jump).ToDisplayString());
                Assert.Equal("MouseLeft", settings.GetBinding(BindableAction.Attack).ToDisplayString());
                Assert.Equal("MouseRight", settings.GetBinding(BindableAction.Attack2).ToDisplayString());
                Assert.Equal("None", settings.GetBinding(BindableAction.SpecialAttack).ToDisplayString());
                Assert.Equal("None", InputBinding.None.ToDisplayString());
        }

        /// <summary>
        /// 验证 30 与 60 FPS 切换及对应的 TargetElapsedTime 步长计算与非法帧率校验。
        /// </summary>
        [Fact]
        public void TargetFps_SwitchesBetween30And60AndValidatesValues()
        {
                var settings = new GameSettings();

                settings.SetTargetFps(GameSettings.Fps30);
                Assert.Equal(30, settings.TargetFps);
                Assert.Equal(TimeSpan.FromTicks(333333), settings.TargetElapsedTime);

                Assert.Equal(60, settings.ToggleTargetFps());
                Assert.Equal(60, settings.TargetFps);
                Assert.Equal(TimeSpan.FromTicks(166667), settings.TargetElapsedTime);

                Assert.Equal(30, settings.ToggleTargetFps());
                Assert.Equal(30, settings.TargetFps);

                settings.TargetFps = 60;
                Assert.Equal(60, settings.TargetFps);

                Assert.Throws<ArgumentOutOfRangeException>(() => settings.SetTargetFps(45));
                Assert.Throws<ArgumentOutOfRangeException>(() => settings.TargetFps = 0);
                Assert.Throws<ArgumentOutOfRangeException>(() => GameSettings.GetTargetElapsedTime(120));
        }

        /// <summary>
        /// 验证垂直同步与跳帧开关的直接设置与切换行为。
        /// </summary>
        [Fact]
        public void VSyncAndFrameSkip_ToggleExpectedFlags()
        {
                var settings = new GameSettings();

                Assert.False(settings.ToggleVSync());
                Assert.False(settings.VSyncEnabled);
                Assert.True(settings.ToggleVSync());
                Assert.True(settings.VSyncEnabled);

                Assert.False(settings.ToggleFrameSkip());
                Assert.False(settings.FrameSkipEnabled);
                Assert.True(settings.ToggleFrameSkip());
                Assert.True(settings.FrameSkipEnabled);
        }

        /// <summary>
        /// 验证 InputBinding 的空键规范化、类型字段隔离与可读文本输出。
        /// </summary>
        [Fact]
        public void InputBinding_NormalizesFieldsAndFormatsDisplayText()
        {
                InputBinding defaultValue = default;
                Assert.Equal(InputBinding.None, defaultValue);
                Assert.True(defaultValue.IsNone);
                Assert.Equal(InputBinding.None, InputBinding.FromKey(Keys.None));
                Assert.Equal(InputBinding.None, new InputBinding(InputBindingKind.Keyboard, Keys.None, MouseButton.Right));

                var keyBinding = new InputBinding(InputBindingKind.Keyboard, Keys.Space, MouseButton.Right);
                Assert.Equal(InputBinding.FromKey(Keys.Space), keyBinding);
                Assert.Equal(MouseButton.Left, keyBinding.MouseButton);
                Assert.False(keyBinding.IsNone);

                var mouseBinding = new InputBinding(InputBindingKind.Mouse, Keys.W, MouseButton.Middle);
                Assert.Equal(InputBinding.FromMouse(MouseButton.Middle), mouseBinding);
                Assert.Equal(Keys.None, mouseBinding.Key);
                Assert.Equal("MouseMiddle", mouseBinding.ToDisplayString());
        }

        /// <summary>
        /// 验证重绑定发生键位冲突时会清空原占用动作至 None，并支持同动作重绑与清空操作。
        /// </summary>
        [Fact]
        public void Rebinding_ClearsConflictingActionToNoneAndSupportsClearing()
        {
                var settings = new GameSettings();

                settings.BindKey(BindableAction.Jump, Keys.W);
                Assert.Equal(InputBinding.FromKey(Keys.W), settings.GetBinding(BindableAction.Jump));
                Assert.Equal(InputBinding.None, settings.GetBinding(BindableAction.MoveUp));
                Assert.True(settings.GetBinding(BindableAction.MoveUp).IsNone);

                settings.BindMouseButton(BindableAction.Attack2, MouseButton.Left);
                Assert.Equal(InputBinding.FromMouse(MouseButton.Left), settings.GetBinding(BindableAction.Attack2));
                Assert.Equal(InputBinding.None, settings.GetBinding(BindableAction.Attack));

                settings.BindKey(BindableAction.Jump, Keys.W);
                Assert.Equal(InputBinding.FromKey(Keys.W), settings.GetBinding(BindableAction.Jump));

                settings.BindKey(BindableAction.Attack, Keys.S);
                Assert.Equal(InputBinding.FromKey(Keys.S), settings.GetBinding(BindableAction.Attack));
                Assert.Equal(InputBinding.None, settings.GetBinding(BindableAction.MoveDown));

                settings.BindKey(BindableAction.SpecialAttack, Keys.Q);
                Assert.Equal(InputBinding.FromKey(Keys.Q), settings.GetBinding(BindableAction.SpecialAttack));

                settings.ClearBinding(BindableAction.Jump);
                Assert.Equal(InputBinding.None, settings.GetBinding(BindableAction.Jump));

                settings.BindKey(BindableAction.MoveLeft, Keys.None);
                Assert.Equal(InputBinding.None, settings.GetBinding(BindableAction.MoveLeft));
                Assert.Equal(InputBinding.None, settings.GetBinding(BindableAction.MoveUp));
        }

        /// <summary>
        /// 验证 ResetBindingsToDefaults 与 ResetToDefaults 对绑定及运行时设置的重置范围。
        /// </summary>
        [Fact]
        public void ResetMethods_RestoreBindingsAndRuntimeSettingsAsExpected()
        {
                var settings = new GameSettings();
                settings.SetTargetFps(30);
                settings.VSyncEnabled = false;
                settings.FrameSkipEnabled = false;
                settings.BindKey(BindableAction.Jump, Keys.W);
                settings.ClearBinding(BindableAction.Attack);
                settings.BindKey(BindableAction.SpecialAttack, Keys.Q);

                settings.ResetBindingsToDefaults();
                Assert.Equal(30, settings.TargetFps);
                Assert.False(settings.VSyncEnabled);
                Assert.False(settings.FrameSkipEnabled);
                Assert.Equal(InputBinding.FromKey(Keys.W), settings.GetBinding(BindableAction.MoveUp));
                Assert.Equal(InputBinding.FromKey(Keys.Space), settings.GetBinding(BindableAction.Jump));
                Assert.Equal(InputBinding.FromMouse(MouseButton.Left), settings.GetBinding(BindableAction.Attack));
                Assert.Equal(InputBinding.None, settings.GetBinding(BindableAction.SpecialAttack));

                settings.BindKey(BindableAction.MoveRight, Keys.E);
                settings.ResetToDefaults();
                Assert.Equal(60, settings.TargetFps);
                Assert.True(settings.VSyncEnabled);
                Assert.True(settings.FrameSkipEnabled);
                Assert.Equal(InputBinding.FromKey(Keys.D), settings.GetBinding(BindableAction.MoveRight));
        }

        /// <summary>
        /// 验证传入未定义 BindableAction 时抛出 ArgumentOutOfRangeException。
        /// </summary>
        /// <param name="rawAction">用于构造未定义枚举值的整数。</param>
        [Theory]
        [InlineData(-1)]
        [InlineData(99)]
        public void InvalidAction_ThrowsArgumentOutOfRangeException(int rawAction)
        {
                var settings = new GameSettings();
                var invalidAction = (BindableAction)rawAction;

                Assert.Throws<ArgumentOutOfRangeException>(() => settings.GetBinding(invalidAction));
                Assert.Throws<ArgumentOutOfRangeException>(() => settings.SetBinding(invalidAction, InputBinding.None));
                Assert.Throws<ArgumentOutOfRangeException>(() => settings.ClearBinding(invalidAction));
                Assert.Throws<ArgumentOutOfRangeException>(() => GameSettings.GetDefaultBinding(invalidAction));
                Assert.Throws<ArgumentOutOfRangeException>(() => settings.IsActionDown(invalidAction));
                Assert.Throws<ArgumentOutOfRangeException>(() => settings.IsActionPressed(invalidAction));
                Assert.Throws<ArgumentOutOfRangeException>(() => settings.IsActionReleased(invalidAction));
        }

        /// <summary>
        /// 验证基于 InputSystem 的键盘、鼠标动作边沿查询与 None 绑定安全返回 false。
        /// </summary>
        [Fact]
        public void ActionQueries_ReadKeyboardMouseAndNoneBindingsAcrossFrames()
        {
                var settings = new GameSettings();
                var viewport = new Rectangle(0, 0, 800, 600);
                var releasedMouse = new MouseState();
                var leftPressedMouse = new MouseState(
                        10,
                        20,
                        0,
                        ButtonState.Pressed,
                        ButtonState.Released,
                        ButtonState.Released,
                        ButtonState.Released,
                        ButtonState.Released
                );

                settings.BindKey(BindableAction.Jump, Keys.W);

                InputSystem.Update(true, viewport, new KeyboardState(Keys.W), leftPressedMouse);
                Assert.False(settings.IsActionDown(BindableAction.MoveUp));
                Assert.False(settings.IsActionPressed(BindableAction.MoveUp));
                Assert.False(settings.IsActionReleased(BindableAction.MoveUp));
                Assert.True(settings.IsActionDown(BindableAction.Jump));
                Assert.True(settings.IsActionPressed(BindableAction.Jump));
                Assert.False(settings.IsActionReleased(BindableAction.Jump));
                Assert.True(settings.IsActionDown(BindableAction.Attack));
                Assert.False(settings.IsActionPressed(BindableAction.Attack));
                Assert.False(settings.IsActionDown(BindableAction.SpecialAttack));
                Assert.False(settings.IsActionPressed(BindableAction.SpecialAttack));
                Assert.False(settings.IsActionReleased(BindableAction.SpecialAttack));

                InputSystem.Update(true, viewport, new KeyboardState(Keys.W), releasedMouse);
                Assert.True(settings.IsActionDown(BindableAction.Jump));
                Assert.False(settings.IsActionPressed(BindableAction.Jump));
                Assert.False(settings.IsActionReleased(BindableAction.Jump));
                Assert.False(settings.IsActionDown(BindableAction.Attack));
                Assert.True(settings.IsActionReleased(BindableAction.Attack));

                InputSystem.Update(true, viewport, new KeyboardState(), leftPressedMouse);
                Assert.False(settings.IsActionDown(BindableAction.Jump));
                Assert.True(settings.IsActionReleased(BindableAction.Jump));
                Assert.True(settings.IsActionDown(BindableAction.Attack));
                Assert.True(settings.IsActionPressed(BindableAction.Attack));

                settings.BindMouseButton(BindableAction.MoveRight, MouseButton.Right);
                var rightPressedMouse = new MouseState(
                        10,
                        20,
                        0,
                        ButtonState.Released,
                        ButtonState.Released,
                        ButtonState.Pressed,
                        ButtonState.Released,
                        ButtonState.Released
                );
                InputSystem.Update(true, viewport, new KeyboardState(), rightPressedMouse);
                Assert.True(settings.IsActionPressed(BindableAction.MoveRight));
                Assert.True(settings.IsActionDown(BindableAction.MoveRight));
                Assert.False(settings.IsActionDown(BindableAction.Attack2));
                Assert.False(settings.IsActionPressed(BindableAction.Attack2));
                Assert.False(settings.IsActionReleased(BindableAction.Attack2));
        }
}
