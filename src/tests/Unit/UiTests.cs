#nullable enable

using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using StarBreaker.Input;
using StarBreaker.UI;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// Unit tests for UiView and UiControls hover, click, focus, and text input behavior.
/// </summary>
[Collection("StaticSystems")]
public sealed class UiTests
{
        /// <summary>
        /// Shared viewport bounds used across UI frame updates.
        /// </summary>
        public static readonly Rectangle Viewport = new(0, 0, 400, 300);

        /// <summary>
        /// Resets InputSystem state before each test.
        /// </summary>
        public UiTests()
        {
                InputSystem.Shutdown();
                InputSystem.Reset();
        }

        /// <summary>
        /// Verifies nested button hover callbacks fire on enter and leave and clicks trigger only on same-element release.
        /// </summary>
        [Fact]
        public void NestedButton_TriggersHoverAndClickOnlyWhenReleasedOnSameElement()
        {
                var clicks = 0;
                var enters = 0;
                var leaves = 0;

                var view = new UiView(
                        UiControls.Panel(
                                null!,
                                new Rectangle(10, 20, 200, 150),
                                Color.Black,
                                new UiView.Element(
                                        (_, _) => { },
                                        point => new Rectangle(0, 0, 40, 20).Contains(point),
                                        OnClick: () => clicks++,
                                        OnMouseEnter: () => enters++,
                                        OnMouseLeave: () => leaves++,
                                        Offset: new Point(5, 10)
                                )
                        )
                );

                StepFrame(view, 20, 35, ButtonState.Released);
                Assert.Equal(1, enters);
                Assert.True(InputSystem.UiCapturedMouse);

                StepFrame(view, 20, 35, ButtonState.Pressed);
                StepFrame(view, 200, 200, ButtonState.Pressed);
                Assert.Equal(1, leaves);

                StepFrame(view, 200, 200, ButtonState.Released);
                Assert.Equal(0, clicks);

                StepFrame(view, 20, 35, ButtonState.Pressed);
                StepFrame(view, 20, 35, ButtonState.Released);
                Assert.Equal(1, clicks);
        }

        /// <summary>
        /// Verifies input fields capture keyboard focus, apply text and backspace input, and unfocus on Escape or outside clicks.
        /// </summary>
        [Fact]
        public void InputField_CapturesFocusTextInputAndReleasesOnEscape()
        {
                string? latestText = null;
                var view = new UiView(
                        UiControls.Panel(
                                null!,
                                new Rectangle(10, 10, 220, 60),
                                Color.Black,
                                UiControls.InputField(
                                        null!,
                                        new Rectangle(5, 5, 100, 30),
                                        text => latestText = text
                                )
                        )
                );

                StepFrame(view, 25, 25, ButtonState.Released);
                StepFrame(view, 25, 25, ButtonState.Pressed);
                Assert.True(InputSystem.IsTextInputActive);
                Assert.True(InputSystem.UiCapturedKeyboard);

                InputSystem.OnTextInput('H');
                InputSystem.OnTextInput('i');
                StepFrame(view, 25, 25, ButtonState.Released);
                Assert.Equal("Hi", latestText);

                InputSystem.OnTextInput('\b');
                StepFrame(view, 25, 25, ButtonState.Released);
                Assert.Equal("H", latestText);

                InputSystem.Update(
                        true,
                        Viewport,
                        new KeyboardState(Keys.Escape),
                        new MouseState(25, 25, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released)
                );
                view.Update();
                Assert.False(InputSystem.IsTextInputActive);

                StepFrame(view, 350, 250, ButtonState.Released);
                Assert.False(InputSystem.UiCapturedKeyboard);
        }

        /// <summary>
        /// Verifies control characters are ignored and backspace on an empty buffer emits no change notification.
        /// </summary>
        [Fact]
        public void ApplyTextInput_IgnoresControlCharsAndHandlesEmptyBackspace()
        {
                var buffer = new StringBuilder();
                var notifications = 0;

                UiControls.ApplyTextInput(buffer, '\b', _ => notifications++);
                UiControls.ApplyTextInput(buffer, '\n', _ => notifications++);
                Assert.Equal(0, notifications);
                Assert.Equal(string.Empty, buffer.ToString());

                UiControls.ApplyTextInput(buffer, 'A', _ => notifications++);
                Assert.Equal(1, notifications);
                Assert.Equal("A", buffer.ToString());
        }

        private static void StepFrame(UiView view, int x, int y, ButtonState left)
        {
                InputSystem.Update(
                        true,
                        Viewport,
                        new KeyboardState(),
                        new MouseState(x, y, 0, left, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released)
                );
                view.Update();
        }
}
