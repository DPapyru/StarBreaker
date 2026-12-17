#nullable enable

using System;
using Microsoft.Xna.Framework.Graphics;

namespace StarBreaker.Entities;

public sealed class EntityBlueprint
{
        public EntityTypeId TypeId { get; }
        public Action<Entity>? OnSpawn { get; }
        public Action<Entity, float>? OnUpdate { get; }
        public Action<Entity, SpriteBatch>? OnDraw { get; }

        public EntityBlueprint(
                EntityTypeId typeId,
                Action<Entity>? onSpawn = null,
                Action<Entity, float>? onUpdate = null,
                Action<Entity, SpriteBatch>? onDraw = null
        )
        {
                if (typeId.IsNone)
                        throw new ArgumentException("EntityTypeId.None cannot be used for a blueprint.", nameof(typeId));

                TypeId = typeId;
                OnSpawn = onSpawn;
                OnUpdate = onUpdate;
                OnDraw = onDraw;
        }

        public EntityBlueprint(
                string typeId,
                Action<Entity>? onSpawn = null,
                Action<Entity, float>? onUpdate = null,
                Action<Entity, SpriteBatch>? onDraw = null
        )
                : this(EntityTypeCatalog.Register(typeId), onSpawn, onUpdate, onDraw)
        {
        }
}
