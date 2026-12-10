#nullable enable

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StarBreaker.Tiles;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证 TileMap 存储、缓冲区复用、可见裁剪与网格坐标计算的单元测试。
/// </summary>
public sealed class TileMapTests
{
        /// <summary>
        /// 可见区域遍历测试中预期访问到的瓦片坐标与 ID 序列。
        /// </summary>
        public static readonly (int X, int Y, short Id)[] ExpectedVisitedTiles =
        [
                (1, 1, 11),
                (2, 1, 12),
        ];

        /// <summary>
        /// 绘制测试中预期输出到回调的瓦片坐标、状态与屏幕矩形序列。
        /// </summary>
        public static readonly (int X, int Y, short Id, short Z, Rectangle Destination)[] ExpectedDrawnTiles =
        [
                (1, 1, 5, 2, new Rectangle(8, -12, 16, 16)),
                (2, 1, 8, 0, new Rectangle(24, 4, 16, 16)),
        ];

        /// <summary>
        /// 验证 Tile 结构体仅包含 short 类型的 Id 与 Z 字段，内存占用为 4 字节。
        /// </summary>
        [Fact]
        public void Tile_Layout_IsFourBytesWithShortFields()
        {
                Assert.Equal(4, Marshal.SizeOf<Tile>());
                Assert.Equal(4, Unsafe.SizeOf<Tile>());

                var tile = new Tile(short.MaxValue, short.MinValue);
                Assert.Equal(short.MaxValue, tile.Id);
                Assert.Equal(short.MinValue, tile.Z);
        }

        /// <summary>
        /// 验证非正数的地图宽度、高度或瓦片尺寸会抛出参数越界异常。
        /// </summary>
        /// <param name="width">地图宽度（瓦片数）。</param>
        /// <param name="height">地图高度（瓦片数）。</param>
        /// <param name="tileSize">单个瓦片的像素尺寸。</param>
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
        /// 验证设置瓦片时按网格位置存储并正确维护最大高程值。
        /// </summary>
        [Fact]
        public void SetTile_AndRefreshMaxZ_MaintainGridValuesAndMaxElevation()
        {
                var map = new TileMap(4, 3, tileSize: 16, elevationStep: 8);

                Assert.True(map.InBounds(3, 2));
                Assert.False(map.InBounds(4, 2));
                Assert.False(map.InBounds(-1, 0));

                map.SetTile(1, 2, id: 5, z: 3);
                map.SetTile(2, 1, id: 7, z: 6);

                ref Tile tile = ref map.GetTileRef(2, 1);
                Assert.Equal(7, tile.Id);
                Assert.Equal(6, tile.Z);
                Assert.Equal(7, map.GetRowReadOnlySpan(1)[2].Id);
                Assert.Equal(6, map.MaxZ);
                Assert.Equal(3, map.GetElevation(1, 2));
                Assert.Equal(0, map.GetElevation(99, 99));

                tile.Z = 1;
                map.RefreshMaxZ();
                Assert.Equal(3, map.MaxZ);
        }

        /// <summary>
        /// 验证先扩容后缩容时复用底层数组、清空状态并支持释放缓冲区。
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
        /// 验证可见瓦片包围盒计算包含高程外扩并裁剪到地图边界内。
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
        /// 验证可见瓦片遍历会计算并传入网格坐标，且按行只读切片返回预期的瓦片区域。
        /// </summary>
        [Fact]
        public void ForEachVisibleTile_AndRowSlices_VisitExpectedRegion()
        {
                var map = new TileMap(width: 4, height: 4, tileSize: 10, elevationStep: 4);
                map.SetTile(1, 1, id: 11, z: 0);
                map.SetTile(2, 1, id: 12, z: 0);
                map.SetTile(3, 3, id: 99, z: 0);

                var visited = new List<(int X, int Y, short Id)>();
                map.ForEachVisibleTile(
                        new Rectangle(10, 10, 20, 10),
                        (int x, int y, in Tile t) => visited.Add((x, y, t.Id))
                );

                Assert.Equal(ExpectedVisitedTiles, visited);

                ReadOnlySpan<Tile> rowSlice = map.GetRowReadOnlySlice(1, 1, 2);
                Assert.Equal(2, rowSlice.Length);
                Assert.Equal(11, rowSlice[0].Id);
                Assert.Equal(12, rowSlice[1].Id);
        }

        /// <summary>
        /// 验证 Draw 根据网格位置与高程计算屏幕矩形，跳过空洞瓦片并传递正确坐标。
        /// </summary>
        [Fact]
        public void Draw_ComputesScreenDestinationsAndPassesGridCoordinates()
        {
                var map = new TileMap(width: 4, height: 4, tileSize: 16, elevationStep: 8);
                map.SetTile(1, 1, id: 5, z: 2);
                map.SetTile(2, 1, id: 8, z: 0);

                var drawn = new List<(int X, int Y, short Id, short Z, Rectangle Destination)>();
                map.Draw(
                        null!,
                        new Rectangle(8, 12, 32, 32),
                        (int x, int y, in Tile tile, Rectangle destination, SpriteBatch _) =>
                                drawn.Add((x, y, tile.Id, tile.Z, destination))
                );

                Assert.Equal(ExpectedDrawnTiles, drawn);
        }

        /// <summary>
        /// 验证示例地图填充无需瓦片内嵌坐标即可按网格周期生成预期地形。
        /// </summary>
        [Fact]
        public void PopulateDemoTileMap_GeneratesExpectedPatternWithoutTileCoordinates()
        {
                var map = new TileMap(width: 45, height: 25, tileSize: 16, elevationStep: 12);

                StarBreakerGame.PopulateDemoTileMap(map);

                Assert.Equal(4, map.MaxZ);
                Assert.Equal(3, map.GetTileRef(22, 6).Id);
                Assert.Equal(4, map.GetTileRef(22, 6).Z);
                Assert.Equal(2, map.GetTileRef(18, 4).Id);
                Assert.Equal(2, map.GetTileRef(18, 4).Z);
                Assert.Equal(1, map.GetTileRef(0, 0).Id);
                Assert.Equal(0, map.GetTileRef(0, 0).Z);
                Assert.Equal(1, map.GetTileRef(40, 0).Id);
        }

        /// <summary>
        /// 验证向下取整除法对正数与负数被除数均返回正确的数学下取整商。
        /// </summary>
        /// <param name="value">被除数。</param>
        /// <param name="divisor">正除数。</param>
        /// <param name="expected">预期的向下取整商。</param>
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
