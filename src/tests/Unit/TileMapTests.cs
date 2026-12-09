#nullable enable

using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using StarBreaker.Tiles;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// Unit tests for TileMap storage, buffer reuse, visibility culling, and coordinate math.
/// </summary>
public sealed class TileMapTests
{
        /// <summary>
        /// Expected tile IDs visited during visible region iteration tests.
        /// </summary>
        public static readonly int[] ExpectedVisitedTileIds = [11, 12];

        /// <summary>
        /// Verifies non-positive map width, height, or tile size throws an argument exception.
        /// </summary>
        /// <param name="width">Map width in tiles.</param>
        /// <param name="height">Map height in tiles.</param>
        /// <param name="tileSize">Tile size in pixels.</param>
        [Theory]
        [InlineData(0, 10, 16)]
        [InlineData(10, 0, 16)]
        [InlineData(10, 10, 0)]
        [InlineData(-1, 10, 16)]
        public void Constructor_NonPositiveDimensions_ThrowsArgumentOutOfRange(
                int width,
                int height,
                int tileSize
        )
        {
                Assert.Throws<ArgumentOutOfRangeException>(() => new TileMap(width, height, tileSize));
        }

        /// <summary>
        /// Verifies setting tiles preserves coordinates and updates maximum elevation tracking.
        /// </summary>
        [Fact]
        public void SetTile_AndRefreshMaxZ_MaintainCoordinatesAndMaxElevation()
        {
                var map = new TileMap(4, 3, tileSize: 16, elevationStep: 8);

                Assert.True(map.InBounds(3, 2));
                Assert.False(map.InBounds(4, 2));
                Assert.False(map.InBounds(-1, 0));

                map.SetTile(1, 2, id: 5, z: 3);
                map.SetTile(2, 1, id: 7, z: 6);

                ref Tile tile = ref map.GetTileRef(2, 1);
                Assert.Equal(7, tile.Id);
                Assert.Equal(2, tile.X);
                Assert.Equal(1, tile.Y);
                Assert.Equal(6, map.MaxZ);
                Assert.Equal(3, map.GetElevation(1, 2));
                Assert.Equal(0, map.GetElevation(99, 99));

                tile.Z = 1;
                map.RefreshMaxZ();
                Assert.Equal(3, map.MaxZ);
        }

        /// <summary>
        /// Verifies resizing reuses the backing buffer when shrinking, resets state, and handles buffer release.
        /// </summary>
        [Fact]
        public void Resize_LargerThenSmaller_ReusesBackingBufferAndResetsState()
        {
                var map = new TileMap(2, 2, tileSize: 16);
                map.SetTile(0, 0, id: 2, z: 4);

                map.Resize(4, 3);
                Assert.Equal(12, map.Length);
                Assert.Equal(0, map.MaxZ);
                Assert.Equal(0, map.GetTileRef(0, 0).Id);

                Tile[] bufferAfterGrow = map._tiles;
                map.Resize(2, 2);
                Assert.Same(bufferAfterGrow, map._tiles);
                Assert.Equal(4, map.Length);

                map.Clear();
                Assert.Equal(0, map.MaxZ);

                map.ReleaseBuffer();
                Assert.Equal(0, map.Length);
                Assert.Equal(Rectangle.Empty, map.GetVisibleTileBounds(new Rectangle(0, 0, 64, 64)));
        }

        /// <summary>
        /// Verifies visible tile bounds include elevation padding and clamp to map boundaries.
        /// </summary>
        [Fact]
        public void GetVisibleTileBounds_IncludesElevationPaddingAndClampsToMap()
        {
                var map = new TileMap(width: 10, height: 10, tileSize: 16, elevationStep: 8);
                map.SetTile(4, 5, id: 1, z: 2);

                Rectangle visible = map.GetVisibleTileBounds(new Rectangle(16, 16, 32, 16));

                Assert.Equal(new Rectangle(1, 1, 2, 2), visible);

                Rectangle clampedNegative = map.GetVisibleTileBounds(new Rectangle(-20, -20, 32, 32));
                Assert.Equal(new Rectangle(0, 0, 1, 2), clampedNegative);

                Assert.Equal(Rectangle.Empty, map.GetVisibleTileBounds(new Rectangle(0, 0, 0, 16)));
        }

        /// <summary>
        /// Verifies visible tile iteration and row read-only slices expose the expected tiles.
        /// </summary>
        [Fact]
        public void ForEachVisibleTile_AndRowSlices_VisitExpectedRegion()
        {
                var map = new TileMap(width: 4, height: 4, tileSize: 10, elevationStep: 4);
                map.SetTile(1, 1, id: 11, z: 0);
                map.SetTile(2, 1, id: 12, z: 0);
                map.SetTile(3, 3, id: 99, z: 0);

                var visitedIds = new List<int>();
                map.ForEachVisibleTile(new Rectangle(10, 10, 20, 10), (in Tile t) => visitedIds.Add(t.Id));

                Assert.Equal(ExpectedVisitedTileIds, visitedIds);

                ReadOnlySpan<Tile> rowSlice = map.GetRowReadOnlySlice(1, 1, 2);
                Assert.Equal(2, rowSlice.Length);
                Assert.Equal(11, rowSlice[0].Id);
                Assert.Equal(12, rowSlice[1].Id);
        }

        /// <summary>
        /// Verifies floor division returns mathematically floored quotients for positive and negative dividends.
        /// </summary>
        /// <param name="value">Dividend value.</param>
        /// <param name="divisor">Positive divisor value.</param>
        /// <param name="expected">Expected floored quotient.</param>
        [Theory]
        [InlineData(15, 16, 0)]
        [InlineData(16, 16, 1)]
        [InlineData(-1, 16, -1)]
        [InlineData(-16, 16, -1)]
        [InlineData(-17, 16, -2)]
        public void FloorDiv_HandlesPositiveAndNegativeValues(int value, int divisor, int expected)
        {
                Assert.Equal(expected, TileMap.FloorDiv(value, divisor));
        }
}
