#nullable enable

using System.Collections.Generic;
using Microsoft.Xna.Framework;
using StarBreaker.Entities.Components;
using StarBreaker.Players;
using Xunit;
using static StarBreaker.Players.PlayerAttackCatalog;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证攻击期间 16 部位骨骼长度、右手武器握点绑定与挥砍轨迹的数据驱动单元测试。
/// </summary>
public sealed class PlayerCombatPoseTests
{
        /// <summary>
        /// 提供全部默认招式与 30/60 FPS 帧率的数据驱动测试矩阵。
        /// </summary>
        public static IEnumerable<object[]> MoveCycleCases()
        {
                foreach (PlayerAttackId moveId in Default.Moves.Keys)
                {
                        yield return [moveId, 30];
                        yield return [moveId, 60];
                }
        }

        /// <summary>
        /// 验证任意招式在指定帧率下完整执行周期内均保持骨长恒定且武器紧贴右手握点直至收招结束。
        /// </summary>
        /// <param name="moveId">待验证的招式标识。</param>
        /// <param name="fps">模拟帧率。</param>
        [Theory]
        [MemberData(nameof(MoveCycleCases))]
        public void FullCycle_PreservesSkeleton(PlayerAttackId moveId, int fps)
        {
                PlayerAttackMove move = Default.Moves[moveId];
                float dt = 1f / fps;
                var pose = new PlayerPose();
                PlayerBone[] standing = pose.Bones.ToArray();
                var attack = new PlayerAttackController();
                var input = new EntityInputComponent();
                var motion = new PlayerLocomotion();
                attack.Start(move.Id, Rest);
                bool grounded = !move.FallVelocity.HasValue;
                bool changed = false;
                for (float time = 0f; time < 2f; time += dt)
                {
                        input.UpdateFrame(dt, Vector2.Zero, 0);
                        PlayerAttackStep step = attack.Update(input, motion, grounded, dt);
                        pose.Update(step.Velocity * dt, motion.FacingAngle, false, grounded, dt, attack.CurrentSample);
                        if (!step.Attacking)
                                break;

                        Assert.Equal(16, pose.Bones.Length);
                        foreach (PlayerBone bone in pose.Bones)
                        {
                                PlayerBone rest = standing[(int)bone.Part];
                                Assert.Equal(Vector3.Distance(rest.Start, rest.End), Vector3.Distance(bone.Start, bone.End), 4);
                                Assert.True(float.IsFinite(bone.FacingRadians));
                        }

                        Assert.True(pose.Weapon.Active);
                        Assert.Equal(pose.Bones[(int)PlayerPart.RightHand].End, pose.Weapon.Start);
                        Vector3 blade = pose.Weapon.End - pose.Weapon.Start;
                        Assert.Equal(DefaultBladeLength, blade.Length(), 4);
                        changed |= blade.Z > 0f || blade.X != 0f;
                        grounded |= step.VerticalVelocity.HasValue;
                }

                Assert.True(changed);
                Assert.Equal(PlayerAttackPhase.None, attack.Phase);
                Assert.False(pose.Weapon.Active);
        }

        /// <summary>
        /// 验证冲刺交叉二连斩的第二段下劈与第一段呈相反横向挥砍方向。
        /// </summary>
        [Fact]
        public void CrossSlash_ReversesSweep()
        {
                var pose = new PlayerPose();
                PlayerAttackMove move = Default.Moves[PlayerAttackId.DashCrossSlash];
                Vector3 Tip(float t)
                {
                        var sample = new PlayerAttackSample(move.Id, PlayerAttackPhase.Active, Swing(move, t));
                        pose.Update(Vector2.Zero, 0f, false, true, 0f, sample);
                        return pose.Weapon.End;
                }

                Vector3 first = Tip(DefaultCrossStrokeFraction) - Tip(0f);
                Vector3 second = Tip(1f) - Tip(1f - DefaultCrossStrokeFraction);
                Assert.True(first.Z < 0f && second.Z < 0f);
                Assert.True(first.Y * second.Y < 0f);
        }

        /// <summary>
        /// 验证强力上挑相较普通上挑具有更短起手与挥舞时间、更低蓄力下蹲及更高上挑端点。
        /// </summary>
        [Fact]
        public void PowerUppercut_HasDistinctTimingAndRange()
        {
                PlayerAttackMove normal = Default.Moves[PlayerAttackId.Uppercut];
                PlayerAttackMove power = Default.Moves[PlayerAttackId.PowerUppercut];
                Assert.True(power.StartupSeconds < normal.StartupSeconds);
                Assert.True(power.ActiveSeconds < normal.ActiveSeconds);
                Assert.True(power.Windup.PelvisDrop > normal.Windup.PelvisDrop);
                Assert.True(power.Strike.RightHandLocal.Z > normal.Strike.RightHandLocal.Z);
        }
}
