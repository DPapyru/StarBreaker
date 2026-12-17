#nullable enable

using System;
using Microsoft.Xna.Framework;
using StarBreaker.Entities;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证 EntitySystem 对象池、生命周期回调、延迟销毁与组件存储的单元测试。
/// </summary>
[Collection("StaticSystems")]
public sealed class EntitySystemTests
{
        /// <summary>
        /// 用于验证实体组件挂载与重置行为的测试标签组件。
        /// </summary>
        public sealed class TestTagComponent
        {
                /// <summary>
                /// 存储在测试组件中的整型标签值。
                /// </summary>
                public int Value;
        }

        /// <summary>
        /// 在每个测试前将 EntitySystem 重置为默认容量并清空蓝图。
        /// </summary>
        public EntitySystemTests() => EntitySystem.Initialize(EntitySystem.DefaultCapacity, clearBlueprints: true);

        /// <summary>
        /// 验证初始化会预分配固定实体池，并在回收后复用原实体实例且递增代数。
        /// </summary>
        [Fact]
        public void Initialize_PreAllocatesFixedPoolAndReusesSameInstances()
        {
                Assert.Equal(500, EntitySystem.Capacity);
                Assert.Equal(500, EntitySystem.FreeCount);
                Assert.Equal(0, EntitySystem.ActiveCount);

                EntitySystem.Initialize(8, clearBlueprints: true);
                EntitySystem.RegisterBlueprint("worker");

                Entity first = EntitySystem.Spawn("worker", new Vector2(1, 2));
                Assert.Equal(7, EntitySystem.FreeCount);
                Assert.Equal(1, EntitySystem.ActiveCount);

                Assert.True(EntitySystem.Despawn(first));
                Assert.Equal(8, EntitySystem.FreeCount);
                Assert.Equal(0, EntitySystem.ActiveCount);

                Entity second = EntitySystem.Spawn("worker", new Vector2(3, 4));
                Assert.Same(first, second);
                Assert.Equal(1, second.Generation);
                Assert.Equal(new Vector2(3, 4), second.Position);
        }

        /// <summary>
        /// 验证更新仅对激活中的实体传入帧间隔时间并触发更新回调。
        /// </summary>
        [Fact]
        public void Update_InvokesOnlyActiveEntitiesWithDeltaTime()
        {
                EntitySystem.Initialize(16, clearBlueprints: true);
                EntitySystem.RegisterBlueprint(
                        "mover",
                        onUpdate: (entity, dt) => entity.Position.X += 100f * dt
                );

                Entity active = EntitySystem.Spawn("mover", new Vector2(10, 0));
                Entity inactive = EntitySystem.Spawn("mover", new Vector2(10, 0));
                EntitySystem.Despawn(inactive);

                EntitySystem.Update(0.05f);

                Assert.Equal(15f, active.Position.X);
                Assert.Equal(0f, inactive.Position.X);
        }

        /// <summary>
        /// 验证更新迭代期间销毁实体会延迟回收至迭代结束，并使旧句柄失效以防止 ABA 复用问题。
        /// </summary>
        [Fact]
        public void Despawn_DuringUpdate_DefersRecycleAndBlocksAbaHandleReuse()
        {
                EntitySystem.Initialize(4, clearBlueprints: true);
                int targetCalls = 0;

                EntitySystem.RegisterBlueprint(
                        "killer",
                        onUpdate: (entity, _) =>
                        {
                                if (entity.TryGetComponent(out TestTagComponent? tag))
                                {
                                        var targetHandle = new EntityHandle(tag.Value, entity.InstanceId + 1);
                                        EntitySystem.Despawn(targetHandle);
                                }
                        }
                );
                EntitySystem.RegisterBlueprint(
                        "victim",
                        onUpdate: (_, _) => targetCalls++
                );

                Entity killer = EntitySystem.Spawn("killer");
                Entity victim = EntitySystem.Spawn("victim", new Vector2(5, 6));
                EntityHandle victimHandle = victim.Handle;
                killer.AddComponent(new TestTagComponent { Value = victim.SlotIndex });

                EntitySystem.Update(0.1f);

                Assert.Equal(0, targetCalls);
                Assert.False(EntitySystem.IsAlive(victimHandle));
                Assert.Equal(1, EntitySystem.ActiveCount);
                Assert.Equal(3, EntitySystem.FreeCount);
                Assert.False(victim.HasComponent<TestTagComponent>());

                Entity replacement = EntitySystem.Spawn("victim");
                Assert.Same(victim, replacement);
                Assert.False(EntitySystem.TryGetEntity(victimHandle, out _));
                Assert.True(EntitySystem.TryGetEntity(replacement.Handle, out Entity? resolved));
                Assert.Same(replacement, resolved);
        }

        /// <summary>
        /// 验证实体组件的添加、安全读取、覆盖设置、移除以及销毁时重置行为。
        /// </summary>
        [Fact]
        public void Components_SupportAddTryGetSetRemoveAndResetOnDespawn()
        {
                EntitySystem.Initialize(4, clearBlueprints: true);
                EntitySystem.RegisterBlueprint("bag");

                Entity entity = EntitySystem.Spawn("bag");
                var initial = new TestTagComponent { Value = 10 };
                entity.AddComponent(initial);

                Assert.True(entity.HasComponent<TestTagComponent>());
                Assert.Same(initial, entity.GetComponent<TestTagComponent>());
                Assert.Throws<InvalidOperationException>(() => entity.AddComponent(new TestTagComponent { Value = 20 }));

                entity.AddComponent(new object());
                var replacement = new TestTagComponent { Value = 42 };
                entity.AddOrReplaceComponent(replacement);
                Assert.Same(replacement, entity._components[0]);
                Assert.True(entity.TryGetComponent(out TestTagComponent? current));
                Assert.Equal(42, current.Value);

                Assert.True(entity.RemoveComponent<TestTagComponent>());
                Assert.False(entity.HasComponent<TestTagComponent>());

                entity.AddComponent(new TestTagComponent { Value = 7 });
                EntitySystem.Despawn(entity);
                Assert.False(entity.HasComponent<TestTagComponent>());
        }

        /// <summary>
        /// 验证生成回调抛出异常时会干净回滚已分配的实体池槽位。
        /// </summary>
        [Fact]
        public void Spawn_RollsBackSlotWhenOnSpawnThrows()
        {
                EntitySystem.Initialize(2, clearBlueprints: true);
                EntitySystem.RegisterBlueprint(
                        "broken",
                        onSpawn: _ => throw new InvalidOperationException("spawn failed")
                );

                Assert.Throws<InvalidOperationException>(() => EntitySystem.Spawn("broken"));
                Assert.Equal(2, EntitySystem.FreeCount);
                Assert.Equal(0, EntitySystem.ActiveCount);
        }

        /// <summary>
        /// 验证缺失蓝图或实体池耗尽时 TrySpawn 返回 false，且 DespawnAll 可恢复空闲槽位。
        /// </summary>
        [Fact]
        public void TrySpawn_ReturnsFalseWhenMissingBlueprintOrPoolExhausted()
        {
                EntitySystem.Initialize(1, clearBlueprints: true);
                Assert.False(EntitySystem.TrySpawn("missing", out _));

                EntitySystem.RegisterBlueprint("unit");
                Assert.True(EntitySystem.TrySpawn("unit", out Entity? spawned));
                Assert.NotNull(spawned);
                Assert.False(EntitySystem.TrySpawn("unit", out _));
                Assert.Throws<InvalidOperationException>(() => EntitySystem.Spawn("unit"));

                EntitySystem.DespawnAll();
                Assert.Equal(0, EntitySystem.ActiveCount);
                Assert.Equal(1, EntitySystem.FreeCount);
        }

        /// <summary>
        /// 验证实体类型 ID 分类表支持内置与动态注册、分类查询及基于 EntityTypeId 的免字符串生成。
        /// </summary>
        /// <param name="typeName">注册类型名称。</param>
        /// <param name="category">预期所属分类。</param>
        [Theory]
        [InlineData("slime", EntityCategory.Character)]
        [InlineData("fireball", EntityCategory.Projectile)]
        [InlineData("crate", EntityCategory.Prop)]
        public void EntityTypeCatalog_RegistersCategoriesAndSpawnsByNumericTypeId(string typeName, EntityCategory category)
        {
                EntityTypeCatalog.Reset();
                Assert.Equal(EntityCategory.Player, EntityTypeCatalog.GetCategory(EntityTypeId.Player));
                Assert.True(EntityTypeCatalog.TryGetName(EntityTypeId.Player, out string? playerName));
                Assert.Equal("player", playerName);

                EntityTypeId registered = EntityTypeCatalog.Register(typeName, category);
                Assert.Equal(registered, EntityTypeCatalog.Register(typeName, category));
                Assert.Equal(category, EntityTypeCatalog.GetCategory(registered));
                Assert.True(EntityTypeCatalog.TryGetId(typeName, out EntityTypeId resolved));
                Assert.Equal(registered, resolved);

                EntitySystem.Initialize(4, clearBlueprints: true);
                EntitySystem.AddOrReplaceBlueprint(registered);
                Entity spawned = EntitySystem.Spawn(registered, new Vector2(4f, 8f));
                Assert.Equal(registered, spawned.TypeId);
                Assert.Equal(new Vector2(4f, 8f), spawned.Position);
        }
}
