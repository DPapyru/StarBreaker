#nullable enable

using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using StarBreaker.Input;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证 InputSystem 键盘、指针与文本输入状态追踪的单元测试。
/// </summary>
[Collection("StaticSystems")]
public sealed class InputSystemTests
{
        /// <summary>
        /// 文本输入测试期间预期缓冲的字符序列。
        /// </summary>
        public static readonly char[] ExpectedBufferedChars = ['a', 'b'];

        /// <summary>
        /// 在每个测试前重置 InputSystem 状态。
        /// </summary>
        public InputSystemTests()
        {
                InputSystem.Shutdown();
                InputSystem.Reset();
        }

        /// <summary>
        /// 验证连续帧更新中按键按下、按住与释放的状态切换。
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
        /// 验证指针视口边界判定、鼠标位移与滚轮增量及按键边沿状态。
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
        /// 验证窗口失活时会清空指针、键鼠输入与输入法组合文本状态。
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
        /// 验证文本输入字符与输入法组合状态仅在启用文本输入后才会缓冲。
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

        /// <summary>
        /// 验证同 Tick 多步追帧时首步保留边沿与增量，后续子步保持按住态且不重复触发边沿、增量与文本输入，切至下一 Tick 后可准确检测释放与新按下边沿。
        /// </summary>
        [Fact]
        public void UpdateForTick_SameTickSubSteps_PreservesHeldWithoutRepeatingEdgesOrDeltas()
        {
                var viewport = new Rectangle(0, 0, 800, 600);
                var releasedMouse0 = new MouseState(10, 20, 100, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
                var pressedMouse1 = new MouseState(30, 50, 220, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
                var ignoredMouseMidTick = new MouseState(99, 99, 999, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
                var releasedMouse2 = new MouseState(45, 70, 340, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);

                InputSystem.UpdateForTick(0, true, viewport, new KeyboardState(), releasedMouse0);

                InputSystem.BeginTextInput();
                InputSystem.OnTextInput('a');
                InputSystem.OnTextInput('b');
                InputSystem.OnTextEditing("ni", 0, 2);

                InputSystem.UpdateForTick(1, true, viewport, new KeyboardState(Keys.A), pressedMouse1);
                Assert.Equal(1, InputSystem.TickUpdateCount);
                Assert.True(InputSystem.IsKeyDown(Keys.A));
                Assert.True(InputSystem.IsKeyPressed(Keys.A));
                Assert.False(InputSystem.IsKeyReleased(Keys.A));
                Assert.True(InputSystem.IsMouseDown(MouseButton.Left));
                Assert.True(InputSystem.IsMousePressed(MouseButton.Left));
                Assert.False(InputSystem.IsMouseReleased(MouseButton.Left));
                Assert.Equal(new Point(30, 50), InputSystem.Pointer);
                Assert.Equal(new Point(20, 30), InputSystem.MouseDelta);
                Assert.Equal(120, InputSystem.ScrollDelta);
                Assert.Equal(ExpectedBufferedChars, InputSystem.TextInput);
                Assert.Equal("ni", InputSystem.CompositionText);
                InputSystem.UiCapturedMouse = true;
                InputSystem.UiCapturedKeyboard = true;

                InputSystem.UpdateForTick(1, true, viewport);
                Assert.Equal(2, InputSystem.TickUpdateCount);
                Assert.True(InputSystem.IsKeyDown(Keys.A));
                Assert.False(InputSystem.IsKeyPressed(Keys.A));
                Assert.False(InputSystem.IsKeyReleased(Keys.A));
                Assert.True(InputSystem.IsMouseDown(MouseButton.Left));
                Assert.False(InputSystem.IsMousePressed(MouseButton.Left));
                Assert.False(InputSystem.IsMouseReleased(MouseButton.Left));
                Assert.Equal(new Point(30, 50), InputSystem.Pointer);
                Assert.Equal(Point.Zero, InputSystem.MouseDelta);
                Assert.Equal(0, InputSystem.ScrollDelta);
                Assert.Empty(InputSystem.TextInput);
                Assert.Equal("ni", InputSystem.CompositionText);
                Assert.False(InputSystem.UiCapturedMouse);
                Assert.False(InputSystem.UiCapturedKeyboard);

                InputSystem.UpdateForTick(1, true, viewport, new KeyboardState(), ignoredMouseMidTick);
                Assert.Equal(3, InputSystem.TickUpdateCount);
                Assert.True(InputSystem.IsKeyDown(Keys.A));
                Assert.False(InputSystem.IsKeyPressed(Keys.A));
                Assert.False(InputSystem.IsKeyReleased(Keys.A));
                Assert.True(InputSystem.IsMouseDown(MouseButton.Left));
                Assert.False(InputSystem.IsMousePressed(MouseButton.Left));
                Assert.Equal(new Point(30, 50), InputSystem.Pointer);
                Assert.Equal(Point.Zero, InputSystem.MouseDelta);
                Assert.Equal(0, InputSystem.ScrollDelta);
                Assert.Empty(InputSystem.TextInput);

                InputSystem.OnTextInput('c');
                InputSystem.UpdateForTick(2, true, viewport, new KeyboardState(Keys.Space), releasedMouse2);
                Assert.Equal(1, InputSystem.TickUpdateCount);
                Assert.False(InputSystem.IsKeyDown(Keys.A));
                Assert.True(InputSystem.IsKeyReleased(Keys.A));
                Assert.True(InputSystem.IsKeyDown(Keys.Space));
                Assert.True(InputSystem.IsKeyPressed(Keys.Space));
                Assert.False(InputSystem.IsMouseDown(MouseButton.Left));
                Assert.True(InputSystem.IsMouseReleased(MouseButton.Left));
                Assert.Equal(new Point(45, 70), InputSystem.Pointer);
                Assert.Equal(new Point(15, 20), InputSystem.MouseDelta);
                Assert.Equal(120, InputSystem.ScrollDelta);
                Assert.Equal('c', Assert.Single(InputSystem.TextInput));

                InputSystem.UpdateForTick(2, true, viewport);
                Assert.Equal(2, InputSystem.TickUpdateCount);
                Assert.False(InputSystem.IsKeyReleased(Keys.A));
                Assert.False(InputSystem.IsMouseReleased(MouseButton.Left));
                Assert.True(InputSystem.IsKeyDown(Keys.Space));
                Assert.False(InputSystem.IsKeyPressed(Keys.Space));
                Assert.Empty(InputSystem.TextInput);

                InputSystem.EndTextInput();
        }

        /// <summary>
        /// 验证 BeginTick、同 Tick 窗口失活子步与 Reset 对渲染周期计数和状态清理的语义。
        /// </summary>
        [Fact]
        public void BeginTick_AndReset_ManageTickLifecycleAndInactiveSubSteps()
        {
                var viewport = new Rectangle(0, 0, 400, 300);
                var pressedMouse = new MouseState(40, 60, 0, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);

                InputSystem.BeginTextInput();
                InputSystem.OnTextEditing("abc", 0, 3);
                InputSystem.UpdateForTick(InputSystem.CurrentTickId, true, viewport, new KeyboardState(Keys.W), pressedMouse);
                Assert.True(InputSystem.HasActiveTickId);
                Assert.Equal(0, InputSystem.CurrentTickId);
                Assert.Equal(1, InputSystem.TickUpdateCount);
                Assert.True(InputSystem.IsKeyPressed(Keys.W));

                InputSystem.UpdateForTick(InputSystem.CurrentTickId, false, viewport);
                Assert.Equal(2, InputSystem.TickUpdateCount);
                Assert.False(InputSystem.IsWindowActive);
                Assert.Null(InputSystem.Pointer);
                Assert.False(InputSystem.IsKeyDown(Keys.W));
                Assert.False(InputSystem.IsMouseDown(MouseButton.Left));
                Assert.True(InputSystem.IsKeyReleased(Keys.W));
                Assert.True(InputSystem.IsMouseReleased(MouseButton.Left));
                Assert.Equal(string.Empty, InputSystem.CompositionText);

                InputSystem.UpdateForTick(InputSystem.CurrentTickId, false, viewport);
                Assert.Equal(3, InputSystem.TickUpdateCount);
                Assert.False(InputSystem.IsKeyReleased(Keys.W));
                Assert.False(InputSystem.IsMouseReleased(MouseButton.Left));

                InputSystem.BeginTick();
                Assert.Equal(1, InputSystem.CurrentTickId);
                Assert.False(InputSystem.HasActiveTickId);
                Assert.Equal(0, InputSystem.TickUpdateCount);

                InputSystem.UpdateForTick(InputSystem.CurrentTickId, true, viewport, new KeyboardState(Keys.W), pressedMouse);
                Assert.True(InputSystem.IsKeyPressed(Keys.W));
                Assert.True(InputSystem.IsMousePressed(MouseButton.Left));

                InputSystem.Reset();
                Assert.Equal(0, InputSystem.CurrentTickId);
                Assert.False(InputSystem.HasActiveTickId);
                Assert.Equal(0, InputSystem.TickUpdateCount);
                InputSystem.EndTextInput();
        }
}
