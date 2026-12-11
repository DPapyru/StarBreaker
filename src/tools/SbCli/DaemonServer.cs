#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace StarBreaker.Tools.SbCli;

public sealed class DaemonServer : IDisposable
{
        public RoslynWorkspaceHost Host { get; }
        public string SocketPath { get; }
        public string PidFilePath { get; }
        public TimeSpan IdleTimeout { get; }
        public string BuildStamp { get; }
        public Action? BeforePostSnapshotHook { get; set; }
        public DateTime StartedUtc { get; set; }
        public long _lastActivityUtcTicks;
        public int _activeRequests;
        public SemaphoreSlim _executionLock = new(1, 1);

        public DaemonServer(
                RoslynWorkspaceHost host,
                string socketPath,
                TimeSpan idleTimeout,
                string? buildStampOverride = null
        )
        {
                ArgumentNullException.ThrowIfNull(host);
                ArgumentException.ThrowIfNullOrWhiteSpace(socketPath);

                Host = host;
                SocketPath = Path.GetFullPath(socketPath);
                PidFilePath = DaemonProtocol.GetPidFilePath(SocketPath);
                IdleTimeout = idleTimeout > TimeSpan.Zero
                        ? idleTimeout
                        : TimeSpan.FromSeconds(DaemonProtocol.DefaultIdleSeconds);
                BuildStamp = string.IsNullOrWhiteSpace(buildStampOverride)
                        ? DaemonProtocol.GetBuildStamp()
                        : buildStampOverride;
        }

        public static int RunForeground(string repoRoot, string socketPath, int idleSeconds)
        {
                RoslynWorkspaceHost host = RoslynWorkspaceHost.CreateFromDisk(repoRoot);
                using var server = new DaemonServer(host, socketPath, TimeSpan.FromSeconds(idleSeconds));
                using var signalCts = new CancellationTokenSource();
                List<IDisposable> signalHandlers = RegisterSignals(signalCts);
                try
                {
                        server.RunAsync(signalCts.Token).GetAwaiter().GetResult();
                        return 0;
                }
                finally
                {
                        DisposeSignalHandlers(signalHandlers);
                }
        }

        public async Task RunAsync(CancellationToken externalToken = default)
        {
                PrepareSocketPath();
                TryWarmUpHost();

                using var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                listener.Bind(new UnixDomainSocketEndPoint(SocketPath));
                listener.Listen(32);

                StartedUtc = DateTime.UtcNow;
                TouchActivity();
                WritePidFile();

                using var shutdownCts = CancellationTokenSource.CreateLinkedTokenSource(externalToken);
                Task idleTask = MonitorIdleAsync(shutdownCts);
                try
                {
                        await AcceptLoopAsync(listener, shutdownCts).ConfigureAwait(false);
                }
                finally
                {
                        shutdownCts.Cancel();
                        await AwaitQuietlyAsync(idleTask).ConfigureAwait(false);
                        await WaitForInFlightExecutionAsync().ConfigureAwait(false);
                        CleanupSocketAndPid();
                }
        }

        public void PrepareSocketPath()
        {
                string? directory = Path.GetDirectoryName(SocketPath);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                        Directory.CreateDirectory(directory);
                }

                if (!File.Exists(SocketPath))
                {
                        return;
                }

                if (DaemonClient.TryConnectBriefly(SocketPath))
                {
                        throw new InvalidOperationException($"Daemon socket is already active: {SocketPath}");
                }

                DaemonProtocol.TryDeleteFileQuietly(SocketPath);
                DaemonProtocol.TryDeleteFileQuietly(PidFilePath);
        }

        public void TryWarmUpHost()
        {
                try
                {
                        Host.WarmUp();
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or DirectoryNotFoundException)
                {
                }
        }

        public async Task AcceptLoopAsync(Socket listener, CancellationTokenSource shutdownCts)
        {
                while (!shutdownCts.IsCancellationRequested)
                {
                        Socket? client = await TryAcceptClientAsync(listener, shutdownCts.Token).ConfigureAwait(false);
                        if (client is null)
                        {
                                break;
                        }

                        _ = Task.Run(() => HandleClientAsync(client, shutdownCts));
                }
        }

        public static async Task<Socket?> TryAcceptClientAsync(Socket listener, CancellationToken cancellationToken)
        {
                try
                {
                        return await listener.AcceptAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException)
                {
                        return null;
                }
        }

        public async Task HandleClientAsync(Socket client, CancellationTokenSource shutdownCts)
        {
                bool shouldStop = false;
                try
                {
                        using Socket ownedClient = client;
                        using var stream = new NetworkStream(ownedClient, ownsSocket: false);
                        using var reader = new StreamReader(stream, DaemonProtocol.Utf8NoBom, leaveOpen: true);
                        using var writer = new StreamWriter(stream, DaemonProtocol.Utf8NoBom, leaveOpen: true)
                        {
                                NewLine = "\n",
                        };

                        string? line = await reader.ReadLineAsync().ConfigureAwait(false);
                        DaemonRequest? request = TryDeserializeRequest(line);
                        if (request is null)
                        {
                                return;
                        }

                        (DaemonResponse response, bool stopRequested) = await DispatchRequestAsync(request)
                                .ConfigureAwait(false);
                        shouldStop = stopRequested;
                        await writer.WriteLineAsync(DaemonProtocol.Serialize(response)).ConfigureAwait(false);
                        await writer.FlushAsync().ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is IOException or SocketException or JsonException or ObjectDisposedException)
                {
                }
                finally
                {
                        if (shouldStop)
                        {
                                shutdownCts.Cancel();
                        }
                }
        }

        public static DaemonRequest? TryDeserializeRequest(string? line)
        {
                if (string.IsNullOrWhiteSpace(line))
                {
                        return null;
                }

                try
                {
                        return DaemonProtocol.Deserialize<DaemonRequest>(line);
                }
                catch (JsonException)
                {
                        return null;
                }
        }

        public async Task<(DaemonResponse Response, bool ShouldStop)> DispatchRequestAsync(DaemonRequest request)
        {
                if (string.Equals(request.Action, "status", StringComparison.OrdinalIgnoreCase))
                {
                        return (BuildStatusResponse(), false);
                }

                if (string.Equals(request.Action, "stop", StringComparison.OrdinalIgnoreCase))
                {
                        var stopResponse = new DaemonResponse
                        {
                                ExitCode = 0,
                                Stdout = "stopped\n",
                                BuildStamp = BuildStamp,
                                Pid = Environment.ProcessId,
                                SocketPath = SocketPath,
                        };
                        return (stopResponse, true);
                }

                if (string.Equals(request.Action, "exec", StringComparison.OrdinalIgnoreCase))
                {
                        DaemonResponse execResponse = await ExecuteWorkspaceRequestAsync(request).ConfigureAwait(false);
                        return (execResponse, false);
                }

                return (new DaemonResponse { ExitCode = 2, Stderr = $"Unknown daemon action '{request.Action}'.\n" }, false);
        }

        public DaemonResponse BuildStatusResponse()
        {
                long uptimeSeconds = Math.Max(0L, (long)(DateTime.UtcNow - StartedUtc).TotalSeconds);
                return new DaemonResponse
                {
                        ExitCode = 0,
                        BuildStamp = BuildStamp,
                        Pid = Environment.ProcessId,
                        UptimeSeconds = uptimeSeconds,
                        SyntaxTreeCount = Host.GetLoadedSyntaxTreeCount(),
                        Revision = Host.Revision,
                        SocketPath = SocketPath,
                };
        }

        public async Task<DaemonResponse> ExecuteWorkspaceRequestAsync(DaemonRequest request)
        {
                if (
                        !string.IsNullOrWhiteSpace(request.BuildStamp)
                        && !string.Equals(request.BuildStamp, BuildStamp, StringComparison.Ordinal)
                )
                {
                        return new DaemonResponse
                        {
                                ExitCode = 1,
                                VersionMismatch = true,
                                BuildStamp = BuildStamp,
                        };
                }

                Interlocked.Increment(ref _activeRequests);
                TouchActivity();
                await _executionLock.WaitAsync().ConfigureAwait(false);
                try
                {
                        return RunLockedQuery(request);
                }
                finally
                {
                        TouchActivity();
                        _executionLock.Release();
                        Interlocked.Decrement(ref _activeRequests);
                }
        }

        public DaemonResponse RunLockedQuery(DaemonRequest request)
        {
                Host.RefreshFromDisk(request.ForceRefreshPaths);
                Dictionary<string, FileFingerprint> beforeSnapshot = Host.CaptureWorkspaceFingerprint();
                long revisionAtStart = Host.Revision;

                using var stdout = new StringWriter();
                using var stderr = new StringWriter();
                int exitCode = Program.ExecuteDaemonPayload(
                        Host,
                        request.Args,
                        request.StdinText ?? string.Empty,
                        stdout,
                        stderr
                );

                BeforePostSnapshotHook?.Invoke();
                Dictionary<string, FileFingerprint> afterSnapshot = Host.CaptureWorkspaceFingerprint();
                bool changedDuringQuery = !RoslynWorkspaceHost.AreWorkspaceFingerprintsEqual(beforeSnapshot, afterSnapshot);
                bool revisionMismatch = request.ExpectRev.HasValue && request.ExpectRev.Value != revisionAtStart;
                bool isStale = changedDuringQuery || revisionMismatch;

                string outputText = stdout.ToString();
                if (isStale)
                {
                        outputText = "[stale]\n" + outputText;
                }

                return new DaemonResponse
                {
                        ExitCode = exitCode,
                        Stdout = outputText,
                        Stderr = stderr.ToString(),
                        IsStale = isStale,
                        Revision = Host.Revision,
                        BuildStamp = BuildStamp,
                        Pid = Environment.ProcessId,
                        SyntaxTreeCount = Host.GetLoadedSyntaxTreeCount(),
                        SocketPath = SocketPath,
                };
        }

        public async Task MonitorIdleAsync(CancellationTokenSource shutdownCts)
        {
                int pollMs = (int)Math.Clamp(IdleTimeout.TotalMilliseconds / 4.0, 50.0, 1000.0);
                while (!shutdownCts.IsCancellationRequested)
                {
                        try
                        {
                                await Task.Delay(pollMs, shutdownCts.Token).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException)
                        {
                                return;
                        }

                        if (IsIdleExpired())
                        {
                                shutdownCts.Cancel();
                                return;
                        }
                }
        }

        public bool IsIdleExpired()
        {
                if (Volatile.Read(ref _activeRequests) > 0)
                {
                        return false;
                }

                long lastTicks = Interlocked.Read(ref _lastActivityUtcTicks);
                long elapsedTicks = DateTime.UtcNow.Ticks - lastTicks;
                return elapsedTicks >= IdleTimeout.Ticks;
        }

        public void TouchActivity()
        {
                Interlocked.Exchange(ref _lastActivityUtcTicks, DateTime.UtcNow.Ticks);
        }

        public void WritePidFile()
        {
                try
                {
                        File.WriteAllText(
                                PidFilePath,
                                Environment.ProcessId.ToString(CultureInfo.InvariantCulture) + "\n",
                                DaemonProtocol.Utf8NoBom
                        );
                }
                catch (IOException)
                {
                }
        }

        public async Task WaitForInFlightExecutionAsync()
        {
                await _executionLock.WaitAsync().ConfigureAwait(false);
                _executionLock.Release();
        }

        public void CleanupSocketAndPid()
        {
                DaemonProtocol.TryDeleteFileQuietly(SocketPath);
                DaemonProtocol.TryDeleteFileQuietly(PidFilePath);
        }

        public static async Task AwaitQuietlyAsync(Task task)
        {
                try
                {
                        await task.ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                }
        }

        public static List<IDisposable> RegisterSignals(CancellationTokenSource cts)
        {
                var registrations = new List<IDisposable>();
                if (OperatingSystem.IsWindows())
                {
                        return registrations;
                }

                registrations.Add(
                        PosixSignalRegistration.Create(
                                PosixSignal.SIGTERM,
                                ctx =>
                                {
                                        ctx.Cancel = true;
                                        cts.Cancel();
                                }
                        )
                );
                registrations.Add(
                        PosixSignalRegistration.Create(
                                PosixSignal.SIGINT,
                                ctx =>
                                {
                                        ctx.Cancel = true;
                                        cts.Cancel();
                                }
                        )
                );
                registrations.Add(
                        PosixSignalRegistration.Create(
                                PosixSignal.SIGHUP,
                                ctx => ctx.Cancel = true
                        )
                );
                return registrations;
        }

        public static void DisposeSignalHandlers(List<IDisposable> handlers)
        {
                foreach (IDisposable handler in handlers)
                {
                        handler.Dispose();
                }
        }

        public void Dispose()
        {
                _executionLock.Dispose();
        }
}
