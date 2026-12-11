#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace StarBreaker.Tools.SbCli;

public readonly record struct FileFingerprint(long LastWriteUtcTicks, long Length);

public sealed record FileTreeSnapshot(long LastWriteUtcTicks, long Length, SyntaxTree Tree);

public sealed class ProjectCompilationState
{
        public string ProjectName { get; }
        public string RelativeCsprojPath { get; }
        public string? ReplacedReferenceFileName { get; }
        public string CsprojPath { get; }
        public string ProjectDirectory { get; }
        public string AssetsPath { get; }
        public ProjectMetadata Metadata { get; set; }
        public CSharpParseOptions ParseOptions { get; set; }
        public CSharpCompilation Compilation { get; set; }
        public Dictionary<string, FileTreeSnapshot> FileSnapshots { get; set; }
        public MetadataReference? GameReferenceUsed { get; set; }
        public Dictionary<string, FileFingerprint> ReferenceFingerprints { get; set; }

        public ProjectCompilationState(
                ProjectMetadata metadata,
                string relativeCsprojPath,
                string? replacedReferenceFileName,
                CSharpParseOptions parseOptions,
                CSharpCompilation compilation,
                Dictionary<string, FileTreeSnapshot> fileSnapshots,
                MetadataReference? gameReferenceUsed
        )
        {
                ProjectName = metadata.ProjectName;
                RelativeCsprojPath = relativeCsprojPath;
                ReplacedReferenceFileName = replacedReferenceFileName;
                CsprojPath = metadata.ProjectPath;
                ProjectDirectory = Path.GetDirectoryName(metadata.ProjectPath) ?? string.Empty;
                AssetsPath = Path.Combine(ProjectDirectory, "obj", "project.assets.json");
                Metadata = metadata;
                ParseOptions = parseOptions;
                Compilation = compilation;
                FileSnapshots = fileSnapshots;
                GameReferenceUsed = gameReferenceUsed;
                ReferenceFingerprints = RoslynWorkspaceHost.CaptureReferenceFingerprints(
                        metadata.ReferencePaths,
                        replacedReferenceFileName
                );
        }
}

public sealed partial class RoslynWorkspaceHost
{
        public void WarmUp()
        {
                if (_isInMemory)
                {
                        return;
                }

                string gameCsproj = Path.Combine(RepoRoot, GameProjectRelativePath);
                if (!File.Exists(gameCsproj))
                {
                        return;
                }

                _ = GetGameCompilation();
                _ = GetTestsCompilation();
        }

        public int GetLoadedSyntaxTreeCount()
        {
                int count = _gameCompilation?.SyntaxTrees.Length ?? 0;
                count += _testsCompilation?.SyntaxTrees.Length ?? 0;
                return count;
        }

        public bool RefreshFromDisk(IReadOnlyCollection<string>? forceRefreshPaths = null)
        {
                if (_isInMemory)
                {
                        return false;
                }

                HashSet<string>? forcedSet = BuildNormalizedPathSet(forceRefreshPaths);
                bool gameChanged = RefreshGameState(forcedSet);
                bool testsChanged = RefreshTestsState(forcedSet, gameChanged);
                if (gameChanged || testsChanged)
                {
                        ++Revision;
                        return true;
                }

                return false;
        }

        public bool RefreshGameState(HashSet<string>? forcedSet)
        {
                if (_gameState is null)
                {
                        return false;
                }

                bool changed = RefreshProjectState(_gameState, forcedSet, gameReferenceOverride: null);
                _gameCompilation = _gameState.Compilation;
                return changed;
        }

        public bool RefreshTestsState(HashSet<string>? forcedSet, bool gameChanged)
        {
                if (_testsState is null)
                {
                        return false;
                }

                MetadataReference? newGameRef = gameChanged && _gameCompilation is not null
                        ? _gameCompilation.ToMetadataReference()
                        : null;
                bool changed = RefreshProjectState(_testsState, forcedSet, newGameRef);
                _testsCompilation = _testsState.Compilation;
                return changed;
        }

        public Dictionary<string, FileFingerprint> CaptureWorkspaceFingerprint()
        {
                var map = new Dictionary<string, FileFingerprint>(StringComparer.Ordinal);
                if (_isInMemory)
                {
                        return map;
                }

                if (_gameState is not null)
                {
                        CaptureProjectStateFingerprint(_gameState, map);
                }
                else
                {
                        CaptureProjectPathFingerprint(GameProjectRelativePath, map);
                }

                if (_testsState is not null)
                {
                        CaptureProjectStateFingerprint(_testsState, map);
                }
                else
                {
                        CaptureProjectPathFingerprint(TestsProjectRelativePath, map);
                }

                return map;
        }

        public void CaptureProjectPathFingerprint(string relativeCsprojPath, Dictionary<string, FileFingerprint> map)
        {
                string csprojPath = Path.GetFullPath(Path.Combine(RepoRoot, relativeCsprojPath));
                if (!File.Exists(csprojPath))
                {
                        return;
                }

                string projectDir = Path.GetDirectoryName(csprojPath) ?? RepoRoot;
                string assetsPath = Path.Combine(projectDir, "obj", "project.assets.json");
                CaptureProjectFilesFingerprint(csprojPath, assetsPath, projectDir, map);
        }

        public static void CaptureProjectStateFingerprint(
                ProjectCompilationState state,
                Dictionary<string, FileFingerprint> map
        )
        {
                CaptureProjectFilesFingerprint(state.CsprojPath, state.AssetsPath, state.ProjectDirectory, map);
                foreach (string referencePath in state.ReferenceFingerprints.Keys)
                {
                        map[referencePath] = GetFileFingerprint(referencePath);
                }
        }

        public static void CaptureProjectFilesFingerprint(
                string csprojPath,
                string assetsPath,
                string projectDirectory,
                Dictionary<string, FileFingerprint> map
        )
        {
                map[csprojPath] = GetFileFingerprint(csprojPath);
                map[assetsPath] = GetFileFingerprint(assetsPath);
                foreach (string filePath in ProjectMetadataLoader.EnumerateProjectCsFiles(projectDirectory))
                {
                        map[filePath] = GetFileFingerprint(filePath);
                }
        }

        public static bool AreWorkspaceFingerprintsEqual(
                IReadOnlyDictionary<string, FileFingerprint> left,
                IReadOnlyDictionary<string, FileFingerprint> right
        )
        {
                ArgumentNullException.ThrowIfNull(left);
                ArgumentNullException.ThrowIfNull(right);

                if (left.Count != right.Count)
                {
                        return false;
                }

                foreach (KeyValuePair<string, FileFingerprint> pair in left)
                {
                        if (!right.TryGetValue(pair.Key, out FileFingerprint other) || other != pair.Value)
                        {
                                return false;
                        }
                }

                return true;
        }

        public ProjectCompilationState BuildProjectState(
                ProjectMetadata metadata,
                string relativeCsprojPath,
                string? replacedReferenceFileName,
                MetadataReference? gameReferenceOverride
        )
        {
                var parseOptions = new CSharpParseOptions(
                        languageVersion: LanguageVersion.Latest,
                        documentationMode: DocumentationMode.None,
                        preprocessorSymbols: metadata.DefineConstants
                );

                var snapshots = new Dictionary<string, FileTreeSnapshot>(metadata.CompileFiles.Count, StringComparer.Ordinal);
                var trees = new List<SyntaxTree>(metadata.CompileFiles.Count);
                foreach (string filePath in metadata.CompileFiles)
                {
                        FileTreeSnapshot snapshot = ParseFileSnapshot(filePath, parseOptions);
                        snapshots[filePath] = snapshot;
                        trees.Add(snapshot.Tree);
                }

                List<MetadataReference> references = BuildMetadataReferences(
                        metadata.ReferencePaths,
                        _referenceCache,
                        gameReferenceOverride
                );
                CSharpCompilationOptions options = BuildCompilationOptions(metadata);
                CSharpCompilation compilation = CSharpCompilation.Create(
                        assemblyName: metadata.ProjectName == "game" ? "StarBreaker" : "StarBreaker.Tests",
                        syntaxTrees: trees,
                        references: references,
                        options: options
                );

                return new ProjectCompilationState(
                        metadata,
                        relativeCsprojPath,
                        replacedReferenceFileName,
                        parseOptions,
                        compilation,
                        snapshots,
                        gameReferenceOverride
                );
        }

        public bool RefreshProjectState(
                ProjectCompilationState state,
                HashSet<string>? forcedSet,
                MetadataReference? gameReferenceOverride
        )
        {
                if (!IsMetadataFingerprintCurrent(state))
                {
                        RebuildProjectState(state, gameReferenceOverride);
                        return true;
                }

                List<string> desiredFiles = ComputeDesiredCompileFiles(state);
                bool treeChanged = ApplyIncrementalTreeDiff(state, desiredFiles, forcedSet);
                bool refChanged = ApplyGameReferenceUpdate(state, gameReferenceOverride);
                return treeChanged || refChanged;
        }

        public void RebuildProjectState(ProjectCompilationState state, MetadataReference? gameReferenceOverride)
        {
                ProjectMetadata metadata = ProjectMetadataLoader.LoadProjectMetadata(
                        RepoRoot,
                        state.RelativeCsprojPath,
                        state.ProjectName,
                        state.ReplacedReferenceFileName
                );
                MetadataReference? effectiveGameRef = state.ProjectName == "tests"
                        ? (_gameCompilation?.ToMetadataReference() ?? gameReferenceOverride)
                        : null;
                ProjectCompilationState rebuilt = BuildProjectState(
                        metadata,
                        state.RelativeCsprojPath,
                        state.ReplacedReferenceFileName,
                        effectiveGameRef
                );
                state.Metadata = rebuilt.Metadata;
                state.ParseOptions = rebuilt.ParseOptions;
                state.Compilation = rebuilt.Compilation;
                state.FileSnapshots = rebuilt.FileSnapshots;
                state.GameReferenceUsed = rebuilt.GameReferenceUsed;
                state.ReferenceFingerprints = rebuilt.ReferenceFingerprints;
        }

        public static bool ApplyIncrementalTreeDiff(
                ProjectCompilationState state,
                List<string> desiredFiles,
                HashSet<string>? forcedSet
        )
        {
                var desiredSet = new HashSet<string>(desiredFiles, StringComparer.Ordinal);
                bool removed = RemoveDeletedTrees(state, desiredSet);
                bool replaced = ReplaceChangedTrees(state, desiredFiles, forcedSet);
                bool added = AddNewTrees(state, desiredFiles);
                return removed || replaced || added;
        }

        public static bool RemoveDeletedTrees(ProjectCompilationState state, HashSet<string> desiredSet)
        {
                var toRemovePaths = new List<string>();
                var toRemoveTrees = new List<SyntaxTree>();
                foreach (KeyValuePair<string, FileTreeSnapshot> entry in state.FileSnapshots)
                {
                        if (!desiredSet.Contains(entry.Key))
                        {
                                toRemovePaths.Add(entry.Key);
                                toRemoveTrees.Add(entry.Value.Tree);
                        }
                }

                if (toRemoveTrees.Count == 0)
                {
                        return false;
                }

                state.Compilation = state.Compilation.RemoveSyntaxTrees(toRemoveTrees);
                foreach (string path in toRemovePaths)
                {
                        state.FileSnapshots.Remove(path);
                }

                return true;
        }

        public static bool AddNewTrees(ProjectCompilationState state, List<string> desiredFiles)
        {
                var addedTrees = new List<SyntaxTree>();
                foreach (string path in desiredFiles)
                {
                        if (state.FileSnapshots.ContainsKey(path))
                        {
                                continue;
                        }

                        FileTreeSnapshot snapshot = ParseFileSnapshot(path, state.ParseOptions);
                        state.FileSnapshots[path] = snapshot;
                        addedTrees.Add(snapshot.Tree);
                }

                if (addedTrees.Count == 0)
                {
                        return false;
                }

                state.Compilation = state.Compilation.AddSyntaxTrees(addedTrees);
                return true;
        }

        public static bool ReplaceChangedTrees(
                ProjectCompilationState state,
                List<string> desiredFiles,
                HashSet<string>? forcedSet
        )
        {
                bool changed = false;
                foreach (string path in desiredFiles)
                {
                        if (!state.FileSnapshots.TryGetValue(path, out FileTreeSnapshot? existing))
                        {
                                continue;
                        }

                        if (!NeedsTreeReparse(path, existing, forcedSet))
                        {
                                continue;
                        }

                        FileTreeSnapshot updated = ParseFileSnapshot(path, state.ParseOptions);
                        state.Compilation = state.Compilation.ReplaceSyntaxTree(existing.Tree, updated.Tree);
                        state.FileSnapshots[path] = updated;
                        changed = true;
                }

                return changed;
        }

        public static bool NeedsTreeReparse(string path, FileTreeSnapshot existing, HashSet<string>? forcedSet)
        {
                if (forcedSet is not null && forcedSet.Contains(path))
                {
                        return true;
                }

                FileFingerprint current = GetFileFingerprint(path);
                return current.LastWriteUtcTicks != existing.LastWriteUtcTicks || current.Length != existing.Length;
        }

        public static bool ApplyGameReferenceUpdate(
                ProjectCompilationState state,
                MetadataReference? newGameReference
        )
        {
                if (newGameReference is null)
                {
                        return false;
                }

                state.Compilation = state.GameReferenceUsed is not null
                        ? state.Compilation.ReplaceReference(state.GameReferenceUsed, newGameReference)
                        : state.Compilation.AddReferences(newGameReference);
                state.GameReferenceUsed = newGameReference;
                return true;
        }

        public static bool IsMetadataFingerprintCurrent(ProjectCompilationState state)
        {
                long csprojTicks = ProjectMetadataLoader.GetLastWriteTicksOrZero(state.CsprojPath);
                long assetsTicks = ProjectMetadataLoader.GetLastWriteTicksOrZero(state.AssetsPath);
                return csprojTicks == state.Metadata.CsprojLastWriteUtcTicks
                        && assetsTicks == state.Metadata.AssetsLastWriteUtcTicks
                        && AreReferenceFingerprintsCurrent(state);
        }

        public static Dictionary<string, FileFingerprint> CaptureReferenceFingerprints(
                IReadOnlyList<string> referencePaths,
                string? replacedReferenceFileName
        )
        {
                var fingerprints = new Dictionary<string, FileFingerprint>(StringComparer.Ordinal);
                foreach (string path in referencePaths)
                {
                        if (ProjectMetadataLoader.IsReplacedReference(path, replacedReferenceFileName))
                        {
                                continue;
                        }

                        fingerprints[path] = GetFileFingerprint(path);
                }

                return fingerprints;
        }

        public static bool AreReferenceFingerprintsCurrent(ProjectCompilationState state)
        {
                foreach (KeyValuePair<string, FileFingerprint> pair in state.ReferenceFingerprints)
                {
                        if (GetFileFingerprint(pair.Key) != pair.Value)
                        {
                                return false;
                        }
                }

                return true;
        }

        public static List<string> ComputeDesiredCompileFiles(ProjectCompilationState state)
        {
                List<string> currentScanned = ProjectMetadataLoader.EnumerateProjectCsFiles(state.ProjectDirectory);
                var oldScanned = new HashSet<string>(state.Metadata.ScannedProjectFiles, StringComparer.Ordinal);
                var desired = new List<string>(currentScanned);

                foreach (string existing in state.Metadata.CompileFiles)
                {
                        if (!oldScanned.Contains(existing) && File.Exists(existing))
                        {
                                desired.Add(existing);
                        }
                }

                return desired.Distinct(StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal).ToList();
        }

        public static FileTreeSnapshot ParseFileSnapshot(string filePath, CSharpParseOptions parseOptions)
        {
                FileFingerprint fingerprint = GetFileFingerprint(filePath);
                string text = File.ReadAllText(filePath, Encoding.UTF8);
                SyntaxTree tree = CSharpSyntaxTree.ParseText(text, parseOptions, path: filePath, encoding: Encoding.UTF8);
                return new FileTreeSnapshot(fingerprint.LastWriteUtcTicks, fingerprint.Length, tree);
        }

        public static FileFingerprint GetFileFingerprint(string filePath)
        {
                var info = new FileInfo(filePath);
                if (!info.Exists)
                {
                        return default;
                }

                return new FileFingerprint(info.LastWriteTimeUtc.Ticks, info.Length);
        }

        public static HashSet<string>? BuildNormalizedPathSet(IReadOnlyCollection<string>? paths)
        {
                if (paths is null || paths.Count == 0)
                {
                        return null;
                }

                var set = new HashSet<string>(StringComparer.Ordinal);
                foreach (string path in paths)
                {
                        if (!string.IsNullOrWhiteSpace(path))
                        {
                                set.Add(Path.GetFullPath(path));
                        }
                }

                return set;
        }
}
