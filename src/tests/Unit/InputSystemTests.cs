#nullable enable

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using StarBreaker.Input;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// Unit tests for keyboard, pointer, and text input tracking in InputSystem.
/// </summary>
[Collection("StaticSystems")]
public sealed class InputSystemTests
{
        /// <summary>
        /// Expected character sequence buffered during text input tests.
        /// </summary>
        public static readonly char[] ExpectedBufferedChars = ['a', 'b'];

        /// <summary>
        /// Resets InputSystem state before each test.
        /// </summary>
        public InputSystemTests()
        {
                InputSystem.Shutdown();
                InputSystem.Reset();
        }

        /// <summary>
        /// Verifies key down, pressed, and released edge transitions across updates.
        /// </summary>
        [Fact]
        public void Update_TracksKeyTransitionsAcrossFrames()
        {
                var viewport = new Rectangle(0, 0, 800, 600);
                var mouse = new MouseState();

                InputSystem.Update(true, viewport, new KeyboardState(Keys.A), mouse);
                Assert.True(InputSystem.IsKeyDown(Keys.A));
                Assert.True(InputSystem.IsKeyPressed(Keys.A));
                Assert.False(InputSystem.IsKeyReleased(Keys.A));

                InputSystem.Update(true, viewport, new KeyboardState(Keys.A), mouse);
                Assert.True(InputSystem.IsKeyDown(Keys.A));
                Assert.False(InputSystem.IsKeyPressed(Keys.A));

                InputSystem.Update(true, viewport, new KeyboardState(), mouse);
                Assert.False(InputSystem.IsKeyDown(Keys.A));
                Assert.True(InputSystem.IsKeyReleased(Keys.A));
        }

        /// <summary>
        /// Verifies pointer viewport containment, mouse and scroll deltas, and button edge transitions.
        /// </summary>
        [Fact]
        public void Update_TracksPointerViewportAndMouseDeltas()
        {
                var viewport = new Rectangle(0, 0, 100, 100);

                InputSystem.Update(
                        true,
                        viewport,
                        new KeyboardState(),
                        new MouseState(10, 20, 120, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released)
                );

                Assert.Equal(new Point(10, 20), InputSystem.Pointer);
                Assert.Equal(Point.Zero, InputSystem.MouseDelta);
                Assert.Equal(0, InputSystem.ScrollDelta);
                Assert.False(InputSystem.IsMousePressed(MouseButton.Left));

                InputSystem.Update(
                        true,
                        viewport,
                        new KeyboardState(),
                        new MouseState(10, 20, 120, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released)
                );
                Assert.True(InputSystem.IsMousePressed(MouseButton.Left));

                InputSystem.Update(
                        true,
                        viewport,
                        new KeyboardState(),
                        new MouseState(150, 45, 240, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released)
                );

                Assert.Null(InputSystem.Pointer);
                Assert.Equal(new Point(140, 25), InputSystem.MouseDelta);
                Assert.Equal(120, InputSystem.ScrollDelta);
                Assert.True(InputSystem.IsMouseReleased(MouseButton.Left));
        }

        /// <summary>
        /// Verifies an inactive window clears pointer, keyboard, mouse, and IME composition state.
        /// </summary>
        [Fact]
        public void Update_WhenInactive_ClearsInputsAndComposition()
        {
                var viewport = new Rectangle(0, 0, 200, 200);
                InputSystem.BeginTextInput();
                InputSystem.OnTextInput('x');
                InputSystem.OnTextEditing("ni", 0, 2);

                InputSystem.Update(
                        false,
                        viewport,
                        new KeyboardState(Keys.W),
                        new MouseState(50, 50, 0, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released)
                );

                Assert.False(InputSystem.IsWindowActive);
                Assert.Null(InputSystem.Pointer);
                Assert.False(InputSystem.IsKeyDown(Keys.W));
                Assert.False(InputSystem.IsMouseDown(MouseButton.Left));
                Assert.Empty(InputSystem.TextInput);
                Assert.Equal(string.Empty, InputSystem.CompositionText);
                InputSystem.EndTextInput();
        }

        /// <summary>
        /// Verifies text input characters and IME composition buffer only while text input is active.
        /// </summary>
        [Fact]
        public void BeginTextInput_BuffersCharactersUntilNextActiveUpdate()
        {
                var viewport = new Rectangle(0, 0, 200, 200);
                InputSystem.OnTextInput('z');
                Assert.Empty(InputSystem.PendingTextInput);

                InputSystem.BeginTextInput(new Rectangle(10, 10, 100, 24));
                InputSystem.OnTextInput('a');
                InputSystem.OnTextInput('b');
                InputSystem.OnTextEditing("abc", 1, 2);

                InputSystem.Update(true, viewport, new KeyboardState(), new MouseState());

                Assert.Equal(ExpectedBufferedChars, InputSystem.TextInput);
                Assert.Equal("abc", InputSystem.CompositionText);
                Assert.Equal(1, InputSystem.CompositionStart);
                Assert.Equal(2, InputSystem.CompositionLength);

                InputSystem.Update(true, viewport, new KeyboardState(), new MouseState());
                Assert.Empty(InputSystem.TextInput);

                InputSystem.EndTextInput();
                Assert.False(InputSystem.IsTextInputActive);
                Assert.Equal(string.Empty, InputSystem.CompositionText);
        }
}
