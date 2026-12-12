#nullable enable

using System;
using Microsoft.Xna.Framework;
using StarBreaker.Tiles;

namespace StarBreaker.Entities.Components;

public readonly record struct TileMoveResult(Vector2 Delta, bool HitX, bool HitY);

public sealed class TileColliderComponent
{
        public const float EdgeEpsilon = 0.0001f;

        public Vector2 Size;
        public Vector2 Offset;
        public int CurrentElevation;
        public int MaxStepUp;
        public bool BlockOutOfBounds = true;
        public bool BlockVoidTiles;
        public bool AutoUpdateElevation = true;
        public Func<Tile, int, bool>? CustomTileBlocked;

        public TileColliderComponent(Vector2 size, Vector2 offset = default, int maxStepUp = 1)
        {
                if (size.X <= 0f || size.Y <= 0f)
                        throw new ArgumentOutOfRangeException(nameof(size));

                ArgumentOutOfRangeException.ThrowIfNegative(maxStepUp);
                Size = size;
                Offset = offset;
                MaxStepUp = maxStepUp;
        }

        public TileMoveResult MoveAndCollide(Entity entity, TileMap map, Vector2 delta)
        {
                ArgumentNullException.ThrowIfNull(entity);
                ArgumentNullException.ThrowIfNull(map);

                if (map.TileSize <= 0 || map.Width <= 0 || map.Height <= 0)
                {
                        entity.Position += delta;
                        return new TileMoveResult(delta, false, false);
                }

                Vector2 start = entity.Position;
                bool hitX = MoveAxisX(entity, map, delta.X);
                bool hitY = MoveAxisY(entity, map, delta.Y);
                if (AutoUpdateElevation)
                        UpdateElevation(entity, map);

                return new TileMoveResult(entity.Position - start, hitX, hitY);
        }

        public bool MoveAxisX(Entity entity, TileMap map, float deltaX)
        {
                if (deltaX == 0f)
                        return false;

                float oldX = entity.Position.X;
                float targetX = oldX + deltaX;
                float top = entity.Position.Y + Offset.Y;
                float sweepMinX = MathF.Min(oldX, targetX) + Offset.X;
                float sweepMaxX = MathF.Max(oldX, targetX) + Offset.X + Size.X;
                (int minTy, int maxTy) = TileRange(top, top + Size.Y, map.TileSize);
                (int minTx, int maxTx) = TileRange(sweepMinX, sweepMaxX, map.TileSize);

                bool hit = false;
                float resolvedX = targetX;
                for (int ty = minTy; ty <= maxTy; ++ty)
                {
                        for (int tx = minTx; tx <= maxTx; ++tx)
                        {
                                if (!IsCellBlocked(map, tx, ty))
                                        continue;

                                hit = true;
                                resolvedX = ClampBlockedX(oldX, targetX, resolvedX, tx, map.TileSize);
                        }
                }

                entity.Position.X = resolvedX;
                return hit;
        }

        public bool MoveAxisY(Entity entity, TileMap map, float deltaY)
        {
                if (deltaY == 0f)
                        return false;

                float oldY = entity.Position.Y;
                float targetY = oldY + deltaY;
                float left = entity.Position.X + Offset.X;
                float sweepMinY = MathF.Min(oldY, targetY) + Offset.Y;
                float sweepMaxY = MathF.Max(oldY, targetY) + Offset.Y + Size.Y;
                (int minTx, int maxTx) = TileRange(left, left + Size.X, map.TileSize);
                (int minTy, int maxTy) = TileRange(sweepMinY, sweepMaxY, map.TileSize);

                bool hit = false;
                float resolvedY = targetY;
                for (int ty = minTy; ty <= maxTy; ++ty)
                {
                        for (int tx = minTx; tx <= maxTx; ++tx)
                        {
                                if (!IsCellBlocked(map, tx, ty))
                                        continue;

                                hit = true;
                                resolvedY = ClampBlockedY(oldY, targetY, resolvedY, ty, map.TileSize);
                        }
                }

                entity.Position.Y = resolvedY;
                return hit;
        }

        public float ClampBlockedX(float oldX, float targetX, float resolvedX, int tx, int tileSize)
        {
                if (targetX > oldX)
                {
                        float snap = tx * tileSize - Size.X - Offset.X;
                        return MathF.Min(resolvedX, MathF.Max(oldX, snap));
                }

                float snapRight = (tx + 1) * tileSize - Offset.X;
                return MathF.Max(resolvedX, MathF.Min(oldX, snapRight));
        }

        public float ClampBlockedY(float oldY, float targetY, float resolvedY, int ty, int tileSize)
        {
                if (targetY > oldY)
                {
                        float snap = ty * tileSize - Size.Y - Offset.Y;
                        return MathF.Min(resolvedY, MathF.Max(oldY, snap));
                }

                float snapBottom = (ty + 1) * tileSize - Offset.Y;
                return MathF.Max(resolvedY, MathF.Min(oldY, snapBottom));
        }

        public bool IsCellBlocked(TileMap map, int tx, int ty)
        {
                if (!map.InBounds(tx, ty))
                        return BlockOutOfBounds;

                ref readonly Tile tile = ref map.GetTileRef(tx, ty);
                if (BlockVoidTiles && tile.Id == 0)
                        return true;

                if (tile.Z > CurrentElevation + MaxStepUp)
                        return true;

                return CustomTileBlocked?.Invoke(tile, CurrentElevation) == true;
        }

        public static (int First, int Last) TileRange(float start, float end, int tileSize)
        {
                float inside = MathF.Min(end - EdgeEpsilon, MathF.BitDecrement(end));
                return (TileMap.FloorDiv((int)MathF.Floor(start), tileSize), TileMap.FloorDiv((int)MathF.Floor(inside), tileSize));
        }

        public int GetSupportElevation(Entity entity, TileMap map)
        {
                Vector2 start = entity.Position + Offset;
                (int minX, int maxX) = TileRange(start.X, start.X + Size.X, map.TileSize);
                (int minY, int maxY) = TileRange(start.Y, start.Y + Size.Y, map.TileSize);
                int elevation = short.MinValue;
                for (int y = minY; y <= maxY; ++y)
                {
                        for (int x = minX; x <= maxX; ++x)
                        {
                                elevation = Math.Max(elevation, map.GetElevation(x, y));
                        }
                }

                return elevation;
        }

        public void UpdateElevation(Entity entity, TileMap map)
        {
                Vector2 center = entity.Position + Offset + Size * 0.5f;
                int tx = TileMap.FloorDiv((int)MathF.Floor(center.X), map.TileSize);
                int ty = TileMap.FloorDiv((int)MathF.Floor(center.Y), map.TileSize);
                if (map.InBounds(tx, ty) && !IsCellBlocked(map, tx, ty))
                        CurrentElevation = map.GetTileRef(tx, ty).Z;
        }
}
