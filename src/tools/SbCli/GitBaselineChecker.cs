#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;

namespace StarBreaker.Tools.SbCli;

public static class GitBaselineChecker
{
        public static void CheckTargetsClean(
                string repoRoot,
                IReadOnlyList<string> targetRelativePaths,
                List<string> errors
        )
        {
                ArgumentNullException.ThrowIfNull(targetRelativePaths);
                ArgumentNullException.ThrowIfNull(errors);

                if (targetRelativePaths.Count == 0)
                {
                        return;
                }

                if (!TryRunGitStatus(repoRoot, targetRelativePaths, out string stdout, out string errorMessage))
                {
                        errors.Add($"ERR git check failed: {errorMessage} (commit first or pass --worktree)");
                        return;
                }

                HashSet<string> dirtyPaths = ParsePorcelainZPaths(stdout);
                if (dirtyPaths.Count == 0)
                {
                        return;
                }

                ReportDirtyTargets(targetRelativePaths, dirtyPaths, errors);
        }

        public static bool TryRunGitStatus(
                string repoRoot,
                IReadOnlyList<string> targetRelativePaths,
                out string stdout,
                out string errorMessage
        )
        {
                var startInfo = new ProcessStartInfo
                {
                        FileName = "git",
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                };
                AddGitStatusArguments(startInfo, repoRoot, targetRelativePaths);

                try
                {
                        using Process? process = Process.Start(startInfo);
                        if (process is null)
                        {
                                stdout = string.Empty;
                                errorMessage = "failed to start git process";
                                return false;
                        }

                        var outTask = process.StandardOutput.ReadToEndAsync();
                        var errTask = process.StandardError.ReadToEndAsync();
                        process.WaitForExit();
                        stdout = outTask.GetAwaiter().GetResult();
                        string stderr = errTask.GetAwaiter().GetResult().Trim();
                        if (process.ExitCode != 0)
                        {
                                errorMessage = stderr.Length > 0 ? stderr : $"git exited with code {process.ExitCode}";
                                return false;
                        }

                        errorMessage = string.Empty;
                        return true;
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
                {
                        stdout = string.Empty;
                        errorMessage = ex.Message;
                        return false;
                }
        }

        public static void AddGitStatusArguments(
                ProcessStartInfo startInfo,
                string repoRoot,
                IReadOnlyList<string> targetRelativePaths
        )
        {
                startInfo.ArgumentList.Add("-C");
                startInfo.ArgumentList.Add(repoRoot);
                startInfo.ArgumentList.Add("-c");
                startInfo.ArgumentList.Add("core.quotepath=false");
                startInfo.ArgumentList.Add("status");
                startInfo.ArgumentList.Add("--porcelain=v1");
                startInfo.ArgumentList.Add("-uall");
                startInfo.ArgumentList.Add("--ignored=matching");
                startInfo.ArgumentList.Add("-z");
                startInfo.ArgumentList.Add("--");
                foreach (string relPath in targetRelativePaths)
                {
                        startInfo.ArgumentList.Add(relPath);
                }
        }

        public static HashSet<string> ParsePorcelainZPaths(string rawOutput)
        {
                var dirty = new HashSet<string>(StringComparer.Ordinal);
                if (string.IsNullOrEmpty(rawOutput))
                {
                        return dirty;
                }

                string[] entries = rawOutput.Split('\0');
                for (int i = 0; i < entries.Length; ++i)
                {
                        string entry = entries[i];
                        if (entry.Length < 4)
                        {
                                continue;
                        }

                        string path = entry[3..].Replace('\\', '/');
                        dirty.Add(path);
                        if (IsRenameOrCopyStatus(entry[0], entry[1]) && i + 1 < entries.Length)
                        {
                                ++i;
                        }
                }

                return dirty;
        }

        public static bool IsRenameOrCopyStatus(char x, char y)
        {
                return x is 'R' or 'C' || y is 'R' or 'C';
        }

        public static void ReportDirtyTargets(
                IReadOnlyList<string> targetRelativePaths,
                HashSet<string> dirtyPaths,
                List<string> errors
        )
        {
                bool matchedAny = false;
                foreach (string target in targetRelativePaths)
                {
                        if (dirtyPaths.Contains(target))
                        {
                                errors.Add($"ERR dirty {target}: commit first or pass --worktree");
                                matchedAny = true;
                        }
                }

                if (!matchedAny)
                {
                        foreach (string dirtyPath in dirtyPaths)
                        {
                                errors.Add($"ERR dirty {dirtyPath}: commit first or pass --worktree");
                        }
                }
        }
}
