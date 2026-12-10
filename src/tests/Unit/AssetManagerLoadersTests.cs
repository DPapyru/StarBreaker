#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.Xna.Framework.Audio;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Media;
using StarBreaker.Assets;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证 AssetManager 内置 FNA 资产加载器、扩展名解析、严格失败策略及自定义加载器扩展注册的无头单元测试。
/// </summary>
[Collection("StaticSystems")]
public sealed class AssetManagerLoadersTests : IDisposable
{
        /// <summary>
        /// 记录测试期间创建的临时资产目录列表，用于测试结束后统一清理。
        /// </summary>
        public readonly List<string> _tempDirectories = new();

        /// <summary>
        /// 用于验证通过 RegisterLoader 扩展自定义资产类型的测试数据模型。
        /// </summary>
        public sealed class CustomManifestAsset
        {
                /// <summary>
                /// 资产对应的规范 Key。
                /// </summary>
                public string Key { get; }

                /// <summary>
                /// 从清单文件解析出的正文内容。
                /// </summary>
                public string Payload { get; }

                /// <summary>
                /// 创建一个自定义测试清单资产实例。
                /// </summary>
                /// <param name="key">资产规范 Key。</param>
                /// <param name="payload">清单正文内容。</param>
                public CustomManifestAsset(string key, string payload)
                {
                        Key = key;
                        Payload = payload;
                }
        }

        /// <summary>
        /// 在每个测试执行前重置 AssetManager 静态状态。
        /// </summary>
        public AssetManagerLoadersTests()
        {
                AssetManager.Reset();
        }

        /// <summary>
        /// 在每个测试执行后重置 AssetManager 状态并清理测试期间创建的临时目录。
        /// </summary>
        public void Dispose()
        {
                AssetManager.Reset();
                for (int i = 0; i < _tempDirectories.Count; ++i)
                {
                        string directory = _tempDirectories[i];
                        if (Directory.Exists(directory))
                        {
                                Directory.Delete(directory, recursive: true);
                        }
                }
        }

        /// <summary>
        /// 验证 Reset 与 Initialize 后自动注册全部 6 类内置资产加载器并公开完整扩展名表。
        /// </summary>
        [Fact]
        public void BuiltInLoaders_RegisteredAutomatically_AfterResetAndInitialize()
        {
                AssertAllBuiltInLoadersRegistered();

                string rootDir = CreateTempAssetsDirectory();
                AssetManager.Initialize(graphicsDevice: null, rootDirectory: rootDir);

                AssertAllBuiltInLoadersRegistered();
                Assert.Equal(
                        [".png", ".jpg", ".jpeg", ".dds", ".qoi", ".bmp", ".gif", ".tga", ".tif", ".tiff"],
                        AssetManager.Texture2DExtensions
                );
                Assert.Equal([".fxb"], AssetManager.EffectExtensions);
                Assert.Equal([".wav"], AssetManager.SoundEffectExtensions);
                Assert.Equal([".ogg", ".oga", ".qoa"], AssetManager.SongExtensions);
        }

        /// <summary>
        /// 验证在临时资产目录下加载原始字节与 UTF-8 文本，覆盖根路径、子目录、缓存命中与卸载失效。
        /// </summary>
        [Fact]
        public void LoadBytesAndText_FromTempDirectory_SupportExactSubdirectoryCacheAndUnload()
        {
                string rootDir = CreateTempAssetsDirectory();
                byte[] expectedRootBytes = [0x00, 0x2A, 0x7F, 0xFF];
                byte[] expectedNestedBytes = [0xDE, 0xAD, 0xBE, 0xEF];
                string expectedRootText = "StarBreaker 根配置\nline-2";
                string expectedNestedText = "星辰破晓：UTF-8 子目录文本";

                WriteTempBytes(rootDir, "header.bin", expectedRootBytes);
                WriteTempBytes(rootDir, Path.Combine("data", "chunks", "map.bin"), expectedNestedBytes);
                WriteTempUtf8(rootDir, "manifest.txt", expectedRootText);
                WriteTempUtf8(rootDir, Path.Combine("locale", "zh.txt"), expectedNestedText);

                AssetManager.Initialize(graphicsDevice: null, rootDirectory: rootDir);

                Asset<byte[]> rootBytes = AssetManager.Load<byte[]>("header.bin", AssetScopes.Startup);
                Asset<byte[]> nestedBytes = AssetManager.Load<byte[]>(@"data\chunks\map.bin", AssetScopes.InGame);
                Asset<string> rootText = AssetManager.Load<string>("manifest.txt", AssetScopes.Global);
                Asset<string> nestedText = AssetManager.Load<string>("locale/zh.txt", AssetScopes.InGame);

                Assert.True(rootBytes.IsLoaded);
                Assert.Equal(expectedRootBytes, rootBytes.Value);
                Assert.Equal(expectedNestedBytes, nestedBytes.Value);
                Assert.Equal(expectedRootText, rootText.Value);
                Assert.Equal(expectedNestedText, nestedText.Value);

                Asset<string> cachedText = AssetManager.Load<string>(@"locale\zh.txt", AssetScopes.Global);
                Asset<byte[]> cachedBytes = AssetManager.Load<byte[]>("header.bin", AssetScopes.Global);
                Assert.Same(nestedText, cachedText);
                Assert.Same(rootBytes, cachedBytes);
                Assert.Equal(4, AssetManager.TrackedCount);
                Assert.Equal(4, AssetManager.LoadedCount);

                Assert.True(AssetManager.Unload("locale/zh.txt"));
                Assert.True(nestedText.IsUnloaded);
                Assert.False(nestedText.IsLoaded);
                Assert.Throws<InvalidOperationException>(() => nestedText.Value);
                Assert.Equal(3, AssetManager.TrackedCount);
                Assert.Equal(3, AssetManager.LoadedCount);
        }

        /// <summary>
        /// 验证 Song 加载器支持无扩展名与显式扩展名匹配 .ogg/.oga/.qoa，并在卸载时正确释放对象。
        /// </summary>
        [Fact]
        public void LoadSong_FromTempDirectory_MatchesExtensionsSetsNameAndDisposesOnUnload()
        {
                string rootDir = CreateTempAssetsDirectory();
                WriteTempBytes(rootDir, Path.Combine("music", "theme.ogg"), [0x4F, 0x67, 0x67, 0x53]);
                WriteTempBytes(rootDir, Path.Combine("music", "ambient.oga"), [0x4F, 0x67, 0x67, 0x53]);
                WriteTempBytes(rootDir, Path.Combine("music", "boss.qoa"), [0x71, 0x6F, 0x61, 0x66]);

                AssetManager.Initialize(graphicsDevice: null, rootDirectory: rootDir);

                Asset<Song> themeByStem = AssetManager.Load<Song>("music/theme", AssetScopes.InGame);
                Asset<Song> themeByExt = AssetManager.Load<Song>("music/theme.ogg", AssetScopes.InGame);
                Asset<Song> ambientByStem = AssetManager.Load<Song>("music/ambient", AssetScopes.InGame);
                Asset<Song> bossByStem = AssetManager.Load<Song>("music/boss", AssetScopes.InGame);

                Song themeSong = themeByStem.Value;
                Song explicitSong = themeByExt.Value;

                Assert.True(themeByStem.IsLoaded);
                Assert.Equal("music/theme", themeSong.Name);
                Assert.False(themeSong.IsDisposed);

                Assert.True(themeByExt.IsLoaded);
                Assert.Equal("music/theme.ogg", explicitSong.Name);
                Assert.False(explicitSong.IsDisposed);

                Assert.Equal("music/ambient", ambientByStem.Value.Name);
                Assert.Equal("music/boss", bossByStem.Value.Name);

                Assert.True(AssetManager.Unload("music/theme"));
                Assert.True(themeByStem.IsUnloaded);
                Assert.True(themeSong.IsDisposed);
                Assert.False(explicitSong.IsDisposed);

                Assert.Equal(3, AssetManager.UnloadScope(AssetScopes.InGame));
                Assert.True(explicitSong.IsDisposed);
        }

        /// <summary>
        /// 验证文件缺失、路径非法、无效 WAV 流与缺少 GraphicsDevice 时均严格抛异常并标记失败状态。
        /// </summary>
        [Fact]
        public void BuiltInLoaders_StrictFailures_ThrowAndMarkFailed()
        {
                string rootDir = CreateTempAssetsDirectory();
                WriteTempBytes(rootDir, Path.Combine("sfx", "broken.wav"), Encoding.ASCII.GetBytes("NOT_RIFF_WAV"));
                WriteTempBytes(rootDir, Path.Combine("textures", "hero.png"), [0x89, 0x50, 0x4E, 0x47]);
                WriteTempBytes(rootDir, Path.Combine("shaders", "lighting.fxb"), [0x01, 0x02, 0x03, 0x04]);

                AssetManager.Initialize(graphicsDevice: null, rootDirectory: rootDir);

                Assert.Throws<FileNotFoundException>(() => AssetManager.Load<byte[]>("missing/raw.bin"));
                AssertFailedEntry<FileNotFoundException>("missing/raw.bin");

                Assert.Throws<FileNotFoundException>(() => AssetManager.Load<string>("missing/doc.txt"));
                AssertFailedEntry<FileNotFoundException>("missing/doc.txt");

                Assert.Throws<FileNotFoundException>(() => AssetManager.Load<Song>("music/missing"));
                AssertFailedEntry<FileNotFoundException>("music/missing");

                Assert.Throws<ArgumentException>(() => AssetManager.Load<string>("../escape.txt"));
                Assert.Throws<ArgumentException>(() => AssetManager.Load<byte[]>("/etc/passwd"));
                Assert.Throws<ArgumentException>(() => AssetManager.Load<Song>("music/../theme"));

                Assert.Throws<NotSupportedException>(() => AssetManager.Load<SoundEffect>("sfx/broken"));
                AssertFailedEntry<NotSupportedException>("sfx/broken");

                Assert.Throws<InvalidOperationException>(() => AssetManager.Load<Texture2D>("textures/hero"));
                AssertFailedEntry<InvalidOperationException>("textures/hero");

                Assert.Throws<InvalidOperationException>(() => AssetManager.Load<Effect>("shaders/lighting"));
                AssertFailedEntry<InvalidOperationException>("shaders/lighting");

                Assert.Equal(0, AssetManager.LoadedCount);
        }

        /// <summary>
        /// 验证通过 RegisterLoader 扩展自定义类型与覆盖内置加载器，以及 Reset 后自动恢复默认内置加载器。
        /// </summary>
        [Fact]
        public void RegisterLoader_SupportsCustomTypesOverrideAndRestoreOnReset()
        {
                string rootDir = CreateTempAssetsDirectory();
                WriteTempUtf8(rootDir, Path.Combine("data", "world.manifest"), "seed=42");
                WriteTempUtf8(rootDir, Path.Combine("data", "greeting.txt"), "built-in-text");

                AssetManager.Initialize(graphicsDevice: null, rootDirectory: rootDir);

                Assert.False(AssetManager.HasLoader<CustomManifestAsset>());
                Assert.Throws<InvalidOperationException>(() => AssetManager.Load<CustomManifestAsset>("data/world"));
                AssertFailedEntry<InvalidOperationException>("data/world");

                AssetManager.RegisterLoader<CustomManifestAsset>(context =>
                {
                        string path = context.ResolveFilePath(".manifest");
                        return new CustomManifestAsset(context.Key, File.ReadAllText(path, Encoding.UTF8));
                });

                Assert.True(AssetManager.HasLoader<CustomManifestAsset>());
                Asset<CustomManifestAsset> manifest = AssetManager.Load<CustomManifestAsset>(
                        "data/world",
                        AssetScopes.InGame
                );
                Assert.True(manifest.IsLoaded);
                Assert.Equal("data/world", manifest.Value.Key);
                Assert.Equal("seed=42", manifest.Value.Payload);

                AssetManager.RegisterLoader<string>(context => $"override:{context.Key}");
                Asset<string> overridden = AssetManager.Load<string>("data/greeting.txt", AssetScopes.Global);
                Assert.Equal("override:data/greeting.txt", overridden.Value);

                AssetManager.Reset();
                AssetManager.Initialize(graphicsDevice: null, rootDirectory: rootDir);

                Assert.False(AssetManager.HasLoader<CustomManifestAsset>());
                Assert.True(AssetManager.HasLoader<string>());
                Asset<string> restored = AssetManager.Load<string>("data/greeting.txt", AssetScopes.Global);
                Assert.Equal("built-in-text", restored.Value);
        }

        private static void AssertAllBuiltInLoadersRegistered()
        {
                Assert.True(AssetManager.HasLoader<Texture2D>());
                Assert.True(AssetManager.HasLoader<Effect>());
                Assert.True(AssetManager.HasLoader<SoundEffect>());
                Assert.True(AssetManager.HasLoader<Song>());
                Assert.True(AssetManager.HasLoader<byte[]>());
                Assert.True(AssetManager.HasLoader<string>());
        }

        private static void AssertFailedEntry<TException>(string key)
                where TException : Exception
        {
                Assert.True(AssetManager._entries.TryGetValue(key, out AssetEntry? entry));
                Assert.True(entry!.IsFailed);
                Assert.False(entry.IsLoaded);
                Assert.IsType<TException>(entry.LoadError);
        }

        /// <summary>
        /// 创建并登记一个独立的临时资产根目录。
        /// </summary>
        /// <returns>新建临时目录的完整路径。</returns>
        public string CreateTempAssetsDirectory()
        {
                string dir = Path.Combine(
                        Path.GetTempPath(),
                        $"starbreaker-asset-loaders-{Guid.NewGuid():N}"
                );
                Directory.CreateDirectory(dir);
                _tempDirectories.Add(dir);
                return dir;
        }

        private static void WriteTempBytes(string rootDir, string relativePath, byte[] bytes)
        {
                string fullPath = Path.Combine(rootDir, relativePath);
                string? parent = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(parent))
                {
                        Directory.CreateDirectory(parent);
                }

                File.WriteAllBytes(fullPath, bytes);
        }

        private static void WriteTempUtf8(string rootDir, string relativePath, string content)
        {
                string fullPath = Path.Combine(rootDir, relativePath);
                string? parent = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrEmpty(parent))
                {
                        Directory.CreateDirectory(parent);
                }

                File.WriteAllText(fullPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
}
