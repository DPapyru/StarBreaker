#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace StarBreaker.Entities;

public static class EntitySystem
{
        public const int DefaultCapacity = 500;

        public static readonly Dictionary<EntityTypeId, EntityBlueprint> _blueprints = new();
        public static Entity[] _pool = Array.Empty<Entity>();
        public static int[] _freeIndices = Array.Empty<int>();
        public static int _freeCount;
        public static List<Entity> _activeEntities = new(DefaultCapacity);
        public static List<Entity> _pendingDespawns = new(DefaultCapacity);
        public static long _nextInstanceId = 1;
        public static int _iterationDepth;

        public static int Capacity => _pool.Length;
        public static int ActiveCount => _activeEntities.Count - _pendingDespawns.Count;
        public static int FreeCount => _freeCount;
        public static ReadOnlySpan<Entity> Pool => _pool;
        public static ReadOnlySpan<Entity> ActiveEntities => CollectionsMarshal.AsSpan(_activeEntities);

        static EntitySystem() => Initialize(DefaultCapacity);

        public static void Initialize(int capacity = DefaultCapacity, bool clearBlueprints = false)
        {
                if (_iterationDepth > 0)
                        throw new InvalidOperationException("Cannot reinitialize EntitySystem during Update or Draw.");

                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
                if (clearBlueprints)
                        _blueprints.Clear();

                _pendingDespawns.Clear();
                _activeEntities = new List<Entity>(capacity);
                _pool = new Entity[capacity];
                _freeIndices = new int[capacity];
                for (int i = 0; i < capacity; ++i)
                {
                        _pool[i] = new Entity { SlotIndex = i };
                        _freeIndices[i] = capacity - 1 - i;
                }

                _freeCount = capacity;
        }

        public static void RegisterBlueprint(EntityBlueprint blueprint)
        {
                ArgumentNullException.ThrowIfNull(blueprint);
                if (!_blueprints.TryAdd(blueprint.TypeId, blueprint))
                        throw new InvalidOperationException($"Entity blueprint '{blueprint.TypeId.Value}' is already registered.");
        }

        public static EntityBlueprint RegisterBlueprint(
                EntityTypeId typeId,
                Action<Entity>? onSpawn = null,
                Action<Entity, float>? onUpdate = null,
                Action<Entity, SpriteBatch>? onDraw = null
        )
        {
                var blueprint = new EntityBlueprint(typeId, onSpawn, onUpdate, onDraw);
                RegisterBlueprint(blueprint);
                return blueprint;
        }

        public static EntityBlueprint RegisterBlueprint(
                string typeId,
                Action<Entity>? onSpawn = null,
                Action<Entity, float>? onUpdate = null,
                Action<Entity, SpriteBatch>? onDraw = null
        ) => RegisterBlueprint(EntityTypeCatalog.Register(typeId), onSpawn, onUpdate, onDraw);

        public static void AddOrReplaceBlueprint(EntityBlueprint blueprint)
        {
                ArgumentNullException.ThrowIfNull(blueprint);
                _blueprints[blueprint.TypeId] = blueprint;
        }

        public static EntityBlueprint AddOrReplaceBlueprint(
                EntityTypeId typeId,
                Action<Entity>? onSpawn = null,
                Action<Entity, float>? onUpdate = null,
                Action<Entity, SpriteBatch>? onDraw = null
        )
        {
                var blueprint = new EntityBlueprint(typeId, onSpawn, onUpdate, onDraw);
                AddOrReplaceBlueprint(blueprint);
                return blueprint;
        }

        public static EntityBlueprint AddOrReplaceBlueprint(
                string typeId,
                Action<Entity>? onSpawn = null,
                Action<Entity, float>? onUpdate = null,
                Action<Entity, SpriteBatch>? onDraw = null
        ) => AddOrReplaceBlueprint(EntityTypeCatalog.Register(typeId), onSpawn, onUpdate, onDraw);

        public static bool TryGetBlueprint(EntityTypeId typeId, [NotNullWhen(true)] out EntityBlueprint? blueprint) =>
                _blueprints.TryGetValue(typeId, out blueprint);

        public static bool TryGetBlueprint(string typeId, [NotNullWhen(true)] out EntityBlueprint? blueprint)
        {
                if (!EntityTypeCatalog.TryGetId(typeId, out EntityTypeId id))
                {
                        blueprint = null;
                        return false;
                }

                return _blueprints.TryGetValue(id, out blueprint);
        }

        public static bool UnregisterBlueprint(EntityTypeId typeId) => _blueprints.Remove(typeId);

        public static bool UnregisterBlueprint(string typeId) =>
                EntityTypeCatalog.TryGetId(typeId, out EntityTypeId id) && _blueprints.Remove(id);

        public static void ClearBlueprints() => _blueprints.Clear();

        public static Entity Spawn(
                EntityTypeId typeId,
                Vector2 position = default,
                Action<Entity>? configure = null
        )
        {
                if (!_blueprints.TryGetValue(typeId, out EntityBlueprint? blueprint))
                        throw new KeyNotFoundException($"Entity blueprint '{typeId.Value}' is not registered.");

                if (_freeCount == 0)
                        throw new InvalidOperationException($"Entity pool capacity ({_pool.Length}) exceeded.");

                return ActivateSlot(blueprint, position, configure);
        }

        public static Entity Spawn(
                string typeId,
                Vector2 position = default,
                Action<Entity>? configure = null
        )
        {
                if (!EntityTypeCatalog.TryGetId(typeId, out EntityTypeId id))
                        throw new KeyNotFoundException($"Entity blueprint '{typeId}' is not registered.");

                return Spawn(id, position, configure);
        }

        public static bool TrySpawn(
                EntityTypeId typeId,
                [NotNullWhen(true)] out Entity? entity,
                Vector2 position = default,
                Action<Entity>? configure = null
        )
        {
                if (!_blueprints.TryGetValue(typeId, out EntityBlueprint? blueprint) || _freeCount == 0)
                {
                        entity = null;
                        return false;
                }

                entity = ActivateSlot(blueprint, position, configure);
                return true;
        }

        public static bool TrySpawn(
                string typeId,
                [NotNullWhen(true)] out Entity? entity,
                Vector2 position = default,
                Action<Entity>? configure = null
        )
        {
                if (!EntityTypeCatalog.TryGetId(typeId, out EntityTypeId id))
                {
                        entity = null;
                        return false;
                }

                return TrySpawn(id, out entity, position, configure);
        }

        public static bool Despawn(Entity? entity)
        {
                if (entity is null || !IsValidPooledSlot(entity))
                        return false;

                if (!entity.Active || entity.PendingDespawn)
                        return false;

                entity.Active = false;
                if (_iterationDepth > 0)
                {
                        entity.PendingDespawn = true;
                        _pendingDespawns.Add(entity);
                        return true;
                }

                _activeEntities.Remove(entity);
                RecycleEntity(entity);
                return true;
        }

        public static bool Despawn(EntityHandle handle) => TryGetEntity(handle, out Entity? entity) && Despawn(entity);

        public static void DespawnAll()
        {
                for (int i = _activeEntities.Count - 1; i >= 0; --i)
                {
                        Despawn(_activeEntities[i]);
                }
        }

        public static bool TryGetEntity(EntityHandle handle, [NotNullWhen(true)] out Entity? entity)
        {
                if ((uint)handle.SlotIndex < (uint)_pool.Length)
                {
                        Entity candidate = _pool[handle.SlotIndex];
                        if (candidate.Active && candidate.InstanceId == handle.InstanceId)
                        {
                                entity = candidate;
                                return true;
                        }
                }

                entity = null;
                return false;
        }

        public static bool IsAlive(EntityHandle handle) => TryGetEntity(handle, out _);

        public static void Update(float dt)
        {
                ArgumentOutOfRangeException.ThrowIfNegative(dt);

                BeginIteration();
                try
                {
                        int count = _activeEntities.Count;
                        for (int i = 0; i < count; ++i)
                        {
                                Entity entity = _activeEntities[i];
                                if (entity.Active)
                                        entity.UpdateBehavior?.Invoke(entity, dt);
                        }
                }
                finally
                {
                        EndIteration();
                }
        }

        public static void Draw(SpriteBatch spriteBatch)
        {
                ArgumentNullException.ThrowIfNull(spriteBatch);

                BeginIteration();
                try
                {
                        int count = _activeEntities.Count;
                        for (int i = 0; i < count; ++i)
                        {
                                Entity entity = _activeEntities[i];
                                if (entity.Active)
                                        entity.DrawBehavior?.Invoke(entity, spriteBatch);
                        }
                }
                finally
                {
                        EndIteration();
                }
        }

        public static Entity ActivateSlot(
                EntityBlueprint blueprint,
                Vector2 position,
                Action<Entity>? configure
        )
        {
                int slotIndex = _freeIndices[--_freeCount];
                Entity entity = _pool[slotIndex];
                entity.ResetState();
                entity.InstanceId = _nextInstanceId++;
                entity.TypeId = blueprint.TypeId;
                entity.Position = position;
                entity.Active = true;
                entity.UpdateBehavior = blueprint.OnUpdate;
                entity.DrawBehavior = blueprint.OnDraw;
                _activeEntities.Add(entity);

                try
                {
                        blueprint.OnSpawn?.Invoke(entity);
                        configure?.Invoke(entity);
                }
                catch
                {
                        RollbackSpawn(entity);
                        throw;
                }

                return entity;
        }

        public static void RollbackSpawn(Entity entity)
        {
                if (entity.InstanceId == 0)
                        return;

                _activeEntities.Remove(entity);
                _pendingDespawns.Remove(entity);
                RecycleEntity(entity);
        }

        public static void RecycleEntity(Entity entity)
        {
                entity.ResetState();
                entity.InstanceId = 0;
                entity.Generation++;
                _freeIndices[_freeCount++] = entity.SlotIndex;
        }

        public static bool IsValidPooledSlot(Entity entity)
        {
                int slot = entity.SlotIndex;
                return (uint)slot < (uint)_pool.Length && ReferenceEquals(_pool[slot], entity);
        }

        public static void BeginIteration() => _iterationDepth++;

        public static void EndIteration()
        {
                if (_iterationDepth > 0)
                        _iterationDepth--;

                if (_iterationDepth == 0)
                        FlushPendingDespawns();
        }

        public static void FlushPendingDespawns()
        {
                if (_pendingDespawns.Count == 0)
                        return;

                int writeIndex = 0;
                for (int i = 0; i < _activeEntities.Count; ++i)
                {
                        Entity entity = _activeEntities[i];
                        if (!entity.PendingDespawn)
                                _activeEntities[writeIndex++] = entity;
                }

                if (writeIndex < _activeEntities.Count)
                        _activeEntities.RemoveRange(writeIndex, _activeEntities.Count - writeIndex);

                for (int i = 0; i < _pendingDespawns.Count; ++i)
                {
                        RecycleEntity(_pendingDespawns[i]);
                }

                _pendingDespawns.Clear();
        }
}
