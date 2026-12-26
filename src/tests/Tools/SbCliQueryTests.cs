#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using StarBreaker.Tools.SbCli;
using Xunit;

namespace StarBreaker.Tests.Tools;

/// <summary>
/// SbCli 语义查询引擎与命令行行为的无头单元测试。
/// </summary>
public sealed class SbCliQueryTests
{
        /// <summary>
        /// 批量查询子命令的参数数组。
        /// </summary>
        public static readonly string[] BatchArgs = new[] { "batch" };

        /// <summary>
        /// 对象池测试夹具中的实体与派生类源码。
        /// </summary>
        public const string PoolFixtureGameEntity = """
                #nullable enable
                namespace Demo.Game;

                public readonly record struct EntityHandle(int Slot, long Id);

                public partial class Entity
                {
                        public int SlotIndex;
                        public bool Active;
                        [System.Diagnostics.CodeAnalysis.SuppressMessage("StarBreaker", "SB0007")]
                        private int _secret;

                        public int Health { get; set; }

                        public void Reset()
                        {
                                Active = false;
                                _secret = _secret == 0 ? 1 : 0;
                        }
                }

                public sealed class BossEntity : Entity
                {
                        public int Phase;
                }
                """;

        /// <summary>
        /// 对象池测试夹具中的系统与视图源码。
        /// </summary>
        public const string PoolFixtureGameSystems = """
                #nullable enable
                using System.Diagnostics.CodeAnalysis;

                namespace Demo.Game;

                public static class EntitySystem
                {
                        public static Entity[] Pool = new Entity[2];

                        public static void Init()
                        {
                                Pool[0] = new Entity { SlotIndex = 0 };
                                Entity targetTyped = new();
                                Pool[1] = targetTyped;
                        }

                        public static Entity Spawn(string id)
                        {
                                Entity e = Pool[0];
                                e.Active = true;
                                return e;
                        }

                        public static bool TrySpawn(string id, [NotNullWhen(true)] out Entity? entity)
                        {
                                entity = Pool[0];
                                return true;
                        }

                        public static bool Despawn(Entity? entity)
                        {
                                if (entity is null || !entity.Active)
                                        return false;

                                entity.Active = false;
                                return true;
                        }

                        public static bool Despawn(EntityHandle handle)
                        {
                                return handle.Slot >= 0 && Despawn(Pool[handle.Slot]);
                        }

                        public static void Update(float dt)
                        {
                                _ = dt;
                        }
                }

                public sealed class UiView
                {
                        public void Update()
                        {
                        }
                }
                """;

        /// <summary>
        /// 对象池测试夹具中的跨项目测试调用源码。
        /// </summary>
        public const string PoolFixtureTests = """
                #nullable enable
                namespace Demo.Tests;

                using Demo.Game;

                public static class SampleUsageTests
                {
                        public static void Run()
                        {
                                var spawned = EntitySystem.Spawn("hero");
                                BossEntity boss = new BossEntity();
                                if (EntitySystem.TrySpawn("minion", out var other))
                                        EntitySystem.Despawn(other);

                                EntitySystem.Despawn(new EntityHandle(0, 1));
                                EntitySystem.Update(0.016f);
                                var view = new UiView();
                                view.Update();
                                _ = spawned.Active;
                                boss.Phase = 2;
                        }
                }
                """;

        /// <summary>
        /// 执行对象池查询并确认命令成功。
        /// </summary>
        public static string RunPoolQuery(params string[] args)
        {
                (int code, string output, string error) = InvokeCli(CreatePoolFixtureHost(), args);
                Assert.Equal(0, code);
                Assert.Equal(string.Empty, error);
                return output;
        }

        /// <summary>
        /// 列出方法的全部重载。
        /// </summary>
        [Fact]
        public void Def_ReturnsOverloads()
        {
                string output = RunPoolQuery("def", "EntitySystem.Despawn");
                Assert.Contains("DEF method bool EntitySystem.Despawn(Entity? entity) @ src/game/EntitySystem.cs:", output);
                Assert.Contains("DEF method bool EntitySystem.Despawn(EntityHandle handle) @ src/game/EntitySystem.cs:", output);
        }

        /// <summary>
        /// 定位记录结构的声明行。
        /// </summary>
        [Fact]
        public void Def_LocatesRecord()
        {
                string output = RunPoolQuery("def", "EntityHandle");
                Assert.Contains("DEF record struct Demo.Game.EntityHandle @ src/game/Entity.cs:4", output);
        }

        /// <summary>
        /// 只列出写引用。
        /// </summary>
        [Fact]
        public void Refs_FiltersWrites()
        {
                string output = RunPoolQuery("refs", "Entity.Active", "--kind", "write");
                Assert.Contains("REF write [bool Entity.Active] @ src/game/Entity.cs:", output);
                Assert.Contains("REF write [bool Entity.Active] @ src/game/EntitySystem.cs:", output);
                Assert.DoesNotContain("REF read", output);
        }

        /// <summary>
        /// 只列出测试中的读取。
        /// </summary>
        [Fact]
        public void Refs_RestrictsReadsToTests()
        {
                string output = RunPoolQuery("refs", "Entity.Active", "--kind", "read", "--scope", "tests");
                Assert.Contains("REF read [bool Entity.Active] @ src/tests/SampleUsageTests.cs:", output);
                Assert.DoesNotContain("src/game/", output);
        }

        /// <summary>
        /// 跨项目查找类型引用。
        /// </summary>
        [Fact]
        public void Refs_FindsTypeAcrossProjects()
        {
                string output = RunPoolQuery("refs", "EntityHandle", "--kind", "type");
                Assert.Contains("REF type [Demo.Game.EntityHandle] @ src/game/EntitySystem.cs:", output);
                Assert.Contains("REF type [Demo.Game.EntityHandle] @ src/tests/SampleUsageTests.cs:", output);
        }

        /// <summary>
        /// 只列出公开成员。
        /// </summary>
        [Fact]
        public void Members_ListsPublicSignatures()
        {
                string output = RunPoolQuery("members", "Entity");
                Assert.Contains("MEM field int Entity.SlotIndex @ src/game/Entity.cs:", output);
                Assert.Contains("MEM prop int Entity.Health @ src/game/Entity.cs:", output);
                Assert.Contains("MEM method void Entity.Reset() @ src/game/Entity.cs:", output);
                Assert.DoesNotContain("_secret", output);
        }

        /// <summary>
        /// 按属性筛选成员。
        /// </summary>
        [Fact]
        public void Members_FiltersProperties()
        {
                string output = RunPoolQuery("members", "Entity", "--kind", "prop");
                Assert.Contains("MEM prop int Entity.Health", output);
                Assert.DoesNotContain("MEM field", output);
                Assert.DoesNotContain("MEM method", output);
        }

        /// <summary>
        /// 区分不同类型的同名方法。
        /// </summary>
        [Theory]
        [InlineData("EntitySystem.Update", "void EntitySystem.Update(float dt)", "UiView")]
        [InlineData("UiView.Update", "void UiView.Update()", "EntitySystem.Update")]
        public void Refs_DistinguishesDeclaringType(string symbol, string signature, string excluded)
        {
                string output = RunPoolQuery("refs", symbol);
                Assert.Contains($"REF call [{signature}] @ src/tests/SampleUsageTests.cs:", output);
                Assert.DoesNotContain(excluded, output);
        }

        /// <summary>
        /// 按实例用法验证推断出的类型。
        /// </summary>
        [Theory]
        [InlineData("NEW [Entity] @ src/game/EntitySystem.cs:")]
        [InlineData("Entity targetTyped = new();")]
        [InlineData("NEW [BossEntity] @ src/tests/SampleUsageTests.cs:")]
        [InlineData("PROD [Entity] Entity EntitySystem.Spawn(string id) @ src/game/EntitySystem.cs:")]
        [InlineData("PROD [Entity?] bool EntitySystem.TrySpawn(string id, out Entity? entity) @ src/game/EntitySystem.cs:")]
        [InlineData("CALL [Entity] EntitySystem.Spawn @ src/tests/SampleUsageTests.cs:")]
        [InlineData("CALL [Entity?] EntitySystem.TrySpawn @ src/tests/SampleUsageTests.cs:")]
        [InlineData("VAR [Entity] @ src/game/EntitySystem.cs:")]
        [InlineData("VAR [Entity?] @ src/tests/SampleUsageTests.cs:")]
        [InlineData("VAR [BossEntity] @ src/tests/SampleUsageTests.cs:")]
        public void Instances_ReportsResolvedUsage(string expected)
        {
                string output = RunPoolQuery("instances", "Entity", "--limit", "50");
                Assert.Contains(expected, output);
        }

        /// <summary>
        /// 无诊断时保持静默。
        /// </summary>
        [Fact]
        public void Diag_IsSilentWhenClean()
        {
                RoslynWorkspaceHost cleanHost = CreatePoolFixtureHost();
                (int cleanCode, string cleanOut, string cleanErr) = InvokeCli(cleanHost, "diag");

                Assert.Equal(0, cleanCode);
                Assert.Equal(string.Empty, cleanOut);
                Assert.Equal(string.Empty, cleanErr);
        }

        /// <summary>
        /// 构造同时含正常文件和错误文件的项目。
        /// </summary>
        public static RoslynWorkspaceHost CreateBrokenHost()
        {
                var brokenSources = new Dictionary<string, string>
                {
                        ["src/game/Broken.cs"] = """
                                #nullable enable
                                namespace Demo.Broken;
                                public static class Broken
                                {
                                        public static int Bad()
                                        {
                                                return UnknownSymbol;
                                        }
                                }
                                """,
                        ["src/game/Healthy.cs"] = """
                                #nullable enable
                                namespace Demo.Broken;
                                public static class Healthy
                                {
                                        public static int Ok() => 42;
                                }
                                """,
                };
                return RoslynWorkspaceHost.CreateFromSources("/repo", brokenSources);
        }

        /// <summary>
        /// 报告错误的文件行号和编号。
        /// </summary>
        [Fact]
        public void Diag_ReportsCompactError()
        {
                (int brokenCode, string brokenOut, _) = InvokeCli(CreateBrokenHost(), "diag");
                Assert.Equal(1, brokenCode);
                Assert.Contains("src/game/Broken.cs:7 [CS0103]", brokenOut);
        }

        /// <summary>
        /// 过滤未指定文件的诊断。
        /// </summary>
        [Fact]
        public void Diag_FiltersFiles()
        {
                (int filteredCode, string filteredOut, _) = InvokeCli(CreateBrokenHost(), "diag", "src/game/Healthy.cs");
                Assert.Equal(0, filteredCode);
                Assert.Equal(string.Empty, filteredOut);
        }

        /// <summary>
        /// 从中文别名找到测试调用及其源码。
        /// </summary>
        [Fact]
        public void Query_ResolvesChineseAliasToSource()
        {
                string output = RunPoolQuery("query", "实体");
                Assert.Contains("TEST SampleUsageTests.Run @ src/tests/SampleUsageTests.cs:", output);
                Assert.Contains("EntitySystem.Spawn", output);
                Assert.Contains("src/game/EntitySystem.cs:", output);
        }

        /// <summary>
        /// 限制匹配方法的数量。
        /// </summary>
        [Fact]
        public void Query_LimitsMatchingMethods()
        {
                var tests = new Dictionary<string, string>
                {
                        ["src/tests/Examples.cs"] = "class Examples { void EntityA() { } void EntityB() { } }",
                };
                RoslynWorkspaceHost host = RoslynWorkspaceHost.CreateFromSources("/repo", new Dictionary<string, string>(), tests);
                (int code, string output, _) = InvokeCli(host, "query", "实体", "--limit", "1");
                Assert.Equal(0, code);
                Assert.Single(output.Split('\n'), line => line.StartsWith("TEST ", StringComparison.Ordinal));
        }

        /// <summary>
        /// 验证 batch 子命令可跳过空行与注释行，复用同一次编译执行多条查询。
        /// </summary>
        [Fact]
        public void Batch_ExecutesMultipleQueriesSkippingBlankAndCommentLines()
        {
                RoslynWorkspaceHost host = CreatePoolFixtureHost();
                const string stdinText = """
                        # comment line

                        query 实体 --limit 1
                        def EntityHandle
                        refs EntitySystem.Despawn --limit 2
                        diag
                        """;

                using var stdin = new StringReader(stdinText);
                using var stdout = new StringWriter();
                using var stderr = new StringWriter();

                int exitCode = StarBreaker.Tools.SbCli.Program.Run(
                        BatchArgs,
                        stdin,
                        stdout,
                        stderr,
                        host
                );

                string output = stdout.ToString();
                Assert.Equal(0, exitCode);
                Assert.Equal(string.Empty, stderr.ToString());
                Assert.Contains("=== query 实体 --limit 1 ===", output);
                Assert.Contains("=== def EntityHandle ===", output);
                Assert.Contains("DEF record struct Demo.Game.EntityHandle @ src/game/Entity.cs:4", output);
                Assert.Contains("=== refs EntitySystem.Despawn --limit 2 ===", output);
                Assert.Contains("=== diag ===", output);
        }

        /// <summary>
        /// 验证结果超出 --limit 时按文件聚合剩余命中计数，避免输出刷屏。
        /// </summary>
        [Fact]
        public void Limit_TruncatesOutputAndAggregatesRemainingCountsByFile()
        {
                var sources = new Dictionary<string, string>
                {
                        ["src/game/Target.cs"] = """
                                #nullable enable
                                namespace Demo.Limit;
                                public static class Target
                                {
                                        public static void Ping() { }
                                }
                                """,
                        ["src/game/CallerA.cs"] = """
                                #nullable enable
                                namespace Demo.Limit;
                                public static class CallerA
                                {
                                        public static void Run()
                                        {
                                                Target.Ping();
                                                Target.Ping();
                                                Target.Ping();
                                        }
                                }
                                """,
                        ["src/game/CallerB.cs"] = """
                                #nullable enable
                                namespace Demo.Limit;
                                public static class CallerB
                                {
                                        public static void Run()
                                        {
                                                Target.Ping();
                                                Target.Ping();
                                        }
                                }
                                """,
                };
                RoslynWorkspaceHost host = RoslynWorkspaceHost.CreateFromSources("/repo", sources);

                (int exitCode, string stdout, _) = InvokeCli(host, "refs", "Target.Ping", "--limit", "2");

                Assert.Equal(0, exitCode);
                Assert.Contains("... +3 more (limit 2): src/game/CallerB.cs (+2), src/game/CallerA.cs (+1)", stdout);
        }

        /// <summary>
        /// 构建包含 game 与 tests 内存编译单元的对象池查询夹具宿主。
        /// </summary>
        public static RoslynWorkspaceHost CreatePoolFixtureHost()
        {
                var gameSources = new Dictionary<string, string>
                {
                        ["src/game/Entity.cs"] = PoolFixtureGameEntity,
                        ["src/game/EntitySystem.cs"] = PoolFixtureGameSystems,
                };
                var testSources = new Dictionary<string, string>
                {
                        ["src/tests/SampleUsageTests.cs"] = PoolFixtureTests,
                };

                return RoslynWorkspaceHost.CreateFromSources("/repo", gameSources, testSources);
        }

        /// <summary>
        /// 在内存中调用 SbCli 命令入口并返回退出码、标准输出与标准错误。
        /// </summary>
        /// <param name="host">用于查询的内存工作区宿主。</param>
        /// <param name="args">传入命令行参数。</param>
        public static (int ExitCode, string Stdout, string Stderr) InvokeCli(
                RoslynWorkspaceHost host,
                params string[] args
        )
        {
                using var stdin = new StringReader(string.Empty);
                using var stdout = new StringWriter();
                using var stderr = new StringWriter();
                int exitCode = StarBreaker.Tools.SbCli.Program.Run(args, stdin, stdout, stderr, host);
                return (exitCode, stdout.ToString(), stderr.ToString());
        }
}
