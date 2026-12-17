#nullable enable

using System;
using Microsoft.Xna.Framework;
using StarBreaker.Entities;
using StarBreaker.Players;
using StarBreaker.Tiles;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证玩家在阶梯地形上的物理移动、跳跃、支撑判定与可配置参数的单元测试。
/// </summary>
public sealed class PlayerPhysicsTests
{
        /// <summary>
        /// 验证水平速度仅影响跳跃距离，不改变跳跃高度与滞空时间。
        /// </summary>
        /// <param name="fps">模拟帧率。</param>
        /// <param name="speed">水平移动速度。</param>
        [Theory]
        [InlineData(30, 60)]
        [InlineData(60, 60)]
        [InlineData(30, 120)]
        [InlineData(60, 120)]
        public void FlatJump_UsesHorizontalSpeedOnlyForRange(int fps, int speed)
        {
                var entity = new Entity { Position = new Vector2(8f, 8f) };
                var physics = new PlayerPhysics(entity, new TileMap(10, 1));
                var velocity = new Vector2(speed, 0f);
                float dt = 1f / fps;
                Assert.Equal(velocity * dt, physics.Update(velocity, false, dt));
                Assert.True(physics.IsGrounded);

                float start = entity.Position.X;
                float peak = 0f;
                int frames = fps * 6 / 10;
                for (int i = 0; i < frames; ++i)
                {
                        physics.Update(velocity, i == 0 || i == frames / 2, dt);
                        peak = Math.Max(peak, physics.FootZ);
                        Assert.Equal(i == frames - 1, physics.IsGrounded);
                }

                Assert.Equal(PlayerPhysics.DefaultJumpHeight, peak);
                Assert.Equal(speed * 0.6f, entity.Position.X - start, 3);
                Assert.Equal(0f, physics.FootZ);
                Assert.Equal(0f, physics.VerticalVelocity);
        }

        /// <summary>
        /// 验证起跳时仅能越过高于起跳点一级高程的侧墙，两级高墙会被阻挡。
        /// </summary>
        /// <param name="fps">模拟帧率。</param>
        /// <param name="floor">起跳地面高程。</param>
        /// <param name="rise">前方台阶相对高程差。</param>
        [Theory]
        [InlineData(30, 0, 1)]
        [InlineData(60, 0, 1)]
        [InlineData(30, 0, 2)]
        [InlineData(60, 0, 2)]
        [InlineData(60, 3, 1)]
        [InlineData(60, 3, 2)]
        public void WallJump_ClearsOnlyOneLevelAboveTakeoff(int fps, int floor, int rise)
        {
                var map = new TileMap(8, 1);
                for (int x = 0; x < map.Width; ++x)
                {
                        map.SetTile(x, 0, 1, (short)(x < 2 ? floor : floor + rise));
                }

                var entity = new Entity { Position = new Vector2(28f, 8f) };
                var physics = new PlayerPhysics(entity, map);
                var velocity = new Vector2(60f, 0f);
                float dt = 1f / fps;
                Assert.Equal(floor, physics.FootZ);
                Assert.Equal(Vector2.Zero, physics.Update(velocity, false, dt));
                Assert.Equal(Vector2.Zero, physics.Update(velocity, true, dt));
                Assert.True(physics.VerticalVelocity > 0f);
                Assert.False(physics.IsGrounded);

                float peak = physics.FootZ;
                for (int i = 1; i < fps; ++i)
                {
                        Vector2 delta = physics.Update(velocity, false, dt);
                        peak = Math.Max(peak, physics.FootZ);
                        if (physics.FootZ < floor + rise)
                                Assert.Equal(Vector2.Zero, delta);
                }

                Assert.Equal(floor + PlayerPhysics.DefaultJumpHeight, peak);
                Assert.Equal(rise == 1, entity.Position.X > 32f);
                Assert.True(physics.IsGrounded);
                Assert.Equal(rise == 1 ? floor + 1 : floor, physics.FootZ);
                Assert.Equal(0f, physics.VerticalVelocity);
        }

        /// <summary>
        /// 验证离开高台后直至整个脚底碰撞盒悬空才开始下落并落稳到低台阶。
        /// </summary>
        /// <param name="fps">模拟帧率。</param>
        [Theory]
        [InlineData(30)]
        [InlineData(60)]
        public void WalkOffEdge_FallsToLowerSupportAndStops(int fps)
        {
                var map = new TileMap(1, 4);
                map.SetTile(0, 0, 1, 4);
                map.SetTile(0, 1, 1, 1);
                var entity = new Entity { Position = new Vector2(8f, 16f) };
                var physics = new PlayerPhysics(entity, map);
                float dt = 1f / fps;
                var velocity = new Vector2(0f, 60f);
                physics.Update(velocity, false, dt);
                Assert.True(physics.IsGrounded);
                Assert.Equal(4f, physics.FootZ);

                for (int i = 1; i < fps / 15; ++i)
                {
                        physics.Update(velocity, false, dt);
                }

                Assert.Equal(20f, entity.Position.Y);
                Assert.False(physics.IsGrounded);
                Assert.InRange(physics.FootZ, 3f, 3.9999f);
                Assert.True(physics.VerticalVelocity < 0f);
                for (int i = 0; i < fps; ++i)
                {
                        physics.Update(Vector2.Zero, false, dt);
                }

                Assert.True(physics.IsGrounded);
                Assert.Equal(1f, physics.FootZ);
                Assert.Equal(0f, physics.VerticalVelocity);
        }

        /// <summary>
        /// 验证贴近远端高墙时既不会误抬升角色高度，也不会阻止沿墙方向滑动。
        /// </summary>
        [Fact]
        public void DistantWall_OnlyBlocksInwardMotion()
        {
                var map = new TileMap(600, 2);
                map.SetTile(512, 0, 1, 2);
                var entity = new Entity { Position = new Vector2(8188f, 8f) };
                var physics = new PlayerPhysics(entity, map);

                Vector2 delta = physics.Update(new Vector2(60f, 60f), false, 1f / 60f);

                Assert.Equal(new Vector2(0f, 1f), delta);
                Assert.Equal(0f, physics.FootZ);
        }

        /// <summary>
        /// 验证跳跃高度、上升耗时与垂直速度属性均可按实例配置并实时派生重力。
        /// </summary>
        [Fact]
        public void Properties_AllowCustomJumpTuningAndDirectVerticalVelocityWrite()
        {
                var entity = new Entity { Position = new Vector2(8f, 8f) };
                var physics = new PlayerPhysics(entity, new TileMap(4, 1))
                {
                        JumpHeight = 2.5f,
                        TimeToApex = 0.5,
                };

                Assert.Equal(20.0, physics.Gravity, 6);

                float peak = 0f;
                for (int i = 0; i < 60; ++i)
                {
                        physics.Update(Vector2.Zero, i == 0, 1f / 60f);
                        peak = Math.Max(peak, physics.FootZ);
                }

                Assert.Equal(2.5f, peak, 3);
                physics.VerticalVelocity = -12.5f;
                Assert.Equal(-12.5f, physics.VerticalVelocity);
        }
}
