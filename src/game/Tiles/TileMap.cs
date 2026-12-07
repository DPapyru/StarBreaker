#nullable enable

using System;
using System.Runtime;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace StarBreaker.Tiles;

public delegate void TileVisitAction(in Tile tile);
public delegate void TileDrawAction(in Tile tile, Rectangle destination, SpriteBatch spriteBatch);

public sealed class TileMap
{
        public const int DefaultWidth = 1000;
        public const int DefaultHeight = 500;
        public const int DefaultTileSize = 16;
        public const int DefaultElevationStep = 8;

        public Tile[] _tiles = Array.Empty<Tile>();
        public int Width;
        public int Height;
        public int TileSize;
        public int ElevationStep;
        public int MaxZ;

        public int Length => Width * Height;

        public TileMap(
                int width = DefaultWidth,
                int height = DefaultHeight,
                int tileSize = DefaultTileSize,
                int elevationStep = DefaultElevationStep
        )
        {
                if (tileSize <= 0)
                {
                        throw new ArgumentOutOfRangeException(nameof(tileSize));
                }

                TileSize = tileSize;
                ElevationStep = elevationStep;
                Resize(width, height);
        }

        public void Resize(int width, int height)
        {
                if (width <= 0)
                {
                        throw new ArgumentOutOfRangeException(nameof(width));
                }

                if (height <= 0)
                {
                        throw new ArgumentOutOfRangeException(nameof(height));
                }

                int total = checked(width * height);
                if (_tiles.Length < total)
                {
                        _tiles = GC.AllocateUninitializedArray<Tile>(total);
                }

                Width = width;
                Height = height;
                MaxZ = 0;
                InitializeCoordinates();
        }

        public void InitializeCoordinates()
        {
                Span<Tile> span = AsSpan();
                int index = 0;
                for (int y = 0; y < Height; ++y)
                {
                        for (int x = 0; x < Width; ++x)
                        {
                                span[index++] = new Tile(0, x, y, 0);
                        }
                }
        }

        public void Clear()
        {
                Span<Tile> span = AsSpan();
                for (int i = 0; i < span.Length; ++i)
                {
                        span[i].Id = 0;
                        span[i].Z = 0;
                }

                MaxZ = 0;
        }

        public void ReleaseBuffer()
        {
                _tiles = Array.Empty<Tile>();
                Width = 0;
                Height = 0;
                MaxZ = 0;
        }

        public Span<Tile> AsSpan() => _tiles.AsSpan(0, Width * Height);

        public ReadOnlySpan<Tile> AsReadOnlySpan() => _tiles.AsSpan(0, Width * Height);

        public Span<Tile> GetRowSpan(int y) => _tiles.AsSpan(y * Width, Width);

        public ReadOnlySpan<Tile> GetRowReadOnlySpan(int y) => _tiles.AsSpan(y * Width, Width);

        public Span<Tile> GetRowSlice(int y, int startX, int length) =>
                _tiles.AsSpan(y * Width + startX, length);

        public ReadOnlySpan<Tile> GetRowReadOnlySlice(int y, int startX, int length) =>
                _tiles.AsSpan(y * Width + startX, length);

        public bool InBounds(int x, int y) => (uint)x < (uint)Width && (uint)y < (uint)Height;

        public ref Tile GetTileRef(int x, int y) => ref _tiles[y * Width + x];

        public void SetTile(int x, int y, int id, int z = 0)
        {
                _tiles[y * Width + x] = new Tile(id, x, y, z);
                if (z > MaxZ)
                {
                        MaxZ = z;
                }
        }

        public int GetElevation(int x, int y) => InBounds(x, y) ? _tiles[y * Width + x].Z : 0;

        public void RefreshMaxZ()
        {
                int maxZ = 0;
                ReadOnlySpan<Tile> span = AsReadOnlySpan();
                for (int i = 0; i < span.Length; ++i)
                {
                        if (span[i].Z > maxZ)
                        {
                                maxZ = span[i].Z;
                        }
                }

                MaxZ = maxZ;
        }

        public Rectangle GetVisibleTileBounds(Rectangle worldViewport)
        {
                if (
                        Width <= 0
                        || Height <= 0
                        || TileSize <= 0
                        || worldViewport.Width <= 0
                        || worldViewport.Height <= 0
                )
                {
                        return Rectangle.Empty;
                }

                int elevationPad = Math.Max(0, MaxZ * ElevationStep);
                int minX = Math.Clamp(FloorDiv(worldViewport.Left, TileSize), 0, Width);
                int maxX = Math.Clamp(FloorDiv(worldViewport.Right - 1, TileSize) + 1, 0, Width);
                int minY = Math.Clamp(FloorDiv(worldViewport.Top, TileSize), 0, Height);
                int maxY = Math.Clamp(
                        FloorDiv(worldViewport.Bottom + elevationPad - 1, TileSize) + 1,
                        0,
                        Height
                );
                return new Rectangle(
                        minX,
                        minY,
                        Math.Max(0, maxX - minX),
                        Math.Max(0, maxY - minY)
                );
        }

        public void ForEachVisibleTile(Rectangle worldViewport, TileVisitAction action)
        {
                Rectangle visible = GetVisibleTileBounds(worldViewport);
                for (int y = visible.Top; y < visible.Bottom; ++y)
                {
                        ReadOnlySpan<Tile> row = GetRowReadOnlySlice(y, visible.Left, visible.Width);
                        for (int i = 0; i < row.Length; ++i)
                        {
                                action(in row[i]);
                        }
                }
        }

        public void Draw(
                SpriteBatch spriteBatch,
                Rectangle worldViewport,
                TileDrawAction drawTile
        )
        {
                Rectangle visible = GetVisibleTileBounds(worldViewport);
                for (int y = visible.Top; y < visible.Bottom; ++y)
                {
                        ReadOnlySpan<Tile> row = GetRowReadOnlySlice(y, visible.Left, visible.Width);
                        for (int i = 0; i < row.Length; ++i)
                        {
                                ref readonly Tile tile = ref row[i];
                                if (tile.Id == 0)
                                {
                                        continue;
                                }

                                int screenX = tile.X * TileSize - worldViewport.X;
                                int screenY = tile.Y * TileSize - tile.Z * ElevationStep - worldViewport.Y;
                                var destination = new Rectangle(screenX, screenY, TileSize, TileSize);
                                drawTile(in tile, destination, spriteBatch);
                        }
                }
        }

        public void UnloadAndReleaseGc()
        {
                ReleaseBuffer();
                ReleaseGcForLoading();
        }

        public static void ReleaseGcForLoading()
        {
                GCSettings.LargeObjectHeapCompactionMode =
                        GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
                GC.WaitForPendingFinalizers();
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, true, true);
        }

        public static int FloorDiv(int value, int divisor)
        {
                int quotient = value / divisor;
                int remainder = value % divisor;
                return remainder < 0 ? quotient - 1 : quotient;
        }
}
