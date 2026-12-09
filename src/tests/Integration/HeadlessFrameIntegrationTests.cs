#nullable enable

using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using StarBreaker.Entities;
using StarBreaker.Entities.Components;
using StarBreaker.Input;
using StarBreaker.Tiles;
using StarBreaker.UI;
using Xunit;

namespace StarBreaker.Tests.Integration;

/// <summary>
/// Headless frame-loop integration tests verifying UI, input, tilemap, entity, and component interactions.
/// </summary>
[Collection("StaticSystems")]
public sealed class HeadlessFrameIntegrationTests
{
        /// <summary>
        /// Resets static input and entity systems before each integration test.
        /// </summary>
        public HeadlessFrameIntegrationTests()
        {
                InputSystem.Shutdown();
                InputSystem.Reset();
                EntitySystem.Initialize(8, clearBlueprints: true);
        }

        /// <summary>
        /// Verifies UI input capture blocks entity keyboard and pointer movement until UI focus is released.
        /// </summary>
        [Fact]
        public void FrameLoop_UiCaptureBlocksEntityKeyboardAndMouseMovement()
        {
                var viewport = new Rectangle(0, 0, 800, 600);
                var typedText = string.Empty;
                var ui = new UiView(
                        UiControls.InputField(
                                null!,
                                new Rectangle(20, 20, 180, 32),
                                text => typedText = text
                        )
                );

                EntitySystem.RegisterBlueprint(
                        "demo",
                        onUpdate: (entity, dt) =>
                        {
                                if (!InputSystem.UiCapturedKeyboard && InputSystem.IsKeyDown(Keys.D))
                                {
                                        entity.Position.X += 600f * dt;
                                }

                                if (
                                        !InputSystem.UiCapturedMouse
                                        && InputSystem.IsMousePressed(MouseButton.Left)
                                        && InputSystem.Pointer is Point pointer
                                )
                                {
                                        entity.Position = new Vector2(pointer.X, pointer.Y);
                                }
                        }
                );

                Entity entity = EntitySystem.Spawn("demo", new Vector2(100, 100));

                InputSystem.Update(
                        true,
                        viewport,
                        new KeyboardState(),
                        new MouseState(40, 30, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released)
                );
                ui.Update();
                EntitySystem.Update(1f / 60f);

                InputSystem.Update(
                        true,
                        viewport,
                        new KeyboardState(),
                        new MouseState(40, 30, 0, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released)
                );
                ui.Update();
                EntitySystem.Update(1f / 60f);

                Assert.True(InputSystem.UiCapturedMouse);
                Assert.True(InputSystem.UiCapturedKeyboard);
                Assert.Equal(new Vector2(100, 100), entity.Position);

                InputSystem.OnTextInput('k');
                InputSystem.Update(
                        true,
                        viewport,
                        new KeyboardState(Keys.D),
                        new MouseState(40, 30, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released)
                );
                ui.Update();
                EntitySystem.Update(1f / 60f);

                Assert.Equal("k", typedText);
                Assert.Equal(new Vector2(100, 100), entity.Position);

                InputSystem.Update(
                        true,
                        viewport,
                        new KeyboardState(Keys.Escape),
                        new MouseState(300, 250, 0, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released)
                );
                ui.Update();
                EntitySystem.Update(1f / 60f);

                Assert.False(InputSystem.UiCapturedMouse);
                Assert.False(InputSystem.UiCapturedKeyboard);
                Assert.Equal(new Vector2(300, 250), entity.Position);
        }

        /// <summary>
        /// Verifies entity input, tile collision, hitbox overlap, damage, and deferred despawn work together across updates.
        /// </summary>
        [Fact]
        public void EntityPipeline_InputMovementTileCollisionAttackAndDespawnWorkTogether()
        {
                var map = new TileMap(width: 8, height: 8, tileSize: 16, elevationStep: 8);
                for (int y = 0; y < 8; ++y)
                {
                        for (int x = 0; x < 8; ++x)
                        {
                                map.SetTile(x, y, id: 1, z: 0);
                        }
                }

                var hits = new List<Entity>();

                EntitySystem.RegisterBlueprint(
                        "fighter",
                        onSpawn: entity =>
                        {
                                entity.AddComponent(new EntityInputComponent());
                                entity.AddComponent(new TileColliderComponent(new Vector2(14f, 14f)));
                                entity.AddComponent(new ColliderComponent(new Vector2(14f, 14f), layer: 1u, mask: 2u));
                                entity.AddComponent(new HealthComponent(maxHealth: 50, team: 1));
                        },
                        onUpdate: (entity, dt) =>
                        {
                                EntityInputComponent input = entity.GetComponent<EntityInputComponent>();
                                TileColliderComponent tileCollider = entity.GetComponent<TileColliderComponent>();
                                tileCollider.MoveAndCollide(entity, map, input.MoveIntent * 120f * dt);

                                if (input.IsPressed(EntityActionIntent.Primary))
                                {
                                        EntitySystem.Spawn(
                                                "slash",
                                                entity.Position + new Vector2(10f, 0f),
                                                slash => slash.GetComponent<ColliderComponent>().CollectOverlaps(slash, hits)
                                        );
                                }
                        }
                );

                EntitySystem.RegisterBlueprint(
                        "slash",
                        onSpawn: entity => entity.AddComponent(new ColliderComponent(new Vector2(20f, 16f), layer: 8u, mask: 2u, isTrigger: true)),
                        onUpdate: (entity, _) =>
                        {
                                ColliderComponent hitbox = entity.GetComponent<ColliderComponent>();
                                if (hitbox.CollectOverlaps(entity, hits) > 0)
                                {
                                        for (int i = 0; i < hits.Count; ++i)
                                        {
                                                if (hits[i].TryGetComponent(out HealthComponent? hp))
                                                {
                                                        DamageResult result = hp.TryApplyDamage(new DamagePacket(50, SourceTeam: 1, HitId: entity.InstanceId));
                                                        if (result.Applied && result.Fatal)
                                                        {
                                                                EntitySystem.Despawn(hits[i]);
                                                        }
                                                }
                                        }
                                }

                                EntitySystem.Despawn(entity);
                        }
                );

                EntitySystem.RegisterBlueprint(
                        "dummy",
                        onSpawn: entity =>
                        {
                                entity.AddComponent(new ColliderComponent(new Vector2(16f, 16f), layer: 2u, mask: 0u));
                                entity.AddComponent(new HealthComponent(maxHealth: 40, team: 2));
                        }
                );

                Entity player = EntitySystem.Spawn("fighter", new Vector2(20f, 20f));
                Entity enemy = EntitySystem.Spawn("dummy", new Vector2(44f, 20f));
                EntityHandle enemyHandle = enemy.Handle;

                EntityInputComponent playerInput = player.GetComponent<EntityInputComponent>();
                playerInput.BeginFrame();
                playerInput.SetMoveIntent(new Vector2(1f, 0f));
                playerInput.SetAction(EntityActionIntent.Primary, true);

                EntitySystem.Update(0.1f);
                Assert.Equal(new Vector2(32f, 20f), player.Position);
                Assert.True(EntitySystem.IsAlive(enemyHandle));

                playerInput.BeginFrame();
                EntitySystem.Update(0.1f);
                Assert.False(EntitySystem.IsAlive(enemyHandle));
                Assert.Equal(1, EntitySystem.ActiveCount);
        }
}
