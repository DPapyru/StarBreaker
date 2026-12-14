#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using StarBreaker.Tools.SbCli;
using Xunit;

namespace StarBreaker.Tests.Tools;

/// <summary>
/// SbCli v3 语义读（sb show）与免行号批编辑（sym / match）的无头单元测试。
/// </summary>
public sealed class SbCliV3SemanticEditTests
{
        private static readonly string[] BatchGameArgs = { "batch", "--scope", "game" };

        /// <summary>
        /// 验证 sb show 支持唯一符号完整源码输出、重载消歧、partial 定义列表与文件过滤、--limit 截断以及 batch 集成。
        /// </summary>
        [Fact]
        public void Show_PrintsFullSourceDisambiguatesOverloadsAndPartialsAndSupportsBatch()
        {
                var gameSources = new Dictionary<string, string>
                {
                        ["src/game/Actor.cs"] = """
                                #nullable enable
                                namespace Demo.Game;

                                public partial class Actor
                                {
                                        public int Health;

                                        public int Damage(int amount)
                                        {
                                                Health -= amount;
                                                return Health;
                                        }

                                        public int Damage(int amount, bool critical)
                                        {
                                                int total = critical ? amount * 2 : amount;
                                                Health -= total;
                                                return Health;
                                        }
                                }
                                """,
                        ["src/game/Actor.Move.cs"] = """
                                #nullable enable
                                namespace Demo.Game;

                                public partial class Actor
                                {
                                        public int X;

                                        public void Move(int dx)
                                        {
                                                X += dx;
                                        }
                                }
                                """,
                };
                RoslynWorkspaceHost host = RoslynWorkspaceHost.CreateFromSources("/repo", gameSources);

                (int ambigCode, string ambigOut, string ambigErr) = SbCliQueryTests.InvokeCli(host, "show", "Actor.Damage");
                Assert.Equal(0, ambigCode);
                Assert.Equal(string.Empty, ambigErr);
                Assert.Contains("AMBIGUOUS 2 matches for 'Actor.Damage':", ambigOut, StringComparison.Ordinal);
                Assert.Contains("CAND method int Actor.Damage(int amount) @ src/game/Actor.cs:8-12", ambigOut, StringComparison.Ordinal);
                Assert.Contains("CAND method int Actor.Damage(int amount, bool critical) @ src/game/Actor.cs:14-19", ambigOut, StringComparison.Ordinal);

                (int exactCode, string exactOut, _) = SbCliQueryTests.InvokeCli(host, "show", "Actor.Damage(int, bool)");
                Assert.Equal(0, exactCode);
                Assert.Contains("SHOW method int Actor.Damage(int amount, bool critical) @ src/game/Actor.cs:14-19", exactOut, StringComparison.Ordinal);
                Assert.Contains("int total = critical ? amount * 2 : amount;", exactOut, StringComparison.Ordinal);

                (int copySigCode, string copySigOut, _) = SbCliQueryTests.InvokeCli(host, "show", "int Actor.Damage(int amount)");
                Assert.Equal(0, copySigCode);
                Assert.Contains("SHOW method int Actor.Damage(int amount) @ src/game/Actor.cs:8-12", copySigOut, StringComparison.Ordinal);
                Assert.Contains("Health -= amount;", copySigOut, StringComparison.Ordinal);

                (int partialCode, string partialOut, _) = SbCliQueryTests.InvokeCli(host, "show", "Actor");
                Assert.Equal(0, partialCode);
                Assert.Contains("AMBIGUOUS 2 matches for 'Actor':", partialOut, StringComparison.Ordinal);
                Assert.Contains("src/game/Actor.Move.cs:4-12", partialOut, StringComparison.Ordinal);
                Assert.Contains("src/game/Actor.cs:4-20", partialOut, StringComparison.Ordinal);

                (int filteredCode, string filteredOut, _) = SbCliQueryTests.InvokeCli(host, "show", "Actor", "Actor.Move.cs", "--limit", "4");
                Assert.Equal(0, filteredCode);
                Assert.Contains("SHOW class Demo.Game.Actor @ src/game/Actor.Move.cs:4-12", filteredOut, StringComparison.Ordinal);
                Assert.Contains("... +5 more lines (limit 4)", filteredOut, StringComparison.Ordinal);

                using var batchIn = new StringReader("show Actor.Move\nshow Actor.Health\n");
                using var batchOut = new StringWriter();
                using var batchErr = new StringWriter();
                int batchCode = StarBreaker.Tools.SbCli.Program.Run(
                        BatchGameArgs,
                        batchIn,
                        batchOut,
                        batchErr,
                        host
                );
                Assert.Equal(0, batchCode);
                Assert.Equal(string.Empty, batchErr.ToString());
                Assert.Contains("=== show Actor.Move ===", batchOut.ToString(), StringComparison.Ordinal);
                Assert.Contains("X += dx;", batchOut.ToString(), StringComparison.Ordinal);
                Assert.Contains("public int Health;", batchOut.ToString(), StringComparison.Ordinal);
        }

        /// <summary>
        /// 验证 sb show 在常驻 Daemon 模式下支持热查询与 --expect-rev 过期标记。
        /// </summary>
        [Fact]
        public async Task Show_WorksOverDaemonAndHonorsExpectRev()
        {
                string root = CreateTempRoot("show-daemon");
                string socketPath = Path.Combine(root, ".local", "sbcli", "daemon.sock");
                using var cts = new CancellationTokenSource();
                Task? serverTask = null;
                DaemonServer? server = null;
                try
                {
                        CreateMinimalGameWorkspace(
                                root,
                                "src/game/Counter.cs",
                                """
                                #nullable enable
                                namespace Demo.Game;

                                public sealed class Counter
                                {
                                        public int Value;

                                        public int Increment() => ++Value;
                                }
                                """
                        );

                        RoslynWorkspaceHost host = RoslynWorkspaceHost.CreateFromDisk(root);
                        server = new DaemonServer(host, socketPath, TimeSpan.FromSeconds(30));
                        serverTask = Task.Run(() => server.RunAsync(cts.Token));
                        WaitForSocketReady(socketPath);

                        (int okCode, string okOut, string okErr) = InvokeSbCli(
                                "show",
                                "Counter.Increment",
                                "--scope",
                                "game",
                                "--repo",
                                root,
                                "--socket",
                                socketPath
                        );
                        Assert.Equal(0, okCode);
                        Assert.Equal(string.Empty, okErr);
                        Assert.Contains("SHOW method int Counter.Increment() @ src/game/Counter.cs:8-8", okOut, StringComparison.Ordinal);
                        Assert.Contains("public int Increment() => ++Value;", okOut, StringComparison.Ordinal);

                        (int staleCode, string staleOut, _) = InvokeSbCli(
                                "show",
                                "Counter.Increment",
                                "--scope",
                                "game",
                                "--expect-rev",
                                "999",
                                "--repo",
                                root,
                                "--socket",
                                socketPath
                        );
                        Assert.Equal(0, staleCode);
                        Assert.StartsWith("[stale]\n", staleOut, StringComparison.Ordinal);
                }
                finally
                {
                        DaemonClient.Stop(socketPath);
                        cts.Cancel();
                        if (serverTask is not null)
                        {
                                try
                                {
                                        await serverTask.WaitAsync(TimeSpan.FromSeconds(2));
                                }
                                catch (TimeoutException)
                                {
                                }
                        }

                        server?.Dispose();
                        DeleteDirectoryQuietly(root);
                }
        }

        /// <summary>
        /// 验证 @r/@d/@a/@i sym 支持成员重写、删除、相对插入与类型体首尾追加，且保留合理 Trivia 与缩进。
        /// </summary>
        [Fact]
        public void Apply_SymDirectivesSupportMemberRewriteDeleteAndTypeBodyInsertions()
        {
                string root = CreateTempRoot("sym-ops");
                try
                {
                        string csPath = CreateMinimalGameWorkspace(
                                root,
                                "src/game/Calculator.cs",
                                """
                                #nullable enable
                                namespace Demo.Game;

                                public sealed class Calculator
                                {
                                        public int Offset = 1;

                                        public int Compute(int x)
                                        {
                                                return x + Offset;
                                        }

                                        public int Compute(int x, int y)
                                        {
                                                return x + y + Offset;
                                        }

                                        public int Legacy() => 0;
                                }
                                """
                        );

                        string draft = WriteTempFile(
                                root,
                                ".local/01-calc.edit",
                                """
                                @file src/game/Calculator.cs
                                @i sym Calculator
                                public const int BaseScale = 2;
                                @end
                                @r sym Calculator.Compute(int)
                                public int Compute(int x)
                                {
                                        return (x + Offset) * BaseScale;
                                }
                                @end
                                @a sym Calculator.Compute(int, int)
                                public int Triple(int x) => x * 3;
                                @end
                                @d sym Calculator.Legacy
                                @a sym Calculator
                                public int TailValue() => BaseScale;
                                @end
                                """
                        );

                        (int code, string stdout, string stderr) = InvokeSbCli(
                                "apply",
                                draft,
                                "--worktree",
                                "--strict-exit",
                                "--no-daemon",
                                "--repo",
                                root
                        );
                        Assert.Equal(0, code);
                        Assert.Equal(string.Empty, stdout);
                        Assert.Equal(string.Empty, stderr);

                        string updated = File.ReadAllText(csPath);
                        Assert.Contains("        public const int BaseScale = 2;\n        public int Offset = 1;", updated, StringComparison.Ordinal);
                        Assert.Contains("        public int Compute(int x)\n        {\n                return (x + Offset) * BaseScale;\n        }", updated, StringComparison.Ordinal);
                        Assert.Contains("        public int Triple(int x) => x * 3;", updated, StringComparison.Ordinal);
                        Assert.Contains("        public int TailValue() => BaseScale;\n}", updated, StringComparison.Ordinal);
                        Assert.DoesNotContain("Legacy", updated, StringComparison.Ordinal);
                }
                finally
                {
                        DeleteDirectoryQuietly(root);
                }
        }

        /// <summary>
        /// 验证 sym 歧义重载或缺失符号时原子拒写（退出码 2），不修改批次内任何文件并输出候选签名。
        /// </summary>
        [Fact]
        public void Apply_SymAmbiguityOrMissingRejectsBatchAtomicallyWithCandidates()
        {
                string root = CreateTempRoot("sym-atomic");
                try
                {
                        const string sourceA = """
                                #nullable enable
                                namespace Demo.Game;

                                public sealed class Alpha
                                {
                                        public int Ping() => 1;
                                }
                                """;
                        const string sourceB = """
                                #nullable enable
                                namespace Demo.Game;

                                public sealed class Beta
                                {
                                        public int Run(int a) => a;

                                        public int Run(string s) => s.Length;
                                }
                                """;
                        string pathA = CreateMinimalGameWorkspace(root, "src/game/Alpha.cs", sourceA);
                        string pathB = WriteTempFile(root, "src/game/Beta.cs", sourceB);

                        string draftA = WriteTempFile(
                                root,
                                ".local/01-alpha.edit",
                                """
                                @file src/game/Alpha.cs
                                @r sym Alpha.Ping
                                public int Ping() => 2;
                                @end
                                """
                        );
                        string draftB = WriteTempFile(
                                root,
                                ".local/02-beta.edit",
                                """
                                @file src/game/Beta.cs
                                @r sym Beta.Run
                                public int Run(int a) => a + 1;
                                @end
                                """
                        );

                        (int ambigCode, _, string ambigErr) = InvokeSbCli(
                                "apply",
                                draftA,
                                draftB,
                                "--worktree",
                                "--no-daemon",
                                "--repo",
                                root
                        );
                        Assert.Equal(2, ambigCode);
                        Assert.Contains("ERR ambiguous sym 'Beta.Run'", ambigErr, StringComparison.Ordinal);
                        Assert.Contains("Beta.Run(int a)", ambigErr, StringComparison.Ordinal);
                        Assert.Contains("Beta.Run(string s)", ambigErr, StringComparison.Ordinal);
                        Assert.Equal(sourceA, File.ReadAllText(pathA));
                        Assert.Equal(sourceB, File.ReadAllText(pathB));

                        string missingDraft = WriteTempFile(
                                root,
                                ".local/03-missing.edit",
                                "@file src/game/Beta.cs\n@d sym Beta.DoesNotExist\n"
                        );
                        (int missCode, _, string missErr) = InvokeSbCli(
                                "apply",
                                missingDraft,
                                "--worktree",
                                "--no-daemon",
                                "--repo",
                                root
                        );
                        Assert.Equal(2, missCode);
                        Assert.Contains("ERR sym not found in src/game/Beta.cs: 'Beta.DoesNotExist'", missErr, StringComparison.Ordinal);
                        Assert.Equal(sourceB, File.ReadAllText(pathB));
                }
                finally
                {
                        DeleteDirectoryQuietly(root);
                }
        }

        /// <summary>
        /// 验证 @r/@a/@i match [in Symbol] 支持缩进归一化严格单命中，并在 0 命中或多命中时提供预览/行号且原子拒写。
        /// </summary>
        [Fact]
        public void Apply_MatchDirectivesNormalizeIndentEnforceUniqueHitAndReportDiagnostics()
        {
                string root = CreateTempRoot("match-ops");
                try
                {
                        const string initial = """
                                #nullable enable
                                namespace Demo.Game;

                                public sealed class Guard
                                {
                                        public int First(int x)
                                        {
                                                if (x <= 0)
                                                        return 0;

                                                return x;
                                        }

                                        public int Second(int x)
                                        {
                                                if (x <= 0)
                                                        return 0;

                                                return x * 2;
                                        }
                                }
                                """;
                        string csPath = CreateMinimalGameWorkspace(root, "src/game/Guard.cs", initial);

                        string dupDraft = WriteTempFile(
                                root,
                                ".local/dup.edit",
                                """
                                @file src/game/Guard.cs
                                @r match
                                if (x <= 0)
                                        return 0;
                                @with
                                if (x <= 0)
                                        return -1;
                                @end
                                """
                        );
                        (int dupCode, _, string dupErr) = InvokeSbCli("apply", dupDraft, "--worktree", "--no-daemon", "--repo", root);
                        Assert.Equal(2, dupCode);
                        Assert.Contains("ERR ambiguous match in src/game/Guard.cs (2 hits in scope file): lines 8-9, 16-17", dupErr, StringComparison.Ordinal);
                        Assert.Equal(initial, File.ReadAllText(csPath));

                        string missDraft = WriteTempFile(
                                root,
                                ".local/miss.edit",
                                """
                                @file src/game/Guard.cs
                                @r match in Guard.First
                                if (x == 999)
                                        return 0;
                                @with
                                return 1;
                                @end
                                """
                        );
                        (int missCode, _, string missErr) = InvokeSbCli("apply", missDraft, "--worktree", "--no-daemon", "--repo", root);
                        Assert.Equal(2, missCode);
                        Assert.Contains("ERR match not found in src/game/Guard.cs (scope Guard.First", missErr, StringComparison.Ordinal);
                        Assert.Contains("if (x <= 0)", missErr, StringComparison.Ordinal);
                        Assert.Equal(initial, File.ReadAllText(csPath));

                        string scopedDraft = WriteTempFile(
                                root,
                                ".local/scoped.edit",
                                """
                                @file src/game/Guard.cs
                                @r match in Guard.First
                                if (x <= 0)
                                        return 0;
                                @with
                                if (x <= 0)
                                        return -1;
                                @end
                                @i match in Guard.Second
                                return x * 2;
                                @with
                                if (x > 100)
                                        return 200;
                                @end
                                @a match in Guard.First
                                return x;
                                @with
                                _ = x;
                                @end
                                """
                        );
                        (int okCode, string okOut, string okErr) = InvokeSbCli(
                                "apply",
                                scopedDraft,
                                "--worktree",
                                "--strict-exit",
                                "--no-daemon",
                                "--repo",
                                root
                        );
                        Assert.Equal(0, okCode);
                        Assert.Equal(string.Empty, okErr);
                        Assert.Contains("[CS0162]", okOut, StringComparison.Ordinal);

                        string updated = File.ReadAllText(csPath);
                        Assert.Contains("                if (x <= 0)\n                        return -1;", updated, StringComparison.Ordinal);
                        Assert.Contains("                if (x > 100)\n                        return 200;\n                return x * 2;", updated, StringComparison.Ordinal);
                }
                finally
                {
                        DeleteDirectoryQuietly(root);
                }
        }

        /// <summary>
        /// 验证混合草稿（行号 + sym + match）的重叠检测原子拒写、合法混用倒序落盘与增量编译/SbLint 反馈。
        /// </summary>
        [Fact]
        public void Apply_MixedDraftDetectsOverlapAndAppliesCleanlyWithIncrementalLint()
        {
                string root = CreateTempRoot("mixed-draft");
                try
                {
                        const string initial = """
                                #nullable enable
                                namespace Demo.Game;

                                public sealed class Mixed
                                {
                                        public int A(int x)
                                        {
                                                if (x < 0)
                                                        return 0;

                                                return x;
                                        }

                                        public int B(int x) => x + 1;
                                }
                                """;
                        string csPath = CreateMinimalGameWorkspace(root, "src/game/Mixed.cs", initial);

                        string overlapDraft = WriteTempFile(
                                root,
                                ".local/overlap.edit",
                                """
                                @file src/game/Mixed.cs
                                @r sym Mixed.A
                                public int A(int x) => x;
                                @end
                                @r match in Mixed.A
                                return x;
                                @with
                                return x + 10;
                                @end
                                """
                        );
                        (int overlapCode, _, string overlapErr) = InvokeSbCli(
                                "apply",
                                overlapDraft,
                                "--worktree",
                                "--no-daemon",
                                "--repo",
                                root
                        );
                        Assert.Equal(2, overlapCode);
                        Assert.Contains("ERR overlapping edits in src/game/Mixed.cs", overlapErr, StringComparison.Ordinal);
                        Assert.Equal(initial, File.ReadAllText(csPath));

                        string mixedDraft = WriteTempFile(
                                root,
                                ".local/mixed.edit",
                                """
                                @file src/game/Mixed.cs
                                @a 2 | namespace Demo.Game;
                                using System;
                                @end
                                @r match in Mixed.A
                                if (x < 0)
                                        return 0;
                                @with
                                if (x < 0)
                                        return Math.Abs(x);
                                @end
                                @r sym Mixed.B
                                public int B(int x) => x + 2;
                                @end
                                @a sym Mixed
                                public int C() => 3;
                                @end
                                """
                        );
                        (int okCode, string okOut, string okErr) = InvokeSbCli(
                                "apply",
                                mixedDraft,
                                "--worktree",
                                "--strict-exit",
                                "--no-daemon",
                                "--repo",
                                root
                        );
                        Assert.Equal(0, okCode);
                        Assert.Equal(string.Empty, okOut);
                        Assert.Equal(string.Empty, okErr);

                        string updated = File.ReadAllText(csPath);
                        Assert.Contains("using System;", updated, StringComparison.Ordinal);
                        Assert.Contains("return Math.Abs(x);", updated, StringComparison.Ordinal);
                        Assert.Contains("public int B(int x) => x + 2;", updated, StringComparison.Ordinal);
                        Assert.Contains("public int C() => 3;", updated, StringComparison.Ordinal);
                }
                finally
                {
                        DeleteDirectoryQuietly(root);
                }
        }

        private static string CreateTempRoot(string prefix)
        {
                string root = Path.Combine(Path.GetTempPath(), $"starbreaker-{prefix}-{Guid.NewGuid():N}");
                Directory.CreateDirectory(root);
                return root;
        }

        private static string CreateMinimalGameWorkspace(string root, string relativeCsPath, string source)
        {
                WriteTempFile(root, "StarBreaker.sln", string.Empty);
                WriteTempFile(
                        root,
                        "src/game/StarBreaker.csproj",
                        """
                        <Project Sdk="Microsoft.NET.Sdk">
                                <PropertyGroup>
                                        <TargetFramework>net8.0</TargetFramework>
                                        <Nullable>enable</Nullable>
                                </PropertyGroup>
                        </Project>
                        """
                );
                return WriteTempFile(root, relativeCsPath, source);
        }

        private static string WriteTempFile(string root, string relativePath, string content)
        {
                string fullPath = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
                string? dir = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrWhiteSpace(dir))
                        Directory.CreateDirectory(dir);

                File.WriteAllText(fullPath, content.Replace("\r\n", "\n", StringComparison.Ordinal), DraftEditApplier.Utf8NoBom);
                return fullPath;
        }

        private static void WaitForSocketReady(string socketPath)
        {
                DateTime deadline = DateTime.UtcNow.AddSeconds(5);
                while (DateTime.UtcNow < deadline)
                {
                        if (DaemonClient.GetStatus(socketPath) is not null)
                                return;

                        Thread.Sleep(30);
                }

                throw new TimeoutException($"Timed out waiting for daemon socket: {socketPath}");
        }

        private static (int ExitCode, string Stdout, string Stderr) InvokeSbCli(params string[] args)
        {
                using var stdin = new StringReader(string.Empty);
                using var stdout = new StringWriter();
                using var stderr = new StringWriter();
                int exitCode = StarBreaker.Tools.SbCli.Program.Run(args, stdin, stdout, stderr);
                return (exitCode, stdout.ToString(), stderr.ToString());
        }

        private static void DeleteDirectoryQuietly(string path)
        {
                if (!Directory.Exists(path))
                        return;

                try
                {
                        Directory.Delete(path, recursive: true);
                }
                catch (IOException)
                {
                }
        }
}
