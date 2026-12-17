#nullable enable

using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StarBreaker.Entities;
using StarBreaker.Entities.Components;
using StarBreaker.Input;
using StarBreaker.Players;
using StarBreaker.States;
using StarBreaker.Tiles;

namespace StarBreaker;

public readonly record struct DemoTerrainRegion(
        int MinX,
        int MaxX,
        int MinY,
        int MaxY,
        short TileId,
        short Elevation
);

public readonly record struct DemoTileColorPair(Color Primary, Color Alternate);

public sealed partial class StarBreakerGame
{
        public static readonly int DemoPatternWidth = 40;
        public static readonly int DemoPatternHeight = 24;
        public static readonly Tile DemoDefaultTile = new(1, 0);
        public static readonly Color DemoCliffColor = new(74, 82, 92);

        public static readonly DemoTerrainRegion[] DemoTerrainRegions =
        [
                new(22, 30, 6, 10, 3, 4),
                new(18, 34, 4, 14, 2, 2),
                new(12, 17, 10, 14, 2, 1),
        ];

        public static readonly DemoTileColorPair[] DemoTilePalette =
        [
                new(new(100, 114, 126), new(108, 122, 134)),
                new(new(100, 114, 126), new(108, 122, 134)),
                new(new(128, 138, 150), new(136, 146, 158)),
                new(new(154, 164, 176), new(164, 174, 186)),
        ];

        public static void RegisterPlayer(TileMap map, GameSettings settings, Action<Entity, SpriteBatch>? draw = null)
        {
                EntitySystem.AddOrReplaceBlueprint(
                        PlayerTypeId,
                        onSpawn: entity =>
                        {
                                entity.AddComponent(new EntityInputComponent());
                                entity.AddComponent(new PlayerLocomotion());
                                entity.AddComponent(new PlayerAttackController());
                                entity.AddComponent(new PlayerPhysics(entity, map));
                                entity.AddComponent(new PlayerPose());
                        },
                        onUpdate: (entity, dt) => UpdatePlayer(entity, settings, dt),
                        onDraw: draw
                );
        }

        public static void UpdatePlayer(Entity entity, GameSettings settings, float dt)
        {
                var input = entity.GetComponent<EntityInputComponent>();
                var motion = entity.GetComponent<PlayerLocomotion>();
                var physics = entity.GetComponent<PlayerPhysics>();
                var attack = entity.GetComponent<PlayerAttackController>();
                input.FacingX = motion.FacingX;
                PlayerInputBridge.SampleInto(settings, input, dt, lockFacing: true);
                var step = attack.Update(input, motion, physics.IsGrounded, dt);
                if (!step.Attacking)
                        motion.Update(input, dt);

                if (step.VerticalVelocity is float fall)
                        physics.VerticalVelocity = fall;

                Vector2 velocity = step.Attacking ? step.Velocity : motion.Velocity;
                bool jump = !step.Attacking && input.IsPressed(EntityActionIntent.Jump);
                Vector2 delta = physics.Update(velocity, jump, dt);
                if (physics.IsGrounded)
                        attack.OnLanding();

                var pose = entity.GetComponent<PlayerPose>();
                pose.Update(delta, motion.FacingAngle, motion.IsSprinting, physics.IsGrounded, dt, attack.CurrentSample);
        }

        public static void PopulateDemoTileMap(TileMap map)
        {
                for (int y = 0; y < map.Height; ++y)
                {
                        int localY = y % DemoPatternHeight;
                        Span<Tile> row = map.GetRowSpan(y);
                        for (int x = 0; x < row.Length; ++x)
                        {
                                row[x] = ResolveDemoTile(x % DemoPatternWidth, localY);
                        }
                }

                map.RefreshMaxZ();
        }

        public static Tile ResolveDemoTile(int localX, int localY)
        {
                for (int i = 0; i < DemoTerrainRegions.Length; ++i)
                {
                        DemoTerrainRegion region = DemoTerrainRegions[i];
                        if (IsInBox(localX, localY, region.MinX, region.MaxX, region.MinY, region.MaxY))
                                return new Tile(region.TileId, region.Elevation);
                }

                return DemoDefaultTile;
        }

        public static bool IsInBox(int x, int y, int minX, int maxX, int minY, int maxY) =>
                x >= minX && x <= maxX && y >= minY && y <= maxY;

        public static Color GetDemoTileColor(int tileId, bool alt)
        {
                DemoTileColorPair pair = (uint)tileId < (uint)DemoTilePalette.Length
                        ? DemoTilePalette[tileId]
                        : DemoTilePalette[0];
                return alt ? pair.Alternate : pair.Primary;
        }

        public void DrawDemoTile(int x, int y, in Tile tile, Rectangle destination, SpriteBatch spriteBatch)
        {
                if (_tileMap is not TileMap tileMap)
                        return;

                if (tile.Z > 0)
                {
                        var cliffBounds = new Rectangle(
                                destination.X,
                                destination.Bottom,
                                destination.Width,
                                tile.Z * tileMap.ElevationStep
                        );
                        spriteBatch.Draw(_pixel, cliffBounds, DemoCliffColor);
                }

                bool alt = ((x + y) & 1) == 0;
                spriteBatch.Draw(_pixel, destination, GetDemoTileColor(tile.Id, alt));
        }

        public void DrawPlayer(Entity entity, SpriteBatch spriteBatch)
        {
                var physics = entity.GetComponent<PlayerPhysics>();
                Vector2 foot = PlayerRenderer.ProjectFoot(entity.Position, physics.FootZ, _tileMap!.ElevationStep, _cameraPos);
                var pose = entity.GetComponent<PlayerPose>();
                PlayerRenderer.Draw(spriteBatch, _pixel, foot, pose.Bones, pose.StandingHeight);
                PlayerRenderer.DrawWeapon(spriteBatch, _pixel, foot, pose.Weapon, pose.StandingHeight);
        }
}
