#nullable enable

using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StarBreaker.Input;
using StarBreaker.UI;

namespace StarBreaker;

public sealed class StarBreakerGame : Game
{
    public const int DemoEntityIndex = 0;
    public const int DemoEntitySize = 24;

    public SpriteBatch _spriteBatch = null!;
    public Texture2D _pixel = null!;
    public UiView _ui = null!;
    public string _inputText = string.Empty;
    public string _lastTitle = "StarBreaker";

    public StarBreakerGame()
    {
        new GraphicsDeviceManager(this);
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
    }

    protected override void UnloadContent()
    {
        InputSystem.Shutdown();
        _inputText = string.Empty;
        _lastTitle = "StarBreaker";
        EntitySystem.Entities[DemoEntityIndex] = default;
        EntitySystem.SetBehavior(DemoEntityIndex, null);
        EntitySystem.SetDrawBehavior(DemoEntityIndex, null);
        _pixel?.Dispose();
        _spriteBatch?.Dispose();
    }

    protected override void Update(GameTime gameTime)
    {
        InputSystem.Update(IsActive, GraphicsDevice.Viewport.Bounds);
        _ui.Update();
        SyncWindowTitle();
        EntitySystem.Update();
        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.Black);
        _spriteBatch.Begin();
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
                pointer.X - DemoEntitySize / 2f,
                pointer.Y - DemoEntitySize / 2f
            );
        }

        entity.entity_Pos.X = Math.Clamp(
            entity.entity_Pos.X,
            0,
            Math.Max(0, GraphicsDevice.Viewport.Width - DemoEntitySize)
        );
        entity.entity_Pos.Y = Math.Clamp(
            entity.entity_Pos.Y,
            0,
            Math.Max(0, GraphicsDevice.Viewport.Height - DemoEntitySize)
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

    public void DrawDemoEntity(in Entity entity, SpriteBatch spriteBatch)
    {
        var bounds = new Rectangle(
            (int)entity.entity_Pos.X,
            (int)entity.entity_Pos.Y,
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
