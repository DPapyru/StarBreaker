#nullable enable

using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using StarBreaker.Input;
using StarBreaker.States;
using StarBreaker.UI;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证启动菜单、设置菜单与 Loading 菜单视图在无头输入与布局下的交互及改键闭环的单元测试。
/// </summary>
[Collection("StaticSystems")]
public sealed class GameMenuViewsTests
{
        /// <summary>
        /// 在每个测试执行前重置静态 InputSystem 状态。
        /// </summary>
        public GameMenuViewsTests()
        {
                InputSystem.Shutdown();
                InputSystem.Reset();
        }

        /// <summary>
        /// 验证构造函数对必选参数执行非空校验，且各菜单视图在无像素纹理与空字体下可安全绘制与按状态查询。
        /// </summary>
        [Fact]
        public void Constructor_AndViewLookup_ValidateArgumentsAndHandleNullGraphicsSafely()
        {
                var settings = new GameSettings();
                var stateManager = new GameStateManager();

                Assert.Throws<ArgumentNullException>(() => new GameMenuViews(null, null, null!, stateManager, () => { }));
                Assert.Throws<ArgumentNullException>(() => new GameMenuViews(null, null, settings, null!, () => { }));
                Assert.Throws<ArgumentNullException>(() => new GameMenuViews(null, null, settings, stateManager, null!));

                var menus = new GameMenuViews(null, null, settings, stateManager, () => stateManager.StartLoading());

                Assert.Same(menus.StartupView, menus.GetView(GameScreenState.StartupMenu));
                Assert.Same(menus.SettingsView, menus.GetView(GameScreenState.Settings));
                Assert.Same(menus.LoadingView, menus.GetView(GameScreenState.Loading));
                Assert.Null(menus.GetView(GameScreenState.InGame));
                Assert.Null(menus.PendingRebindAction);

                menus.StartupView.Draw(null!);
                menus.SettingsView.Draw(null!);
                menus.LoadingView.Draw(null!);
                menus.DrawActiveView(null);

                Assert.True(stateManager.StartLoading());
                stateManager.UpdateLoading();
                Assert.Equal(GameScreenState.InGame, stateManager.CurrentState);
                menus.UpdateActiveView();
                menus.DrawActiveView(null);
        }

        /// <summary>
        /// 验证启动页、设置页与 Loading 页的全部控件边界均位于 800x480 默认视口与各自面板内且互不重叠。
        /// </summary>
        [Fact]
        public void Layouts_FitInsideDefaultViewportWithoutOverlappingControls()
        {
                Rectangle viewport = GameMenuViews.DefaultViewportBounds;

                Rectangle[] startupChildren =
                [
                        GameMenuViews.StartupTitleBounds,
                        GameMenuViews.StartupStartButtonBounds,
                        GameMenuViews.StartupSettingsButtonBounds,
                        GameMenuViews.StartupExitButtonBounds,
                ];
                AssertContainedAndNonOverlapping(viewport, GameMenuViews.StartupPanelBounds, startupChildren);

                Rectangle[] settingsChildren = new Rectangle[7 + GameSettings.AllActions.Length];
                settingsChildren[0] = GameMenuViews.SettingsTitleBounds;
                settingsChildren[1] = GameMenuViews.SettingsFpsButtonBounds;
                settingsChildren[2] = GameMenuViews.SettingsVSyncButtonBounds;
                settingsChildren[3] = GameMenuViews.SettingsFrameSkipButtonBounds;
                settingsChildren[4] = GameMenuViews.SettingsRebindStatusBounds;
                settingsChildren[5] = GameMenuViews.SettingsResetButtonBounds;
                settingsChildren[6] = GameMenuViews.SettingsBackButtonBounds;
                for (int i = 0; i < GameSettings.AllActions.Length; ++i)
                {
                        settingsChildren[7 + i] = GameMenuViews.GetKeybindButtonBounds(GameSettings.AllActions[i]);
                }

                Assert.Equal(8, GameSettings.AllActions.Length);
                AssertContainedAndNonOverlapping(viewport, GameMenuViews.SettingsPanelBounds, settingsChildren);
                Assert.True(GameMenuViews.SettingsPanelBounds.Contains(GameMenuViews.SettingsKeybindHeaderBounds));
                Assert.False(GameMenuViews.SettingsKeybindHeaderBounds.Intersects(GameMenuViews.SettingsTitleBounds));
                foreach (BindableAction action in GameSettings.AllActions)
                {
                        Rectangle buttonBounds = GameMenuViews.GetKeybindButtonBounds(action);
                        Assert.True(GameMenuViews.SettingsPanelBounds.Contains(buttonBounds));
                        Assert.True(buttonBounds.Bottom <= GameMenuViews.SettingsPanelBounds.Bottom);
                        Assert.False(GameMenuViews.SettingsKeybindHeaderBounds.Intersects(buttonBounds));
                }

                Rectangle[] loadingChildren =
                [
                        GameMenuViews.LoadingTitleBounds,
                        GameMenuViews.LoadingStepLabelBounds,
                        GameMenuViews.LoadingProgressBarBounds,
                ];
                AssertContainedAndNonOverlapping(viewport, GameMenuViews.LoadingPanelBounds, loadingChildren);
        }

        /// <summary>
        /// 验证启动菜单三个按钮分别触发开始加载、切换至设置界面以及请求退出游戏回调。
        /// </summary>
        [Fact]
        public void StartupView_Buttons_TriggerStartSettingsAndExitTransitions()
        {
                var startCalls = 0;
                var exitCalls = 0;
                var settings = new GameSettings();
                GameStateManager stateManager = null!;
                stateManager = new GameStateManager(onExitRequested: () => exitCalls++);

                var menus = new GameMenuViews(
                        null,
                        null,
                        settings,
                        stateManager,
                        onStartGame: () =>
                        {
                                startCalls++;
                                stateManager.StartLoading(new LoadingTask("Init", () => { }));
                        }
                );

                ClickAt(menus, GameMenuViews.StartupSettingsButtonBounds.Center);
                Assert.Equal(GameScreenState.Settings, stateManager.CurrentState);
                Assert.Equal(0, startCalls);
                Assert.Equal(0, exitCalls);

                ClickAt(menus, GameMenuViews.SettingsBackButtonBounds.Center);
                Assert.Equal(GameScreenState.StartupMenu, stateManager.CurrentState);

                ClickAt(menus, GameMenuViews.StartupExitButtonBounds.Center);
                Assert.Equal(1, exitCalls);
                Assert.Equal(GameScreenState.StartupMenu, stateManager.CurrentState);

                ClickAt(menus, GameMenuViews.StartupStartButtonBounds.Center);
                Assert.Equal(1, startCalls);
                Assert.Equal(GameScreenState.Loading, stateManager.CurrentState);
        }

        /// <summary>
        /// 验证设置菜单中的 FPS、VSync、跳帧开关、重置默认与返回按钮均同步修改配置并通知宿主回调。
        /// </summary>
        [Fact]
        public void SettingsView_ToggleButtonsResetAndBack_UpdateSettingsAndNotifyHost()
        {
                var settingsChangedCount = 0;
                var settings = new GameSettings();
                var stateManager = new GameStateManager();
                var menus = new GameMenuViews(
                        null,
                        null,
                        settings,
                        stateManager,
                        onStartGame: () => { },
                        onSettingsChanged: () => settingsChangedCount++
                );

                Assert.True(stateManager.OpenSettings());
                Assert.Equal("FPS: 60", menus.GetFpsButtonText());
                Assert.Equal("VSync: ON", menus.GetVSyncButtonText());
                Assert.Equal("FrameSkip: ON", menus.GetFrameSkipButtonText());

                ClickAt(menus, GameMenuViews.SettingsFpsButtonBounds.Center);
                Assert.Equal(30, settings.TargetFps);
                Assert.Equal("FPS: 30", menus.GetFpsButtonText());
                Assert.Equal(1, settingsChangedCount);

                ClickAt(menus, GameMenuViews.SettingsVSyncButtonBounds.Center);
                Assert.False(settings.VSyncEnabled);
                Assert.Equal("VSync: OFF", menus.GetVSyncButtonText());
                Assert.Equal(2, settingsChangedCount);

                ClickAt(menus, GameMenuViews.SettingsFrameSkipButtonBounds.Center);
                Assert.False(settings.FrameSkipEnabled);
                Assert.Equal("FrameSkip: OFF", menus.GetFrameSkipButtonText());
                Assert.Equal(3, settingsChangedCount);

                ClickAt(menus, GameMenuViews.SettingsFpsButtonBounds.Center);
                Assert.Equal(60, settings.TargetFps);
                Assert.Equal("FPS: 60", menus.GetFpsButtonText());
                Assert.Equal(4, settingsChangedCount);

                ClickAt(menus, GameMenuViews.SettingsResetButtonBounds.Center);
                Assert.Equal(60, settings.TargetFps);
                Assert.True(settings.VSyncEnabled);
                Assert.True(settings.FrameSkipEnabled);
                Assert.Equal("VSync: ON", menus.GetVSyncButtonText());
                Assert.Equal("FrameSkip: ON", menus.GetFrameSkipButtonText());
                Assert.Equal(5, settingsChangedCount);

                ClickAt(menus, GameMenuViews.SettingsBackButtonBounds.Center);
                Assert.Equal(GameScreenState.StartupMenu, stateManager.CurrentState);
        }

        /// <summary>
        /// 验证设置菜单改键闭环支持 Esc 取消、键盘与鼠标键位捕获以及冲突动作清空为 None。
        /// </summary>
        [Fact]
        public void SettingsView_KeyRebinding_SupportsEscapeCancelAndClearsConflictsToNone()
        {
                var settingsChangedCount = 0;
                var settings = new GameSettings();
                var stateManager = new GameStateManager();
                var menus = new GameMenuViews(
                        null,
                        null,
                        settings,
                        stateManager,
                        onStartGame: () => { },
                        onSettingsChanged: () => settingsChangedCount++
                );

                Assert.True(stateManager.OpenSettings());
                Assert.Equal("MoveUp: W", menus.GetBindingButtonText(BindableAction.MoveUp));
                Assert.Equal("MoveDown: S", menus.GetBindingButtonText(BindableAction.MoveDown));
                Assert.Equal("Jump: Space", menus.GetBindingButtonText(BindableAction.Jump));
                Assert.Equal("Attack: MouseLeft", menus.GetBindingButtonText(BindableAction.Attack));
                Assert.Equal("Attack2: MouseRight", menus.GetBindingButtonText(BindableAction.Attack2));
                Assert.Equal("SpecialAttack: None", menus.GetBindingButtonText(BindableAction.SpecialAttack));

                ClickAt(menus, GameMenuViews.GetKeybindButtonBounds(BindableAction.MoveUp).Center);
                Assert.Equal(BindableAction.MoveUp, menus.PendingRebindAction);
                Assert.True(menus.SettingsView.IsCapturingRawInput);
                Assert.Equal("MoveUp: Press Key...", menus.GetBindingButtonText(BindableAction.MoveUp));
                Assert.Contains("MoveUp", menus.GetRebindStatusText());

                StepFrame(menus, 0, 0, ButtonState.Released, ButtonState.Released, Keys.Escape);
                Assert.Null(menus.PendingRebindAction);
                Assert.False(menus.SettingsView.IsCapturingRawInput);
                Assert.Equal(InputBinding.FromKey(Keys.W), settings.GetBinding(BindableAction.MoveUp));
                Assert.Equal("MoveUp: W", menus.GetBindingButtonText(BindableAction.MoveUp));
                Assert.Equal(0, settingsChangedCount);

                ClickAt(menus, GameMenuViews.GetKeybindButtonBounds(BindableAction.MoveUp).Center);
                Assert.Equal(BindableAction.MoveUp, menus.PendingRebindAction);
                StepFrame(menus, 0, 0, ButtonState.Released, ButtonState.Released, Keys.S);

                Assert.Null(menus.PendingRebindAction);
                Assert.False(menus.SettingsView.IsCapturingRawInput);
                Assert.Equal(InputBinding.FromKey(Keys.S), settings.GetBinding(BindableAction.MoveUp));
                Assert.Equal(InputBinding.None, settings.GetBinding(BindableAction.MoveDown));
                Assert.Equal("MoveUp: S", menus.GetBindingButtonText(BindableAction.MoveUp));
                Assert.Equal("MoveDown: None", menus.GetBindingButtonText(BindableAction.MoveDown));
                Assert.Equal(1, settingsChangedCount);

                ClickAt(menus, GameMenuViews.GetKeybindButtonBounds(BindableAction.Jump).Center);
                Assert.Equal(BindableAction.Jump, menus.PendingRebindAction);
                StepFrame(menus, 400, 240, ButtonState.Released, ButtonState.Pressed);

                Assert.Null(menus.PendingRebindAction);
                Assert.False(menus.SettingsView.IsCapturingRawInput);
                Assert.Equal(InputBinding.FromMouse(MouseButton.Right), settings.GetBinding(BindableAction.Jump));
                Assert.Equal(InputBinding.None, settings.GetBinding(BindableAction.Attack2));
                Assert.Equal("Jump: MouseRight", menus.GetBindingButtonText(BindableAction.Jump));
                Assert.Equal("Attack2: None", menus.GetBindingButtonText(BindableAction.Attack2));
                Assert.Equal(2, settingsChangedCount);

                ClickAt(menus, GameMenuViews.GetKeybindButtonBounds(BindableAction.SpecialAttack).Center);
                Assert.Equal(BindableAction.SpecialAttack, menus.PendingRebindAction);
                StepFrame(menus, 0, 0, ButtonState.Released, ButtonState.Released, Keys.Q);

                Assert.Null(menus.PendingRebindAction);
                Assert.False(menus.SettingsView.IsCapturingRawInput);
                Assert.Equal(InputBinding.FromKey(Keys.Q), settings.GetBinding(BindableAction.SpecialAttack));
                Assert.Equal("SpecialAttack: Q", menus.GetBindingButtonText(BindableAction.SpecialAttack));
                Assert.Equal(3, settingsChangedCount);
        }

        /// <summary>
        /// 验证切换待改键目标或从捕获中返回启动菜单时可正确维护和清理捕获状态。
        /// </summary>
        [Fact]
        public void SettingsView_SwitchPendingRebindOrBackToMenu_MaintainsCaptureStateCleanly()
        {
                var settings = new GameSettings();
                var stateManager = new GameStateManager();
                var menus = new GameMenuViews(null, null, settings, stateManager, () => { });

                Assert.True(stateManager.OpenSettings());

                menus.BeginRebind(BindableAction.MoveLeft);
                menus.BeginRebind(BindableAction.MoveRight);
                Assert.Equal(BindableAction.MoveRight, menus.PendingRebindAction);
                Assert.True(menus.SettingsView.IsCapturingRawInput);

                menus.BackToStartupMenu();
                Assert.Null(menus.PendingRebindAction);
                Assert.False(menus.SettingsView.IsCapturingRawInput);
                Assert.Equal(GameScreenState.StartupMenu, stateManager.CurrentState);
                Assert.Equal(InputBinding.FromKey(Keys.A), settings.GetBinding(BindableAction.MoveLeft));
                Assert.Equal(InputBinding.FromKey(Keys.D), settings.GetBinding(BindableAction.MoveRight));
        }

        /// <summary>
        /// 验证 Loading 视图的步骤文本和进度条回调准确反映分帧加载进度并在完成后无异常收尾。
        /// </summary>
        [Fact]
        public void LoadingView_ReflectsTaskNameAndProgressAcrossFramesWithoutExceptions()
        {
                var settings = new GameSettings();
                var stateManager = new GameStateManager();
                var menus = new GameMenuViews(
                        null,
                        null,
                        settings,
                        stateManager,
                        onStartGame: () => stateManager.StartLoading(
                                new LoadingTask("Load TileMap", () => { }),
                                new LoadingTask("Spawn Entities", () => { })
                        )
                );

                Assert.Equal("Loading...", menus.GetLoadingStepText());
                Assert.Equal(0f, stateManager.LoadingProgress);

                ClickAt(menus, GameMenuViews.StartupStartButtonBounds.Center);
                Assert.Equal(GameScreenState.Loading, stateManager.CurrentState);
                Assert.Equal("Loading: Load TileMap", menus.GetLoadingStepText());
                Assert.Equal(0f, stateManager.LoadingProgress);
                menus.UpdateActiveView();
                menus.DrawActiveView(null);
                menus.LoadingView.Draw(null!);

                stateManager.UpdateLoading();
                Assert.Equal(GameScreenState.Loading, stateManager.CurrentState);
                Assert.Equal("Loading: Spawn Entities", menus.GetLoadingStepText());
                Assert.Equal(0.5f, stateManager.LoadingProgress);
                menus.UpdateActiveView();
                menus.DrawActiveView(null);

                stateManager.UpdateLoading();
                Assert.Equal(GameScreenState.InGame, stateManager.CurrentState);
                Assert.Equal("Loading...", menus.GetLoadingStepText());
                Assert.Equal(1f, stateManager.LoadingProgress);
                Assert.Null(menus.GetView(GameScreenState.InGame));
                menus.UpdateActiveView();
                menus.DrawActiveView(null);
        }

        private static void AssertContainedAndNonOverlapping(
                Rectangle viewport,
                Rectangle panel,
                Rectangle[] children
        )
        {
                Assert.True(viewport.Contains(panel));
                for (int i = 0; i < children.Length; ++i)
                {
                        Assert.True(panel.Contains(children[i]));
                        for (int j = i + 1; j < children.Length; ++j)
                        {
                                Assert.False(children[i].Intersects(children[j]));
                        }
                }
        }

        private static void ClickAt(GameMenuViews menus, Point point)
        {
                StepFrame(menus, point.X, point.Y, ButtonState.Released);
                StepFrame(menus, point.X, point.Y, ButtonState.Pressed);
                StepFrame(menus, point.X, point.Y, ButtonState.Released);
        }

        private static void StepFrame(
                GameMenuViews menus,
                int x,
                int y,
                ButtonState left,
                ButtonState right = ButtonState.Released,
                params Keys[] keys
        )
        {
                InputSystem.Update(
                        true,
                        GameMenuViews.DefaultViewportBounds,
                        new KeyboardState(keys),
                        new MouseState(x, y, 0, left, ButtonState.Released, right, ButtonState.Released, ButtonState.Released)
                );
                menus.UpdateActiveView();
        }
}
