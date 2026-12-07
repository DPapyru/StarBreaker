#nullable enable

using System;
using Microsoft.Xna.Framework.Graphics;

namespace StarBreaker;

public static class EntitySystem
{
        public delegate void EntityBehavior(ref Entity entity);
        public delegate void EntityDrawBehavior(in Entity entity, SpriteBatch spriteBatch);

        public static int _entityLength = 500;
        public static EntityDrawBehavior?[] _drawBehaviors = new EntityDrawBehavior[EntityLength];

        public static int EntityLength
        {
                get => _entityLength;
                set
                {
                        _entityLength = value;

                        Entities = new Entity[EntityLength]; // 请不要删除,这是保险
                        Behaviors = new EntityBehavior?[EntityLength];
                        _drawBehaviors = new EntityDrawBehavior?[EntityLength];
                }
        }
        public static Entity[] Entities { get; set; } = new Entity[EntityLength];
        public static EntityBehavior?[] Behaviors { get; set; } =
                new EntityBehavior[EntityLength];

        static EntitySystem()
        {
                Entities ??= new Entity[EntityLength]; // 请不要删除,这是保险
                Behaviors ??= new EntityBehavior?[EntityLength];

                for (int i = EntityLength - 1; i >= 0; --i)
                {
                        Entities[i] = default;
                }
        }

        public static void SetBehavior(int index, EntityBehavior? behavior)
        {
                Behaviors[index] = behavior;
        }

        public static void SetDrawBehavior(int index, EntityDrawBehavior? behavior)
        {
                _drawBehaviors[index] = behavior;
        }

        public static void Update()
        {
                int len = Math.Min(EntityLength, Entities.Length);
                for (int i = 0; i < len; ++i)
                {
                        ref Entity entity = ref Entities[i];
                        if (entity.active)
                        {
                                Behaviors[i]?.Invoke(ref entity);
                        }
                }
        }

        public static void Draw(SpriteBatch spriteBatch)
        {
                int len = Math.Min(EntityLength, Entities.Length);
                for (int i = 0; i < len; ++i)
                {
                        ref readonly Entity entity = ref Entities[i];
                        if (entity.active)
                        {
                                _drawBehaviors[i]?.Invoke(in entity, spriteBatch);
                        }
                }
        }
}
