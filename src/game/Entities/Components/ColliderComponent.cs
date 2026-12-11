#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Xna.Framework;

namespace StarBreaker.Entities.Components;

public sealed class ColliderComponent
{
        public Vector2 Size;
        public Vector2 Offset;
        public uint Layer;
        public uint Mask;
        public bool IsTrigger;
        public bool Enabled = true;

        public ColliderComponent(
                Vector2 size,
                Vector2 offset = default,
                uint layer = 1u,
                uint mask = uint.MaxValue,
                bool isTrigger = false
        )
        {
                if (size.X <= 0f || size.Y <= 0f)
                {
                        throw new ArgumentOutOfRangeException(nameof(size));
                }

                Size = size;
                Offset = offset;
                Layer = layer;
                Mask = mask;
                IsTrigger = isTrigger;
        }

        public void GetWorldBounds(Entity owner, out float left, out float top, out float right, out float bottom)
        {
                ArgumentNullException.ThrowIfNull(owner);
                left = owner.Position.X + Offset.X;
                top = owner.Position.Y + Offset.Y;
                right = left + Size.X;
                bottom = top + Size.Y;
        }

        public Rectangle GetWorldRectangle(Entity owner)
        {
                GetWorldBounds(owner, out float left, out float top, out _, out _);
                return new Rectangle((int)MathF.Floor(left), (int)MathF.Floor(top), (int)MathF.Ceiling(Size.X), (int)MathF.Ceiling(Size.Y));
        }

        public bool MatchesTarget(ColliderComponent other)
        {
                ArgumentNullException.ThrowIfNull(other);
                return Enabled && other.Enabled && (Mask & other.Layer) != 0;
        }

        public bool Overlaps(Entity owner, Entity other)
        {
                ArgumentNullException.ThrowIfNull(owner);
                ArgumentNullException.ThrowIfNull(other);

                if (!Enabled || !other.Active || ReferenceEquals(owner, other))
                {
                        return false;
                }

                if (!other.TryGetComponent(out ColliderComponent? otherCollider) || !MatchesTarget(otherCollider))
                {
                        return false;
                }

                return IntersectsBounds(owner, other, otherCollider);
        }

        public bool IntersectsBounds(Entity owner, Entity other, ColliderComponent otherCollider)
        {
                GetWorldBounds(owner, out float l1, out float t1, out float r1, out float b1);
                otherCollider.GetWorldBounds(other, out float l2, out float t2, out float r2, out float b2);
                return l1 < r2 && r1 > l2 && t1 < b2 && b1 > t2;
        }

        public bool CanSeparateFrom(Entity owner, Entity other, [NotNullWhen(true)] out ColliderComponent? otherCollider)
        {
                ArgumentNullException.ThrowIfNull(owner);
                ArgumentNullException.ThrowIfNull(other);

                if (IsTrigger || !Enabled || !other.Active || ReferenceEquals(owner, other))
                {
                        otherCollider = null;
                        return false;
                }

                if (!other.TryGetComponent(out otherCollider) || otherCollider.IsTrigger || !MatchesTarget(otherCollider))
                {
                        otherCollider = null;
                        return false;
                }

                return true;
        }

        public bool TryGetSeparation(Entity owner, Entity other, out Vector2 minimumTranslation)
        {
                minimumTranslation = Vector2.Zero;
                if (!CanSeparateFrom(owner, other, out ColliderComponent? otherCollider))
                {
                        return false;
                }

                GetWorldBounds(owner, out float l1, out float t1, out float r1, out float b1);
                otherCollider.GetWorldBounds(other, out float l2, out float t2, out float r2, out float b2);
                float overlapX = MathF.Min(r1, r2) - MathF.Max(l1, l2);
                float overlapY = MathF.Min(b1, b2) - MathF.Max(t1, t2);
                if (overlapX <= 0f || overlapY <= 0f)
                {
                        return false;
                }

                minimumTranslation = ComputeSeparationVector(l1 + r1, l2 + r2, t1 + b1, t2 + b2, overlapX, overlapY);
                return true;
        }

        public int CollectOverlaps(Entity owner, List<Entity> results)
        {
                ArgumentNullException.ThrowIfNull(owner);
                ArgumentNullException.ThrowIfNull(results);

                results.Clear();
                if (!Enabled)
                {
                        return 0;
                }

                ReadOnlySpan<Entity> active = EntitySystem.ActiveEntities;
                for (int i = 0; i < active.Length; ++i)
                {
                        Entity candidate = active[i];
                        if (Overlaps(owner, candidate))
                        {
                                results.Add(candidate);
                        }
                }

                return results.Count;
        }

        public Entity? FindFirstOverlap(Entity owner)
        {
                ArgumentNullException.ThrowIfNull(owner);
                if (!Enabled)
                {
                        return null;
                }

                ReadOnlySpan<Entity> active = EntitySystem.ActiveEntities;
                for (int i = 0; i < active.Length; ++i)
                {
                        Entity candidate = active[i];
                        if (Overlaps(owner, candidate))
                        {
                                return candidate;
                        }
                }

                return null;
        }

        public static Vector2 ComputeSeparationVector(
                float twiceCenterX1,
                float twiceCenterX2,
                float twiceCenterY1,
                float twiceCenterY2,
                float overlapX,
                float overlapY
        )
        {
                if (overlapX < overlapY)
                {
                        return new Vector2(twiceCenterX1 < twiceCenterX2 ? -overlapX : overlapX, 0f);
                }

                return new Vector2(0f, twiceCenterY1 < twiceCenterY2 ? -overlapY : overlapY);
        }
}
