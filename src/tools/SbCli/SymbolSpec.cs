#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace StarBreaker.Tools.SbCli;

public sealed record SymbolParamSpec(string? RefKind, string NormalizedType);

public sealed record ParsedSymbolSpec(
        string RawQuery,
        string[] NameSegments,
        List<SymbolParamSpec>? Parameters,
        bool TargetsConstructor
);

public static class SymbolSpecParser
{
        public static readonly Dictionary<string, string> TypeAliases = new(StringComparer.Ordinal)
        {
                ["System.Boolean"] = "bool",
                ["Boolean"] = "bool",
                ["System.Byte"] = "byte",
                ["Byte"] = "byte",
                ["System.SByte"] = "sbyte",
                ["SByte"] = "sbyte",
                ["System.Char"] = "char",
                ["Char"] = "char",
                ["System.Decimal"] = "decimal",
                ["Decimal"] = "decimal",
                ["System.Double"] = "double",
                ["Double"] = "double",
                ["System.Single"] = "float",
                ["Single"] = "float",
                ["System.Int32"] = "int",
                ["Int32"] = "int",
                ["System.UInt32"] = "uint",
                ["UInt32"] = "uint",
                ["System.Int64"] = "long",
                ["Int64"] = "long",
                ["System.UInt64"] = "ulong",
                ["UInt64"] = "ulong",
                ["System.Object"] = "object",
                ["Object"] = "object",
                ["System.Int16"] = "short",
                ["Int16"] = "short",
                ["System.UInt16"] = "ushort",
                ["UInt16"] = "ushort",
                ["System.String"] = "string",
                ["String"] = "string",
                ["System.Void"] = "void",
                ["Void"] = "void",
        };

        public static ParsedSymbolSpec Parse(string rawQuery)
        {
                string trimmed = rawQuery.Trim();
                if (trimmed.Length == 0)
                        return new ParsedSymbolSpec(trimmed, Array.Empty<string>(), null, false);

                (string namePart, string? paramPart) = SplitNameAndParameters(trimmed);
                string cleanName = ExtractTrailingSymbolToken(namePart);
                bool targetsCtor = cleanName.EndsWith("..ctor", StringComparison.Ordinal)
                        || cleanName.EndsWith(".ctor", StringComparison.Ordinal);
                string normalizedName = cleanName
                        .Replace("..ctor", ".#ctor", StringComparison.Ordinal)
                        .Replace(".ctor", "#ctor", StringComparison.Ordinal);
                string[] segments = SplitNameSegments(normalizedName);
                List<SymbolParamSpec>? parameters = paramPart is null ? null : ParseParameterList(paramPart);
                return new ParsedSymbolSpec(trimmed, segments, parameters, targetsCtor);
        }

        public static (string NamePart, string? ParamPart) SplitNameAndParameters(string input)
        {
                int openIndex = FindTopLevelOpenParen(input);
                if (openIndex < 0 || !input.EndsWith(')'))
                        return (input, null);

                return (input[..openIndex].Trim(), input[(openIndex + 1)..^1].Trim());
        }

        public static int FindTopLevelOpenParen(string text)
        {
                int depth = 0;
                for (int i = 0; i < text.Length; ++i)
                {
                        char ch = text[i];
                        if (ch == '(' && depth == 0)
                                return i;

                        if (ch is '<' or '[')
                                depth++;
                        else if (ch is '>' or ']' && depth > 0)
                                depth--;
                }

                return -1;
        }

        public static string ExtractTrailingSymbolToken(string namePart)
        {
                List<string> tokens = SplitTopLevelWhitespace(namePart);
                return tokens.Count == 0 ? string.Empty : tokens[^1];
        }

        public static List<string> SplitTopLevelWhitespace(string text)
        {
                var tokens = new List<string>();
                var current = new StringBuilder();
                int depth = 0;

                foreach (char ch in text)
                {
                        UpdateBracketDepth(ch, ref depth);
                        if (char.IsWhiteSpace(ch) && depth == 0)
                        {
                                FlushToken(current, tokens);
                                continue;
                        }

                        current.Append(ch);
                }

                FlushToken(current, tokens);
                return tokens;
        }

        public static string[] SplitNameSegments(string name)
        {
                if (string.IsNullOrWhiteSpace(name))
                        return Array.Empty<string>();

                string[] parts = name.Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                for (int i = 0; i < parts.Length; ++i)
                {
                        parts[i] = SymbolQueryEngine.StripGenericSuffix(parts[i]);
                }

                return parts;
        }

        public static List<SymbolParamSpec> ParseParameterList(string paramListText)
        {
                var result = new List<SymbolParamSpec>();
                if (string.IsNullOrWhiteSpace(paramListText))
                        return result;

                foreach (string rawParam in SplitTopLevelCommas(paramListText))
                {
                        string trimmed = StripDefaultValue(rawParam).Trim();
                        if (trimmed.Length == 0)
                                continue;

                        result.Add(ParseSingleParameter(trimmed));
                }

                return result;
        }

        public static SymbolParamSpec ParseSingleParameter(string paramText)
        {
                List<string> tokens = SplitTopLevelWhitespace(paramText);
                int index = 0;
                string? refKind = null;
                while (index < tokens.Count && IsParameterModifier(tokens[index]))
                {
                        string mod = tokens[index];
                        if (mod is "ref" or "out" or "in")
                                refKind = mod;

                        index++;
                }

                int remaining = tokens.Count - index;
                if (remaining <= 0)
                        return new SymbolParamSpec(refKind, string.Empty);

                string typeText = remaining >= 2 && IsSimpleIdentifier(tokens[^1])
                        ? string.Join(' ', tokens.Skip(index).Take(remaining - 1))
                        : string.Join(' ', tokens.Skip(index));
                return new SymbolParamSpec(refKind, NormalizeTypeText(typeText));
        }

        public static bool IsParameterModifier(string token) =>
                token is "ref" or "out" or "in" or "params" or "this" or "scoped" or "readonly";

        public static bool IsSimpleIdentifier(string token)
        {
                if (token.Length == 0)
                        return false;

                int start = token[0] == '@' ? 1 : 0;
                if (start >= token.Length || (!char.IsLetter(token[start]) && token[start] != '_'))
                        return false;

                for (int i = start + 1; i < token.Length; ++i)
                {
                        if (!char.IsLetterOrDigit(token[i]) && token[i] != '_')
                                return false;
                }

                return true;
        }

        public static List<string> SplitTopLevelCommas(string text)
        {
                var parts = new List<string>();
                var current = new StringBuilder();
                int depth = 0;
                foreach (char ch in text)
                {
                        UpdateBracketDepth(ch, ref depth);
                        if (ch == ',' && depth == 0)
                        {
                                parts.Add(current.ToString());
                                current.Clear();
                                continue;
                        }

                        current.Append(ch);
                }

                parts.Add(current.ToString());
                return parts;
        }

        public static string StripDefaultValue(string rawParam)
        {
                int depth = 0;
                for (int i = 0; i < rawParam.Length; ++i)
                {
                        char ch = rawParam[i];
                        UpdateBracketDepth(ch, ref depth);
                        if (ch == '=' && depth == 0)
                                return rawParam[..i];
                }

                return rawParam;
        }

        public static string NormalizeTypeText(string rawType)
        {
                var compact = new StringBuilder(rawType.Length);
                foreach (char ch in rawType)
                {
                        if (!char.IsWhiteSpace(ch))
                                compact.Append(ch);
                }

                string text = compact.ToString();
                if (text.StartsWith("global::", StringComparison.Ordinal))
                        text = text[8..];

                return ReplaceKnownAliases(text);
        }

        public static string ReplaceKnownAliases(string compactType)
        {
                string core = compactType;
                string suffix = string.Empty;
                while (core.EndsWith('?') || core.EndsWith("[]", StringComparison.Ordinal))
                {
                        if (core.EndsWith('?'))
                        {
                                suffix = "?" + suffix;
                                core = core[..^1];
                                continue;
                        }

                        suffix = "[]" + suffix;
                        core = core[..^2];
                }

                if (TypeAliases.TryGetValue(core, out string? alias))
                        return alias + suffix;

                return compactType;
        }

        public static bool MatchesParameters(
                IReadOnlyList<SymbolParamSpec> actualParams,
                IReadOnlyList<SymbolParamSpec> queryParams
        )
        {
                if (actualParams.Count != queryParams.Count)
                        return false;

                for (int i = 0; i < queryParams.Count; ++i)
                {
                        if (!MatchesSingleParameter(actualParams[i], queryParams[i]))
                                return false;
                }

                return true;
        }

        public static bool MatchesSingleParameter(SymbolParamSpec actual, SymbolParamSpec query)
        {
                if (query.RefKind is not null && !string.Equals(actual.RefKind, query.RefKind, StringComparison.Ordinal))
                        return false;

                if (string.Equals(actual.NormalizedType, query.NormalizedType, StringComparison.Ordinal))
                        return true;

                return MatchesUnqualifiedTypeSuffix(actual.NormalizedType, query.NormalizedType);
        }

        public static bool MatchesUnqualifiedTypeSuffix(string actualType, string queryType)
        {
                if (queryType.Contains('.', StringComparison.Ordinal))
                        return false;

                return actualType.EndsWith($".{queryType}", StringComparison.Ordinal);
        }

        public static List<SymbolParamSpec> FromMethodSymbol(IMethodSymbol method)
        {
                var list = new List<SymbolParamSpec>(method.Parameters.Length);
                foreach (IParameterSymbol parameter in method.Parameters)
                {
                        string? refKind = parameter.RefKind switch
                        {
                                RefKind.Ref => "ref",
                                RefKind.Out => "out",
                                RefKind.In => "in",
                                _ => null,
                        };
                        string typeName = NormalizeTypeText(CompactFormatter.FormatShortType(parameter.Type));
                        list.Add(new SymbolParamSpec(refKind, typeName));
                }

                return list;
        }

        public static List<SymbolParamSpec> FromSyntaxParameters(ParameterListSyntax? parameterList)
        {
                var list = new List<SymbolParamSpec>();
                if (parameterList is null)
                        return list;

                foreach (ParameterSyntax parameter in parameterList.Parameters)
                {
                        string? refKind = ExtractSyntaxRefKind(parameter.Modifiers);
                        string typeName = parameter.Type is null
                                ? string.Empty
                                : NormalizeTypeText(parameter.Type.ToString());
                        list.Add(new SymbolParamSpec(refKind, typeName));
                }

                return list;
        }

        public static string? ExtractSyntaxRefKind(SyntaxTokenList modifiers)
        {
                foreach (SyntaxToken modifier in modifiers)
                {
                        if (modifier.IsKind(SyntaxKind.RefKeyword))
                                return "ref";

                        if (modifier.IsKind(SyntaxKind.OutKeyword))
                                return "out";

                        if (modifier.IsKind(SyntaxKind.InKeyword))
                                return "in";
                }

                return null;
        }

        public static bool MatchesNameSegments(IReadOnlyList<string> symbolSegments, IReadOnlyList<string> querySegments)
        {
                if (querySegments.Count == 0 || querySegments.Count > symbolSegments.Count)
                        return false;

                int offset = symbolSegments.Count - querySegments.Count;
                for (int i = 0; i < querySegments.Count; ++i)
                {
                        if (!string.Equals(symbolSegments[offset + i], querySegments[i], StringComparison.Ordinal))
                                return false;
                }

                return true;
        }

        public static void UpdateBracketDepth(char ch, ref int depth)
        {
                if (ch is '<' or '(' or '[')
                        depth++;
                else if (ch is '>' or ')' or ']' && depth > 0)
                        depth--;
        }

        public static void FlushToken(StringBuilder current, List<string> tokens)
        {
                if (current.Length == 0)
                        return;

                tokens.Add(current.ToString());
                current.Clear();
        }
}
