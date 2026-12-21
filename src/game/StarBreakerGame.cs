#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StarBreaker.Assets;
using StarBreaker.Audio;
using StarBreaker.Entities;
using StarBreaker.Input;
using StarBreaker.States;
using StarBreaker.Tiles;
using StarBreaker.UI;

namespace StarBreaker;

public sealed partial class StarBreakerGame : Game
{
        public const string DefaultWindowTitle = "StarBreaker";
        public const string GlobalPixelAssetKey = "ui/pixel";
        public const string GlobalFontAssetKey = "ui/font";

        public static readonly EntityTypeId PlayerTypeId = EntityTypeId.Player;
        public static readonly int DemoTileSize = 16;
        public static readonly int DemoElevationStep = 12;
        public static readonly Vector2 DemoPlayerSpawnTile = new(8.5f, 14.5f);
        public static readonly Rectangle DemoUiOuterPanelBounds = new(16, 16, 264, 132);
        public static readonly Rectangle DemoUiInnerPanelBounds = new(8, 8, 248, 116);
        public static readonly Rectangle DemoUiButtonBounds = new(12, 12, 64, 32);
        public static readonly Rectangle DemoUiProgressBarBounds = new(88, 20, 148, 16);
        public static readonly Rectangle DemoUiInputFieldBounds = new(12, 60, 224, 36);

        public GraphicsDeviceManager _graphics;
        public SpriteBatch _spriteBatch = null!;
        public Asset<Texture2D>? _pixelAsset;
        public Asset<SystemFontRenderer>? _fontAsset;
        public Texture2D _pixel = null!;
        public SystemFontRenderer? _fontRenderer;
        public GameSettings _settings = null!;
        public GameStateManager _stateManager = null!;
        public GameMenuViews _menus = null!;
        public UiView? _ui;
        public TileMap? _tileMap;
        public TileDrawAction? _drawDemoTile;
        public Entity? _player;
        public Vector2 _cameraPos;
        public string _inputText = string.Empty;
        public string _lastTitle = DefaultWindowTitle;
        public string _lastTitleInputText = string.Empty;
        public string _lastTitleComposition = string.Empty;
        public long _tickId = 1;
        public bool _stepExecutedInTick;

        public StarBreakerGame()
        {
                _graphics = new GraphicsDeviceManager(this);
                Window.Title = _lastTitle;
                IsMouseVisible = true;
        }

        [STAThread]
        public static void Main()
        {
                using var game = new StarBreakerGame();
                game.Run();
        }

        protected override void LoadContent()
        {
                AssetManager.Initialize(GraphicsDevice);
                _spriteBatch = new SpriteBatch(GraphicsDevice);
                var pixel = new Texture2D(GraphicsDevice, 1, 1);
                pixel.SetData(new[] { Color.White });
                _pixelAsset = AssetManager.Register(
                        GlobalPixelAssetKey,
                        pixel,
                        AssetScopes.Global,
                        ownsLifetime: true
                );
                _pixel = _pixelAsset.Value;
                SystemFontRenderer fontRenderer = SystemFontRenderer.Create(GraphicsDevice);
                _fontAsset = AssetManager.Register(
                        GlobalFontAssetKey,
                        fontRenderer,
                        AssetScopes.Global,
                        ownsLifetime: true
                );
                _fontRenderer = _fontAsset.Value;
                InputSystem.Initialize();
                AudioManager.Initialize();
                _settings = new GameSettings();
                _stateManager = new GameStateManager(OnEnterInGame, OnExitInGame, Exit);
                _menus = new GameMenuViews(
                        _pixel,
                        _fontRenderer,
                        _settings,
                        _stateManager,
                        StartGameLoading,
                        ApplySettings
                );
                ApplySettings();
        }

        protected override void UnloadContent()
        {
                InputSystem.Shutdown();
                OnExitInGame();
                AudioManager.Shutdown();
                AssetManager.Shutdown();
                _fontAsset = null;
                _fontRenderer = null;
                _pixelAsset = null;
                _pixel = null!;
                _spriteBatch?.Dispose();
                _spriteBatch = null!;
        }

        protected override bool BeginDraw()
        {
                _stepExecutedInTick = false;
                _tickId++;
                return base.BeginDraw();
        }

        protected override void Update(GameTime gameTime)
        {
                if (!_settings.FrameSkipEnabled && _stepExecutedInTick)
                {
                        ResetElapsedTime();
                        return;
                }

                bool isFirstStepInTick = !_stepExecutedInTick;
                _stepExecutedInTick = true;
                InputSystem.UpdateForTick(_tickId, IsActive, GraphicsDevice.Viewport.Bounds);
                UpdateCurrentState((float)gameTime.ElapsedGameTime.TotalSeconds, isFirstStepInTick);
                AudioManager.Update();
                base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
                GraphicsDevice.Clear(Color.Black);
                _spriteBatch.Begin();
                if (TryGetInGameRenderContext(out TileMap? tileMap, out UiView? ui, out TileDrawAction? drawTile))
                {
                        var worldViewport = new Rectangle(
                                (int)_cameraPos.X,
                                (int)_cameraPos.Y,
                                GraphicsDevice.Viewport.Width,
                                GraphicsDevice.Viewport.Height
                        );
                        tileMap.Draw(_spriteBatch, worldViewport, drawTile);
                        EntitySystem.Draw(_spriteBatch);
                        ui.Draw(_spriteBatch);
                }
                else
                        _menus.DrawActiveView(_spriteBatch);

                _spriteBatch.End();
                base.Draw(gameTime);
        }

        public bool TryGetInGameRenderContext(
                [NotNullWhen(true)] out TileMap? tileMap,
                [NotNullWhen(true)] out UiView? ui,
                [NotNullWhen(true)] out TileDrawAction? drawTile
        )
        {
                if (
                        _stateManager.CurrentState == GameScreenState.InGame
                        && _tileMap is TileMap activeTileMap
                        && _ui is UiView activeUi
                        && _drawDemoTile is TileDrawAction activeDrawTile
                )
                {
                        tileMap = activeTileMap;
                        ui = activeUi;
                        drawTile = activeDrawTile;
                        return true;
                }

                tileMap = null;
                ui = null;
                drawTile = null;
                return false;
        }

        public void ApplySettings()
        {
                IsFixedTimeStep = true;
                TargetElapsedTime = _settings.TargetElapsedTime;
                if (_graphics.SynchronizeWithVerticalRetrace != _settings.VSyncEnabled)
                {
                        _graphics.SynchronizeWithVerticalRetrace = _settings.VSyncEnabled;
                        _graphics.ApplyChanges();
                }
        }

        public void StartGameLoading() => _stateManager.StartLoading(BuildGameLoadingTasks());

        public List<LoadingTask> BuildGameLoadingTasks()
        {
                var tasks = new List<LoadingTask>
                {
                        AssetManager.CreateUnloadScopeTask(
                                AssetScopes.InGame,
                                "Clearing InGame Assets"
                        ),
                        new LoadingTask("Allocating TileMap", AllocateDemoTileMap),
                        new LoadingTask("Generating World", PopulateDemoWorld),
                        new LoadingTask("Spawning Entities & UI", InitializeDemoGameplay),
                };
                tasks.AddRange(AssetManager.CreateLoadingTasks("Loading InGame Assets"));
                tasks.Add(new LoadingTask("Finalizing Loading", FinalizeDemoLoading));
                return tasks;
        }

        public void AllocateDemoTileMap()
        {
                _tileMap = new TileMap(
                        TileMap.DefaultWidth,
                        TileMap.DefaultHeight,
                        DemoTileSize,
                        DemoElevationStep
                );
        }

        public void PopulateDemoWorld()
        {
                if (_tileMap is not TileMap tileMap)
                        return;

                PopulateDemoTileMap(tileMap);
                _drawDemoTile = DrawDemoTile;
        }

        public void InitializeDemoGameplay()
        {
                EntitySystem.Initialize();
                RegisterPlayer(_tileMap!, _settings, DrawPlayer);
                _player = EntitySystem.Spawn(PlayerTypeId, DemoPlayerSpawnTile * DemoTileSize);
                UpdateCamera(_player.Position);
                _ui = CreateDemoUi(_pixel, text => _inputText = text);
        }

        public static void FinalizeDemoLoading() => TileMap.ReleaseGcForLoading();

        public void OnEnterInGame() => ResetElapsedTime();

        public void OnExitInGame()
        {
                _player = null;
                EntitySystem.DespawnAll();
                EntitySystem.UnregisterBlueprint(PlayerTypeId);
                _tileMap?.UnloadAndReleaseGc();
                _tileMap = null;
                _drawDemoTile = null;
                _ui = null;
                AudioManager.StopSoundsInScope(AssetScopes.InGame);
                AudioManager.StopActiveMusic();
                AssetManager.UnloadScope(AssetScopes.InGame);
                _inputText = string.Empty;
                _cameraPos = Vector2.Zero;
                InputSystem.EndTextInput();
                ResetElapsedTime();
                SyncWindowTitle();
        }

        public void UpdateCurrentState(float dt, bool isFirstStepInTick = true)
        {
                switch (_stateManager.CurrentState)
                {
                        case GameScreenState.StartupMenu:
                        case GameScreenState.Settings:
                                _menus.UpdateActiveView();
                                break;
                        case GameScreenState.Loading:
                                _menus.UpdateActiveView();
                                if (isFirstStepInTick)
                                        _stateManager.UpdateLoading();

                                break;
                        case GameScreenState.InGame:
                                UpdateInGame(dt);
                                break;
                }
        }

        public void UpdateInGame(float dt)
        {
                _ui?.Update();
                SyncWindowTitle();
                if (!InputSystem.UiCapturedKeyboard && InputSystem.IsKeyPressed(Keys.Escape))
                {
                        _stateManager.ReturnToStartupMenu();
                        return;
                }

                EntitySystem.Update(dt);
                if (_player is { Active: true } player)
                        UpdateCamera(player.Position);
        }

        public void UpdateCamera(Vector2 targetPos)
        {
                if (_tileMap is not TileMap tileMap)
                        return;

                int maxCameraX = Math.Max(0, tileMap.Width * tileMap.TileSize - GraphicsDevice.Viewport.Width);
                int maxCameraY = Math.Max(0, tileMap.Height * tileMap.TileSize - GraphicsDevice.Viewport.Height);
                float desiredX = targetPos.X - GraphicsDevice.Viewport.Width / 2f;
                float desiredY = targetPos.Y - GraphicsDevice.Viewport.Height / 2f;
                _cameraPos = new Vector2(
                        (int)Math.Clamp(desiredX, 0, maxCameraX),
                        (int)Math.Clamp(desiredY, 0, maxCameraY)
                );
        }

        public void SyncWindowTitle()
        {
                string composition = InputSystem.CompositionText;
                if (
                        string.Equals(_inputText, _lastTitleInputText, StringComparison.Ordinal)
                        && string.Equals(composition, _lastTitleComposition, StringComparison.Ordinal)
                )
                {
                        return;
                }

                _lastTitleInputText = _inputText;
                _lastTitleComposition = composition;
                string title =
                        _inputText.Length == 0 && composition.Length == 0
                                ? DefaultWindowTitle
                                : composition.Length > 0
                                        ? $"{DefaultWindowTitle} | {_inputText}[{composition}]"
                                        : $"{DefaultWindowTitle} | {_inputText}";

                if (title != _lastTitle)
                {
                        _lastTitle = title;
                        Window.Title = title;
                }
        }

        public static UiView CreateDemoUi(Texture2D pixel, Action<string>? onTextChanged = null)
        {
                var progress = 0;
                return new UiView(
                        UiControls.Panel(
                                pixel,
                                DemoUiOuterPanelBounds,
                                Color.DarkSlateGray,
                                UiControls.Panel(
                                        pixel,
                                        DemoUiInnerPanelBounds,
                                        Color.DarkSlateBlue,
                                        UiControls.Button(
                                                pixel,
                                                DemoUiButtonBounds,
                                                Color.SteelBlue,
                                                () => progress = (progress + 1) % 5
                                        ),
                                        UiControls.ProgressBar(
                                                pixel,
                                                DemoUiProgressBarBounds,
                                                Color.MidnightBlue,
                                                Color.MediumSeaGreen,
                                                () => progress / 4f
                                        ),
                                        UiControls.InputField(
                                                pixel,
                                                DemoUiInputFieldBounds,
                                                onTextChanged
                                        )
                                )
                        )
                );
        }
}
