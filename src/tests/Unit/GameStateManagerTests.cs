#nullable enable

using System;
using System.Collections.Generic;
using StarBreaker.States;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证 GameStateManager 状态流转、分帧 Loading 任务队列与进入/退出实机回调的单元测试。
/// </summary>
public sealed class GameStateManagerTests
{
        /// <summary>
        /// 验证状态机初始处于启动菜单状态且加载进度与计数均为初始值。
        /// </summary>
        [Fact]
        public void InitialState_StartsAtStartupMenuWithEmptyLoadingState()
        {
                var manager = new GameStateManager();

                Assert.Equal(GameScreenState.StartupMenu, manager.CurrentState);
                Assert.Equal(0, manager.CompletedTaskCount);
                Assert.Equal(0, manager.TotalTaskCount);
                Assert.Equal(0f, manager.LoadingProgress);
                Assert.Equal(string.Empty, manager.CurrentLoadingTaskName);
        }

        /// <summary>
        /// 验证启动菜单与设置界面之间的合法往返切换，以及非设置状态下的无效跳转拦截。
        /// </summary>
        [Fact]
        public void SettingsTransitions_AllowRoundTripAndRejectInvalidCalls()
        {
                var exitGameCount = 0;
                var exitAppCount = 0;
                var manager = new GameStateManager(
                        onExitInGame: () => exitGameCount++,
                        onExitRequested: () => exitAppCount++
                );

                Assert.False(manager.BackToStartupMenu());
                Assert.False(manager.ReturnToStartupMenu());

                Assert.True(manager.OpenSettings());
                Assert.Equal(GameScreenState.Settings, manager.CurrentState);

                Assert.False(manager.OpenSettings());
                Assert.False(manager.StartLoading(new LoadingTask("Step", () => { })));
                Assert.False(manager.RequestExit());
                Assert.False(manager.ReturnToStartupMenu());
                Assert.Equal(GameScreenState.Settings, manager.CurrentState);
                Assert.Equal(0, exitGameCount);
                Assert.Equal(0, exitAppCount);

                Assert.True(manager.BackToStartupMenu());
                Assert.Equal(GameScreenState.StartupMenu, manager.CurrentState);
        }

        /// <summary>
        /// 验证多任务分帧步进按 0 -> 0.5 -> 1.0 推进加载进度，更新当前步骤名称并在完成后触发一次进入实机回调。
        /// </summary>
        [Fact]
        public void Loading_MultiTaskStepping_UpdatesProgressAndEntersInGameOnce()
        {
                var executedSteps = new List<string>();
                var enterInGameCount = 0;
                GameScreenState stateDuringEnterCallback = GameScreenState.StartupMenu;

                GameStateManager manager = null!;
                manager = new GameStateManager(
                        onEnterInGame: () =>
                        {
                                enterInGameCount++;
                                stateDuringEnterCallback = manager.CurrentState;
                        }
                );

                Assert.True(
                        manager.StartLoading(
                                new LoadingTask("Init TileMap", () => executedSteps.Add("map")),
                                new LoadingTask("Spawn Entities", () => executedSteps.Add("entities"))
                        )
                );

                Assert.Equal(GameScreenState.Loading, manager.CurrentState);
                Assert.Equal(2, manager.TotalTaskCount);
                Assert.Equal(0, manager.CompletedTaskCount);
                Assert.Equal(0f, manager.LoadingProgress);
                Assert.Equal("Init TileMap", manager.CurrentLoadingTaskName);
                Assert.Empty(executedSteps);
                Assert.Equal(0, enterInGameCount);

                Assert.False(manager.OpenSettings());
                Assert.False(manager.BackToStartupMenu());
                Assert.False(manager.StartLoading());
                Assert.False(manager.ReturnToStartupMenu());
                Assert.False(manager.RequestExit());

                manager.UpdateLoading();
                Assert.Equal(["map"], executedSteps);
                Assert.Equal(GameScreenState.Loading, manager.CurrentState);
                Assert.Equal(1, manager.CompletedTaskCount);
                Assert.Equal(2, manager.TotalTaskCount);
                Assert.Equal(0.5f, manager.LoadingProgress);
                Assert.Equal("Spawn Entities", manager.CurrentLoadingTaskName);
                Assert.Equal(0, enterInGameCount);

                manager.UpdateLoading();
                Assert.Equal(["map", "entities"], executedSteps);
                Assert.Equal(GameScreenState.InGame, manager.CurrentState);
                Assert.Equal(GameScreenState.InGame, stateDuringEnterCallback);
                Assert.Equal(2, manager.CompletedTaskCount);
                Assert.Equal(2, manager.TotalTaskCount);
                Assert.Equal(1f, manager.LoadingProgress);
                Assert.Equal(string.Empty, manager.CurrentLoadingTaskName);
                Assert.Equal(1, enterInGameCount);

                manager.UpdateLoading();
                Assert.Equal(2, executedSteps.Count);
                Assert.Equal(1, enterInGameCount);
        }

        /// <summary>
        /// 验证空任务队列进入 Loading 后在首帧步进时将进度置为 1 并进入实机状态。
        /// </summary>
        [Fact]
        public void Loading_EmptyTaskList_CompletesToInGameOnFirstUpdate()
        {
                var enterInGameCount = 0;
                var manager = new GameStateManager(onEnterInGame: () => enterInGameCount++);

                Assert.True(manager.StartLoading(Array.Empty<LoadingTask>()));
                Assert.Equal(GameScreenState.Loading, manager.CurrentState);
                Assert.Equal(0, manager.TotalTaskCount);
                Assert.Equal(0f, manager.LoadingProgress);
                Assert.Equal(string.Empty, manager.CurrentLoadingTaskName);
                Assert.Equal(0, enterInGameCount);

                manager.UpdateLoading();
                Assert.Equal(GameScreenState.InGame, manager.CurrentState);
                Assert.Equal(1f, manager.LoadingProgress);
                Assert.Equal(string.Empty, manager.CurrentLoadingTaskName);
                Assert.Equal(1, enterInGameCount);
        }

        /// <summary>
        /// 验证单帧步进多个任务时按指定步数推进，超出剩余任务数时安全收尾并校验非法步数。
        /// </summary>
        [Fact]
        public void UpdateLoading_CustomStepsPerFrame_ExecutesRequestedStepsAndValidatesCount()
        {
                var executedCount = 0;
                var enterInGameCount = 0;
                var manager = new GameStateManager(onEnterInGame: () => enterInGameCount++);

                Assert.Throws<ArgumentOutOfRangeException>(() => manager.UpdateLoading(0));
                Assert.Throws<ArgumentOutOfRangeException>(() => manager.UpdateLoading(-2));

                manager.UpdateLoading();
                Assert.Equal(GameScreenState.StartupMenu, manager.CurrentState);

                Assert.True(
                        manager.StartLoading(
                                new LoadingTask("Step 1", () => executedCount++),
                                new LoadingTask("Step 2", () => executedCount++),
                                new LoadingTask("Step 3", () => executedCount++)
                        )
                );

                manager.UpdateLoading(stepsPerFrame: 2);
                Assert.Equal(2, executedCount);
                Assert.Equal(2, manager.CompletedTaskCount);
                Assert.Equal(2f / 3f, manager.LoadingProgress, 5);
                Assert.Equal("Step 3", manager.CurrentLoadingTaskName);
                Assert.Equal(GameScreenState.Loading, manager.CurrentState);
                Assert.Equal(0, enterInGameCount);

                manager.UpdateLoading(stepsPerFrame: 5);
                Assert.Equal(3, executedCount);
                Assert.Equal(3, manager.CompletedTaskCount);
                Assert.Equal(1f, manager.LoadingProgress);
                Assert.Equal(string.Empty, manager.CurrentLoadingTaskName);
                Assert.Equal(GameScreenState.InGame, manager.CurrentState);
                Assert.Equal(1, enterInGameCount);
        }

        /// <summary>
        /// 验证从实机状态返回启动菜单时清理加载状态并触发一次实机卸载回调，且支持再次进入实机闭环。
        /// </summary>
        [Fact]
        public void ReturnToStartupMenu_ResetsLoadingStateAndInvokesExitInGameOnce()
        {
                var enterCount = 0;
                var exitCount = 0;
                GameScreenState stateDuringExitCallback = GameScreenState.InGame;

                GameStateManager manager = null!;
                manager = new GameStateManager(
                        onEnterInGame: () => enterCount++,
                        onExitInGame: () =>
                        {
                                exitCount++;
                                stateDuringExitCallback = manager.CurrentState;
                        }
                );

                Assert.False(manager.ReturnToStartupMenu());
                Assert.Equal(0, exitCount);

                Assert.True(manager.StartLoading(new LoadingTask("Only Step", () => { })));
                manager.UpdateLoading();
                Assert.Equal(GameScreenState.InGame, manager.CurrentState);
                Assert.Equal(1, enterCount);

                Assert.True(manager.ReturnToStartupMenu());
                Assert.Equal(GameScreenState.StartupMenu, manager.CurrentState);
                Assert.Equal(GameScreenState.StartupMenu, stateDuringExitCallback);
                Assert.Equal(1, exitCount);
                Assert.Equal(0, manager.CompletedTaskCount);
                Assert.Equal(0, manager.TotalTaskCount);
                Assert.Equal(0f, manager.LoadingProgress);
                Assert.Equal(string.Empty, manager.CurrentLoadingTaskName);

                Assert.False(manager.ReturnToStartupMenu());
                Assert.Equal(1, exitCount);

                Assert.True(manager.StartLoading(new LoadingTask("Reload Step", () => { })));
                manager.UpdateLoading();
                Assert.Equal(GameScreenState.InGame, manager.CurrentState);
                Assert.Equal(2, enterCount);
        }

        /// <summary>
        /// 验证仅在启动菜单状态调用 RequestExit 时触发退出回调，其它状态下不会误触发。
        /// </summary>
        [Fact]
        public void RequestExit_InvokesCallbackOnlyInStartupMenu()
        {
                var exitRequestCount = 0;
                var manager = new GameStateManager(onExitRequested: () => exitRequestCount++);

                Assert.True(manager.RequestExit());
                Assert.Equal(1, exitRequestCount);

                Assert.True(manager.StartLoading());
                manager.UpdateLoading();
                Assert.Equal(GameScreenState.InGame, manager.CurrentState);

                Assert.False(manager.RequestExit());
                Assert.Equal(1, exitRequestCount);
        }

        /// <summary>
        /// 验证 LoadingTask 与 StartLoading 的参数校验、空名称兜底以及队列快照隔离行为。
        /// </summary>
        [Fact]
        public void LoadingTaskAndStartLoading_ValidateArgumentsAndSnapshotTasks()
        {
                Assert.Throws<ArgumentNullException>(() => new LoadingTask("Invalid", null!));

                var nullNameTask = new LoadingTask(null, () => { });
                var blankNameTask = new LoadingTask("   ", () => { });
                Assert.Equal(string.Empty, nullNameTask.Name);
                Assert.Equal(string.Empty, blankNameTask.Name);

                var manager = new GameStateManager();

                Assert.Throws<ArgumentNullException>(() => manager.StartLoading((IEnumerable<LoadingTask>)null!));
                Assert.Throws<ArgumentNullException>(() => manager.StartLoading(null!));
                Assert.Throws<ArgumentNullException>(() => manager.StartLoading(default(LoadingTask)));
                Assert.Equal(GameScreenState.StartupMenu, manager.CurrentState);

                var ranCount = 0;
                var sourceList = new List<LoadingTask>
                {
                        new("Snapshot Step", () => ranCount++),
                };

                Assert.True(manager.StartLoading(sourceList));
                sourceList.Clear();

                Assert.Equal(1, manager.TotalTaskCount);
                manager.UpdateLoading();
                Assert.Equal(1, ranCount);
                Assert.Equal(GameScreenState.InGame, manager.CurrentState);
        }
}
