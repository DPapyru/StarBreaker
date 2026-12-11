#nullable enable

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FontStashSharp;
using FontStashSharp.Interfaces;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StarBreaker.Assets;

namespace StarBreaker.UI;

public sealed class SystemFontRenderer : IDisposable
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
                "/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc",
                "/usr/share/fonts/opentype/noto/NotoSansCJK-Medium.ttc",
                "/usr/share/fonts/opentype/noto/NotoSansCJK-Bold.ttc",
                "/usr/share/fonts/noto-cjk/NotoSansCJK-Regular.ttc",
                "/usr/share/fonts/truetype/arphic/uming.ttc",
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
                {
                        return new SystemFontRenderer();
                }

                return TryLoadFont(graphicsDevice, fontPathOverride) ?? new SystemFontRenderer();
        }

        public static SystemFontRenderer? TryLoadFont(GraphicsDevice graphicsDevice, string path)
        {
                byte[]? fontBytes = TryReadLoadableFontBytes(path);
                if (fontBytes is null)
                {
                        return null;
                }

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
                {
                        return null;
                }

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

        public static List<LoadedFontEntry> SelectStartupFonts(
                string? baseDir = null,
                Func<string, bool>? fileExists = null,
                IEnumerable<string>? extraCandidates = null,
                Func<string, byte[]>? readAllBytes = null
        )
        {
                Func<string, bool> exists = fileExists ?? File.Exists;
                var seenPaths = new HashSet<string>(StringComparer.Ordinal);
                var selectedLocal = new List<LoadedFontEntry>();
                var hasAscii = false;
                var hasCjk = false;

                AddNeededCandidates(
                        EnumerateLocalOverrideCandidates(baseDir),
                        exists,
                        readAllBytes,
                        seenPaths,
                        selectedLocal,
                        ref hasAscii,
                        ref hasCjk,
                        deferTtcForAscii: false
                );

                List<LoadedFontEntry> selectedSystem = CollectSystemFallbackEntries(
                        extraCandidates,
                        exists,
                        readAllBytes,
                        seenPaths,
                        ref hasAscii,
                        ref hasCjk
                );

                return MergeOrderedFonts(selectedLocal, selectedSystem);
        }

        public static List<LoadedFontEntry> CollectSystemFallbackEntries(
                IEnumerable<string>? extraCandidates,
                Func<string, bool> exists,
                Func<string, byte[]>? readAllBytes,
                HashSet<string> seenPaths,
                ref bool hasAscii,
                ref bool hasCjk
        )
        {
                var selectedSystem = new List<LoadedFontEntry>();
                if (hasAscii && hasCjk)
                {
                        return selectedSystem;
                }

                IEnumerable<string> fallbackCandidates = EnumerateSystemAndExtraCandidates(extraCandidates);

                AddNeededCandidates(
                        fallbackCandidates,
                        exists,
                        readAllBytes,
                        seenPaths,
                        selectedSystem,
                        ref hasAscii,
                        ref hasCjk,
                        deferTtcForAscii: true
                );

                if (!hasAscii)
                {
                        AddNeededCandidates(
                                fallbackCandidates,
                                exists,
                                readAllBytes,
                                seenPaths,
                                selectedSystem,
                                ref hasAscii,
                                ref hasCjk,
                                deferTtcForAscii: false
                        );
                }

                return selectedSystem;
        }

        public static IEnumerable<string> EnumerateSystemAndExtraCandidates(
                IEnumerable<string>? extraCandidates
        )
        {
                return extraCandidates is not null
                        ? extraCandidates.Concat(DefaultSystemFontCandidates)
                        : DefaultSystemFontCandidates;
        }

        public static List<LoadedFontEntry> MergeOrderedFonts(
                List<LoadedFontEntry> localEntries,
                List<LoadedFontEntry> systemEntries
        )
        {
                var merged = new List<LoadedFontEntry>(localEntries.Count + systemEntries.Count);
                merged.AddRange(localEntries);

                foreach (LoadedFontEntry entry in systemEntries)
                {
                        if (entry.SupportsAscii)
                        {
                                merged.Add(entry);
                        }
                }

                foreach (LoadedFontEntry entry in systemEntries)
                {
                        if (!entry.SupportsAscii)
                        {
                                merged.Add(entry);
                        }
                }

                return merged;
        }

        public static void AddNeededCandidates(
                IEnumerable<string> candidates,
                Func<string, bool> exists,
                Func<string, byte[]>? readAllBytes,
                HashSet<string> seenPaths,
                List<LoadedFontEntry> selected,
                ref bool hasAscii,
                ref bool hasCjk,
                bool deferTtcForAscii
        )
        {
                foreach (string candidate in candidates)
                {
                        if (hasAscii && hasCjk)
                        {
                                break;
                        }

                        if (
                                IsDeferredTtcCandidate(candidate, deferTtcForAscii, hasAscii, hasCjk)
                                || ShouldSkipCandidate(candidate, exists, seenPaths)
                        )
                        {
                                continue;
                        }

                        if (TryLoadFontEntry(candidate, readAllBytes) is not LoadedFontEntry loaded)
                        {
                                continue;
                        }

                        if (!NeedsEntryContribution(selected, loaded, hasAscii, hasCjk))
                        {
                                continue;
                        }

                        selected.Add(loaded);
                        hasAscii |= loaded.SupportsAscii;
                        hasCjk |= loaded.SupportsCjk;
                }
        }

        public static bool IsDeferredTtcCandidate(
                string candidate,
                bool deferTtcForAscii,
                bool hasAscii,
                bool hasCjk
        )
        {
                return deferTtcForAscii
                        && hasCjk
                        && !hasAscii
                        && candidate.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase);
        }

        public static bool ShouldSkipCandidate(
                string candidate,
                Func<string, bool> exists,
                HashSet<string> seenPaths
        )
        {
                if (string.IsNullOrWhiteSpace(candidate))
                {
                        return true;
                }

                if (!exists(candidate))
                {
                        return true;
                }

                return !seenPaths.Add(candidate);
        }

        public static bool NeedsEntryContribution(
                IReadOnlyList<LoadedFontEntry> selected,
                LoadedFontEntry loaded,
                bool hasAscii,
                bool hasCjk
        )
        {
                return selected.Count == 0
                        || (!hasAscii && loaded.SupportsAscii)
                        || (!hasCjk && loaded.SupportsCjk);
        }

        public static LoadedFontEntry? TryLoadFontEntry(
                string path,
                Func<string, byte[]>? readAllBytes = null
        )
        {
                byte[]? fontBytes = TryReadLoadableFontBytes(path, readAllBytes);
                if (fontBytes is null)
                {
                        return null;
                }

                try
                {
                        using var fontSystem = new FontSystem();
                        fontSystem.AddFont(fontBytes);
                        DynamicSpriteFont font = fontSystem.GetFont(DefaultFontSize);
                        return new LoadedFontEntry(
                                path,
                                fontBytes,
                                HasAllGlyphs(font, AsciiCoverageProbeText),
                                HasAllGlyphs(font, CjkCoverageProbeText)
                        );
                }
                catch
                {
                        return null;
                }
        }

        public static bool HasAllGlyphs(DynamicSpriteFont font, string sampleText)
        {
                foreach (char ch in sampleText)
                {
                        Bounds bounds = font.TextBounds(ch.ToString(), System.Numerics.Vector2.Zero);
                        if (bounds.X2 <= bounds.X || bounds.Y2 <= bounds.Y)
                        {
                                return false;
                        }
                }

                return true;
        }

        public static byte[]? TryReadLoadableFontBytes(
                string path,
                Func<string, byte[]>? readAllBytes = null
        )
        {
                if (string.IsNullOrWhiteSpace(path))
                {
                        return null;
                }

                byte[] rawBytes;
                try
                {
                        rawBytes = (readAllBytes ?? File.ReadAllBytes)(path);
                }
                catch
                {
                        return null;
                }

                if (rawBytes.Length == 0)
                {
                        return null;
                }

                return IsTrueTypeCollection(rawBytes)
                        ? ExtractTtcFont(rawBytes)
                        : rawBytes;
        }

        public static bool IsTrueTypeCollection(ReadOnlySpan<byte> data)
        {
                return data.Length >= 16
                        && data[0] == (byte)'t'
                        && data[1] == (byte)'t'
                        && data[2] == (byte)'c'
                        && data[3] == (byte)'f';
        }

        public static byte[]? ExtractTtcFont(byte[]? ttcBytes, int fontIndex = 0)
        {
                if (ttcBytes is null || !IsTrueTypeCollection(ttcBytes))
                {
                        return null;
                }

                uint numFonts = BinaryPrimitives.ReadUInt32BigEndian(ttcBytes.AsSpan(8, 4));
                if ((uint)fontIndex >= numFonts || 16 + fontIndex * 4 > ttcBytes.Length)
                {
                        return null;
                }

                uint rawHeaderOffset = BinaryPrimitives.ReadUInt32BigEndian(
                        ttcBytes.AsSpan(12 + fontIndex * 4, 4)
                );
                if (rawHeaderOffset > (uint)(ttcBytes.Length - 12))
                {
                        return null;
                }

                int headerOffset = (int)rawHeaderOffset;
                int numTables = BinaryPrimitives.ReadUInt16BigEndian(ttcBytes.AsSpan(headerOffset + 4, 2));
                int totalSize = CalculateExtractedSfntSize(ttcBytes, headerOffset, numTables);
                if (totalSize <= 0)
                {
                        return null;
                }

                return CopyTtcTables(ttcBytes, headerOffset, numTables, totalSize);
        }

        public static int CalculateExtractedSfntSize(
                byte[] ttcBytes,
                int headerOffset,
                int numTables
        )
        {
                int directoryBytes = 12 + numTables * 16;
                if (headerOffset + directoryBytes > ttcBytes.Length)
                {
                        return -1;
                }

                long totalSize = directoryBytes;
                for (int i = 0; i < numTables; ++i)
                {
                        int entryPos = headerOffset + 12 + i * 16;
                        uint srcOffset = BinaryPrimitives.ReadUInt32BigEndian(ttcBytes.AsSpan(entryPos + 8, 4));
                        uint length = BinaryPrimitives.ReadUInt32BigEndian(ttcBytes.AsSpan(entryPos + 12, 4));
                        if (srcOffset > (uint)ttcBytes.Length || length > (uint)ttcBytes.Length - srcOffset)
                        {
                                return -1;
                        }

                        totalSize += (length + 3L) & ~3L;
                        if (totalSize > int.MaxValue)
                        {
                                return -1;
                        }
                }

                return (int)totalSize;
        }

        public static byte[] CopyTtcTables(
                byte[] ttcBytes,
                int headerOffset,
                int numTables,
                int totalSize
        )
        {
                int directoryBytes = 12 + numTables * 16;
                var sfnt = new byte[totalSize];
                Buffer.BlockCopy(ttcBytes, headerOffset, sfnt, 0, directoryBytes);
                int writeCursor = directoryBytes;

                for (int i = 0; i < numTables; ++i)
                {
                        int entryPos = 12 + i * 16;
                        int srcOffset = (int)BinaryPrimitives.ReadUInt32BigEndian(sfnt.AsSpan(entryPos + 8, 4));
                        int length = (int)BinaryPrimitives.ReadUInt32BigEndian(sfnt.AsSpan(entryPos + 12, 4));
                        BinaryPrimitives.WriteUInt32BigEndian(sfnt.AsSpan(entryPos + 8, 4), (uint)writeCursor);
                        Buffer.BlockCopy(ttcBytes, srcOffset, sfnt, writeCursor, length);
                        writeCursor += (length + 3) & ~3;
                }

                return sfnt;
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
                foreach (string assetsDir in GetSearchAssetsDirs(baseDir))
                {
                        foreach (string path in EnumerateAssetsDirectoryFonts(assetsDir))
                        {
                                yield return path;
                        }
                }
        }

        public static IEnumerable<string> GetSearchAssetsDirs(string? baseDir)
        {
                if (!string.IsNullOrWhiteSpace(baseDir))
                {
                        yield return Path.Combine(baseDir, "assets");
                        yield break;
                }

                if (!string.IsNullOrWhiteSpace(AssetManager.RootDirectory))
                {
                        yield return AssetManager.RootDirectory;
                }

                foreach (string root in GetSearchBaseDirs(null))
                {
                        yield return Path.Combine(root, "assets");
                }
        }

        public static IEnumerable<string> EnumerateAssetsDirectoryFonts(string assetsDir)
        {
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
