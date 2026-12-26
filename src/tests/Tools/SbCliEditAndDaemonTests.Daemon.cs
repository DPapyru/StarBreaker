#nullable enable

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using StarBreaker.Tools.SbCli;
using Xunit;

namespace StarBreaker.Tests.Tools;

public sealed partial class SbCliEditAndDaemonTests
{
        /// <summary>
        /// 查询 Watch.Tick 定义的参数数组。
        /// </summary>
        public static readonly string[] DefWatchTickArgs = new[] { "def", "Watch.Tick" };

        /// <summary>
        /// 启动带角色源码的隔离服务。
        /// </summary>
        public static string StartActorDaemon(TempTestWorkspace temp)
        {
                temp.CreateMinimalRoslynGameProject(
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
                return socketPath;
        }

        /// <summary>
        /// 启动后可查询服务状态。
        /// </summary>
        [Fact]
        public void Daemon_ReportsStatus()
        {
                using var temp = new TempTestWorkspace();
                string socketPath = StartActorDaemon(temp);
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
        /// 热查询定位方法声明。
        /// </summary>
        [Fact]
        public void Daemon_FindsDefinition()
        {
                using var temp = new TempTestWorkspace();
                string socketPath = StartActorDaemon(temp);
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
        }

        /// <summary>
        /// 磁盘修改后查询新增方法。
        /// </summary>
        [Fact]
        public void Daemon_RefreshesSource()
        {
                using var temp = new TempTestWorkspace();
                string socketPath = StartActorDaemon(temp);
                File.WriteAllText(
                        Path.Combine(temp.Root, "src/game/Actor.cs"),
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
        }

        /// <summary>
        /// 版本不匹配时标记过期。
        /// </summary>
        [Fact]
        public void Daemon_MarksUnexpectedRevision()
        {
                using var temp = new TempTestWorkspace();
                string socketPath = StartActorDaemon(temp);
                string staleRevOut;
                (int staleRevCode, staleRevOut, _) = InvokeCli(
                        "def",
                        "Actor.Ping",
                        "--expect-rev",
                        "999",
                        "--repo",
                        temp.Root,
                        "--socket",
                        socketPath
                );
                Assert.Equal(0, staleRevCode);
                Assert.StartsWith("[stale]\n", staleRevOut, StringComparison.Ordinal);
        }

        /// <summary>
        /// 新建源码后可查到其定义。
        /// </summary>
        [Fact]
        public void Daemon_IndexesCreatedFile()
        {
                using var temp = new TempTestWorkspace();
                string socketPath = StartActorDaemon(temp);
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
        }

        /// <summary>
        /// 写入错误代码后报告诊断。
        /// </summary>
        [Fact]
        public void Daemon_ReportsApplyError()
        {
                using var temp = new TempTestWorkspace();
                string socketPath = StartActorDaemon(temp);
                string draft = temp.WriteFile(
                        ".local/add-broken.edit",
                        """
                        @file src/game/Actor.cs
                        @r 8 | return 1;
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
                Assert.Contains("src/game/Actor.cs:8 [CS0103]", applyOut, StringComparison.Ordinal);
        }

        /// <summary>
        /// 停止服务后清理套接字并报告已停止。
        /// </summary>
        [Fact]
        public void Daemon_CleansSocketOnStop()
        {
                using var temp = new TempTestWorkspace();
                string socketPath = StartActorDaemon(temp);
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
        /// 启动包含游戏与测试引用的服务。
        /// </summary>
        public static (string GameFile, string Socket) StartCalcDaemon(TempTestWorkspace temp)
        {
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
                return (gameCs, socketPath);
        }

        /// <summary>
        /// 批查询定位测试中的调用。
        /// </summary>
        [Fact]
        public void Daemon_BatchFindsTestReference()
        {
                using var temp = new TempTestWorkspace();
                (_, string socketPath) = StartCalcDaemon(temp);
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
        }

        /// <summary>
        /// 修改游戏签名后刷新测试引用。
        /// </summary>
        [Fact]
        public void Daemon_RefreshesTestReference()
        {
                using var temp = new TempTestWorkspace();
                (string gameCs, string socketPath) = StartCalcDaemon(temp);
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
}
