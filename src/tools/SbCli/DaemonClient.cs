#nullable enable

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;

namespace StarBreaker.Tools.SbCli;

public static class DaemonClient
{
        public static bool TryConnectBriefly(string socketPath)
        {
                try
                {
                        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                        using var cts = new CancellationTokenSource(DaemonProtocol.ProbeTimeoutMs);
                        socket.ConnectAsync(new UnixDomainSocketEndPoint(socketPath), cts.Token)
                                .AsTask()
                                .GetAwaiter()
                                .GetResult();
                        return true;
                }
                catch (Exception ex) when (ex is SocketException or OperationCanceledException or IOException)
                {
                        return false;
                }
        }

        public static DaemonResponse? TrySendRequest(
                string socketPath,
                DaemonRequest request,
                int timeoutMs = DaemonProtocol.DefaultRequestTimeoutMs
        )
        {
                ArgumentNullException.ThrowIfNull(request);
                if (!File.Exists(socketPath))
                {
                        return null;
                }

                try
                {
                        using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                        using var connectCts = new CancellationTokenSource(Math.Min(timeoutMs, 2000));
                        socket.ConnectAsync(new UnixDomainSocketEndPoint(socketPath), connectCts.Token)
                                .AsTask()
                                .GetAwaiter()
                                .GetResult();
                        socket.ReceiveTimeout = timeoutMs;
                        socket.SendTimeout = timeoutMs;

                        using var stream = new NetworkStream(socket, ownsSocket: false);
                        using var writer = new StreamWriter(stream, DaemonProtocol.Utf8NoBom, leaveOpen: true)
                        {
                                NewLine = "\n",
                        };
                        using var reader = new StreamReader(stream, DaemonProtocol.Utf8NoBom, leaveOpen: true);

                        writer.WriteLine(DaemonProtocol.Serialize(request));
                        writer.Flush();

                        string? responseLine = reader.ReadLine();
                        return responseLine is null
                                ? null
                                : DaemonProtocol.Deserialize<DaemonResponse>(responseLine);
                }
                catch (Exception ex) when (
                        ex is SocketException
                        or IOException
                        or JsonException
                        or OperationCanceledException
                )
                {
                        return null;
                }
        }

        public static DaemonResponse? GetStatus(string socketPath)
        {
                var request = new DaemonRequest
                {
                        Action = "status",
                        BuildStamp = DaemonProtocol.GetBuildStamp(),
                };
                return TrySendRequest(socketPath, request, DaemonProtocol.ProbeTimeoutMs * 4);
        }

        public static bool Stop(string socketPath)
        {
                var request = new DaemonRequest
                {
                        Action = "stop",
                        BuildStamp = DaemonProtocol.GetBuildStamp(),
                };
                DaemonResponse? response = TrySendRequest(socketPath, request, 3000);
                if (response is not null)
                {
                        WaitForSocketStopped(socketPath, timeoutMs: 5000);
                        CleanupStaleFilesIfStopped(socketPath);
                        return true;
                }

                CleanupStaleFilesIfStopped(socketPath);
                return false;
        }

        public static DaemonResponse? EnsureRunning(
                string repoRoot,
                string socketPath,
                int idleSeconds = DaemonProtocol.DefaultIdleSeconds
        )
        {
                string expectedStamp = DaemonProtocol.GetBuildStamp();
                DaemonResponse? current = GetStatus(socketPath);
                if (current is not null)
                {
                        if (string.Equals(current.BuildStamp, expectedStamp, StringComparison.Ordinal))
                        {
                                return current;
                        }

                        Stop(socketPath);
                }

                using Process? process = StartBackgroundDaemonProcess(repoRoot, socketPath, idleSeconds);
                if (process is null)
                {
                        return null;
                }

                return WaitForDaemonReady(socketPath, process, DaemonProtocol.DefaultStartupTimeoutMs);
        }

        public static DaemonResponse? TryExecute(
                string repoRoot,
                string socketPath,
                string[] args,
                string? stdinText,
                long? expectRev,
                string[]? forceRefreshPaths = null,
                int idleSeconds = DaemonProtocol.DefaultIdleSeconds
        )
        {
                DaemonResponse? status = EnsureRunning(repoRoot, socketPath, idleSeconds);
                if (status is null)
                {
                        return null;
                }

                var request = new DaemonRequest
                {
                        Action = "exec",
                        Args = args,
                        StdinText = stdinText,
                        BuildStamp = DaemonProtocol.GetBuildStamp(),
                        ExpectRev = expectRev,
                        ForceRefreshPaths = forceRefreshPaths,
                };

                DaemonResponse? response = TrySendRequest(socketPath, request);
                if (response is not null && response.VersionMismatch)
                {
                        Stop(socketPath);
                        if (EnsureRunning(repoRoot, socketPath, idleSeconds) is null)
                        {
                                return null;
                        }

                        response = TrySendRequest(socketPath, request);
                }

                return response;
        }

        public static Process? StartBackgroundDaemonProcess(string repoRoot, string socketPath, int idleSeconds)
        {
                string assemblyPath = typeof(Program).Assembly.Location;
                if (string.IsNullOrWhiteSpace(assemblyPath) || !File.Exists(assemblyPath))
                {
                        return null;
                }

                ProcessStartInfo startInfo = BuildDaemonStartInfo(assemblyPath, repoRoot, socketPath, idleSeconds);
                try
                {
                        return Process.Start(startInfo);
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
                {
                        return null;
                }
        }

        public static ProcessStartInfo BuildDaemonStartInfo(
                string assemblyPath,
                string repoRoot,
                string socketPath,
                int idleSeconds
        )
        {
                string idleArg = idleSeconds.ToString(CultureInfo.InvariantCulture);
                if (OperatingSystem.IsWindows())
                {
                        var winInfo = new ProcessStartInfo
                        {
                                FileName = "dotnet",
                                UseShellExecute = false,
                                CreateNoWindow = true,
                        };
                        AddDaemonForegroundArgs(winInfo, assemblyPath, repoRoot, socketPath, idleArg);
                        return winInfo;
                }

                var unixInfo = new ProcessStartInfo
                {
                        FileName = "/bin/sh",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                };
                unixInfo.ArgumentList.Add("-c");
                unixInfo.ArgumentList.Add("exec dotnet \"$@\" </dev/null >/dev/null 2>&1");
                unixInfo.ArgumentList.Add("_");
                AddDaemonForegroundArgs(unixInfo, assemblyPath, repoRoot, socketPath, idleArg);
                return unixInfo;
        }

        public static void AddDaemonForegroundArgs(
                ProcessStartInfo startInfo,
                string assemblyPath,
                string repoRoot,
                string socketPath,
                string idleSecondsArg
        )
        {
                startInfo.ArgumentList.Add(assemblyPath);
                startInfo.ArgumentList.Add("daemon");
                startInfo.ArgumentList.Add("start");
                startInfo.ArgumentList.Add("--foreground");
                startInfo.ArgumentList.Add("--repo");
                startInfo.ArgumentList.Add(repoRoot);
                startInfo.ArgumentList.Add("--socket");
                startInfo.ArgumentList.Add(socketPath);
                startInfo.ArgumentList.Add("--idle-seconds");
                startInfo.ArgumentList.Add(idleSecondsArg);
        }

        public static DaemonResponse? WaitForDaemonReady(string socketPath, Process process, int timeoutMs)
        {
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < timeoutMs)
                {
                        DaemonResponse? status = GetStatus(socketPath);
                        if (status is not null)
                        {
                                return status;
                        }

                        if (process.HasExited)
                        {
                                return GetStatus(socketPath);
                        }

                        Thread.Sleep(50);
                }

                return null;
        }

        public static void WaitForSocketStopped(string socketPath, int timeoutMs)
        {
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < timeoutMs)
                {
                        if (!File.Exists(socketPath) || !TryConnectBriefly(socketPath))
                        {
                                return;
                        }

                        Thread.Sleep(50);
                }
        }

        public static void CleanupStaleFilesIfStopped(string socketPath)
        {
                if (File.Exists(socketPath) && !TryConnectBriefly(socketPath))
                {
                        DaemonProtocol.TryDeleteFileQuietly(socketPath);
                        DaemonProtocol.TryDeleteFileQuietly(DaemonProtocol.GetPidFilePath(socketPath));
                }
        }
}
