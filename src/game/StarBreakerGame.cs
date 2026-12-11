#nullable enable

using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StarBreaker.Assets;
using StarBreaker.Entities;
using StarBreaker.Entities.Components;
using StarBreaker.Input;
using StarBreaker.States;
using StarBreaker.Tiles;
using StarBreaker.UI;

namespace StarBreaker;

public sealed class StarBreakerGame : Game
{
        public const string DemoEntityTypeId = "demo";
        public const int DemoEntitySize = 24;
        public const float DemoEntitySpeed = 240f;
        public const int DemoTileSize = 16;
        public const int DemoElevationStep = 12;
        public const string GlobalPixelAssetKey = "ui/pixel";
        public const string GlobalFontAssetKey = "ui/font";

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
        public Entity? _demoEntity;
        public Vector2 _cameraPos;
        public string _inputText = string.Empty;
        public string _lastTitle = "StarBreaker";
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
                base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
                GraphicsDevice.Clear(Color.Black);
                _spriteBatch.Begin();
                if (
                        _stateManager.CurrentState == GameScreenState.InGame
                        && _tileMap is TileMap tileMap
                        && _ui is UiView ui
                        && _drawDemoTile is TileDrawAction drawTile
                )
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
                {
                        _menus.DrawActiveView(_spriteBatch);
                }

                _spriteBatch.End();
                base.Draw(gameTime);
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

        public void StartGameLoading()
        {
                _stateManager.StartLoading(BuildGameLoadingTasks());
        }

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
                {
                        return;
                }

                PopulateDemoTileMap(tileMap);
                _drawDemoTile = DrawDemoTile;
        }

        public void InitializeDemoGameplay()
        {
                EntitySystem.Initialize();
                RegisterDemoBlueprint();
                SpawnDemoEntity();
                _ui = CreateDemoUi(_pixel, text => _inputText = text);
        }

        public static void FinalizeDemoLoading()
        {
                TileMap.ReleaseGcForLoading();
        }

        public void RegisterDemoBlueprint()
        {
                EntitySystem.SetBlueprint(
                        DemoEntityTypeId,
                        onSpawn: entity => entity.AddComponent(new EntityInputComponent()),
                        onUpdate: MoveDemoEntity,
                        onDraw: DrawDemoEntity
                );
        }

        public void SpawnDemoEntity()
        {
                _demoEntity = EntitySystem.Spawn(
                        DemoEntityTypeId,
                        new Vector2(
                                (GraphicsDevice.Viewport.Width - DemoEntitySize) / 2f,
                                (GraphicsDevice.Viewport.Height - DemoEntitySize) / 2f
                        )
                );
                UpdateCamera(_demoEntity.Position);
        }

        public void OnEnterInGame()
        {
                ResetElapsedTime();
        }

        public void OnExitInGame()
        {
                _demoEntity = null;
                EntitySystem.DespawnAll();
                EntitySystem.UnregisterBlueprint(DemoEntityTypeId);
                _tileMap?.UnloadAndReleaseGc();
                _tileMap = null;
                _drawDemoTile = null;
                _ui = null;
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
                                {
                                        _stateManager.UpdateLoading();
                                }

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
                if (_demoEntity is { Active: true } demo)
                {
                        UpdateCamera(demo.Position);
                }
        }

        public void MoveDemoEntity(Entity entity, float dt)
        {
                if (_tileMap is not TileMap tileMap)
                {
                        return;
                }

                EntityInputComponent input = entity.GetComponent<EntityInputComponent>();
                input.BeginFrame();
                input.SetMoveIntent(new Vector2(
                        ReadActionAxis(BindableAction.MoveLeft, BindableAction.MoveRight),
                        ReadActionAxis(BindableAction.MoveUp, BindableAction.MoveDown)
                ));
                input.SetAction(EntityActionIntent.Jump, IsGameplayActionDown(BindableAction.Jump));
                input.SetAction(EntityActionIntent.Primary, IsGameplayActionDown(BindableAction.MousePrimary));
                input.SetAction(EntityActionIntent.Secondary, IsGameplayActionDown(BindableAction.MouseSecondary));

                entity.Position += input.MoveIntent * DemoEntitySpeed * dt;

                if (
                        !InputSystem.UiCapturedMouse
                        && IsGameplayActionPressed(BindableAction.MousePrimary)
                        && InputSystem.Pointer is Point pointer
                )
                {
                        entity.Position = new Vector2(
                                _cameraPos.X + pointer.X - DemoEntitySize / 2f,
                                _cameraPos.Y + pointer.Y - DemoEntitySize / 2f
                        );
                }

                int maxWorldX = Math.Max(0, tileMap.Width * tileMap.TileSize - DemoEntitySize);
                int maxWorldY = Math.Max(0, tileMap.Height * tileMap.TileSize - DemoEntitySize);
                entity.Position.X = Math.Clamp(entity.Position.X, 0, maxWorldX);
                entity.Position.Y = Math.Clamp(entity.Position.Y, 0, maxWorldY);
        }

        public bool IsBindingCapturedByUi(BindableAction action)
        {
                return _settings.GetBinding(action).Kind switch
                {
                        InputBindingKind.Keyboard => InputSystem.UiCapturedKeyboard,
                        InputBindingKind.Mouse => InputSystem.UiCapturedMouse,
                        _ => false,
                };
        }

        public bool IsGameplayActionDown(BindableAction action)
        {
                return !IsBindingCapturedByUi(action) && _settings.IsActionDown(action);
        }

        public bool IsGameplayActionPressed(BindableAction action)
        {
                return !IsBindingCapturedByUi(action) && _settings.IsActionPressed(action);
        }

        public float ReadActionAxis(BindableAction negativeAction, BindableAction positiveAction)
        {
                var value = 0f;
                if (IsGameplayActionDown(negativeAction))
                {
                        value -= 1f;
                }

                if (IsGameplayActionDown(positiveAction))
                {
                        value += 1f;
                }

                return value;
        }

        public void UpdateCamera(Vector2 targetPos)
        {
                if (_tileMap is not TileMap tileMap)
                {
                        return;
                }

                int maxCameraX = Math.Max(0, tileMap.Width * tileMap.TileSize - GraphicsDevice.Viewport.Width);
                int maxCameraY = Math.Max(0, tileMap.Height * tileMap.TileSize - GraphicsDevice.Viewport.Height);
                float desiredX = targetPos.X + DemoEntitySize / 2f - GraphicsDevice.Viewport.Width / 2f;
                float desiredY = targetPos.Y + DemoEntitySize / 2f - GraphicsDevice.Viewport.Height / 2f;
                _cameraPos = new Vector2(
                        Math.Clamp(desiredX, 0, maxCameraX),
                        Math.Clamp(desiredY, 0, maxCameraY)
                );
        }

        public void SyncWindowTitle()
        {
                var composition = InputSystem.CompositionText;
                var title =
                        _inputText.Length == 0 && composition.Length == 0
                                ? "StarBreaker"
                                : composition.Length > 0
                                        ? $"StarBreaker | {_inputText}[{composition}]"
                                        : $"StarBreaker | {_inputText}";

                if (title != _lastTitle)
                {
                        _lastTitle = title;
                        Window.Title = title;
                }
        }

        public static void PopulateDemoTileMap(TileMap map)
        {
                for (int y = 0; y < map.Height; ++y)
                {
                        int localY = y % 24;
                        Span<Tile> row = map.GetRowSpan(y);
                        for (int x = 0; x < row.Length; ++x)
                        {
                                int localX = x % 40;
                                ref Tile tile = ref row[x];
                                if (IsInBox(localX, localY, 22, 30, 6, 10))
                                {
                                        tile.Id = 3;
                                        tile.Z = 4;
                                }
                                else if (IsInBox(localX, localY, 18, 34, 4, 14))
                                {
                                        tile.Id = 2;
                                        tile.Z = 2;
                                }
                                else
                                {
                                        tile.Id = 1;
                                        tile.Z = 0;
                                }
                        }
                }

                map.RefreshMaxZ();
        }

        public static bool IsInBox(int x, int y, int minX, int maxX, int minY, int maxY) =>
                x >= minX && x <= maxX && y >= minY && y <= maxY;

        public static Color GetDemoTileColor(int tileId, bool alt)
        {
                if (tileId == 3)
                {
                        return alt ? new Color(164, 174, 186) : new Color(154, 164, 176);
                }

                if (tileId == 2)
                {
                        return alt ? new Color(136, 146, 158) : new Color(128, 138, 150);
                }

                return alt ? new Color(108, 122, 134) : new Color(100, 114, 126);
        }

        public void DrawDemoTile(int x, int y, in Tile tile, Rectangle destination, SpriteBatch spriteBatch)
        {
                if (_tileMap is not TileMap tileMap)
                {
                        return;
                }

                if (tile.Z > 0)
                {
                        var cliffBounds = new Rectangle(
                                destination.X,
                                destination.Bottom,
                                destination.Width,
                                tile.Z * tileMap.ElevationStep
                        );
                        spriteBatch.Draw(_pixel, cliffBounds, new Color(74, 82, 92));
                }

                bool alt = ((x + y) & 1) == 0;
                spriteBatch.Draw(_pixel, destination, GetDemoTileColor(tile.Id, alt));
        }

        public void DrawDemoEntity(Entity entity, SpriteBatch spriteBatch)
        {
                if (_tileMap is not TileMap tileMap)
                {
                        return;
                }

                int tileX = (int)((entity.Position.X + DemoEntitySize / 2f) / tileMap.TileSize);
                int tileY = (int)((entity.Position.Y + DemoEntitySize / 2f) / tileMap.TileSize);
                int elevationOffset = tileMap.GetElevation(tileX, tileY) * tileMap.ElevationStep;
                int screenX = (int)(entity.Position.X - _cameraPos.X);
                int groundY = (int)(entity.Position.Y - _cameraPos.Y);

                if (elevationOffset > 0)
                {
                        var shadowBounds = new Rectangle(
                                screenX + 4,
                                groundY + DemoEntitySize - 6,
                                DemoEntitySize - 8,
                                6
                        );
                        spriteBatch.Draw(_pixel, shadowBounds, new Color(20, 24, 30, 160));
                }

                var bounds = new Rectangle(
                        screenX,
                        groundY - elevationOffset,
                        DemoEntitySize,
                        DemoEntitySize
                );
                spriteBatch.Draw(_pixel, bounds, Color.CornflowerBlue);
        }

        public static UiView CreateDemoUi(Texture2D pixel, Action<string>? onTextChanged = null)
        {
                var progress = 0;
                return new UiView(
                        UiControls.Panel(
                                pixel,
                                new Rectangle(16, 16, 264, 132),
                                Color.DarkSlateGray,
                                UiControls.Panel(
                                        pixel,
                                        new Rectangle(8, 8, 248, 116),
                                        Color.DarkSlateBlue,
                                        UiControls.Button(
                                                pixel,
                                                new Rectangle(12, 12, 64, 32),
                                                Color.SteelBlue,
                                                () => progress = (progress + 1) % 5
                                        ),
                                        UiControls.ProgressBar(
                                                pixel,
                                                new Rectangle(88, 20, 148, 16),
                                                Color.MidnightBlue,
                                                Color.MediumSeaGreen,
                                                () => progress / 4f
                                        ),
                                        UiControls.InputField(
                                                pixel,
                                                new Rectangle(12, 60, 224, 36),
                                                onTextChanged
                                        )
                                )
                        )
                );
        }
}
