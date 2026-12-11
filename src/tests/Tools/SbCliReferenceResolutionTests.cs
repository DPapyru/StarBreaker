#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using StarBreaker.Tools.SbCli;
using Xunit;

namespace StarBreaker.Tests.Tools;

/// <summary>
/// SbCli 项目引用按需构建与常驻 Daemon 引用指纹刷新的无头行为测试。
/// </summary>
public sealed class SbCliReferenceResolutionTests
{
        /// <summary>
        /// ReadReferenceItems 仅对 ProjectReference 项提取源项目路径并按路径去重排序。
        /// </summary>
        [Fact]
        public void ReadReferenceItems_ExtractsProjectReferenceSourceFileAndDeduplicates()
        {
                const string json = """
                {
                  "ReferencePath": [
                    {
                      "FullPath": "/tmp/fake/FNA/bin/Release/net8.0/FNA.dll",
                      "ReferenceSourceTarget": "ProjectReference",
                      "MSBuildSourceProjectFile": "/tmp/fake/FNA/FNA.Core.csproj"
                    },
                    {
                      "FullPath": "/tmp/fake/FNA/bin/Release/net8.0/FNA.dll"
                    },
                    {
                      "FullPath": "/tmp/fake/nuget/FontStashSharp.dll",
                      "ReferenceSourceTarget": "ResolveAssemblyReference"
                    }
                  ]
                }
                """;

                using JsonDocument doc = JsonDocument.Parse(json);
                List<ReferenceItemInfo> items = ProjectMetadataLoader.ReadReferenceItems(doc.RootElement);

                Assert.Equal(2, items.Count);
                ReferenceItemInfo fna = Assert.Single(items, item => item.FullPath.EndsWith("FNA.dll", StringComparison.Ordinal));
                Assert.Equal(Path.GetFullPath("/tmp/fake/FNA/FNA.Core.csproj"), fna.SourceProjectFile);

                ReferenceItemInfo nuget = Assert.Single(items, item => item.FullPath.EndsWith("FontStashSharp.dll", StringComparison.Ordinal));
                Assert.Null(nuget.SourceProjectFile);
        }

        /// <summary>
        /// ResolveAndEnsureReferencePaths 仅构建缺失且非替换的 ProjectReference，并在稳态时零构建。
        /// </summary>
        [Fact]
        public void ResolveAndEnsureReferencePaths_BuildsOnlyMissingNonReplacedProjectReferences()
        {
                using var ws = new SbCliEditAndDaemonTests.TempTestWorkspace();
                string existingDll = ws.WriteFile("libs/Existing.dll", "dll");
                string replacedCsproj = ws.WriteFile("src/game/StarBreaker.csproj", "<Project />\n");
                string missingReplacedDll = Path.Combine(ws.Root, "src/game/bin/Release/net8.0/StarBreaker.dll");
                string missingDepCsproj = ws.WriteFile("dep/DepLib.csproj", "<Project />\n");
                string missingDepDll = Path.Combine(ws.Root, "dep/bin/Release/net8.0/DepLib.dll");
                string missingNonProjDll = Path.Combine(ws.Root, "external/Missing.dll");

                var items = new List<ReferenceItemInfo>
                {
                        new(existingDll, null),
                        new(missingReplacedDll, replacedCsproj),
                        new(missingDepDll, missingDepCsproj),
                        new(missingDepDll, missingDepCsproj),
                        new(missingNonProjDll, null),
                };

                var builtProjects = new List<string>();
                List<string> resolved = ProjectMetadataLoader.ResolveAndEnsureReferencePaths(
                        items,
                        replacedReferenceFileName: "StarBreaker.dll",
                        projectBuilder: projectPath =>
                        {
                                builtProjects.Add(projectPath);
                                string? dir = Path.GetDirectoryName(missingDepDll);
                                if (!string.IsNullOrWhiteSpace(dir))
                                {
                                        Directory.CreateDirectory(dir);
                                }

                                File.WriteAllText(missingDepDll, "built");
                                return true;
                        }
                );

                Assert.Single(builtProjects);
                Assert.Equal(Path.GetFullPath(missingDepCsproj), builtProjects[0]);
                Assert.Contains(missingDepDll, resolved, StringComparer.Ordinal);
                Assert.True(File.Exists(missingDepDll));

                builtProjects.Clear();
                _ = ProjectMetadataLoader.ResolveAndEnsureReferencePaths(
                        items,
                        replacedReferenceFileName: "StarBreaker.dll",
                        projectBuilder: projectPath =>
                        {
                                builtProjects.Add(projectPath);
                                return true;
                        }
                );
                Assert.Empty(builtProjects);
        }

        /// <summary>
        /// 仅 restore 未 build 的真实工作区加载元数据时自动构建缺失 ProjectReference，删除产物后增量刷新可自愈。
        /// </summary>
        [Fact]
        public void RealMsBuildWorkspace_AutoBuildsMissingProjectReferenceAndSelfHealsAfterClean()
        {
                using var ws = new SbCliEditAndDaemonTests.TempTestWorkspace();
                ws.WriteFile("StarBreaker.sln", string.Empty);
                ws.WriteFile(
                        "DepLib/DepLib.csproj",
                        """
                        <Project Sdk="Microsoft.NET.Sdk">
                                <PropertyGroup>
                                        <TargetFramework>net8.0</TargetFramework>
                                        <Nullable>enable</Nullable>
                                </PropertyGroup>
                        </Project>
                        """
                );
                ws.WriteFile(
                        "DepLib/DepValue.cs",
                        """
                        namespace DepLib;

                        public static class DepValue
                        {
                                public static int Answer() => 42;
                        }
                        """
                );
                string gameCsproj = ws.WriteFile(
                        "src/game/StarBreaker.csproj",
                        """
                        <Project Sdk="Microsoft.NET.Sdk">
                                <PropertyGroup>
                                        <TargetFramework>net8.0</TargetFramework>
                                        <Nullable>enable</Nullable>
                                </PropertyGroup>
                                <ItemGroup>
                                        <ProjectReference Include="../../DepLib/DepLib.csproj" />
                                </ItemGroup>
                        </Project>
                        """
                );
                ws.WriteFile(
                        "src/game/Sample.cs",
                        """
                        using DepLib;

                        namespace StarBreaker;

                        public static class Sample
                        {
                                public static int Read() => DepValue.Answer();
                        }
                        """
                );

                RunDotnet(ws.Root, "restore", gameCsproj, "--nologo", "-v", "quiet");
                string depBinDir = Path.Combine(ws.Root, "DepLib", "bin");
                string depDll = Path.Combine(depBinDir, "Release", "net8.0", "DepLib.dll");
                Assert.False(File.Exists(depDll));

                var host = RoslynWorkspaceHost.CreateFromDisk(ws.Root);
                CSharpCompilation compilation = host.GetGameCompilation();
                Assert.True(File.Exists(depDll));
                Assert.Empty(CollectCompileErrors(compilation));

                Directory.Delete(depBinDir, recursive: true);
                Assert.False(File.Exists(depDll));

                bool refreshed = host.RefreshFromDisk();
                Assert.True(refreshed);
                Assert.True(File.Exists(depDll));
                Assert.Empty(CollectCompileErrors(host.GetGameCompilation()));
        }

        /// <summary>
        /// 引用 DLL 在不改动 csproj 与 project.assets.json 的情况下原地重建后，Host 指纹感知并刷新引用缓存。
        /// </summary>
        [Fact]
        public void RefreshFromDisk_ReloadsReferenceCacheWhenReferencedDllIsRebuiltInPlace()
        {
                using var ws = new SbCliEditAndDaemonTests.TempTestWorkspace();
                string externalDll = Path.Combine(ws.Root, "ext", "ExternalDep.dll");
                EmitAssembly(
                        externalDll,
                        "ExternalDep",
                        """
                        namespace ExternalDep;

                        public static class Helper
                        {
                                public static int Alpha() => 1;
                        }
                        """
                );

                string gameCs = CreateCachedGameWorkspaceWithExtraRef(
                        ws,
                        externalDll,
                        """
                        using ExternalDep;

                        namespace StarBreaker;

                        public static class Consumer
                        {
                                public static int Run() => Helper.Alpha();
                        }
                        """
                );

                var host = RoslynWorkspaceHost.CreateFromDisk(ws.Root);
                Assert.Empty(CollectCompileErrors(host.GetGameCompilation()));

                Dictionary<string, FileFingerprint> beforeFp = host.CaptureWorkspaceFingerprint();

                ws.WriteFile(
                        "src/game/Consumer.cs",
                        """
                        using ExternalDep;

                        namespace StarBreaker;

                        public static class Consumer
                        {
                                public static int Run() => Helper.Alpha() + Helper.Beta();
                        }
                        """
                );
                BumpTimestamp(gameCs, TimeSpan.FromSeconds(2));
                Assert.True(host.RefreshFromDisk());
                Assert.Contains(
                        CollectCompileErrors(host.GetGameCompilation()),
                        diag => diag.Id == "CS0117"
                );

                EmitAssembly(
                        externalDll,
                        "ExternalDep",
                        """
                        namespace ExternalDep;

                        public static class Helper
                        {
                                public static int Alpha() => 1;
                                public static int Beta() => 2;
                        }
                        """
                );
                BumpTimestamp(externalDll, TimeSpan.FromSeconds(4));

                Dictionary<string, FileFingerprint> afterFp = host.CaptureWorkspaceFingerprint();
                Assert.False(RoslynWorkspaceHost.AreWorkspaceFingerprintsEqual(beforeFp, afterFp));

                Assert.True(host.RefreshFromDisk());
                Assert.Empty(CollectCompileErrors(host.GetGameCompilation()));
        }

        /// <summary>
        /// 使用 Roslyn 将 C# 源码直接编译为磁盘 DLL 程序集。
        /// </summary>
        /// <param name="outputPath">输出 DLL 路径。</param>
        /// <param name="assemblyName">程序集名称。</param>
        /// <param name="source">源码文本。</param>
        private static void EmitAssembly(string outputPath, string assemblyName, string source)
        {
                string? dir = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                        Directory.CreateDirectory(dir);
                }

                SyntaxTree tree = CSharpSyntaxTree.ParseText(source);
                List<MetadataReference> refs = SbCliEditAndDaemonTests.TempTestWorkspace
                        .CollectCoreRuntimeReferencePaths()
                        .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
                        .ToList();
                var compilation = CSharpCompilation.Create(
                        assemblyName,
                        new[] { tree },
                        refs,
                        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
                );

                Microsoft.CodeAnalysis.Emit.EmitResult result = compilation.Emit(outputPath);
                Assert.True(result.Success, string.Join('\n', result.Diagnostics));
        }

        /// <summary>
        /// 在临时工作区构建带自定义外部程序集引用的最小 game 元数据缓存。
        /// </summary>
        /// <param name="ws">临时工作区。</param>
        /// <param name="extraRefPath">额外引用 DLL 路径。</param>
        /// <param name="source">Consumer.cs 源码。</param>
        public static string CreateCachedGameWorkspaceWithExtraRef(
                SbCliEditAndDaemonTests.TempTestWorkspace ws,
                string extraRefPath,
                string source
        )
        {
                ws.WriteFile("StarBreaker.sln", string.Empty);
                string csproj = ws.WriteFile("src/game/StarBreaker.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
                string assets = ws.WriteFile("src/game/obj/project.assets.json", "{}\n");
                string csFile = ws.WriteFile("src/game/Consumer.cs", source);

                List<string> refs = SbCliEditAndDaemonTests.TempTestWorkspace.CollectCoreRuntimeReferencePaths();
                refs.Add(Path.GetFullPath(extraRefPath));
                var metadata = new ProjectMetadata
                {
                        CacheVersion = ProjectMetadataLoader.CurrentCacheVersion,
                        ProjectName = "game",
                        ProjectPath = csproj,
                        CsprojLastWriteUtcTicks = File.GetLastWriteTimeUtc(csproj).Ticks,
                        AssetsLastWriteUtcTicks = File.GetLastWriteTimeUtc(assets).Ticks,
                        OutputType = "Library",
                        Nullable = "enable",
                        AllowUnsafeBlocks = false,
                        DefineConstants = new List<string>(),
                        NoWarn = new List<string>(),
                        CompileFiles = new List<string> { csFile },
                        ScannedProjectFiles = new List<string> { csFile },
                        ReferencePaths = refs,
                };
                string cachePath = Path.Combine(ws.Root, ".local", "sbcli", "game.metadata.json");
                ProjectMetadataLoader.SaveCache(cachePath, metadata);
                return csFile;
        }

        /// <summary>
        /// 收集编译中的错误级别诊断。
        /// </summary>
        /// <param name="compilation">目标编译对象。</param>
        public static List<Diagnostic> CollectCompileErrors(CSharpCompilation compilation)
        {
                return compilation.GetDiagnostics()
                        .Where(d => d.Severity == DiagnosticSeverity.Error)
                        .ToList();
        }

        /// <summary>
        /// 将指定文件的 UTC 修改时间向前推进若干时长以规避文件系统粗粒度时间戳。
        /// </summary>
        /// <param name="filePath">目标文件路径。</param>
        /// <param name="delta">推进时长。</param>
        private static void BumpTimestamp(string filePath, TimeSpan delta)
        {
                DateTime current = File.GetLastWriteTimeUtc(filePath);
                File.SetLastWriteTimeUtc(filePath, current + delta);
        }

        /// <summary>
        /// 在指定工作目录执行 dotnet 子命令并校验退出码为 0。
        /// </summary>
        /// <param name="workingDir">工作目录。</param>
        /// <param name="args">命令参数。</param>
        private static void RunDotnet(string workingDir, params string[] args)
        {
                var startInfo = new ProcessStartInfo
                {
                        FileName = "dotnet",
                        WorkingDirectory = workingDir,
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
                        ?? throw new InvalidOperationException("Failed to start dotnet.");
                var stdoutTask = process.StandardOutput.ReadToEndAsync();
                var stderrTask = process.StandardError.ReadToEndAsync();
                process.WaitForExit();
                string stdout = stdoutTask.GetAwaiter().GetResult();
                string stderr = stderrTask.GetAwaiter().GetResult();
                Assert.True(
                        process.ExitCode == 0,
                        $"dotnet {string.Join(' ', args)} failed ({process.ExitCode}):\n{stdout}\n{stderr}"
                );
        }
}
