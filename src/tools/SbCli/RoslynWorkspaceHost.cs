#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace StarBreaker.Tools.SbCli;

public enum QueryScope
{
        Game,
        Tests,
        All,
}

public sealed record LoadedProject(string Name, CSharpCompilation Compilation);

public sealed record CachedMetadataReference(FileFingerprint Fingerprint, MetadataReference Reference);

public sealed partial class RoslynWorkspaceHost
{
        public const string GameProjectRelativePath = "src/game/StarBreaker.csproj";
        public const string TestsProjectRelativePath = "src/tests/StarBreaker.Tests.csproj";
        public const string GameAssemblyFileName = "StarBreaker.dll";

        public static readonly Lazy<IReadOnlyList<MetadataReference>> TrustedPlatformReferences = new(
                LoadTrustedPlatformReferences
        );

        public string RepoRoot { get; }
        public bool _isInMemory;
        public Dictionary<string, CachedMetadataReference> _referenceCache = new(StringComparer.Ordinal);
        public CSharpCompilation? _gameCompilation;
        public CSharpCompilation? _testsCompilation;
        public ProjectCompilationState? _gameState;
        public ProjectCompilationState? _testsState;
        public long Revision { get; set; } = 1;

        public RoslynWorkspaceHost(
                string repoRoot,
                bool isInMemory,
                CSharpCompilation? gameCompilation = null,
                CSharpCompilation? testsCompilation = null
        )
        {
                RepoRoot = NormalizeRootPath(repoRoot);
                _isInMemory = isInMemory;
                _gameCompilation = gameCompilation;
                _testsCompilation = testsCompilation;
        }

        public static RoslynWorkspaceHost CreateFromDisk(string? repoRoot = null)
        {
                string resolvedRoot = string.IsNullOrWhiteSpace(repoRoot)
                        ? ProjectMetadataLoader.FindRepoRoot()
                        : Path.GetFullPath(repoRoot);
                return new RoslynWorkspaceHost(resolvedRoot, isInMemory: false);
        }

        public static RoslynWorkspaceHost CreateFromSources(
                string repoRoot,
                IReadOnlyDictionary<string, string> gameSources,
                IReadOnlyDictionary<string, string>? testSources = null,
                IReadOnlyList<MetadataReference>? extraReferences = null
        )
        {
                ArgumentNullException.ThrowIfNull(gameSources);

                List<MetadataReference> references = CollectInMemoryReferences(extraReferences);
                CSharpCompilation gameCompilation = BuildInMemoryCompilation(
                        "StarBreaker",
                        gameSources,
                        references
                );

                CSharpCompilation? testCompilation = null;
                if (testSources is not null && testSources.Count > 0)
                {
                        var testReferences = new List<MetadataReference>(references)
                        {
                                gameCompilation.ToMetadataReference(),
                        };
                        testCompilation = BuildInMemoryCompilation(
                                "StarBreaker.Tests",
                                testSources,
                                testReferences
                        );
                }

                return new RoslynWorkspaceHost(
                        repoRoot,
                        isInMemory: true,
                        gameCompilation: gameCompilation,
                        testsCompilation: testCompilation
                );
        }

        public CSharpCompilation GetGameCompilation()
        {
                if (_gameCompilation is not null)
                {
                        return _gameCompilation;
                }

                ProjectMetadata metadata = ProjectMetadataLoader.LoadProjectMetadata(
                        RepoRoot,
                        GameProjectRelativePath,
                        "game"
                );
                _gameState = BuildProjectState(
                        metadata,
                        GameProjectRelativePath,
                        replacedReferenceFileName: null,
                        gameReferenceOverride: null
                );
                _gameCompilation = _gameState.Compilation;
                return _gameCompilation;
        }

        public CSharpCompilation? GetTestsCompilation()
        {
                if (_testsCompilation is not null || _isInMemory)
                {
                        return _testsCompilation;
                }

                string testsCsprojPath = Path.Combine(RepoRoot, TestsProjectRelativePath);
                if (!File.Exists(testsCsprojPath))
                {
                        return null;
                }

                CSharpCompilation gameCompilation = GetGameCompilation();
                MetadataReference gameReference = gameCompilation.ToMetadataReference();
                ProjectMetadata metadata = ProjectMetadataLoader.LoadProjectMetadata(
                        RepoRoot,
                        TestsProjectRelativePath,
                        "tests",
                        GameAssemblyFileName
                );
                _testsState = BuildProjectState(
                        metadata,
                        TestsProjectRelativePath,
                        GameAssemblyFileName,
                        gameReference
                );
                _testsCompilation = _testsState.Compilation;
                return _testsCompilation;
        }

        public IReadOnlyList<LoadedProject> GetAllProjects(QueryScope scope)
        {
                var projects = new List<LoadedProject>
                {
                        new("game", GetGameCompilation()),
                };

                if (scope != QueryScope.Game)
                {
                        CSharpCompilation? tests = GetTestsCompilation();
                        if (tests is not null)
                        {
                                projects.Add(new("tests", tests));
                        }
                }

                return projects;
        }

        public IReadOnlyList<LoadedProject> GetTargetProjects(QueryScope scope)
        {
                if (scope == QueryScope.Game)
                {
                        return new List<LoadedProject> { new("game", GetGameCompilation()) };
                }

                if (scope == QueryScope.Tests)
                {
                        CSharpCompilation? tests = GetTestsCompilation();
                        return tests is null
                                ? Array.Empty<LoadedProject>()
                                : new List<LoadedProject> { new("tests", tests) };
                }

                return GetAllProjects(QueryScope.All);
        }

        public string ToRepoRelativePath(string filePath)
        {
                if (string.IsNullOrWhiteSpace(filePath))
                {
                        return string.Empty;
                }

                string normalized = filePath.Replace('\\', '/');
                if (_isInMemory && !Path.IsPathRooted(filePath))
                {
                        return TrimLeadingDotSlash(normalized);
                }

                string fullPath = Path.GetFullPath(filePath);
                if (IsPathUnderRoot(fullPath, RepoRoot))
                {
                        return Path.GetRelativePath(RepoRoot, fullPath).Replace('\\', '/');
                }

                return normalized;
        }

        public bool IsWithinRepo(string filePath)
        {
                if (string.IsNullOrWhiteSpace(filePath))
                {
                        return false;
                }

                if (_isInMemory && !Path.IsPathRooted(filePath))
                {
                        return true;
                }

                return IsPathUnderRoot(Path.GetFullPath(filePath), RepoRoot);
        }

        public static CSharpCompilation BuildCompilationFromMetadata(
                ProjectMetadata metadata,
                Dictionary<string, CachedMetadataReference> referenceCache,
                MetadataReference? gameReferenceOverride
        )
        {
                var parseOptions = new CSharpParseOptions(
                        languageVersion: LanguageVersion.Latest,
                        documentationMode: DocumentationMode.None,
                        preprocessorSymbols: metadata.DefineConstants
                );

                var trees = new List<SyntaxTree>(metadata.CompileFiles.Count);
                foreach (string filePath in metadata.CompileFiles)
                {
                        string text = File.ReadAllText(filePath, Encoding.UTF8);
                        trees.Add(CSharpSyntaxTree.ParseText(text, parseOptions, path: filePath, encoding: Encoding.UTF8));
                }

                List<MetadataReference> references = BuildMetadataReferences(
                        metadata.ReferencePaths,
                        referenceCache,
                        gameReferenceOverride
                );
                CSharpCompilationOptions options = BuildCompilationOptions(metadata);

                return CSharpCompilation.Create(
                        assemblyName: metadata.ProjectName == "game" ? "StarBreaker" : "StarBreaker.Tests",
                        syntaxTrees: trees,
                        references: references,
                        options: options
                );
        }

        public static List<MetadataReference> BuildMetadataReferences(
                List<string> referencePaths,
                Dictionary<string, CachedMetadataReference> referenceCache,
                MetadataReference? gameReferenceOverride
        )
        {
                var references = new List<MetadataReference>(referencePaths.Count);
                bool replacedGame = false;
                foreach (string path in referencePaths)
                {
                        if (gameReferenceOverride is not null && ProjectMetadataLoader.IsReplacedReference(path, GameAssemblyFileName))
                        {
                                references.Add(gameReferenceOverride);
                                replacedGame = true;
                                continue;
                        }

                        if (File.Exists(path))
                        {
                                references.Add(GetOrCreateMetadataReference(path, referenceCache));
                        }
                }

                if (gameReferenceOverride is not null && !replacedGame)
                {
                        references.Add(gameReferenceOverride);
                }

                return references;
        }

        public static MetadataReference GetOrCreateMetadataReference(
                string path,
                Dictionary<string, CachedMetadataReference> referenceCache
        )
        {
                FileFingerprint current = GetFileFingerprint(path);
                if (!referenceCache.TryGetValue(path, out CachedMetadataReference? cached)
                        || cached.Fingerprint != current)
                {
                        using FileStream stream = File.OpenRead(path);
                        MetadataReference reference = MetadataReference.CreateFromStream(stream, filePath: path);
                        cached = new CachedMetadataReference(current, reference);
                        referenceCache[path] = cached;
                }

                return cached.Reference;
        }

        public static CSharpCompilationOptions BuildCompilationOptions(ProjectMetadata metadata)
        {
                OutputKind outputKind = string.Equals(metadata.OutputType, "Exe", StringComparison.OrdinalIgnoreCase)
                        ? OutputKind.ConsoleApplication
                        : OutputKind.DynamicallyLinkedLibrary;
                NullableContextOptions nullable = string.Equals(metadata.Nullable, "enable", StringComparison.OrdinalIgnoreCase)
                        ? NullableContextOptions.Enable
                        : NullableContextOptions.Disable;

                return new CSharpCompilationOptions(
                        outputKind: outputKind,
                        allowUnsafe: metadata.AllowUnsafeBlocks,
                        nullableContextOptions: nullable,
                        specificDiagnosticOptions: BuildDiagnosticOptions(metadata.NoWarn)
                );
        }

        public static Dictionary<string, ReportDiagnostic> BuildDiagnosticOptions(IReadOnlyList<string> noWarnIds)
        {
                var map = new Dictionary<string, ReportDiagnostic>(StringComparer.Ordinal);
                foreach (string rawId in noWarnIds)
                {
                        string normalized = NormalizeDiagnosticId(rawId);
                        if (normalized.Length > 0)
                        {
                                map[normalized] = ReportDiagnostic.Suppress;
                        }
                }

                return map;
        }

        public static string NormalizeDiagnosticId(string rawId)
        {
                string trimmed = rawId.Trim();
                if (trimmed.Length == 0)
                {
                        return string.Empty;
                }

                return trimmed.All(char.IsAsciiDigit) ? "CS" + trimmed : trimmed;
        }

        public static CSharpCompilation BuildInMemoryCompilation(
                string assemblyName,
                IReadOnlyDictionary<string, string> sources,
                IReadOnlyList<MetadataReference> references
        )
        {
                var parseOptions = new CSharpParseOptions(
                        languageVersion: LanguageVersion.Latest,
                        documentationMode: DocumentationMode.None
                );
                var trees = new List<SyntaxTree>(sources.Count);
                foreach (KeyValuePair<string, string> entry in sources.OrderBy(kv => kv.Key, StringComparer.Ordinal))
                {
                        trees.Add(CSharpSyntaxTree.ParseText(entry.Value, parseOptions, path: entry.Key, encoding: Encoding.UTF8));
                }

                var options = new CSharpCompilationOptions(
                        outputKind: OutputKind.DynamicallyLinkedLibrary,
                        nullableContextOptions: NullableContextOptions.Enable
                );
                return CSharpCompilation.Create(assemblyName, trees, references, options);
        }

        public static List<MetadataReference> CollectInMemoryReferences(IReadOnlyList<MetadataReference>? extraReferences)
        {
                var references = new List<MetadataReference>(TrustedPlatformReferences.Value);
                if (extraReferences is not null)
                {
                        references.AddRange(extraReferences);
                }

                return references;
        }

        public static IReadOnlyList<MetadataReference> LoadTrustedPlatformReferences()
        {
                var references = new List<MetadataReference>();
                if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is not string tpa)
                {
                        return references;
                }

                foreach (string path in tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                {
                        if (File.Exists(path) && IsCoreRuntimeAssembly(Path.GetFileName(path)))
                        {
                                references.Add(MetadataReference.CreateFromFile(path));
                        }
                }

                return references;
        }

        public static bool IsCoreRuntimeAssembly(string fileName)
        {
                return fileName.StartsWith("System.", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(fileName, "mscorlib.dll", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(fileName, "netstandard.dll", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(fileName, "Microsoft.CSharp.dll", StringComparison.OrdinalIgnoreCase);
        }

        public static string NormalizeRootPath(string repoRoot)
        {
                if (string.IsNullOrWhiteSpace(repoRoot))
                {
                        return string.Empty;
                }

                return Path.GetFullPath(repoRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        public static bool IsPathUnderRoot(string fullPath, string rootPath)
        {
                if (string.IsNullOrWhiteSpace(rootPath))
                {
                        return false;
                }

                string prefix = rootPath + Path.DirectorySeparatorChar;
                StringComparison comparison = OperatingSystem.IsWindows()
                        ? StringComparison.OrdinalIgnoreCase
                        : StringComparison.Ordinal;
                return string.Equals(fullPath, rootPath, comparison)
                        || fullPath.StartsWith(prefix, comparison);
        }

        public static string TrimLeadingDotSlash(string normalizedPath)
        {
                return normalizedPath.StartsWith("./", StringComparison.Ordinal)
                        ? normalizedPath[2..]
                        : normalizedPath;
        }
}
