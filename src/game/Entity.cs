using System.Numerics;

namespace StarBreaker.Game;

public delegate EntityInput EntityController(Entity entity);

public delegate void EntityBehavior(Entity entity, EntityInput input, float deltaSeconds);

public readonly record struct Entity
{
        private readonly EntityWorld? world;
        private readonly int slot;
        private readonly long generation;

        internal Entity(EntityWorld world, int slot, long generation)
        {
                this.world = world;
                this.slot = slot;
                this.generation = generation;
        }

        public Vector2 Position
        {
                get => State.Position;
                set => State.Position = value;
        }

        public EntityController? Controller
        {
                get => State.Controller;
                set => State.Controller = value;
        }

        public bool IsDestroyed => world is null || world.IsDestroyed(slot, generation);

        public void Destroy()
        {
                if (!IsDestroyed)
                        State.IsDestroyed = true;
        }

        private ref EntityWorld.EntityState State
        {
                get
                {
                        if (world is null)
                                throw new InvalidOperationException("The entity has no world.");

                        return ref world.GetState(slot, generation);
                }
        }
}
