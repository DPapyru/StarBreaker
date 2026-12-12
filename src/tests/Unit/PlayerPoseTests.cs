#nullable enable

using System;
using Microsoft.Xna.Framework;
using StarBreaker.Players;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>Player pose and foot placement.</summary>
public sealed class PlayerPoseTests
{
        private const float Front = MathHelper.PiOver2;
        private const float Dt = 1f / 60f;

        private static void VerifyStandingHeight(PlayerPose pose, int viewportHeight)
        {
                PlayerBone neck = pose.Bones[(int)PlayerPart.Neck];
                PlayerBone head = pose.Bones[(int)PlayerPart.Head];
                Assert.Equal(pose.Bones[(int)PlayerPart.UpperBody].End, neck.Start);
                Assert.True(neck.End.Z > neck.Start.Z);
                Assert.Equal(neck.End, head.Start);

                var foot = new Vector2(120f, 360f);
                float scale = PlayerRenderer.StandingScale(viewportHeight);
                var projected = PlayerRenderer.Project(foot, head.Start, head.End, scale);
                Assert.Equal(foot.X, projected.Center.X);
                Assert.Equal(foot.Y - viewportHeight / 4f, projected.Center.Y - projected.Length / 2f, 3);
        }

        /// <summary>Standing hands follow a quarter turn of the chest.</summary>
        [Fact]
        public void Turn_RotatesBothHandsAroundChest()
        {
                var pose = new PlayerPose();
                VerifyStandingHeight(pose, 720);
                VerifyStandingHeight(pose, 1080);
                PlayerBone[] standing = pose.Bones.ToArray();
                Assert.Equal(16, standing.Length);
                Assert.All(standing, part => Assert.Equal(Front, part.FacingRadians));
                Assert.Equal(Enum.GetValues<PlayerPart>(), PlayerRenderer.DrawOrder(standing).ToArray());
                pose.Update(Vector2.Zero, 0f, false, true, Dt);
                VerifyOcclusion(pose, PlayerPart.LeftUpperArm, PlayerPart.RightUpperArm);

                pose.Update(Vector2.Zero, MathF.PI, false, true, Dt);
                VerifyOcclusion(pose, PlayerPart.RightUpperArm, PlayerPart.LeftUpperArm);
                foreach (PlayerPart hand in new[] { PlayerPart.LeftHand, PlayerPart.RightHand })
                {
                        Vector3 before = standing[(int)hand].Start - standing[(int)PlayerPart.UpperBody].End;
                        Vector3 after = pose.Bones[(int)hand].Start - pose.Bones[(int)PlayerPart.UpperBody].End;
                        Assert.InRange(Vector3.Distance(new Vector3(-before.Y, before.X, before.Z), after), 0f, 0.0001f);
                }
        }

        private static void VerifyOcclusion(PlayerPose pose, PlayerPart far, PlayerPart near)
        {
                PlayerPart[] order = PlayerRenderer.DrawOrder(pose.Bones).ToArray();
                Assert.Equal(16, order.Length);
                for (int i = 0; i < 6; ++i)
                {
                        Assert.InRange(Array.IndexOf(order, far + i), 0, 5);
                        Assert.InRange(Array.IndexOf(order, near + i), 10, 15);
                }
                Assert.InRange(Array.IndexOf(order, PlayerPart.Head), 6, 9);
                Assert.InRange(Array.IndexOf(order, PlayerPart.LowerBody), 6, 9);
        }

        /// <summary>Collinear and unreachable targets preserve both lengths.</summary>
        [Theory]
        [InlineData(0f)]
        [InlineData(4f)]
        [InlineData(30f)]
        public void Limb_ClipsOnlyUnreachableTargets(float distance)
        {
                var (joint, end) = PlayerPose.SolveLimb(Vector3.Zero, Vector3.UnitX * distance, Vector3.UnitX, 5f);
                Assert.Equal(Vector3.UnitX * MathF.Min(distance, 10f), end);
                Assert.Equal(5f, joint.Length(), 4);
                Assert.Equal(5f, Vector3.Distance(joint, end), 4);
        }

        /// <summary>Walking, sprinting, retreat, jumping and landing preserve every segment.</summary>
        [Theory]
        [InlineData(30)]
        [InlineData(60)]
        public void Movement_AllBonesKeepTheirLengths(int fps)
        {
                var pose = new PlayerPose();
                PlayerBone[] standing = pose.Bones.ToArray();
                for (int frame = 0; frame < fps * 5; ++frame)
                {
                        int second = frame / fps;
                        float speed = second switch { 1 => 240f, 2 => -120f, _ => 120f };
                        pose.Update(Vector2.UnitY * (speed / fps), Front, second == 1, second != 3, 1f / fps);
                        foreach (PlayerBone bone in pose.Bones)
                        {
                                PlayerBone rest = standing[(int)bone.Part];
                                float length = Vector3.Distance(rest.Start, rest.End);
                                Assert.True(length > 0f);
                                Assert.Equal(length, Vector3.Distance(bone.Start, bone.End), 4);
                        }
                        if (second == 3)
                        {
                                Assert.True(pose.Bones[(int)PlayerPart.LeftFoot].Start.Z > 0f);
                                Assert.True(pose.Bones[(int)PlayerPart.RightFoot].Start.Z > 0f);
                        }
                }
        }

        /// <summary>Only actual travel advances the stride; blocking settles the lifted foot once.</summary>
        [Fact]
        public void Wall_SettlesThenStopsStepping()
        {
                var pose = new PlayerPose();
                var split = new PlayerPose();
                pose.Update(Vector2.UnitY * 8f, Front, false, true, Dt);
                for (int i = 0; i < 4; ++i)
                {
                        split.Update(Vector2.UnitY * 2f, Front, false, true, Dt);
                }
                Assert.Equal(pose.Bones.ToArray(), split.Bones.ToArray());
                float height = pose.Bones[(int)PlayerPart.LeftFoot].Start.Z;
                Assert.True(height > 0f);
                for (int i = 0; i < 10; ++i)
                {
                        pose.Update(Vector2.Zero, Front, true, true, Dt);
                        float next = pose.Bones[(int)PlayerPart.LeftFoot].Start.Z;
                        Assert.InRange(next, 0f, height);
                        Assert.Equal(0f, pose.Bones[(int)PlayerPart.RightFoot].Start.Z);
                        height = next;
                }
                Assert.Equal(0f, height);
                PlayerBone[] settled = pose.Bones.ToArray();
                pose.Update(Vector2.Zero, Front, true, true, Dt);
                Assert.Equal(settled, pose.Bones.ToArray());
        }

        /// <summary>Changing gait preserves the support point and extends the faster step.</summary>
        [Fact]
        public void MidStepSprint_LandsEarlierAndFartherWithoutSliding()
        {
                var walk = new PlayerPose();
                var sprint = new PlayerPose();
                Vector3 support = sprint.Bones[(int)PlayerPart.RightFoot].Start;
                walk.Update(Vector2.UnitY * 8f, Front, false, true, 4f * Dt);
                sprint.Update(Vector2.UnitY * 8f, Front, false, true, 4f * Dt);
                for (int i = 1; i <= 3; ++i)
                {
                        walk.Update(Vector2.UnitY * 2f, Front, false, true, Dt);
                        sprint.Update(Vector2.UnitY * 4f, Front, true, true, Dt);
                        Vector3 foot = sprint.Bones[(int)PlayerPart.RightFoot].Start;
                        Assert.Equal(support, foot + Vector3.UnitY * (8f + i * 4f));
                }
                Vector3 landed = sprint.Bones[(int)PlayerPart.LeftFoot].Start;
                Assert.Equal(0f, landed.Z);
                Assert.True(walk.Bones[(int)PlayerPart.LeftFoot].Start.Z > 0f);
                walk.Update(Vector2.UnitY * 2f, Front, false, true, Dt);
                Assert.Equal(0f, walk.Bones[(int)PlayerPart.LeftFoot].Start.Z);
                Assert.True(landed.Y + 20f > walk.Bones[(int)PlayerPart.LeftFoot].Start.Y + 16f);
        }

        /// <summary>Neither foot delays the first frame of a turn while stepping back.</summary>
        [Theory]
        [InlineData(2f, PlayerPart.LeftFoot, PlayerPart.RightFoot)]
        [InlineData(18f, PlayerPart.RightFoot, PlayerPart.LeftFoot)]
        public void Reversal_TurnsImmediatelyOnEitherFoot(float travel, PlayerPart swing, PlayerPart support)
        {
                var pose = new PlayerPose();
                pose.Update(Vector2.UnitY * travel, Front, false, true, travel / 120f);
                Assert.True(pose.Bones[(int)swing].Start.Z > 0f);
                Vector3 planted = pose.Bones[(int)support].Start;
                pose.Update(-Vector2.UnitY * 2f, Front + 0.2f, false, true, Dt);
                Assert.Equal(Front + 0.2f, pose.Bones[(int)PlayerPart.UpperBody].FacingRadians);
                Assert.Equal(Front + 0.2f, pose.Bones[(int)support].FacingRadians);
                Assert.Equal(planted, pose.Bones[(int)support].Start - Vector3.UnitY * 2f);
                Assert.True(pose.Bones[(int)swing].Start.Z > 0f);
        }
}
