#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace StarBreaker.Tools.SbCli;

public sealed class ProjectMetadata
{
        public int CacheVersion { get; set; } = ProjectMetadataLoader.CurrentCacheVersion;
        public string ProjectName { get; set; } = string.Empty;
        public string ProjectPath { get; set; } = string.Empty;
        public long CsprojLastWriteUtcTicks { get; set; }
        public long AssetsLastWriteUtcTicks { get; set; }
        public string OutputType { get; set; } = "Library";
        public string Nullable { get; set; } = "enable";
        public bool AllowUnsafeBlocks { get; set; }
        public List<string> DefineConstants { get; set; } = new();
        public List<string> NoWarn { get; set; } = new();
        public List<string> CompileFiles { get; set; } = new();
        public List<string> ScannedProjectFiles { get; set; } = new();
        public List<string> ReferencePaths { get; set; } = new();
}

public sealed record ReferenceItemInfo(string FullPath, string? SourceProjectFile);

public static class ProjectMetadataLoader
{
        public const int CurrentCacheVersion = 1;

        public static readonly char[] ListSeparators = new[] { ';', ',' };

        public static readonly JsonSerializerOptions JsonOptions = new()
        {
                WriteIndented = true,
        };

        public static string FindRepoRoot(string? startDirectory = null)
        {
                string? found = SearchUpwardForSolution(startDirectory)
                        ?? SearchUpwardForSolution(Directory.GetCurrentDirectory())
                        ?? SearchUpwardForSolution(AppContext.BaseDirectory);
                if (found is not null)
                {
                        return found;
                }

                throw new DirectoryNotFoundException("Could not locate StarBreaker.sln from working or tool directory.");
        }

        public static string? SearchUpwardForSolution(string? startDirectory)
        {
                if (string.IsNullOrWhiteSpace(startDirectory))
                {
                        return null;
                }

                var current = new DirectoryInfo(Path.GetFullPath(startDirectory.Trim()));
                while (current is not null)
                {
                        if (File.Exists(Path.Combine(current.FullName, "StarBreaker.sln")))
                        {
                                return current.FullName;
                        }

                        current = current.Parent;
                }

                return null;
        }

        public static ProjectMetadata LoadProjectMetadata(
                string repoRoot,
                string relativeCsprojPath,
                string projectName,
                string? replacedReferenceFileName = null
        )
        {
                ArgumentException.ThrowIfNullOrWhiteSpace(repoRoot);
                ArgumentException.ThrowIfNullOrWhiteSpace(relativeCsprojPath);
                ArgumentException.ThrowIfNullOrWhiteSpace(projectName);

                string csprojPath = Path.GetFullPath(Path.Combine(repoRoot, relativeCsprojPath));
                string projectDir = Path.GetDirectoryName(csprojPath) ?? repoRoot;
                string assetsPath = Path.Combine(projectDir, "obj", "project.assets.json");
                string cachePath = Path.Combine(repoRoot, ".local", "sbcli", $"{projectName}.metadata.json");

                ProjectMetadata? cached = TryLoadCache(
                        cachePath,
                        csprojPath,
                        projectDir,
                        assetsPath,
                        replacedReferenceFileName
                );
                if (cached is not null)
                {
                        return cached;
                }

                ProjectMetadata extracted = ExtractViaMsBuild(
                        csprojPath,
                        projectDir,
                        assetsPath,
                        projectName,
                        replacedReferenceFileName
                );
                SaveCache(cachePath, extracted);
                return extracted;
        }

        public static ProjectMetadata? TryLoadCache(
                string cachePath,
                string csprojPath,
                string projectDir,
                string assetsPath,
                string? replacedReferenceFileName
        )
        {
                if (!File.Exists(cachePath))
                {
                        return null;
                }

                ProjectMetadata? metadata = DeserializeCache(cachePath);
                if (metadata is null || !IsCacheMetadataFresh(metadata, csprojPath, assetsPath))
                {
                        return null;
                }

                bool filesChanged = !AreScannedFilesCurrent(projectDir, metadata.ScannedProjectFiles);
                if (filesChanged)
                {
                        ReconcileScannedCompileFiles(metadata, projectDir);
                }

                if (!AreFilesPresent(metadata.CompileFiles, metadata.ReferencePaths, replacedReferenceFileName))
                {
                        return null;
                }

                if (filesChanged)
                {
                        SaveCache(cachePath, metadata);
                }

                return metadata;
        }

        public static void ReconcileScannedCompileFiles(ProjectMetadata metadata, string projectDirectory)
        {
                ArgumentNullException.ThrowIfNull(metadata);
                List<string> currentScanned = EnumerateProjectCsFiles(projectDirectory);
                var oldScanned = new HashSet<string>(metadata.ScannedProjectFiles, StringComparer.Ordinal);
                var merged = new List<string>(currentScanned);

                foreach (string existing in metadata.CompileFiles)
                {
                        if (!oldScanned.Contains(existing) && File.Exists(existing))
                        {
                                merged.Add(existing);
                        }
                }

                metadata.ScannedProjectFiles = currentScanned;
                metadata.CompileFiles = merged
                        .Distinct(StringComparer.Ordinal)
                        .OrderBy(p => p, StringComparer.Ordinal)
                        .ToList();
        }

        public static ProjectMetadata? DeserializeCache(string cachePath)
        {
                try
                {
                        string json = File.ReadAllText(cachePath);
                        return JsonSerializer.Deserialize<ProjectMetadata>(json);
                }
                catch (IOException)
                {
                        return null;
                }
                catch (JsonException)
                {
                        return null;
                }
        }

        public static bool IsCacheMetadataFresh(ProjectMetadata metadata, string csprojPath, string assetsPath)
        {
                if (metadata.CacheVersion != CurrentCacheVersion)
                {
                        return false;
                }

                if (!string.Equals(metadata.ProjectPath, csprojPath, StringComparison.Ordinal))
                {
                        return false;
                }

                long assetsTicks = GetLastWriteTicksOrZero(assetsPath);
                return assetsTicks > 0
                        && metadata.CsprojLastWriteUtcTicks == GetLastWriteTicksOrZero(csprojPath)
                        && metadata.AssetsLastWriteUtcTicks == assetsTicks;
        }

        public static bool AreScannedFilesCurrent(string projectDirectory, List<string> cachedScannedFiles)
        {
                List<string> currentFiles = EnumerateProjectCsFiles(projectDirectory);
                return currentFiles.SequenceEqual(cachedScannedFiles, StringComparer.Ordinal);
        }

        public static bool AreFilesPresent(
                List<string> compileFiles,
                List<string> referencePaths,
                string? replacedReferenceFileName
        )
        {
                foreach (string compileFile in compileFiles)
                {
                        if (!File.Exists(compileFile))
                        {
                                return false;
                        }
                }

                foreach (string referencePath in referencePaths)
                {
                        if (IsReplacedReference(referencePath, replacedReferenceFileName))
                        {
                                continue;
                        }

                        if (!File.Exists(referencePath))
                        {
                                return false;
                        }
                }

                return true;
        }

        public static List<string> EnumerateProjectCsFiles(string projectDirectory)
        {
                var results = new List<string>();
                if (!Directory.Exists(projectDirectory))
                {
                        return results;
                }

                foreach (string path in Directory.EnumerateFiles(projectDirectory, "*.cs", SearchOption.AllDirectories))
                {
                        if (!IsIgnoredProjectPath(path))
                        {
                                results.Add(Path.GetFullPath(path));
                        }
                }

                results.Sort(StringComparer.Ordinal);
                return results;
        }

        public static bool IsIgnoredProjectPath(string filePath)
        {
                string normalized = filePath.Replace('\\', '/');
                return normalized.Contains("/bin/", StringComparison.Ordinal)
                        || normalized.Contains("/obj/", StringComparison.Ordinal)
                        || normalized.Contains("/.godot/", StringComparison.Ordinal);
        }

        public static ProjectMetadata ExtractViaMsBuild(
                string csprojPath,
                string projectDir,
                string assetsPath,
                string projectName,
                string? replacedReferenceFileName
        )
        {
                string stdout = RunMsBuildProcess(csprojPath);
                int jsonStart = stdout.IndexOf('{');
                if (jsonStart < 0)
                {
                        throw new InvalidOperationException($"MSBuild output did not contain JSON for '{csprojPath}'.");
                }

                using JsonDocument document = JsonDocument.Parse(stdout.AsMemory(jsonStart));
                JsonElement root = document.RootElement;
                JsonElement items = root.GetProperty("Items");
                JsonElement properties = root.GetProperty("Properties");

                List<string> compileFiles = ReadItemFullPaths(items, "Compile");
                List<ReferenceItemInfo> rawReferences = ReadReferenceItems(items);
                List<string> resolvedReferences = ResolveAndEnsureReferencePaths(rawReferences, replacedReferenceFileName);

                return new ProjectMetadata
                {
                        CacheVersion = CurrentCacheVersion,
                        ProjectName = projectName,
                        ProjectPath = csprojPath,
                        CsprojLastWriteUtcTicks = GetLastWriteTicksOrZero(csprojPath),
                        AssetsLastWriteUtcTicks = GetLastWriteTicksOrZero(assetsPath),
                        OutputType = ReadProperty(properties, "OutputType", "Library"),
                        Nullable = ReadProperty(properties, "Nullable", "enable"),
                        AllowUnsafeBlocks = string.Equals(
                                ReadProperty(properties, "AllowUnsafeBlocks", "false"),
                                "true",
                                StringComparison.OrdinalIgnoreCase
                        ),
                        DefineConstants = ParseSemicolonList(ReadProperty(properties, "DefineConstants", string.Empty)),
                        NoWarn = ParseSemicolonList(ReadProperty(properties, "NoWarn", string.Empty)),
                        CompileFiles = compileFiles,
                        ScannedProjectFiles = EnumerateProjectCsFiles(projectDir),
                        ReferencePaths = resolvedReferences,
                };
        }

        public static string RunMsBuildProcess(string csprojPath)
        {
                var startInfo = new ProcessStartInfo
                {
                        FileName = "dotnet",
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                };
                AddMsBuildArguments(startInfo, csprojPath);

                using var process = Process.Start(startInfo)
                        ?? throw new InvalidOperationException("Failed to start dotnet msbuild process.");
                var stdoutTask = process.StandardOutput.ReadToEndAsync();
                var stderrTask = process.StandardError.ReadToEndAsync();
                process.WaitForExit();

                string stdout = stdoutTask.GetAwaiter().GetResult();
                string stderr = stderrTask.GetAwaiter().GetResult();
                if (process.ExitCode != 0)
                {
                        throw new InvalidOperationException(
                                $"dotnet msbuild failed for '{csprojPath}' (exit {process.ExitCode}): {stderr.Trim()}"
                        );
                }

                return stdout;
        }

        public static void AddMsBuildArguments(ProcessStartInfo startInfo, string csprojPath)
        {
                startInfo.ArgumentList.Add("msbuild");
                startInfo.ArgumentList.Add(csprojPath);
                startInfo.ArgumentList.Add("-nologo");
                startInfo.ArgumentList.Add("-t:ResolveReferences");
                startInfo.ArgumentList.Add("-getItem:Compile");
                startInfo.ArgumentList.Add("-getItem:ReferencePath");
                startInfo.ArgumentList.Add("-getProperty:DefineConstants");
                startInfo.ArgumentList.Add("-getProperty:OutputType");
                startInfo.ArgumentList.Add("-getProperty:Nullable");
                startInfo.ArgumentList.Add("-getProperty:NoWarn");
                startInfo.ArgumentList.Add("-getProperty:AllowUnsafeBlocks");
                startInfo.ArgumentList.Add("-p:Configuration=Release");
                startInfo.ArgumentList.Add("-p:DesignTimeBuild=true");
        }

        public static List<string> ReadItemFullPaths(JsonElement itemsElement, string itemName)
        {
                var paths = new List<string>();
                if (!itemsElement.TryGetProperty(itemName, out JsonElement array))
                {
                        return paths;
                }

                foreach (JsonElement element in array.EnumerateArray())
                {
                        if (element.TryGetProperty("FullPath", out JsonElement fullPathElement))
                        {
                                string? fullPath = fullPathElement.GetString();
                                if (!string.IsNullOrWhiteSpace(fullPath))
                                {
                                        paths.Add(Path.GetFullPath(fullPath));
                                }
                        }
                }

                return paths.Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
        }

        public static List<ReferenceItemInfo> ReadReferenceItems(JsonElement itemsElement)
        {
                var byPath = new Dictionary<string, ReferenceItemInfo>(StringComparer.Ordinal);
                if (!itemsElement.TryGetProperty("ReferencePath", out JsonElement array))
                {
                        return new List<ReferenceItemInfo>();
                }

                foreach (JsonElement element in array.EnumerateArray())
                {
                        if (!element.TryGetProperty("FullPath", out JsonElement fullPathElement))
                        {
                                continue;
                        }

                        string? fullPath = fullPathElement.GetString();
                        if (string.IsNullOrWhiteSpace(fullPath))
                        {
                                continue;
                        }

                        string normalizedPath = Path.GetFullPath(fullPath);
                        string? sourceProject = TryReadSourceProjectFile(element);
                        if (!byPath.TryGetValue(normalizedPath, out ReferenceItemInfo? existing)
                                || (existing.SourceProjectFile is null && sourceProject is not null))
                        {
                                byPath[normalizedPath] = new ReferenceItemInfo(normalizedPath, sourceProject);
                        }
                }

                return byPath.Values.OrderBy(item => item.FullPath, StringComparer.Ordinal).ToList();
        }

        public static string? TryReadSourceProjectFile(JsonElement referenceElement)
        {
                if (!referenceElement.TryGetProperty("ReferenceSourceTarget", out JsonElement targetElement))
                {
                        return null;
                }

                if (!string.Equals(targetElement.GetString(), "ProjectReference", StringComparison.OrdinalIgnoreCase))
                {
                        return null;
                }

                if (!referenceElement.TryGetProperty("MSBuildSourceProjectFile", out JsonElement sourceElement))
                {
                        return null;
                }

                string? sourceProject = sourceElement.GetString();
                return string.IsNullOrWhiteSpace(sourceProject) ? null : Path.GetFullPath(sourceProject);
        }

        public static string ReadProperty(JsonElement propertiesElement, string propertyName, string fallback)
        {
                if (!propertiesElement.TryGetProperty(propertyName, out JsonElement value))
                {
                        return fallback;
                }

                string? text = value.GetString();
                return string.IsNullOrWhiteSpace(text) ? fallback : text.Trim();
        }

        public static List<string> ParseSemicolonList(string raw)
        {
                var result = new List<string>();
                if (string.IsNullOrWhiteSpace(raw))
                {
                        return result;
                }

                string[] parts = raw.Split(ListSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                foreach (string part in parts)
                {
                        if (part.Length > 0)
                        {
                                result.Add(part);
                        }
                }

                return result.Distinct(StringComparer.Ordinal).ToList();
        }

        public static List<string> ResolveReferencePaths(List<string> rawPaths, string? replacedReferenceFileName)
        {
                var resolved = new List<string>(rawPaths.Count);
                foreach (string path in rawPaths)
                {
                        resolved.Add(ResolveSingleReferencePath(path, replacedReferenceFileName));
                }

                return resolved;
        }

        public static List<string> ResolveAndEnsureReferencePaths(
                List<ReferenceItemInfo> rawItems,
                string? replacedReferenceFileName,
                Func<string, bool>? projectBuilder = null
        )
        {
                ArgumentNullException.ThrowIfNull(rawItems);

                List<string> missingProjects = CollectMissingSourceProjects(rawItems, replacedReferenceFileName);
                if (missingProjects.Count > 0)
                {
                        Func<string, bool> builder = projectBuilder ?? BuildReferencedProject;
                        foreach (string projectFile in missingProjects)
                        {
                                _ = builder(projectFile);
                        }
                }

                var resolved = new List<string>(rawItems.Count);
                foreach (ReferenceItemInfo item in rawItems)
                {
                        resolved.Add(ResolveSingleReferencePath(item.FullPath, replacedReferenceFileName));
                }

                return resolved.Distinct(StringComparer.Ordinal).OrderBy(path => path, StringComparer.Ordinal).ToList();
        }

        public static List<string> CollectMissingSourceProjects(
                List<ReferenceItemInfo> rawItems,
                string? replacedReferenceFileName
        )
        {
                var missingProjects = new HashSet<string>(StringComparer.Ordinal);
                foreach (ReferenceItemInfo item in rawItems)
                {
                        if (IsReplacedReference(item.FullPath, replacedReferenceFileName))
                        {
                                continue;
                        }

                        string resolvedPath = ResolveSingleReferencePath(item.FullPath, replacedReferenceFileName);
                        if (File.Exists(resolvedPath))
                        {
                                continue;
                        }

                        if (!string.IsNullOrWhiteSpace(item.SourceProjectFile) && File.Exists(item.SourceProjectFile))
                        {
                                missingProjects.Add(item.SourceProjectFile);
                        }
                }

                return missingProjects.OrderBy(path => path, StringComparer.Ordinal).ToList();
        }

        public static bool BuildReferencedProject(string projectPath)
        {
                ArgumentException.ThrowIfNullOrWhiteSpace(projectPath);

                string fullProjectPath = Path.GetFullPath(projectPath);
                string? projectDir = Path.GetDirectoryName(fullProjectPath);
                bool hasAssets = !string.IsNullOrWhiteSpace(projectDir)
                        && File.Exists(Path.Combine(projectDir, "obj", "project.assets.json"));

                var startInfo = new ProcessStartInfo
                {
                        FileName = "dotnet",
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                };
                startInfo.ArgumentList.Add("build");
                startInfo.ArgumentList.Add(fullProjectPath);
                startInfo.ArgumentList.Add("-c");
                startInfo.ArgumentList.Add("Release");
                startInfo.ArgumentList.Add("--nologo");
                startInfo.ArgumentList.Add("-v");
                startInfo.ArgumentList.Add("quiet");
                if (hasAssets)
                {
                        startInfo.ArgumentList.Add("--no-restore");
                }

                using Process? process = Process.Start(startInfo);
                if (process is null)
                {
                        return false;
                }

                var stdoutTask = process.StandardOutput.ReadToEndAsync();
                var stderrTask = process.StandardError.ReadToEndAsync();
                process.WaitForExit();
                _ = stdoutTask.GetAwaiter().GetResult();
                _ = stderrTask.GetAwaiter().GetResult();
                return process.ExitCode == 0;
        }

        public static string ResolveSingleReferencePath(string path, string? replacedReferenceFileName)
        {
                if (File.Exists(path) || IsReplacedReference(path, replacedReferenceFileName))
                {
                        return path;
                }

                string? swapped = TrySwapBuildConfiguration(path);
                if (swapped is not null && File.Exists(swapped))
                {
                        return swapped;
                }

                return path;
        }

        public static string? TrySwapBuildConfiguration(string path)
        {
                string normalized = path.Replace('\\', '/');
                if (normalized.Contains("/bin/Release/", StringComparison.Ordinal))
                {
                        return Path.GetFullPath(normalized.Replace("/bin/Release/", "/bin/Debug/", StringComparison.Ordinal));
                }

                if (normalized.Contains("/bin/Debug/", StringComparison.Ordinal))
                {
                        return Path.GetFullPath(normalized.Replace("/bin/Debug/", "/bin/Release/", StringComparison.Ordinal));
                }

                return null;
        }

        public static bool IsReplacedReference(string path, string? replacedReferenceFileName)
        {
                if (string.IsNullOrWhiteSpace(replacedReferenceFileName))
                {
                        return false;
                }

                return string.Equals(Path.GetFileName(path), replacedReferenceFileName, StringComparison.OrdinalIgnoreCase);
        }

        public static long GetLastWriteTicksOrZero(string path)
        {
                return File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0L;
        }

        public static void SaveCache(string cachePath, ProjectMetadata metadata)
        {
                try
                {
                        string? directory = Path.GetDirectoryName(cachePath);
                        if (!string.IsNullOrWhiteSpace(directory))
                        {
                                Directory.CreateDirectory(directory);
                        }

                        string json = JsonSerializer.Serialize(metadata, JsonOptions);
                        File.WriteAllText(cachePath, json);
                }
                catch (IOException)
                {
                }
        }
}
