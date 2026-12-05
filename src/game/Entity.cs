using System.Numerics;

namespace StarBreaker.Game;

public readonly record struct EntityInput(Vector2 Move, bool Attack = false);

public delegate EntityInput EntityController(Entity entity);

public delegate void EntityBehavior(Entity entity, EntityInput input, float deltaSeconds);

public sealed class Entity
{
        private readonly EntityBehavior behavior;

        internal Entity(Vector2 position, EntityBehavior behavior, EntityController? controller)
        {
                Position = position;
                this.behavior = behavior;
                Controller = controller;
        }

        public Vector2 Position { get; set; }
        public EntityController? Controller { get; set; }
        public bool IsDestroyed { get; private set; }

        public void Destroy() => IsDestroyed = true;

        internal void Update(float deltaSeconds)
        {
                if (IsDestroyed)
                        return;

                EntityInput input = Controller?.Invoke(this) ?? default;
                if (!IsDestroyed)
                        behavior(this, input, deltaSeconds);
        }
}
