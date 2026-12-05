using System.Numerics;

namespace StarBreaker.Game;

public sealed class EntityWorld
{
        public const int MaxEntities = 4096;

        private readonly Entity?[] entities = new Entity?[MaxEntities];
        private int entityCount;
        private bool updating;

        public Entity Spawn(Vector2 position, EntityBehavior behavior, EntityController? controller = null)
        {
                ArgumentNullException.ThrowIfNull(behavior);
                if (entityCount == MaxEntities)
                        throw new InvalidOperationException("The entity world is at capacity.");

                Entity entity = entities[entityCount] ??= new Entity();
                entity.Reset(position, behavior, controller);
                entityCount++;
                return entity;
        }

        public void Update(float deltaSeconds)
        {
                if (!float.IsFinite(deltaSeconds) || deltaSeconds < 0)
                        throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
                if (updating)
                        throw new InvalidOperationException("The entity world is already updating.");

                updating = true;
                try
                {
                        int count = entityCount;
                        for (int index = 0; index < count; index++)
                                entities[index]!.Update(deltaSeconds);
                }
                finally
                {
                        RecycleDestroyedEntities();
                        updating = false;
                }
        }

        private void RecycleDestroyedEntities()
        {
                int liveCount = 0;
                for (int index = 0; index < entityCount; index++)
                {
                        Entity entity = entities[index]!;
                        if (entity.IsDestroyed)
                        {
                                entity.Release();
                                continue;
                        }

                        entities[index] = entities[liveCount];
                        entities[liveCount++] = entity;
                }

                entityCount = liveCount;
        }
}
