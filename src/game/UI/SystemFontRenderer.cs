#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using FontStashSharp;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StarBreaker.Assets;

namespace StarBreaker.UI;

public sealed partial class SystemFontRenderer : IDisposable
{
        public const float DefaultFontSize = 18f;
        public const string AsciiCoverageProbeText = "Aa0:";
        public const string CjkCoverageProbeText = "设置";

        public readonly record struct LoadedFontEntry(
                string Path,
                byte[] Bytes,
                bool SupportsAscii,
                bool SupportsCjk
        );

        public FontSystem? _fontSystem;
        public FnaFontStashRenderer? _renderer;
        public FnaTexture2DManager? _textureManager;
        public bool _disposed;

        public SystemFontRenderer()
        {
        }

        public SystemFontRenderer(
                FontSystem? fontSystem,
                FnaFontStashRenderer? renderer,
                FnaTexture2DManager? textureManager,
                string? fontPath
        )
        {
                _fontSystem = fontSystem;
                _renderer = renderer;
                _textureManager = textureManager;
                FontPath = fontPath;
        }

        public bool IsReady => !_disposed && _fontSystem is not null && _renderer is not null;

        public string? FontPath { get; }

        public static SystemFontRenderer Create(
                GraphicsDevice? graphicsDevice,
                string? fontPathOverride = null
        )
        {
                if (graphicsDevice is null || graphicsDevice.IsDisposed)
                        return new SystemFontRenderer();

                if (fontPathOverride is not null)
                        return TryCreateFromOverride(graphicsDevice, fontPathOverride);

                List<LoadedFontEntry> entries = SelectStartupFonts();
                return TryCreateFromEntries(graphicsDevice, entries) ?? new SystemFontRenderer();
        }

        public static SystemFontRenderer CreateStrictFromFile(
                GraphicsDevice graphicsDevice,
                string path
        )
        {
                if (graphicsDevice is null || graphicsDevice.IsDisposed)
                {
                        throw new InvalidOperationException(
                                "SystemFontRenderer requires a valid, non-disposed GraphicsDevice."
                        );
                }

                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                {
                        throw new FileNotFoundException(
                                $"Font file was not found: '{path}'.",
                                path
                        );
                }

                byte[]? fontBytes = TryReadLoadableFontBytes(path);
                if (fontBytes is null || fontBytes.Length == 0)
                {
                        throw new InvalidDataException(
                                $"Font file '{path}' could not be read or is empty."
                        );
                }

                SystemFontRenderer? renderer = TryCreateFromEntries(
                        graphicsDevice,
                        [new LoadedFontEntry(path, fontBytes, false, false)]
                );
                if (renderer is null)
                {
                        throw new InvalidDataException(
                                $"Font file '{path}' is not a valid TrueType/OpenType font."
                        );
                }

                return renderer;
        }

        public static SystemFontRenderer LoadFromAssetContext(AssetLoadContext context)
        {
                ArgumentNullException.ThrowIfNull(context);
                GraphicsDevice graphicsDevice = context.RequireGraphicsDevice();
                string filePath = context.ResolveFilePath(LocalFontExtensions);
                return CreateStrictFromFile(graphicsDevice, filePath);
        }

        public static SystemFontRenderer TryCreateFromOverride(
                GraphicsDevice graphicsDevice,
                string fontPathOverride
        )
        {
                if (string.IsNullOrWhiteSpace(fontPathOverride) || !File.Exists(fontPathOverride))
                        return new SystemFontRenderer();

                return TryLoadFont(graphicsDevice, fontPathOverride) ?? new SystemFontRenderer();
        }

        public static SystemFontRenderer? TryLoadFont(GraphicsDevice graphicsDevice, string path)
        {
                byte[]? fontBytes = TryReadLoadableFontBytes(path);
                if (fontBytes is null)
                        return null;

                return TryCreateFromEntries(
                        graphicsDevice,
                        [new LoadedFontEntry(path, fontBytes, false, false)]
                );
        }

        public static SystemFontRenderer? TryCreateFromEntries(
                GraphicsDevice graphicsDevice,
                IReadOnlyList<LoadedFontEntry> entries
        )
        {
                if (entries.Count == 0)
                        return null;

                FnaTexture2DManager? textureManager = null;
                FontSystem? fontSystem = null;
                try
                {
                        textureManager = new FnaTexture2DManager(graphicsDevice);
                        var renderer = new FnaFontStashRenderer(textureManager);
                        fontSystem = new FontSystem();
                        foreach (LoadedFontEntry entry in entries)
                        {
                                fontSystem.AddFont(entry.Bytes);
                        }

                        return new SystemFontRenderer(fontSystem, renderer, textureManager, entries[0].Path);
                }
                catch
                {
                        fontSystem?.Dispose();
                        textureManager?.Dispose();
                        return null;
                }
        }

        public Vector2 MeasureText(string? text, float fontSize = DefaultFontSize)
        {
                if (!IsReady || string.IsNullOrEmpty(text) || !IsValidFontSize(fontSize))
                        return Vector2.Zero;

                DynamicSpriteFont font = _fontSystem!.GetFont(fontSize);
                System.Numerics.Vector2 size = font.MeasureString(text);
                return new Vector2(size.X, size.Y);
        }

        public void DrawText(
                SpriteBatch? spriteBatch,
                string? text,
                Vector2 position,
                Color color,
                float fontSize = DefaultFontSize
        )
        {
                if (!IsReady || spriteBatch is null || spriteBatch.IsDisposed)
                        return;

                if (string.IsNullOrEmpty(text) || !IsValidFontSize(fontSize))
                        return;

                DynamicSpriteFont font = _fontSystem!.GetFont(fontSize);
                _renderer!.ActiveSpriteBatch = spriteBatch;
                try
                {
                        var fsColor = new FSColor(color.R, color.G, color.B, color.A);
                        font.DrawText(
                                _renderer,
                                text,
                                new System.Numerics.Vector2(position.X, position.Y),
                                fsColor
                        );
                }
                finally
                {
                        _renderer.ActiveSpriteBatch = null;
                }
        }

        public static bool IsValidFontSize(float fontSize) => !float.IsNaN(fontSize) && !float.IsInfinity(fontSize) && fontSize > 0f;

        public void Dispose()
        {
                if (_disposed)
                        return;

                _disposed = true;
                _fontSystem?.Dispose();
                _fontSystem = null;
                _textureManager?.Dispose();
                _textureManager = null;
                _renderer = null;
        }
}
