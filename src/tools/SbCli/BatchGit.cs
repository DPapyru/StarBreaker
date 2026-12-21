#nullable enable

using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace StarBreaker.Tools.SbCli;

public static partial class BatchGit
{
        [GeneratedRegex(@"^[a-zA-Z][a-zA-Z0-9_-]*/[0-9]+-.+$", RegexOptions.CultureInvariant)]
        public static partial Regex IssueBranch();

        public static string Run(string root, params string[] args)
        {
                var info = new ProcessStartInfo("git")
                {
                        WorkingDirectory = root,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                };
                info.ArgumentList.Add("--literal-pathspecs");
                foreach (string arg in args)
                {
                        info.ArgumentList.Add(arg);
                }

                using Process process = Process.Start(info) ?? throw new IOException("Cannot start git");
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();
                process.WaitForExit();
                if (process.ExitCode != 0)
                        throw new IOException($"git {args[0]} failed: {error.GetAwaiter().GetResult().Trim()}");

                return output.GetAwaiter().GetResult().TrimEnd();
        }

        public static string? Branch(string root)
        {
                string branch = Run(root, "branch", "--show-current");
                return IssueBranch().IsMatch(branch) ? branch : null;
        }

        public static void Commit(string root, string branch, string baseline, DraftApplyResult applied)
        {
                if (Branch(root) != branch || Run(root, "rev-parse", "HEAD") != baseline)
                        throw new IOException("Branch or HEAD changed during apply");

                string[] paths = applied.AppliedTargetRelativePaths.ToArray();
                if (paths.Length == 0)
                        return;

                Run(root, ["add", "--intent-to-add", "--", .. paths]);
                if (Run(root, ["diff", "--name-only", "HEAD", "--", .. paths]).Length != 0)
                        Run(root, ["commit", "--only", "-m", "wip: sb apply", "--", .. paths]);
        }
}
