#nullable enable

using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using StarBreaker.Tools;
using Xunit;

namespace StarBreaker.Tests.Tools;

/// <summary>
/// 圈复杂度检查工具的单元测试。
/// </summary>
public sealed class ComplexityCheckTests
{
        /// <summary>
        /// 验证变更文件数量能够映射为预期的圈复杂度上限阈值。
        /// </summary>
        /// <param name="changedCount">变更文件数量；检查整个游戏目录时为 null。</param>
        /// <param name="expected">预期允许的最大圈复杂度。</param>
        [Theory]
        [InlineData(null, 18)]
        [InlineData(1, 9)]
        [InlineData(4, 9)]
        [InlineData(5, 14)]
        [InlineData(11, 14)]
        [InlineData(12, 18)]
        public void ResolveLimit_MapsChangedFileCountToThreshold(int? changedCount, int expected)
        {
                Assert.Equal(expected, Program.ResolveLimit(changedCount));
        }

        /// <summary>
        /// 验证分支统计包含方法控制流，同时排除嵌套局部函数。
        /// </summary>
        [Fact]
        public void CalculateComplexity_CountsBranchesAndExcludesLocalFunctions()
        {
                const string source = """
                public sealed class Sample
                {
                        public int Run(int x, bool flag)
                        {
                                int Local(int v) => v > 0 ? v : 0;
                                if (flag && x > 0)
                                {
                                        return Local(x);
                                }

                                return x switch
                                {
                                        1 => 10,
                                        _ => 0,
                                };
                        }
                }
                """;

                SyntaxTree tree = CSharpSyntaxTree.ParseText(source);
                MethodDeclarationSyntax method = tree.GetRoot()
                        .DescendantNodes()
                        .OfType<MethodDeclarationSyntax>()
                        .First(m => m.Identifier.Text == "Run");

                int complexity = Program.CalculateComplexity(method.Body!);

                Assert.Equal(4, complexity);
        }
}
