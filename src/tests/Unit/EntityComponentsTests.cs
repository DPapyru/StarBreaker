#nullable enable

using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using StarBreaker.Entities;
using StarBreaker.Entities.Components;
using StarBreaker.Tiles;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 内置实体输入、瓦片碰撞、重叠检测与生命值组件的单元测试。
/// </summary>
[Collection("StaticSystems")]
public sealed class EntityComponentsTests
{
        /// <summary>
        /// 在每个测试运行前初始化实体池并清空蓝图。
        /// </summary>
        public EntityComponentsTests()
        {
                EntitySystem.Initialize(16, clearBlueprints: true);
        }

        /// <summary>
        /// 验证移动意图向量归一化以及动作按下、持续与释放的边沿状态追踪。
        /// </summary>
        [Fact]
        public void EntityInput_NormalizesMoveIntentAndTracksActionEdges()
        {
                var input = new EntityInputComponent();

                input.BeginFrame();
                input.SetMoveIntent(new Vector2(3f, 4f));
                input.SetAction(EntityActionIntent.Attack, true);

                Assert.Equal(1f, input.MoveIntent.Length(), 3);
                Assert.True(input.IsPressed(EntityActionIntent.Attack));
                Assert.True(input.IsHeld(EntityActionIntent.Attack));
                Assert.False(input.IsReleased(EntityActionIntent.Attack));

                input.BeginFrame();
                input.SetAction(EntityActionIntent.Attack, true);
                Assert.False(input.IsPressed(EntityActionIntent.Attack));
                Assert.True(input.IsHeld(EntityActionIntent.Attack));

                input.BeginFrame();
                input.SetAction(EntityActionIntent.Attack, false);
                Assert.False(input.IsHeld(EntityActionIntent.Attack));
                Assert.True(input.IsReleased(EntityActionIntent.Attack));
        }

        /// <summary>
        /// 验证手动调用 CommitFrame、SetFacingX、扩展动作槽位与 Reset 清空输入及历史状态的行为。
        /// </summary>
        [Fact]
        public void EntityInput_CommitFrameAndResetUpdateFacingAndClearHistory()
        {
                var input = new EntityInputComponent();

                input.BeginFrame();
                input.SetMoveIntent(new Vector2(1f, 0f));
                input.SetFacingX(-3);
                input.SetAction(EntityActionIntent.Attack2, true);
                input.SetAction(EntityActionIntent.SpecialAttack, true);
                input.SetAction(EntityActionIntent.Interact, true);
                input.CommitFrame(0.25f);

                Assert.Equal(-1, input.FacingX);
                Assert.Equal(Input.InputDirection8.E, input.CurrentWorldDirection);
                Assert.Equal(0.25f, input.ElapsedTime, 3);
                Assert.Equal(1, input.HistoryCount);
                Assert.True(input.IsPressed(EntityActionIntent.Attack2));
                Assert.True(input.IsHeld(EntityActionIntent.SpecialAttack));
                Assert.True(input.IsHeld(EntityActionIntent.Interact));
                Assert.Equal(0.25f, input.GetHoldDuration(EntityActionIntent.SpecialAttack), 3);

                input.Reset();
                Assert.Equal(1, input.FacingX);
                Assert.Equal(Input.InputDirection8.Neutral, input.CurrentWorldDirection);
                Assert.Equal(0f, input.ElapsedTime);
                Assert.Equal(0L, input.ConsumedSequenceId);
                Assert.Equal(0, input.HistoryCount);
                Assert.Equal(0f, input.GetHoldDuration(EntityActionIntent.SpecialAttack));
                Assert.Equal(0f, input.GetLastHoldDuration(EntityActionIntent.SpecialAttack));
                Assert.False(input.HasBufferedPress(EntityActionIntent.Attack2));
        }

        /// <summary>
        /// 验证瓦片碰撞体在高墙处滑动、在步高限制内登高阶梯，并遵守自定义阻挡回调与地图边界。
        /// </summary>
        [Fact]
        public void TileCollider_SlidesAlongHighWallAndStepsUpWithinLimit()
        {
                var map = new TileMap(width: 6, height: 6, tileSize: 16, elevationStep: 8);
                for (int y = 0; y < 6; ++y)
                {
                        for (int x = 0; x < 6; ++x)
                        {
                                map.SetTile(x, y, id: 1, z: 0);
                        }
                }

                map.SetTile(2, 1, id: 2, z: 3);
                map.SetTile(1, 2, id: 2, z: 1);
                map.SetTile(1, 3, id: 2, z: 2);

                EntitySystem.RegisterBlueprint("walker");
                Entity entity = EntitySystem.Spawn("walker", new Vector2(18f, 18f));
                var collider = entity.AddComponent(new TileColliderComponent(new Vector2(12f, 12f), maxStepUp: 1));

                TileMoveResult hitWall = collider.MoveAndCollide(entity, map, new Vector2(8f, 4f));
                Assert.True(hitWall.HitX);
                Assert.False(hitWall.HitY);
                Assert.Equal(20f, entity.Position.X);
                Assert.Equal(22f, entity.Position.Y);

                TileMoveResult steppedOne = collider.MoveAndCollide(entity, map, new Vector2(0f, 14f));
                Assert.False(steppedOne.HitY);
                Assert.Equal(1, collider.CurrentElevation);

                TileMoveResult steppedTwo = collider.MoveAndCollide(entity, map, new Vector2(0f, 16f));
                Assert.False(steppedTwo.HitY);
                Assert.Equal(2, collider.CurrentElevation);

                collider.CustomTileBlocked = (tile, _) => tile.Id == 9;
                map.SetTile(0, 3, id: 9, z: 2);
                TileMoveResult hitCustom = collider.MoveAndCollide(entity, map, new Vector2(-50f, 0f));
                Assert.True(hitCustom.HitX);
                Assert.Equal(16f, entity.Position.X);

                collider.CustomTileBlocked = null;
                map.SetTile(0, 3, id: 1, z: 2);
                TileMoveResult hitBounds = collider.MoveAndCollide(entity, map, new Vector2(-50f, 0f));
                Assert.True(hitBounds.HitX);
                Assert.Equal(0f, entity.Position.X);
        }

        /// <summary>
        /// 验证开启空洞瓦片阻挡后会阻止实体移入 ID 为 0 的瓦片。
        /// </summary>
        [Fact]
        public void TileCollider_BlockVoidTiles_BlocksZeroIdTiles()
        {
                var map = new TileMap(width: 4, height: 4, tileSize: 16);
                map.SetTile(0, 0, id: 1, z: 0);

                EntitySystem.RegisterBlueprint("walker");
                Entity entity = EntitySystem.Spawn("walker", new Vector2(2f, 2f));
                var collider = entity.AddComponent(new TileColliderComponent(new Vector2(10f, 10f))
                {
                        BlockVoidTiles = true,
                });

                TileMoveResult result = collider.MoveAndCollide(entity, map, new Vector2(10f, 0f));
                Assert.True(result.HitX);
                Assert.Equal(6f, entity.Position.X);
        }

        /// <summary>
        /// 验证图层与掩码过滤、重叠收集、分离向量计算以及禁用碰撞体时的行为。
        /// </summary>
        [Fact]
        public void Collider_CollectsLayerFilteredOverlapsAndComputesSeparation()
        {
                EntitySystem.RegisterBlueprint("box");
                Entity player = EntitySystem.Spawn("box", new Vector2(10f, 10f));
                Entity enemy = EntitySystem.Spawn("box", new Vector2(22f, 14f));
                Entity ally = EntitySystem.Spawn("box", new Vector2(12f, 12f));

                var playerCol = player.AddComponent(new ColliderComponent(new Vector2(16f, 16f), layer: 1u, mask: 2u));
                enemy.AddComponent(new ColliderComponent(new Vector2(16f, 16f), layer: 2u, mask: 1u));
                ally.AddComponent(new ColliderComponent(new Vector2(16f, 16f), layer: 4u, mask: 1u));

                var overlaps = new List<Entity>();
                int count = playerCol.CollectOverlaps(player, overlaps);

                Assert.Equal(1, count);
                Assert.Same(enemy, overlaps[0]);
                Assert.True(playerCol.TryGetSeparation(player, enemy, out Vector2 separation));
                Assert.Equal(new Vector2(-4f, 0f), separation);
                Assert.Same(enemy, playerCol.FindFirstOverlap(player));

                playerCol.Enabled = false;
                Assert.Null(playerCol.FindFirstOverlap(player));
                Assert.Equal(0, playerCol.CollectOverlaps(player, overlaps));
        }

        /// <summary>
        /// 验证碰撞体在任意一方为 Trigger 时不会计算分离推挤向量，同时保留重叠查询能力。
        /// </summary>
        [Fact]
        public void Collider_TryGetSeparation_IgnoresTriggersWhilePreservingOverlaps()
        {
                EntitySystem.RegisterBlueprint("box");
                Entity solidA = EntitySystem.Spawn("box", new Vector2(10f, 10f));
                Entity solidB = EntitySystem.Spawn("box", new Vector2(22f, 14f));
                Entity trigger = EntitySystem.Spawn("box", new Vector2(14f, 12f));
                Entity triggerOther = EntitySystem.Spawn("box", new Vector2(16f, 12f));

                var solidColA = solidA.AddComponent(new ColliderComponent(new Vector2(16f, 16f)));
                solidB.AddComponent(new ColliderComponent(new Vector2(16f, 16f)));
                var triggerCol = trigger.AddComponent(new ColliderComponent(new Vector2(16f, 16f), isTrigger: true));
                triggerOther.AddComponent(new ColliderComponent(new Vector2(16f, 16f), isTrigger: true));

                Assert.True(solidColA.TryGetSeparation(solidA, solidB, out Vector2 solidSeparation));
                Assert.Equal(new Vector2(-4f, 0f), solidSeparation);

                Assert.True(solidColA.Overlaps(solidA, trigger));
                Assert.True(triggerCol.Overlaps(trigger, solidA));
                Assert.True(triggerCol.Overlaps(trigger, triggerOther));

                var overlaps = new List<Entity>();
                Assert.Equal(3, solidColA.CollectOverlaps(solidA, overlaps));
                Assert.Contains(trigger, overlaps);

                Assert.Equal(3, triggerCol.CollectOverlaps(trigger, overlaps));
                Assert.Contains(solidA, overlaps);
                Assert.Same(solidA, triggerCol.FindFirstOverlap(trigger));

                Assert.False(solidColA.TryGetSeparation(solidA, trigger, out Vector2 otherTriggerSep));
                Assert.Equal(Vector2.Zero, otherTriggerSep);

                Assert.False(triggerCol.TryGetSeparation(trigger, solidA, out Vector2 selfTriggerSep));
                Assert.Equal(Vector2.Zero, selfTriggerSep);

                Assert.False(triggerCol.TryGetSeparation(trigger, triggerOther, out Vector2 bothTriggersSep));
                Assert.Equal(Vector2.Zero, bothTriggersSep);
        }

        /// <summary>
        /// 验证直接扣血旁路、结算扣血门禁、零伤害命中记录、无敌帧、治疗重置与命中记录环覆盖。
        /// </summary>
        [Fact]
        public void Health_DifferentiatesDirectDeductFromCalculatedDamageAndTracksHitRing()
        {
                Assert.Throws<ArgumentOutOfRangeException>(() => new HealthComponent(0));
                Assert.Throws<ArgumentOutOfRangeException>(() => new HealthComponent(-5));
                Assert.Throws<ArgumentOutOfRangeException>(() => new HealthComponent(10, -0.1f));

                var health = new HealthComponent(maxHealth: 100, defaultInvulnerabilityDuration: 0.25f);
                Assert.Throws<ArgumentOutOfRangeException>(() => health.DeductHealth(-1));
                Assert.Throws<ArgumentOutOfRangeException>(() => health.ApplyCalculatedDamage(-1));
                Assert.Throws<ArgumentOutOfRangeException>(() => health.ApplyCalculatedDamage(1, invulnerabilityDuration: -0.1f));

                Assert.True(health.CanAcceptHit(10));
                Assert.Equal(0, health.ApplyCalculatedDamage(0, hitId: 10, invulnerabilityDuration: 0.5f));
                Assert.Equal(100, health.CurrentHealth);
                Assert.True(health.HasRecordedHit(10));
                Assert.False(health.CanAcceptHit(10));
                Assert.False(health.IsInvulnerable);

                Assert.True(health.CanAcceptHit(11));
                Assert.Equal(30, health.ApplyCalculatedDamage(30, hitId: 11));
                Assert.Equal(70, health.CurrentHealth);
                Assert.True(health.IsInvulnerable);
                Assert.Equal(0.25f, health.InvulnerabilityRemaining);
                Assert.False(health.CanAcceptHit(12));
                Assert.Equal(0, health.ApplyCalculatedDamage(20, hitId: 12));
                Assert.False(health.HasRecordedHit(12));

                Assert.Equal(15, health.DeductHealth(15));
                Assert.Equal(55, health.CurrentHealth);
                Assert.Equal(0, health.DeductHealth(0));

                health.Tick(0.3f);
                Assert.False(health.IsInvulnerable);
                Assert.False(health.CanAcceptHit(11));
                Assert.Equal(0, health.ApplyCalculatedDamage(10, hitId: 11));
                Assert.True(health.CanAcceptHit(12));

                Assert.Equal(10, health.ApplyCalculatedDamage(10, hitId: 12, invulnerabilityDuration: 0.6f));
                Assert.Equal(0.6f, health.InvulnerabilityRemaining);
                health.Tick(0.6f);
                Assert.False(health.IsInvulnerable);

                Assert.Equal(5, health.DeductHealth(5));
                Assert.Equal(40, health.CurrentHealth);
                Assert.False(health.IsInvulnerable);

                Assert.Equal(15, health.Heal(15));
                Assert.Equal(55, health.CurrentHealth);
                Assert.Equal(45, health.Heal(100));
                Assert.Equal(100, health.CurrentHealth);

                Assert.Equal(100, health.ApplyCalculatedDamage(150, hitId: 14));
                Assert.Equal(0, health.CurrentHealth);
                Assert.False(health.IsAlive);
                Assert.False(health.CanAcceptHit(15));
                Assert.Equal(0, health.ApplyCalculatedDamage(10, hitId: 15));
                Assert.Equal(0, health.DeductHealth(10));
                Assert.Equal(0, health.Heal(10));

                health.ResetHealth(newMaxHealth: 120);
                Assert.True(health.IsAlive);
                Assert.Equal(120, health.MaxHealth);
                Assert.Equal(120, health.CurrentHealth);
                Assert.False(health.IsInvulnerable);
                Assert.False(health.HasRecordedHit(11));
                Assert.False(health.HasRecordedHit(0));

                var ringHealth = new HealthComponent(maxHealth: 200);
                Assert.Equal(1, ringHealth.ApplyCalculatedDamage(1, hitId: 11));
                for (int i = 0; i < HealthComponent.MaxTrackedHits; ++i)
                {
                        Assert.Equal(1, ringHealth.ApplyCalculatedDamage(1, hitId: 100 + i));
                }

                Assert.False(ringHealth.CanAcceptHit(100 + HealthComponent.MaxTrackedHits - 1));
                Assert.Equal(0, ringHealth.ApplyCalculatedDamage(1, hitId: 100 + HealthComponent.MaxTrackedHits - 1));
                Assert.True(ringHealth.CanAcceptHit(11));
                Assert.Equal(1, ringHealth.ApplyCalculatedDamage(1, hitId: 11));

                int remaining = ringHealth.CurrentHealth;
                Assert.Equal(remaining, ringHealth.DeductHealth(remaining + 50));
                Assert.False(ringHealth.IsAlive);
        }
}
