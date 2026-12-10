#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using StarBreaker.Assets;
using StarBreaker.States;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证 AssetManager 主线程分帧加载队列、取消钩子与 GameStateManager LoadingTask 适配的单元测试。
/// </summary>
[Collection("StaticSystems")]
public sealed class AssetManagerQueueTests : IDisposable
{
        /// <summary>
        /// 用于验证作用域卸载任务释放次数的测试资产。
        /// </summary>
        public sealed class TrackingQueuedAsset : IDisposable
        {
                /// <summary>
                /// 资产标识名称。
                /// </summary>
                public string Name { get; }

                /// <summary>
                /// 记录 Dispose 被调用的次数。
                /// </summary>
                public int DisposeCount { get; private set; }

                /// <summary>
                /// 创建一个可追踪释放次数的队列测试资产。
                /// </summary>
                /// <param name="name">资产标识名称。</param>
                public TrackingQueuedAsset(string name)
                {
                        Name = name;
                }

                /// <summary>
                /// 递增释放计数。
                /// </summary>
                public void Dispose()
                {
                        DisposeCount++;
                }
        }

        /// <summary>
        /// 在每个测试前重置 AssetManager 静态状态与队列。
        /// </summary>
        public AssetManagerQueueTests()
        {
                AssetManager.Reset();
        }

        /// <summary>
        /// 在每个测试后重置 AssetManager 静态状态与队列。
        /// </summary>
        public void Dispose()
        {
                AssetManager.Reset();
        }

        /// <summary>
        /// 验证 Request 创建 PendingLoad 句柄、同 Key 去重（含加载中与已加载）以及类型不匹配与非法参数严格报错。
        /// </summary>
        [Fact]
        public void Request_CreatesPendingHandleDeduplicatesAndRejectsInvalidInputs()
        {
                Asset<string>? reentrantRequested = null;
                AssetManager.RegisterLoader<string>(ctx =>
                {
                        reentrantRequested = AssetManager.Request<string>(ctx.Key, ctx.Scope);
                        return $"loaded:{ctx.Key}";
                });

                Asset<string> first = AssetManager.Request<string>(@"textures\hero", AssetScopes.InGame);

                Assert.True(first.IsPendingLoad);
                Assert.False(first.IsLoading);
                Assert.False(first.IsLoaded);
                Assert.Equal(AssetStateFlags.PendingLoad, first.StateFlags);
                Assert.Equal(1, AssetManager.PendingLoadCount);
                Assert.Equal(1, AssetManager.TrackedCount);
                Assert.Equal(0, AssetManager.LoadedCount);
                Assert.False(first.TryGetValue(out _));
                Assert.Throws<InvalidOperationException>(() => first.Value);
                Assert.Throws<InvalidOperationException>(() => AssetManager.Get<string>("textures/hero"));
                Assert.False(AssetManager.TryGet<string>("textures/hero", out _));

                Asset<string> duplicatePending = AssetManager.Request<string>("  textures/hero  ", AssetScopes.Global);
                Assert.Same(first, duplicatePending);
                Assert.Equal(1, AssetManager.PendingLoadCount);

                Assert.Throws<InvalidOperationException>(() => AssetManager.Request<int>("textures/hero"));
                Assert.Equal(1, AssetManager.PendingLoadCount);

                Assert.Equal(1, AssetManager.StepPendingLoad());
                Assert.Same(first, reentrantRequested);
                Assert.True(first.IsLoaded);
                Assert.Equal(0, AssetManager.PendingLoadCount);

                Asset<string> duplicateLoaded = AssetManager.Request<string>("textures/hero", AssetScopes.InGame);
                Assert.Same(first, duplicateLoaded);
                Assert.Equal(0, AssetManager.PendingLoadCount);

                Assert.Throws<InvalidOperationException>(() => AssetManager.Request<int>("textures/hero"));
                Assert.Throws<ArgumentException>(() => AssetManager.Request<string>("../escape"));
                Assert.Throws<ArgumentException>(() => AssetManager.Request<string>("textures/ok", "   "));
        }

        /// <summary>
        /// 验证 StepPendingLoad 按 FIFO 顺序分步加载，加载期间观测到 Loading 状态，并实时更新调用方持有的同一 Asset 引用。
        /// </summary>
        [Fact]
        public void StepPendingLoad_ProcessesFifoUpdatesSameHandleAndTransitionsStates()
        {
                var loadOrder = new List<string>();
                var observedLoadingStates = new Dictionary<string, bool>(StringComparer.Ordinal);

                AssetManager.RegisterLoader<string>(ctx =>
                {
                        loadOrder.Add(ctx.Key);
                        AssetEntry tracked = AssetManager._entries[ctx.Key];
                        observedLoadingStates[ctx.Key] = tracked.IsLoading && !tracked.IsPendingLoad && !tracked.IsLoaded;
                        return $"payload:{ctx.Key}";
                });

                Assert.Throws<ArgumentOutOfRangeException>(() => AssetManager.StepPendingLoad(0));
                Assert.Throws<ArgumentOutOfRangeException>(() => AssetManager.StepPendingLoad(-3));
                Assert.Equal(0, AssetManager.StepPendingLoad());

                Asset<string> first = AssetManager.Request<string>("stage/a", AssetScopes.InGame);
                Asset<string> second = AssetManager.Request<string>("stage/b", AssetScopes.InGame);
                Asset<string> third = AssetManager.Request<string>("stage/c", AssetScopes.InGame);

                Assert.Equal(3, AssetManager.PendingLoadCount);

                int step1 = AssetManager.StepPendingLoad();
                Assert.Equal(1, step1);
                Assert.Equal(2, AssetManager.PendingLoadCount);
                Assert.Equal(["stage/a"], loadOrder);
                Assert.True(observedLoadingStates["stage/a"]);
                Assert.True(first.IsLoaded);
                Assert.Equal("payload:stage/a", first.Value);
                Assert.True(second.IsPendingLoad);
                Assert.True(third.IsPendingLoad);

                int step2 = AssetManager.StepPendingLoad(maxItems: 2);
                Assert.Equal(2, step2);
                Assert.Equal(0, AssetManager.PendingLoadCount);
                Assert.Equal(["stage/a", "stage/b", "stage/c"], loadOrder);
                Assert.True(observedLoadingStates["stage/b"]);
                Assert.True(observedLoadingStates["stage/c"]);
                Assert.True(second.IsLoaded);
                Assert.True(third.IsLoaded);
                Assert.Equal("payload:stage/b", second.Value);
                Assert.Equal("payload:stage/c", third.Value);
                Assert.Equal(3, AssetManager.LoadedCount);

                Assert.Equal(0, AssetManager.StepPendingLoad());
        }

        /// <summary>
        /// 验证对已 Request 的待加载资产同步调用 Load 时会移出队列、复用同一句柄立即完成加载且后续步进不会重复加载。
        /// </summary>
        [Fact]
        public void Load_OnPendingRequestedKey_CancelsQueueEntryAndReusesSameHandle()
        {
                var loadedKeys = new List<string>();
                AssetManager.RegisterLoader<string>(ctx =>
                {
                        loadedKeys.Add(ctx.Key);
                        return $"sync-or-step:{ctx.Key}";
                });

                Asset<string> urgent = AssetManager.Request<string>("ui/urgent", AssetScopes.Startup);
                Asset<string> deferred = AssetManager.Request<string>("ui/deferred", AssetScopes.Startup);
                Assert.Equal(2, AssetManager.PendingLoadCount);

                Asset<string> loadedUrgent = AssetManager.Load<string>("ui/urgent", AssetScopes.Startup);
                Assert.Same(urgent, loadedUrgent);
                Assert.True(urgent.IsLoaded);
                Assert.Equal("sync-or-step:ui/urgent", urgent.Value);
                Assert.Equal(1, AssetManager.PendingLoadCount);
                Assert.Equal(["ui/urgent"], loadedKeys);

                int stepped = AssetManager.StepPendingLoad(maxItems: 5);
                Assert.Equal(1, stepped);
                Assert.Equal(0, AssetManager.PendingLoadCount);
                Assert.True(deferred.IsLoaded);
                Assert.Equal("sync-or-step:ui/deferred", deferred.Value);
                Assert.Equal(["ui/urgent", "ui/deferred"], loadedKeys);
        }

        /// <summary>
        /// 验证 Unload、UnloadScope 与 UnloadAll 可取消待加载队列项、更新状态位为 Unloaded 且后续步进绝不触发其加载器。
        /// </summary>
        [Fact]
        public void UnloadAndUnloadScopeAndUnloadAll_CancelQueuedEntriesWithoutInvokingLoader()
        {
                var invokedKeys = new List<string>();
                AssetManager.RegisterLoader<string>(ctx =>
                {
                        invokedKeys.Add(ctx.Key);
                        return $"loaded:{ctx.Key}";
                });

                Asset<string> globalKeep = AssetManager.Request<string>("global/keep", AssetScopes.Global);
                Asset<string> startupCancel = AssetManager.Request<string>("startup/cancel", AssetScopes.Startup);
                Asset<string> inGameOne = AssetManager.Request<string>("ingame/one", AssetScopes.InGame);
                Asset<string> inGameTwo = AssetManager.Request<string>("ingame/two", AssetScopes.InGame);
                Assert.Equal(4, AssetManager.PendingLoadCount);

                Assert.True(AssetManager.Unload("startup/cancel"));
                Assert.Equal(3, AssetManager.PendingLoadCount);
                Assert.True(startupCancel.IsUnloaded);
                Assert.False(startupCancel.IsPendingLoad);

                int unloadedScopeCount = AssetManager.UnloadScope(AssetScopes.InGame);
                Assert.Equal(2, unloadedScopeCount);
                Assert.Equal(1, AssetManager.PendingLoadCount);
                Assert.True(inGameOne.IsUnloaded);
                Assert.True(inGameTwo.IsUnloaded);
                Assert.True(globalKeep.IsPendingLoad);

                int processed = AssetManager.StepPendingLoad(maxItems: 10);
                Assert.Equal(1, processed);
                Assert.Equal(0, AssetManager.PendingLoadCount);
                Assert.Equal(["global/keep"], invokedKeys);
                Assert.True(globalKeep.IsLoaded);
                Assert.Throws<InvalidOperationException>(() => startupCancel.Value);
                Assert.Throws<InvalidOperationException>(() => inGameOne.Value);

                Asset<string> cancelAllOne = AssetManager.Request<string>("temp/a", AssetScopes.InGame);
                Asset<string> cancelAllTwo = AssetManager.Request<string>("temp/b", AssetScopes.Startup);
                Assert.Equal(2, AssetManager.PendingLoadCount);

                AssetManager.UnloadAll();
                Assert.Equal(0, AssetManager.PendingLoadCount);
                Assert.True(cancelAllOne.IsUnloaded);
                Assert.True(cancelAllTwo.IsUnloaded);
                Assert.Equal(0, AssetManager.StepPendingLoad(maxItems: 10));
                Assert.Equal(["global/keep"], invokedKeys);
        }

        /// <summary>
        /// 验证队列加载失败时先出队避免卡死、置为 Failed 并保留异常，且后续项与重新 Request 可正常恢复。
        /// </summary>
        [Fact]
        public void StepPendingLoad_StrictFailureRemovesFailedItemAndAllowsSubsequentLoads()
        {
                bool failBrokenKey = true;
                AssetManager.RegisterLoader<string>(ctx =>
                {
                        if (ctx.Key == "data/broken" && failBrokenKey)
                        {
                                throw new InvalidDataException("corrupt asset payload");
                        }

                        return $"ok:{ctx.Key}";
                });

                Asset<string> broken = AssetManager.Request<string>("data/broken", AssetScopes.InGame);
                Asset<string> healthy = AssetManager.Request<string>("data/healthy", AssetScopes.InGame);
                Assert.Equal(2, AssetManager.PendingLoadCount);

                InvalidDataException thrown = Assert.Throws<InvalidDataException>(() => AssetManager.StepPendingLoad());
                Assert.Equal("corrupt asset payload", thrown.Message);
                Assert.True(broken.IsFailed);
                Assert.False(broken.IsPendingLoad);
                Assert.False(broken.IsLoaded);
                Assert.Same(thrown, broken.LoadError);
                Assert.Equal(1, AssetManager.PendingLoadCount);

                InvalidOperationException accessError = Assert.Throws<InvalidOperationException>(() => broken.Value);
                Assert.Same(thrown, accessError.InnerException);

                int nextProcessed = AssetManager.StepPendingLoad();
                Assert.Equal(1, nextProcessed);
                Assert.Equal(0, AssetManager.PendingLoadCount);
                Assert.True(healthy.IsLoaded);
                Assert.Equal("ok:data/healthy", healthy.Value);

                failBrokenKey = false;
                Asset<string> retried = AssetManager.Request<string>("data/broken", AssetScopes.InGame);
                Assert.NotSame(broken, retried);
                Assert.True(broken.IsFailed);
                Assert.True(retried.IsPendingLoad);
                Assert.Equal(1, AssetManager.PendingLoadCount);

                Assert.Equal(1, AssetManager.StepPendingLoad());
                Assert.True(retried.IsLoaded);
                Assert.Equal("ok:data/broken", retried.Value);
        }

        /// <summary>
        /// 验证 CreateLoadingTasks 与 CreateUnloadScopeTask 结合 GameStateManager 逐帧推进 LoadingProgress 并完成作用域清理。
        /// </summary>
        [Fact]
        public void GameStateManagerIntegration_DrivesLoadingProgressAndScopeUnloadTasks()
        {
                Assert.Throws<ArgumentOutOfRangeException>(() => AssetManager.CreateLoadingTasks(itemsPerTask: 0));
                Assert.Throws<ArgumentOutOfRangeException>(() => AssetManager.CreateLoadingTasks(itemsPerTask: -1));
                Assert.Empty(AssetManager.CreateLoadingTasks());
                Assert.Throws<ArgumentException>(() => AssetManager.CreateUnloadScopeTask("   "));

                AssetManager.RegisterLoader<TrackingQueuedAsset>(ctx => new TrackingQueuedAsset(ctx.Key));

                Asset<TrackingQueuedAsset> globalAsset = AssetManager.Load<TrackingQueuedAsset>(
                        "global/cursor",
                        AssetScopes.Global
                );
                Asset<TrackingQueuedAsset> mapAsset = AssetManager.Request<TrackingQueuedAsset>(
                        "ingame/map",
                        AssetScopes.InGame
                );
                Asset<TrackingQueuedAsset> bossAsset = AssetManager.Request<TrackingQueuedAsset>(
                        "ingame/boss",
                        AssetScopes.InGame
                );

                LoadingTask[] tasks = AssetManager.CreateLoadingTasks(taskLabelPrefix: "Load Stage");
                Assert.Equal(2, tasks.Length);
                Assert.Equal("Load Stage: ingame/map", tasks[0].Name);
                Assert.Equal("Load Stage: ingame/boss", tasks[1].Name);

                int enterInGameCount = 0;
                var stateManager = new GameStateManager(onEnterInGame: () => enterInGameCount++);

                Assert.True(stateManager.StartLoading(tasks));
                Assert.Equal(GameScreenState.Loading, stateManager.CurrentState);
                Assert.Equal(0f, stateManager.LoadingProgress);
                Assert.Equal("Load Stage: ingame/map", stateManager.CurrentLoadingTaskName);
                Assert.True(mapAsset.IsPendingLoad);
                Assert.True(bossAsset.IsPendingLoad);

                stateManager.UpdateLoading();
                Assert.Equal(GameScreenState.Loading, stateManager.CurrentState);
                Assert.Equal(0.5f, stateManager.LoadingProgress);
                Assert.Equal("Load Stage: ingame/boss", stateManager.CurrentLoadingTaskName);
                Assert.True(mapAsset.IsLoaded);
                Assert.Equal("ingame/map", mapAsset.Value.Name);
                Assert.True(bossAsset.IsPendingLoad);
                Assert.Equal(1, AssetManager.PendingLoadCount);

                stateManager.UpdateLoading();
                Assert.Equal(GameScreenState.InGame, stateManager.CurrentState);
                Assert.Equal(1f, stateManager.LoadingProgress);
                Assert.Equal(1, enterInGameCount);
                Assert.True(bossAsset.IsLoaded);
                Assert.Equal("ingame/boss", bossAsset.Value.Name);
                Assert.Equal(0, AssetManager.PendingLoadCount);

                TrackingQueuedAsset mapInstance = mapAsset.Value;
                TrackingQueuedAsset bossInstance = bossAsset.Value;
                TrackingQueuedAsset globalInstance = globalAsset.Value;

                Assert.True(stateManager.ReturnToStartupMenu());

                Asset<TrackingQueuedAsset> batchOne = AssetManager.Request<TrackingQueuedAsset>("stage/1", AssetScopes.Startup);
                Asset<TrackingQueuedAsset> batchTwo = AssetManager.Request<TrackingQueuedAsset>("stage/2", AssetScopes.Startup);
                Asset<TrackingQueuedAsset> batchThree = AssetManager.Request<TrackingQueuedAsset>("stage/3", AssetScopes.Startup);

                LoadingTask[] batchedTasks = AssetManager.CreateLoadingTasks(itemsPerTask: 2);
                Assert.Equal(2, batchedTasks.Length);
                Assert.Equal("Loading Assets (1/2)", batchedTasks[0].Name);
                Assert.Equal("Loading Assets (2/2)", batchedTasks[1].Name);

                LoadingTask unloadInGameTask = AssetManager.CreateUnloadScopeTask(AssetScopes.InGame);
                Assert.Equal("Unloading Scope: ingame", unloadInGameTask.Name);
                LoadingTask customUnloadTask = AssetManager.CreateUnloadScopeTask(AssetScopes.Startup, "  Cleanup Startup  ");
                Assert.Equal("Cleanup Startup", customUnloadTask.Name);

                var combinedTasks = new List<LoadingTask> { unloadInGameTask };
                combinedTasks.AddRange(batchedTasks);

                Assert.True(stateManager.StartLoading(combinedTasks));
                stateManager.UpdateLoading();
                Assert.True(mapAsset.IsUnloaded);
                Assert.True(bossAsset.IsUnloaded);
                Assert.Equal(1, mapInstance.DisposeCount);
                Assert.Equal(1, bossInstance.DisposeCount);
                Assert.True(globalAsset.IsLoaded);
                Assert.Equal(0, globalInstance.DisposeCount);

                stateManager.UpdateLoading();
                Assert.True(batchOne.IsLoaded);
                Assert.True(batchTwo.IsLoaded);
                Assert.True(batchThree.IsPendingLoad);

                stateManager.UpdateLoading();
                Assert.True(batchThree.IsLoaded);
                Assert.Equal(0, AssetManager.PendingLoadCount);
                Assert.Equal(GameScreenState.InGame, stateManager.CurrentState);
        }
}
