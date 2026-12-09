#nullable enable

using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using StarBreaker.Combat;
using StarBreaker.Entities;
using StarBreaker.Entities.Components;
using StarBreaker.Input;
using StarBreaker.Tiles;
using StarBreaker.UI;
using Xunit;

namespace StarBreaker.Tests.Integration;

/// <summary>
/// 验证 UI、输入、TileMap、实体与组件在无头帧循环中协同工作的集成测试。
/// </summary>
[Collection("StaticSystems")]
public sealed class HeadlessFrameIntegrationTests
{
        /// <summary>
        /// 在每个集成测试执行前重置静态输入、实体系统与阵营系统状态。
        /// </summary>
        public HeadlessFrameIntegrationTests()
        {
                InputSystem.Shutdown();
                InputSystem.Reset();
                EntitySystem.Initialize(8, clearBlueprints: true);
                FactionSystem.Reset();
        }

        /// <summary>
        /// 验证 UI 捕获输入时会阻断实体的键盘与指针移动，直到 UI 焦点释放。
        /// </summary>
        [Fact]
        public void FrameLoop_UiCaptureBlocksEntityKeyboardAndMouseMovement()
        {
                var viewport = new Rectangle(0, 0, 800, 600);
                var typedText = string.Empty;
                var ui = new UiView(
                        UiControls.InputField(
                                null!,
                                new Rectangle(20, 20, 180, 32),
                                text => typedText = text
                        )
                );

                EntitySystem.RegisterBlueprint(
                        "demo",
                        onUpdate: (entity, dt) =>
                        {
                                if (!InputSystem.UiCapturedKeyboard && InputSystem.IsKeyDown(Keys.D))
                                {
                                        entity.Position.X += 600f * dt;
                                }

                                if (
                                        !InputSystem.UiCapturedMouse
                                        && InputSystem.IsMousePressed(MouseButton.Left)
                                        && InputSystem.Pointer is Point pointer
                                )
                                {
                                        entity.Position = new Vector2(pointer.X, pointer.Y);
                                }
                        }
                );

                Entity entity = EntitySystem.Spawn("demo", new Vector2(100, 100));

                InputSystem.Update(
                        true,
                        viewport,
                        new KeyboardState(),
                        new MouseState(40, 30, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released)
                );
                ui.Update();
                EntitySystem.Update(1f / 60f);

                InputSystem.Update(
                        true,
                        viewport,
                        new KeyboardState(),
                        new MouseState(40, 30, 0, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released)
                );
                ui.Update();
                EntitySystem.Update(1f / 60f);

                Assert.True(InputSystem.UiCapturedMouse);
                Assert.True(InputSystem.UiCapturedKeyboard);
                Assert.Equal(new Vector2(100, 100), entity.Position);

                InputSystem.OnTextInput('k');
                InputSystem.Update(
                        true,
                        viewport,
                        new KeyboardState(Keys.D),
                        new MouseState(40, 30, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released)
                );
                ui.Update();
                EntitySystem.Update(1f / 60f);

                Assert.Equal("k", typedText);
                Assert.Equal(new Vector2(100, 100), entity.Position);

                InputSystem.Update(
                        true,
                        viewport,
                        new KeyboardState(Keys.Escape),
                        new MouseState(300, 250, 0, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released)
                );
                ui.Update();
                EntitySystem.Update(1f / 60f);

                Assert.False(InputSystem.UiCapturedMouse);
                Assert.False(InputSystem.UiCapturedKeyboard);
                Assert.Equal(new Vector2(300, 250), entity.Position);
        }

        /// <summary>
        /// 验证实体输入、瓦片碰撞、完整伤害结算与外部统一死亡扫描在多帧更新中协同工作。
        /// </summary>
        [Fact]
        public void EntityPipeline_InputMovementTileCollisionAttackAndDespawnWorkTogether()
        {
                var map = new TileMap(width: 8, height: 8, tileSize: 16, elevationStep: 8);
                for (int y = 0; y < 8; ++y)
                {
                        for (int x = 0; x < 8; ++x)
                        {
                                map.SetTile(x, y, id: 1, z: 0);
                        }
                }

                var hits = new List<Entity>();
                var damageResults = new List<DamageApplyResult>();
                var resolvedResults = new List<DamageApplyResult>();

                EntitySystem.RegisterBlueprint(
                        "fighter",
                        onSpawn: entity =>
                        {
                                entity.AddComponent(new FactionComponent(FactionSystem.Player));
                                entity.AddComponent(new EntityInputComponent());
                                entity.AddComponent(new TileColliderComponent(new Vector2(14f, 14f)));
                                entity.AddComponent(new ColliderComponent(new Vector2(14f, 14f), layer: 1u, mask: 2u));
                                entity.AddComponent(new HealthComponent(maxHealth: 50));
                        },
                        onUpdate: (entity, dt) =>
                        {
                                EntityInputComponent input = entity.GetComponent<EntityInputComponent>();
                                TileColliderComponent tileCollider = entity.GetComponent<TileColliderComponent>();
                                tileCollider.MoveAndCollide(entity, map, input.MoveIntent * 120f * dt);

                                if (input.IsPressed(EntityActionIntent.Primary))
                                {
                                        EntitySystem.Spawn(
                                                "slash",
                                                entity.Position + new Vector2(10f, 0f)
                                        );
                                }
                        }
                );

                EntitySystem.RegisterBlueprint(
                        "slash",
                        onSpawn: entity =>
                        {
                                entity.AddComponent(new FactionComponent(FactionSystem.Player));
                                entity.AddComponent(new ColliderComponent(new Vector2(20f, 16f), layer: 8u, mask: 2u, isTrigger: true));
                                entity.AddComponent(
                                        new DamageComponent(
                                                DamageEntry.Physical(50f),
                                                enabled: true,
                                                knockback: new Vector2(6f, 0f)
                                        )
                                );
                        },
                        onUpdate: (entity, _) =>
                        {
                                if (DamageSystem.ResolveOverlaps(entity, hits, damageResults) > 0)
                                {
                                        resolvedResults.AddRange(damageResults);
                                }

                                EntitySystem.Despawn(entity);
                        }
                );

                EntitySystem.RegisterBlueprint(
                        "dummy",
                        onSpawn: entity =>
                        {
                                entity.AddComponent(new FactionComponent(FactionSystem.Enemy));
                                entity.AddComponent(new ColliderComponent(new Vector2(16f, 16f), layer: 2u, mask: 0u));
                                entity.AddComponent(new HealthComponent(maxHealth: 40));
                                entity.AddComponent(new DefenseComponent(defenseLevel: 0, physicalDefense: 10f));
                        }
                );

                Entity player = EntitySystem.Spawn("fighter", new Vector2(20f, 20f));
                Entity enemy = EntitySystem.Spawn("dummy", new Vector2(44f, 20f));
                EntityHandle enemyHandle = enemy.Handle;
                HealthComponent enemyHealth = enemy.GetComponent<HealthComponent>();

                EntityInputComponent playerInput = player.GetComponent<EntityInputComponent>();
                playerInput.BeginFrame();
                playerInput.SetMoveIntent(new Vector2(1f, 0f));
                playerInput.SetAction(EntityActionIntent.Primary, true);

                EntitySystem.Update(0.1f);
                Assert.Equal(new Vector2(32f, 20f), player.Position);
                Assert.True(EntitySystem.IsAlive(enemyHandle));
                Assert.True(enemyHealth.IsAlive);

                playerInput.BeginFrame();
                EntitySystem.Update(0.1f);
                Assert.Single(resolvedResults);
                Assert.True(resolvedResults[0].HitAccepted);
                Assert.Equal(40, resolvedResults[0].AppliedAmount);
                Assert.True(resolvedResults[0].Fatal);
                Assert.Equal(new Vector2(6f, 0f), resolvedResults[0].Knockback);
                Assert.False(enemyHealth.IsAlive);
                Assert.True(EntitySystem.IsAlive(enemyHandle));

                Assert.Equal(1, DamageSystem.DespawnDeadEntities());
                Assert.False(EntitySystem.IsAlive(enemyHandle));
                Assert.Equal(1, EntitySystem.ActiveCount);
        }

        /// <summary>
        /// 验证同一实体通过开关 DamageComponent 控制全身攻击判定，同时保持非 Trigger 实体分离能力。
        /// </summary>
        [Fact]
        public void WholeBodyCombatant_TogglesAttackRoleWhileRetainingSolidSeparation()
        {
                var overlapBuffer = new List<Entity>();
                var results = new List<DamageApplyResult>();

                EntitySystem.RegisterBlueprint(
                        "brawler",
                        onSpawn: entity =>
                        {
                                entity.AddComponent(new ColliderComponent(new Vector2(16f, 16f), layer: 1u, mask: 1u, isTrigger: false));
                                entity.AddComponent(new HealthComponent(maxHealth: 100));
                                entity.AddComponent(new DamageComponent(DamageEntry.Physical(30f), enabled: false));
                        },
                        onUpdate: (entity, _) => DamageSystem.ResolveOverlaps(entity, overlapBuffer, results)
                );

                Entity fighterA = EntitySystem.Spawn("brawler", new Vector2(0f, 0f), e => e.AddComponent(new FactionComponent(FactionSystem.Player)));
                Entity fighterB = EntitySystem.Spawn("brawler", new Vector2(12f, 0f), e => e.AddComponent(new FactionComponent(FactionSystem.Enemy)));

                ColliderComponent colliderA = fighterA.GetComponent<ColliderComponent>();
                DamageComponent damageA = fighterA.GetComponent<DamageComponent>();
                DamageComponent damageB = fighterB.GetComponent<DamageComponent>();
                HealthComponent healthA = fighterA.GetComponent<HealthComponent>();
                HealthComponent healthB = fighterB.GetComponent<HealthComponent>();

                Assert.True(colliderA.TryGetSeparation(fighterA, fighterB, out Vector2 separation));
                Assert.Equal(new Vector2(-4f, 0f), separation);

                EntitySystem.Update(1f / 60f);
                Assert.Equal(100, healthA.CurrentHealth);
                Assert.Equal(100, healthB.CurrentHealth);

                damageA.BeginAttack();
                EntitySystem.Update(1f / 60f);
                Assert.Equal(100, healthA.CurrentHealth);
                Assert.Equal(70, healthB.CurrentHealth);
                Assert.True(colliderA.TryGetSeparation(fighterA, fighterB, out _));

                EntitySystem.Update(1f / 60f);
                Assert.Equal(70, healthB.CurrentHealth);

                damageA.EndAttack();
                damageB.BeginAttack();
                EntitySystem.Update(1f / 60f);
                Assert.Equal(70, healthA.CurrentHealth);
                Assert.Equal(70, healthB.CurrentHealth);

                damageA.BeginAttack();
                damageB.BeginAttack();
                EntitySystem.Update(1f / 60f);
                Assert.Equal(40, healthA.CurrentHealth);
                Assert.Equal(40, healthB.CurrentHealth);
                Assert.True(colliderA.TryGetSeparation(fighterA, fighterB, out _));
        }

        /// <summary>
        /// 验证同帧互杀场景下双方均可完成伤害结算，并在更新结束由外部扫描统一销毁。
        /// </summary>
        [Fact]
        public void SameFrameMutualKill_CompletesBothResolutionsBeforeExternalDespawnSweep()
        {
                var overlapBuffer = new List<Entity>();
                var frameResults = new List<DamageApplyResult>();
                var allResults = new List<DamageApplyResult>();

                EntitySystem.RegisterBlueprint(
                        "duelist",
                        onSpawn: entity =>
                        {
                                entity.AddComponent(new ColliderComponent(new Vector2(16f, 16f), layer: 1u, mask: 1u));
                                entity.AddComponent(new HealthComponent(maxHealth: 30));
                                entity.AddComponent(new DamageComponent(DamageEntry.Physical(30f), enabled: true));
                        },
                        onUpdate: (entity, _) =>
                        {
                                if (DamageSystem.ResolveOverlaps(entity, overlapBuffer, frameResults) > 0)
                                {
                                        allResults.AddRange(frameResults);
                                }
                        }
                );

                Entity duelistA = EntitySystem.Spawn("duelist", new Vector2(0f, 0f), e => e.AddComponent(new FactionComponent(FactionSystem.Player)));
                Entity duelistB = EntitySystem.Spawn("duelist", new Vector2(8f, 0f), e => e.AddComponent(new FactionComponent(FactionSystem.Enemy)));
                EntityHandle handleA = duelistA.Handle;
                EntityHandle handleB = duelistB.Handle;

                EntitySystem.Update(1f / 60f);

                Assert.Equal(2, allResults.Count);
                Assert.All(allResults, r =>
                {
                        Assert.True(r.HitAccepted);
                        Assert.True(r.Fatal);
                        Assert.Equal(30, r.AppliedAmount);
                });
                Assert.False(duelistA.GetComponent<HealthComponent>().IsAlive);
                Assert.False(duelistB.GetComponent<HealthComponent>().IsAlive);
                Assert.True(EntitySystem.IsAlive(handleA));
                Assert.True(EntitySystem.IsAlive(handleB));
                Assert.Equal(2, EntitySystem.ActiveCount);

                Assert.Equal(2, DamageSystem.DespawnDeadEntities());
                Assert.False(EntitySystem.IsAlive(handleA));
                Assert.False(EntitySystem.IsAlive(handleB));
                Assert.Equal(0, EntitySystem.ActiveCount);
        }

        /// <summary>
        /// 验证直接扣血能够绕过防御、抗性与无敌帧并被外部统一死亡扫描清理。
        /// </summary>
        [Fact]
        public void DirectHealthDeduction_BypassesDefenseAndInvulnerabilityBeforeExternalSweep()
        {
                EntitySystem.RegisterBlueprint("actor");
                Entity attacker = EntitySystem.Spawn("actor");
                attacker.AddComponent(new FactionComponent(FactionSystem.Player));
                attacker.AddComponent(new DamageComponent(DamageEntry.Physical(100f), enabled: true));

                Entity armoredTarget = EntitySystem.Spawn("actor");
                armoredTarget.AddComponent(new FactionComponent(FactionSystem.Enemy));
                var targetHealth = armoredTarget.AddComponent(new HealthComponent(maxHealth: 50, defaultInvulnerabilityDuration: 1f));
                armoredTarget.AddComponent(new DefenseComponent(defenseLevel: 5, physicalDefense: 999f, physicalResistance: 0f));
                EntityHandle targetHandle = armoredTarget.Handle;

                Entity bystander = EntitySystem.Spawn("actor");
                bystander.AddComponent(new HealthComponent(maxHealth: 50));
                EntityHandle bystanderHandle = bystander.Handle;

                Entity prop = EntitySystem.Spawn("actor");
                EntityHandle propHandle = prop.Handle;

                DamageApplyResult blockedByDefense = DamageSystem.TryApplyAttack(attacker, armoredTarget);
                Assert.True(blockedByDefense.HitAccepted);
                Assert.Equal(0, blockedByDefense.AppliedAmount);
                Assert.Equal(50, targetHealth.CurrentHealth);
                Assert.False(targetHealth.IsInvulnerable);

                Assert.Equal(10, targetHealth.ApplyCalculatedDamage(10, hitId: 99, invulnerabilityDuration: 2f));
                Assert.True(targetHealth.IsInvulnerable);
                Assert.Equal(40, targetHealth.CurrentHealth);

                Assert.Equal(40, targetHealth.DeductHealth(40));
                Assert.Equal(0, targetHealth.CurrentHealth);
                Assert.False(targetHealth.IsAlive);
                Assert.True(EntitySystem.IsAlive(targetHandle));

                Assert.Equal(1, DamageSystem.DespawnDeadEntities());
                Assert.False(EntitySystem.IsAlive(targetHandle));
                Assert.True(EntitySystem.IsAlive(bystanderHandle));
                Assert.True(EntitySystem.IsAlive(propHandle));
        }
}
