#nullable enable

using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace StarBreaker.Tools.SbCli;

public sealed class DaemonRequest
{
        public string Action { get; set; } = string.Empty;
        public string[] Args { get; set; } = Array.Empty<string>();
        public string? StdinText { get; set; }
        public string BuildStamp { get; set; } = string.Empty;
        public long? ExpectRev { get; set; }
        public string[]? ForceRefreshPaths { get; set; }
}

public sealed class DaemonResponse
{
        public int ExitCode { get; set; }
        public string Stdout { get; set; } = string.Empty;
        public string Stderr { get; set; } = string.Empty;
        public bool IsStale { get; set; }
        public long Revision { get; set; }
        public string BuildStamp { get; set; } = string.Empty;
        public int Pid { get; set; }
        public long UptimeSeconds { get; set; }
        public int SyntaxTreeCount { get; set; }
        public string SocketPath { get; set; } = string.Empty;
        public bool VersionMismatch { get; set; }
}

public static class DaemonProtocol
{
        public const int DefaultIdleSeconds = 900;
        public const int DefaultRequestTimeoutMs = 30000;
        public const int DefaultStartupTimeoutMs = 20000;
        public const int ProbeTimeoutMs = 500;

        public static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

        public static readonly JsonSerializerOptions JsonOptions = new()
        {
                WriteIndented = false,
        };

        public static string GetBuildStamp()
        {
                return typeof(Program).Assembly.ManifestModule.ModuleVersionId.ToString("N");
        }

        public static string GetDefaultSocketPath(string repoRoot)
        {
                string normalized = RoslynWorkspaceHost.NormalizeRootPath(repoRoot);
                return Path.Combine(normalized, ".local", "sbcli", "daemon.sock");
        }

        public static string ResolveSocketPath(string repoRoot, string? socketOverride)
        {
                if (!string.IsNullOrWhiteSpace(socketOverride))
                {
                        return Path.GetFullPath(socketOverride);
                }

                return GetDefaultSocketPath(repoRoot);
        }

        public static string GetPidFilePath(string socketPath)
        {
                return socketPath + ".pid";
        }

        public static string FormatStatusLine(DaemonResponse status)
        {
                ArgumentNullException.ThrowIfNull(status);
                return string.Create(
                        CultureInfo.InvariantCulture,
                        $"running pid={status.Pid} uptime={status.UptimeSeconds}s trees={status.SyntaxTreeCount} rev={status.Revision} socket={status.SocketPath}"
                );
        }

        public static string Serialize<T>(T value)
        {
                return JsonSerializer.Serialize(value, JsonOptions);
        }

        public static T? Deserialize<T>(string jsonLine)
        {
                if (string.IsNullOrWhiteSpace(jsonLine))
                {
                        return default;
                }

                return JsonSerializer.Deserialize<T>(jsonLine, JsonOptions);
        }

        public static void TryDeleteFileQuietly(string path)
        {
                try
                {
                        if (File.Exists(path))
                        {
                                File.Delete(path);
                        }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
        }
}
