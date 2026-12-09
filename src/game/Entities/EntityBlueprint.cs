#nullable enable

using System;
using Microsoft.Xna.Framework.Graphics;

namespace StarBreaker.Entities;

public sealed class EntityBlueprint
{
        public string TypeId { get; }
        public Action<Entity>? OnSpawn { get; }
        public Action<Entity, float>? OnUpdate { get; }
        public Action<Entity, SpriteBatch>? OnDraw { get; }

        public EntityBlueprint(
                string typeId,
                Action<Entity>? onSpawn = null,
                Action<Entity, float>? onUpdate = null,
                Action<Entity, SpriteBatch>? onDraw = null
        )
        {
                ArgumentException.ThrowIfNullOrWhiteSpace(typeId);
                TypeId = typeId;
                OnSpawn = onSpawn;
                OnUpdate = onUpdate;
                OnDraw = onDraw;
        }
}
