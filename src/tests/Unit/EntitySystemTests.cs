#nullable enable

using System;
using Microsoft.Xna.Framework;
using StarBreaker.Entities;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// Unit tests for entity pooling, lifecycle hooks, deferred despawn, and component storage.
/// </summary>
[Collection("StaticSystems")]
public sealed class EntitySystemTests
{
        /// <summary>
        /// Sample component used to verify component attachment and reset behavior.
        /// </summary>
        public sealed class TestTagComponent
        {
                /// <summary>
                /// Tag value stored on the component.
                /// </summary>
                public int Value;
        }

        /// <summary>
        /// Resets the entity system to default capacity with cleared blueprints before each test.
        /// </summary>
        public EntitySystemTests()
        {
                EntitySystem.Initialize(EntitySystem.DefaultCapacity, clearBlueprints: true);
        }

        /// <summary>
        /// Verifies initialization pre-allocates the pool and reuses entity instances with incremented generations.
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
        /// Verifies updates invoke callbacks only on active entities with the provided delta time.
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
        /// Verifies despawning during an update defers recycling until iteration ends and invalidates stale handles.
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
        /// Verifies adding, retrieving, replacing, removing, and resetting entity components on despawn.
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

                var replacement = new TestTagComponent { Value = 42 };
                entity.SetComponent(replacement);
                Assert.True(entity.TryGetComponent(out TestTagComponent? current));
                Assert.Equal(42, current.Value);

                Assert.True(entity.RemoveComponent<TestTagComponent>());
                Assert.False(entity.HasComponent<TestTagComponent>());

                entity.AddComponent(new TestTagComponent { Value = 7 });
                EntitySystem.Despawn(entity);
                Assert.False(entity.HasComponent<TestTagComponent>());
        }

        /// <summary>
        /// Verifies failed spawn callbacks roll back the allocated pool slot cleanly.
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
        /// Verifies TrySpawn returns false for missing blueprints or exhausted pools and DespawnAll restores free slots.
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
}
