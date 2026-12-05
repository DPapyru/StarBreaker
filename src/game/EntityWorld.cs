using System.Numerics;

namespace StarBreaker.Game;

public sealed class EntityWorld
{
        private readonly List<Entity> entities = new();
        private bool updating;

        public Entity Spawn(Vector2 position, EntityBehavior behavior, EntityController? controller = null)
        {
                ArgumentNullException.ThrowIfNull(behavior);
                var entity = new Entity(position, behavior, controller);
                entities.Add(entity);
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
                        int count = entities.Count;
                        for (int index = 0; index < count; index++)
                                entities[index].Update(deltaSeconds);
                }
                finally
                {
                        entities.RemoveAll(static entity => entity.IsDestroyed);
                        updating = false;
                }
        }
}
