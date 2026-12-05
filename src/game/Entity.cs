using System.Numerics;

namespace StarBreaker.Game;

public enum EntityButton
{
        Left,
        Right,
        Special
}

public enum EntityPressMode
{
        ShortPress,
        LongPress,
        ShortPressAfterPause,
        LongPressAfterPause
}

public readonly record struct EntityButtonInput(EntityButton Button, EntityPressMode Mode);

public readonly record struct EntityInput(Vector2 Move, ReadOnlyMemory<EntityButtonInput> Buttons = default);

public delegate EntityInput EntityController(Entity entity);

public delegate void EntityBehavior(Entity entity, EntityInput input, float deltaSeconds);

public sealed class Entity
{
        private EntityBehavior? behavior;

        internal Entity()
        {
        }

        internal void Reset(Vector2 position, EntityBehavior behavior, EntityController? controller)
        {
                Position = position;
                this.behavior = behavior;
                Controller = controller;
                IsDestroyed = false;
        }

        internal void Release()
        {
                behavior = null;
                Controller = null;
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
                        behavior?.Invoke(this, input, deltaSeconds);
        }
}
