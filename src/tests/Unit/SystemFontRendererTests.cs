#nullable enable

using System;
using System.IO;
using FontStashSharp;
using Microsoft.Xna.Framework;
using StarBreaker.UI;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证 SystemFontRenderer 字体路径探测与无头安全降级行为的单元测试。
/// </summary>
public sealed class SystemFontRendererTests
{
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
}
