#nullable enable

using System;
using System.Collections.Generic;

namespace StarBreaker.States;

public enum GameScreenState
{
        StartupMenu,
        Settings,
        Loading,
        InGame,
}

public readonly record struct LoadingTask(string? Name, Action Execute)
{
        public string Name { get; } = string.IsNullOrWhiteSpace(Name) ? string.Empty : Name;
        public Action Execute { get; } = Execute ?? throw new ArgumentNullException(nameof(Execute));
}

public sealed class GameStateManager
{
        public readonly List<LoadingTask> _loadingTasks = new();
        public readonly Action? _onEnterInGame;
        public readonly Action? _onExitInGame;
        public readonly Action? _onExitRequested;
        public GameScreenState _currentState = GameScreenState.StartupMenu;
        public int _completedTaskCount;
        public float _loadingProgress;
        public string _currentLoadingTaskName = string.Empty;

        public GameStateManager(
                Action? onEnterInGame = null,
                Action? onExitInGame = null,
                Action? onExitRequested = null
        )
        {
                _onEnterInGame = onEnterInGame;
                _onExitInGame = onExitInGame;
                _onExitRequested = onExitRequested;
        }

        public GameScreenState CurrentState => _currentState;
        public int CompletedTaskCount => _completedTaskCount;
        public int TotalTaskCount => _loadingTasks.Count;
        public float LoadingProgress => _loadingProgress;
        public string CurrentLoadingTaskName => _currentLoadingTaskName;

        public bool OpenSettings()
        {
                if (_currentState != GameScreenState.StartupMenu)
                {
                        return false;
                }

                _currentState = GameScreenState.Settings;
                return true;
        }

        public bool BackToStartupMenu()
        {
                if (_currentState != GameScreenState.Settings)
                {
                        return false;
                }

                _currentState = GameScreenState.StartupMenu;
                return true;
        }

        public bool StartLoading(params LoadingTask[] tasks)
        {
                ArgumentNullException.ThrowIfNull(tasks);
                return StartLoading((IEnumerable<LoadingTask>)tasks);
        }

        public bool StartLoading(IEnumerable<LoadingTask> tasks)
        {
                ArgumentNullException.ThrowIfNull(tasks);
                if (_currentState != GameScreenState.StartupMenu)
                {
                        return false;
                }

                List<LoadingTask> validatedTasks = ValidateTasks(tasks);
                _loadingTasks.Clear();
                _loadingTasks.AddRange(validatedTasks);
                _completedTaskCount = 0;
                _loadingProgress = 0f;
                _currentLoadingTaskName = _loadingTasks.Count > 0 ? _loadingTasks[0].Name : string.Empty;
                _currentState = GameScreenState.Loading;

                // TODO(#24): 接入资产管理类执行资产异步/分步加载与卸载
                return true;
        }

        public void UpdateLoading(int stepsPerFrame = 1)
        {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stepsPerFrame);
                if (_currentState != GameScreenState.Loading)
                {
                        return;
                }

                int stepsExecuted = 0;
                while (
                        stepsExecuted < stepsPerFrame
                        && _completedTaskCount < _loadingTasks.Count
                        && _currentState == GameScreenState.Loading
                )
                {
                        _loadingTasks[_completedTaskCount].Execute();
                        _completedTaskCount++;
                        stepsExecuted++;
                }

                if (_currentState != GameScreenState.Loading)
                {
                        return;
                }

                RefreshLoadingStatus();
        }

        public bool ReturnToStartupMenu()
        {
                if (_currentState != GameScreenState.InGame)
                {
                        return false;
                }

                ResetLoadingState();
                _currentState = GameScreenState.StartupMenu;
                _onExitInGame?.Invoke();
                return true;
        }

        public bool RequestExit()
        {
                if (_currentState != GameScreenState.StartupMenu)
                {
                        return false;
                }

                _onExitRequested?.Invoke();
                return true;
        }

        public void RefreshLoadingStatus()
        {
                if (_completedTaskCount >= _loadingTasks.Count)
                {
                        _loadingProgress = 1f;
                        _currentLoadingTaskName = string.Empty;
                        _currentState = GameScreenState.InGame;
                        _onEnterInGame?.Invoke();
                        return;
                }

                _loadingProgress = (float)_completedTaskCount / _loadingTasks.Count;
                _currentLoadingTaskName = _loadingTasks[_completedTaskCount].Name;
        }

        public void ResetLoadingState()
        {
                _loadingTasks.Clear();
                _completedTaskCount = 0;
                _loadingProgress = 0f;
                _currentLoadingTaskName = string.Empty;
        }

        public static List<LoadingTask> ValidateTasks(IEnumerable<LoadingTask> tasks)
        {
                var validated = new List<LoadingTask>();
                foreach (LoadingTask task in tasks)
                {
                        ArgumentNullException.ThrowIfNull(task.Execute);
                        validated.Add(new LoadingTask(task.Name, task.Execute));
                }

                return validated;
        }
}
