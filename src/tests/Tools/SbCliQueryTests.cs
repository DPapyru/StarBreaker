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
        /// 验证 def 子命令可返回符号定义、所有重载与精确行号。
        /// </summary>
        [Fact]
        public void Def_FindsOverloadsAndRecordDefinitions()
        {
                RoslynWorkspaceHost host = CreatePoolFixtureHost();
                (int exitCode, string stdout, string stderr) = InvokeCli(host, "def", "EntitySystem.Despawn");

                Assert.Equal(0, exitCode);
                Assert.Equal(string.Empty, stderr);
                Assert.Contains("DEF method bool EntitySystem.Despawn(Entity? entity) @ src/game/EntitySystem.cs:", stdout);
                Assert.Contains("DEF method bool EntitySystem.Despawn(EntityHandle handle) @ src/game/EntitySystem.cs:", stdout);

                (int handleCode, string handleOut, _) = InvokeCli(host, "def", "EntityHandle");
                Assert.Equal(0, handleCode);
                Assert.Contains("DEF record struct Demo.Game.EntityHandle @ src/game/Entity.cs:4", handleOut);
        }

        /// <summary>
        /// 验证 refs 子命令可精确区分不同类的同名方法，并跨 game 与 tests 解析语义引用及按 kind 过滤。
        /// </summary>
        [Fact]
        public void Refs_DisambiguatesSameNamedMethodsAndFiltersByKindAndScope()
        {
                RoslynWorkspaceHost host = CreatePoolFixtureHost();

                (int entityCode, string entityRefs, _) = InvokeCli(host, "refs", "EntitySystem.Update");
                Assert.Equal(0, entityCode);
                Assert.Contains("REF call [void EntitySystem.Update(float dt)] @ src/tests/SampleUsageTests.cs:", entityRefs);
                Assert.DoesNotContain("UiView", entityRefs);

                (int uiCode, string uiRefs, _) = InvokeCli(host, "refs", "UiView.Update");
                Assert.Equal(0, uiCode);
                Assert.Contains("REF call [void UiView.Update()] @ src/tests/SampleUsageTests.cs:", uiRefs);
                Assert.DoesNotContain("EntitySystem.Update", uiRefs);

                (int writeCode, string writeRefs, _) = InvokeCli(host, "refs", "Entity.Active", "--kind", "write");
                Assert.Equal(0, writeCode);
                Assert.Contains("REF write [bool Entity.Active] @ src/game/Entity.cs:", writeRefs);
                Assert.Contains("REF write [bool Entity.Active] @ src/game/EntitySystem.cs:", writeRefs);
                Assert.DoesNotContain("REF read", writeRefs);

                (int readCode, string readRefs, _) = InvokeCli(host, "refs", "Entity.Active", "--kind", "read", "--scope", "tests");
                Assert.Equal(0, readCode);
                Assert.Contains("REF read [bool Entity.Active] @ src/tests/SampleUsageTests.cs:", readRefs);
                Assert.DoesNotContain("src/game/", readRefs);

                (int typeCode, string typeRefs, _) = InvokeCli(host, "refs", "EntityHandle", "--kind", "type");
                Assert.Equal(0, typeCode);
                Assert.Contains("REF type [Demo.Game.EntityHandle] @ src/game/EntitySystem.cs:", typeRefs);
                Assert.Contains("REF type [Demo.Game.EntityHandle] @ src/tests/SampleUsageTests.cs:", typeRefs);
        }

        /// <summary>
        /// 验证 instances 子命令在对象池模式下聚合 NEW、PROD、CALL 与 VAR 四类记录并携带解析后的类型。
        /// </summary>
        [Fact]
        public void Instances_AggregatesNewProdCallAndVarWithResolvedTypes()
        {
                RoslynWorkspaceHost host = CreatePoolFixtureHost();
                (int exitCode, string stdout, string stderr) = InvokeCli(host, "instances", "Entity", "--limit", "50");

                Assert.Equal(0, exitCode);
                Assert.Equal(string.Empty, stderr);
                Assert.Contains("NEW [Entity] @ src/game/EntitySystem.cs:", stdout);
                Assert.Contains("Entity targetTyped = new();", stdout);
                Assert.Contains("NEW [BossEntity] @ src/tests/SampleUsageTests.cs:", stdout);
                Assert.Contains("PROD [Entity] Entity EntitySystem.Spawn(string id) @ src/game/EntitySystem.cs:", stdout);
                Assert.Contains("PROD [Entity?] bool EntitySystem.TrySpawn(string id, out Entity? entity) @ src/game/EntitySystem.cs:", stdout);
                Assert.Contains("CALL [Entity] EntitySystem.Spawn @ src/tests/SampleUsageTests.cs:", stdout);
                Assert.Contains("CALL [Entity?] EntitySystem.TrySpawn @ src/tests/SampleUsageTests.cs:", stdout);
                Assert.Contains("VAR [Entity] @ src/game/EntitySystem.cs:", stdout);
                Assert.Contains("VAR [Entity?] @ src/tests/SampleUsageTests.cs:", stdout);
                Assert.Contains("VAR [BossEntity] @ src/tests/SampleUsageTests.cs:", stdout);
        }

        /// <summary>
        /// 验证 members 子命令仅输出公开成员签名与行号，并支持按成员类别过滤。
        /// </summary>
        [Fact]
        public void Members_ListsPublicMembersAndSupportsKindFiltering()
        {
                RoslynWorkspaceHost host = CreatePoolFixtureHost();

                (int allCode, string allMembers, _) = InvokeCli(host, "members", "Entity");
                Assert.Equal(0, allCode);
                Assert.Contains("MEM field int Entity.SlotIndex @ src/game/Entity.cs:", allMembers);
                Assert.Contains("MEM prop int Entity.Health @ src/game/Entity.cs:", allMembers);
                Assert.Contains("MEM method void Entity.Reset() @ src/game/Entity.cs:", allMembers);
                Assert.DoesNotContain("_secret", allMembers);

                (int propCode, string propMembers, _) = InvokeCli(host, "members", "Entity", "--kind", "prop");
                Assert.Equal(0, propCode);
                Assert.Contains("MEM prop int Entity.Health", propMembers);
                Assert.DoesNotContain("MEM field", propMembers);
                Assert.DoesNotContain("MEM method", propMembers);
        }

        /// <summary>
        /// 验证 diag 子命令在无错误无警告时保持 stdout 完全静默，有诊断时输出紧凑行并支持文件过滤。
        /// </summary>
        [Fact]
        public void Diag_IsSilentWhenCleanAndFormatsCompactErrorsWhenBroken()
        {
                RoslynWorkspaceHost cleanHost = CreatePoolFixtureHost();
                (int cleanCode, string cleanOut, string cleanErr) = InvokeCli(cleanHost, "diag");

                Assert.Equal(0, cleanCode);
                Assert.Equal(string.Empty, cleanOut);
                Assert.Equal(string.Empty, cleanErr);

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
                RoslynWorkspaceHost brokenHost = RoslynWorkspaceHost.CreateFromSources("/repo", brokenSources);

                (int brokenCode, string brokenOut, _) = InvokeCli(brokenHost, "diag");
                Assert.Equal(1, brokenCode);
                Assert.Contains("src/game/Broken.cs:7 [CS0103]", brokenOut);

                (int filteredCode, string filteredOut, _) = InvokeCli(brokenHost, "diag", "src/game/Healthy.cs");
                Assert.Equal(0, filteredCode);
                Assert.Equal(string.Empty, filteredOut);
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
                Assert.Contains("TEST SampleUsageTests.Run @ src/tests/SampleUsageTests.cs:", output);
                Assert.Contains("EntitySystem.Spawn", output);
                Assert.Contains("src/game/EntitySystem.cs:", output);
                Assert.Single(output.Split('\n'), line => line.StartsWith("TEST ", StringComparison.Ordinal));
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
