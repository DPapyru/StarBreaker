#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Microsoft.Xna.Framework.Graphics;

namespace StarBreaker.Assets;

public static partial class AssetManager
{
        public static readonly Dictionary<string, AssetEntry> _entries = new(StringComparer.Ordinal);
        public static readonly Dictionary<Type, Delegate> _loaders = new();
        public static GraphicsDevice? _graphicsDevice;
        public static string? _rootDirectory;

        static AssetManager()
        {
                RegisterBuiltInLoaders();
        }

        public static GraphicsDevice? GraphicsDevice => _graphicsDevice;

        public static string? RootDirectory => _rootDirectory;

        public static int TrackedCount => _entries.Count;

        public static int LoadedCount
        {
                get
                {
                        int count = 0;
                        foreach (AssetEntry entry in _entries.Values)
                        {
                                if (entry.IsLoaded)
                                {
                                        count++;
                                }
                        }

                        return count;
                }
        }

        static partial void RegisterBuiltInLoaders();

        static partial void ClearPendingQueue();

        static partial void CancelPendingByKey(string normalizedKey);

        static partial void CancelPendingByScope(string normalizedScope);

        public static void Initialize(
                GraphicsDevice? graphicsDevice = null,
                string? rootDirectory = null
        )
        {
                UnloadAll();
                _graphicsDevice = graphicsDevice;
                _rootDirectory = string.IsNullOrWhiteSpace(rootDirectory)
                        ? ResolveDefaultRootDirectory()
                        : Path.GetFullPath(rootDirectory.Trim());

                if (_loaders.Count == 0)
                {
                        RegisterBuiltInLoaders();
                }
        }

        public static void Reset()
        {
                UnloadAll();
                _loaders.Clear();
                _graphicsDevice = null;
                _rootDirectory = null;
                RegisterBuiltInLoaders();
        }

        public static void Shutdown()
        {
                UnloadAll();
                _graphicsDevice = null;
        }

        public static string NormalizeKey(string key)
        {
                ArgumentException.ThrowIfNullOrWhiteSpace(key);
                string trimmed = key.Trim();
                string normalized = trimmed.Replace('\\', '/');
                if (IsRootedKey(trimmed, normalized))
                {
                        throw new ArgumentException(
                                $"Asset key '{key}' must be a relative path.",
                                nameof(key)
                        );
                }

                normalized = normalized.TrimStart('/');
                if (!AreKeySegmentsValid(normalized))
                {
                        throw new ArgumentException(
                                $"Asset key '{key}' contains an invalid path segment.",
                                nameof(key)
                        );
                }

                return normalized;
        }

        public static bool TryNormalizeKey(string? key, [NotNullWhen(true)] out string? normalizedKey)
        {
                if (string.IsNullOrWhiteSpace(key))
                {
                        normalizedKey = null;
                        return false;
                }

                string trimmed = key.Trim();
                string normalized = trimmed.Replace('\\', '/');
                if (IsRootedKey(trimmed, normalized))
                {
                        normalizedKey = null;
                        return false;
                }

                normalized = normalized.TrimStart('/');
                if (!AreKeySegmentsValid(normalized))
                {
                        normalizedKey = null;
                        return false;
                }

                normalizedKey = normalized;
                return true;
        }

        public static string NormalizeScope(string scope)
        {
                ArgumentException.ThrowIfNullOrWhiteSpace(scope);
                return scope.Trim();
        }

        public static string? ResolveDefaultRootDirectory(string? startDirectory = null)
        {
                if (!string.IsNullOrWhiteSpace(startDirectory))
                {
                        return FindAssetsDirectoryUpward(startDirectory);
                }

                return FindAssetsDirectoryUpward(Directory.GetCurrentDirectory())
                        ?? FindAssetsDirectoryUpward(AppContext.BaseDirectory);
        }

        public static string ResolveFilePath(string key, ReadOnlySpan<string> extensions)
        {
                string normalizedKey = NormalizeKey(key);
                string rootFullPath = RequireRootDirectory();
                string rootPrefix = EnsureTrailingDirectorySeparator(rootFullPath);
                string relativePath = normalizedKey.Replace('/', Path.DirectorySeparatorChar);
                string baseCandidate = Path.GetFullPath(Path.Combine(rootFullPath, relativePath));
                EnsurePathWithinRoot(baseCandidate, rootPrefix, normalizedKey);

                if (File.Exists(baseCandidate))
                {
                        return baseCandidate;
                }

                string? matched = TryMatchWithExtensions(
                        baseCandidate,
                        rootPrefix,
                        normalizedKey,
                        extensions
                );
                if (matched is not null)
                {
                        return matched;
                }

                throw new FileNotFoundException(
                        $"Asset file for key '{normalizedKey}' was not found under '{rootFullPath}'.",
                        baseCandidate
                );
        }

        public static void RegisterLoader<T>(Func<AssetLoadContext, T> loader)
                where T : notnull
        {
                ArgumentNullException.ThrowIfNull(loader);
                _loaders[typeof(T)] = loader;
        }

        public static bool HasLoader<T>()
                where T : notnull
        {
                return _loaders.ContainsKey(typeof(T));
        }

        public static T InvokeLoader<T>(AssetLoadContext context)
                where T : notnull
        {
                ArgumentNullException.ThrowIfNull(context);
                if (
                        !_loaders.TryGetValue(typeof(T), out Delegate? registered)
                        || registered is not Func<AssetLoadContext, T> loader
                )
                {
                        throw new InvalidOperationException(
                                $"No asset loader is registered for type '{typeof(T).FullName}' (key: '{context.Key}')."
                        );
                }

                T value = loader(context);
                if (value is null)
                {
                        throw new InvalidOperationException(
                                $"Asset loader for type '{typeof(T).FullName}' returned null for key '{context.Key}'."
                        );
                }

                return value;
        }

        public static AssetLoadContext CreateLoadContext(string normalizedKey, string normalizedScope)
        {
                return new AssetLoadContext(normalizedKey, normalizedScope, _rootDirectory, _graphicsDevice);
        }

        public static void ExecuteEntryLoad(AssetEntry entry)
        {
                ArgumentNullException.ThrowIfNull(entry);
                entry.MarkLoading();
                try
                {
                        AssetLoadContext context = CreateLoadContext(entry.Key, entry.Scope);
                        entry.ExecuteLoad(context);
                }
                catch (Exception ex)
                {
                        entry.MarkFailed(ex);
                        throw;
                }
        }

        public static Asset<T> Register<T>(
                string key,
                T value,
                string scope = AssetScopes.Global,
                bool ownsLifetime = true
        )
                where T : notnull
        {
                string normalizedKey = NormalizeKey(key);
                string normalizedScope = NormalizeScope(scope);
                ArgumentNullException.ThrowIfNull(value);

                if (_entries.ContainsKey(normalizedKey))
                {
                        Unload(normalizedKey);
                }

                var asset = new Asset<T>(normalizedKey, normalizedScope, ownsLifetime);
                asset.SetLoaded(value);
                _entries[normalizedKey] = asset;
                return asset;
        }

        public static Asset<T> Load<T>(string key, string scope = AssetScopes.Global)
                where T : notnull
        {
                string normalizedKey = NormalizeKey(key);
                string normalizedScope = NormalizeScope(scope);

                if (_entries.TryGetValue(normalizedKey, out AssetEntry? existing))
                {
                        Asset<T>? reused = TryReuseOrPrepareExisting<T>(normalizedKey, existing);
                        if (reused is not null)
                        {
                                return reused;
                        }
                }

                var entry = new Asset<T>(normalizedKey, normalizedScope);
                _entries[normalizedKey] = entry;
                ExecuteEntryLoad(entry);
                return entry;
        }

        public static Asset<T> Get<T>(string key)
                where T : notnull
        {
                string normalizedKey = NormalizeKey(key);
                if (!_entries.TryGetValue(normalizedKey, out AssetEntry? entry))
                {
                        throw new KeyNotFoundException($"Asset key '{normalizedKey}' is not tracked.");
                }

                if (entry is not Asset<T> typed)
                {
                        throw new InvalidOperationException(
                                $"Asset key '{normalizedKey}' is tracked as '{entry.AssetType.FullName}', not '{typeof(T).FullName}'."
                        );
                }

                if (!typed.IsLoaded)
                {
                        throw new InvalidOperationException(
                                $"Asset key '{normalizedKey}' is not loaded (state: {typed.StateFlags}).",
                                typed.LoadError
                        );
                }

                return typed;
        }

        public static bool TryGet<T>(string key, [NotNullWhen(true)] out Asset<T>? asset)
                where T : notnull
        {
                if (
                        TryNormalizeKey(key, out string? normalizedKey)
                        && _entries.TryGetValue(normalizedKey, out AssetEntry? entry)
                        && entry is Asset<T> typed
                        && typed.IsLoaded
                )
                {
                        asset = typed;
                        return true;
                }

                asset = null;
                return false;
        }

        public static bool Unload(string key)
        {
                string normalizedKey = NormalizeKey(key);
                CancelPendingByKey(normalizedKey);
                if (!_entries.Remove(normalizedKey, out AssetEntry? entry))
                {
                        return false;
                }

                entry.Unload();
                return true;
        }

        public static int UnloadScope(string scope)
        {
                string normalizedScope = NormalizeScope(scope);
                CancelPendingByScope(normalizedScope);

                var toUnload = new List<AssetEntry>();
                foreach (AssetEntry entry in _entries.Values)
                {
                        if (string.Equals(entry.Scope, normalizedScope, StringComparison.Ordinal))
                        {
                                toUnload.Add(entry);
                        }
                }

                for (int i = 0; i < toUnload.Count; ++i)
                {
                        _entries.Remove(toUnload[i].Key);
                }

                for (int i = 0; i < toUnload.Count; ++i)
                {
                        toUnload[i].Unload();
                }

                return toUnload.Count;
        }

        public static void UnloadAll()
        {
                ClearPendingQueue();
                if (_entries.Count == 0)
                {
                        return;
                }

                var snapshot = new List<AssetEntry>(_entries.Values);
                _entries.Clear();
                for (int i = 0; i < snapshot.Count; ++i)
                {
                        snapshot[i].Unload();
                }
        }

        public static Asset<T>? TryReuseOrPrepareExisting<T>(string normalizedKey, AssetEntry existing)
                where T : notnull
        {
                if (existing is not Asset<T> typed)
                {
                        throw new InvalidOperationException(
                                $"Asset key '{normalizedKey}' is already tracked as '{existing.AssetType.FullName}', not '{typeof(T).FullName}'."
                        );
                }

                if (typed.IsLoaded)
                {
                        return typed;
                }

                if (typed.IsLoading)
                {
                        throw new InvalidOperationException(
                                $"Asset key '{normalizedKey}' is currently being loaded."
                        );
                }

                if (typed.IsPendingLoad)
                {
                        CancelPendingByKey(normalizedKey);
                        ExecuteEntryLoad(typed);
                        return typed;
                }

                _entries.Remove(normalizedKey);
                return null;
        }

        public static bool IsRootedKey(string trimmed, string normalized)
        {
                if (Path.IsPathRooted(trimmed) || normalized.StartsWith('/'))
                {
                        return true;
                }

                return trimmed.Length >= 2 && trimmed[1] == ':';
        }

        public static bool AreKeySegmentsValid(string normalized)
        {
                if (normalized.Length == 0)
                {
                        return false;
                }

                string[] segments = normalized.Split('/');
                for (int i = 0; i < segments.Length; ++i)
                {
                        string segment = segments[i];
                        if (string.IsNullOrWhiteSpace(segment) || segment == "." || segment == "..")
                        {
                                return false;
                        }
                }

                return true;
        }

        public static string? FindAssetsDirectoryUpward(string? startDirectory)
        {
                if (string.IsNullOrWhiteSpace(startDirectory))
                {
                        return null;
                }

                var current = new DirectoryInfo(Path.GetFullPath(startDirectory.Trim()));
                while (current is not null)
                {
                        string candidate = Path.Combine(current.FullName, "assets");
                        if (Directory.Exists(candidate))
                        {
                                return Path.GetFullPath(candidate);
                        }

                        current = current.Parent;
                }

                return null;
        }

        public static string RequireRootDirectory()
        {
                if (string.IsNullOrWhiteSpace(_rootDirectory) || !Directory.Exists(_rootDirectory))
                {
                        throw new DirectoryNotFoundException(
                                $"Asset root directory is not configured or does not exist: '{_rootDirectory ?? "<null>"}'."
                        );
                }

                return Path.GetFullPath(_rootDirectory);
        }

        public static string EnsureTrailingDirectorySeparator(string path)
        {
                return path.EndsWith(Path.DirectorySeparatorChar)
                        ? path
                        : path + Path.DirectorySeparatorChar;
        }

        public static bool IsPathWithinRoot(string candidateFullPath, string rootPrefix)
        {
                StringComparison comparison = OperatingSystem.IsWindows()
                        ? StringComparison.OrdinalIgnoreCase
                        : StringComparison.Ordinal;
                return candidateFullPath.StartsWith(rootPrefix, comparison);
        }

        public static void EnsurePathWithinRoot(
                string candidateFullPath,
                string rootPrefix,
                string normalizedKey
        )
        {
                if (!IsPathWithinRoot(candidateFullPath, rootPrefix))
                {
                        throw new InvalidOperationException(
                                $"Resolved asset path for key '{normalizedKey}' escapes root directory."
                        );
                }
        }

        public static string? TryMatchWithExtensions(
                string baseCandidate,
                string rootPrefix,
                string normalizedKey,
                ReadOnlySpan<string> extensions
        )
        {
                for (int i = 0; i < extensions.Length; ++i)
                {
                        string? ext = NormalizeExtension(extensions[i]);
                        if (ext is null)
                        {
                                continue;
                        }

                        string candidate = Path.GetFullPath(baseCandidate + ext);
                        EnsurePathWithinRoot(candidate, rootPrefix, normalizedKey);
                        if (File.Exists(candidate))
                        {
                                return candidate;
                        }
                }

                return null;
        }

        public static string? NormalizeExtension(string? extension)
        {
                if (string.IsNullOrWhiteSpace(extension))
                {
                        return null;
                }

                string trimmed = extension.Trim();
                return trimmed.StartsWith('.') ? trimmed : "." + trimmed;
        }
}
