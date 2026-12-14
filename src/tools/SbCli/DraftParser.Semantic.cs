#nullable enable

using System;
using System.Collections.Generic;

namespace StarBreaker.Tools.SbCli;

public static partial class DraftParser
{
        public static void ParseEditDirective(
                DraftParseState state,
                DraftOpKind kind,
                string remainder,
                int lineNumber,
                bool allowZero,
                bool expectsBlock
        )
        {
                string trimmed = remainder.Trim();
                if (IsDirectivePrefix(trimmed, "sym"))
                {
                        ParseSymbolDirective(state, kind, trimmed[3..].Trim(), lineNumber, expectsBlock);
                        return;
                }

                if (IsDirectivePrefix(trimmed, "match"))
                {
                        ParseMatchDirective(state, kind, trimmed[5..].Trim(), lineNumber);
                        return;
                }

                if (kind is DraftOpKind.AppendAfter or DraftOpKind.InsertBefore)
                        ParseSingleLineDirective(state, kind, remainder, lineNumber, allowZero);
                else
                        ParseRangeDirective(state, kind, remainder, lineNumber, expectsBlock);
        }

        public static void ParseSymbolDirective(
                DraftParseState state,
                DraftOpKind kind,
                string symbolSpec,
                int lineNumber,
                bool expectsBlock
        )
        {
                if (string.IsNullOrWhiteSpace(symbolSpec))
                {
                        state.Errors.Add(FormatDraftError(state.DraftPath, lineNumber, "missing symbol after 'sym'"));
                        return;
                }

                if (!expectsBlock)
                {
                        state.Operations.Add(
                                new DraftOperation(
                                        kind,
                                        0,
                                        0,
                                        null,
                                        new List<string>(),
                                        lineNumber,
                                        DraftTargetMode.Symbol,
                                        symbolSpec,
                                        null
                                )
                        );
                        return;
                }

                BeginSemanticBlock(state, kind, DraftTargetMode.Symbol, symbolSpec, lineNumber);
        }

        public static void ParseMatchDirective(
                DraftParseState state,
                DraftOpKind kind,
                string scopeSpec,
                int lineNumber
        )
        {
                string? scopeSymbol = null;
                if (scopeSpec.Length > 0)
                {
                        if (!IsDirectivePrefix(scopeSpec, "in"))
                        {
                                state.Errors.Add(
                                        FormatDraftError(
                                                state.DraftPath,
                                                lineNumber,
                                                $"invalid match specifier '{scopeSpec}' (expected 'match' or 'match in <Symbol>')"
                                        )
                                );
                                return;
                        }

                        scopeSymbol = scopeSpec[2..].Trim();
                        if (scopeSymbol.Length == 0)
                        {
                                state.Errors.Add(FormatDraftError(state.DraftPath, lineNumber, "missing symbol after 'in'"));
                                return;
                        }
                }

                BeginSemanticBlock(state, kind, DraftTargetMode.Match, scopeSymbol, lineNumber);
        }

        public static void BeginSemanticBlock(
                DraftParseState state,
                DraftOpKind kind,
                DraftTargetMode targetMode,
                string? targetSymbol,
                int draftLineNumber
        )
        {
                state.ActiveKind = kind;
                state.ActiveStartLine = 0;
                state.ActiveEndLine = 0;
                state.ActiveAnchor = null;
                state.ActiveDraftLineNumber = draftLineNumber;
                state.ActiveLines = new List<string>();
                state.ActiveTargetMode = targetMode;
                state.ActiveTargetSymbol = targetSymbol;
                state.ActiveMatchLines = targetMode == DraftTargetMode.Match ? new List<string>() : null;
                state.ActiveSeenWith = false;
        }

        public static void HandleWithSeparator(DraftParseState state, int lineNumber)
        {
                if (state.ActiveTargetMode != DraftTargetMode.Match || state.ActiveKind == DraftOpKind.DeleteRange)
                {
                        state.Errors.Add(FormatDraftError(state.DraftPath, lineNumber, "unexpected @with"));
                        return;
                }

                if (state.ActiveSeenWith)
                {
                        state.Errors.Add(FormatDraftError(state.DraftPath, lineNumber, "duplicate @with in match block"));
                        return;
                }

                state.ActiveSeenWith = true;
        }

        public static void FinishActiveBlock(DraftParseState state, int lineNumber)
        {
                DraftOpKind kind = state.ActiveKind!.Value;
                DraftTargetMode mode = state.ActiveTargetMode;
                if (mode == DraftTargetMode.Match && !ValidateMatchBlockCompletion(state, kind, lineNumber))
                {
                        ClearActiveBlock(state);
                        return;
                }

                state.Operations.Add(
                        new DraftOperation(
                                kind,
                                state.ActiveStartLine,
                                state.ActiveEndLine,
                                state.ActiveAnchor,
                                state.ActiveLines!,
                                state.ActiveDraftLineNumber,
                                mode,
                                state.ActiveTargetSymbol,
                                state.ActiveMatchLines
                        )
                );
                ClearActiveBlock(state);
        }

        public static bool ValidateMatchBlockCompletion(DraftParseState state, DraftOpKind kind, int lineNumber)
        {
                if (kind != DraftOpKind.DeleteRange && !state.ActiveSeenWith)
                {
                        state.Errors.Add(FormatDraftError(state.DraftPath, lineNumber, "missing @with separator in match block"));
                        return false;
                }

                if (state.ActiveMatchLines is null || state.ActiveMatchLines.Count == 0)
                {
                        state.Errors.Add(FormatDraftError(state.DraftPath, state.ActiveDraftLineNumber, "empty match pattern"));
                        return false;
                }

                return true;
        }

        public static void ClearActiveBlock(DraftParseState state)
        {
                state.ActiveKind = null;
                state.ActiveLines = null;
                state.ActiveAnchor = null;
                state.ActiveTargetMode = DraftTargetMode.Line;
                state.ActiveTargetSymbol = null;
                state.ActiveMatchLines = null;
                state.ActiveSeenWith = false;
        }
}
