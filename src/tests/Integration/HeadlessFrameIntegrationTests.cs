#nullable enable

using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using StarBreaker.Assets;
using StarBreaker.Combat;
using StarBreaker.Entities;
using StarBreaker.Entities.Components;
using StarBreaker.Players;
using StarBreaker.Input;
using StarBreaker.States;
using StarBreaker.Tiles;
using StarBreaker.UI;
using Xunit;

namespace StarBreaker.Tests.Integration;

/// <summary>
/// 验证 UI、输入、TileMap、实体与组件在无头帧循环中协同工作的集成测试。
/// </summary>
[Collection("StaticSystems")]
public sealed class HeadlessFrameIntegrationTests : IDisposable
{
        private static readonly Rectangle HeadlessViewport = new(0, 0, 800, 600);
        private static readonly RelativeInputDirection[] DoubleForwardBackCommand =
        [
                RelativeInputDirection.Forward,
                RelativeInputDirection.Forward,
                RelativeInputDirection.Back,
        ];
        /// <summary>
        /// 用于在无头集成测试中追踪资产加载与释放次数的受管资源对象。
        /// </summary>
        public sealed class LifecycleTrackedAsset : IDisposable
        {
                /// <summary>
                /// 资产对应的规范 Key 或标识名。
                /// </summary>
                public string Name { get; }

                /// <summary>
                /// 记录 Dispose 被调用的次数。
                /// </summary>
                public int DisposeCount { get; private set; }

                /// <summary>
                /// 创建一个可追踪释放次数的生命周期测试资产实例。
                /// </summary>
                /// <param name="name">资产标识名称。</param>
                public LifecycleTrackedAsset(string name) => Name = name;

                /// <summary>
                /// 递增释放计数。
                /// </summary>
                public void Dispose() => DisposeCount++;
        }

        /// <summary>
        /// 在每个集成测试执行前重置静态输入、实体、阵营与资产管理系统状态。
        /// </summary>
        public HeadlessFrameIntegrationTests()
        {
                InputSystem.Shutdown();
                InputSystem.Reset();
                EntitySystem.Initialize(8, clearBlueprints: true);
                FactionSystem.Reset();
                AssetManager.Reset();
        }

        /// <summary>
        /// 在每个集成测试执行后重置静态资产管理系统状态。
        /// </summary>
        public void Dispose() => AssetManager.Reset();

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
                                        entity.Position.X += 600f * dt;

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

                                if (input.IsPressed(EntityActionIntent.Attack))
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
                                        resolvedResults.AddRange(damageResults);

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
                playerInput.SetAction(EntityActionIntent.Attack, true);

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
                                        allResults.AddRange(frameResults);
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

        /// <summary>
        /// 验证 Global 与 InGame 资产随 GameStateManager 分帧加载、退出局内作用域释放、重进局内重载以及最终 Shutdown 释放的完整闭环。
        /// </summary>
        [Fact]
        public void AssetLifecycle_LoadingEnterExitReloadAndShutdownClosedLoop()
        {
                AssetManager.RegisterLoader<LifecycleTrackedAsset>(
                        context => new LifecycleTrackedAsset(context.Key)
                );

                var globalFontPayload = new LifecycleTrackedAsset(StarBreakerGame.GlobalFontAssetKey);
                Asset<LifecycleTrackedAsset> globalFontHandle = AssetManager.Register(
                        StarBreakerGame.GlobalFontAssetKey,
                        globalFontPayload,
                        AssetScopes.Global,
                        ownsLifetime: true
                );
                Assert.True(globalFontHandle.IsLoaded);
                Assert.Equal(0, globalFontPayload.DisposeCount);

                EntityHandle spawnedHeroHandle = default;
                var stateManager = new GameStateManager(
                        onExitInGame: () =>
                        {
                                EntitySystem.DespawnAll();
                                EntitySystem.UnregisterBlueprint("hero");
                                AssetManager.UnloadScope(AssetScopes.InGame);
                        }
                );

                Asset<LifecycleTrackedAsset> firstMapHandle = AssetManager.Request<LifecycleTrackedAsset>(
                        "ingame/map",
                        AssetScopes.InGame
                );
                Asset<LifecycleTrackedAsset> firstBgmHandle = AssetManager.Request<LifecycleTrackedAsset>(
                        "ingame/bgm",
                        AssetScopes.InGame
                );
                Assert.True(firstMapHandle.IsPendingLoad);
                Assert.True(firstBgmHandle.IsPendingLoad);
                Assert.Equal(2, AssetManager.PendingLoadCount);

                EntitySystem.RegisterBlueprint("hero");
                var firstTasks = new List<LoadingTask>(AssetManager.CreateLoadingTasks("Loading InGame Assets"))
                {
                        new LoadingTask(
                                "Spawning Hero",
                                () => spawnedHeroHandle = EntitySystem.Spawn("hero", new Vector2(10f, 20f)).Handle
                        ),
                };

                Assert.True(stateManager.StartLoading(firstTasks));
                Assert.Equal(GameScreenState.Loading, stateManager.CurrentState);
                Assert.Equal(0f, stateManager.LoadingProgress);

                stateManager.UpdateLoading();
                Assert.Equal(GameScreenState.Loading, stateManager.CurrentState);
                Assert.Equal(1f / 3f, stateManager.LoadingProgress, precision: 5);
                Assert.True(firstMapHandle.IsLoaded);
                Assert.True(firstBgmHandle.IsPendingLoad);

                stateManager.UpdateLoading();
                Assert.Equal(GameScreenState.Loading, stateManager.CurrentState);
                Assert.Equal(2f / 3f, stateManager.LoadingProgress, precision: 5);
                Assert.True(firstBgmHandle.IsLoaded);

                stateManager.UpdateLoading();
                Assert.Equal(GameScreenState.InGame, stateManager.CurrentState);
                Assert.Equal(1f, stateManager.LoadingProgress);
                Assert.True(EntitySystem.IsAlive(spawnedHeroHandle));
                Assert.Equal(1, EntitySystem.ActiveCount);
                Assert.Equal(0, AssetManager.PendingLoadCount);

                LifecycleTrackedAsset firstMapPayload = firstMapHandle.Value;
                LifecycleTrackedAsset firstBgmPayload = firstBgmHandle.Value;

                Assert.True(stateManager.ReturnToStartupMenu());
                Assert.Equal(GameScreenState.StartupMenu, stateManager.CurrentState);
                Assert.False(EntitySystem.IsAlive(spawnedHeroHandle));
                Assert.Equal(0, EntitySystem.ActiveCount);

                Assert.True(firstMapHandle.IsUnloaded);
                Assert.True(firstBgmHandle.IsUnloaded);
                Assert.Equal(1, firstMapPayload.DisposeCount);
                Assert.Equal(1, firstBgmPayload.DisposeCount);
                Assert.Throws<InvalidOperationException>(() => firstMapHandle.Value);
                Assert.Throws<InvalidOperationException>(() => firstBgmHandle.Value);

                Assert.True(globalFontHandle.IsLoaded);
                Assert.Equal(0, globalFontPayload.DisposeCount);
                Assert.Same(globalFontHandle, AssetManager.Get<LifecycleTrackedAsset>(StarBreakerGame.GlobalFontAssetKey));

                Asset<LifecycleTrackedAsset> secondMapHandle = AssetManager.Request<LifecycleTrackedAsset>(
                        "ingame/map",
                        AssetScopes.InGame
                );
                Asset<LifecycleTrackedAsset> secondBgmHandle = AssetManager.Request<LifecycleTrackedAsset>(
                        "ingame/bgm",
                        AssetScopes.InGame
                );
                Assert.NotSame(firstMapHandle, secondMapHandle);
                Assert.NotSame(firstBgmHandle, secondBgmHandle);
                Assert.True(firstMapHandle.IsUnloaded);
                Assert.True(firstBgmHandle.IsUnloaded);
                Assert.True(secondMapHandle.IsPendingLoad);
                Assert.True(secondBgmHandle.IsPendingLoad);

                EntitySystem.RegisterBlueprint("hero");
                var secondTasks = new List<LoadingTask>(AssetManager.CreateLoadingTasks("Loading InGame Assets"))
                {
                        new LoadingTask(
                                "Spawning Hero",
                                () => spawnedHeroHandle = EntitySystem.Spawn("hero", new Vector2(30f, 40f)).Handle
                        ),
                };

                Assert.True(stateManager.StartLoading(secondTasks));
                while (stateManager.CurrentState == GameScreenState.Loading)
                {
                        stateManager.UpdateLoading();
                }

                Assert.Equal(GameScreenState.InGame, stateManager.CurrentState);
                Assert.True(EntitySystem.IsAlive(spawnedHeroHandle));
                Assert.True(secondMapHandle.IsLoaded);
                Assert.True(secondBgmHandle.IsLoaded);
                Assert.True(firstMapHandle.IsUnloaded);
                Assert.True(firstBgmHandle.IsUnloaded);
                Assert.Equal(1, firstMapPayload.DisposeCount);
                Assert.Equal(1, firstBgmPayload.DisposeCount);

                LifecycleTrackedAsset secondMapPayload = secondMapHandle.Value;
                LifecycleTrackedAsset secondBgmPayload = secondBgmHandle.Value;
                Assert.Equal(0, secondMapPayload.DisposeCount);
                Assert.Equal(0, secondBgmPayload.DisposeCount);

                AssetManager.Shutdown();
                Assert.True(globalFontHandle.IsUnloaded);
                Assert.True(secondMapHandle.IsUnloaded);
                Assert.True(secondBgmHandle.IsUnloaded);
                Assert.Equal(1, globalFontPayload.DisposeCount);
                Assert.Equal(1, secondMapPayload.DisposeCount);
                Assert.Equal(1, secondBgmPayload.DisposeCount);
                Assert.Equal(0, AssetManager.TrackedCount);
                Assert.Equal(0, AssetManager.LoadedCount);
                Assert.Equal(0, AssetManager.PendingLoadCount);
                Assert.Throws<InvalidOperationException>(() => globalFontHandle.Value);

                AssetManager.Shutdown();
                Assert.Equal(1, globalFontPayload.DisposeCount);
                Assert.Equal(1, secondMapPayload.DisposeCount);
                Assert.Equal(1, secondBgmPayload.DisposeCount);
        }

        /// <summary>
        /// 验证 WASD 360° 与 720° 旋转配合左键攻击通过完整无头链路驱动 2 圈优先匹配与显式消费防重入。
        /// </summary>
        [Fact]
        public void FullChain_WasdSpin360And720WithAttack_EnforcesPriorityAndConsume()
        {
                var settings = new GameSettings();
                EntityInputComponent input = SpawnBridgePlayer(settings);
                long tickId = 0;
                const float dt = 1f / 60f;

                StepTick(ref tickId, dt, CreateMouse());

                FeedWasdTurn(ref tickId, dt, framesPerStep: 2);
                StepTick(ref tickId, dt, CreateMouse(left: ButtonState.Pressed), Keys.W);
                StepRepeated(ref tickId, 2, dt, CreateMouse());

                Assert.False(input.MatchesSpin(2, 0.6f, EntityActionIntent.Attack).Matched);
                Assert.Equal(0L, input.ConsumedSequenceId);

                InputMatchResult oneTurn = input.MatchesSpin(1, 0.6f, EntityActionIntent.Attack);
                Assert.True(oneTurn.Matched);
                Assert.Equal((uint)EntityActionIntent.Attack, oneTurn.TriggerActionMask);

                input.Consume(oneTurn);
                Assert.Equal(oneTurn.ConsumedSequenceId, input.ConsumedSequenceId);
                Assert.False(input.MatchesSpin(1, 0.6f, EntityActionIntent.Attack).Matched);
                Assert.False(input.HasBufferedPress(EntityActionIntent.Attack));

                FeedWasdTurn(ref tickId, dt, framesPerStep: 2);
                FeedWasdTurn(ref tickId, dt, framesPerStep: 2);
                StepTick(ref tickId, dt, CreateMouse(left: ButtonState.Pressed), Keys.W);
                StepRepeated(ref tickId, 2, dt, CreateMouse());

                InputMatchResult twoTurn = input.MatchesSpin(2, 0.8f, EntityActionIntent.Attack);
                Assert.True(twoTurn.Matched);
                Assert.Equal((uint)EntityActionIntent.Attack, twoTurn.TriggerActionMask);
                Assert.True(input.MatchesSpin(1, 0.8f, EntityActionIntent.Attack).Matched);
                Assert.Equal(oneTurn.ConsumedSequenceId, input.ConsumedSequenceId);

                input.Consume(twoTurn);
                Assert.False(input.MatchesSpin(2, 0.8f, EntityActionIntent.Attack).Matched);
                Assert.False(input.MatchesSpin(1, 0.8f, EntityActionIntent.Attack).Matched);
                Assert.False(input.HasBufferedPress(EntityActionIntent.Attack));
        }

        /// <summary>
        /// 验证面朝右与转向左两种朝向下双击前进→后退+攻击的完整链路匹配与消费。
        /// </summary>
        [Theory]
        [InlineData(30)]
        [InlineData(60)]
        public void FullChain_DoubleTapForwardThenBackWithAttack_DrivesPlayerAndPreservesCommands(int fps)
        {
                var settings = new GameSettings();
                var lockFacing = false;
                EntityInputComponent input = SpawnBridgePlayer(settings, () => lockFacing);
                long tickId = 0;
                float dt = 1f / fps;

                StepTick(ref tickId, dt, CreateMouse());
                Assert.Equal(1, input.FacingX);

                StepRepeated(ref tickId, 2, dt, CreateMouse(), Keys.D);
                StepRepeated(ref tickId, 2, dt, CreateMouse());
                StepRepeated(ref tickId, 2, dt, CreateMouse(), Keys.D);

                lockFacing = true;
                StepTick(ref tickId, dt, CreateMouse(left: ButtonState.Pressed), Keys.A);
                lockFacing = false;
                StepTick(ref tickId, dt, CreateMouse());

                InputMatchResult rightMatch = input.MatchesSequence(DoubleForwardBackCommand, 0.5f, EntityActionIntent.Attack);
                Assert.True(rightMatch.Matched);
                Assert.Equal((uint)EntityActionIntent.Attack, rightMatch.TriggerActionMask);

                input.Consume(rightMatch);
                Assert.False(input.MatchesSequence(DoubleForwardBackCommand, 0.5f, EntityActionIntent.Attack).Matched);

                StepRepeated(ref tickId, 2, dt, CreateMouse(), Keys.A);
                Assert.Equal(-1, input.FacingX);
                StepRepeated(ref tickId, 2, dt, CreateMouse());
                StepRepeated(ref tickId, 2, dt, CreateMouse(), Keys.A);

                lockFacing = true;
                StepTick(ref tickId, dt, CreateMouse(left: ButtonState.Pressed), Keys.D);
                lockFacing = false;
                StepTick(ref tickId, dt, CreateMouse());

                InputMatchResult leftMatch = input.MatchesSequence(DoubleForwardBackCommand, 0.5f, EntityActionIntent.Attack);
                Assert.True(leftMatch.Matched);
                Assert.Equal((uint)EntityActionIntent.Attack, leftMatch.TriggerActionMask);

                input.Consume(leftMatch);
                Assert.False(input.MatchesSequence(DoubleForwardBackCommand, 0.5f, EntityActionIntent.Attack).Matched);
                Assert.False(input.HasBufferedPress(EntityActionIntent.Attack));

                EntitySystem.DespawnAll();
                VerifyPlayerMovement(fps, ref tickId);
                VerifyProjection();
                VerifyFacingColors();
        }

        private static void VerifyPlayerMovement(int fps, ref long tickId)
        {
                float dt = 1f / fps;
                var map = new TileMap(40, 24, StarBreakerGame.DemoTileSize, StarBreakerGame.DemoElevationStep);
                StarBreakerGame.PopulateDemoTileMap(map);
                StarBreakerGame.RegisterPlayer(map, new GameSettings());
                Vector2 spawn = new Vector2(8.5f, 14.5f) * map.TileSize;
                VerifyInitialRetreat(spawn, dt, ref tickId);
                Entity player = EntitySystem.Spawn(StarBreakerGame.PlayerTypeId, spawn);
                var motion = player.GetComponent<PlayerLocomotion>();
                var physics = player.GetComponent<PlayerPhysics>();
                StepTick(ref tickId, dt, CreateMouse());
                var pose = player.GetComponent<PlayerPose>();
                Assert.Equal(MathHelper.PiOver2, motion.FacingAngle);
                Assert.Equal(16, pose.Bones.Length);
                var standingColors = new HashSet<Color>();
                foreach (PlayerBone bone in pose.Bones)
                {
                        Assert.Equal(MathHelper.PiOver2, bone.FacingRadians);
                        Assert.True(standingColors.Add(PlayerRenderer.FacingColor(bone.Part, bone.FacingRadians)));
                        Assert.True(PlayerRenderer.Project(Vector2.Zero, bone.Start, bone.End).Length > 0f);
                }
                StepTick(ref tickId, dt, CreateMouse(), Keys.Space);
                Assert.False(physics.IsGrounded);
                Assert.Equal(MathHelper.PiOver2, pose.Bones[(int)PlayerPart.UpperBody].FacingRadians);
                StepRepeated(ref tickId, fps * 6 / 10 - 1, dt, CreateMouse());
                Assert.True(physics.IsGrounded);
                Assert.Equal(spawn, player.Position);
                Assert.Equal(MathHelper.PiOver2, motion.FacingAngle);
                Assert.Equal(motion.FacingAngle, pose.Bones[(int)PlayerPart.UpperBody].FacingRadians);
                StepRepeated(ref tickId, fps / 10, dt, CreateMouse(), Keys.D);
                Assert.Equal(PlayerLocomotion.WalkSpeed, motion.Velocity.X);
                Assert.Equal(motion.FacingAngle, pose.Bones[(int)PlayerPart.UpperBody].FacingRadians);
                Assert.NotEqual(
                        PlayerRenderer.FacingColor(PlayerPart.LeftHand, pose.Bones[(int)PlayerPart.LeftHand].FacingRadians),
                        PlayerRenderer.FacingColor(PlayerPart.LeftHand, motion.FacingAngle)
                );
                StepRepeated(ref tickId, fps / 30, dt, CreateMouse());
                StepRepeated(ref tickId, fps / 10, dt, CreateMouse(), Keys.D);
                Assert.True(motion.IsSprinting);
                StepTick(ref tickId, dt, CreateMouse(left: ButtonState.Pressed), Keys.A);
                Assert.True(motion.IsBackpedaling);
                var input = player.GetComponent<EntityInputComponent>();
                Assert.True(input.MatchesSequence(DoubleForwardBackCommand, 0.5f, EntityActionIntent.Attack).Matched);
                StepRepeated(ref tickId, fps / 2, dt, CreateMouse());
                StepRepeated(ref tickId, fps, dt, CreateMouse(), Keys.D);
                Assert.Equal(188f, player.Position.X);
                Assert.Equal(0f, physics.FootZ);
                Assert.Equal(0f, pose.Bones[(int)PlayerPart.LeftFoot].Start.Z, 4);
                Assert.Equal(0f, pose.Bones[(int)PlayerPart.RightFoot].Start.Z, 4);
                StepRepeated(ref tickId, fps * 3 / 10, dt, CreateMouse(), Keys.D, Keys.Space);
                Assert.False(physics.IsGrounded);
                Assert.Equal(1.5f, physics.FootZ);
                Assert.True(pose.Bones[(int)PlayerPart.LeftFoot].Start.Z > 0f);
                Assert.True(pose.Bones[(int)PlayerPart.RightFoot].Start.Z > 0f);
                StepRepeated(ref tickId, fps * 3 / 10, dt, CreateMouse(), Keys.D, Keys.Space);
                Assert.True(physics.IsGrounded);
                Assert.Equal(1f, physics.FootZ);
                Assert.Equal(1, map.GetElevation((int)player.Position.X / map.TileSize, 14));
                Vector2 foot = PlayerRenderer.ProjectFoot(player.Position, physics.FootZ, map.ElevationStep, new Vector2(5f, 7f));
                Assert.Equal(new Vector2(player.Position.X - 5f, 213f), foot);
                float support = MathF.Min(pose.Bones[(int)PlayerPart.LeftFoot].Start.Z, pose.Bones[(int)PlayerPart.RightFoot].Start.Z);
                Assert.Equal(0f, support, 4);
                StepRepeated(ref tickId, fps / 2, dt, CreateMouse(), Keys.A);
                Assert.Equal(MathF.PI, pose.Bones[(int)PlayerPart.UpperBody].FacingRadians);
                StepRepeated(ref tickId, fps / 2, dt, CreateMouse());
                Assert.Equal(MathF.PI, motion.FacingAngle);
                Assert.Equal(motion.FacingAngle, pose.Bones[(int)PlayerPart.UpperBody].FacingRadians);
                StepTick(ref tickId, dt, CreateMouse(), Keys.D);
                Assert.True(motion.IsBackpedaling);
                Assert.Equal(MathF.PI, motion.FacingAngle);
                Assert.Equal(motion.FacingAngle, pose.Bones[(int)PlayerPart.UpperBody].FacingRadians);
        }

        private static void VerifyInitialRetreat(Vector2 spawn, float dt, ref long tickId)
        {
                Entity player = EntitySystem.Spawn(StarBreakerGame.PlayerTypeId, spawn);
                var motion = player.GetComponent<PlayerLocomotion>();
                var pose = player.GetComponent<PlayerPose>();
                Assert.Equal(MathHelper.PiOver2, motion.FacingAngle);
                Assert.Equal(motion.FacingAngle, pose.Bones[(int)PlayerPart.UpperBody].FacingRadians);
                StepTick(ref tickId, dt, CreateMouse(), Keys.W);
                Assert.True(player.Position.Y < spawn.Y);
                Assert.True(motion.IsBackpedaling);
                Assert.Equal(MathHelper.PiOver2, motion.FacingAngle);
                Assert.Equal(motion.FacingAngle, pose.Bones[(int)PlayerPart.UpperBody].FacingRadians);
                EntitySystem.Despawn(player);
        }

        private static void VerifyProjection()
        {
                var foot = new Vector2(80f, 40f);
                var end = new Vector3(3f, 4f, 4f);
                var projection = PlayerRenderer.Project(foot, Vector3.Zero, end);
                Assert.Equal(new Vector2(81.5f, 40f), projection.Center);
                Assert.Equal(3f, projection.Length);
                Assert.Equal(0f, projection.Rotation);
                Assert.Equal(MathF.Sqrt(41f), end.Length());
                Assert.Equal(-MathHelper.PiOver2, PlayerRenderer.Project(foot, Vector3.Zero, Vector3.UnitZ).Rotation);
        }

        private static void VerifyFacingColors()
        {
                ReadOnlySpan<float> degrees = [0f, 30f, 45f, 90f, 135f, 150f, 180f];
                var colors = new HashSet<Color>();
                foreach (PlayerPart part in Enum.GetValues<PlayerPart>())
                {
                        var hues = new List<Vector3>();
                        int previousValue = 256;
                        for (int i = 0; i < degrees.Length; ++i)
                        {
                                float angle = MathHelper.ToRadians(degrees[i]);
                                Color color = PlayerRenderer.FacingColor(part, angle);
                                Assert.True(colors.Add(color));
                                Assert.Equal(color, PlayerRenderer.FacingColor(part, -angle));
                                int value = Math.Max(color.R, Math.Max(color.G, color.B));
                                Assert.True(value < previousValue);
                                Vector3 hue = color.ToVector3() * (255f / value);
                                foreach (Vector3 previousHue in hues)
                                {
                                        Assert.True(Vector3.Distance(previousHue, hue) > 0.5f);
                                }
                                hues.Add(hue);
                                previousValue = value;
                                if (i == 0)
                                        continue;

                                float middle = MathHelper.ToRadians((degrees[i - 1] + degrees[i]) * 0.5f);
                                Color previous = PlayerRenderer.FacingColor(part, MathHelper.ToRadians(degrees[i - 1]));
                                Assert.Equal(previous, PlayerRenderer.FacingColor(part, middle - 0.001f));
                                Assert.Equal(color, PlayerRenderer.FacingColor(part, middle + 0.001f));
                        }
                }
        }

        /// <summary>
        /// 验证修饰键组合（Attack2 + Attack）与后退方向蓄力（>= 0.35s + Attack）及松手后预输入缓冲消费。
        /// </summary>
        [Fact]
        public void FullChain_ModifierChordAndBackChargeWithAttack_SupportsBufferedConsume()
        {
                var settings = new GameSettings();
                var lockFacing = false;
                EntityInputComponent input = SpawnBridgePlayer(settings, () => lockFacing);
                long tickId = 0;
                const float dt = 1f / 60f;

                StepTick(ref tickId, dt, CreateMouse());

                StepTick(ref tickId, dt, CreateMouse(left: ButtonState.Pressed, right: ButtonState.Pressed));
                StepRepeated(ref tickId, 2, dt, CreateMouse());

                InputMatchResult chordMatch = input.MatchesHoldAndTrigger(
                        EntityActionIntent.Attack2,
                        0f,
                        EntityActionIntent.Attack
                );
                Assert.True(chordMatch.Matched);
                Assert.Equal((uint)EntityActionIntent.Attack, chordMatch.TriggerActionMask);
                input.Consume(chordMatch);
                Assert.False(input.MatchesHoldAndTrigger(EntityActionIntent.Attack2, 0f, EntityActionIntent.Attack).Matched);

                StepTick(ref tickId, dt, CreateMouse(), Keys.D);
                Assert.Equal(1, input.FacingX);
                StepTick(ref tickId, dt, CreateMouse());

                lockFacing = true;
                StepRepeated(ref tickId, 22, dt, CreateMouse(), Keys.A);
                StepTick(ref tickId, dt, CreateMouse(left: ButtonState.Pressed), Keys.A);
                lockFacing = false;
                StepRepeated(ref tickId, 2, dt, CreateMouse());

                InputHoldTarget backTarget = InputHoldTarget.FromRelativeDirection(RelativeInputDirection.Back);
                Assert.True(input.GetLastHoldDuration(backTarget) >= 0.35f);

                InputMatchResult chargeMatch = input.MatchesHoldAndTrigger(backTarget, 0.35f, EntityActionIntent.Attack);
                Assert.True(chargeMatch.Matched);
                Assert.Equal((uint)EntityActionIntent.Attack, chargeMatch.TriggerActionMask);

                input.Consume(chargeMatch);
                Assert.False(input.MatchesHoldAndTrigger(backTarget, 0.35f, EntityActionIntent.Attack).Matched);
                Assert.False(input.HasBufferedPress(EntityActionIntent.Attack));
        }

        /// <summary>
        /// 验证自定义绑定 SpecialAttack 键位后通过完整链路产生预输入缓冲并支持显式消费。
        /// </summary>
        [Fact]
        public void FullChain_CustomBoundSpecialAttack_SupportsBufferedPressAndConsume()
        {
                var settings = new GameSettings();
                EntityInputComponent input = SpawnBridgePlayer(settings);
                long tickId = 0;
                const float dt = 1f / 60f;

                StepTick(ref tickId, dt, CreateMouse());
                StepTick(ref tickId, dt, CreateMouse(), Keys.Q);
                Assert.False(input.IsPressed(EntityActionIntent.SpecialAttack));
                Assert.False(input.HasBufferedPress(EntityActionIntent.SpecialAttack));

                settings.BindKey(BindableAction.SpecialAttack, Keys.Q);
                StepTick(ref tickId, dt, CreateMouse());
                StepTick(ref tickId, dt, CreateMouse(), Keys.Q);
                Assert.True(input.IsPressed(EntityActionIntent.SpecialAttack));
                Assert.True(input.IsHeld(EntityActionIntent.SpecialAttack));

                StepRepeated(ref tickId, 2, dt, CreateMouse());
                Assert.False(input.IsHeld(EntityActionIntent.SpecialAttack));
                Assert.True(input.TryFindBufferedPress(
                        EntityActionIntent.SpecialAttack,
                        EntityInputComponent.DefaultBufferSeconds,
                        out InputMatchResult specialMatch
                ));
                Assert.True(specialMatch.Matched);
                Assert.Equal((uint)EntityActionIntent.SpecialAttack, specialMatch.TriggerActionMask);

                input.Consume(specialMatch);
                Assert.False(input.HasBufferedPress(EntityActionIntent.SpecialAttack));
                Assert.False(input.TryFindBufferedPress(
                        EntityActionIntent.SpecialAttack,
                        EntityInputComponent.DefaultBufferSeconds,
                        out _
                ));
        }

        /// <summary>
        /// 验证同 Tick 多步追帧调用两次 UpdateForTick + SampleInto 时仅记录单次按下边沿且不丢失也不重复。
        /// </summary>
        [Fact]
        public void FullChain_SameTickMultiSubStep_RecordsSingleAttackPressWithoutLossOrDuplication()
        {
                var settings = new GameSettings();
                EntityInputComponent input = SpawnBridgePlayer(settings);
                const float dt = 1f / 60f;

                InputSystem.UpdateForTick(1, true, HeadlessViewport, new KeyboardState(), CreateMouse());
                EntitySystem.Update(dt);

                InputSystem.UpdateForTick(
                        2,
                        true,
                        HeadlessViewport,
                        new KeyboardState(),
                        CreateMouse(left: ButtonState.Pressed)
                );
                EntitySystem.Update(dt);

                Assert.Equal(1, InputSystem.TickUpdateCount);
                Assert.True(input.IsHeld(EntityActionIntent.Attack));
                Assert.True(input.IsPressed(EntityActionIntent.Attack));
                int historyCountAfterFirstSubStep = input.HistoryCount;

                InputSystem.UpdateForTick(2, true, HeadlessViewport, new KeyboardState(), CreateMouse());
                EntitySystem.Update(dt);

                Assert.Equal(2, InputSystem.TickUpdateCount);
                Assert.True(input.IsHeld(EntityActionIntent.Attack));
                Assert.False(input.IsPressed(EntityActionIntent.Attack));
                Assert.Equal(historyCountAfterFirstSubStep, input.HistoryCount);

                int attackPressRecords = 0;
                for (int i = 0; i < input.HistoryCount; ++i)
                {
                        InputFrameRecord record = input.GetHistoryRecord(i);
                        if ((record.PressedActions & (uint)EntityActionIntent.Attack) != 0u)
                                attackPressRecords++;
                }

                Assert.Equal(1, attackPressRecords);
                Assert.True(input.TryFindBufferedPress(
                        EntityActionIntent.Attack,
                        EntityInputComponent.DefaultBufferSeconds,
                        out InputMatchResult attackMatch
                ));

                input.Consume(attackMatch);
                Assert.False(input.HasBufferedPress(EntityActionIntent.Attack));

                InputSystem.UpdateForTick(3, true, HeadlessViewport, new KeyboardState(), CreateMouse());
                EntitySystem.Update(dt);
                Assert.False(input.IsHeld(EntityActionIntent.Attack));
                Assert.True(input.IsReleased(EntityActionIntent.Attack));
                Assert.False(input.HasBufferedPress(EntityActionIntent.Attack));
        }

        /// <summary>
        /// 验证 UI 捕获键盘或鼠标时对应设备玩法输入不会触发实体动作或污染预输入缓冲。
        /// </summary>
        [Fact]
        public void FullChain_UiCapture_SuppressesCapturedInputsAndPreventsBufferedPollution()
        {
                var settings = new GameSettings();
                settings.BindKey(BindableAction.SpecialAttack, Keys.Q);
                EntityInputComponent input = SpawnBridgePlayer(settings);
                const float dt = 1f / 60f;

                InputSystem.UpdateForTick(1, true, HeadlessViewport, new KeyboardState(), CreateMouse());
                EntitySystem.Update(dt);

                InputSystem.UpdateForTick(
                        2,
                        true,
                        HeadlessViewport,
                        new KeyboardState(Keys.D, Keys.Space, Keys.Q),
                        CreateMouse(left: ButtonState.Pressed)
                );
                InputSystem.UiCapturedKeyboard = true;
                EntitySystem.Update(dt);

                Assert.Equal(Vector2.Zero, input.MoveIntent);
                Assert.Equal(1, input.FacingX);
                Assert.False(input.IsHeld(EntityActionIntent.Jump));
                Assert.False(input.IsHeld(EntityActionIntent.SpecialAttack));
                Assert.False(input.HasBufferedPress(EntityActionIntent.Jump));
                Assert.False(input.HasBufferedPress(EntityActionIntent.SpecialAttack));
                Assert.True(input.IsPressed(EntityActionIntent.Attack));

                Assert.True(input.TryFindBufferedPress(
                        EntityActionIntent.Attack,
                        EntityInputComponent.DefaultBufferSeconds,
                        out InputMatchResult uncapturedAttack
                ));
                input.Consume(uncapturedAttack);

                InputSystem.UpdateForTick(3, true, HeadlessViewport, new KeyboardState(), CreateMouse());
                EntitySystem.Update(dt);

                InputSystem.UpdateForTick(
                        4,
                        true,
                        HeadlessViewport,
                        new KeyboardState(Keys.A),
                        CreateMouse(left: ButtonState.Pressed, right: ButtonState.Pressed)
                );
                InputSystem.UiCapturedMouse = true;
                EntitySystem.Update(dt);

                Assert.Equal(new Vector2(-1f, 0f), input.MoveIntent);
                Assert.Equal(-1, input.FacingX);
                Assert.False(input.IsHeld(EntityActionIntent.Attack));
                Assert.False(input.IsPressed(EntityActionIntent.Attack));
                Assert.False(input.IsHeld(EntityActionIntent.Attack2));
                Assert.False(input.HasBufferedPress(EntityActionIntent.Attack));
                Assert.False(input.HasBufferedPress(EntityActionIntent.Attack2));

                InputSystem.UpdateForTick(5, true, HeadlessViewport, new KeyboardState(), CreateMouse());
                EntitySystem.Update(dt);
                Assert.False(input.HasBufferedPress(EntityActionIntent.Attack));
                Assert.False(input.HasBufferedPress(EntityActionIntent.Attack2));

                var ui = new UiView(
                        UiControls.InputField(
                                null!,
                                new Rectangle(20, 20, 180, 32)
                        )
                );

                InputSystem.UpdateForTick(
                        6,
                        true,
                        HeadlessViewport,
                        new KeyboardState(),
                        CreateMouse(left: ButtonState.Pressed, x: 40, y: 30)
                );
                ui.Update();
                EntitySystem.Update(dt);

                Assert.True(InputSystem.UiCapturedMouse);
                Assert.True(InputSystem.UiCapturedKeyboard);
                Assert.False(input.IsHeld(EntityActionIntent.Attack));
                Assert.False(input.HasBufferedPress(EntityActionIntent.Attack));

                InputSystem.UpdateForTick(
                        7,
                        true,
                        HeadlessViewport,
                        new KeyboardState(Keys.D, Keys.Q),
                        CreateMouse(x: 40, y: 30)
                );
                ui.Update();
                EntitySystem.Update(dt);

                Assert.True(InputSystem.UiCapturedKeyboard);
                Assert.Equal(Vector2.Zero, input.MoveIntent);
                Assert.False(input.IsHeld(EntityActionIntent.SpecialAttack));
                Assert.False(input.HasBufferedPress(EntityActionIntent.SpecialAttack));
        }

        private static EntityInputComponent SpawnBridgePlayer(
                GameSettings settings,
                Func<bool>? shouldLockFacing = null
        )
        {
                EntitySystem.RegisterBlueprint(
                        "player",
                        onSpawn: entity => entity.AddComponent(new EntityInputComponent()),
                        onUpdate: (entity, stepDt) =>
                        {
                                EntityInputComponent input = entity.GetComponent<EntityInputComponent>();
                                if (shouldLockFacing?.Invoke() == true)
                                {
                                        PlayerInputBridge.SampleInto(settings, input, stepDt, lockFacing: true);
                                        return;
                                }

                                PlayerInputBridge.SampleInto(settings, input, stepDt);
                        }
                );
                return EntitySystem.Spawn("player").GetComponent<EntityInputComponent>();
        }

        private static void FeedWasdTurn(ref long tickId, float dt, int framesPerStep)
        {
                StepRepeated(ref tickId, framesPerStep, dt, CreateMouse(), Keys.W);
                StepRepeated(ref tickId, framesPerStep, dt, CreateMouse(), Keys.A);
                StepRepeated(ref tickId, framesPerStep, dt, CreateMouse(), Keys.S);
                StepRepeated(ref tickId, framesPerStep, dt, CreateMouse(), Keys.D);
        }

        private static void StepRepeated(
                ref long tickId,
                int count,
                float dt,
                MouseState mouse,
                params Keys[] keys
        )
        {
                for (int i = 0; i < count; ++i)
                {
                        StepTick(ref tickId, dt, mouse, keys);
                }
        }

        private static void StepTick(
                ref long tickId,
                float dt,
                MouseState mouse,
                params Keys[] keys
        )
        {
                InputSystem.UpdateForTick(++tickId, true, HeadlessViewport, new KeyboardState(keys), mouse);
                EntitySystem.Update(dt);
        }

        private static MouseState CreateMouse(
                ButtonState left = ButtonState.Released,
                ButtonState right = ButtonState.Released,
                int x = 120,
                int y = 120
        )
        {
                return new MouseState(
                        x,
                        y,
                        0,
                        left,
                        ButtonState.Released,
                        right,
                        ButtonState.Released,
                        ButtonState.Released
                );
        }
}
