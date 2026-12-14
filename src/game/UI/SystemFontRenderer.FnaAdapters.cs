#nullable enable

using System;
using System.Collections.Generic;
using FontStashSharp;
using FontStashSharp.Interfaces;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace StarBreaker.UI;

public sealed partial class SystemFontRenderer
{
        public sealed class FnaTexture2DManager : ITexture2DManager, IDisposable
        {
                public readonly GraphicsDevice _graphicsDevice;
                public readonly List<Texture2D> _textures = new();

                public FnaTexture2DManager(GraphicsDevice graphicsDevice) => _graphicsDevice = graphicsDevice;

                public object CreateTexture(int width, int height)
                {
                        var texture = new Texture2D(
                                _graphicsDevice,
                                width,
                                height,
                                false,
                                SurfaceFormat.Color
                        );
                        _textures.Add(texture);
                        return texture;
                }

                public System.Drawing.Point GetTextureSize(object texture)
                {
                        if (texture is Texture2D xnaTexture)
                                return new System.Drawing.Point(xnaTexture.Width, xnaTexture.Height);

                        return System.Drawing.Point.Empty;
                }

                public void SetTextureData(
                        object texture,
                        System.Drawing.Rectangle bounds,
                        byte[] data
                )
                {
                        if (texture is not Texture2D xnaTexture || xnaTexture.IsDisposed || data is null)
                                return;

                        if (bounds.Width <= 0 || bounds.Height <= 0)
                                return;

                        int byteCount = bounds.Width * bounds.Height * 4;
                        if (data.Length < byteCount)
                                return;

                        var targetBounds = new Rectangle(
                                bounds.X,
                                bounds.Y,
                                bounds.Width,
                                bounds.Height
                        );
                        xnaTexture.SetData(0, targetBounds, data, 0, byteCount);
                }

                public void Dispose()
                {
                        foreach (Texture2D texture in _textures)
                        {
                                if (!texture.IsDisposed)
                                        texture.Dispose();
                        }

                        _textures.Clear();
                }
        }

        public sealed class FnaFontStashRenderer : IFontStashRenderer
        {
                public readonly FnaTexture2DManager _textureManager;
                public SpriteBatch? ActiveSpriteBatch;

                public FnaFontStashRenderer(FnaTexture2DManager textureManager) => _textureManager = textureManager;

                public ITexture2DManager TextureManager => _textureManager;

                public void Draw(
                        object texture,
                        System.Numerics.Vector2 pos,
                        System.Drawing.Rectangle? src,
                        FSColor color,
                        float rotation,
                        System.Numerics.Vector2 scale,
                        float depth
                )
                {
                        if (
                                ActiveSpriteBatch is null
                                || texture is not Texture2D xnaTexture
                                || xnaTexture.IsDisposed
                        )
                        {
                                return;
                        }

                        Rectangle? sourceRectangle = src is System.Drawing.Rectangle rect
                                ? new Rectangle(rect.X, rect.Y, rect.Width, rect.Height)
                                : null;

                        ActiveSpriteBatch.Draw(
                                xnaTexture,
                                new Vector2(pos.X, pos.Y),
                                sourceRectangle,
                                new Color(color.R, color.G, color.B, color.A),
                                rotation,
                                Vector2.Zero,
                                new Vector2(scale.X, scale.Y),
                                SpriteEffects.None,
                                depth
                        );
                }
        }
}
