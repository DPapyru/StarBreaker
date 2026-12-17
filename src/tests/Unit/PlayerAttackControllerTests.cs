#nullable enable

using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using StarBreaker.Entities.Components;
using StarBreaker.Players;
using Xunit;
using static StarBreaker.Entities.Components.EntityActionIntent;
using static StarBreaker.Players.PlayerAttackId;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证玩家攻击输入缓冲、八方向起手、快连/后摇派生与自定义目录配置的数据驱动单元测试。
/// </summary>
public sealed class PlayerAttackControllerTests
{
        private const float Dt = 1f / 60f;

        /// <summary>
        /// 封装输入、移动与攻击控制器的单帧推进与连段验证夹具。
        /// </summary>
        public sealed class AttackHarness
        {
                /// <summary>
                /// 测试用实体输入组件。
                /// </summary>
                public EntityInputComponent Input { get; } = new();

                /// <summary>
                /// 测试用玩家移动控制器。
                /// </summary>
                public PlayerLocomotion Motion { get; } = new();

                /// <summary>
                /// 测试用玩家攻击控制器。
                /// </summary>
                public PlayerAttackController Attack { get; set; }

                /// <summary>
                /// 使用默认或自定义攻击目录初始化测试夹具。
                /// </summary>
                /// <param name="catalog">可选自定义攻击目录。</param>
                public AttackHarness(PlayerAttackCatalog? catalog = null) => Attack = new(catalog);

                /// <summary>
                /// 推进一帧输入、攻击状态机与非攻击期的常规移动。
                /// </summary>
                /// <param name="button">本帧按住的动作意图。</param>
                /// <param name="move">本帧移动方向输入。</param>
                /// <param name="dt">本帧时间步长。</param>
                /// <param name="grounded">本帧是否着地。</param>
                /// <returns>本帧攻击步进结果。</returns>
                public PlayerAttackStep Step(
                        EntityActionIntent button = default,
                        Vector2 move = default,
                        float dt = Dt,
                        bool grounded = true
                )
                {
                        Input.UpdateFrame(dt, move, (uint)button);
                        PlayerAttackStep step = Attack.Update(Input, Motion, grounded, dt);
                        if (!step.Attacking)
                                Motion.Update(Input, dt);

                        return step;
                }

                /// <summary>
                /// 松开后重新按下指定按键，并推进到当前招式挥舞结束以断言切换至目标连段。
                /// </summary>
                /// <param name="button">派生按键。</param>
                /// <param name="expected">预期切换到的下一招式。</param>
                public void Chain(EntityActionIntent button, PlayerAttackId expected)
                {
                        Step();
                        Step(button);
                        Step(dt: Attack.Move.StartupSeconds + Attack.Move.ActiveSeconds);
                        Assert.Equal(expected, Attack.Move.Id);
                        Assert.Equal(PlayerAttackPhase.Startup, Attack.Phase);
                }

                /// <summary>
                /// 推进当前招式越过前摇与挥舞期并断言进入后摇阶段。
                /// </summary>
                public void Recover()
                {
                        Step(dt: Attack.Move.StartupSeconds + Attack.Move.ActiveSeconds + Dt);
                        Assert.Equal(PlayerAttackPhase.Recovery, Attack.Phase);
                }
        }

        /// <summary>
        /// 提供连招流程、停顿派生、自定义目录、空中下砸与转身限制的数据驱动用例与校验委托。
        /// </summary>
        public static IEnumerable<object[]> ComboScenarioCases()
        {
                yield return
                [
                        "快连三段斩且长按不重复触发",
                        (Action<AttackHarness>)(h =>
                        {
                                Assert.False(h.Step(Attack2).Attacking);
                                h.Step(Attack);
                                h.Step(Attack);
                                Assert.Equal(Slash1, h.Attack.Move.Id);
                                h.Chain(Attack, Slash2);
                                h.Step(Attack2);
                                h.Chain(Attack, Slash3);
                                h.Recover();
                                Assert.False(h.Step(dt: h.Attack.Move.RecoverySeconds).Attacking);
                                Assert.False(h.Input.HasBufferedPress(Attack));
                        })
                ];
                yield return
                [
                        "后摇停顿回旋斩须使用新按下输入",
                        (Action<AttackHarness>)(h =>
                        {
                                h.Step(Attack);
                                h.Step(Attack, dt: h.Attack.Move.StartupSeconds + h.Attack.Move.ActiveSeconds + Dt);
                                h.Step(Attack, dt: h.Attack.Move.PauseDelaySeconds);
                                Assert.Equal(PlayerAttackPhase.Recovery, h.Attack.Phase);
                                h.Step();
                                h.Step(Attack);
                                Assert.Equal(SpinSlash, h.Attack.Move.Id);
                        })
                ];
                yield return
                [
                        "后摇结束帧的新起手输入不被吞掉",
                        (Action<AttackHarness>)(h =>
                        {
                                h.Step(Attack);
                                h.Recover();
                                h.Step(Attack, dt: h.Attack.Move.RecoverySeconds);
                                Assert.Equal(Slash1, h.Attack.Move.Id);
                                Assert.Equal(PlayerAttackPhase.Startup, h.Attack.Phase);
                        })
                ];
                yield return
                [
                        "自定义派生表支持扩展快连与停顿分支",
                        (Action<AttackHarness>)(h =>
                        {
                                PlayerAttackCatalog catalog = PlayerAttackCatalog.Default;
                                h.Attack = new(new PlayerAttackCatalog(catalog.Moves.Values, [
                                        .. catalog.Transitions,
                                        new(Slash2, Attack2, PlayerComboWindow.Combo, Uppercut),
                                        new(Uppercut, Attack, PlayerComboWindow.Combo, Slash3),
                                        new(Slash3, Attack2, PlayerComboWindow.Pause, PowerUppercut)
                                ]));
                                h.Step(Attack);
                                h.Chain(Attack, Slash2);
                                h.Chain(Attack2, Uppercut);
                                h.Recover();
                                h.Step(dt: h.Attack.Move.RecoverySeconds);

                                h.Step(Attack);
                                h.Chain(Attack2, Uppercut);
                                h.Chain(Attack, Slash3);
                                h.Recover();
                                h.Step(Attack2, dt: h.Attack.Move.PauseDelaySeconds);
                                Assert.Equal(PowerUppercut, h.Attack.Move.Id);
                        })
                ];
                yield return
                [
                        "自定义目录的双击触发窗口配置生效",
                        (Action<AttackHarness>)(h =>
                        {
                                PlayerAttackCatalog baseCatalog = PlayerAttackCatalog.Default;
                                h.Attack = new(new PlayerAttackCatalog(baseCatalog.Moves.Values, baseCatalog.Transitions)
                                {
                                        CommandTriggerWindowSeconds = 0.05f,
                                });
                                h.Step(move: Vector2.UnitY);
                                h.Step();
                                h.Step(move: Vector2.UnitY);
                                h.Step(Attack, Vector2.UnitY, dt: 0.1f);
                                Assert.Equal(Slash1, h.Attack.Move.Id);
                        })
                ];
                yield return
                [
                        "转身启动后不可触发后撤双击反击",
                        (Action<AttackHarness>)(h =>
                        {
                                h.Step(move: -Vector2.UnitY);
                                h.Step();
                                h.Step(move: -Vector2.UnitY, dt: PlayerLocomotion.DefaultTurnDelaySeconds + Dt);
                                Assert.True(h.Motion.IsTurning);
                                h.Step(Attack, -Vector2.UnitY);
                                Assert.Equal(Slash1, h.Attack.Move.Id);
                        })
                ];
                yield return
                [
                        "空中攻击覆盖双击冲刺并锁定至触地硬直结束",
                        (Action<AttackHarness>)(h =>
                        {
                                h.Step(move: Vector2.UnitY);
                                h.Step();
                                h.Step(Attack, Vector2.UnitY, grounded: false);
                                Assert.Equal(AirSlam, h.Attack.Move.Id);
                                PlayerAttackStep falling = h.Step(dt: h.Attack.Move.StartupSeconds, grounded: false);
                                Assert.Equal(Vector2.Zero, falling.Velocity);
                                Assert.True(falling.VerticalVelocity < 0f);
                                h.Step(dt: h.Attack.Move.ActiveSeconds * 0.5f, grounded: false);
                                float pitch = h.Attack.CurrentSample.Pose.WeaponPitch;
                                Assert.True(pitch < h.Attack.Move.Windup.WeaponPitch);
                                Assert.True(pitch > h.Attack.Move.Strike.WeaponPitch);
                                Assert.True(h.Step().Attacking);
                                Assert.Equal(PlayerAttackPhase.ImpactRecovery, h.Attack.Phase);
                                Assert.False(h.Step(dt: h.Attack.Move.RecoverySeconds).Attacking);
                        })
                ];
        }

        /// <summary>
        /// 提供全部 8 个朝向的前进双击与后撤双击测试组合。
        /// </summary>
        public static IEnumerable<object[]> EightDirectionCases()
        {
                for (int i = 0; i < 8; ++i)
                {
                        yield return [i, false];
                        yield return [i, true];
                }
        }

        /// <summary>
        /// 通过场景名与校验委托执行数据驱动的连招流程与边界行为验证。
        /// </summary>
        /// <param name="scenarioName">场景描述名称。</param>
        /// <param name="verify">执行输入并断言结果的测试委托。</param>
        [Theory]
        [MemberData(nameof(ComboScenarioCases))]
        public void ComboScenarios_MatchExpectedFlow(string scenarioName, Action<AttackHarness> verify)
        {
                Assert.False(string.IsNullOrWhiteSpace(scenarioName));
                verify(new AttackHarness());
        }

        /// <summary>
        /// 验证挥舞末尾的快连预输入会在进入后摇前切段，并仅在切段帧瞬时对齐新朝向。
        /// </summary>
        /// <param name="button">快连派生按键。</param>
        /// <param name="expected">预期切换到的下一招式。</param>
        [Theory]
        [InlineData(Attack, Slash2)]
        [InlineData(Attack2, Uppercut)]
        public void LateInput_UsesQuickWindow(EntityActionIntent button, PlayerAttackId expected)
        {
                var h = new AttackHarness();
                h.Step(Attack);
                h.Step(dt: h.Attack.Move.StartupSeconds + h.Attack.Move.ActiveSeconds - 2 * Dt);
                h.Step(button, Vector2.UnitX);
                Assert.Equal(MathHelper.PiOver2, h.Motion.FacingAngle);
                h.Step(move: Vector2.UnitX, dt: 2 * Dt);
                Assert.Equal(expected, h.Attack.Move.Id);
                Assert.Equal(0f, h.Motion.FacingAngle);
        }

        /// <summary>
        /// 验证全部 8 个朝向下前进双击触发冲刺交叉斩、后撤双击触发强力上挑并保持起手朝向。
        /// </summary>
        /// <param name="directionIndex">八方向索引（0~7）。</param>
        /// <param name="back">是否为相对后撤方向双击。</param>
        [Theory]
        [MemberData(nameof(EightDirectionCases))]
        public void DoubleTap_DashesOrCountersAcrossEightDirections(int directionIndex, bool back)
        {
                var h = new AttackHarness();
                float angle = directionIndex * MathHelper.PiOver4;
                Vector2 forward = new(MathF.Cos(angle), MathF.Sin(angle));
                Vector2 direction = back ? -forward : forward;
                h.Motion.SnapFacing(forward);
                h.Step(move: direction);
                h.Step();
                h.Step(move: direction);
                float facing = h.Motion.FacingAngle;
                Assert.Equal(!back, h.Motion.IsSprinting);

                PlayerAttackStep step = h.Step(Attack, direction);
                Assert.Equal(back ? PowerUppercut : DashCrossSlash, h.Attack.Move.Id);
                Assert.Equal(facing, h.Motion.FacingAngle);
                Assert.False(h.Motion.IsSprinting);
                if (!back)
                {
                        Assert.True(Vector2.Dot(step.Velocity, forward) > PlayerLocomotion.DefaultSprintSpeed);
                        Assert.Equal(Vector2.Zero, h.Step(dt: h.Attack.Move.StartupSeconds).Velocity);
                }

                h.Recover();
                Assert.False(h.Step(dt: h.Attack.Move.RecoverySeconds).Attacking);
        }

        /// <summary>
        /// 验证双击间隔超时或二次按下后超出触发窗时不会续期，且回落为普通第一斩。
        /// </summary>
        /// <param name="gap">两次方向按下之间的间隔秒数。</param>
        /// <param name="delay">第二次方向按下到按下攻击键的延迟秒数。</param>
        [Theory]
        [InlineData(0.32f, Dt)]
        [InlineData(Dt, 0.25f)]
        public void HeldDirection_DoesNotRenewTap(float gap, float delay)
        {
                var h = new AttackHarness();
                h.Step(move: Vector2.UnitY);
                h.Step(dt: gap);
                h.Step(move: Vector2.UnitY);
                h.Step(Attack, Vector2.UnitY, delay);
                Assert.Equal(Slash1, h.Attack.Move.Id);
        }
}
