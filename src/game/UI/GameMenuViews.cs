#nullable enable

using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StarBreaker.Input;
using StarBreaker.States;

namespace StarBreaker.UI;

public sealed class GameMenuViews
{
        public const int DefaultViewportWidth = 800;
        public const int DefaultViewportHeight = 480;
        public const float StartupTitleFontSize = 26f;
        public const float SectionTitleFontSize = 22f;
        public const float KeybindFontSize = 16f;
        public const float HintFontSize = 16f;

        public static readonly Rectangle DefaultViewportBounds = new(0, 0, DefaultViewportWidth, DefaultViewportHeight);

        public static readonly Rectangle StartupPanelBounds = new(200, 60, 400, 360);
        public static readonly Rectangle StartupTitleBounds = new(230, 88, 340, 48);
        public static readonly Rectangle StartupStartButtonBounds = new(260, 168, 280, 52);
        public static readonly Rectangle StartupSettingsButtonBounds = new(260, 240, 280, 52);
        public static readonly Rectangle StartupExitButtonBounds = new(260, 312, 280, 52);

        public static readonly Rectangle SettingsPanelBounds = new(40, 24, 720, 432);
        public static readonly Rectangle SettingsTitleBounds = new(64, 38, 672, 36);
        public static readonly Rectangle SettingsFpsButtonBounds = new(64, 92, 316, 44);
        public static readonly Rectangle SettingsVSyncButtonBounds = new(64, 148, 316, 44);
        public static readonly Rectangle SettingsFrameSkipButtonBounds = new(64, 204, 316, 44);
        public static readonly Rectangle SettingsRebindStatusBounds = new(64, 260, 316, 40);
        public static readonly Rectangle SettingsResetButtonBounds = new(64, 312, 316, 44);
        public static readonly Rectangle SettingsBackButtonBounds = new(64, 384, 316, 44);
        public static readonly Rectangle SettingsKeybindHeaderBounds = new(412, 84, 324, 28);

        public static readonly Rectangle LoadingPanelBounds = new(120, 140, 560, 200);
        public static readonly Rectangle LoadingTitleBounds = new(150, 168, 500, 40);
        public static readonly Rectangle LoadingStepLabelBounds = new(150, 224, 500, 36);
        public static readonly Rectangle LoadingProgressBarBounds = new(150, 276, 500, 28);

        public static readonly Color PanelBackgroundColor = new(24, 30, 42, 235);
        public static readonly Color PrimaryButtonColor = new(46, 108, 164);
        public static readonly Color SecondaryButtonColor = new(54, 72, 98);
        public static readonly Color ResetButtonColor = new(110, 80, 54);
        public static readonly Color ExitButtonColor = new(140, 58, 68);
        public static readonly Color HintTextColor = new(210, 220, 235);
        public static readonly Color ProgressTrackColor = new(38, 46, 62);
        public static readonly Color ProgressFillColor = new(72, 180, 120);

        public readonly GameSettings _settings;
        public readonly GameStateManager _stateManager;
        public readonly Action _onStartGame;
        public readonly Action? _onSettingsChanged;
        public BindableAction? _pendingRebindAction;

        public GameMenuViews(
                Texture2D? pixel,
                SystemFontRenderer? fontRenderer,
                GameSettings settings,
                GameStateManager stateManager,
                Action onStartGame,
                Action? onSettingsChanged = null
        )
        {
                ArgumentNullException.ThrowIfNull(settings);
                ArgumentNullException.ThrowIfNull(stateManager);
                ArgumentNullException.ThrowIfNull(onStartGame);

                _settings = settings;
                _stateManager = stateManager;
                _onStartGame = onStartGame;
                _onSettingsChanged = onSettingsChanged;

                StartupView = BuildStartupView(pixel, fontRenderer);
                SettingsView = BuildSettingsView(pixel, fontRenderer);
                LoadingView = BuildLoadingView(pixel, fontRenderer);
        }

        public UiView StartupView { get; }
        public UiView SettingsView { get; }
        public UiView LoadingView { get; }
        public BindableAction? PendingRebindAction => _pendingRebindAction;

        public static Rectangle GetKeybindButtonBounds(BindableAction action)
        {
                int index = GameSettings.GetActionIndex(action);
                return new Rectangle(412, 118 + index * 46, 324, 38);
        }

        public static Rectangle ToLocalBounds(Rectangle screenBounds, Point panelOrigin)
        {
                return new Rectangle(
                        screenBounds.X - panelOrigin.X,
                        screenBounds.Y - panelOrigin.Y,
                        screenBounds.Width,
                        screenBounds.Height
                );
        }

        public UiView? GetView(GameScreenState state)
        {
                return state switch
                {
                        GameScreenState.StartupMenu => StartupView,
                        GameScreenState.Settings => SettingsView,
                        GameScreenState.Loading => LoadingView,
                        _ => null,
                };
        }

        public void UpdateActiveView()
        {
                if (_stateManager.CurrentState != GameScreenState.Settings && _pendingRebindAction is not null)
                {
                        CancelRebind();
                }

                GetView(_stateManager.CurrentState)?.Update();
        }

        public void DrawActiveView(SpriteBatch? spriteBatch)
        {
                if (spriteBatch is null || spriteBatch.IsDisposed)
                {
                        return;
                }

                GetView(_stateManager.CurrentState)?.Draw(spriteBatch);
        }

        public string GetFpsButtonText()
        {
                return $"FPS: {_settings.TargetFps}";
        }

        public string GetVSyncButtonText()
        {
                return _settings.VSyncEnabled ? "VSync: ON" : "VSync: OFF";
        }

        public string GetFrameSkipButtonText()
        {
                return _settings.FrameSkipEnabled ? "FrameSkip: ON" : "FrameSkip: OFF";
        }

        public string GetBindingButtonText(BindableAction action)
        {
                string bindingText = _pendingRebindAction == action
                        ? "Press Key..."
                        : _settings.GetBinding(action).ToDisplayString();
                return $"{action}: {bindingText}";
        }

        public string GetRebindStatusText()
        {
                return _pendingRebindAction is BindableAction action
                        ? $"Rebinding {action} (Esc to cancel)"
                        : "Click a keybind to rebind";
        }

        public string GetLoadingStepText()
        {
                return string.IsNullOrEmpty(_stateManager.CurrentLoadingTaskName)
                        ? "Loading..."
                        : $"Loading: {_stateManager.CurrentLoadingTaskName}";
        }

        public void ToggleTargetFps()
        {
                _settings.ToggleTargetFps();
                _onSettingsChanged?.Invoke();
        }

        public void ToggleVSync()
        {
                _settings.ToggleVSync();
                _onSettingsChanged?.Invoke();
        }

        public void ToggleFrameSkip()
        {
                _settings.ToggleFrameSkip();
                _onSettingsChanged?.Invoke();
        }

        public void ResetSettings()
        {
                CancelRebind();
                _settings.ResetToDefaults();
                _onSettingsChanged?.Invoke();
        }

        public void BackToStartupMenu()
        {
                CancelRebind();
                _stateManager.BackToStartupMenu();
        }

        public void BeginRebind(BindableAction action)
        {
                SettingsView.BeginRawInputCapture(
                        key => CompleteKeyRebind(action, key),
                        button => CompleteMouseRebind(action, button),
                        CancelPendingRebind
                );
                _pendingRebindAction = action;
        }

        public void CancelRebind()
        {
                if (SettingsView.IsCapturingRawInput)
                {
                        SettingsView.CancelRawInputCapture();
                }

                _pendingRebindAction = null;
        }

        public void CompleteKeyRebind(BindableAction action, Keys key)
        {
                _settings.SetBinding(action, InputBinding.FromKey(key));
                _pendingRebindAction = null;
                _onSettingsChanged?.Invoke();
        }

        public void CompleteMouseRebind(BindableAction action, MouseButton button)
        {
                _settings.SetBinding(action, InputBinding.FromMouse(button));
                _pendingRebindAction = null;
                _onSettingsChanged?.Invoke();
        }

        public void CancelPendingRebind()
        {
                _pendingRebindAction = null;
        }

        public UiView BuildStartupView(Texture2D? pixel, SystemFontRenderer? fontRenderer)
        {
                Point origin = StartupPanelBounds.Location;
                return new UiView(
                        UiControls.Panel(
                                pixel!,
                                StartupPanelBounds,
                                PanelBackgroundColor,
                                UiControls.Label(
                                        fontRenderer,
                                        ToLocalBounds(StartupTitleBounds, origin),
                                        Color.White,
                                        "STARBREAKER",
                                        StartupTitleFontSize,
                                        centered: true
                                ),
                                UiControls.Button(
                                        pixel,
                                        ToLocalBounds(StartupStartButtonBounds, origin),
                                        PrimaryButtonColor,
                                        _onStartGame,
                                        fontRenderer,
                                        "游戏开始 (Start)"
                                ),
                                UiControls.Button(
                                        pixel,
                                        ToLocalBounds(StartupSettingsButtonBounds, origin),
                                        SecondaryButtonColor,
                                        () => _stateManager.OpenSettings(),
                                        fontRenderer,
                                        "设置 (Settings)"
                                ),
                                UiControls.Button(
                                        pixel,
                                        ToLocalBounds(StartupExitButtonBounds, origin),
                                        ExitButtonColor,
                                        () => _stateManager.RequestExit(),
                                        fontRenderer,
                                        "退出 (Exit)"
                                )
                        )
                );
        }

        public UiView BuildSettingsView(Texture2D? pixel, SystemFontRenderer? fontRenderer)
        {
                Point origin = SettingsPanelBounds.Location;
                var children = new List<UiView.Element>
                {
                        UiControls.Label(
                                fontRenderer,
                                ToLocalBounds(SettingsTitleBounds, origin),
                                Color.White,
                                "设置 (Settings)",
                                SectionTitleFontSize,
                                centered: true
                        ),
                        UiControls.Button(
                                pixel,
                                ToLocalBounds(SettingsFpsButtonBounds, origin),
                                SecondaryButtonColor,
                                ToggleTargetFps,
                                fontRenderer,
                                GetFpsButtonText
                        ),
                        UiControls.Button(
                                pixel,
                                ToLocalBounds(SettingsVSyncButtonBounds, origin),
                                SecondaryButtonColor,
                                ToggleVSync,
                                fontRenderer,
                                GetVSyncButtonText
                        ),
                        UiControls.Button(
                                pixel,
                                ToLocalBounds(SettingsFrameSkipButtonBounds, origin),
                                SecondaryButtonColor,
                                ToggleFrameSkip,
                                fontRenderer,
                                GetFrameSkipButtonText
                        ),
                        UiControls.Label(
                                fontRenderer,
                                ToLocalBounds(SettingsRebindStatusBounds, origin),
                                HintTextColor,
                                GetRebindStatusText,
                                HintFontSize,
                                centered: true
                        ),
                        UiControls.Button(
                                pixel,
                                ToLocalBounds(SettingsResetButtonBounds, origin),
                                ResetButtonColor,
                                ResetSettings,
                                fontRenderer,
                                "重置默认 (Reset)"
                        ),
                        UiControls.Button(
                                pixel,
                                ToLocalBounds(SettingsBackButtonBounds, origin),
                                PrimaryButtonColor,
                                BackToStartupMenu,
                                fontRenderer,
                                "返回 (Back)"
                        ),
                        UiControls.Label(
                                fontRenderer,
                                ToLocalBounds(SettingsKeybindHeaderBounds, origin),
                                HintTextColor,
                                "按键绑定 (Keybindings)",
                                HintFontSize,
                                centered: true
                        ),
                };

                foreach (BindableAction action in GameSettings.AllActions)
                {
                        children.Add(CreateKeybindButton(pixel, fontRenderer, origin, action));
                }

                return new UiView(
                        UiControls.Panel(
                                pixel!,
                                SettingsPanelBounds,
                                PanelBackgroundColor,
                                children.ToArray()
                        )
                );
        }

        public UiView.Element CreateKeybindButton(
                Texture2D? pixel,
                SystemFontRenderer? fontRenderer,
                Point panelOrigin,
                BindableAction action
        )
        {
                return UiControls.Button(
                        pixel,
                        ToLocalBounds(GetKeybindButtonBounds(action), panelOrigin),
                        SecondaryButtonColor,
                        () => BeginRebind(action),
                        fontRenderer,
                        () => GetBindingButtonText(action),
                        fontSize: KeybindFontSize
                );
        }

        public UiView BuildLoadingView(Texture2D? pixel, SystemFontRenderer? fontRenderer)
        {
                Point origin = LoadingPanelBounds.Location;
                return new UiView(
                        UiControls.Panel(
                                pixel!,
                                LoadingPanelBounds,
                                PanelBackgroundColor,
                                UiControls.Label(
                                        fontRenderer,
                                        ToLocalBounds(LoadingTitleBounds, origin),
                                        Color.White,
                                        "加载中 (Loading)",
                                        SectionTitleFontSize,
                                        centered: true
                                ),
                                UiControls.Label(
                                        fontRenderer,
                                        ToLocalBounds(LoadingStepLabelBounds, origin),
                                        HintTextColor,
                                        GetLoadingStepText,
                                        centered: true
                                ),
                                CreateSafeProgressBar(
                                        pixel,
                                        ToLocalBounds(LoadingProgressBarBounds, origin),
                                        ProgressTrackColor,
                                        ProgressFillColor,
                                        () => _stateManager.LoadingProgress
                                )
                        )
                );
        }

        public static UiView.Element CreateSafeProgressBar(
                Texture2D? pixel,
                Rectangle bounds,
                Color trackColor,
                Color fillColor,
                Func<float> progress
        )
        {
                UiView.Element inner = UiControls.ProgressBar(
                        pixel!,
                        bounds,
                        trackColor,
                        fillColor,
                        progress
                );
                return inner with
                {
                        Draw = (batch, origin) =>
                        {
                                if (
                                        batch is null
                                        || batch.IsDisposed
                                        || pixel is null
                                        || pixel.IsDisposed
                                )
                                {
                                        return;
                                }

                                inner.Draw(batch, origin);
                        },
                };
        }
}
