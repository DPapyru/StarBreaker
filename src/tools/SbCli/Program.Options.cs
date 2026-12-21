#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace StarBreaker.Tools.SbCli;

public static partial class Program
{
        public static ParsedCommand ParseArguments(string[] args, QueryScope defaultScope)
        {
                var parsed = new ParsedCommand
                {
                        Command = args[0].ToLowerInvariant(),
                        Scope = defaultScope,
                };

                for (int i = 1; i < args.Length; ++i)
                {
                        if (!TryConsumeOption(args, ref i, parsed))
                                parsed.Positionals.Add(args[i]);

                        if (parsed.Error is not null)
                                return parsed;
                }

                return parsed;
        }

        public static bool TryConsumeOption(string[] args, ref int index, ParsedCommand parsed)
        {
                string token = args[index];
                if (!token.StartsWith("--", StringComparison.Ordinal))
                        return false;

                if (TryConsumeFlagOption(token, parsed))
                        return true;

                if (index + 1 >= args.Length)
                {
                        parsed.Error = $"Missing value for option '{token}'.";
                        return true;
                }

                string value = args[++index];
                ApplyOptionValue(token, value, parsed);
                return true;
        }

        public static bool TryConsumeFlagOption(string token, ParsedCommand parsed)
        {
                switch (token)
                {
                        case "--worktree":
                                parsed.Worktree = true;
                                return true;
                        case "--keep-drafts":
                                parsed.KeepDrafts = true;
                                return true;
                        case "--strict-exit":
                                parsed.StrictExit = true;
                                return true;
                        case "--no-diag":
                                parsed.NoDiag = true;
                                return true;
                        case "--no-lint":
                                parsed.NoLint = true;
                                return true;
                        case "--no-daemon":
                                parsed.NoDaemon = true;
                                return true;
                        case "--foreground":
                                parsed.Foreground = true;
                                return true;
                        default:
                                return false;
                }
        }

        public static void ApplyOptionValue(string option, string value, ParsedCommand parsed)
        {
                if (option == "--scope")
                {
                        if (!TryParseScope(value, out QueryScope scope))
                        {
                                parsed.Error = $"Invalid --scope '{value}'. Expected: game|tests|all.";
                                return;
                        }

                        parsed.Scope = scope;
                        parsed.HasExplicitScope = true;
                        return;
                }

                if (option == "--limit")
                {
                        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int limit) || limit <= 0)
                        {
                                parsed.Error = $"Invalid --limit '{value}'. Expected a positive integer.";
                                return;
                        }

                        parsed.Limit = limit;
                        parsed.HasExplicitLimit = true;
                        return;
                }

                ApplySecondaryOptionValue(option, value, parsed);
        }

        public static void ApplySecondaryOptionValue(string option, string value, ParsedCommand parsed)
        {
                if (option == "--kind")
                {
                        parsed.KindValue = value;
                        return;
                }

                if (parsed.Command == "memory" && option == "--file")
                {
                        parsed.MemoryFile = value;
                        return;
                }

                if (parsed.Command == "memory" && option == "--head")
                {
                        parsed.MemoryHead = value;
                        return;
                }

                if (option == "--repo")
                {
                        parsed.RepoRoot = value;
                        return;
                }

                if (option == "--socket")
                {
                        parsed.SocketPath = value;
                        return;
                }

                ApplyDaemonOptionValue(option, value, parsed);
        }

        public static void ApplyDaemonOptionValue(string option, string value, ParsedCommand parsed)
        {
                if (option == "--idle-seconds")
                {
                        ApplyIdleSecondsOption(value, multiplier: 1, option, parsed);
                        return;
                }

                if (option == "--idle-minutes")
                {
                        ApplyIdleSecondsOption(value, multiplier: 60, option, parsed);
                        return;
                }

                if (option == "--expect-rev")
                {
                        ApplyExpectRevOption(value, parsed);
                        return;
                }

                parsed.Error = $"Unknown option '{option}'.";
        }

        public static void ApplyIdleSecondsOption(string value, int multiplier, string option, ParsedCommand parsed)
        {
                if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int amount) || amount <= 0)
                {
                        parsed.Error = $"Invalid {option} '{value}'. Expected a positive integer.";
                        return;
                }

                parsed.IdleSeconds = checked(amount * multiplier);
        }

        public static void ApplyExpectRevOption(string value, ParsedCommand parsed)
        {
                if (!long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long rev) || rev < 0)
                {
                        parsed.Error = $"Invalid --expect-rev '{value}'. Expected a non-negative integer.";
                        return;
                }

                parsed.ExpectRev = rev;
        }

        public static bool TryParseScope(string value, out QueryScope scope)
        {
                if (string.Equals(value, "game", StringComparison.OrdinalIgnoreCase))
                {
                        scope = QueryScope.Game;
                        return true;
                }

                if (string.Equals(value, "tests", StringComparison.OrdinalIgnoreCase))
                {
                        scope = QueryScope.Tests;
                        return true;
                }

                if (string.Equals(value, "all", StringComparison.OrdinalIgnoreCase))
                {
                        scope = QueryScope.All;
                        return true;
                }

                scope = QueryScope.All;
                return false;
        }

        public static bool TryParseRefKind(string? value, out RefKindFilter kind)
        {
                if (string.IsNullOrWhiteSpace(value) || string.Equals(value, "all", StringComparison.OrdinalIgnoreCase))
                {
                        kind = RefKindFilter.All;
                        return true;
                }

                kind = value.ToLowerInvariant() switch
                {
                        "call" => RefKindFilter.Call,
                        "type" => RefKindFilter.Type,
                        "read" => RefKindFilter.Read,
                        "write" => RefKindFilter.Write,
                        _ => (RefKindFilter)(-1),
                };
                return (int)kind >= 0;
        }

        public static bool TryParseMemberKind(string? value, out MemberKindFilter kind)
        {
                if (string.IsNullOrWhiteSpace(value) || string.Equals(value, "all", StringComparison.OrdinalIgnoreCase))
                {
                        kind = MemberKindFilter.All;
                        return true;
                }

                kind = value.ToLowerInvariant() switch
                {
                        "method" => MemberKindFilter.Method,
                        "field" => MemberKindFilter.Field,
                        "prop" => MemberKindFilter.Prop,
                        _ => (MemberKindFilter)(-1),
                };
                return (int)kind >= 0;
        }

        public static string[] SplitCommandLine(string line)
        {
                var tokens = new List<string>();
                var current = new StringBuilder();
                char quote = '\0';

                foreach (char ch in line)
                {
                        ProcessCommandLineChar(ch, ref quote, current, tokens);
                }

                if (current.Length > 0)
                        tokens.Add(current.ToString());

                return tokens.ToArray();
        }

        public static void ProcessCommandLineChar(char ch, ref char quote, StringBuilder current, List<string> tokens)
        {
                if (quote != '\0')
                {
                        if (ch == quote)
                        {
                                quote = '\0';
                                return;
                        }

                        current.Append(ch);
                        return;
                }

                if (ch is '"' or '\'')
                {
                        quote = ch;
                        return;
                }

                if (char.IsWhiteSpace(ch))
                {
                        if (current.Length > 0)
                        {
                                tokens.Add(current.ToString());
                                current.Clear();
                        }

                        return;
                }

                current.Append(ch);
        }

        public static bool IsHelpArg(string arg) => arg is "-h" or "--help" or "help";

        public static bool IsQueryCommand(string command) => command is "query" or "def" or "refs" or "instances" or "members" or "show" or "diag" or "batch";

        public static int WriteCommandError(TextWriter stderr, string message)
        {
                stderr.WriteLine(message);
                return 2;
        }
}
