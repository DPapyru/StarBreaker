#nullable enable

using System;
using System.Collections.Generic;
using StarBreaker.States;

namespace StarBreaker.Assets;

public static partial class AssetManager
{
        public static readonly List<AssetEntry> _pendingQueue = new();

        public static int PendingLoadCount => _pendingQueue.Count;

        public static Asset<T> Request<T>(string key, string scope = AssetScopes.Global)
                where T : notnull
        {
                string normalizedKey = NormalizeKey(key);
                string normalizedScope = NormalizeScope(scope);

                if (_entries.TryGetValue(normalizedKey, out AssetEntry? existing))
                {
                        Asset<T>? reused = TryReuseForRequest<T>(normalizedKey, existing);
                        if (reused is not null)
                        {
                                return reused;
                        }
                }

                var entry = new Asset<T>(
                        normalizedKey,
                        normalizedScope,
                        ownsLifetime: true,
                        initialState: AssetStateFlags.PendingLoad
                );
                _entries[normalizedKey] = entry;
                _pendingQueue.Add(entry);
                return entry;
        }

        public static int StepPendingLoad(int maxItems = 1)
        {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxItems);

                int processed = 0;
                while (processed < maxItems && _pendingQueue.Count > 0)
                {
                        AssetEntry entry = _pendingQueue[0];
                        _pendingQueue.RemoveAt(0);
                        if (!entry.IsPendingLoad)
                        {
                                continue;
                        }

                        ExecuteEntryLoad(entry);
                        processed++;
                }

                return processed;
        }

        public static LoadingTask[] CreateLoadingTasks(
                string? taskLabelPrefix = null,
                int itemsPerTask = 1
        )
        {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(itemsPerTask);
                if (_pendingQueue.Count == 0)
                {
                        return Array.Empty<LoadingTask>();
                }

                int batchCount = (_pendingQueue.Count + itemsPerTask - 1) / itemsPerTask;
                var tasks = new LoadingTask[batchCount];
                for (int i = 0; i < batchCount; ++i)
                {
                        string? itemKey = itemsPerTask == 1 ? _pendingQueue[i].Key : null;
                        string taskName = FormatLoadingTaskName(taskLabelPrefix, itemKey, i, batchCount);
                        tasks[i] = new LoadingTask(taskName, () => StepPendingLoad(itemsPerTask));
                }

                return tasks;
        }

        public static LoadingTask CreateUnloadScopeTask(string scope, string? taskName = null)
        {
                string normalizedScope = NormalizeScope(scope);
                string resolvedName = string.IsNullOrWhiteSpace(taskName)
                        ? $"Unloading Scope: {normalizedScope}"
                        : taskName.Trim();
                return new LoadingTask(resolvedName, () => UnloadScope(normalizedScope));
        }

        public static Asset<T>? TryReuseForRequest<T>(string normalizedKey, AssetEntry existing)
                where T : notnull
        {
                if (existing is not Asset<T> typed)
                {
                        throw new InvalidOperationException(
                                $"Asset key '{normalizedKey}' is already tracked as '{existing.AssetType.FullName}', not '{typeof(T).FullName}'."
                        );
                }

                if (typed.IsLoaded || typed.IsPendingLoad || typed.IsLoading)
                {
                        return typed;
                }

                _entries.Remove(normalizedKey);
                return null;
        }

        public static string FormatLoadingTaskName(
                string? taskLabelPrefix,
                string? singleItemKey,
                int batchIndex,
                int batchCount
        )
        {
                if (!string.IsNullOrWhiteSpace(singleItemKey))
                {
                        string singlePrefix = string.IsNullOrWhiteSpace(taskLabelPrefix)
                                ? "Loading Asset"
                                : taskLabelPrefix.Trim();
                        return $"{singlePrefix}: {singleItemKey}";
                }

                string batchPrefix = string.IsNullOrWhiteSpace(taskLabelPrefix)
                        ? "Loading Assets"
                        : taskLabelPrefix.Trim();
                return $"{batchPrefix} ({batchIndex + 1}/{batchCount})";
        }

        static partial void ClearPendingQueue()
        {
                _pendingQueue.Clear();
        }

        static partial void CancelPendingByKey(string normalizedKey)
        {
                for (int i = _pendingQueue.Count - 1; i >= 0; --i)
                {
                        if (string.Equals(_pendingQueue[i].Key, normalizedKey, StringComparison.Ordinal))
                        {
                                _pendingQueue.RemoveAt(i);
                        }
                }
        }

        static partial void CancelPendingByScope(string normalizedScope)
        {
                for (int i = _pendingQueue.Count - 1; i >= 0; --i)
                {
                        if (string.Equals(_pendingQueue[i].Scope, normalizedScope, StringComparison.Ordinal))
                        {
                                _pendingQueue.RemoveAt(i);
                        }
                }
        }
}
