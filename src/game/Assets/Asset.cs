#nullable enable

using System;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Xna.Framework.Graphics;

namespace StarBreaker.Assets;

[Flags]
[SuppressMessage(
        "Naming",
        "CA1711:Identifiers should not have incorrect suffix",
        Justification = "AssetStateFlags intentionally denotes bitflag state."
)]
public enum AssetStateFlags : byte
{
        None = 0,
        PendingLoad = 1 << 0,
        Loading = 1 << 1,
        Loaded = 1 << 2,
        Unloaded = 1 << 3,
        Failed = 1 << 4,
}

public static class AssetScopes
{
        public const string Global = "global";
        public const string Startup = "startup";
        public const string InGame = "ingame";
}

public sealed class AssetLoadContext
{
        public AssetLoadContext(
                string key,
                string scope,
                string? rootDirectory,
                GraphicsDevice? graphicsDevice
        )
        {
                ArgumentException.ThrowIfNullOrWhiteSpace(key);
                ArgumentException.ThrowIfNullOrWhiteSpace(scope);

                Key = key;
                Scope = scope;
                RootDirectory = rootDirectory;
                GraphicsDevice = graphicsDevice;
        }

        public string Key { get; }

        public string Scope { get; }

        public string? RootDirectory { get; }

        public GraphicsDevice? GraphicsDevice { get; }

        public GraphicsDevice RequireGraphicsDevice()
        {
                if (GraphicsDevice is null || GraphicsDevice.IsDisposed)
                {
                        throw new InvalidOperationException(
                                $"Asset '{Key}' requires a valid, non-disposed GraphicsDevice."
                        );
                }

                return GraphicsDevice;
        }

        public string ResolveFilePath(ReadOnlySpan<string> extensions)
        {
                return AssetManager.ResolveFilePath(Key, extensions);
        }

        public string ResolveFilePath(params string[] extensions)
        {
                ArgumentNullException.ThrowIfNull(extensions);
                return ResolveFilePath(extensions.AsSpan());
        }
}

public abstract class AssetEntry
{
        public AssetStateFlags _stateFlags;
        public Exception? _loadError;

        protected AssetEntry(
                string key,
                string scope,
                Type assetType,
                bool ownsLifetime,
                AssetStateFlags initialState
        )
        {
                Key = key;
                Scope = scope;
                AssetType = assetType;
                OwnsLifetime = ownsLifetime;
                _stateFlags = initialState;
        }

        public string Key { get; }

        public string Scope { get; }

        public Type AssetType { get; }

        public bool OwnsLifetime { get; }

        public AssetStateFlags StateFlags => _stateFlags;

        public Exception? LoadError => _loadError;

        public bool IsPendingLoad => (_stateFlags & AssetStateFlags.PendingLoad) != 0;

        public bool IsLoading => (_stateFlags & AssetStateFlags.Loading) != 0;

        public bool IsLoaded => (_stateFlags & AssetStateFlags.Loaded) != 0;

        public bool IsUnloaded => (_stateFlags & AssetStateFlags.Unloaded) != 0;

        public bool IsFailed => (_stateFlags & AssetStateFlags.Failed) != 0;

        public abstract void ExecuteLoad(AssetLoadContext context);

        public abstract void MarkPendingLoad();

        public abstract void MarkLoading();

        public abstract void MarkFailed(Exception exception);

        public abstract void Unload();
}

public sealed class Asset<T> : AssetEntry
        where T : notnull
{
        public T? _value;

        public Asset(
                string key,
                string scope,
                bool ownsLifetime = true,
                AssetStateFlags initialState = AssetStateFlags.None
        )
                : base(key, scope, typeof(T), ownsLifetime, initialState)
        {
        }

        public T Value
        {
                get
                {
                        if (IsLoaded && _value is not null)
                        {
                                return _value;
                        }

                        string message = $"Asset '{Key}' is not loaded (state: {StateFlags}).";
                        if (_loadError is not null)
                        {
                                throw new InvalidOperationException(message, _loadError);
                        }

                        throw new InvalidOperationException(message);
                }
        }

        public bool TryGetValue([NotNullWhen(true)] out T? value)
        {
                if (IsLoaded && _value is not null)
                {
                        value = _value;
                        return true;
                }

                value = default;
                return false;
        }

        public void SetLoaded(T value)
        {
                ArgumentNullException.ThrowIfNull(value);
                _value = value;
                _loadError = null;
                _stateFlags = AssetStateFlags.Loaded;
        }

        public override void ExecuteLoad(AssetLoadContext context)
        {
                ArgumentNullException.ThrowIfNull(context);
                T loaded = AssetManager.InvokeLoader<T>(context);
                SetLoaded(loaded);
        }

        public override void MarkPendingLoad()
        {
                _loadError = null;
                _stateFlags = AssetStateFlags.PendingLoad;
        }

        public override void MarkLoading()
        {
                _loadError = null;
                _stateFlags = AssetStateFlags.Loading;
        }

        public override void MarkFailed(Exception exception)
        {
                ArgumentNullException.ThrowIfNull(exception);
                _value = default;
                _loadError = exception;
                _stateFlags = AssetStateFlags.Failed;
        }

        public override void Unload()
        {
                if (IsUnloaded)
                {
                        return;
                }

                T? current = _value;
                _value = default;
                _loadError = null;
                _stateFlags = AssetStateFlags.Unloaded;

                if (OwnsLifetime && current is IDisposable disposable)
                {
                        disposable.Dispose();
                }
        }
}
