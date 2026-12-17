#nullable enable

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using StarBreaker.Entities;
using StarBreaker.Entities.Components;
using StarBreaker.Players;
using StarBreaker.States;
using StarBreaker.Tiles;
using Xunit;

namespace StarBreaker.Tests.Integration;

public sealed partial class HeadlessFrameIntegrationTests
{
        private static Entity SpawnAttacker()
        {
                var map = new TileMap(40, 24, StarBreakerGame.DemoTileSize, StarBreakerGame.DemoElevationStep);
                StarBreakerGame.PopulateDemoTileMap(map);
                StarBreakerGame.RegisterPlayer(map, new GameSettings());
                return EntitySystem.Spawn(StarBreakerGame.PlayerTypeId, StarBreakerGame.DemoPlayerSpawnTile * map.TileSize);
        }

        /// <summary>
        /// 验证疾跑双击冲刺斩接管移动、在台阶处被地形阻挡并锁定跳跃输入。
        /// </summary>
        /// <param name="fps">无头模拟帧率。</param>
        [Theory]
        [InlineData(30)]
        [InlineData(60)]
        public void DashCrossSlash_StopsAtTile(int fps)
        {
                var player = SpawnAttacker();
                var motion = player.GetComponent<PlayerLocomotion>();
                var physics = player.GetComponent<PlayerPhysics>();
                var attack = player.GetComponent<PlayerAttackController>();
                var input = player.GetComponent<EntityInputComponent>();
                long tick = 0;
                float dt = 1f / fps;
                StepRepeated(ref tick, fps / 10, dt, CreateMouse(), Keys.D);
                StepTick(ref tick, dt, CreateMouse());
                StepTick(ref tick, dt, CreateMouse(), Keys.D);
                Assert.True(motion.IsSprinting);
                Vector2 before = player.Position;
                StepTick(ref tick, dt, CreateMouse(ButtonState.Pressed), Keys.D, Keys.Space);
                Assert.Equal(PlayerAttackId.DashCrossSlash, attack.Move.Id);
                Assert.False(input.HasBufferedPress(EntityActionIntent.Attack));
                Assert.False(motion.IsSprinting);
                Assert.True(player.Position.X > before.X + PlayerLocomotion.DefaultSprintSpeed * dt);
                StepRepeated(ref tick, fps / 5, dt, CreateMouse(), Keys.A);
                Assert.Equal(PlayerAttackPhase.Active, attack.Phase);
                Assert.Equal(0f, motion.FacingAngle);
                Assert.True(physics.IsGrounded);
                Assert.Equal(0f, physics.FootZ);
                Assert.Equal(188f, player.Position.X);
                StepRepeated(ref tick, fps / 5, dt, CreateMouse(), Keys.A);
                Assert.Equal(188f, player.Position.X);
        }

        /// <summary>
        /// 验证空中下砸冻结水平位移、在触地首帧进入落地硬直并在收招后恢复移动。
        /// </summary>
        /// <param name="fps">无头模拟帧率。</param>
        [Theory]
        [InlineData(30)]
        [InlineData(60)]
        public void AirSlam_LandsAndReleasesMovement(int fps)
        {
                var player = SpawnAttacker();
                var physics = player.GetComponent<PlayerPhysics>();
                var attack = player.GetComponent<PlayerAttackController>();
                var pose = player.GetComponent<PlayerPose>();
                long tick = 0;
                float dt = 1f / fps;
                StepRepeated(ref tick, fps * 3 / 10, dt, CreateMouse(), Keys.Space);
                Vector2 start = player.Position;
                Assert.False(physics.IsGrounded);
                StepTick(ref tick, dt, CreateMouse(ButtonState.Pressed), Keys.D);
                Assert.Equal(PlayerAttackId.AirSlam, attack.Move.Id);
                Assert.True(pose.Weapon.Active);
                for (int i = 0; i < fps / 5 && !physics.IsGrounded; ++i)
                {
                        StepTick(ref tick, dt, CreateMouse(), Keys.D);
                }

                Assert.True(physics.IsGrounded);
                Assert.Equal(0f, physics.FootZ);
                Assert.Equal(PlayerAttackPhase.ImpactRecovery, pose.Weapon.Phase);
                StepRepeated(ref tick, fps / 10, dt, CreateMouse(), Keys.D, Keys.Space);
                Assert.Equal(start, player.Position);
                Assert.True(physics.IsGrounded);
                StepRepeated(ref tick, fps / 5, dt, CreateMouse(), Keys.D);
                Assert.False(pose.Weapon.Active);
                Assert.True(player.Position.X > start.X);
        }

        /// <summary>
        /// 验证移动锁定期间鼠标按键仍能传入攻击控制器并正确派生上挑连段。
        /// </summary>
        [Fact]
        public void MouseCombo_QueuesUppercutWhileLocked()
        {
                var player = SpawnAttacker();
                var attack = player.GetComponent<PlayerAttackController>();
                long tick = 0;
                const float dt = 1f / 60f;
                StepTick(ref tick, dt, CreateMouse(ButtonState.Pressed));
                StepTick(ref tick, dt, CreateMouse(right: ButtonState.Pressed));
                Assert.Equal(PlayerAttackId.Slash1, attack.Move.Id);
                StepRepeated(ref tick, 16, dt, CreateMouse(), Keys.D);
                Assert.Equal(PlayerAttackId.Uppercut, attack.Move.Id);
                Assert.Equal(0f, player.GetComponent<PlayerLocomotion>().FacingAngle);
        }
}
