#nullable enable

using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StarBreaker.UI;

namespace StarBreaker;

public sealed class StarBreakerGame : Game
{
    public const int DemoEntityIndex = 0;
    public const int DemoEntitySize = 24;

    public SpriteBatch _spriteBatch = null!;
    public Texture2D _pixel = null!;
    public UiView _ui = null!;

    public StarBreakerGame()
    {
        new GraphicsDeviceManager(this);
        Window.Title = "StarBreaker";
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
        _ui = CreateDemoUi(_pixel);

        EntitySystem.Entities[DemoEntityIndex] = new Entity
        {
            entity_Pos = new Vector2(0, (GraphicsDevice.Viewport.Height - DemoEntitySize) / 2),
            active = true,
        };
        EntitySystem.SetBehavior(DemoEntityIndex, MoveDemoEntity);
        EntitySystem.SetDrawBehavior(DemoEntityIndex, DrawDemoEntity);
    }

    protected override void UnloadContent()
    {
        EntitySystem.Entities[DemoEntityIndex] = default;
        EntitySystem.SetBehavior(DemoEntityIndex, null);
        EntitySystem.SetDrawBehavior(DemoEntityIndex, null);
        _pixel?.Dispose();
        _spriteBatch?.Dispose();
    }

    protected override void Update(GameTime gameTime)
    {
        EntitySystem.Update();
        var mouse = Mouse.GetState();
        var pointer = new Point(mouse.X, mouse.Y);
        _ui.Update(
            IsActive && GraphicsDevice.Viewport.Bounds.Contains(pointer) ? pointer : null,
            mouse.LeftButton == ButtonState.Pressed
        );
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
        entity.entity_Pos.X += 2;
        if (entity.entity_Pos.X >= GraphicsDevice.Viewport.Width)
        {
            entity.entity_Pos.X = -DemoEntitySize;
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

    public static UiView CreateDemoUi(Texture2D pixel)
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
                    UiControls.InputField(pixel, new Rectangle(12, 60, 224, 36))
                )
            )
        );
    }
}
