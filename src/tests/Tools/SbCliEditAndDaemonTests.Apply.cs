#nullable enable

using System;
using System.IO;
using System.Text;
using Xunit;

namespace StarBreaker.Tests.Tools;

public sealed partial class SbCliEditAndDaemonTests
{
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
        /// 应用目录内的草稿并确认命令静默成功。
        /// </summary>
        public static string ApplyDraftDirectory(TempTestWorkspace temp)
        {
                string draftDir = Path.Combine(temp.Root, ".local", "agent-edits");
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
                return draftDir;
        }

        /// <summary>
        /// 多处修改按原始行号定位并保留缩进和换行。
        /// </summary>
        [Fact]
        public void Apply_UsesOriginalLineNumbersAndPreservesIndentation()
        {
                using var temp = new TempTestWorkspace();
                string targetRel = "src/game/Lines.txt";
                string targetFull = temp.WriteFile(
                        targetRel,
                        "line1\n        line2\n        line3\n        line4\n        line5\n        line6\n"
                );
                temp.WriteFile(
                        ".local/agent-edits/01-lines.edit",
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
                ApplyDraftDirectory(temp);
                string expected = string.Join('\n', ExpectedAppliedLines) + "\n";
                string actual = File.ReadAllText(targetFull, Encoding.UTF8);
                Assert.Equal(expected, actual);
                Assert.DoesNotContain("\r", actual, StringComparison.Ordinal);
        }

        /// <summary>
        /// 整文件写入自动创建子目录。
        /// </summary>
        [Fact]
        public void Apply_WriteCreatesNestedFile()
        {
                using var temp = new TempTestWorkspace();
                string createdRel = "src/game/Sub/Created.txt";
                string createdFull = Path.Combine(temp.Root, createdRel);
                temp.WriteFile(
                        ".local/agent-edits/02-create.edit",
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
                ApplyDraftDirectory(temp);
                Assert.True(File.Exists(createdFull));
                Assert.Contains("        public int Value;\n", File.ReadAllText(createdFull, Encoding.UTF8), StringComparison.Ordinal);
        }

        /// <summary>
        /// 成功后只清理已处理的草稿。
        /// </summary>
        [Fact]
        public void Apply_CleansOnlyProcessedDrafts()
        {
                using var temp = new TempTestWorkspace();
                temp.WriteFile(".local/agent-edits/.hidden-ignore", "not a draft");
                string draft1 = temp.WriteFile(".local/agent-edits/01.edit", "@file src/game/A.txt\n@w\na\n@end\n");
                string draft2 = temp.WriteFile(".local/agent-edits/02.edit", "@file src/game/B.txt\n@w\nb\n@end\n");
                string draftDir = ApplyDraftDirectory(temp);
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
        /// 非法草稿必须拒绝且不改动目标。
        /// </summary>
        [Theory]
        [InlineData("@file src/game/Target.txt\n@d 3-9\n", "out of bounds")]
        [InlineData("@file src/game/Target.txt\n@r 1-3\nx\n@end\n@d 3-4\n", "overlapping")]
        [InlineData("@file src/game/Target.txt\n@file src/game/Other.txt\n@d 1\n", "multiple @file")]
        [InlineData("@file ../outside.txt\n@w\nhack\n@end\n", "escapes repository root")]
        [InlineData("@file .git/config\n@w\nbad\n@end\n", ".git")]
        [InlineData("@file src/game/Target.txt\n@w\nnew\n@end\n@a 1\nx\n@end\n", "@w cannot be mixed")]
        public void Apply_RejectsInvalidDraft(string content, string expected)
        {
                using var temp = new TempTestWorkspace();
                string original = "a\nb\nc\nd\n";
                string targetFull = temp.WriteFile("src/game/Target.txt", original);
                string draft = temp.WriteFile(".local/invalid.edit", content);
                (int code, _, string error) = InvokeCli("apply", draft, "--worktree", "--no-diag", "--repo", temp.Root);
                Assert.Equal(2, code);
                Assert.Contains(expected, error, StringComparison.Ordinal);
                Assert.Equal(original, File.ReadAllText(targetFull, Encoding.UTF8));
        }

        /// <summary>
        /// 多份草稿指向同一目标时拒绝整批写入。
        /// </summary>
        [Fact]
        public void Apply_RejectsDuplicateTargets()
        {
                using var temp = new TempTestWorkspace();
                string original = "a\nb\nc\nd\n";
                string targetFull = temp.WriteFile("src/game/Target.txt", original);
                string dupA = temp.WriteFile(".local/dupA.edit", "@file src/game/Target.txt\n@d 1\n");
                string dupB = temp.WriteFile(".local/dupB.edit", "@file src/game/Target.txt\n@d 2\n");
                (int dupCode, _, string dupErr) = InvokeCli("apply", dupA, dupB, "--worktree", "--no-diag", "--repo", temp.Root);
                Assert.Equal(2, dupCode);
                Assert.Contains("duplicate target", dupErr, StringComparison.Ordinal);
                Assert.Equal(original, File.ReadAllText(targetFull, Encoding.UTF8));
        }

        /// <summary>
        /// 创建可编译的示例文件。
        /// </summary>
        public static string CreateSample(TempTestWorkspace temp)
        {
                return temp.CreateMinimalRoslynGameProject(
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
        }

        /// <summary>
        /// 有效修改写入后不输出诊断。
        /// </summary>
        [Fact]
        public void Apply_ValidChangeIsSilent()
        {
                using var temp = new TempTestWorkspace();
                string csFull = CreateSample(temp);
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
        }

        /// <summary>
        /// 生成引用未定义标识符的草稿。
        /// </summary>
        public static string WriteBrokenDraft(TempTestWorkspace temp)
        {
                return temp.WriteFile(
                        ".local/broken.edit",
                        """
                        @file src/game/Sample.cs
                        @r 8 | return a + b;
                                        return MissingIdentifier;
                        @end
                        """
                );
        }

        /// <summary>
        /// 严格模式只改变诊断退出码且保留已写入的文件。
        /// </summary>
        [Theory]
        [InlineData(false, 0)]
        [InlineData(true, 1)]
        public void Apply_DiagnosticExitCodeDependsOnStrictMode(bool strict, int expected)
        {
                using var temp = new TempTestWorkspace();
                string csFull = CreateSample(temp);
                string[] flags = strict ? ["--strict-exit"] : [];
                (int code, string output, string error) = InvokeCli(
                        ["apply", WriteBrokenDraft(temp), "--worktree", "--no-daemon", "--repo", temp.Root, .. flags]);
                Assert.Equal(expected, code);
                Assert.Equal(string.Empty, error);
                Assert.Contains("src/game/Sample.cs:8 [CS0103]", output, StringComparison.Ordinal);
                Assert.Contains("MissingIdentifier", File.ReadAllText(csFull, Encoding.UTF8), StringComparison.Ordinal);
        }
}
