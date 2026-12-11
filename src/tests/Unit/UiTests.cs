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

        /// <summary>
        /// 验证动态文本标签与带文字按钮在字体为空或未就绪时可安全绘制与更新且不阻塞标签区域鼠标事件。
        /// </summary>
        [Fact]
        public void Label_AndTextButton_WithNullOrUnreadyFontRenderer_DrawAndUpdateSafely()
        {
                var clicks = 0;
                var staticClicks = 0;
                var dynamicLabel = "FPS: 60";
                var dynamicButton = "Jump: Space";
                using var unreadyFont = new SystemFontRenderer();

                var view = new UiView(
                        UiControls.Panel(
                                null!,
                                new Rectangle(10, 10, 300, 160),
                                Color.Black,
                                UiControls.Label(
                                        null,
                                        new Rectangle(10, 10, 140, 24),
                                        Color.White,
                                        () => dynamicLabel
                                ),
                                UiControls.Label(
                                        unreadyFont,
                                        new Rectangle(10, 40, 140, 24),
                                        Color.Yellow,
                                        "Static Label",
                                        centered: true
                                ),
                                UiControls.Button(
                                        null,
                                        new Rectangle(10, 72, 140, 32),
                                        Color.SteelBlue,
                                        () => clicks++,
                                        null,
                                        () => dynamicButton
                                ),
                                UiControls.Button(
                                        null,
                                        new Rectangle(10, 112, 140, 32),
                                        Color.SlateGray,
                                        () => staticClicks++,
                                        unreadyFont,
                                        "Reset",
                                        Color.White
                                )
                        )
                );

                dynamicLabel = "FPS: 30";
                dynamicButton = "Jump: J";
                view.Draw(null!);
                UiControls.DrawLabelText(null, new Rectangle(0, 0, 100, 20), unreadyFont, () => dynamicLabel, Color.White, SystemFontRenderer.DefaultFontSize, false);

                StepFrame(view, 30, 25, ButtonState.Released);
                StepFrame(view, 30, 25, ButtonState.Pressed);
                StepFrame(view, 30, 25, ButtonState.Released);
                Assert.False(InputSystem.UiCapturedMouse);
                Assert.Equal(0, clicks);

                StepFrame(view, 40, 90, ButtonState.Pressed);
                Assert.True(InputSystem.UiCapturedMouse);
                StepFrame(view, 40, 90, ButtonState.Released);
                Assert.Equal(1, clicks);

                StepFrame(view, 40, 130, ButtonState.Pressed);
                StepFrame(view, 40, 130, ButtonState.Released);
                Assert.Equal(1, staticClicks);
        }

        /// <summary>
        /// 验证文本位置计算支持水平居中与左对齐垂直居中两种布局模式。
        /// </summary>
        [Fact]
        public void CalculateTextPosition_AlignsCenteredAndLeftEdgeVerticallyCentered()
        {
                var bounds = new Rectangle(20, 40, 200, 40);
                var textSize = new Vector2(80f, 20f);

                Assert.Equal(
                        new Vector2(80f, 50f),
                        UiControls.CalculateTextPosition(bounds, textSize, centered: true)
                );
                Assert.Equal(
                        new Vector2(20f, 50f),
                        UiControls.CalculateTextPosition(bounds, textSize, centered: false)
                );
        }

        /// <summary>
        /// 验证由按钮点击进入原始按键捕获时不消费当帧点击、退出文本输入焦点并正确捕获键盘按键。
        /// </summary>
        [Fact]
        public void RawInputCapture_EnteredFromButtonClick_ClearsTextFocusAndCapturesKey()
        {
                Keys? capturedKey = null;
                MouseButton? capturedMouse = null;
                var cancelled = 0;

                UiView view = null!;
                view = new UiView(
                        UiControls.InputField(null!, new Rectangle(10, 10, 120, 30)),
                        UiControls.Button(
                                null,
                                new Rectangle(10, 50, 120, 30),
                                Color.SteelBlue,
                                () => view.BeginRawInputCapture(
                                        key => capturedKey = key,
                                        mouse => capturedMouse = mouse,
                                        () => cancelled++
                                ),
                                null,
                                "Rebind"
                        )
                );

                StepFrame(view, 25, 25, ButtonState.Released);
                StepFrame(view, 25, 25, ButtonState.Pressed);
                StepFrame(view, 25, 25, ButtonState.Released);
                Assert.True(InputSystem.IsTextInputActive);

                StepFrame(view, 25, 65, ButtonState.Pressed);
                StepFrame(view, 25, 65, ButtonState.Released);

                Assert.True(view.IsCapturingRawInput);
                Assert.False(InputSystem.IsTextInputActive);
                Assert.True(InputSystem.UiCapturedKeyboard);
                Assert.True(InputSystem.UiCapturedMouse);
                Assert.Null(capturedKey);
                Assert.Null(capturedMouse);
                Assert.Equal(0, cancelled);

                StepFrame(view, 350, 250, ButtonState.Released, ButtonState.Released, Keys.J);
                Assert.False(view.IsCapturingRawInput);
                Assert.Equal(Keys.J, capturedKey);
                Assert.Null(capturedMouse);
                Assert.Equal(0, cancelled);
                Assert.True(InputSystem.UiCapturedKeyboard);
                Assert.True(InputSystem.UiCapturedMouse);

                StepFrame(view, 350, 250, ButtonState.Released);
                Assert.False(InputSystem.UiCapturedKeyboard);
                Assert.False(InputSystem.UiCapturedMouse);
        }

        /// <summary>
        /// 验证原始捕获模式忽略进入前已按住的按键，并可捕获左中右鼠标按键同时阻断底层按钮点击。
        /// </summary>
        [Fact]
        public void RawInputCapture_IgnoresHeldKeysAndCapturesMouseWithoutClickingUnderlyingButton()
        {
                Keys? capturedKey = null;
                MouseButton? capturedMouse = null;
                var otherClicks = 0;

                UiView view = null!;
                view = new UiView(
                        UiControls.Button(
                                null,
                                new Rectangle(10, 10, 100, 30),
                                Color.SteelBlue,
                                () => view.BeginRawInputCapture(
                                        key => capturedKey = key,
                                        mouse => capturedMouse = mouse
                                ),
                                null,
                                "Bind"
                        ),
                        UiControls.Button(
                                null,
                                new Rectangle(10, 50, 100, 30),
                                Color.SlateGray,
                                () => otherClicks++,
                                null,
                                "Other"
                        )
                );

                StepFrame(view, 30, 25, ButtonState.Released);
                StepFrame(view, 30, 25, ButtonState.Pressed, ButtonState.Released, Keys.Space);
                StepFrame(view, 30, 25, ButtonState.Released, ButtonState.Released, Keys.Space);
                Assert.True(view.IsCapturingRawInput);

                StepFrame(view, 30, 65, ButtonState.Released, ButtonState.Released, Keys.Space);
                Assert.True(view.IsCapturingRawInput);
                Assert.Null(capturedKey);

                StepFrame(view, 30, 65, ButtonState.Pressed);
                Assert.False(view.IsCapturingRawInput);
                Assert.Equal(MouseButton.Left, capturedMouse);
                Assert.Equal(0, otherClicks);
                Assert.True(InputSystem.UiCapturedMouse);
                Assert.True(InputSystem.UiCapturedKeyboard);

                StepFrame(view, 30, 65, ButtonState.Released);
                Assert.Equal(0, otherClicks);

                capturedMouse = null;
                StepFrame(view, 30, 25, ButtonState.Pressed);
                StepFrame(view, 30, 25, ButtonState.Released);
                StepFrame(view, 30, 65, ButtonState.Released, ButtonState.Pressed);
                Assert.False(view.IsCapturingRawInput);
                Assert.Equal(MouseButton.Right, capturedMouse);
                Assert.Equal(0, otherClicks);

                capturedMouse = null;
                StepFrame(view, 30, 25, ButtonState.Pressed);
                StepFrame(view, 30, 25, ButtonState.Released);
                StepFrameWithMiddleButton(view, 30, 65, ButtonState.Pressed);
                Assert.False(view.IsCapturingRawInput);
                Assert.Equal(MouseButton.Middle, capturedMouse);
                Assert.Equal(0, otherClicks);
        }

        /// <summary>
        /// 验证原始按键捕获可通过 Escape 键或显式取消接口退出并仅触发取消回调。
        /// </summary>
        [Fact]
        public void RawInputCapture_CancelledByEscapeOrCancelMethod_InvokesCancelWithoutBinding()
        {
                Keys? capturedKey = null;
                MouseButton? capturedMouse = null;
                var cancelled = 0;

                var view = new UiView();
                view.BeginRawInputCapture(
                        key => capturedKey = key,
                        mouse => capturedMouse = mouse,
                        () => cancelled++
                );

                StepFrame(view, 200, 200, ButtonState.Released, ButtonState.Released, Keys.Escape);
                Assert.False(view.IsCapturingRawInput);
                Assert.Equal(1, cancelled);
                Assert.Null(capturedKey);
                Assert.Null(capturedMouse);
                Assert.True(InputSystem.UiCapturedKeyboard);
                Assert.True(InputSystem.UiCapturedMouse);

                view.BeginRawInputCapture(
                        key => capturedKey = key,
                        mouse => capturedMouse = mouse,
                        () => cancelled++
                );
                view.CancelRawInputCapture();
                view.CancelRawInputCapture();
                Assert.False(view.IsCapturingRawInput);
                Assert.Equal(2, cancelled);
                Assert.Null(capturedKey);
                Assert.Null(capturedMouse);
        }

        private static void StepFrame(UiView view, int x, int y, ButtonState left)
        {
                StepFrame(view, x, y, left, ButtonState.Released);
        }

        private static void StepFrame(
                UiView view,
                int x,
                int y,
                ButtonState left,
                ButtonState right,
                params Keys[] keys
        )
        {
                InputSystem.Update(
                        true,
                        Viewport,
                        new KeyboardState(keys),
                        new MouseState(x, y, 0, left, ButtonState.Released, right, ButtonState.Released, ButtonState.Released)
                );
                view.Update();
        }

        private static void StepFrameWithMiddleButton(UiView view, int x, int y, ButtonState middle)
        {
                InputSystem.Update(
                        true,
                        Viewport,
                        new KeyboardState(),
                        new MouseState(x, y, 0, ButtonState.Released, middle, ButtonState.Released, ButtonState.Released, ButtonState.Released)
                );
                view.Update();
        }
}
