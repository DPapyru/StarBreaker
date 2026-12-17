#nullable enable

using System;
using Microsoft.Xna.Framework;
using StarBreaker.Entities.Components;
using StarBreaker.Players;
using Xunit;
using static StarBreaker.Entities.Components.EntityActionIntent;
using static StarBreaker.Players.PlayerAttackId;

namespace StarBreaker.Tests.Unit;

/// <summary>Attack input and timing.</summary>
public sealed class PlayerAttackControllerTests
{
        private const float Dt = 1f / 60f;
        private readonly EntityInputComponent _input = new();
        private readonly PlayerLocomotion _motion = new();
        private PlayerAttackController _attack = new();

        private PlayerAttackStep Step(EntityActionIntent button = default, Vector2 move = default, float dt = Dt, bool grounded = true)
        {
                _input.UpdateFrame(dt, move, (uint)button);
                var step = _attack.Update(_input, _motion, grounded, dt);
                if (!step.Attacking)
                        _motion.Update(_input, dt);

                return step;
        }

        private void Chain(EntityActionIntent button, PlayerAttackId expected)
        {
                Step();
                Step(button);
                Step(dt: _attack.Move.StartupSeconds + _attack.Move.ActiveSeconds);
                Assert.Equal(expected, _attack.Move.Id);
                Assert.Equal(PlayerAttackPhase.Startup, _attack.Phase);
        }

        private void Recover()
        {
                Step(dt: _attack.Move.StartupSeconds + _attack.Move.ActiveSeconds + Dt);
                Assert.Equal(PlayerAttackPhase.Recovery, _attack.Phase);
        }

        /// <summary>Holding a button never repeats it. Only the first slash branches to an uppercut.</summary>
        [Fact]
        public void QuickInputs_ChainThreeSlashesAndStop()
        {
                Assert.False(Step(Attack2).Attacking);
                Step(Attack);
                Step(Attack);
                Assert.Equal(Slash1, _attack.Move.Id);
                Chain(Attack, Slash2);
                Step(Attack2);
                Chain(Attack, Slash3);
                Recover();
                Assert.False(Step(dt: _attack.Move.RecoverySeconds).Attacking);
                Assert.False(_input.HasBufferedPress(Attack));
        }

        /// <summary>Late preinput chains before recovery and turns only on the next strike.</summary>
        [Theory]
        [InlineData(Attack, Slash2)]
        [InlineData(Attack2, Uppercut)]
        public void LateInput_UsesQuickWindow(EntityActionIntent button, PlayerAttackId expected)
        {
                Step(Attack);
                Step(dt: _attack.Move.StartupSeconds + _attack.Move.ActiveSeconds - 2 * Dt);
                Step(button, Vector2.UnitX);
                Assert.Equal(MathHelper.PiOver2, _motion.FacingAngle);
                Step(move: Vector2.UnitX, dt: 2 * Dt);
                Assert.Equal(expected, _attack.Move.Id);
                Assert.Equal(0f, _motion.FacingAngle);
        }

        /// <summary>A held opener cannot produce a spin. A fresh press during recovery can.</summary>
        [Fact]
        public void Pause_RequiresNewPress()
        {
                Step(Attack);
                Step(Attack, dt: _attack.Move.StartupSeconds + _attack.Move.ActiveSeconds + Dt);
                Step(Attack, dt: _attack.Move.PauseDelaySeconds);
                Assert.Equal(PlayerAttackPhase.Recovery, _attack.Phase);
                Step();
                Step(Attack);
                Assert.Equal(SpinSlash, _attack.Move.Id);
        }

        /// <summary>The first input after recovery starts a fresh attack.</summary>
        [Fact]
        public void RecoveryEnd_DoesNotDropNewPress()
        {
                Step(Attack);
                Recover();
                Step(Attack, dt: _attack.Move.RecoverySeconds);
                Assert.Equal(Slash1, _attack.Move.Id);
                Assert.Equal(PlayerAttackPhase.Startup, _attack.Phase);
        }

        /// <summary>Custom edges allow both longer branches without controller changes.</summary>
        [Fact]
        public void Catalog_ExtendsQuickAndPausedRoutes()
        {
                var catalog = PlayerAttackCatalog.Default;
                _attack = new(new PlayerAttackCatalog(catalog.Moves.Values, [
                        .. catalog.Transitions,
                        new(Slash2, Attack2, PlayerComboWindow.Combo, Uppercut),
                        new(Uppercut, Attack, PlayerComboWindow.Combo, Slash3),
                        new(Slash3, Attack2, PlayerComboWindow.Pause, PowerUppercut)
                ]));
                Step(Attack);
                Chain(Attack, Slash2);
                Chain(Attack2, Uppercut);
                Recover();
                Step(dt: _attack.Move.RecoverySeconds);

                Step(Attack);
                Chain(Attack2, Uppercut);
                Chain(Attack, Slash3);
                Recover();
                Step(Attack2, dt: _attack.Move.PauseDelaySeconds);
                Assert.Equal(PowerUppercut, _attack.Move.Id);
        }

        /// <summary>All eight directions use the current facing and preserve it on attack.</summary>
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void DoubleTap_DashesOrCounters(bool back)
        {
                for (int i = 0; i < 8; ++i)
                {
                        float angle = i * MathHelper.PiOver4;
                        Vector2 forward = new(MathF.Cos(angle), MathF.Sin(angle));
                        Vector2 direction = back ? -forward : forward;
                        _motion.SnapFacing(forward);
                        Step(move: direction);
                        Step();
                        Step(move: direction);
                        float facing = _motion.FacingAngle;
                        Assert.Equal(!back, _motion.IsSprinting);
                        var step = Step(Attack, direction);
                        Assert.Equal(back ? PowerUppercut : DashCrossSlash, _attack.Move.Id);
                        Assert.Equal(facing, _motion.FacingAngle);
                        Assert.False(_motion.IsSprinting);
                        if (!back)
                        {
                                Assert.True(Vector2.Dot(step.Velocity, forward) > PlayerLocomotion.DefaultSprintSpeed);
                                Assert.Equal(Vector2.Zero, Step(dt: _attack.Move.StartupSeconds).Velocity);
                        }
                        Recover();
                        Step(dt: _attack.Move.RecoverySeconds);
                }
        }

        /// <summary>Both tap spacing and the time since the second tap are bounded.</summary>
        [Theory]
        [InlineData(0.32f, Dt)]
        [InlineData(Dt, 0.25f)]
        public void HeldDirection_DoesNotRenewTap(float gap, float delay)
        {
                Step(move: Vector2.UnitY);
                Step(dt: gap);
                Step(move: Vector2.UnitY);
                Step(Attack, Vector2.UnitY, delay);
                Assert.Equal(Slash1, _attack.Move.Id);
        }

        /// <summary>A retreat cannot trigger a counter once the body starts turning.</summary>
        [Fact]
        public void Turning_BackTapCannotCounter()
        {
                Step(move: -Vector2.UnitY);
                Step();
                Step(move: -Vector2.UnitY, dt: PlayerLocomotion.DefaultTurnDelaySeconds + Dt);
                Assert.True(_motion.IsTurning);
                Step(Attack, -Vector2.UnitY);
                Assert.Equal(Slash1, _attack.Move.Id);
        }

        /// <summary>Air attacks override a double tap and lock until impact recovery ends.</summary>
        [Fact]
        public void AirSlam_OverridesDash()
        {
                Step(move: Vector2.UnitY);
                Step();
                Step(Attack, Vector2.UnitY, grounded: false);
                Assert.Equal(AirSlam, _attack.Move.Id);
                var falling = Step(dt: _attack.Move.StartupSeconds, grounded: false);
                Assert.Equal(Vector2.Zero, falling.Velocity);
                Assert.True(falling.VerticalVelocity < 0f);
                Step(dt: _attack.Move.ActiveSeconds * 0.5f, grounded: false);
                float pitch = _attack.CurrentSample.Pose.WeaponPitch;
                Assert.True(pitch < _attack.Move.Windup.WeaponPitch);
                Assert.True(pitch > _attack.Move.Strike.WeaponPitch);
                Assert.True(Step().Attacking);
                Assert.Equal(PlayerAttackPhase.ImpactRecovery, _attack.Phase);
                Assert.False(Step(dt: _attack.Move.RecoverySeconds).Attacking);
        }
}
