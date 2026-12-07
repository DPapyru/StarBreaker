#nullable enable

using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StarBreaker.Input;
using StarBreaker.Tiles;
using StarBreaker.UI;

namespace StarBreaker;

public sealed class StarBreakerGame : Game
{
        public const int DemoEntityIndex = 0;
        public const int DemoEntitySize = 24;
        public const int DemoTileSize = 16;
        public const int DemoElevationStep = 12;

        public GraphicsDeviceManager _graphics;
        public SpriteBatch _spriteBatch = null!;
        public Texture2D _pixel = null!;
        public UiView _ui = null!;
        public TileMap _tileMap = null!;
        public TileDrawAction _drawDemoTile = null!;
        public Vector2 _cameraPos;
        public string _inputText = string.Empty;
        public string _lastTitle = "StarBreaker";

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
                _spriteBatch = new SpriteBatch(GraphicsDevice);
                _pixel = new Texture2D(GraphicsDevice, 1, 1);
                _pixel.SetData(new[] { Color.White });
                _ui = CreateDemoUi(_pixel, text => _inputText = text);
                _tileMap = new TileMap(
                    TileMap.DefaultWidth,
                    TileMap.DefaultHeight,
                    DemoTileSize,
                    DemoElevationStep
                );
                PopulateDemoTileMap(_tileMap);
                _drawDemoTile = DrawDemoTile;
                InputSystem.Initialize();

                EntitySystem.Entities[DemoEntityIndex] = new Entity
                {
                        entity_Pos = new Vector2(
                        (GraphicsDevice.Viewport.Width - DemoEntitySize) / 2f,
                        (GraphicsDevice.Viewport.Height - DemoEntitySize) / 2f
                    ),
                        active = true,
                };
                EntitySystem.SetBehavior(DemoEntityIndex, MoveDemoEntity);
                EntitySystem.SetDrawBehavior(DemoEntityIndex, DrawDemoEntity);
                UpdateCamera(EntitySystem.Entities[DemoEntityIndex].entity_Pos);
                TileMap.ReleaseGcForLoading();
        }

        protected override void UnloadContent()
        {
                InputSystem.Shutdown();
                _inputText = string.Empty;
                _lastTitle = "StarBreaker";
                _cameraPos = Vector2.Zero;
                EntitySystem.Entities[DemoEntityIndex] = default;
                EntitySystem.SetBehavior(DemoEntityIndex, null);
                EntitySystem.SetDrawBehavior(DemoEntityIndex, null);
                _tileMap?.UnloadAndReleaseGc();
                _tileMap = null!;
                _drawDemoTile = null!;
                _pixel?.Dispose();
                _spriteBatch?.Dispose();
        }

        protected override void Update(GameTime gameTime)
        {
                InputSystem.Update(IsActive, GraphicsDevice.Viewport.Bounds);
                _ui.Update();
                SyncWindowTitle();
                EntitySystem.Update();
                UpdateCamera(EntitySystem.Entities[DemoEntityIndex].entity_Pos);
                base.Update(gameTime);
        }

        protected override void Draw(GameTime gameTime)
        {
                GraphicsDevice.Clear(Color.Black);
                var worldViewport = new Rectangle(
                    (int)_cameraPos.X,
                    (int)_cameraPos.Y,
                    GraphicsDevice.Viewport.Width,
                    GraphicsDevice.Viewport.Height
                );
                _spriteBatch.Begin();
                _tileMap.Draw(_spriteBatch, worldViewport, _drawDemoTile);
                EntitySystem.Draw(_spriteBatch);
                _ui.Draw(_spriteBatch);
                _spriteBatch.End();
                base.Draw(gameTime);
        }

        public void MoveDemoEntity(ref Entity entity)
        {
                if (!InputSystem.UiCapturedKeyboard)
                {
                        entity.entity_Pos.X += ReadAxis(Keys.A, Keys.Left, Keys.D, Keys.Right) * 4f;
                        entity.entity_Pos.Y += ReadAxis(Keys.W, Keys.Up, Keys.S, Keys.Down) * 4f;
                }

                if (
                    !InputSystem.UiCapturedMouse
                    && InputSystem.IsMousePressed(MouseButton.Left)
                    && InputSystem.Pointer is Point pointer
                )
                {
                        entity.entity_Pos = new Vector2(
                            _cameraPos.X + pointer.X - DemoEntitySize / 2f,
                            _cameraPos.Y + pointer.Y - DemoEntitySize / 2f
                        );
                }

                int maxWorldX = Math.Max(0, _tileMap.Width * _tileMap.TileSize - DemoEntitySize);
                int maxWorldY = Math.Max(0, _tileMap.Height * _tileMap.TileSize - DemoEntitySize);
                entity.entity_Pos.X = Math.Clamp(entity.entity_Pos.X, 0, maxWorldX);
                entity.entity_Pos.Y = Math.Clamp(entity.entity_Pos.Y, 0, maxWorldY);
        }

        public void UpdateCamera(Vector2 targetPos)
        {
                int maxCameraX = Math.Max(0, _tileMap.Width * _tileMap.TileSize - GraphicsDevice.Viewport.Width);
                int maxCameraY = Math.Max(0, _tileMap.Height * _tileMap.TileSize - GraphicsDevice.Viewport.Height);
                float desiredX = targetPos.X + DemoEntitySize / 2f - GraphicsDevice.Viewport.Width / 2f;
                float desiredY = targetPos.Y + DemoEntitySize / 2f - GraphicsDevice.Viewport.Height / 2f;
                _cameraPos = new Vector2(
                    Math.Clamp(desiredX, 0, maxCameraX),
                    Math.Clamp(desiredY, 0, maxCameraY)
                );
        }

        public static float ReadAxis(Keys negativeA, Keys negativeB, Keys positiveA, Keys positiveB)
        {
                var value = 0f;
                if (InputSystem.IsKeyDown(negativeA) || InputSystem.IsKeyDown(negativeB))
                {
                        value -= 1f;
                }

                if (InputSystem.IsKeyDown(positiveA) || InputSystem.IsKeyDown(positiveB))
                {
                        value += 1f;
                }

                return value;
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
                Span<Tile> span = map.AsSpan();
                for (int i = 0; i < span.Length; ++i)
                {
                        ref Tile tile = ref span[i];
                        int localX = tile.X % 40;
                        int localY = tile.Y % 24;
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

        public void DrawDemoTile(in Tile tile, Rectangle destination, SpriteBatch spriteBatch)
        {
                if (tile.Z > 0)
                {
                        var cliffBounds = new Rectangle(
                            destination.X,
                            destination.Bottom,
                            destination.Width,
                            tile.Z * _tileMap.ElevationStep
                        );
                        spriteBatch.Draw(_pixel, cliffBounds, new Color(74, 82, 92));
                }

                bool alt = ((tile.X + tile.Y) & 1) == 0;
                spriteBatch.Draw(_pixel, destination, GetDemoTileColor(tile.Id, alt));
        }

        public void DrawDemoEntity(in Entity entity, SpriteBatch spriteBatch)
        {
                int tileX = (int)((entity.entity_Pos.X + DemoEntitySize / 2f) / _tileMap.TileSize);
                int tileY = (int)((entity.entity_Pos.Y + DemoEntitySize / 2f) / _tileMap.TileSize);
                int elevationOffset = _tileMap.GetElevation(tileX, tileY) * _tileMap.ElevationStep;
                int screenX = (int)(entity.entity_Pos.X - _cameraPos.X);
                int groundY = (int)(entity.entity_Pos.Y - _cameraPos.Y);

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
