#nullable enable

using System.Collections.Generic;
using StarBreaker.Tools.StyleCheck;
using Xunit;

namespace StarBreaker.Tests.Tools;

/// <summary>
/// 语法风格检查工具的单元测试。
/// </summary>
public sealed class StyleCheckTests
{
        /// <summary>
        /// 验证单行 if、else if 与 else 省略花括号并换行缩进 8 空格时通过检查。
        /// </summary>
        [Fact]
        public void CheckSourceText_AllowsBracelessSingleLineIfElseChainWithEightSpaceIndent()
        {
                const string source = """
                public sealed class Sample
                {
                        public int Classify(int value)
                        {
                                if (value < 0)
                                        return -1;
                                else if (value == 0)
                                        return 0;
                                else
                                        return 1;
                        }
                }
                """;

                IReadOnlyList<StyleViolation> violations = Program.CheckSourceText(source);

                Assert.Empty(violations);
        }

        /// <summary>
        /// 验证单行 if、else if 与 else 保留多余花括号时会被 SB0003 拦截。
        /// </summary>
        [Fact]
        public void CheckSourceText_RejectsBracesOnSingleLineIfElseBranches()
        {
                const string source = """
                public sealed class Sample
                {
                        public int Classify(int value)
                        {
                                if (value < 0)
                                {
                                        return -1;
                                }
                                else if (value == 0)
                                {
                                        return 0;
                                }
                                else
                                {
                                        return 1;
                                }
                        }
                }
                """;

                IReadOnlyList<StyleViolation> violations = Program.CheckSourceText(source);

                Assert.Equal(3, violations.Count);
                Assert.All(violations, static v => Assert.Equal("SB0003", v.RuleId));
        }

        /// <summary>
        /// 验证同一行内联语句与错误缩进的去花括号 if 会被 SB0005 拦截。
        /// </summary>
        [Fact]
        public void CheckSourceText_RejectsSameLineOrMisindentedBracelessIf()
        {
                const string source = """
                public sealed class Sample
                {
                        public int Classify(int value)
                        {
                                if (value < 0) return -1;
                                if (value == 0)
                                    return 0;
                                return 1;
                        }
                }
                """;

                IReadOnlyList<StyleViolation> violations = Program.CheckSourceText(source);

                Assert.Equal(2, violations.Count);
                Assert.All(violations, static v => Assert.Equal("SB0005", v.RuleId));
        }

        /// <summary>
        /// 验证各类循环保留花括号放行、省略花括号被 SB0002 拦截。
        /// </summary>
        [Fact]
        public void CheckSourceText_RequiresBracesOnAllLoops()
        {
                const string validSource = """
                public sealed class Sample
                {
                        public int Sum(int[] values, (int, int)[] pairs)
                        {
                                int total = 0;
                                for (int i = 0; i < values.Length; ++i)
                                {
                                        total += values[i];
                                }

                                foreach (int value in values)
                                {
                                        total += value;
                                }

                                foreach ((int a, int b) in pairs)
                                {
                                        total += a + b;
                                }

                                while (total < 0)
                                {
                                        total++;
                                }

                                do
                                {
                                        total++;
                                } while (total < 1);

                                return total;
                        }
                }
                """;

                const string invalidSource = """
                public sealed class Sample
                {
                        public int Sum(int[] values, (int, int)[] pairs)
                        {
                                int total = 0;
                                for (int i = 0; i < values.Length; ++i)
                                        total += values[i];

                                foreach (int value in values)
                                        total += value;

                                foreach ((int a, int b) in pairs)
                                        total += a + b;

                                while (total < 0)
                                        total++;

                                do
                                        total++;
                                while (total < 1);

                                return total;
                        }
                }
                """;

                Assert.Empty(Program.CheckSourceText(validSource));

                IReadOnlyList<StyleViolation> violations = Program.CheckSourceText(invalidSource);
                Assert.Equal(5, violations.Count);
                Assert.All(violations, static v => Assert.Equal("SB0002", v.RuleId));
        }

        /// <summary>
        /// 验证多行长条件与多行分支体必须保留花括号，否则触发 SB0004。
        /// </summary>
        [Fact]
        public void CheckSourceText_RequiresBracesOnMultiLineConditionAndMultiLineBody()
        {
                const string validSource = """
                public sealed class Sample
                {
                        public int Run(bool a, bool b)
                        {
                                if (a
                                        && b)
                                {
                                        return 1;
                                }

                                if (a)
                                {
                                        return Run(
                                                false,
                                                b
                                        );
                                }

                                return 0;
                        }
                }
                """;

                const string invalidSource = """
                public sealed class Sample
                {
                        public int Run(bool a, bool b)
                        {
                                if (a
                                        && b)
                                        return 1;

                                if (a)
                                        return Run(
                                                false,
                                                b
                                        );

                                return 0;
                        }
                }
                """;

                Assert.Empty(Program.CheckSourceText(validSource));

                IReadOnlyList<StyleViolation> violations = Program.CheckSourceText(invalidSource);
                Assert.Equal(2, violations.Count);
                Assert.All(violations, static v => Assert.Equal("SB0004", v.RuleId));
        }

        /// <summary>
        /// 验证外层带 else 且内层为无 else 的 if 时豁免保留花括号，避免悬空 else 语义变化。
        /// </summary>
        [Fact]
        public void CheckSourceText_ExemptsDanglingElseNestedIfAndCompoundBodies()
        {
                const string validSource = """
                public sealed class Sample
                {
                        public int Run(bool a, bool b)
                        {
                                if (a)
                                {
                                        if (b)
                                                return 1;
                                }
                                else
                                        return 2;

                                if (a) { if (b) return 1; }
                                else
                                        return 2;

                                return 0;
                        }
                }
                """;

                IReadOnlyList<StyleViolation> violations = Program.CheckSourceText(validSource);

                Assert.DoesNotContain(violations, static v => v.RuleId == "SB0003");
                StyleViolation violation = Assert.Single(violations);
                Assert.Equal("SB0005", violation.RuleId);
                Assert.Equal(13, violation.Line);
        }

        /// <summary>
        /// 验证分支内声明语句或 out 变量保留花括号，而条件中的 out 变量允许省略花括号。
        /// </summary>
        [Fact]
        public void CheckSourceText_KeepsBracesForEmbeddedDeclarationsButNotConditionOutVars()
        {
                const string validSource = """
                public sealed class Sample
                {
                        public bool TryGet(out int value)
                        {
                                value = 1;
                                return true;
                        }

                        public int Run(bool a, bool b)
                        {
                                if (a)
                                {
                                        TryGet(out int first);
                                }

                                if (b)
                                {
                                        int second = 2;
                                }

                                if (TryGet(out int third))
                                        return third;

                                return 0;
                        }
                }
                """;

                const string invalidConditionSource = """
                public sealed class Sample
                {
                        public bool TryGet(out int value)
                        {
                                value = 1;
                                return true;
                        }

                        public int Run()
                        {
                                if (TryGet(out int value))
                                {
                                        return value;
                                }

                                return 0;
                        }
                }
                """;

                Assert.Empty(Program.CheckSourceText(validSource));

                StyleViolation violation = Assert.Single(Program.CheckSourceText(invalidConditionSource));
                Assert.Equal("SB0003", violation.RuleId);
        }

        /// <summary>
        /// 验证空分号语句会触发 SB0004 拦截。
        /// </summary>
        [Fact]
        public void CheckSourceText_RejectsBareEmptyStatementInBranch()
        {
                const string source = """
                public sealed class Sample
                {
                        public void Run(bool flag)
                        {
                                if (flag)
                                        ;
                        }
                }
                """;

                StyleViolation violation = Assert.Single(Program.CheckSourceText(source));
                Assert.Equal("SB0004", violation.RuleId);
        }
}
