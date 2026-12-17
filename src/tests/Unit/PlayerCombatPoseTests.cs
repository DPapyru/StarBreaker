#nullable enable

using Microsoft.Xna.Framework;
using StarBreaker.Entities.Components;
using StarBreaker.Players;
using Xunit;
using static StarBreaker.Players.PlayerAttackCatalog;

namespace StarBreaker.Tests.Unit;

/// <summary>Attack skeleton and blade trajectories.</summary>
public sealed class PlayerCombatPoseTests
{
        /// <summary>All attacks preserve bone lengths and keep the blade attached until recovery ends.</summary>
        [Theory]
        [InlineData(30)]
        [InlineData(60)]
        public void FullCycle_PreservesSkeleton(int fps)
        {
                foreach (var move in Default.Moves.Values)
                {
                        VerifyCycle(move, 1f / fps);
                }
        }

        private static void VerifyCycle(PlayerAttackMove move, float dt)
        {
                var pose = new PlayerPose();
                var standing = pose.Bones.ToArray();
                var attack = new PlayerAttackController();
                var input = new EntityInputComponent();
                var motion = new PlayerLocomotion();
                attack.Start(move.Id, Rest);
                bool grounded = !move.FallVelocity.HasValue;
                bool changed = false;
                for (float time = 0f; time < 2f; time += dt)
                {
                        input.UpdateFrame(dt, Vector2.Zero, 0);
                        var step = attack.Update(input, motion, grounded, dt);
                        pose.Update(step.Velocity * dt, motion.FacingAngle, false, grounded, dt, attack.CurrentSample);
                        if (!step.Attacking)
                                break;

                        Assert.Equal(16, pose.Bones.Length);
                        foreach (var bone in pose.Bones)
                        {
                                var rest = standing[(int)bone.Part];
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

        /// <summary>The second descending stroke crosses the first in the opposite lateral direction.</summary>
        [Fact]
        public void CrossSlash_ReversesSweep()
        {
                var pose = new PlayerPose();
                var move = Default.Moves[PlayerAttackId.DashCrossSlash];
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

        /// <summary>The counter winds up faster, crouches lower and reaches higher.</summary>
        [Fact]
        public void PowerUppercut_HasDistinctTimingAndRange()
        {
                var normal = Default.Moves[PlayerAttackId.Uppercut];
                var power = Default.Moves[PlayerAttackId.PowerUppercut];
                Assert.True(power.StartupSeconds < normal.StartupSeconds);
                Assert.True(power.ActiveSeconds < normal.ActiveSeconds);
                Assert.True(power.Windup.PelvisDrop > normal.Windup.PelvisDrop);
                Assert.True(power.Strike.RightHandLocal.Z > normal.Strike.RightHandLocal.Z);
        }
}
