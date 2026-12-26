#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using StarBreaker.Tools.SbCli;
using Xunit;

namespace StarBreaker.Tests.Tools;

/// <summary>
/// SbCli 单文件草稿批编辑、Git HEAD 基准、静默诊断与轻量常驻 Daemon 的无头集成测试。
/// </summary>
public sealed class SbCliEditAndDaemonTests
{
        /// <summary>
        /// 查询 Watch.Tick 定义的参数数组。
        /// </summary>
        public static readonly string[] DefWatchTickArgs = new[] { "def", "Watch.Tick" };

        /// <summary>
        /// 预期倒序应用多条草稿指令后的目标文件行列表。
        /// </summary>
        public static readonly string[] ExpectedAppliedLines = new[]
        {
                "header0",
                "line1",
                "        before2",
                "        line2",
                "        after2",
                "        replaced34",
                "        line6",
                "        tail7",
        };
        /// <summary>
        /// 失败检索同时匹配忽略大小写的关键词、字面文件片段和提交前缀，并优先返回最新记录。
        /// </summary>
        [Fact]
        public void Memory_QueryCombinesFiltersBeforeLimitingResults()
        {
                using var temp = new TempTestWorkspace();
                using (MemoryDatabase database = FailureMemory.Open(temp.Root))
                {
                        database.Events.AddRange(
                                new MemoryEvent { Head = "abc", Detail = "ERR a_b old" },
                                new MemoryEvent { Head = "abc", Detail = "ERR a_b latest" },
                                new MemoryEvent { Head = "abc", Detail = "ERR axb" },
                                new MemoryEvent { Head = "abc", Detail = "OK a_b" },
                                new MemoryEvent { Head = "cab", Detail = "ERR a_b" });
                        database.SaveChanges();
                }

                (int code, string output, _) = InvokeCli("memory", "query", "err", "--file", "a_b", "--head", "ab", "--limit", "1", "--repo", temp.Root);
                Assert.Equal(0, code);
                Assert.Contains("ERR a_b latest", output, StringComparison.Ordinal);
                Assert.Single(output.Split('\n', StringSplitOptions.RemoveEmptyEntries));
        }

        /// <summary>
        /// 验证草稿协议支持 @a（含 @a 0）、@i、@r、@d、@w、同文件倒序多处修改（含同行 @i N 与 @a N）并保留 8 空格缩进与 LF。
        /// </summary>
        [Fact]
        public void Apply_SupportsAllDirectivesReverseOrderAndExactIndentation()
        {
                using var temp = new TempTestWorkspace();
                string targetRel = "src/game/Lines.txt";
                string targetFull = temp.WriteFile(
                        targetRel,
                        "line1\n        line2\n        line3\n        line4\n        line5\n        line6\n"
                );
                string createdRel = "src/game/Sub/Created.txt";
                string createdFull = Path.Combine(temp.Root, createdRel);

                string draftDir = Path.Combine(temp.Root, ".local", "agent-edits");
                Directory.CreateDirectory(draftDir);
                File.WriteAllText(Path.Combine(draftDir, ".hidden-ignore"), "not a draft");

                string draft1 = Path.Combine(draftDir, "01-lines.edit");
                File.WriteAllText(
                        draft1,
                        """
                        @file src/game/Lines.txt
                        @a 0
                        header0
                        @end
                        @i 2 | line2
                                before2
                        @end
                        @a 2 | line2
                                after2
                        @end
                        @r 3-4 | line3
                                replaced34
                        @end
                        @d 5 | line5
                        @a 6 | line6
                                tail7
                        @end
                        """
                );

                string draft2 = Path.Combine(draftDir, "02-create.edit");
                File.WriteAllText(
                        draft2,
                        """
                        @file src/game/Sub/Created.txt
                        @w
                        namespace Demo;
                        public sealed class Created
                        {
                                public int Value;
                        }
                        @end
                        """
                );

                (int exitCode, string stdout, string stderr) = InvokeCli(
                        "apply",
                        draftDir,
                        "--worktree",
                        "--no-diag",
                        "--repo",
                        temp.Root
                );

                Assert.Equal(0, exitCode);
                Assert.Equal(string.Empty, stdout);
                Assert.Equal(string.Empty, stderr);

                string expected = string.Join('\n', ExpectedAppliedLines) + "\n";
                string actual = File.ReadAllText(targetFull, Encoding.UTF8);
                Assert.Equal(expected, actual);
                Assert.DoesNotContain("\r", actual, StringComparison.Ordinal);

                Assert.True(File.Exists(createdFull));
                Assert.Contains("        public int Value;\n", File.ReadAllText(createdFull, Encoding.UTF8), StringComparison.Ordinal);
                Assert.False(File.Exists(draft1));
                Assert.False(File.Exists(draft2));
                Assert.True(File.Exists(Path.Combine(draftDir, ".hidden-ignore")));
        }

        /// <summary>
        /// 验证锚点不匹配时输出错误定位与前后上下文，零文件落盘并返回退出码 2。
        /// </summary>
        [Fact]
        public void Apply_AnchorMismatchPrintsContextAndWritesZeroFiles()
        {
                using var temp = new TempTestWorkspace();
                string file1Original = "alpha\nbeta\ngamma\ndelta\nepsilon\n";
                string file2Original = "one\ntwo\nthree\nfour\nfive\n";
                string file1Full = temp.WriteFile("src/game/First.txt", file1Original);
                string file2Full = temp.WriteFile("src/game/Second.txt", file2Original);

                string draft1 = temp.WriteFile(
                        ".local/edits/1.edit",
                        """
                        @file src/game/First.txt
                        @a 1 | alpha
                        inserted
                        @end
                        """
                );
                string draft2 = temp.WriteFile(
                        ".local/edits/2.edit",
                        """
                        @file src/game/Second.txt
                        @r 3 | WRONG_ANCHOR
                        changed
                        @end
                        """
                );

                (int exitCode, string stdout, string stderr) = InvokeCli(
                        "apply",
                        draft1,
                        draft2,
                        "--worktree",
                        "--no-diag",
                        "--repo",
                        temp.Root
                );

                Assert.Equal(2, exitCode);
                Assert.Equal(string.Empty, stdout);
                Assert.Contains("ERR anchor mismatch src/game/Second.txt:3", stderr, StringComparison.Ordinal);
                Assert.Contains(">    3 | three", stderr, StringComparison.Ordinal);
                Assert.Contains("2 | two", stderr, StringComparison.Ordinal);
                Assert.Contains("4 | four", stderr, StringComparison.Ordinal);

                Assert.Equal(file1Original, File.ReadAllText(file1Full, Encoding.UTF8));
                Assert.Equal(file2Original, File.ReadAllText(file2Full, Encoding.UTF8));
                Assert.True(File.Exists(draft1));
                Assert.True(File.Exists(draft2));
        }

        /// <summary>
        /// 验证行号越界、区间重叠、重复 @file、跨草稿重复目标与路径逃逸均被拒绝且零写入。
        /// </summary>
        [Fact]
        public void Apply_RejectsBoundsOverlapDuplicateTargetsAndPathEscape()
        {
                using var temp = new TempTestWorkspace();
                string original = "a\nb\nc\nd\n";
                string targetFull = temp.WriteFile("src/game/Target.txt", original);

                string outOfBounds = temp.WriteFile(
                        ".local/oob.edit",
                        "@file src/game/Target.txt\n@d 3-9\n"
                );
                (int oobCode, _, string oobErr) = InvokeCli("apply", outOfBounds, "--worktree", "--no-diag", "--repo", temp.Root);
                Assert.Equal(2, oobCode);
                Assert.Contains("out of bounds", oobErr, StringComparison.Ordinal);

                string overlap = temp.WriteFile(
                        ".local/overlap.edit",
                        "@file src/game/Target.txt\n@r 1-3\nx\n@end\n@d 3-4\n"
                );
                (int overlapCode, _, string overlapErr) = InvokeCli("apply", overlap, "--worktree", "--no-diag", "--repo", temp.Root);
                Assert.Equal(2, overlapCode);
                Assert.Contains("overlapping", overlapErr, StringComparison.Ordinal);

                string multiFileHeader = temp.WriteFile(
                        ".local/multi.edit",
                        "@file src/game/Target.txt\n@file src/game/Other.txt\n@d 1\n"
                );
                (int multiCode, _, string multiErr) = InvokeCli("apply", multiFileHeader, "--worktree", "--no-diag", "--repo", temp.Root);
                Assert.Equal(2, multiCode);
                Assert.Contains("multiple @file", multiErr, StringComparison.Ordinal);

                string dupA = temp.WriteFile(".local/dupA.edit", "@file src/game/Target.txt\n@d 1\n");
                string dupB = temp.WriteFile(".local/dupB.edit", "@file src/game/Target.txt\n@d 2\n");
                (int dupCode, _, string dupErr) = InvokeCli("apply", dupA, dupB, "--worktree", "--no-diag", "--repo", temp.Root);
                Assert.Equal(2, dupCode);
                Assert.Contains("duplicate target", dupErr, StringComparison.Ordinal);

                string escape = temp.WriteFile(".local/escape.edit", "@file ../outside.txt\n@w\nhack\n@end\n");
                (int escapeCode, _, string escapeErr) = InvokeCli("apply", escape, "--worktree", "--no-diag", "--repo", temp.Root);
                Assert.Equal(2, escapeCode);
                Assert.Contains("escapes repository root", escapeErr, StringComparison.Ordinal);

                string gitTarget = temp.WriteFile(".local/git.edit", "@file .git/config\n@w\nbad\n@end\n");
                (int gitCode, _, string gitErr) = InvokeCli("apply", gitTarget, "--worktree", "--no-diag", "--repo", temp.Root);
                Assert.Equal(2, gitCode);
                Assert.Contains(".git", gitErr, StringComparison.Ordinal);

                string mixedWriteAll = temp.WriteFile(".local/mixed.edit", "@file src/game/Target.txt\n@w\nnew\n@end\n@a 1\nx\n@end\n");
                (int mixCode, _, string mixErr) = InvokeCli("apply", mixedWriteAll, "--worktree", "--no-diag", "--repo", temp.Root);
                Assert.Equal(2, mixCode);
                Assert.Contains("@w cannot be mixed", mixErr, StringComparison.Ordinal);

                Assert.Equal(original, File.ReadAllText(targetFull, Encoding.UTF8));
        }

        /// <summary>
        /// 验证 Git HEAD 行号基准：干净文件放行，脏文件与未跟踪文件被拒，--worktree 放行，--keep-drafts 保留草稿。
        /// </summary>
        [Fact]
        public void Apply_EnforcesGitHeadBaselineWorktreeOverrideAndDraftRetention()
        {
                using var temp = new TempTestWorkspace();
                string trackedFull = temp.WriteFile("src/game/Tracked.txt", "v1\nv2\n");
                temp.InitGitAndCommitAll();

                string cleanDraft = temp.WriteFile(
                        ".local/clean.edit",
                        """
                        @file src/game/Tracked.txt
                        @a 2 | v2
                        v3
                        @end
                        """
                );
                (int cleanCode, string cleanOut, string cleanErr) = InvokeCli(
                        "apply",
                        cleanDraft,
                        "--keep-drafts",
                        "--no-diag",
                        "--repo",
                        temp.Root
                );
                Assert.Equal(0, cleanCode);
                Assert.Equal(string.Empty, cleanOut);
                Assert.Equal(string.Empty, cleanErr);
                Assert.Equal("v1\nv2\nv3\n", File.ReadAllText(trackedFull, Encoding.UTF8));
                Assert.True(File.Exists(cleanDraft));

                string dirtyDraft = temp.WriteFile(
                        ".local/dirty.edit",
                        """
                        @file src/game/Tracked.txt
                        @a 3 | v3
                        v4
                        @end
                        """
                );
                (int dirtyCode, _, string dirtyErr) = InvokeCli(
                        "apply",
                        dirtyDraft,
                        "--no-diag",
                        "--repo",
                        temp.Root
                );
                Assert.Equal(2, dirtyCode);
                Assert.Contains("ERR dirty src/game/Tracked.txt: commit first or pass --worktree", dirtyErr, StringComparison.Ordinal);
                Assert.Equal("v1\nv2\nv3\n", File.ReadAllText(trackedFull, Encoding.UTF8));

                (int queryCode, string failures, _) = InvokeCli("memory", "query", "--file", "Tracked.txt", "--repo", temp.Root);
                Assert.Equal(0, queryCode);
                Assert.Contains("ERR dirty src/game/Tracked.txt", failures, StringComparison.Ordinal);
                Assert.Equal(0, InvokeCli("memory", "resolve", "1", "committed baseline", "--repo", temp.Root).ExitCode);
                string history = InvokeCli("memory", "query", "--repo", temp.Root).Stdout;
                Assert.Contains("fix #1", history, StringComparison.Ordinal);
                Assert.Contains("ERR dirty", history, StringComparison.Ordinal);
                Assert.Equal(2, InvokeCli("memory", "resolve", "999", "invalid", "--repo", temp.Root).ExitCode);

                string untrackedFull = temp.WriteFile("src/game/Untracked.txt", "hello\n");
                string untrackedDraft = temp.WriteFile(
                        ".local/untracked.edit",
                        """
                        @file src/game/Untracked.txt
                        @a 1 | hello
                        world
                        @end
                        """
                );
                (int untrackedCode, _, string untrackedErr) = InvokeCli(
                        "apply",
                        untrackedDraft,
                        "--no-diag",
                        "--repo",
                        temp.Root
                );
                Assert.Equal(2, untrackedCode);
                Assert.Contains("ERR dirty src/game/Untracked.txt: commit first or pass --worktree", untrackedErr, StringComparison.Ordinal);
                Assert.Equal("hello\n", File.ReadAllText(untrackedFull, Encoding.UTF8));

                (int worktreeCode, _, string worktreeErr) = InvokeCli(
                        "apply",
                        dirtyDraft,
                        "--worktree",
                        "--no-diag",
                        "--repo",
                        temp.Root
                );
                Assert.Equal(0, worktreeCode);
                Assert.Equal(string.Empty, worktreeErr);
                Assert.Equal("v1\nv2\nv3\nv4\n", File.ReadAllText(trackedFull, Encoding.UTF8));
                Assert.False(File.Exists(dirtyDraft));

                temp.RunGit("commit", "-am", "manual changes");
                temp.RunGit("switch", "-c", "feat/107-test");
                temp.WriteFile("unrelated.txt", "user content");
                temp.RunGit("add", "unrelated.txt");
                string batch = temp.WriteFile(".local/batch.edit", "@file src/game/Tracked.txt\n@a 4 | v4\nv5\n@end\n");
                string added = temp.WriteFile(".local/new.edit", "@file src/game/Added.txt\n@w\nnew\n@end\n");
                (int code, _, string error) = InvokeCli("apply", batch, added, "--repo", temp.Root);
                Assert.Equal(string.Empty, error);
                Assert.Equal(0, code);
                temp.RunGit("diff", "--exit-code", "HEAD", "--", "src/game");
                temp.RunGit("cat-file", "-e", "HEAD:src/game/Added.txt");
                temp.RunGit("ls-files", "--error-unmatch", "unrelated.txt");
                Assert.Equal("unrelated.txt", BatchGit.Run(temp.Root, "diff", "--cached", "--name-only"));
                Assert.Equal(0, InvokeCli("memory", "resolve", "1", "updated baseline", "--repo", temp.Root).ExitCode);
                string repair = InvokeCli("memory", "query", "updated baseline", "--repo", temp.Root).Stdout;
                string repairId = repair.Split(' ')[0].TrimStart('#');
                Assert.Contains("+v5", InvokeCli("memory", "show", repairId, "--repo", temp.Root).Stdout, StringComparison.Ordinal);
                Assert.Equal("src/game/Added.txt\nsrc/game/Tracked.txt", BatchGit.Run(temp.Root, "diff", "--name-only", "HEAD^", "HEAD").ReplaceLineEndings("\n"));
        }

        /// <summary>
        /// 验证 C# 草稿落盘后的静默增量诊断：合法代码 0 字节输出且退出码 0，报错代码保留文件、输出紧凑诊断并支持 --strict-exit。
        /// </summary>
        [Fact]
        public void Apply_RunsSilentDiagnosticsOnValidCSharpAndCompactErrorsOnBrokenCSharp()
        {
                using var temp = new TempTestWorkspace();
                string csFull = temp.CreateMinimalRoslynGameProject(
                        "src/game/Sample.cs",
                        """
                        #nullable enable
                        namespace Demo.Game;

                        public static class Sample
                        {
                                public static int Add(int a, int b)
                                {
                                        return a + b;
                                }
                        }
                        """
                );

                string validDraft = temp.WriteFile(
                        ".local/valid.edit",
                        """
                        @file src/game/Sample.cs
                        @a 9 | }
                                public static int Double(int x)
                                {
                                        return x * 2;
                                }
                        @end
                        """
                );

                (int okCode, string okOut, string okErr) = InvokeCli(
                        "apply",
                        validDraft,
                        "--worktree",
                        "--no-daemon",
                        "--repo",
                        temp.Root
                );
                Assert.Equal(0, okCode);
                Assert.Equal(string.Empty, okOut);
                Assert.Equal(string.Empty, okErr);
                Assert.Contains("Double(int x)", File.ReadAllText(csFull, Encoding.UTF8), StringComparison.Ordinal);

                string brokenDraft = temp.WriteFile(
                        ".local/broken.edit",
                        """
                        @file src/game/Sample.cs
                        @r 8 | return a + b;
                                        return MissingIdentifier;
                        @end
                        """
                );

                (int brokenCode, string brokenOut, string brokenErr) = InvokeCli(
                        "apply",
                        brokenDraft,
                        "--worktree",
                        "--keep-drafts",
                        "--no-daemon",
                        "--repo",
                        temp.Root
                );
                Assert.Equal(0, brokenCode);
                Assert.Equal(string.Empty, brokenErr);
                Assert.Contains("src/game/Sample.cs:8 [CS0103]", brokenOut, StringComparison.Ordinal);
                Assert.Contains("CS0103", InvokeCli("memory", "query", "CS0103", "--repo", temp.Root).Stdout, StringComparison.Ordinal);
                Assert.Contains("MissingIdentifier", File.ReadAllText(csFull, Encoding.UTF8), StringComparison.Ordinal);

                string brokenAgainDraft = temp.WriteFile(
                        ".local/broken2.edit",
                        """
                        @file src/game/Sample.cs
                        @r 8 | return MissingIdentifier;
                                        return AnotherMissingSymbol;
                        @end
                        """
                );

                (int strictCode, string strictOut, string strictErr) = InvokeCli(
                        "apply",
                        brokenAgainDraft,
                        "--worktree",
                        "--strict-exit",
                        "--no-daemon",
                        "--repo",
                        temp.Root
                );
                Assert.Equal(1, strictCode);
                Assert.Equal(string.Empty, strictErr);
                Assert.Contains("src/game/Sample.cs:8 [CS0103]", strictOut, StringComparison.Ordinal);
        }

        /// <summary>
        /// 验证轻量常驻 Daemon 的启动、状态查询、热查询、增量文件刷新、草稿诊断集成与停止清理。
        /// </summary>
        [Fact]
        public void Daemon_LifecycleHotQueryIncrementalRefreshAndStop()
        {
                using var temp = new TempTestWorkspace();
                string csFull = temp.CreateMinimalRoslynGameProject(
                        "src/game/Actor.cs",
                        """
                        #nullable enable
                        namespace Demo.Game;

                        public sealed class Actor
                        {
                                public static int Ping()
                                {
                                        return 1;
                                }
                        }
                        """
                );
                string socketPath = temp.RegisterSocket("d.sock");
                File.WriteAllText(socketPath, "stale-dead-socket-file");

                (int startCode, string startOut, string startErr) = InvokeCli(
                        "daemon",
                        "start",
                        "--repo",
                        temp.Root,
                        "--socket",
                        socketPath,
                        "--idle-seconds",
                        "60"
                );
                Assert.Equal(0, startCode);
                Assert.Equal(string.Empty, startErr);
                Assert.Contains("running pid=", startOut, StringComparison.Ordinal);
                Assert.Contains("trees=1", startOut, StringComparison.Ordinal);
                Assert.True(File.Exists(socketPath));

                (int statusCode, string statusOut, _) = InvokeCli(
                        "daemon",
                        "status",
                        "--repo",
                        temp.Root,
                        "--socket",
                        socketPath
                );
                Assert.Equal(0, statusCode);
                Assert.Contains("running pid=", statusOut, StringComparison.Ordinal);

                (int defCode1, string defOut1, _) = InvokeCli(
                        "def",
                        "Actor.Ping",
                        "--repo",
                        temp.Root,
                        "--socket",
                        socketPath
                );
                Assert.Equal(0, defCode1);
                Assert.Contains("DEF method int Actor.Ping() @ src/game/Actor.cs:6", defOut1, StringComparison.Ordinal);

                File.WriteAllText(
                        csFull,
                        """
                        #nullable enable
                        namespace Demo.Game;

                        public sealed class Actor
                        {
                                public static int Ping()
                                {
                                        return 1;
                                }

                                public static int Pong()
                                {
                                        return 2;
                                }
                        }
                        """,
                        DraftEditApplier.Utf8NoBom
                );

                (int defCode2, string defOut2, _) = InvokeCli(
                        "def",
                        "Actor.Pong",
                        "--repo",
                        temp.Root,
                        "--socket",
                        socketPath
                );
                Assert.Equal(0, defCode2);
                Assert.Contains("DEF method int Actor.Pong() @ src/game/Actor.cs:11", defOut2, StringComparison.Ordinal);

                string staleRevOut;
                (int staleRevCode, staleRevOut, _) = InvokeCli(
                        "def",
                        "Actor.Pong",
                        "--expect-rev",
                        "999",
                        "--repo",
                        temp.Root,
                        "--socket",
                        socketPath
                );
                Assert.Equal(0, staleRevCode);
                Assert.StartsWith("[stale]\n", staleRevOut, StringComparison.Ordinal);

                string createNewCsDraft = temp.WriteFile(
                        ".local/create-extra.edit",
                        """
                        @file src/game/ExtraType.cs
                        @w
                        #nullable enable
                        namespace Demo.Game;

                        public sealed class ExtraType
                        {
                                public static int Answer() => 42;
                        }
                        @end
                        """
                );
                (int createCode, string createOut, string createErr) = InvokeCli(
                        "apply",
                        createNewCsDraft,
                        "--worktree",
                        "--repo",
                        temp.Root,
                        "--socket",
                        socketPath
                );
                Assert.Equal(0, createCode);
                Assert.Equal(string.Empty, createOut);
                Assert.Equal(string.Empty, createErr);

                (int extraDefCode, string extraDefOut, _) = InvokeCli(
                        "def",
                        "ExtraType.Answer",
                        "--repo",
                        temp.Root,
                        "--socket",
                        socketPath
                );
                Assert.Equal(0, extraDefCode);
                Assert.Contains("DEF method int ExtraType.Answer() @ src/game/ExtraType.cs:6", extraDefOut, StringComparison.Ordinal);

                string draft = temp.WriteFile(
                        ".local/add-broken.edit",
                        """
                        @file src/game/Actor.cs
                        @r 13 | return 2;
                                        return UndefinedValue;
                        @end
                        """
                );
                (int applyCode, string applyOut, string applyErr) = InvokeCli(
                        "apply",
                        draft,
                        "--worktree",
                        "--repo",
                        temp.Root,
                        "--socket",
                        socketPath
                );
                Assert.Equal(0, applyCode);
                Assert.Equal(string.Empty, applyErr);
                Assert.Contains("src/game/Actor.cs:13 [CS0103]", applyOut, StringComparison.Ordinal);

                (int stopCode, string stopOut, _) = InvokeCli(
                        "daemon",
                        "stop",
                        "--repo",
                        temp.Root,
                        "--socket",
                        socketPath
                );
                Assert.Equal(0, stopCode);
                Assert.Contains("stopped", stopOut, StringComparison.Ordinal);
                Assert.False(File.Exists(socketPath));

                (int afterStopCode, string afterStopOut, _) = InvokeCli(
                        "daemon",
                        "status",
                        "--repo",
                        temp.Root,
                        "--socket",
                        socketPath
                );
                Assert.Equal(0, afterStopCode);
                Assert.Equal("stopped", afterStopOut.Trim());
        }

        /// <summary>
        /// 验证查询执行期间磁盘源码发生变化时，Daemon 输出首行自动标注 [stale] 防止脏读。
        /// </summary>
        [Fact]
        public async Task Daemon_MarksOutputStaleWhenDiskChangesDuringQuery()
        {
                using var temp = new TempTestWorkspace();
                string csFull = temp.CreateMinimalRoslynGameProject(
                        "src/game/Watch.cs",
                        """
                        #nullable enable
                        namespace Demo.Game;

                        public sealed class Watch
                        {
                                public static int Tick() => 1;
                        }
                        """
                );
                string socketPath = temp.RegisterSocket("stale.sock");

                RoslynWorkspaceHost host = RoslynWorkspaceHost.CreateFromDisk(temp.Root);
                using var server = new DaemonServer(host, socketPath, TimeSpan.FromSeconds(30));
                server.BeforePostSnapshotHook = () =>
                {
                        File.WriteAllText(
                                csFull,
                                """
                                #nullable enable
                                namespace Demo.Game;

                                public sealed class Watch
                                {
                                        public static int Tick() => 42;
                                        public static int Tock() => 99;
                                }
                                """,
                                DraftEditApplier.Utf8NoBom
                        );
                };

                using var cts = new CancellationTokenSource();
                Task serverTask = server.RunAsync(cts.Token);
                try
                {
                        WaitUntil(() => DaemonClient.GetStatus(socketPath) is not null, timeoutMs: 5000);
                        DaemonResponse? response = DaemonClient.TrySendRequest(
                                socketPath,
                                new DaemonRequest
                                {
                                        Action = "exec",
                                        Args = DefWatchTickArgs,
                                        BuildStamp = DaemonProtocol.GetBuildStamp(),
                                }
                        );

                        Assert.NotNull(response);
                        Assert.True(response.IsStale);
                        Assert.StartsWith("[stale]\n", response.Stdout, StringComparison.Ordinal);
                        Assert.Contains("DEF method int Watch.Tick()", response.Stdout, StringComparison.Ordinal);
                }
                finally
                {
                        DaemonClient.Stop(socketPath);
                        cts.Cancel();
                        await serverTask;
                }
        }

        /// <summary>
        /// 验证 Daemon 在短 --idle-seconds 超时后自动优雅退出并清理 Socket 文件。
        /// </summary>
        [Fact]
        public void Daemon_ExitsAutomaticallyAfterIdleTimeout()
        {
                using var temp = new TempTestWorkspace();
                temp.CreateMinimalRoslynGameProject(
                        "src/game/Idle.cs",
                        """
                        #nullable enable
                        namespace Demo.Game;

                        public static class IdleSample
                        {
                                public static int Value => 1;
                        }
                        """
                );
                string socketPath = temp.RegisterSocket("idle.sock");

                (int startCode, string startOut, _) = InvokeCli(
                        "daemon",
                        "start",
                        "--repo",
                        temp.Root,
                        "--socket",
                        socketPath,
                        "--idle-seconds",
                        "1"
                );
                Assert.Equal(0, startCode);
                Assert.Contains("running pid=", startOut, StringComparison.Ordinal);

                bool stopped = WaitUntil(
                        () => DaemonClient.GetStatus(socketPath) is null && !File.Exists(socketPath),
                        timeoutMs: 8000
                );
                Assert.True(stopped);
        }

        /// <summary>
        /// 验证日常查询命令在 Daemon 未启动时可透明按需后台拉起并复用常驻服务。
        /// </summary>
        [Fact]
        public void Query_AutoStartsDaemonOnDemandAndServesSubsequentQueries()
        {
                using var temp = new TempTestWorkspace();
                temp.CreateMinimalRoslynGameProject(
                        "src/game/AutoStartSample.cs",
                        """
                        #nullable enable
                        namespace Demo.Game;

                        public static class AutoStartSample
                        {
                                public static int Ready() => 7;
                        }
                        """
                );
                string socketPath = temp.RegisterSocket("auto.sock");

                Assert.False(File.Exists(socketPath));
                (int defCode, string defOut, string defErr) = InvokeCli(
                        "def",
                        "AutoStartSample.Ready",
                        "--repo",
                        temp.Root,
                        "--socket",
                        socketPath,
                        "--idle-seconds",
                        "30"
                );
                Assert.Equal(0, defCode);
                Assert.Equal(string.Empty, defErr);
                Assert.Contains("DEF method int AutoStartSample.Ready() @ src/game/AutoStartSample.cs:6", defOut, StringComparison.Ordinal);

                (int statusCode, string statusOut, _) = InvokeCli(
                        "daemon",
                        "status",
                        "--repo",
                        temp.Root,
                        "--socket",
                        socketPath
                );
                Assert.Equal(0, statusCode);
                Assert.Contains("running pid=", statusOut, StringComparison.Ordinal);
        }

        /// <summary>
        /// 验证 Daemon 在 game 源码增量变更时自动同步 tests 的编译引用，并支持通过常驻服务执行 batch 查询。
        /// </summary>
        [Fact]
        public void Daemon_SyncsTestsReferenceIncrementallyAndSupportsBatch()
        {
                using var temp = new TempTestWorkspace();
                string gameCs = temp.CreateMinimalRoslynGameAndTestsProjects(
                        "src/game/Calc.cs",
                        """
                        #nullable enable
                        namespace Demo.Game;

                        public static class Calc
                        {
                                public static int Sum(int a, int b) => a + b;
                        }
                        """,
                        "src/tests/CalcTests.cs",
                        """
                        #nullable enable
                        using Demo.Game;
                        namespace Demo.Tests;

                        public static class CalcTests
                        {
                                public static int Check() => Calc.Sum(1, 2);
                        }
                        """
                );
                string socketPath = temp.RegisterSocket("sync.sock");

                (int startCode, string startOut, _) = InvokeCli(
                        "daemon",
                        "start",
                        "--repo",
                        temp.Root,
                        "--socket",
                        socketPath,
                        "--idle-seconds",
                        "60"
                );
                Assert.Equal(0, startCode);
                Assert.Contains("trees=2", startOut, StringComparison.Ordinal);

                using var batchIn = new StringReader("def Calc.Sum\nrefs Calc.Sum --scope tests\ndiag\n");
                using var batchOut = new StringWriter();
                using var batchErr = new StringWriter();
                int batchCode = StarBreaker.Tools.SbCli.Program.Run(
                        new[] { "batch", "--repo", temp.Root, "--socket", socketPath },
                        batchIn,
                        batchOut,
                        batchErr
                );
                Assert.Equal(0, batchCode);
                Assert.Equal(string.Empty, batchErr.ToString());
                Assert.Contains("REF call [int Calc.Sum(int a, int b)] @ src/tests/CalcTests.cs:7", batchOut.ToString(), StringComparison.Ordinal);

                File.WriteAllText(
                        gameCs,
                        """
                        #nullable enable
                        namespace Demo.Game;

                        public static class Calc
                        {
                                public static int Sum(int a, int b, int c) => a + b + c;
                        }
                        """,
                        DraftEditApplier.Utf8NoBom
                );

                (int diagCode, string diagOut, _) = InvokeCli(
                        "diag",
                        "--scope",
                        "tests",
                        "--repo",
                        temp.Root,
                        "--socket",
                        socketPath
                );
                Assert.Equal(1, diagCode);
                Assert.Contains("src/tests/CalcTests.cs:7 [CS7036]", diagOut, StringComparison.Ordinal);
        }

        /// <summary>
        /// 调用 SbCli 命令行入口并返回退出码、标准输出与标准错误。
        /// </summary>
        /// <param name="args">命令行参数列表。</param>
        public static (int ExitCode, string Stdout, string Stderr) InvokeCli(params string[] args)
        {
                using var stdin = new StringReader(string.Empty);
                using var stdout = new StringWriter();
                using var stderr = new StringWriter();
                int exitCode = StarBreaker.Tools.SbCli.Program.Run(args, stdin, stdout, stderr);
                return (exitCode, stdout.ToString(), stderr.ToString());
        }

        /// <summary>
        /// 在超时范围内轮询等待条件满足。
        /// </summary>
        /// <param name="condition">终止条件。</param>
        /// <param name="timeoutMs">最大等待毫秒数。</param>
        public static bool WaitUntil(Func<bool> condition, int timeoutMs)
        {
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < timeoutMs)
                {
                        if (condition())
                                return true;

                        Thread.Sleep(50);
                }

                return condition();
        }

        /// <summary>
        /// 负责创建并在释放时彻底清理临时目录与测试常驻 Daemon 进程的隔离工作区夹具。
        /// </summary>
        public sealed class TempTestWorkspace : IDisposable
        {
                /// <summary>
                /// 临时工作区根目录绝对路径。
                /// </summary>
                public string Root { get; }

                /// <summary>
                /// 已注册需要在清理时停止的测试 Socket 路径列表。
                /// </summary>
                public List<string> RegisteredSockets { get; } = new();

                /// <summary>
                /// 创建一个新的独立临时工作区目录。
                /// </summary>
                public TempTestWorkspace()
                {
                        string suffix = Guid.NewGuid().ToString("N")[..10];
                        Root = Path.Combine(Path.GetTempPath(), $"sbcli-test-{suffix}");
                        Directory.CreateDirectory(Root);
                }

                /// <summary>
                /// 在临时工作区内注册一个短路径 Unix Domain Socket 以便退出时强制清理。
                /// </summary>
                /// <param name="fileName">Socket 文件名。</param>
                public string RegisterSocket(string fileName)
                {
                        string path = Path.Combine(Root, fileName);
                        RegisteredSockets.Add(path);
                        return path;
                }

                /// <summary>
                /// 以 UTF-8 无 BOM 格式向临时工作区写入文件并返回绝对路径。
                /// </summary>
                /// <param name="relativePath">相对路径。</param>
                /// <param name="content">文件内容。</param>
                public string WriteFile(string relativePath, string content)
                {
                        string fullPath = Path.Combine(Root, relativePath);
                        string? dir = Path.GetDirectoryName(fullPath);
                        if (!string.IsNullOrWhiteSpace(dir))
                                Directory.CreateDirectory(dir);

                        string normalized = content.Replace("\r\n", "\n", StringComparison.Ordinal);
                        File.WriteAllText(fullPath, normalized, DraftEditApplier.Utf8NoBom);
                        return fullPath;
                }

                /// <summary>
                /// 创建包含缓存元数据的最小可编译 C# 游戏工程，避免测试调用外部 MSBuild。
                /// </summary>
                /// <param name="csRelativePath">初始 C# 文件相对路径。</param>
                /// <param name="csContent">初始 C# 源码内容。</param>
                public string CreateMinimalRoslynGameProject(string csRelativePath, string csContent)
                {
                        WriteFile("StarBreaker.sln", string.Empty);
                        string csprojFull = WriteFile("src/game/StarBreaker.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
                        string assetsFull = WriteFile("src/game/obj/project.assets.json", "{}\n");
                        string csFull = WriteFile(csRelativePath, csContent.EndsWith('\n') ? csContent : csContent + "\n");

                        List<string> refPaths = CollectCoreRuntimeReferencePaths();
                        var metadata = new ProjectMetadata
                        {
                                CacheVersion = ProjectMetadataLoader.CurrentCacheVersion,
                                ProjectName = "game",
                                ProjectPath = csprojFull,
                                CsprojLastWriteUtcTicks = File.GetLastWriteTimeUtc(csprojFull).Ticks,
                                AssetsLastWriteUtcTicks = File.GetLastWriteTimeUtc(assetsFull).Ticks,
                                OutputType = "Library",
                                Nullable = "enable",
                                AllowUnsafeBlocks = false,
                                DefineConstants = new List<string>(),
                                NoWarn = new List<string>(),
                                CompileFiles = new List<string> { csFull },
                                ScannedProjectFiles = new List<string> { csFull },
                                ReferencePaths = refPaths,
                        };
                        string cachePath = Path.Combine(Root, ".local", "sbcli", "game.metadata.json");
                        ProjectMetadataLoader.SaveCache(cachePath, metadata);
                        return csFull;
                }

                /// <summary>
                /// 创建同时包含 game 与 tests 缓存元数据的双工程隔离工作区，用于验证跨项目增量引用同步。
                /// </summary>
                /// <param name="gameRelativePath">game 源码相对路径。</param>
                /// <param name="gameContent">game 源码内容。</param>
                /// <param name="testsRelativePath">tests 源码相对路径。</param>
                /// <param name="testsContent">tests 源码内容。</param>
                public string CreateMinimalRoslynGameAndTestsProjects(
                        string gameRelativePath,
                        string gameContent,
                        string testsRelativePath,
                        string testsContent
                )
                {
                        string gameCs = CreateMinimalRoslynGameProject(gameRelativePath, gameContent);
                        string testsCsproj = WriteFile("src/tests/StarBreaker.Tests.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
                        string testsAssets = WriteFile("src/tests/obj/project.assets.json", "{}\n");
                        string testsCs = WriteFile(testsRelativePath, testsContent.EndsWith('\n') ? testsContent : testsContent + "\n");

                        List<string> refPaths = CollectCoreRuntimeReferencePaths();
                        refPaths.Add(Path.Combine(Root, "src", "game", "bin", "Release", "net8.0", "StarBreaker.dll"));
                        var testsMetadata = new ProjectMetadata
                        {
                                CacheVersion = ProjectMetadataLoader.CurrentCacheVersion,
                                ProjectName = "tests",
                                ProjectPath = testsCsproj,
                                CsprojLastWriteUtcTicks = File.GetLastWriteTimeUtc(testsCsproj).Ticks,
                                AssetsLastWriteUtcTicks = File.GetLastWriteTimeUtc(testsAssets).Ticks,
                                OutputType = "Library",
                                Nullable = "enable",
                                AllowUnsafeBlocks = false,
                                DefineConstants = new List<string>(),
                                NoWarn = new List<string>(),
                                CompileFiles = new List<string> { testsCs },
                                ScannedProjectFiles = new List<string> { testsCs },
                                ReferencePaths = refPaths,
                        };
                        string testsCachePath = Path.Combine(Root, ".local", "sbcli", "tests.metadata.json");
                        ProjectMetadataLoader.SaveCache(testsCachePath, testsMetadata);
                        return gameCs;
                }

                /// <summary>
                /// 在临时目录初始化 Git 仓库并提交所有现有文件作为 HEAD 基线。
                /// </summary>
                public void InitGitAndCommitAll()
                {
                        RunGit("init");
                        RunGit("config", "user.email", "test@starbreaker.local");
                        RunGit("config", "user.name", "StarBreaker Test");
                        RunGit("add", ".");
                        RunGit("commit", "-m", "init");
                }

                /// <summary>
                /// 在临时目录执行指定 Git 子命令并校验退出码为 0。
                /// </summary>
                /// <param name="args">Git 参数列表。</param>
                public void RunGit(params string[] args)
                {
                        var startInfo = new ProcessStartInfo
                        {
                                FileName = "git",
                                WorkingDirectory = Root,
                                RedirectStandardOutput = true,
                                RedirectStandardError = true,
                                UseShellExecute = false,
                                CreateNoWindow = true,
                        };
                        foreach (string arg in args)
                        {
                                startInfo.ArgumentList.Add(arg);
                        }

                        using Process process = Process.Start(startInfo)
                                ?? throw new InvalidOperationException("Failed to start git.");
                        process.WaitForExit();
                        if (process.ExitCode != 0)
                        {
                                string err = process.StandardError.ReadToEnd();
                                throw new InvalidOperationException($"git {string.Join(' ', args)} failed: {err}");
                        }
                }

                /// <summary>
                /// 收集当前运行时可用的核心系统程序集路径用于轻量 Roslyn 磁盘元数据缓存。
                /// </summary>
                public static List<string> CollectCoreRuntimeReferencePaths()
                {
                        var paths = new List<string>();
                        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is not string tpa)
                                return paths;

                        foreach (string path in tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                        {
                                if (File.Exists(path) && RoslynWorkspaceHost.IsCoreRuntimeAssembly(Path.GetFileName(path)))
                                        paths.Add(path);
                        }

                        return paths.Distinct(StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal).ToList();
                }

                /// <summary>
                /// 停止全部已注册的测试常驻 Daemon 进程并删除临时目录。
                /// </summary>
                public void Dispose()
                {
                        foreach (string socketPath in RegisteredSockets)
                        {
                                DaemonClient.Stop(socketPath);
                        }

                        try
                        {
                                if (Directory.Exists(Root))
                                        Directory.Delete(Root, recursive: true);
                        }
                        catch (IOException)
                        {
                        }
                }
        }
}
