#nullable enable

using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using StarBreaker.Entities.Components;
using StarBreaker.Input;
using StarBreaker.Players;
using StarBreaker.States;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证 PlayerInputBridge 的 UI 捕获屏蔽、玩法动作查询、移动轴采样与特殊攻击默认/自定义键位行为的单元测试。
/// </summary>
[Collection("StaticSystems")]
public sealed class PlayerInputBridgeTests : IDisposable
{
        private static readonly Rectangle Viewport = new(0, 0, 800, 600);

        /// <summary>
        /// 在每个测试前重置静态 InputSystem 状态。
        /// </summary>
        public PlayerInputBridgeTests()
        {
                InputSystem.Shutdown();
                InputSystem.Reset();
        }

        /// <summary>
        /// 在每个测试后重置静态 InputSystem 状态。
        /// </summary>
        public void Dispose()
        {
                InputSystem.Shutdown();
                InputSystem.Reset();
        }

        /// <summary>
        /// 验证传入空设置实例或未定义 BindableAction 时抛出预期异常。
        /// </summary>
        [Fact]
        public void Methods_ValidateNullSettingsAndInvalidAction()
        {
                var settings = new GameSettings();
                var invalidAction = (BindableAction)99;

                Assert.Throws<ArgumentNullException>(() => PlayerInputBridge.IsBindingCapturedByUi(null!, BindableAction.Jump));
                Assert.Throws<ArgumentNullException>(() => PlayerInputBridge.IsGameplayActionDown(null!, BindableAction.Jump));
                Assert.Throws<ArgumentNullException>(() => PlayerInputBridge.IsGameplayActionPressed(null!, BindableAction.Jump));
                Assert.Throws<ArgumentNullException>(() => PlayerInputBridge.IsGameplayActionReleased(null!, BindableAction.Jump));
                Assert.Throws<ArgumentNullException>(() => PlayerInputBridge.ReadActionAxis(null!, BindableAction.MoveLeft, BindableAction.MoveRight));
                Assert.Throws<ArgumentNullException>(() => PlayerInputBridge.ReadMoveAxis(null!));

                Assert.Throws<ArgumentOutOfRangeException>(() => PlayerInputBridge.IsBindingCapturedByUi(settings, invalidAction));
                Assert.Throws<ArgumentOutOfRangeException>(() => PlayerInputBridge.IsGameplayActionDown(settings, invalidAction));
                Assert.Throws<ArgumentOutOfRangeException>(() => PlayerInputBridge.IsGameplayActionPressed(settings, invalidAction));
                Assert.Throws<ArgumentOutOfRangeException>(() => PlayerInputBridge.IsGameplayActionReleased(settings, invalidAction));
                Assert.Throws<ArgumentOutOfRangeException>(() => PlayerInputBridge.ReadActionAxis(settings, invalidAction, BindableAction.MoveRight));
                Assert.Throws<ArgumentOutOfRangeException>(() => PlayerInputBridge.ReadActionAxis(settings, BindableAction.MoveLeft, invalidAction));
        }

        /// <summary>
        /// 验证键盘与鼠标绑定按各自设备对应的 UI 捕获标志独立隔离，并在改键跨设备时跟随新绑定类型。
        /// </summary>
        [Fact]
        public void UiCapture_IsolatesKeyboardAndMouseByCurrentBindingKind()
        {
                var settings = new GameSettings();

                UpdateInput(CreateMouse());
                UpdateInput(CreateMouse(left: ButtonState.Pressed), Keys.W);
                Assert.False(PlayerInputBridge.IsBindingCapturedByUi(settings, BindableAction.MoveUp));
                Assert.False(PlayerInputBridge.IsBindingCapturedByUi(settings, BindableAction.Attack));
                Assert.True(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.MoveUp));
                Assert.True(PlayerInputBridge.IsGameplayActionPressed(settings, BindableAction.MoveUp));
                Assert.True(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.Attack));
                Assert.True(PlayerInputBridge.IsGameplayActionPressed(settings, BindableAction.Attack));

                InputSystem.UiCapturedKeyboard = true;
                InputSystem.UiCapturedMouse = false;
                Assert.True(PlayerInputBridge.IsBindingCapturedByUi(settings, BindableAction.MoveUp));
                Assert.False(PlayerInputBridge.IsBindingCapturedByUi(settings, BindableAction.Attack));
                Assert.False(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.MoveUp));
                Assert.False(PlayerInputBridge.IsGameplayActionPressed(settings, BindableAction.MoveUp));
                Assert.True(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.Attack));
                Assert.True(PlayerInputBridge.IsGameplayActionPressed(settings, BindableAction.Attack));

                InputSystem.UiCapturedKeyboard = false;
                InputSystem.UiCapturedMouse = true;
                Assert.False(PlayerInputBridge.IsBindingCapturedByUi(settings, BindableAction.MoveUp));
                Assert.True(PlayerInputBridge.IsBindingCapturedByUi(settings, BindableAction.Attack));
                Assert.True(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.MoveUp));
                Assert.True(PlayerInputBridge.IsGameplayActionPressed(settings, BindableAction.MoveUp));
                Assert.False(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.Attack));
                Assert.False(PlayerInputBridge.IsGameplayActionPressed(settings, BindableAction.Attack));

                settings.BindKey(BindableAction.Attack, Keys.J);
                settings.BindMouseButton(BindableAction.Jump, MouseButton.Middle);
                UpdateInput(CreateMouse(middle: ButtonState.Pressed), Keys.J);

                InputSystem.UiCapturedKeyboard = true;
                InputSystem.UiCapturedMouse = false;
                Assert.True(PlayerInputBridge.IsBindingCapturedByUi(settings, BindableAction.Attack));
                Assert.False(PlayerInputBridge.IsBindingCapturedByUi(settings, BindableAction.Jump));
                Assert.False(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.Attack));
                Assert.True(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.Jump));

                InputSystem.UiCapturedKeyboard = false;
                InputSystem.UiCapturedMouse = true;
                Assert.False(PlayerInputBridge.IsBindingCapturedByUi(settings, BindableAction.Attack));
                Assert.True(PlayerInputBridge.IsBindingCapturedByUi(settings, BindableAction.Jump));
                Assert.True(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.Attack));
                Assert.False(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.Jump));
        }

        /// <summary>
        /// 验证玩法动作 Down、Pressed 与 Released 跨帧状态变化及释放帧受 UI 捕获屏蔽的行为。
        /// </summary>
        [Fact]
        public void GameplayActionQueries_TrackEdgesAcrossFramesAndFilterReleaseWhenCaptured()
        {
                var settings = new GameSettings();

                UpdateInput(CreateMouse());
                UpdateInput(CreateMouse(right: ButtonState.Pressed), Keys.Space);
                Assert.True(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.Jump));
                Assert.True(PlayerInputBridge.IsGameplayActionPressed(settings, BindableAction.Jump));
                Assert.False(PlayerInputBridge.IsGameplayActionReleased(settings, BindableAction.Jump));
                Assert.True(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.Attack2));
                Assert.True(PlayerInputBridge.IsGameplayActionPressed(settings, BindableAction.Attack2));
                Assert.False(PlayerInputBridge.IsGameplayActionReleased(settings, BindableAction.Attack2));

                UpdateInput(CreateMouse(right: ButtonState.Pressed), Keys.Space);
                Assert.True(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.Jump));
                Assert.False(PlayerInputBridge.IsGameplayActionPressed(settings, BindableAction.Jump));
                Assert.False(PlayerInputBridge.IsGameplayActionReleased(settings, BindableAction.Jump));
                Assert.True(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.Attack2));
                Assert.False(PlayerInputBridge.IsGameplayActionPressed(settings, BindableAction.Attack2));
                Assert.False(PlayerInputBridge.IsGameplayActionReleased(settings, BindableAction.Attack2));

                UpdateInput(CreateMouse());
                Assert.False(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.Jump));
                Assert.False(PlayerInputBridge.IsGameplayActionPressed(settings, BindableAction.Jump));
                Assert.True(PlayerInputBridge.IsGameplayActionReleased(settings, BindableAction.Jump));
                Assert.False(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.Attack2));
                Assert.False(PlayerInputBridge.IsGameplayActionPressed(settings, BindableAction.Attack2));
                Assert.True(PlayerInputBridge.IsGameplayActionReleased(settings, BindableAction.Attack2));

                UpdateInput(CreateMouse(right: ButtonState.Pressed), Keys.Space);
                UpdateInput(CreateMouse());
                InputSystem.UiCapturedKeyboard = true;
                InputSystem.UiCapturedMouse = true;
                Assert.False(PlayerInputBridge.IsGameplayActionReleased(settings, BindableAction.Jump));
                Assert.False(PlayerInputBridge.IsGameplayActionReleased(settings, BindableAction.Attack2));
        }

        /// <summary>
        /// 验证 ReadActionAxis 支持正负方向、双向抵消与单向 UI 捕获过滤。
        /// </summary>
        [Fact]
        public void ReadActionAxis_HandlesSignedDirectionsCancelAndPerDeviceUiCapture()
        {
                var settings = new GameSettings();

                UpdateInput(CreateMouse());
                Assert.Equal(0f, PlayerInputBridge.ReadActionAxis(settings, BindableAction.MoveLeft, BindableAction.MoveRight));

                UpdateInput(CreateMouse(), Keys.A);
                Assert.Equal(-1f, PlayerInputBridge.ReadActionAxis(settings, BindableAction.MoveLeft, BindableAction.MoveRight));

                UpdateInput(CreateMouse(), Keys.D);
                Assert.Equal(1f, PlayerInputBridge.ReadActionAxis(settings, BindableAction.MoveLeft, BindableAction.MoveRight));

                UpdateInput(CreateMouse(), Keys.A, Keys.D);
                Assert.Equal(0f, PlayerInputBridge.ReadActionAxis(settings, BindableAction.MoveLeft, BindableAction.MoveRight));

                settings.BindMouseButton(BindableAction.MoveRight, MouseButton.Right);
                UpdateInput(CreateMouse(right: ButtonState.Pressed), Keys.A);
                Assert.Equal(0f, PlayerInputBridge.ReadActionAxis(settings, BindableAction.MoveLeft, BindableAction.MoveRight));

                InputSystem.UiCapturedKeyboard = true;
                InputSystem.UiCapturedMouse = false;
                Assert.Equal(1f, PlayerInputBridge.ReadActionAxis(settings, BindableAction.MoveLeft, BindableAction.MoveRight));

                InputSystem.UiCapturedKeyboard = false;
                InputSystem.UiCapturedMouse = true;
                Assert.Equal(-1f, PlayerInputBridge.ReadActionAxis(settings, BindableAction.MoveLeft, BindableAction.MoveRight));

                InputSystem.UiCapturedKeyboard = true;
                InputSystem.UiCapturedMouse = true;
                Assert.Equal(0f, PlayerInputBridge.ReadActionAxis(settings, BindableAction.MoveLeft, BindableAction.MoveRight));
        }

        /// <summary>
        /// 验证 ReadMoveAxis 符合 FNA Y 轴向下坐标系并受 UI 捕获过滤。
        /// </summary>
        [Fact]
        public void ReadMoveAxis_MatchesFnaYDownCoordinatesAndUiCapture()
        {
                var settings = new GameSettings();

                UpdateInput(CreateMouse());
                Assert.Equal(Vector2.Zero, PlayerInputBridge.ReadMoveAxis(settings));

                UpdateInput(CreateMouse(), Keys.W);
                Assert.Equal(new Vector2(0f, -1f), PlayerInputBridge.ReadMoveAxis(settings));

                UpdateInput(CreateMouse(), Keys.S);
                Assert.Equal(new Vector2(0f, 1f), PlayerInputBridge.ReadMoveAxis(settings));

                UpdateInput(CreateMouse(), Keys.A, Keys.W);
                Assert.Equal(new Vector2(-1f, -1f), PlayerInputBridge.ReadMoveAxis(settings));

                UpdateInput(CreateMouse(), Keys.D, Keys.S);
                Assert.Equal(new Vector2(1f, 1f), PlayerInputBridge.ReadMoveAxis(settings));

                InputSystem.UiCapturedKeyboard = true;
                Assert.Equal(Vector2.Zero, PlayerInputBridge.ReadMoveAxis(settings));

                UpdateInput(CreateMouse(), Keys.W, Keys.S, Keys.D);
                Assert.Equal(new Vector2(1f, 0f), PlayerInputBridge.ReadMoveAxis(settings));
        }

        /// <summary>
        /// 验证 SpecialAttack 在默认未绑定（None）与自定义键盘/鼠标绑定下的采集与 UI 屏蔽行为。
        /// </summary>
        [Fact]
        public void SpecialAttack_HandlesUnboundNoneAndCustomBindings()
        {
                var settings = new GameSettings();

                UpdateInput(
                        CreateMouse(left: ButtonState.Pressed, middle: ButtonState.Pressed, right: ButtonState.Pressed),
                        Keys.Q,
                        Keys.E,
                        Keys.Space
                );
                InputSystem.UiCapturedKeyboard = true;
                InputSystem.UiCapturedMouse = true;
                Assert.False(PlayerInputBridge.IsBindingCapturedByUi(settings, BindableAction.SpecialAttack));
                Assert.False(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.SpecialAttack));
                Assert.False(PlayerInputBridge.IsGameplayActionPressed(settings, BindableAction.SpecialAttack));
                Assert.False(PlayerInputBridge.IsGameplayActionReleased(settings, BindableAction.SpecialAttack));

                settings.BindKey(BindableAction.SpecialAttack, Keys.Q);
                UpdateInput(CreateMouse());
                UpdateInput(CreateMouse(), Keys.Q);
                Assert.False(PlayerInputBridge.IsBindingCapturedByUi(settings, BindableAction.SpecialAttack));
                Assert.True(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.SpecialAttack));
                Assert.True(PlayerInputBridge.IsGameplayActionPressed(settings, BindableAction.SpecialAttack));

                InputSystem.UiCapturedMouse = true;
                Assert.False(PlayerInputBridge.IsBindingCapturedByUi(settings, BindableAction.SpecialAttack));
                Assert.True(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.SpecialAttack));

                InputSystem.UiCapturedKeyboard = true;
                Assert.True(PlayerInputBridge.IsBindingCapturedByUi(settings, BindableAction.SpecialAttack));
                Assert.False(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.SpecialAttack));

                UpdateInput(CreateMouse());
                Assert.True(PlayerInputBridge.IsGameplayActionReleased(settings, BindableAction.SpecialAttack));

                settings.BindMouseButton(BindableAction.SpecialAttack, MouseButton.Middle);
                UpdateInput(CreateMouse(middle: ButtonState.Pressed));
                Assert.True(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.SpecialAttack));
                Assert.True(PlayerInputBridge.IsGameplayActionPressed(settings, BindableAction.SpecialAttack));

                InputSystem.UiCapturedKeyboard = true;
                InputSystem.UiCapturedMouse = false;
                Assert.False(PlayerInputBridge.IsBindingCapturedByUi(settings, BindableAction.SpecialAttack));
                Assert.True(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.SpecialAttack));

                InputSystem.UiCapturedMouse = true;
                Assert.True(PlayerInputBridge.IsBindingCapturedByUi(settings, BindableAction.SpecialAttack));
                Assert.False(PlayerInputBridge.IsGameplayActionDown(settings, BindableAction.SpecialAttack));

                UpdateInput(CreateMouse());
                Assert.True(PlayerInputBridge.IsGameplayActionReleased(settings, BindableAction.SpecialAttack));
        }

        /// <summary>
        /// 验证 SampleActions 掩码映射、ResolveFacingX 朝向解析以及 SampleInto 写入 EntityInputComponent 与锁朝向行为。
        /// </summary>
        [Theory]
        [InlineData(30)]
        [InlineData(60)]
        public void SampleInto_DrivesActionsFacingAndPlayerLocomotion(int fps)
        {
                var settings = new GameSettings();
                var input = new EntityInputComponent();

                Assert.Throws<ArgumentNullException>(() => PlayerInputBridge.SampleActions(null!));
                Assert.Throws<ArgumentNullException>(() => PlayerInputBridge.SampleInto(null!, input, 0.016f));
                Assert.Throws<ArgumentNullException>(() => PlayerInputBridge.SampleInto(settings, null!, 0.016f));
                Assert.Throws<ArgumentOutOfRangeException>(() => PlayerInputBridge.SampleInto(settings, input, -0.01f));
                Assert.Throws<ArgumentOutOfRangeException>(() => PlayerInputBridge.SampleInto(settings, input, float.NaN));

                Assert.Equal(-1, PlayerInputBridge.ResolveFacingX(new Vector2(-0.5f, 0f), 1));
                Assert.Equal(1, PlayerInputBridge.ResolveFacingX(new Vector2(0.5f, 0f), -1));
                Assert.Equal(-1, PlayerInputBridge.ResolveFacingX(Vector2.Zero, -5));
                Assert.Equal(1, PlayerInputBridge.ResolveFacingX(Vector2.Zero, 0));

                settings.BindKey(BindableAction.SpecialAttack, Keys.Q);
                UpdateInput(CreateMouse());
                UpdateInput(
                        CreateMouse(left: ButtonState.Pressed, right: ButtonState.Pressed),
                        Keys.A,
                        Keys.Space,
                        Keys.Q
                );

                uint expectedAll = (uint)(
                        EntityActionIntent.Attack
                        | EntityActionIntent.Attack2
                        | EntityActionIntent.SpecialAttack
                        | EntityActionIntent.Jump
                );
                Assert.Equal(expectedAll, PlayerInputBridge.SampleActions(settings));

                InputSystem.UiCapturedMouse = true;
                Assert.Equal(
                        (uint)(EntityActionIntent.SpecialAttack | EntityActionIntent.Jump),
                        PlayerInputBridge.SampleActions(settings)
                );

                InputSystem.UiCapturedMouse = false;
                InputSystem.UiCapturedKeyboard = true;
                Assert.Equal(
                        (uint)(EntityActionIntent.Attack | EntityActionIntent.Attack2),
                        PlayerInputBridge.SampleActions(settings)
                );

                InputSystem.UiCapturedKeyboard = false;
                PlayerInputBridge.SampleInto(settings, input, 1f / 60f);
                Assert.Equal(new Vector2(-1f, 0f), input.MoveIntent);
                Assert.Equal(expectedAll, input.HeldActions);
                Assert.Equal(-1, input.FacingX);
                Assert.Equal(InputDirection8.W, input.CurrentWorldDirection);
                Assert.Equal(1, input.HistoryCount);

                UpdateInput(CreateMouse(), Keys.D);
                PlayerInputBridge.SampleInto(settings, input, 1f / 60f, lockFacing: true);
                Assert.Equal(-1, input.FacingX);
                Assert.Equal(InputDirection8.E, input.CurrentWorldDirection);

                UpdateInput(CreateMouse(), Keys.D);
                PlayerInputBridge.SampleInto(settings, input, 1f / 60f);
                Assert.Equal(1, input.FacingX);

                VerifyInitialFacing(fps);
                VerifyMovementBindings(fps, Keys.D);
                VerifyMovementBindings(fps, Keys.Right);
                VerifyBackwardTurn(fps, Keys.A);
                VerifyBackwardTurn(fps, Keys.A, Keys.W);
                VerifyReleaseCancelsSprint(fps);
                VerifySprintPreservesCommand(fps);
        }

        private sealed class Player(int fps)
        {
                public readonly GameSettings Settings = new();
                public readonly EntityInputComponent Input = new();
                public readonly PlayerLocomotion Motion = new();

                public void Hold(int ticksAt30Hz, params Keys[] keys)
                {
                        for (int i = 0; i < ticksAt30Hz * fps / 30; i++)
                        {
                                UpdateInput(CreateMouse(), keys);
                                Motion.SampleAndUpdate(Settings, Input, 1f / fps);
                        }
                }
        }

        private static void VerifyInitialFacing(int fps)
        {
                var player = new Player(fps);
                Assert.Equal(MathHelper.PiOver2, player.Motion.FacingAngle);
                player.Hold(1, Keys.W);
                Assert.True(player.Motion.IsBackpedaling);
                Assert.False(player.Motion.IsTurning);
                Assert.Equal(-Vector2.UnitY * PlayerLocomotion.DefaultWalkSpeed, player.Motion.Velocity);
                Assert.Equal(MathHelper.PiOver2, player.Motion.FacingAngle);

                var jumper = new Player(fps);
                jumper.Hold(1, Keys.Space);
                Assert.True(jumper.Input.IsHeld(EntityActionIntent.Jump));
                Assert.Equal(Vector2.Zero, jumper.Motion.Velocity);
                Assert.Equal(MathHelper.PiOver2, jumper.Motion.FacingAngle);
        }

        private static Player CreateRightFacingPlayer(int fps)
        {
                var player = new Player(fps);
                player.Hold(3, Keys.D);
                player.Hold(12);
                Assert.Equal(0f, player.Motion.FacingAngle);
                return player;
        }

        private static void VerifyMovementBindings(int fps, Keys right)
        {
                var player = new Player(fps);
                if (right != Keys.D)
                {
                        player.Settings.BindKey(BindableAction.MoveRight, right);
                        player.Hold(1, Keys.D);
                        Assert.Equal(Vector2.Zero, player.Motion.Velocity);
                }

                player.Hold(2, right);
                Assert.Equal(Vector2.UnitX * PlayerLocomotion.DefaultWalkSpeed, player.Motion.Velocity);
                player.Hold(1);
                Assert.Equal(Vector2.Zero, player.Motion.Velocity);
                player.Hold(1, right);
                Assert.True(player.Motion.IsSprinting);
                Assert.True(player.Motion.Velocity.X > PlayerLocomotion.DefaultWalkSpeed);
                player.Hold(15, right);
                Assert.True(player.Motion.IsSprinting);
                player.Hold(1);
                Assert.False(player.Motion.IsSprinting);
                player.Hold(15, Keys.S);
                Assert.Equal(MathF.PI / 2, player.Motion.FacingAngle, 5);
                player.Hold(1, Keys.W);
                Assert.True(player.Motion.IsBackpedaling);
                Assert.Equal(MathF.PI / 2, player.Motion.FacingAngle, 5);
        }

        private static void VerifyBackwardTurn(int fps, params Keys[] keys)
        {
                Player player = CreateRightFacingPlayer(fps);
                PlayerLocomotion motion = player.Motion;
                player.Hold(3, keys);
                Assert.True(motion.IsBackpedaling);
                Assert.Equal(0f, motion.FacingAngle);
                Assert.True(motion.Velocity.X < 0f);
                player.Hold(1);
                player.Hold(6, keys);
                Assert.Equal(0f, motion.FacingAngle, 5);
                Assert.Equal(1, player.Input.FacingX);
                Assert.False(motion.IsSprinting);
                player.Hold(3, keys);
                Assert.True(motion.IsTurning);
                Assert.Equal(MathF.PI / 2, MathF.Abs(motion.FacingAngle), 5);
                Assert.Equal(PlayerLocomotion.DefaultWalkSpeed, motion.Velocity.Length(), 4);
                Assert.False(motion.IsSprinting);
                player.Hold(3, keys);
                Assert.False(motion.IsTurning);
                Assert.False(motion.IsBackpedaling);
                Assert.Equal(-1, motion.FacingX);
                Assert.True(motion.IsSprinting);
                Assert.True(motion.Velocity.Length() > PlayerLocomotion.DefaultWalkSpeed);
        }

        private static void VerifyReleaseCancelsSprint(int fps)
        {
                Player player = CreateRightFacingPlayer(fps);
                player.Hold(1, Keys.A);
                player.Hold(1);
                player.Hold(9, Keys.A);
                Assert.True(player.Motion.IsTurning);
                player.Hold(12);
                Assert.Equal(Vector2.Zero, player.Motion.Velocity);
                Assert.False(player.Motion.IsSprinting);
                player.Hold(15, Keys.A);
                Assert.Equal(-PlayerLocomotion.DefaultWalkSpeed, player.Motion.Velocity.X);
        }

        private static void VerifySprintPreservesCommand(int fps)
        {
                Player player = CreateRightFacingPlayer(fps);
                player.Settings.BindKey(BindableAction.Attack, Keys.J);
                player.Hold(1, Keys.D);
                Assert.False(player.Motion.IsSprinting);
                player.Hold(1);
                player.Hold(1, Keys.D);
                Assert.True(player.Motion.IsSprinting);
                player.Hold(1, Keys.A);
                Assert.True(player.Motion.IsBackpedaling);
                Assert.False(player.Motion.IsSprinting);
                player.Hold(1, Keys.J);
                Assert.Equal(0L, player.Input.ConsumedSequenceId);
                Assert.True(player.Input.MatchesSequence(
                        [RelativeInputDirection.Forward, RelativeInputDirection.Forward, RelativeInputDirection.Back],
                        0.4f,
                        EntityActionIntent.Attack
                ).Matched);
        }

        private static void UpdateInput(MouseState mouse, params Keys[] keys) => InputSystem.Update(true, Viewport, new KeyboardState(keys), mouse);

        private static MouseState CreateMouse(
                ButtonState left = ButtonState.Released,
                ButtonState middle = ButtonState.Released,
                ButtonState right = ButtonState.Released
        )
        {
                return new MouseState(
                        100,
                        100,
                        0,
                        left,
                        middle,
                        right,
                        ButtonState.Released,
                        ButtonState.Released
                );
        }
}
