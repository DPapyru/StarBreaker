using System.Numerics;

namespace StarBreaker.Game;

public sealed class EntityWorld
{
        public const int MaxEntities = 4096;

        private readonly EntityState[] entities = new EntityState[MaxEntities];
        private readonly int[] slots = new int[MaxEntities];
        private int entityCount;
        private bool updating;
        private bool recyclePending;

        public EntityWorld()
        {
                for (int slot = 0; slot < slots.Length; slot++)
                        slots[slot] = slot;
        }

        public Entity Spawn(Vector2 position, EntityBehavior behavior, EntityController? controller = null)
        {
                ArgumentNullException.ThrowIfNull(behavior);
                if (recyclePending && !updating)
                        RecycleDestroyedEntities();

                if (entityCount == MaxEntities)
                        throw new InvalidOperationException("The entity world is at capacity.");

                int slot = slots[entityCount++];
                ref EntityState state = ref entities[slot];
                state = new EntityState
                {
                        Position = position,
                        Behavior = behavior,
                        Controller = controller,
                        Generation = state.Generation + 1
                };
                return new Entity(this, slot, state.Generation);
        }

        public void Update(float deltaSeconds)
        {
                if (!float.IsFinite(deltaSeconds) || deltaSeconds < 0)
                        throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
                if (updating)
                        throw new InvalidOperationException("The entity world is already updating.");

                if (recyclePending)
                        RecycleDestroyedEntities();

                updating = true;
                recyclePending = true;
                try
                {
                        int count = entityCount;
                        for (int index = 0; index < count; index++)
                                UpdateEntity(slots[index], deltaSeconds);
                }
                finally
                {
                        updating = false;
                }

                RecycleDestroyedEntities();
        }

        internal ref EntityState GetState(int slot, long generation)
        {
                ref EntityState state = ref entities[slot];
                if (state.Generation != generation || state.Behavior is null)
                        throw new InvalidOperationException("The entity has been recycled.");

                return ref state;
        }

        internal bool IsDestroyed(int slot, long generation)
        {
                ref EntityState state = ref entities[slot];
                return state.Generation != generation || state.Behavior is null || state.IsDestroyed;
        }

        private void UpdateEntity(int slot, float deltaSeconds)
        {
                ref EntityState state = ref entities[slot];
                if (state.IsDestroyed)
                        return;

                var entity = new Entity(this, slot, state.Generation);
                EntityInput input = default;
                if (state.Controller is { } controller)
                        input = controller(entity);
                if (!state.IsDestroyed)
                        state.Behavior!(entity, input, deltaSeconds);
        }

        private void RecycleDestroyedEntities()
        {
                int liveCount = 0;
                for (int index = 0; index < entityCount; index++)
                {
                        int slot = slots[index];
                        ref EntityState state = ref entities[slot];
                        if (state.IsDestroyed)
                        {
                                state.Behavior = null;
                                state.Controller = null;
                                continue;
                        }

                        slots[index] = slots[liveCount];
                        slots[liveCount++] = slot;
                }

                entityCount = liveCount;
                recyclePending = false;
        }

        internal struct EntityState
        {
                public Vector2 Position;
                public EntityBehavior? Behavior;
                public EntityController? Controller;
                public long Generation;
                public bool IsDestroyed;
        }
}
