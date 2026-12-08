#nullable enable

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using StarBreaker.Input;
using StarBreaker.UI;
using Xunit;

namespace StarBreaker.Tests.Integration;

[Collection("StaticSystems")]
public sealed class HeadlessFrameIntegrationTests
{
        public HeadlessFrameIntegrationTests()
        {
                InputSystem.Shutdown();
                InputSystem.Reset();
                EntitySystem.EntityLength = 8;
        }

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

                EntitySystem.Entities[0] = new Entity
                {
                        id = 1,
                        active = true,
                        entity_Pos = new Vector2(100, 100),
                };
                EntitySystem.SetBehavior(
                        0,
                        (ref Entity entity) =>
                        {
                                if (!InputSystem.UiCapturedKeyboard && InputSystem.IsKeyDown(Keys.D))
                                {
                                        entity.entity_Pos.X += 10f;
                                }

                                if (
                                        !InputSystem.UiCapturedMouse
                                        && InputSystem.IsMousePressed(MouseButton.Left)
                                        && InputSystem.Pointer is Point pointer
                                )
                                {
                                        entity.entity_Pos = new Vector2(pointer.X, pointer.Y);
                                }
                        }
                );

                InputSystem.Update(
                        true,
                        viewport,
                        new KeyboardState(),
                        new MouseState(40, 30, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released)
                );
                ui.Update();
                EntitySystem.Update();

                InputSystem.Update(
                        true,
                        viewport,
                        new KeyboardState(),
                        new MouseState(40, 30, 0, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released)
                );
                ui.Update();
                EntitySystem.Update();

                Assert.True(InputSystem.UiCapturedMouse);
                Assert.True(InputSystem.UiCapturedKeyboard);
                Assert.Equal(new Vector2(100, 100), EntitySystem.Entities[0].entity_Pos);

                InputSystem.OnTextInput('k');
                InputSystem.Update(
                        true,
                        viewport,
                        new KeyboardState(Keys.D),
                        new MouseState(40, 30, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released)
                );
                ui.Update();
                EntitySystem.Update();

                Assert.Equal("k", typedText);
                Assert.Equal(new Vector2(100, 100), EntitySystem.Entities[0].entity_Pos);

                InputSystem.Update(
                        true,
                        viewport,
                        new KeyboardState(Keys.Escape),
                        new MouseState(300, 250, 0, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released)
                );
                ui.Update();
                EntitySystem.Update();

                Assert.False(InputSystem.UiCapturedMouse);
                Assert.False(InputSystem.UiCapturedKeyboard);
                Assert.Equal(new Vector2(300, 250), EntitySystem.Entities[0].entity_Pos);
        }
}
