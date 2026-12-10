#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using StarBreaker.Assets;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证带 Bit 状态位的 Asset 句柄与静态 AssetManager 核心缓存、作用域与释放行为的单元测试。
/// </summary>
[Collection("StaticSystems")]
public sealed class AssetManagerCoreTests : IDisposable
{
        /// <summary>
        /// 用于验证受管生命周期释放次数的测试资产。
        /// </summary>
        public sealed class TrackingDisposableAsset : IDisposable
        {
                /// <summary>
                /// 标识该测试资产的名称。
                /// </summary>
                public string Name { get; }

                /// <summary>
                /// 记录 Dispose 被调用的次数。
                /// </summary>
                public int DisposeCount { get; private set; }

                /// <summary>
                /// 创建一个可追踪释放次数的测试资产实例。
                /// </summary>
                /// <param name="name">资产标识名称。</param>
                public TrackingDisposableAsset(string name)
                {
                        Name = name;
                }

                /// <summary>
                /// 递增释放计数以验证 AssetManager 的释放行为。
                /// </summary>
                public void Dispose()
                {
                        DisposeCount++;
                }
        }

        /// <summary>
        /// 在每个测试前重置 AssetManager 静态状态。
        /// </summary>
        public AssetManagerCoreTests()
        {
                AssetManager.Reset();
        }

        /// <summary>
        /// 在每个测试后重置 AssetManager 静态状态，避免污染其它测试。
        /// </summary>
        public void Dispose()
        {
                AssetManager.Reset();
        }

        /// <summary>
        /// 验证 Asset 的 Bit 状态位在 PendingLoad、Loading、Loaded、Failed 与 Unloaded 间的严格流转及值访问约束。
        /// </summary>
        [Fact]
        public void AssetStateFlags_TransitionsAndValueAccess_FollowStrictBitFlags()
        {
                var payload = new TrackingDisposableAsset("hero");
                var asset = new Asset<TrackingDisposableAsset>("textures/hero", AssetScopes.InGame);

                Assert.Equal(AssetStateFlags.None, asset.StateFlags);
                Assert.False(asset.IsPendingLoad);
                Assert.False(asset.IsLoading);
                Assert.False(asset.IsLoaded);
                Assert.False(asset.IsUnloaded);
                Assert.False(asset.IsFailed);
                Assert.False(asset.TryGetValue(out _));
                Assert.Throws<InvalidOperationException>(() => asset.Value);

                asset.MarkPendingLoad();
                Assert.Equal(AssetStateFlags.PendingLoad, asset.StateFlags);
                Assert.True(asset.IsPendingLoad);
                Assert.False(asset.IsLoaded);
                Assert.Throws<InvalidOperationException>(() => asset.Value);

                asset.MarkLoading();
                Assert.Equal(AssetStateFlags.Loading, asset.StateFlags);
                Assert.True(asset.IsLoading);
                Assert.False(asset.IsPendingLoad);

                asset.SetLoaded(payload);
                Assert.Equal(AssetStateFlags.Loaded, asset.StateFlags);
                Assert.True(asset.IsLoaded);
                Assert.Null(asset.LoadError);
                Assert.Same(payload, asset.Value);
                Assert.True(asset.TryGetValue(out TrackingDisposableAsset? resolved));
                Assert.Same(payload, resolved);

                var failure = new IOException("corrupted file");
                asset.MarkFailed(failure);
                Assert.Equal(AssetStateFlags.Failed, asset.StateFlags);
                Assert.True(asset.IsFailed);
                Assert.False(asset.IsLoaded);
                Assert.Same(failure, asset.LoadError);
                Assert.False(asset.TryGetValue(out _));
                InvalidOperationException failedAccess = Assert.Throws<InvalidOperationException>(() => asset.Value);
                Assert.Same(failure, failedAccess.InnerException);

                asset.SetLoaded(payload);
                asset.Unload();
                Assert.Equal(AssetStateFlags.Unloaded, asset.StateFlags);
                Assert.True(asset.IsUnloaded);
                Assert.False(asset.IsLoaded);
                Assert.Equal(1, payload.DisposeCount);
                Assert.False(asset.TryGetValue(out _));
                Assert.Throws<InvalidOperationException>(() => asset.Value);

                asset.Unload();
                Assert.Equal(1, payload.DisposeCount);
        }

        /// <summary>
        /// 验证同步加载在加载器执行期间处于 Loading 状态，且重复加载同规范 Key 命中缓存并仅调用一次加载器。
        /// </summary>
        [Fact]
        public void Load_CacheHitAndNormalizedKeys_InvokeLoaderOnceAndReturnSameReference()
        {
                int loadCalls = 0;
                bool observedLoadingState = false;
                string? observedKey = null;
                string? observedScope = null;

                AssetManager.RegisterLoader<string>(context =>
                {
                        loadCalls++;
                        observedKey = context.Key;
                        observedScope = context.Scope;
                        AssetEntry tracked = AssetManager._entries[context.Key];
                        observedLoadingState = tracked.IsLoading && !tracked.IsLoaded;
                        return $"loaded:{context.Key}";
                });

                Assert.True(AssetManager.HasLoader<string>());

                Asset<string> first = AssetManager.Load<string>(@"textures\hero", AssetScopes.InGame);
                Asset<string> second = AssetManager.Load<string>("  textures/hero  ", AssetScopes.Global);

                Assert.Equal(1, loadCalls);
                Assert.True(observedLoadingState);
                Assert.Equal("textures/hero", observedKey);
                Assert.Equal(AssetScopes.InGame, observedScope);
                Assert.Same(first, second);
                Assert.True(first.IsLoaded);
                Assert.Equal("loaded:textures/hero", first.Value);
                Assert.Equal(1, AssetManager.TrackedCount);
                Assert.Equal(1, AssetManager.LoadedCount);
        }

        /// <summary>
        /// 验证 Register 的 ownsLifetime 标志精确控制释放行为，且覆盖同 Key 时会先释放旧句柄。
        /// </summary>
        [Fact]
        public void Register_OwnsLifetimeTrueAndFalse_ControlsDisposalAndReplacesExisting()
        {
                var owned = new TrackingDisposableAsset("owned");
                var borrowed = new TrackingDisposableAsset("borrowed");

                Asset<TrackingDisposableAsset> ownedHandle = AssetManager.Register(
                        "ui/pixel",
                        owned,
                        AssetScopes.Global,
                        ownsLifetime: true
                );
                Asset<TrackingDisposableAsset> borrowedHandle = AssetManager.Register(
                        "ui/shared",
                        borrowed,
                        AssetScopes.Startup,
                        ownsLifetime: false
                );

                Assert.True(ownedHandle.IsLoaded);
                Assert.True(ownedHandle.OwnsLifetime);
                Assert.True(borrowedHandle.IsLoaded);
                Assert.False(borrowedHandle.OwnsLifetime);

                var replacement = new TrackingDisposableAsset("replacement");
                Asset<TrackingDisposableAsset> replacedHandle = AssetManager.Register(
                        "ui/pixel",
                        replacement,
                        AssetScopes.Global,
                        ownsLifetime: true
                );

                Assert.NotSame(ownedHandle, replacedHandle);
                Assert.True(ownedHandle.IsUnloaded);
                Assert.Equal(1, owned.DisposeCount);
                Assert.Throws<InvalidOperationException>(() => ownedHandle.Value);
                Assert.Same(replacement, replacedHandle.Value);

                Assert.True(AssetManager.Unload("ui/shared"));
                Assert.True(borrowedHandle.IsUnloaded);
                Assert.Equal(0, borrowed.DisposeCount);

                Assert.True(AssetManager.Unload("ui/pixel"));
                Assert.True(replacedHandle.IsUnloaded);
                Assert.Equal(1, replacement.DisposeCount);
        }

        /// <summary>
        /// 验证缺失加载器、加载器抛异常、返回 null 及重入加载均严格抛异常并正确设置 Failed 状态位。
        /// </summary>
        [Fact]
        public void Load_StrictFailures_MarkFailedAndThrow()
        {
                Assert.False(AssetManager.HasLoader<TrackingDisposableAsset>());
                Assert.Throws<InvalidOperationException>(() => AssetManager.Load<TrackingDisposableAsset>("missing/loader"));

                AssetEntry missingLoaderEntry = AssetManager._entries["missing/loader"];
                Assert.True(missingLoaderEntry.IsFailed);
                Assert.NotNull(missingLoaderEntry.LoadError);
                Assert.Equal(1, AssetManager.TrackedCount);
                Assert.Equal(0, AssetManager.LoadedCount);

                AssetManager.RegisterLoader<string>(_ => throw new InvalidDataException("bad payload"));
                InvalidDataException thrown = Assert.Throws<InvalidDataException>(
                        () => AssetManager.Load<string>("broken/data")
                );
                Assert.Equal("bad payload", thrown.Message);

                AssetEntry failedEntry = AssetManager._entries["broken/data"];
                Assert.True(failedEntry.IsFailed);
                Assert.Same(thrown, failedEntry.LoadError);

                AssetManager.RegisterLoader<string>(_ => null!);
                Assert.Throws<InvalidOperationException>(() => AssetManager.Load<string>("null/result"));
                Assert.True(AssetManager._entries["null/result"].IsFailed);

                AssetManager.RegisterLoader<string>(context =>
                {
                        AssetManager.Load<string>(context.Key);
                        return "unreachable";
                });
                Assert.Throws<InvalidOperationException>(() => AssetManager.Load<string>("reentrant/key"));
                Assert.True(AssetManager._entries["reentrant/key"].IsFailed);
        }

        /// <summary>
        /// 验证对 PendingLoad 句柄同步 Load 会复用同一句柄完成加载，对 Failed 句柄重试 Load 会创建全新句柄且不污染旧引用。
        /// </summary>
        [Fact]
        public void Load_PendingAndFailedEntries_TransitionOrRecreateProperly()
        {
                AssetManager.RegisterLoader<string>(ctx => $"value:{ctx.Key}");

                var pending = new Asset<string>("queued/item", AssetScopes.InGame);
                pending.MarkPendingLoad();
                AssetManager._entries[pending.Key] = pending;

                Asset<string> loadedFromPending = AssetManager.Load<string>("queued/item", AssetScopes.InGame);
                Assert.Same(pending, loadedFromPending);
                Assert.True(pending.IsLoaded);
                Assert.Equal("value:queued/item", pending.Value);

                bool shouldFail = true;
                AssetManager.RegisterLoader<string>(_ =>
                {
                        if (shouldFail)
                        {
                                throw new IOException("first attempt failed");
                        }

                        return "recovered";
                });

                Assert.Throws<IOException>(() => AssetManager.Load<string>("retry/item", AssetScopes.InGame));
                Asset<string> failedReference = Assert.IsType<Asset<string>>(AssetManager._entries["retry/item"]);
                Assert.True(failedReference.IsFailed);

                shouldFail = false;
                Asset<string> recovered = AssetManager.Load<string>("retry/item", AssetScopes.InGame);
                Assert.NotSame(failedReference, recovered);
                Assert.True(failedReference.IsFailed);
                Assert.True(recovered.IsLoaded);
                Assert.Equal("recovered", recovered.Value);
        }

        /// <summary>
        /// 验证非法 Key（空值、绝对路径、路径穿越、空段）与非法 Scope 会被严格拒绝。
        /// </summary>
        [Fact]
        public void KeyAndScopeValidation_RejectsInvalidAndTraversalInputs()
        {
                string[] invalidKeys =
                {
                        string.Empty,
                        "   ",
                        "/etc/passwd",
                        @"\etc\passwd",
                        @"C:\Windows\system.ini",
                        "C:/temp/file",
                        "..",
                        "../secret",
                        "textures/../secret",
                        "textures/./hero",
                        ".",
                        "textures//hero",
                        "textures/hero/",
                        "textures/   /hero",
                };

                foreach (string invalidKey in invalidKeys)
                {
                        Assert.ThrowsAny<ArgumentException>(() => AssetManager.NormalizeKey(invalidKey));
                        Assert.False(AssetManager.TryGet<string>(invalidKey, out _));
                }

                Assert.Throws<ArgumentNullException>(() => AssetManager.NormalizeKey(null!));
                Assert.False(AssetManager.TryGet<string>(null!, out _));

                Assert.Throws<ArgumentNullException>(() => AssetManager.NormalizeScope(null!));
                Assert.Throws<ArgumentException>(() => AssetManager.NormalizeScope(""));
                Assert.Throws<ArgumentException>(() => AssetManager.NormalizeScope("   "));

                AssetManager.RegisterLoader<string>(_ => "ok");
                Assert.Throws<ArgumentException>(() => AssetManager.Load<string>("a/../b"));
                Assert.Throws<ArgumentException>(() => AssetManager.Load<string>("valid/key", "   "));
                Assert.Throws<ArgumentException>(() => AssetManager.Register("valid/key", "v", ""));
                Assert.Throws<ArgumentNullException>(() => AssetManager.Register<string>("valid/key", null!));
                Assert.Throws<ArgumentException>(() => AssetManager.Unload("../escape"));
                Assert.Throws<ArgumentException>(() => AssetManager.UnloadScope("  "));
        }

        /// <summary>
        /// 验证 Get、TryGet 与 Load 在缺失、类型不匹配与未加载状态下的严格校验与安全查询行为。
        /// </summary>
        [Fact]
        public void GetAndTryGet_HandleMissingTypeMismatchAndUnloadedStates()
        {
                Assert.Throws<KeyNotFoundException>(() => AssetManager.Get<string>("missing/key"));
                Assert.False(AssetManager.TryGet<string>("missing/key", out _));

                Asset<string> text = AssetManager.Register("data/text", "hello", AssetScopes.Global);

                Assert.Same(text, AssetManager.Get<string>(@"data\text"));
                Assert.True(AssetManager.TryGet("data/text", out Asset<string>? found));
                Assert.Same(text, found);

                Assert.Throws<InvalidOperationException>(() => AssetManager.Get<int>("data/text"));
                Assert.False(AssetManager.TryGet<int>("data/text", out _));

                AssetManager.RegisterLoader<int>(_ => 42);
                Assert.Throws<InvalidOperationException>(() => AssetManager.Load<int>("data/text"));

                Assert.Throws<InvalidOperationException>(() => AssetManager.Load<TrackingDisposableAsset>("failed/asset"));
                Assert.Throws<InvalidOperationException>(() => AssetManager.Get<TrackingDisposableAsset>("failed/asset"));
                Assert.False(AssetManager.TryGet<TrackingDisposableAsset>("failed/asset", out _));
        }

        /// <summary>
        /// 验证按 Key、按 Scope、全量释放与 Shutdown 的作用域隔离，旧句柄实时失效且重新加载产出新句柄。
        /// </summary>
        [Fact]
        public void UnloadScopeAndShutdown_IsolateScopesAndInvalidateOldHandles()
        {
                var globalAsset = new TrackingDisposableAsset("global");
                var startupAsset = new TrackingDisposableAsset("startup");
                var levelMap = new TrackingDisposableAsset("level-map");
                var levelBoss = new TrackingDisposableAsset("level-boss");

                Asset<TrackingDisposableAsset> globalHandle = AssetManager.Register("global/font", globalAsset, AssetScopes.Global);
                Asset<TrackingDisposableAsset> startupHandle = AssetManager.Register("startup/bg", startupAsset, AssetScopes.Startup);
                Asset<TrackingDisposableAsset> mapHandle = AssetManager.Register("ingame/map", levelMap, AssetScopes.InGame);
                Asset<TrackingDisposableAsset> bossHandle = AssetManager.Register("ingame/boss", levelBoss, AssetScopes.InGame);

                Assert.Equal(4, AssetManager.TrackedCount);
                Assert.Equal(4, AssetManager.LoadedCount);

                int unloadedInGame = AssetManager.UnloadScope(AssetScopes.InGame);
                Assert.Equal(2, unloadedInGame);
                Assert.Equal(2, AssetManager.TrackedCount);
                Assert.Equal(2, AssetManager.LoadedCount);

                Assert.True(mapHandle.IsUnloaded);
                Assert.True(bossHandle.IsUnloaded);
                Assert.Equal(1, levelMap.DisposeCount);
                Assert.Equal(1, levelBoss.DisposeCount);
                Assert.False(mapHandle.TryGetValue(out _));
                Assert.Throws<InvalidOperationException>(() => mapHandle.Value);

                Assert.True(globalHandle.IsLoaded);
                Assert.True(startupHandle.IsLoaded);
                Assert.Equal(0, globalAsset.DisposeCount);
                Assert.Equal(0, startupAsset.DisposeCount);

                AssetManager.RegisterLoader<TrackingDisposableAsset>(
                        ctx => new TrackingDisposableAsset($"reloaded:{ctx.Key}")
                );
                Asset<TrackingDisposableAsset> reloadedMap = AssetManager.Load<TrackingDisposableAsset>(
                        "ingame/map",
                        AssetScopes.InGame
                );
                Assert.NotSame(mapHandle, reloadedMap);
                Assert.True(mapHandle.IsUnloaded);
                Assert.True(reloadedMap.IsLoaded);
                Assert.Equal("reloaded:ingame/map", reloadedMap.Value.Name);

                Assert.False(AssetManager.Unload("nonexistent/key"));
                Assert.True(AssetManager.Unload("startup/bg"));
                Assert.False(AssetManager.Unload("startup/bg"));
                Assert.True(startupHandle.IsUnloaded);
                Assert.Equal(1, startupAsset.DisposeCount);

                AssetManager.Shutdown();
                Assert.Equal(0, AssetManager.TrackedCount);
                Assert.Equal(0, AssetManager.LoadedCount);
                Assert.Null(AssetManager.GraphicsDevice);
                Assert.True(globalHandle.IsUnloaded);
                Assert.True(reloadedMap.IsUnloaded);
                Assert.Equal(1, globalAsset.DisposeCount);
        }

        /// <summary>
        /// 验证资产根目录向上探测、按扩展名匹配文件路径以及目录/文件缺失和无设备时的严格报错行为。
        /// </summary>
        [Fact]
        public void ResolveDefaultRootDirectoryAndResolveFilePath_WorkWithTempDirectoriesAndStrictErrors()
        {
                string tempRoot = Path.Combine(
                        Path.GetTempPath(),
                        $"starbreaker-asset-tests-{Guid.NewGuid():N}"
                );
                string assetsDir = Path.Combine(tempRoot, "assets");
                string nestedWorkDir = Path.Combine(tempRoot, "build", "bin", "Release");
                string isolatedDir = Path.Combine(
                        Path.GetTempPath(),
                        $"starbreaker-no-assets-{Guid.NewGuid():N}",
                        "child"
                );

                try
                {
                        Directory.CreateDirectory(Path.Combine(assetsDir, "data"));
                        Directory.CreateDirectory(nestedWorkDir);
                        Directory.CreateDirectory(isolatedDir);

                        string exactFile = Path.Combine(assetsDir, "data", "config.json");
                        string extensionFile = Path.Combine(assetsDir, "data", "readme.txt");
                        File.WriteAllText(exactFile, "{}");
                        File.WriteAllText(extensionFile, "hello");

                        Assert.Equal(
                                Path.GetFullPath(assetsDir),
                                AssetManager.ResolveDefaultRootDirectory(nestedWorkDir)
                        );
                        Assert.Null(AssetManager.ResolveDefaultRootDirectory(isolatedDir));

                        Assert.Throws<DirectoryNotFoundException>(
                                () => AssetManager.ResolveFilePath("data/config.json", ReadOnlySpan<string>.Empty)
                        );

                        string missingRoot = Path.Combine(tempRoot, "missing-assets");
                        AssetManager.Initialize(graphicsDevice: null, rootDirectory: missingRoot);
                        Assert.Throws<DirectoryNotFoundException>(
                                () => AssetManager.ResolveFilePath("data/config.json", ReadOnlySpan<string>.Empty)
                        );

                        AssetManager.Initialize(graphicsDevice: null, rootDirectory: assetsDir);
                        Assert.Equal(Path.GetFullPath(assetsDir), AssetManager.RootDirectory);

                        string resolvedExact = AssetManager.ResolveFilePath(
                                @"data\config.json",
                                ReadOnlySpan<string>.Empty
                        );
                        Assert.Equal(Path.GetFullPath(exactFile), resolvedExact);

                        string resolvedByExtension = AssetManager.ResolveFilePath(
                                "data/readme",
                                [".md", "txt"]
                        );
                        Assert.Equal(Path.GetFullPath(extensionFile), resolvedByExtension);

                        AssetLoadContext context = AssetManager.CreateLoadContext("data/readme", AssetScopes.Global);
                        Assert.Equal(
                                Path.GetFullPath(extensionFile),
                                context.ResolveFilePath(".json", ".txt")
                        );
                        Assert.Equal(
                                Path.GetFullPath(extensionFile),
                                context.ResolveFilePath((ReadOnlySpan<string>)[".txt"])
                        );
                        Assert.Throws<InvalidOperationException>(() => context.RequireGraphicsDevice());

                        Assert.Throws<FileNotFoundException>(
                                () => AssetManager.ResolveFilePath("data/unknown", [".png", ".txt"])
                        );
                        Assert.Throws<ArgumentException>(
                                () => AssetManager.ResolveFilePath("../outside", [".txt"])
                        );
                }
                finally
                {
                        if (Directory.Exists(tempRoot))
                        {
                                Directory.Delete(tempRoot, recursive: true);
                        }

                        string? isolatedParent = Directory.GetParent(isolatedDir)?.FullName;
                        if (isolatedParent is not null && Directory.Exists(isolatedParent))
                        {
                                Directory.Delete(isolatedParent, recursive: true);
                        }
                }
        }
}
