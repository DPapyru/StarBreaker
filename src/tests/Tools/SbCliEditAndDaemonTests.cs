#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using StarBreaker.Tools.SbCli;

namespace StarBreaker.Tests.Tools;

/// <summary>
/// SbCli 单文件草稿批编辑、Git HEAD 基准、静默诊断与轻量常驻 Daemon 的无头集成测试。
/// </summary>
public sealed partial class SbCliEditAndDaemonTests
{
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
