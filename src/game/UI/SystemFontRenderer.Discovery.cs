#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using StarBreaker.Assets;

namespace StarBreaker.UI;

public sealed partial class SystemFontRenderer
{
        public static readonly string[] LocalFontFilenames =
        {
                "font.ttf",
                "font.ttc",
                "font.otf",
        };

        public static readonly string[] LocalFontExtensions =
        {
                ".ttf",
                ".ttc",
                ".otf",
        };

        public static readonly string[] DefaultSystemFontCandidates =
        {
                "/usr/share/fonts/truetype/droid/DroidSansFallbackFull.ttf",
                "/usr/share/fonts/truetype/wqy/wqy-microhei.ttc",
                "/usr/share/fonts/truetype/wqy/wqy-zenhei.ttc",
                "/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc",
                "/usr/share/fonts/opentype/noto/NotoSansCJK-Medium.ttc",
                "/usr/share/fonts/opentype/noto/NotoSansCJK-Bold.ttc",
                "/usr/share/fonts/noto-cjk/NotoSansCJK-Regular.ttc",
                "/usr/share/fonts/truetype/arphic/uming.ttc",
                "/usr/share/fonts/truetype/noto/NotoSans-Regular.ttf",
                "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
                "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf",
                "/usr/share/fonts/truetype/liberation/LiberationSans-Regular.ttf",
                "/usr/share/fonts/TTF/DejaVuSans.ttf",
                @"C:\Windows\Fonts\msyh.ttc",
                @"C:\Windows\Fonts\msyhbd.ttc",
                @"C:\Windows\Fonts\segoeui.ttf",
                @"C:\Windows\Fonts\arial.ttf",
                "/System/Library/Fonts/PingFang.ttc",
                "/System/Library/Fonts/Helvetica.ttc",
        };

        public static List<LoadedFontEntry> SelectStartupFonts(
                string? baseDir = null,
                Func<string, bool>? fileExists = null,
                IEnumerable<string>? extraCandidates = null,
                Func<string, byte[]>? readAllBytes = null
        )
        {
                Func<string, bool> exists = fileExists ?? File.Exists;
                var seenPaths = new HashSet<string>(StringComparer.Ordinal);
                var selectedLocal = new List<LoadedFontEntry>();
                var hasAscii = false;
                var hasCjk = false;

                AddNeededCandidates(
                        EnumerateLocalOverrideCandidates(baseDir),
                        exists,
                        readAllBytes,
                        seenPaths,
                        selectedLocal,
                        ref hasAscii,
                        ref hasCjk,
                        deferTtcForAscii: false
                );

                List<LoadedFontEntry> selectedSystem = CollectSystemFallbackEntries(
                        extraCandidates,
                        exists,
                        readAllBytes,
                        seenPaths,
                        ref hasAscii,
                        ref hasCjk
                );

                return MergeOrderedFonts(selectedLocal, selectedSystem);
        }

        public static List<LoadedFontEntry> CollectSystemFallbackEntries(
                IEnumerable<string>? extraCandidates,
                Func<string, bool> exists,
                Func<string, byte[]>? readAllBytes,
                HashSet<string> seenPaths,
                ref bool hasAscii,
                ref bool hasCjk
        )
        {
                var selectedSystem = new List<LoadedFontEntry>();
                if (hasAscii && hasCjk)
                        return selectedSystem;

                IEnumerable<string> fallbackCandidates = EnumerateSystemAndExtraCandidates(extraCandidates);

                AddNeededCandidates(
                        fallbackCandidates,
                        exists,
                        readAllBytes,
                        seenPaths,
                        selectedSystem,
                        ref hasAscii,
                        ref hasCjk,
                        deferTtcForAscii: true
                );

                if (!hasAscii)
                {
                        AddNeededCandidates(
                                fallbackCandidates,
                                exists,
                                readAllBytes,
                                seenPaths,
                                selectedSystem,
                                ref hasAscii,
                                ref hasCjk,
                                deferTtcForAscii: false
                        );
                }

                return selectedSystem;
        }

        public static IEnumerable<string> EnumerateSystemAndExtraCandidates(
                IEnumerable<string>? extraCandidates
        )
        {
                return extraCandidates is not null
                        ? extraCandidates.Concat(DefaultSystemFontCandidates)
                        : DefaultSystemFontCandidates;
        }

        public static List<LoadedFontEntry> MergeOrderedFonts(
                List<LoadedFontEntry> localEntries,
                List<LoadedFontEntry> systemEntries
        )
        {
                var merged = new List<LoadedFontEntry>(localEntries.Count + systemEntries.Count);
                merged.AddRange(localEntries);

                foreach (LoadedFontEntry entry in systemEntries)
                {
                        if (entry.SupportsAscii)
                                merged.Add(entry);
                }

                foreach (LoadedFontEntry entry in systemEntries)
                {
                        if (!entry.SupportsAscii)
                                merged.Add(entry);
                }

                return merged;
        }

        public static void AddNeededCandidates(
                IEnumerable<string> candidates,
                Func<string, bool> exists,
                Func<string, byte[]>? readAllBytes,
                HashSet<string> seenPaths,
                List<LoadedFontEntry> selected,
                ref bool hasAscii,
                ref bool hasCjk,
                bool deferTtcForAscii
        )
        {
                foreach (string candidate in candidates)
                {
                        if (hasAscii && hasCjk)
                                break;

                        if (
                                IsDeferredTtcCandidate(candidate, deferTtcForAscii, hasAscii, hasCjk)
                                || ShouldSkipCandidate(candidate, exists, seenPaths)
                        )
                        {
                                continue;
                        }

                        if (TryLoadFontEntry(candidate, readAllBytes) is not LoadedFontEntry loaded)
                                continue;

                        if (!NeedsEntryContribution(selected, loaded, hasAscii, hasCjk))
                                continue;

                        selected.Add(loaded);
                        hasAscii |= loaded.SupportsAscii;
                        hasCjk |= loaded.SupportsCjk;
                }
        }

        public static bool IsDeferredTtcCandidate(
                string candidate,
                bool deferTtcForAscii,
                bool hasAscii,
                bool hasCjk
        )
        {
                return deferTtcForAscii
                        && hasCjk
                        && !hasAscii
                        && candidate.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase);
        }

        public static bool ShouldSkipCandidate(
                string candidate,
                Func<string, bool> exists,
                HashSet<string> seenPaths
        )
        {
                if (string.IsNullOrWhiteSpace(candidate))
                        return true;

                if (!exists(candidate))
                        return true;

                return !seenPaths.Add(candidate);
        }

        public static bool NeedsEntryContribution(
                IReadOnlyList<LoadedFontEntry> selected,
                LoadedFontEntry loaded,
                bool hasAscii,
                bool hasCjk
        )
        {
                return selected.Count == 0
                        || (!hasAscii && loaded.SupportsAscii)
                        || (!hasCjk && loaded.SupportsCjk);
        }

        public static string? ResolveFontPath(
                string? baseDir = null,
                Func<string, bool>? fileExists = null,
                IEnumerable<string>? extraCandidates = null
        )
        {
                Func<string, bool> exists = fileExists ?? File.Exists;
                foreach (string candidate in EnumerateCandidatePaths(baseDir, extraCandidates))
                {
                        if (!string.IsNullOrWhiteSpace(candidate) && exists(candidate))
                                return candidate;
                }

                return null;
        }

        public static IEnumerable<string> EnumerateCandidatePaths(
                string? baseDir = null,
                IEnumerable<string>? extraCandidates = null
        )
        {
                IEnumerable<string> raw = EnumerateLocalOverrideCandidates(baseDir);
                if (extraCandidates is not null)
                        raw = raw.Concat(extraCandidates);

                raw = raw.Concat(DefaultSystemFontCandidates);
                return FilterUniqueCandidates(raw);
        }

        public static IEnumerable<string> FilterUniqueCandidates(IEnumerable<string> candidates)
        {
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (string candidate in candidates)
                {
                        if (!string.IsNullOrWhiteSpace(candidate) && seen.Add(candidate))
                                yield return candidate;
                }
        }

        public static IEnumerable<string> EnumerateLocalOverrideCandidates(string? baseDir)
        {
                foreach (string assetsDir in GetSearchAssetsDirs(baseDir))
                {
                        foreach (string path in EnumerateAssetsDirectoryFonts(assetsDir))
                        {
                                yield return path;
                        }
                }
        }

        public static IEnumerable<string> GetSearchAssetsDirs(string? baseDir)
        {
                if (!string.IsNullOrWhiteSpace(baseDir))
                {
                        yield return Path.Combine(baseDir, "assets");
                        yield break;
                }

                if (!string.IsNullOrWhiteSpace(AssetManager.RootDirectory))
                        yield return AssetManager.RootDirectory;

                foreach (string root in GetSearchBaseDirs(null))
                {
                        yield return Path.Combine(root, "assets");
                }
        }

        public static IEnumerable<string> EnumerateAssetsDirectoryFonts(string assetsDir)
        {
                string fontsDir = Path.Combine(assetsDir, "fonts");
                foreach (string path in EnumerateDirectoryFonts(fontsDir))
                {
                        yield return path;
                }

                foreach (string path in EnumerateDirectoryFonts(assetsDir))
                {
                        yield return path;
                }
        }

        public static IEnumerable<string> EnumerateDirectoryFonts(string directory)
        {
                foreach (string filename in LocalFontFilenames)
                {
                        yield return Path.Combine(directory, filename);
                }

                if (!Directory.Exists(directory))
                        yield break;

                foreach (string file in GetSortedFontFiles(directory))
                {
                        yield return file;
                }
        }

        public static IEnumerable<string> GetSortedFontFiles(string directory)
        {
                try
                {
                        return Directory
                                .EnumerateFiles(directory)
                                .Where(IsSupportedFontExtension)
                                .OrderBy(path => path, StringComparer.Ordinal)
                                .ToArray();
                }
                catch
                {
                        return Array.Empty<string>();
                }
        }

        public static bool IsSupportedFontExtension(string path)
        {
                string ext = Path.GetExtension(path);
                return Array.Exists(
                        LocalFontExtensions,
                        candidate => string.Equals(ext, candidate, StringComparison.OrdinalIgnoreCase)
                );
        }

        public static IEnumerable<string> GetSearchBaseDirs(string? baseDir)
        {
                if (!string.IsNullOrWhiteSpace(baseDir))
                        return new[] { baseDir };

                return new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory };
        }
}
