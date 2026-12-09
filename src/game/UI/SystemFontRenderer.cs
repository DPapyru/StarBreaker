#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FontStashSharp;
using FontStashSharp.Interfaces;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace StarBreaker.UI;

// TODO(#24): 迁移至资产管理类统一加载与释放字体资源
public sealed class SystemFontRenderer : IDisposable
{
        public const float DefaultFontSize = 18f;

        public static readonly string[] LocalFontFilenames =
        {
                "font.ttf",
                "font.ttc",
                "font.otf",
        };

        public static readonly string[] LocalFontExtensions =
        {
                ".ttf",
                ".ttc",
                ".otf",
        };

        public static readonly string[] DefaultSystemFontCandidates =
        {
                "/usr/share/fonts/truetype/droid/DroidSansFallbackFull.ttf",
                "/usr/share/fonts/truetype/wqy/wqy-microhei.ttc",
                "/usr/share/fonts/truetype/wqy/wqy-zenhei.ttc",
                "/usr/share/fonts/truetype/arphic/uming.ttc",
                "/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc",
                "/usr/share/fonts/opentype/noto/NotoSansCJK-Medium.ttc",
                "/usr/share/fonts/opentype/noto/NotoSansCJK-Bold.ttc",
                "/usr/share/fonts/noto-cjk/NotoSansCJK-Regular.ttc",
                "/usr/share/fonts/truetype/noto/NotoSans-Regular.ttf",
                "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
                "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
                "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf",
                "/usr/share/fonts/TTF/DejaVuSans.ttf",
                @"C:\Windows\Fonts\msyh.ttc",
                @"C:\Windows\Fonts\msyhbd.ttc",
                @"C:\Windows\Fonts\segoeui.ttf",
                @"C:\Windows\Fonts\arial.ttf",
                "/System/Library/Fonts/PingFang.ttc",
                "/System/Library/Fonts/Helvetica.ttc",
        };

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
                {
                        return new SystemFontRenderer();
                }

                if (fontPathOverride is not null)
                {
                        return TryCreateFromOverride(graphicsDevice, fontPathOverride);
                }

                foreach (string candidate in EnumerateCandidatePaths())
                {
                        if (!File.Exists(candidate))
                        {
                                continue;
                        }

                        SystemFontRenderer? loaded = TryLoadFont(graphicsDevice, candidate);
                        if (loaded is not null)
                        {
                                return loaded;
                        }
                }

                return new SystemFontRenderer();
        }

        public static SystemFontRenderer TryCreateFromOverride(
                GraphicsDevice graphicsDevice,
                string fontPathOverride
        )
        {
                if (string.IsNullOrWhiteSpace(fontPathOverride) || !File.Exists(fontPathOverride))
                {
                        return new SystemFontRenderer();
                }

                return TryLoadFont(graphicsDevice, fontPathOverride) ?? new SystemFontRenderer();
        }

        public static SystemFontRenderer? TryLoadFont(GraphicsDevice graphicsDevice, string path)
        {
                FnaTexture2DManager? textureManager = null;
                FontSystem? fontSystem = null;
                try
                {
                        byte[] fontBytes = File.ReadAllBytes(path);
                        if (fontBytes.Length == 0)
                        {
                                return null;
                        }

                        textureManager = new FnaTexture2DManager(graphicsDevice);
                        var renderer = new FnaFontStashRenderer(textureManager);
                        fontSystem = new FontSystem();
                        fontSystem.AddFont(fontBytes);
                        return new SystemFontRenderer(fontSystem, renderer, textureManager, path);
                }
                catch
                {
                        fontSystem?.Dispose();
                        textureManager?.Dispose();
                        return null;
                }
        }

        public static string? ResolveFontPath(
                string? baseDir = null,
                Func<string, bool>? fileExists = null,
                IEnumerable<string>? extraCandidates = null
        )
        {
                Func<string, bool> exists = fileExists ?? File.Exists;
                foreach (string candidate in EnumerateCandidatePaths(baseDir, extraCandidates))
                {
                        if (!string.IsNullOrWhiteSpace(candidate) && exists(candidate))
                        {
                                return candidate;
                        }
                }

                return null;
        }

        public static IEnumerable<string> EnumerateCandidatePaths(
                string? baseDir = null,
                IEnumerable<string>? extraCandidates = null
        )
        {
                IEnumerable<string> raw = EnumerateLocalOverrideCandidates(baseDir);
                if (extraCandidates is not null)
                {
                        raw = raw.Concat(extraCandidates);
                }

                raw = raw.Concat(DefaultSystemFontCandidates);
                return FilterUniqueCandidates(raw);
        }

        public static IEnumerable<string> FilterUniqueCandidates(IEnumerable<string> candidates)
        {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (string candidate in candidates)
                {
                        if (!string.IsNullOrWhiteSpace(candidate) && seen.Add(candidate))
                        {
                                yield return candidate;
                        }
                }
        }

        public static IEnumerable<string> EnumerateLocalOverrideCandidates(string? baseDir)
        {
                foreach (string root in GetSearchBaseDirs(baseDir))
                {
                        string assetsDir = Path.Combine(root, "assets");
                        string fontsDir = Path.Combine(assetsDir, "fonts");
                        foreach (string path in EnumerateDirectoryFonts(fontsDir))
                        {
                                yield return path;
                        }

                        foreach (string path in EnumerateDirectoryFonts(assetsDir))
                        {
                                yield return path;
                        }
                }
        }

        public static IEnumerable<string> EnumerateDirectoryFonts(string directory)
        {
                foreach (string filename in LocalFontFilenames)
                {
                        yield return Path.Combine(directory, filename);
                }

                if (!Directory.Exists(directory))
                {
                        yield break;
                }

                foreach (string file in GetSortedFontFiles(directory))
                {
                        yield return file;
                }
        }

        public static IEnumerable<string> GetSortedFontFiles(string directory)
        {
                try
                {
                        return Directory
                                .EnumerateFiles(directory)
                                .Where(IsSupportedFontExtension)
                                .OrderBy(path => path, StringComparer.Ordinal)
                                .ToArray();
                }
                catch
                {
                        return Array.Empty<string>();
                }
        }

        public static bool IsSupportedFontExtension(string path)
        {
                string ext = Path.GetExtension(path);
                return Array.Exists(
                        LocalFontExtensions,
                        candidate => string.Equals(ext, candidate, StringComparison.OrdinalIgnoreCase)
                );
        }

        public static IEnumerable<string> GetSearchBaseDirs(string? baseDir)
        {
                if (!string.IsNullOrWhiteSpace(baseDir))
                {
                        return new[] { baseDir };
                }

                return new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory };
        }

        public Vector2 MeasureText(string? text, float fontSize = DefaultFontSize)
        {
                if (!IsReady || string.IsNullOrEmpty(text) || !IsValidFontSize(fontSize))
                {
                        return Vector2.Zero;
                }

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
                {
                        return;
                }

                if (string.IsNullOrEmpty(text) || !IsValidFontSize(fontSize))
                {
                        return;
                }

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

        public static bool IsValidFontSize(float fontSize)
        {
                return !float.IsNaN(fontSize) && !float.IsInfinity(fontSize) && fontSize > 0f;
        }

        public void Dispose()
        {
                if (_disposed)
                {
                        return;
                }

                _disposed = true;
                _fontSystem?.Dispose();
                _fontSystem = null;
                _textureManager?.Dispose();
                _textureManager = null;
                _renderer = null;
        }

        public sealed class FnaTexture2DManager : ITexture2DManager, IDisposable
        {
                public readonly GraphicsDevice _graphicsDevice;
                public readonly List<Texture2D> _textures = new();

                public FnaTexture2DManager(GraphicsDevice graphicsDevice)
                {
                        _graphicsDevice = graphicsDevice;
                }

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
                        {
                                return new System.Drawing.Point(xnaTexture.Width, xnaTexture.Height);
                        }

                        return System.Drawing.Point.Empty;
                }

                public void SetTextureData(
                        object texture,
                        System.Drawing.Rectangle bounds,
                        byte[] data
                )
                {
                        if (texture is not Texture2D xnaTexture || xnaTexture.IsDisposed || data is null)
                        {
                                return;
                        }

                        if (bounds.Width <= 0 || bounds.Height <= 0)
                        {
                                return;
                        }

                        int byteCount = bounds.Width * bounds.Height * 4;
                        if (data.Length < byteCount)
                        {
                                return;
                        }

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
                                {
                                        texture.Dispose();
                                }
                        }

                        _textures.Clear();
                }
        }

        public sealed class FnaFontStashRenderer : IFontStashRenderer
        {
                public readonly FnaTexture2DManager _textureManager;
                public SpriteBatch? ActiveSpriteBatch;

                public FnaFontStashRenderer(FnaTexture2DManager textureManager)
                {
                        _textureManager = textureManager;
                }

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
