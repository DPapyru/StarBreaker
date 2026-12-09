#nullable enable

using System.Collections.Generic;
using Microsoft.Xna.Framework;
using StarBreaker.Entities;
using StarBreaker.Entities.Components;
using StarBreaker.Tiles;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// Unit tests for built-in entity input, tile collision, overlap, and health components.
/// </summary>
[Collection("StaticSystems")]
public sealed class EntityComponentsTests
{
        /// <summary>
        /// Initializes the entity pool with clean blueprints before each test.
        /// </summary>
        public EntityComponentsTests()
        {
                EntitySystem.Initialize(16, clearBlueprints: true);
        }

        /// <summary>
        /// Verifies move intent normalization and pressed, held, and released action edge tracking.
        /// </summary>
        [Fact]
        public void EntityInput_NormalizesMoveIntentAndTracksActionEdges()
        {
                var input = new EntityInputComponent();

                input.BeginFrame();
                input.SetMoveIntent(new Vector2(3f, 4f));
                input.SetAction(EntityActionIntent.Primary, true);

                Assert.Equal(1f, input.MoveIntent.Length(), 3);
                Assert.True(input.IsPressed(EntityActionIntent.Primary));
                Assert.True(input.IsHeld(EntityActionIntent.Primary));
                Assert.False(input.IsReleased(EntityActionIntent.Primary));

                input.BeginFrame();
                input.SetAction(EntityActionIntent.Primary, true);
                Assert.False(input.IsPressed(EntityActionIntent.Primary));
                Assert.True(input.IsHeld(EntityActionIntent.Primary));

                input.BeginFrame();
                input.SetAction(EntityActionIntent.Primary, false);
                Assert.False(input.IsHeld(EntityActionIntent.Primary));
                Assert.True(input.IsReleased(EntityActionIntent.Primary));
        }

        /// <summary>
        /// Verifies tile collision slides along blocking walls, steps up allowed elevations, and honors custom blockers and map bounds.
        /// </summary>
        [Fact]
        public void TileCollider_SlidesAlongHighWallAndStepsUpWithinLimit()
        {
                var map = new TileMap(width: 6, height: 6, tileSize: 16, elevationStep: 8);
                for (int y = 0; y < 6; ++y)
                {
                        for (int x = 0; x < 6; ++x)
                        {
                                map.SetTile(x, y, id: 1, z: 0);
                        }
                }

                map.SetTile(2, 1, id: 2, z: 3);
                map.SetTile(1, 2, id: 2, z: 1);
                map.SetTile(1, 3, id: 2, z: 2);

                EntitySystem.RegisterBlueprint("walker");
                Entity entity = EntitySystem.Spawn("walker", new Vector2(18f, 18f));
                var collider = entity.AddComponent(new TileColliderComponent(new Vector2(12f, 12f), maxStepUp: 1));

                TileMoveResult hitWall = collider.MoveAndCollide(entity, map, new Vector2(8f, 4f));
                Assert.True(hitWall.HitX);
                Assert.False(hitWall.HitY);
                Assert.Equal(20f, entity.Position.X);
                Assert.Equal(22f, entity.Position.Y);

                TileMoveResult steppedOne = collider.MoveAndCollide(entity, map, new Vector2(0f, 14f));
                Assert.False(steppedOne.HitY);
                Assert.Equal(1, collider.CurrentElevation);

                TileMoveResult steppedTwo = collider.MoveAndCollide(entity, map, new Vector2(0f, 16f));
                Assert.False(steppedTwo.HitY);
                Assert.Equal(2, collider.CurrentElevation);

                collider.CustomTileBlocked = (tile, _) => tile.Id == 9;
                map.SetTile(0, 3, id: 9, z: 2);
                TileMoveResult hitCustom = collider.MoveAndCollide(entity, map, new Vector2(-50f, 0f));
                Assert.True(hitCustom.HitX);
                Assert.Equal(16f, entity.Position.X);

                collider.CustomTileBlocked = null;
                map.SetTile(0, 3, id: 1, z: 2);
                TileMoveResult hitBounds = collider.MoveAndCollide(entity, map, new Vector2(-50f, 0f));
                Assert.True(hitBounds.HitX);
                Assert.Equal(0f, entity.Position.X);
        }

        /// <summary>
        /// Verifies enabling void-tile blocking prevents movement into zero-ID tiles.
        /// </summary>
        [Fact]
        public void TileCollider_BlockVoidTiles_BlocksZeroIdTiles()
        {
                var map = new TileMap(width: 4, height: 4, tileSize: 16);
                map.SetTile(0, 0, id: 1, z: 0);

                EntitySystem.RegisterBlueprint("walker");
                Entity entity = EntitySystem.Spawn("walker", new Vector2(2f, 2f));
                var collider = entity.AddComponent(new TileColliderComponent(new Vector2(10f, 10f))
                {
                        BlockVoidTiles = true,
                });

                TileMoveResult result = collider.MoveAndCollide(entity, map, new Vector2(10f, 0f));
                Assert.True(result.HitX);
                Assert.Equal(6f, entity.Position.X);
        }

        /// <summary>
        /// Verifies layer and mask filtering, overlap collection, separation calculation, and disabled-collider behavior.
        /// </summary>
        [Fact]
        public void Collider_CollectsLayerFilteredOverlapsAndComputesSeparation()
        {
                EntitySystem.RegisterBlueprint("box");
                Entity player = EntitySystem.Spawn("box", new Vector2(10f, 10f));
                Entity enemy = EntitySystem.Spawn("box", new Vector2(22f, 14f));
                Entity ally = EntitySystem.Spawn("box", new Vector2(12f, 12f));

                var playerCol = player.AddComponent(new ColliderComponent(new Vector2(16f, 16f), layer: 1u, mask: 2u));
                enemy.AddComponent(new ColliderComponent(new Vector2(16f, 16f), layer: 2u, mask: 1u));
                ally.AddComponent(new ColliderComponent(new Vector2(16f, 16f), layer: 4u, mask: 1u));

                var overlaps = new List<Entity>();
                int count = playerCol.CollectOverlaps(player, overlaps);

                Assert.Equal(1, count);
                Assert.Same(enemy, overlaps[0]);
                Assert.True(playerCol.TryGetSeparation(player, enemy, out Vector2 separation));
                Assert.Equal(new Vector2(-4f, 0f), separation);
                Assert.Same(enemy, playerCol.FindFirstOverlap(player));

                playerCol.Enabled = false;
                Assert.Null(playerCol.FindFirstOverlap(player));
                Assert.Equal(0, playerCol.CollectOverlaps(player, overlaps));
        }

        /// <summary>
        /// Verifies team filtering, hit ID deduplication, invulnerability windows, healing, death, and tracked-hit rollover.
        /// </summary>
        [Fact]
        public void Health_DeduplicatesHitsEnforcesTeamsAndInvulnerability()
        {
                var health = new HealthComponent(maxHealth: 100, team: 2, defaultInvulnerabilityDuration: 0f);

                DamageResult friendly = health.TryApplyDamage(new DamagePacket(25, SourceTeam: 2, HitId: 10));
                Assert.False(friendly.Applied);
                Assert.Equal(100, health.CurrentHealth);

                DamageResult firstHit = health.TryApplyDamage(new DamagePacket(30, SourceTeam: 1, HitId: 11, Knockback: new Vector2(5f, 0f)));
                Assert.True(firstHit.Applied);
                Assert.Equal(70, health.CurrentHealth);
                Assert.Equal(new Vector2(5f, 0f), firstHit.Knockback);

                DamageResult duplicateHit = health.TryApplyDamage(new DamagePacket(30, SourceTeam: 1, HitId: 11));
                Assert.False(duplicateHit.Applied);
                Assert.Equal(70, health.CurrentHealth);

                DamageResult invulnTrigger = health.TryApplyDamage(new DamagePacket(20, SourceTeam: 1, HitId: 12, InvulnerabilityDuration: 0.5f));
                Assert.True(invulnTrigger.Applied);
                Assert.Equal(50, health.CurrentHealth);
                Assert.True(health.IsInvulnerable);

                DamageResult blockedByInvuln = health.TryApplyDamage(new DamagePacket(20, SourceTeam: 1, HitId: 13));
                Assert.False(blockedByInvuln.Applied);

                health.Tick(0.6f);
                Assert.False(health.IsInvulnerable);

                Assert.Equal(15, health.Heal(15));
                Assert.Equal(65, health.CurrentHealth);

                DamageResult lethal = health.TryApplyDamage(new DamagePacket(100, SourceTeam: 1, HitId: 14));
                Assert.True(lethal.Applied);
                Assert.True(lethal.Fatal);
                Assert.Equal(65, lethal.AppliedAmount);
                Assert.False(health.IsAlive);
                Assert.Equal(0, health.Heal(10));

                health.ResetHealth();
                Assert.True(health.IsAlive);
                Assert.Equal(100, health.CurrentHealth);
                Assert.True(health.TryApplyDamage(new DamagePacket(10, SourceTeam: 1, HitId: 11)).Applied);

                for (int i = 0; i < HealthComponent.MaxTrackedHits; ++i)
                {
                        Assert.True(health.TryApplyDamage(new DamagePacket(1, SourceTeam: 1, HitId: 100 + i)).Applied);
                }

                Assert.False(health.TryApplyDamage(new DamagePacket(1, SourceTeam: 1, HitId: 100 + HealthComponent.MaxTrackedHits - 1)).Applied);
                Assert.True(health.TryApplyDamage(new DamagePacket(1, SourceTeam: 1, HitId: 11)).Applied);
        }
}
