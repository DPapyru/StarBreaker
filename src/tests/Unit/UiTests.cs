#nullable enable

using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using StarBreaker.Input;
using StarBreaker.UI;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证 UiView 与 UiControls 悬停、点击、焦点与文本输入行为的单元测试。
/// </summary>
[Collection("StaticSystems")]
public sealed class UiTests
{
        /// <summary>
        /// UI 帧更新测试共用的视口范围。
        /// </summary>
        public static readonly Rectangle Viewport = new(0, 0, 400, 300);

        /// <summary>
        /// 在每个测试前重置 InputSystem 状态。
        /// </summary>
        public UiTests()
        {
                InputSystem.Shutdown();
                InputSystem.Reset();
        }

        /// <summary>
        /// 验证嵌套按钮在移入和移出时触发悬停回调，且仅在同一控件内释放时触发点击。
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
        /// 验证输入框捕获键盘焦点、处理字符与退格输入，并在按下 Escape 或点击外部区域时失焦。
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
        /// 验证控制字符会被忽略，且空缓冲区执行退格时不会触发变更通知。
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
