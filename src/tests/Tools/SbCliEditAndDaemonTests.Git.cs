#nullable enable

using System;
using System.IO;
using System.Text;
using StarBreaker.Tools.SbCli;
using Xunit;

namespace StarBreaker.Tests.Tools;

public sealed partial class SbCliEditAndDaemonTests
{
        /// <summary>
        /// 创建一次未提交文件的应用失败。
        /// </summary>
        internal static void RecordDirtyFailure(TempTestWorkspace temp)
        {
                string draft = PrepareDirtyDraft(temp);
                Assert.Equal(2, InvokeCli("apply", draft, "--no-diag", "--repo", temp.Root).ExitCode);
        }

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
        /// 准备已提交的文件基线。
        /// </summary>
        public static string InitTrackedFile(TempTestWorkspace temp)
        {
                string trackedFull = temp.WriteFile("src/game/Tracked.txt", "v1\nv2\n");
                temp.InitGitAndCommitAll();
                return trackedFull;
        }

        /// <summary>
        /// 保留指定的成功草稿。
        /// </summary>
        [Fact]
        public void Apply_KeepDraftsRetainsSuccessfulDraft()
        {
                using var temp = new TempTestWorkspace();
                string trackedFull = InitTrackedFile(temp);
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
        }

        /// <summary>
        /// 在未提交的第三行后追加内容。
        /// </summary>
        public static string PrepareDirtyDraft(TempTestWorkspace temp)
        {
                InitTrackedFile(temp);
                temp.WriteFile("src/game/Tracked.txt", "v1\nv2\nv3\n");
                return temp.WriteFile(
                        ".local/dirty.edit",
                        """
                        @file src/game/Tracked.txt
                        @a 3 | v3
                        v4
                        @end
                        """
                );
        }

        /// <summary>
        /// 拒绝覆盖未提交的修改。
        /// </summary>
        [Fact]
        public void Apply_RejectsDirtyFile()
        {
                using var temp = new TempTestWorkspace();
                string dirtyDraft = PrepareDirtyDraft(temp);
                (int dirtyCode, _, string dirtyErr) = InvokeCli(
                        "apply",
                        dirtyDraft,
                        "--no-diag",
                        "--repo",
                        temp.Root
                );
                Assert.Equal(2, dirtyCode);
                Assert.Contains("ERR dirty src/game/Tracked.txt: commit first or pass --worktree", dirtyErr, StringComparison.Ordinal);
                Assert.Equal("v1\nv2\nv3\n", File.ReadAllText(Path.Combine(temp.Root, "src/game/Tracked.txt"), Encoding.UTF8));
        }

        /// <summary>
        /// 拒绝用基线编辑未跟踪文件。
        /// </summary>
        [Fact]
        public void Apply_RejectsUntrackedFile()
        {
                using var temp = new TempTestWorkspace();
                InitTrackedFile(temp);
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
        }

        /// <summary>
        /// 工作区模式使用未提交的行号。
        /// </summary>
        [Fact]
        public void Apply_WorktreeUsesLocalContents()
        {
                using var temp = new TempTestWorkspace();
                string dirtyDraft = PrepareDirtyDraft(temp);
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
                Assert.Equal("v1\nv2\nv3\nv4\n", File.ReadAllText(Path.Combine(temp.Root, "src/game/Tracked.txt"), Encoding.UTF8));
                Assert.False(File.Exists(dirtyDraft));
        }

        /// <summary>
        /// 仅提交批次中的新增和修改文件并保持其他暂存内容。
        /// </summary>
        [Fact]
        public void Apply_CommitsOnlyBatchPaths()
        {
                using var temp = new TempTestWorkspace();
                InitTrackedFile(temp);
                temp.RunGit("switch", "-c", "feat/107-test");
                temp.WriteFile("unrelated.txt", "user content");
                temp.RunGit("add", "unrelated.txt");
                string batch = temp.WriteFile(".local/batch.edit", "@file src/game/Tracked.txt\n@a 2 | v2\nv5\n@end\n");
                string added = temp.WriteFile(".local/new.edit", "@file src/game/Added.txt\n@w\nnew\n@end\n");
                (int code, _, string error) = InvokeCli("apply", batch, added, "--repo", temp.Root);
                Assert.Equal(string.Empty, error);
                Assert.Equal(0, code);
                temp.RunGit("diff", "--exit-code", "HEAD", "--", "src/game");
                temp.RunGit("cat-file", "-e", "HEAD:src/game/Added.txt");
                temp.RunGit("ls-files", "--error-unmatch", "unrelated.txt");
                Assert.Equal("unrelated.txt", BatchGit.Run(temp.Root, "diff", "--cached", "--name-only"));
                Assert.Equal("src/game/Added.txt\nsrc/game/Tracked.txt", BatchGit.Run(temp.Root, "diff", "--name-only", "HEAD^", "HEAD").ReplaceLineEndings("\n"));
        }

        /// <summary>
        /// 根据路径找到被拒绝的修改。
        /// </summary>
        [Fact]
        public void Memory_FindsRejectedTarget()
        {
                using var temp = new TempTestWorkspace();
                RecordDirtyFailure(temp);
                (int queryCode, string failures, _) = InvokeCli("memory", "query", "--file", "Tracked.txt", "--repo", temp.Root);
                Assert.Equal(0, queryCode);
                Assert.Contains("ERR dirty src/game/Tracked.txt", failures, StringComparison.Ordinal);
        }

        /// <summary>
        /// 追加修复后仍可查询原始错误。
        /// </summary>
        [Fact]
        public void Memory_ResolveKeepsFailure()
        {
                using var temp = new TempTestWorkspace();
                RecordDirtyFailure(temp);
                Assert.Equal(0, InvokeCli("memory", "resolve", "1", "committed baseline", "--repo", temp.Root).ExitCode);
                string history = InvokeCli("memory", "query", "--repo", temp.Root).Stdout;
                Assert.Contains("fix #1", history, StringComparison.Ordinal);
                Assert.Contains("ERR dirty", history, StringComparison.Ordinal);
        }

        /// <summary>
        /// 拒绝关联不存在的错误编号。
        /// </summary>
        [Fact]
        public void Memory_RejectsUnknownFailure()
        {
                using var temp = new TempTestWorkspace();
                Assert.Equal(2, InvokeCli("memory", "resolve", "999", "invalid", "--repo", temp.Root).ExitCode);
        }

        /// <summary>
        /// 通过修复编号获取已提交的差异。
        /// </summary>
        [Fact]
        public void Memory_ShowReturnsCommittedPatch()
        {
                using var temp = new TempTestWorkspace();
                RecordDirtyFailure(temp);
                temp.WriteFile("src/game/Tracked.txt", "v5\n");
                temp.RunGit("commit", "-am", "fix");
                Assert.Equal(0, InvokeCli("memory", "resolve", "1", "updated baseline", "--repo", temp.Root).ExitCode);
                string repair = InvokeCli("memory", "query", "updated baseline", "--repo", temp.Root).Stdout;
                string repairId = repair.Split(' ')[0].TrimStart('#');
                Assert.Contains("+v5", InvokeCli("memory", "show", repairId, "--repo", temp.Root).Stdout, StringComparison.Ordinal);
        }

        /// <summary>
        /// 默认退出码为零时仍保存编译错误。
        /// </summary>
        [Fact]
        public void Memory_RecordsNonStrictDiagnostic()
        {
                using var temp = new TempTestWorkspace();
                CreateSample(temp);
                Assert.Equal(0, InvokeCli("apply", WriteBrokenDraft(temp), "--worktree", "--no-daemon", "--repo", temp.Root).ExitCode);
                Assert.Contains("CS0103", InvokeCli("memory", "query", "CS0103", "--repo", temp.Root).Stdout, StringComparison.Ordinal);
        }
}
