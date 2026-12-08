#nullable enable

using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace StarBreaker.Entities;

public readonly record struct EntityHandle(int SlotIndex, long InstanceId)
{
        public static readonly EntityHandle Invalid = new(-1, 0);

        public bool IsValid => SlotIndex >= 0 && InstanceId > 0;
}

public partial class Entity
{
        public int SlotIndex;
        public int Generation;
        public long InstanceId;
        public string TypeId = string.Empty;
        public bool Active;
        public bool PendingDespawn;
        public Vector2 Position;
        public Action<Entity, float>? UpdateBehavior;
        public Action<Entity, SpriteBatch>? DrawBehavior;

        public EntityHandle Handle => Active ? new EntityHandle(SlotIndex, InstanceId) : EntityHandle.Invalid;

        public void ResetState()
        {
                Active = false;
                PendingDespawn = false;
                TypeId = string.Empty;
                Position = Vector2.Zero;
                UpdateBehavior = null;
                DrawBehavior = null;
                ClearComponents();
        }
}
