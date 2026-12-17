#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using StarBreaker.Tools.SbCli;
using StarBreaker.Tools.SbLint;
using Xunit;

namespace StarBreaker.Tests.Tools;

/// <summary>
/// SbLint 共享规则库（SB0006~SB0009）与 SbCli 增量 Lint 反馈的无头单元测试。
/// </summary>
public sealed class SbLintTests
{
        /// <summary>
        /// 验证 SB0006 禁止非测试源码中的常规与 XML 注释，仅放行带 Issue 或触发条件的 TODO，不误伤字符串与指令，并放行测试目录。
        /// </summary>
        [Fact]
        public void SB0006_RejectsRegularCommentsOutsideTestsAndAllowsLinkedTodoAndStrings()
        {
                const string allowedSource = """
                #nullable enable
                #if DEBUG
                public sealed class Sample
                {
                        // TODO(#15): 接入相机缩放后改为世界坐标裁剪
                        // TODO(当状态机拆分完成后): 移除兼容字段
                        public string Url = "https://example.com//not-a-comment /* also-string */";
                        public string Raw = @"/// not a doc comment";
                }
                #endif
                """;

                const string forbiddenSource = """
                public sealed class Sample
                {
                        // 普通单行注释
                        /* 块注释 */
                        /// <summary>XML 注释</summary>
                        // TODO: 缺少 Issue 或触发条件
                        // TODO(): 空条件
                        public int Value;
                }
                """;

                Assert.Empty(RepoConventionRules.CheckSourceText(allowedSource, "src/game/Sample.cs"));

                IReadOnlyList<LintDiagnostic> gameViolations = RepoConventionRules.CheckSourceText(forbiddenSource, "src/game/Sample.cs");
                Assert.Equal(5, gameViolations.Count);
                Assert.All(gameViolations, static d =>
                {
                        Assert.Equal("SB0006", d.RuleId);
                        Assert.Equal(LintSeverity.Error, d.Severity);
                });

                Assert.Empty(RepoConventionRules.CheckSourceText(forbiddenSource, "src/tests/Unit/SampleTests.cs"));
        }

        /// <summary>
        /// 验证 SB0007 约束非测试源码默认 public，同时豁免语言/框架要求与 SuppressMessage，并放行测试目录。
        /// </summary>
        [Fact]
        public void SB0007_EnforcesPublicOutsideTestsWithLanguageExemptionsAndSuppressMessage()
        {
                const string validSource = """
                using System;
                using System.Diagnostics.CodeAnalysis;

                public interface IRunner
                {
                        void Execute();
                }

                public abstract partial class BaseSample : IRunner, IDisposable
                {
                        static BaseSample()
                        {
                        }

                        protected BaseSample(int seed) => Seed = seed;

                        public int Seed { get; set; }

                        [SuppressMessage("StarBreaker", "SB0007", Justification = "Manual tightening")]
                        private int _tightened;

                        [SuppressMessage("StarBreaker", "SB0007")]
                        public int Count { get; private set; }

                        static partial void Hook();

                        public void Execute()
                        {
                                int LocalHelper(int v) => v + _tightened + Count;
                                _ = LocalHelper(Seed);
                                Hook();
                        }

                        void IDisposable.Dispose()
                        {
                        }

                        protected override string ToString() => Seed.ToString();
                }
                """;

                const string invalidSource = """
                class InternalType
                {
                        int _implicitPrivateField;
                        private int _explicitPrivateField;
                        internal void InternalMethod() { }
                        public int Value { get; private set; }
                }
                """;

                Assert.Empty(RepoConventionRules.CheckSourceText(validSource, "src/game/BaseSample.cs"));

                IReadOnlyList<LintDiagnostic> violations = RepoConventionRules.CheckSourceText(invalidSource, "src/tools/InternalType.cs");
                Assert.Equal(5, violations.Count);
                Assert.All(violations, static d =>
                {
                        Assert.Equal("SB0007", d.RuleId);
                        Assert.Equal(LintSeverity.Error, d.Severity);
                });

                Assert.Empty(RepoConventionRules.CheckSourceText(invalidSource, "src/tests/Unit/InternalTypeTests.cs"));
        }

        /// <summary>
        /// 验证 SB0008 在全仓（含测试目录）强制检查关键字后单空格，不误伤 switch 表达式与 using 声明。
        /// </summary>
        [Fact]
        public void SB0008_EnforcesSingleSpaceAfterControlKeywordsAcrossAllDirectories()
        {
                const string validSource = """
                using System;
                using System.IO;

                public sealed class Sample
                {
                        public int Run(int[] values, object gate)
                        {
                                using var stream = new MemoryStream();
                                int total = values.Length switch
                                {
                                        0 => 0,
                                        _ => 1,
                                };
                                if (total > 0)
                                        return total;

                                lock (gate)
                                {
                                        try
                                        {
                                                using (var inner = new MemoryStream())
                                                {
                                                        for (int i = 0; i < values.Length; ++i)
                                                        {
                                                                total += values[i];
                                                        }

                                                        foreach (int v in values)
                                                        {
                                                                total += v;
                                                        }

                                                        while (total < 0)
                                                        {
                                                                total++;
                                                        }

                                                        do
                                                        {
                                                                total++;
                                                        } while (total < 1);

                                                        switch (total)
                                                        {
                                                                default:
                                                                        break;
                                                        }
                                                }
                                        }
                                        catch (Exception)
                                        {
                                                return -1;
                                        }
                                }

                                return total;
                        }
                }
                """;

                const string invalidSource = """
                using System;
                using System.IO;

                public sealed class Sample
                {
                        public void Run(int[] values, object gate)
                        {
                                if(values.Length == 0)
                                        return;

                                for(int i = 0; i < 1; ++i)
                                {
                                }

                                foreach(int v in values)
                                {
                                        _ = v;
                                }

                                while(false)
                                {
                                }

                                do
                                {
                                } while(false);

                                switch(values.Length)
                                {
                                        default:
                                                break;
                                }

                                try
                                {
                                        using(var s = new MemoryStream())
                                        {
                                                lock(gate)
                                                {
                                                }
                                        }
                                }
                                catch(Exception)
                                {
                                }

                                if  (values.Length > 10)
                                        return;
                        }
                }
                """;

                Assert.Empty(StyleRules.CheckSourceText(validSource, "src/game/Sample.cs"));
                Assert.Empty(StyleRules.CheckSourceText(validSource, "src/tests/Unit/SampleTests.cs"));

                IReadOnlyList<LintDiagnostic> testViolations = StyleRules.CheckSourceText(invalidSource, "src/tests/Unit/SampleTests.cs");
                Assert.Equal(10, testViolations.Count);
                Assert.All(testViolations, static d =>
                {
                        Assert.Equal("SB0008", d.RuleId);
                        Assert.Equal(LintSeverity.Error, d.Severity);
                });
        }

        /// <summary>
        /// 验证 SB0009 对 game（400）与 tools（500）执行 Warning 分层提醒、超过 700 行触发 Error，并放行测试目录。
        /// </summary>
        [Fact]
        public void SB0009_AppliesTieredLineLimitsForGameToolsAndExemptsTests()
        {
                string lines400 = GenerateDummyClassWithLines(400);
                string lines401 = GenerateDummyClassWithLines(401);
                string lines500 = GenerateDummyClassWithLines(500);
                string lines501 = GenerateDummyClassWithLines(501);
                string lines701 = GenerateDummyClassWithLines(701);

                Assert.Empty(RepoConventionRules.CheckSourceText(lines400, "src/game/Small.cs"));

                LintDiagnostic gameWarn = Assert.Single(RepoConventionRules.CheckSourceText(lines401, "src/game/Medium.cs"));
                Assert.Equal("SB0009", gameWarn.RuleId);
                Assert.Equal(LintSeverity.Warning, gameWarn.Severity);

                Assert.Empty(RepoConventionRules.CheckSourceText(lines500, "src/tools/Tool.cs"));

                LintDiagnostic toolsWarn = Assert.Single(RepoConventionRules.CheckSourceText(lines501, "src/tools/BigTool.cs"));
                Assert.Equal("SB0009", toolsWarn.RuleId);
                Assert.Equal(LintSeverity.Warning, toolsWarn.Severity);

                LintDiagnostic gameErr = Assert.Single(RepoConventionRules.CheckSourceText(lines701, "src/game/Huge.cs"));
                Assert.Equal("SB0009", gameErr.RuleId);
                Assert.Equal(LintSeverity.Error, gameErr.Severity);

                LintDiagnostic toolsErr = Assert.Single(RepoConventionRules.CheckSourceText(lines701, ".github/tools/HugeTool.cs"));
                Assert.Equal("SB0009", toolsErr.RuleId);
                Assert.Equal(LintSeverity.Error, toolsErr.Severity);

                Assert.Empty(RepoConventionRules.CheckSourceText(lines701, "src/tests/Unit/HugeTests.cs"));
        }

        /// <summary>
        /// 验证 SB0010 仅对测试目录生效，拒绝全英文 XML summary 注释，放行中文注释与 SuppressMessage 豁免。
        /// </summary>
        [Fact]
        public void SB0010_RequiresChineseXmlSummaryInTestsAndSupportsSuppressMessage()
        {
                const string source = """
                using System.Diagnostics.CodeAnalysis;

                namespace Demo.Tests;

                /// <summary>中文类说明。</summary>
                public sealed class SampleTests
                {
                        /// <summary>English summary should fail.</summary>
                        public void BadSummary() { }

                        /// <summary>验证中文注释通过检查。</summary>
                        public void GoodSummary() { }

                        /// <summary>Suppressed English summary.</summary>
                        [SuppressMessage("StarBreaker", "SB0010")]
                        public void SuppressedSummary() { }
                }
                """;

                IReadOnlyList<LintDiagnostic> testDiags = LintRunner.CheckStyleAndConventions(
                        source,
                        "src/tests/Unit/SampleTests.cs"
                );
                LintDiagnostic single = Assert.Single(testDiags, d => d.RuleId == "SB0010");
                Assert.Equal(LintSeverity.Error, single.Severity);
                Assert.Equal(8, single.Line);

                IReadOnlyList<LintDiagnostic> gameDiags = LintRunner.CheckStyleAndConventions(
                        source,
                        "src/game/Sample.cs"
                );
                Assert.DoesNotContain(gameDiags, d => d.RuleId == "SB0010");
        }

        /// <summary>
        /// 验证 SB0011 对只读属性配对单参 void SetXxx 方法输出 Warning，且放行可写属性、多参方法与 SuppressMessage 豁免。
        /// </summary>
        [Fact]
        public void SB0011_WarnsOnSingleParamSetterDuplicatingReadOnlyProperty()
        {
                const string source = """
                using System.Diagnostics.CodeAnalysis;

                namespace Demo;

                public sealed class PhysicsSample
                {
                        public float _speed;
                        public float _writable;
                        public float _multi;
                        public float _suppressed;

                        public float Speed => _speed;
                        public void SetSpeed(float value) => _speed = value;

                        public float Writable
                        {
                                get => _writable;
                                set => _writable = value;
                        }
                        public void SetWritable(float value) => _writable = value;

                        public float Multi => _multi;
                        public void SetMulti(float value, bool clamp) => _multi = clamp ? value : 0f;

                        public float Suppressed => _suppressed;
                        [SuppressMessage("StarBreaker", "SB0011")]
                        public void SetSuppressed(float value) => _suppressed = value;
                }
                """;

                IReadOnlyList<LintDiagnostic> gameDiags = LintRunner.CheckStyleAndConventions(
                        source,
                        "src/game/Players/PhysicsSample.cs"
                );
                LintDiagnostic warning = Assert.Single(gameDiags, d => d.RuleId == "SB0011");
                Assert.Equal(LintSeverity.Warning, warning.Severity);
                Assert.Equal(13, warning.Line);

                IReadOnlyList<LintDiagnostic> testDiags = LintRunner.CheckStyleAndConventions(
                        source,
                        "src/tests/Unit/PhysicsSampleTests.cs"
                );
                Assert.DoesNotContain(testDiags, d => d.RuleId == "SB0011");
        }

        /// <summary>
        /// 验证 sb apply 与 sb diag 落盘后默认执行 SbLint 增量反馈，0 诊断保持静默，Warning 不触发 strict-exit，且支持 --no-lint。
        /// </summary>
        [Fact]
        public void SbCli_ApplyAndDiag_IntegrateSbLintIncrementallyWithWarningAndNoLintSupport()
        {
                string root = Path.Combine(Path.GetTempPath(), $"starbreaker-sblint-{Guid.NewGuid():N}");
                Directory.CreateDirectory(root);
                try
                {
                        CreateMinimalGameWorkspace(
                                root,
                                "src/game/Sample.cs",
                                """
                                #nullable enable
                                namespace Demo.Game;

                                public static class Sample
                                {
                                        public static int Add(int a, int b) => a + b;
                                }
                                """
                        );

                        string lintErrorDraft = WriteTempFile(
                                root,
                                ".local/lint-err.edit",
                                """
                                @file src/game/Sample.cs
                                @a 6 | Add(int a, int b)
                                        // forbidden comment
                                        private static int Hidden(int x)
                                        {
                                                if(x > 0)
                                                        return x;

                                                return 0;
                                        }
                                @end
                                """
                        );

                        (int applyCode, string applyOut, string applyErr) = InvokeSbCli(
                                "apply",
                                lintErrorDraft,
                                "--worktree",
                                "--keep-drafts",
                                "--strict-exit",
                                "--no-daemon",
                                "--repo",
                                root
                        );
                        Assert.Equal(1, applyCode);
                        Assert.Equal(string.Empty, applyErr);
                        Assert.Contains("src/game/Sample.cs:7 [SB0006]", applyOut, StringComparison.Ordinal);
                        Assert.Contains("src/game/Sample.cs:8 [SB0007]", applyOut, StringComparison.Ordinal);
                        Assert.Contains("src/game/Sample.cs:10 [SB0008]", applyOut, StringComparison.Ordinal);

                        (int noLintCode, string noLintOut, string noLintErr) = InvokeSbCli(
                                "diag",
                                "src/game/Sample.cs",
                                "--no-lint",
                                "--no-daemon",
                                "--repo",
                                root
                        );
                        Assert.Equal(0, noLintCode);
                        Assert.Equal(string.Empty, noLintOut);
                        Assert.Equal(string.Empty, noLintErr);

                        string warningOnlySource = GenerateDummyClassWithLines(410);
                        string warnDraft = WriteTempFile(
                                root,
                                ".local/warn.edit",
                                "@file src/game/Sample.cs\n@w\n" + warningOnlySource + "@end\n"
                        );

                        (int warnCode, string warnOut, string warnErr) = InvokeSbCli(
                                "apply",
                                warnDraft,
                                "--worktree",
                                "--strict-exit",
                                "--no-daemon",
                                "--repo",
                                root
                        );
                        Assert.Equal(0, warnCode);
                        Assert.Equal(string.Empty, warnErr);
                        Assert.Contains("src/game/Sample.cs:1 [SB0009] warning:", warnOut, StringComparison.Ordinal);

                        string toolFileDraft = WriteTempFile(
                                root,
                                ".local/tool.edit",
                                """
                                @file src/tools/Helper.cs
                                @w
                                public static class Helper
                                {
                                        // bad comment in tool
                                        public static int Ping() => 1;
                                }
                                @end
                                """
                        );

                        (int toolCode, string toolOut, string toolErr) = InvokeSbCli(
                                "apply",
                                toolFileDraft,
                                "--worktree",
                                "--strict-exit",
                                "--no-daemon",
                                "--repo",
                                root
                        );
                        Assert.Equal(1, toolCode);
                        Assert.Equal(string.Empty, toolErr);
                        Assert.Contains("src/tools/Helper.cs:3 [SB0006]", toolOut, StringComparison.Ordinal);
                }
                finally
                {
                        if (Directory.Exists(root))
                                Directory.Delete(root, recursive: true);
                }
        }

        /// <summary>
        /// 验证 StyleCheck CLI 入口在仅存在 SB0009 Warning 时返回退出码 0，存在 Error 时返回退出码 1。
        /// </summary>
        [Fact]
        public void StyleCheckCli_ReturnsZeroForWarningsOnlyAndOneForErrors()
        {
                string root = Path.Combine(Path.GetTempPath(), $"starbreaker-stylecli-{Guid.NewGuid():N}");
                Directory.CreateDirectory(root);
                try
                {
                        string warnFile = WriteTempFile(root, "src/game/WarnOnly.cs", GenerateDummyClassWithLines(410));
                        int warnExit = StarBreaker.Tools.StyleCheck.Program.Main(new[] { warnFile });
                        Assert.Equal(0, warnExit);

                        string errFile = WriteTempFile(root, "src/game/ErrFile.cs", GenerateDummyClassWithLines(705));
                        int errExit = StarBreaker.Tools.StyleCheck.Program.Main(new[] { errFile });
                        Assert.Equal(1, errExit);
                }
                finally
                {
                        if (Directory.Exists(root))
                                Directory.Delete(root, recursive: true);
                }
        }

        /// <summary>
        /// 构造指定总行数的合法公开 C# 源码用于测试 SB0009 行数阈值。
        /// </summary>
        /// <param name="lineCount">目标总行数。</param>
        public static string GenerateDummyClassWithLines(int lineCount)
        {
                var builder = new StringBuilder();
                builder.Append("public sealed class GeneratedSample\n{\n");
                for (int i = 3; i < lineCount; ++i)
                {
                        builder.Append(CultureInfo.InvariantCulture, $"        public int F{i};\n");
                }

                builder.Append("}\n");
                return builder.ToString();
        }

        /// <summary>
        /// 创建最小可编译游戏工作区用于验证 SbCli 增量 Lint 反馈。
        /// </summary>
        /// <param name="root">临时仓库根目录。</param>
        /// <param name="relativeCsPath">游戏源码相对路径。</param>
        /// <param name="source">初始源码内容。</param>
        private static void CreateMinimalGameWorkspace(string root, string relativeCsPath, string source)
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
                WriteTempFile(root, relativeCsPath, source);
        }

        /// <summary>
        /// 在临时工作区内写入无 BOM UTF-8 文件。
        /// </summary>
        /// <param name="root">临时仓库根目录。</param>
        /// <param name="relativePath">相对路径。</param>
        /// <param name="content">文件内容。</param>
        public static string WriteTempFile(string root, string relativePath, string content)
        {
                string fullPath = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
                string? dir = Path.GetDirectoryName(fullPath);
                if (!string.IsNullOrWhiteSpace(dir))
                        Directory.CreateDirectory(dir);

                File.WriteAllText(fullPath, content.Replace("\r\n", "\n", StringComparison.Ordinal), DraftEditApplier.Utf8NoBom);
                return fullPath;
        }

        /// <summary>
        /// 调用 SbCli 主入口并返回退出码、标准输出与标准错误。
        /// </summary>
        /// <param name="args">命令行参数列表。</param>
        public static (int ExitCode, string Stdout, string Stderr) InvokeSbCli(params string[] args)
        {
                using var stdin = new StringReader(string.Empty);
                using var stdout = new StringWriter();
                using var stderr = new StringWriter();
                int exitCode = StarBreaker.Tools.SbCli.Program.Run(args, stdin, stdout, stderr);
                return (exitCode, stdout.ToString(), stderr.ToString());
        }
}
