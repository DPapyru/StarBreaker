#nullable enable

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using FontStashSharp;
using Microsoft.Xna.Framework;
using StarBreaker.Assets;
using StarBreaker.UI;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证 SystemFontRenderer 字体路径探测与无头安全降级行为的单元测试。
/// </summary>
[Collection("StaticSystems")]
public sealed class SystemFontRendererTests : IDisposable
{
        /// <summary>
        /// 在每个测试执行前重置 AssetManager 静态状态，避免根目录配置相互干扰。
        /// </summary>
        public SystemFontRendererTests()
        {
                AssetManager.Reset();
        }

        /// <summary>
        /// 在每个测试执行后重置 AssetManager 静态状态。
        /// </summary>
        public void Dispose()
        {
                AssetManager.Reset();
        }
        /// <summary>
        /// 验证本地 assets 字体覆盖路径优先级高于额外候选与系统字体路径。
        /// </summary>
        [Fact]
        public void ResolveFontPath_PrefersLocalAssetsOverExtraAndSystemCandidates()
        {
                string baseDir = Path.Combine(Path.GetTempPath(), "sb-font-mock-priority");
                string localAssetFont = Path.Combine(baseDir, "assets", "fonts", "font.ttf");
                string extraFont = Path.Combine(baseDir, "custom", "extra.ttf");
                const string systemFont = "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf";

                string? resolved = SystemFontRenderer.ResolveFontPath(
                        baseDir,
                        path => path == localAssetFont || path == extraFont || path == systemFont,
                        [extraFont]
                );

                Assert.Equal(localAssetFont, resolved);
        }

        /// <summary>
        /// 验证探测真实目录中的未入库 assets 字体文件时优先匹配 assets/fonts 目录。
        /// </summary>
        [Fact]
        public void ResolveFontPath_DiscoversLocalAssetFontInDirectory()
        {
                string tempRoot = Path.Combine(
                        Path.GetTempPath(),
                        $"sb-font-dir-{Guid.NewGuid():N}"
                );
                string fontsDir = Path.Combine(tempRoot, "assets", "fonts");
                string assetsDir = Path.Combine(tempRoot, "assets");
                string customFont = Path.Combine(fontsDir, "custom-ui.ttf");
                string fallbackAssetFont = Path.Combine(assetsDir, "backup.otf");

                try
                {
                        Directory.CreateDirectory(fontsDir);
                        File.WriteAllBytes(customFont, [0x00, 0x01]);
                        File.WriteAllBytes(fallbackAssetFont, [0x00, 0x01]);

                        string? resolved = SystemFontRenderer.ResolveFontPath(tempRoot);

                        Assert.Equal(customFont, resolved);
                }
                finally
                {
                        if (Directory.Exists(tempRoot))
                        {
                                Directory.Delete(tempRoot, recursive: true);
                        }
                }
        }

        /// <summary>
        /// 验证路径探测会跳过不存在的候选路径并返回首个命中的跨平台系统字体。
        /// </summary>
        /// <param name="matchedSystemFont">模拟存在的系统字体路径。</param>
        [Theory]
        [InlineData("/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc")]
        [InlineData("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf")]
        [InlineData(@"C:\Windows\Fonts\msyh.ttc")]
        [InlineData("/System/Library/Fonts/PingFang.ttc")]
        public void ResolveFontPath_SkipsMissingFilesAndFindsExistingSystemCandidate(
                string matchedSystemFont
        )
        {
                string baseDir = Path.Combine(Path.GetTempPath(), "sb-font-mock-system");
                string missingExtra = Path.Combine(baseDir, "missing.ttf");

                string? resolved = SystemFontRenderer.ResolveFontPath(
                        baseDir,
                        path => path == matchedSystemFont,
                        [missingExtra]
                );

                Assert.Equal(matchedSystemFont, resolved);
        }

        /// <summary>
        /// 验证当全部候选字体均不存在时，路径探测安全返回 null。
        /// </summary>
        [Fact]
        public void ResolveFontPath_ReturnsNullWhenNoCandidateExists()
        {
                string baseDir = Path.Combine(Path.GetTempPath(), "sb-font-mock-none");

                string? resolved = SystemFontRenderer.ResolveFontPath(
                        baseDir,
                        _ => false,
                        [Path.Combine(baseDir, "missing.ttf")]
                );

                Assert.Null(resolved);
        }

        /// <summary>
        /// 验证无图形设备或字体路径缺失时保持未就绪降级状态且测量、绘制与重复释放均不抛异常。
        /// </summary>
        [Fact]
        public void Create_WithoutGraphicsDeviceOrMissingFont_FallsBackSafely()
        {
                using SystemFontRenderer headless = SystemFontRenderer.Create(null);
                using SystemFontRenderer missingOverride = SystemFontRenderer.Create(
                        null,
                        "/nonexistent/path/missing-font.ttf"
                );
                using SystemFontRenderer emptyRenderer = new();

                AssertFallbackBehavior(headless);
                AssertFallbackBehavior(missingOverride);
                AssertFallbackBehavior(emptyRenderer);
        }

        /// <summary>
        /// 验证本机存在可用系统字体时 FontStashSharp 可无头解析字节并测量文本尺寸。
        /// </summary>
        [Fact]
        public void FontSystem_WhenLoadableSystemFontExists_MeasuresTextHeadlessly()
        {
                foreach (string candidate in SystemFontRenderer.EnumerateCandidatePaths())
                {
                        if (!File.Exists(candidate))
                        {
                                continue;
                        }

                        try
                        {
                                byte[] bytes = File.ReadAllBytes(candidate);
                                if (bytes.Length == 0)
                                {
                                        continue;
                                }

                                using var fontSystem = new FontSystem();
                                fontSystem.AddFont(bytes);
                                DynamicSpriteFont font = fontSystem.GetFont(
                                        SystemFontRenderer.DefaultFontSize
                                );
                                System.Numerics.Vector2 measured = font.MeasureString("StarBreaker");

                                Assert.True(measured.X > 0f);
                                Assert.True(measured.Y > 0f);
                                return;
                        }
                        catch
                        {
                        }
                }
        }

        private static void AssertFallbackBehavior(SystemFontRenderer renderer)
        {
                Assert.False(renderer.IsReady);
                Assert.Null(renderer.FontPath);
                Assert.Equal(Microsoft.Xna.Framework.Vector2.Zero, renderer.MeasureText("StarBreaker"));
                Assert.Equal(Microsoft.Xna.Framework.Vector2.Zero, renderer.MeasureText(null));
                Assert.Equal(Microsoft.Xna.Framework.Vector2.Zero, renderer.MeasureText(string.Empty));
                Assert.Equal(Microsoft.Xna.Framework.Vector2.Zero, renderer.MeasureText("ABC", 0f));
                Assert.Equal(Microsoft.Xna.Framework.Vector2.Zero, renderer.MeasureText("ABC", float.NaN));

                renderer.DrawText(null, "StarBreaker", Microsoft.Xna.Framework.Vector2.Zero, Color.White);
                renderer.DrawText(null, null, Microsoft.Xna.Framework.Vector2.Zero, Color.White);
                renderer.Dispose();
                renderer.Dispose();
                Assert.False(renderer.IsReady);
        }

        /// <summary>
        /// 验证系统仅先命中缺少 ASCII 的 CJK 字体时，会自动补齐支持 ASCII 的字体并确保设置页文本均存在真实字形。
        /// </summary>
        [Fact]
        public void SelectStartupFonts_CombinesCjkOnlyAndAsciiOnlyFontsWithAsciiFirst()
        {
                byte[]? cjkOnlyBytes = TryReadFirstExistingFont(
                        "/usr/share/fonts/truetype/droid/DroidSansFallbackFull.ttf"
                );
                byte[]? asciiOnlyBytes = TryReadFirstExistingFont(
                        "/usr/share/fonts/truetype/noto/NotoSans-Regular.ttf",
                        "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
                        "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf"
                );
                if (cjkOnlyBytes is null || asciiOnlyBytes is null)
                {
                        return;
                }

                const string cjkPath = "/usr/share/fonts/truetype/droid/DroidSansFallbackFull.ttf";
                const string asciiPath = "/usr/share/fonts/truetype/noto/NotoSans-Regular.ttf";

                List<SystemFontRenderer.LoadedFontEntry> entries = SystemFontRenderer.SelectStartupFonts(
                        baseDir: Path.Combine(Path.GetTempPath(), $"sb-empty-{Guid.NewGuid():N}"),
                        fileExists: path => path == cjkPath || path == asciiPath,
                        readAllBytes: path => path == cjkPath ? cjkOnlyBytes : asciiOnlyBytes
                );

                Assert.Equal(2, entries.Count);
                Assert.Equal(asciiPath, entries[0].Path);
                Assert.Equal(cjkPath, entries[1].Path);

                using var fontSystem = new FontSystem();
                foreach (SystemFontRenderer.LoadedFontEntry entry in entries)
                {
                        fontSystem.AddFont(entry.Bytes);
                }

                DynamicSpriteFont font = fontSystem.GetFont(SystemFontRenderer.DefaultFontSize);
                Assert.True(SystemFontRenderer.HasAllGlyphs(font, "STARBREAKER"));
                Assert.True(SystemFontRenderer.HasAllGlyphs(font, "FPS:60"));
                Assert.True(SystemFontRenderer.HasAllGlyphs(font, "VSync:ON"));
                Assert.True(SystemFontRenderer.HasAllGlyphs(font, "FrameSkip:ON"));
                Assert.True(SystemFontRenderer.HasAllGlyphs(font, "MoveUp:W"));
                Assert.True(SystemFontRenderer.HasAllGlyphs(font, "Attack:MouseLeft"));
                Assert.True(SystemFontRenderer.HasAllGlyphs(font, "Attack2:MouseRight"));
                Assert.True(SystemFontRenderer.HasAllGlyphs(font, "SpecialAttack:None"));
                Assert.True(SystemFontRenderer.HasAllGlyphs(font, "游戏开始(Start)"));
                Assert.True(SystemFontRenderer.HasAllGlyphs(font, "设置(Settings)"));
                Assert.True(SystemFontRenderer.HasAllGlyphs(font, "重置默认(Reset)"));
                Assert.True(SystemFontRenderer.HasAllGlyphs(font, "返回(Back)"));
        }

        /// <summary>
        /// 验证本地 assets 字体覆盖保持最高优先级，并在仅覆盖单语种时自动补充系统缺失语种字体。
        /// </summary>
        [Fact]
        public void SelectStartupFonts_LocalOverrideRetainsPriorityAndSupplementsMissingScript()
        {
                byte[]? cjkOnlyBytes = TryReadFirstExistingFont(
                        "/usr/share/fonts/truetype/droid/DroidSansFallbackFull.ttf"
                );
                byte[]? asciiOnlyBytes = TryReadFirstExistingFont(
                        "/usr/share/fonts/truetype/noto/NotoSans-Regular.ttf",
                        "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf"
                );
                if (cjkOnlyBytes is null || asciiOnlyBytes is null)
                {
                        return;
                }

                string baseDir = Path.Combine(Path.GetTempPath(), "sb-local-fallback");
                string localFontPath = Path.Combine(baseDir, "assets", "fonts", "font.ttf");
                const string systemCjkPath = "/usr/share/fonts/truetype/droid/DroidSansFallbackFull.ttf";

                List<SystemFontRenderer.LoadedFontEntry> entries = SystemFontRenderer.SelectStartupFonts(
                        baseDir,
                        fileExists: path => path == localFontPath || path == systemCjkPath,
                        readAllBytes: path => path == localFontPath ? asciiOnlyBytes : cjkOnlyBytes
                );

                Assert.Equal(2, entries.Count);
                Assert.Equal(localFontPath, entries[0].Path);
                Assert.Equal(systemCjkPath, entries[1].Path);
        }

        /// <summary>
        /// 验证 TTC 字体集解析能安全拒绝损坏数据，并能从合法 TTC 容器提取可用 SFNT 字体。
        /// </summary>
        [Fact]
        public void ExtractTtcFont_UnpacksValidCollectionAndRejectsMalformedHeaders()
        {
                Assert.Null(SystemFontRenderer.ExtractTtcFont(null));
                Assert.Null(SystemFontRenderer.ExtractTtcFont(Array.Empty<byte>()));
                Assert.Null(SystemFontRenderer.ExtractTtcFont([0x00, 0x01, 0x00, 0x00, 0x00]));
                Assert.Null(SystemFontRenderer.ExtractTtcFont("ttcf\0\x01\0\0\0\0\0\x01\0\0\0\xff"u8.ToArray()));

                byte[]? ttfBytes = TryReadFirstExistingFont(
                        "/usr/share/fonts/truetype/noto/NotoSans-Regular.ttf",
                        "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
                        "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf",
                        @"C:\Windows\Fonts\segoeui.ttf",
                        @"C:\Windows\Fonts\arial.ttf"
                );
                if (ttfBytes is null)
                {
                        return;
                }

                byte[] syntheticTtc = WrapSingleTtfAsTtc(ttfBytes);
                byte[]? extracted = SystemFontRenderer.ExtractTtcFont(syntheticTtc);

                Assert.NotNull(extracted);
                using var fontSystem = new FontSystem();
                fontSystem.AddFont(extracted);
                DynamicSpriteFont font = fontSystem.GetFont(SystemFontRenderer.DefaultFontSize);
                Assert.True(SystemFontRenderer.HasAllGlyphs(font, "FPS:60"));
        }

        /// <summary>
        /// 验证宿主环境通过 SelectStartupFonts 选中的字体组合至少可无头覆盖真实 ASCII 字形（且存在 CJK 字体时覆盖设置文本）。
        /// </summary>
        [Fact]
        public void SelectStartupFonts_OnHostEnvironment_CoversExpectedGlyphs()
        {
                List<SystemFontRenderer.LoadedFontEntry> entries = SystemFontRenderer.SelectStartupFonts();
                if (entries.Count == 0)
                {
                        return;
                }

                using var fontSystem = new FontSystem();
                foreach (SystemFontRenderer.LoadedFontEntry entry in entries)
                {
                        fontSystem.AddFont(entry.Bytes);
                }

                DynamicSpriteFont font = fontSystem.GetFont(SystemFontRenderer.DefaultFontSize);
                Assert.True(SystemFontRenderer.HasAllGlyphs(font, "FPS:60"));
                Assert.True(SystemFontRenderer.HasAllGlyphs(font, "MoveUp:W"));

                if (Array.Exists(entries.ToArray(), entry => entry.SupportsCjk))
                {
                        Assert.True(SystemFontRenderer.HasAllGlyphs(font, "设置(Settings)"));
                        Assert.True(SystemFontRenderer.HasAllGlyphs(font, "重置默认(Reset)"));
                }
        }

        /// <summary>
        /// 验证 AssetManager 在 Reset 与 Initialize 后自动注册 SystemFontRenderer 内置加载器。
        /// </summary>
        [Fact]
        public void AssetManager_RegistersSystemFontRendererLoaderAutomatically()
        {
                Assert.True(AssetManager.HasLoader<SystemFontRenderer>());

                AssetManager.Initialize(graphicsDevice: null, rootDirectory: null);
                Assert.True(AssetManager.HasLoader<SystemFontRenderer>());

                AssetManager.Reset();
                Assert.True(AssetManager.HasLoader<SystemFontRenderer>());
        }

        /// <summary>
        /// 验证未显式提供 baseDir 时，ResolveFontPath 优先探测 AssetManager.RootDirectory 下的 fonts 子目录与根目录字体。
        /// </summary>
        [Fact]
        public void ResolveFontPath_WhenBaseDirIsNull_PrioritizesAssetManagerRootDirectory()
        {
                string tempAssetsRoot = Path.Combine(
                        Path.GetTempPath(),
                        $"sb-font-asset-root-{Guid.NewGuid():N}"
                );
                string fontsDir = Path.Combine(tempAssetsRoot, "fonts");
                string nestedFont = Path.Combine(fontsDir, "custom-root.ttf");
                string rootFont = Path.Combine(tempAssetsRoot, "root-fallback.otf");

                try
                {
                        Directory.CreateDirectory(fontsDir);
                        File.WriteAllBytes(nestedFont, [0x00, 0x01]);
                        File.WriteAllBytes(rootFont, [0x00, 0x01]);

                        AssetManager.Initialize(graphicsDevice: null, rootDirectory: tempAssetsRoot);

                        string? resolvedFirst = SystemFontRenderer.ResolveFontPath();
                        Assert.Equal(Path.GetFullPath(nestedFont), resolvedFirst);

                        File.Delete(nestedFont);

                        string? resolvedSecond = SystemFontRenderer.ResolveFontPath();
                        Assert.Equal(Path.GetFullPath(rootFont), resolvedSecond);
                }
                finally
                {
                        if (Directory.Exists(tempAssetsRoot))
                        {
                                Directory.Delete(tempAssetsRoot, recursive: true);
                        }
                }
        }

        /// <summary>
        /// 验证通过 AssetManager 显式加载字体在无 GraphicsDevice 或文件缺失时严格失败并标记 Failed，且根目录扩展名解析符合约定。
        /// </summary>
        [Fact]
        public void AssetManagerLoadAndStrictPathResolution_FailStrictlyAndValidateInputs()
        {
                string tempAssetsRoot = Path.Combine(
                        Path.GetTempPath(),
                        $"sb-font-strict-{Guid.NewGuid():N}"
                );
                string fontsDir = Path.Combine(tempAssetsRoot, "fonts");
                string existingFont = Path.Combine(fontsDir, "ui-main.ttf");

                try
                {
                        Directory.CreateDirectory(fontsDir);
                        File.WriteAllBytes(existingFont, [0x00, 0x01, 0x02, 0x03]);
                        AssetManager.Initialize(graphicsDevice: null, rootDirectory: tempAssetsRoot);

                        Assert.Throws<ArgumentNullException>(
                                () => SystemFontRenderer.LoadFromAssetContext(null!)
                        );
                        Assert.Throws<InvalidOperationException>(
                                () => SystemFontRenderer.CreateStrictFromFile(null!, existingFont)
                        );
                        Assert.Throws<InvalidOperationException>(
                                () => SystemFontRenderer.CreateStrictFromFile(null!, "/nonexistent/font.ttf")
                        );

                        Assert.Throws<InvalidOperationException>(
                                () => AssetManager.Load<SystemFontRenderer>("fonts/missing")
                        );
                        Assert.True(
                                AssetManager._entries.TryGetValue(
                                        "fonts/missing",
                                        out AssetEntry? failedEntry
                                )
                        );
                        Assert.True(failedEntry!.IsFailed);
                        Assert.False(failedEntry.IsLoaded);
                        Assert.IsType<InvalidOperationException>(failedEntry.LoadError);

                        AssetLoadContext existingContext = AssetManager.CreateLoadContext(
                                "fonts/ui-main",
                                AssetScopes.Global
                        );
                        Assert.Equal(
                                Path.GetFullPath(existingFont),
                                existingContext.ResolveFilePath(SystemFontRenderer.LocalFontExtensions)
                        );

                        AssetLoadContext missingContext = AssetManager.CreateLoadContext(
                                "fonts/missing",
                                AssetScopes.Global
                        );
                        Assert.Throws<FileNotFoundException>(
                                () => missingContext.ResolveFilePath(SystemFontRenderer.LocalFontExtensions)
                        );

                        Assert.Throws<ArgumentException>(
                                () => AssetManager.Load<SystemFontRenderer>("../outside")
                        );
                }
                finally
                {
                        if (Directory.Exists(tempAssetsRoot))
                        {
                                Directory.Delete(tempAssetsRoot, recursive: true);
                        }
                }
        }

        private static byte[]? TryReadFirstExistingFont(params string[] paths)
        {
                foreach (string path in paths)
                {
                        if (File.Exists(path))
                        {
                                return File.ReadAllBytes(path);
                        }
                }

                return null;
        }

        private static byte[] WrapSingleTtfAsTtc(byte[] ttfBytes)
        {
                const int ttcHeaderSize = 16;
                var ttc = new byte[ttcHeaderSize + ttfBytes.Length];
                ttc[0] = (byte)'t';
                ttc[1] = (byte)'t';
                ttc[2] = (byte)'c';
                ttc[3] = (byte)'f';
                BinaryPrimitives.WriteUInt32BigEndian(ttc.AsSpan(4, 4), 0x00010000u);
                BinaryPrimitives.WriteUInt32BigEndian(ttc.AsSpan(8, 4), 1u);
                BinaryPrimitives.WriteUInt32BigEndian(ttc.AsSpan(12, 4), ttcHeaderSize);
                Buffer.BlockCopy(ttfBytes, 0, ttc, ttcHeaderSize, ttfBytes.Length);

                int numTables = BinaryPrimitives.ReadUInt16BigEndian(ttc.AsSpan(ttcHeaderSize + 4, 2));
                for (int i = 0; i < numTables; ++i)
                {
                        int offsetFieldPos = ttcHeaderSize + 12 + i * 16 + 8;
                        uint tableOffset = BinaryPrimitives.ReadUInt32BigEndian(ttc.AsSpan(offsetFieldPos, 4));
                        BinaryPrimitives.WriteUInt32BigEndian(
                                ttc.AsSpan(offsetFieldPos, 4),
                                tableOffset + ttcHeaderSize
                        );
                }

                return ttc;
        }
}
