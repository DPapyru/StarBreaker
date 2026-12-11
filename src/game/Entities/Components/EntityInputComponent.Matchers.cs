#nullable enable

using System;
using StarBreaker.Input;

namespace StarBreaker.Entities.Components;

public sealed partial class EntityInputComponent
{
        public InputMatchResult MatchesSpin(
                int turns,
                float maxWindowSeconds,
                EntityActionIntent triggerAction = EntityActionIntent.None,
                float bufferSeconds = DefaultBufferSeconds,
                int? minDegreesOverride = null
        )
        {
                if (!TryValidateSpinParameters(turns, maxWindowSeconds, bufferSeconds, minDegreesOverride, out int requiredDegrees))
                {
                        return InputMatchResult.None;
                }

                int anchorOffset = FindSpinAnchorOffset(triggerAction, bufferSeconds);
                if (anchorOffset < 0)
                {
                        return InputMatchResult.None;
                }

                InputFrameRecord anchorRecord = GetHistoryRecord(anchorOffset);
                int startOffset = FindWindowStartOffset(anchorOffset, anchorRecord.Time - maxWindowSeconds - BufferTimeEpsilon);
                if (!HasSpinRotation(startOffset, anchorOffset, requiredDegrees))
                {
                        return InputMatchResult.None;
                }

                return CreateMatchResult(in anchorRecord, triggerAction);
        }

        public InputMatchResult MatchesSequence(
                ReadOnlySpan<RelativeInputDirection> steps,
                float maxWindowSeconds,
                EntityActionIntent triggerAction = EntityActionIntent.None,
                float bufferSeconds = DefaultBufferSeconds,
                bool allowDiagonalTolerance = true
        )
        {
                if (steps.IsEmpty || !AreTimingWindowsValid(maxWindowSeconds, bufferSeconds) || _historyCount == 0)
                {
                        return InputMatchResult.None;
                }

                int anchorOffset = FindSequenceAnchorOffset(steps[^1], triggerAction, bufferSeconds, allowDiagonalTolerance);
                if (anchorOffset < 0)
                {
                        return InputMatchResult.None;
                }

                InputFrameRecord anchorRecord = GetHistoryRecord(anchorOffset);
                float minTime = anchorRecord.Time - maxWindowSeconds - BufferTimeEpsilon;
                if (!MatchesRelativeSequenceBackward(anchorOffset, minTime, steps, allowDiagonalTolerance))
                {
                        return InputMatchResult.None;
                }

                return CreateMatchResult(in anchorRecord, triggerAction);
        }

        public InputMatchResult MatchesDoubleTap(
                InputDirection8 worldDirection,
                float maxWindowSeconds,
                float bufferSeconds = DefaultBufferSeconds,
                bool allowDiagonalTolerance = true
        )
        {
                if (InputDirectionHelper.ToStepIndex(worldDirection) < 0
                        || !AreTimingWindowsValid(maxWindowSeconds, bufferSeconds)
                        || _historyCount == 0)
                {
                        return InputMatchResult.None;
                }

                int anchorOffset = FindWorldDirectionAnchorOffset(worldDirection, bufferSeconds, allowDiagonalTolerance);
                if (anchorOffset < 0)
                {
                        return InputMatchResult.None;
                }

                InputFrameRecord anchorRecord = GetHistoryRecord(anchorOffset);
                float minTime = anchorRecord.Time - maxWindowSeconds - BufferTimeEpsilon;
                if (!HasPriorWorldTapWithBounce(anchorOffset, minTime, worldDirection, allowDiagonalTolerance))
                {
                        return InputMatchResult.None;
                }

                return new InputMatchResult(true, anchorRecord.SequenceId, 0u, anchorRecord.Time);
        }

        public InputMatchResult MatchesHoldAndTrigger(
                EntityActionIntent heldAction,
                float minHoldSeconds,
                EntityActionIntent triggerAction,
                float bufferSeconds = DefaultBufferSeconds
        )
        {
                return MatchesHoldAndTrigger(
                        CreateHoldTarget(heldAction),
                        minHoldSeconds,
                        triggerAction,
                        bufferSeconds
                );
        }

        public InputMatchResult MatchesHoldAndTrigger(
                InputHoldTarget heldTarget,
                float minHoldSeconds,
                EntityActionIntent triggerAction,
                float bufferSeconds = DefaultBufferSeconds
        )
        {
                if (heldTarget.IsNone
                        || triggerAction == EntityActionIntent.None
                        || !AreTimingWindowsValid(minHoldSeconds, bufferSeconds)
                        || _historyCount == 0)
                {
                        return InputMatchResult.None;
                }

                int anchorOffset = FindBufferedPressOffset(triggerAction, bufferSeconds);
                if (anchorOffset < 0 || !HasValidHoldAtRecord(heldTarget, minHoldSeconds, anchorOffset))
                {
                        return InputMatchResult.None;
                }

                InputFrameRecord anchorRecord = GetHistoryRecord(anchorOffset);
                return CreateMatchResult(in anchorRecord, triggerAction);
        }

        public static bool AreTimingWindowsValid(float primarySeconds, float bufferSeconds)
        {
                return float.IsFinite(primarySeconds)
                        && primarySeconds >= 0f
                        && float.IsFinite(bufferSeconds)
                        && bufferSeconds >= 0f;
        }

        public bool TryValidateSpinParameters(
                int turns,
                float maxWindowSeconds,
                float bufferSeconds,
                int? minDegreesOverride,
                out int requiredDegrees
        )
        {
                requiredDegrees = 0;
                if (turns <= 0 || !AreTimingWindowsValid(maxWindowSeconds, bufferSeconds) || _historyCount == 0)
                {
                        return false;
                }

                requiredDegrees = minDegreesOverride ?? (360 * (turns - 1) + 270);
                return requiredDegrees > 0;
        }

        public static InputMatchResult CreateMatchResult(
                in InputFrameRecord anchorRecord,
                EntityActionIntent triggerAction
        )
        {
                uint triggerMask = triggerAction == EntityActionIntent.None
                        ? 0u
                        : anchorRecord.PressedActions & (uint)triggerAction;
                return new InputMatchResult(true, anchorRecord.SequenceId, triggerMask, anchorRecord.Time);
        }

        public bool IsRecordWithinBuffer(in InputFrameRecord record, float bufferSeconds)
        {
                return record.SequenceId > _consumedSequenceId
                        && _elapsedTime - record.Time <= bufferSeconds + BufferTimeEpsilon;
        }

        public int FindBufferedPressOffset(EntityActionIntent triggerAction, float bufferSeconds)
        {
                uint actionMask = (uint)triggerAction;
                if (actionMask == 0u)
                {
                        return -1;
                }

                for (int offset = _historyCount - 1; offset >= 0; --offset)
                {
                        InputFrameRecord record = GetHistoryRecord(offset);
                        if (!IsRecordWithinBuffer(in record, bufferSeconds))
                        {
                                break;
                        }

                        if ((record.PressedActions & actionMask) != 0u)
                        {
                                return offset;
                        }
                }

                return -1;
        }

        public int FindSpinAnchorOffset(EntityActionIntent triggerAction, float bufferSeconds)
        {
                if (triggerAction != EntityActionIntent.None)
                {
                        return FindBufferedPressOffset(triggerAction, bufferSeconds);
                }

                for (int offset = _historyCount - 1; offset >= 0; --offset)
                {
                        InputFrameRecord record = GetHistoryRecord(offset);
                        if (!IsRecordWithinBuffer(in record, bufferSeconds))
                        {
                                break;
                        }

                        if (record.WorldDirection != InputDirection8.Neutral)
                        {
                                return offset;
                        }
                }

                return -1;
        }

        public int FindSequenceAnchorOffset(
                RelativeInputDirection finalStep,
                EntityActionIntent triggerAction,
                float bufferSeconds,
                bool allowDiagonalTolerance
        )
        {
                if (triggerAction != EntityActionIntent.None)
                {
                        return FindBufferedPressOffset(triggerAction, bufferSeconds);
                }

                for (int offset = _historyCount - 1; offset >= 0; --offset)
                {
                        InputFrameRecord record = GetHistoryRecord(offset);
                        if (!IsRecordWithinBuffer(in record, bufferSeconds))
                        {
                                break;
                        }

                        if (InputDirectionHelper.MatchesRelative(
                                record.WorldDirection,
                                finalStep,
                                record.FacingX,
                                allowDiagonalTolerance))
                        {
                                return offset;
                        }
                }

                return -1;
        }

        public int FindWorldDirectionAnchorOffset(
                InputDirection8 worldDirection,
                float bufferSeconds,
                bool allowDiagonalTolerance
        )
        {
                for (int offset = _historyCount - 1; offset >= 0; --offset)
                {
                        InputFrameRecord record = GetHistoryRecord(offset);
                        if (!IsRecordWithinBuffer(in record, bufferSeconds))
                        {
                                break;
                        }

                        if (MatchesWorldDirection(record.WorldDirection, worldDirection, allowDiagonalTolerance))
                        {
                                return offset;
                        }
                }

                return -1;
        }

        public int FindWindowStartOffset(int anchorOffset, float minTime)
        {
                int startOffset = anchorOffset;
                for (int offset = anchorOffset - 1; offset >= 0; --offset)
                {
                        InputFrameRecord record = GetHistoryRecord(offset);
                        if (record.SequenceId <= _consumedSequenceId || record.Time < minTime)
                        {
                                break;
                        }

                        startOffset = offset;
                }

                return startOffset;
        }

        public bool HasSpinRotation(int startOffset, int anchorOffset, int requiredDegrees)
        {
                InputDirection8 prevDir = InputDirection8.Neutral;
                int runSign = 0;
                int accumulatedDegrees = 0;

                for (int offset = startOffset; offset <= anchorOffset; ++offset)
                {
                        InputDirection8 currDir = GetHistoryRecord(offset).WorldDirection;
                        if (currDir == InputDirection8.Neutral || currDir == prevDir)
                        {
                                continue;
                        }

                        if (prevDir == InputDirection8.Neutral)
                        {
                                prevDir = currDir;
                                continue;
                        }

                        if (TryAccumulateSpinStep(ref prevDir, currDir, ref runSign, ref accumulatedDegrees, requiredDegrees))
                        {
                                return true;
                        }
                }

                return false;
        }

        public static bool TryAccumulateSpinStep(
                ref InputDirection8 prevDir,
                InputDirection8 currDir,
                ref int runSign,
                ref int accumulatedDegrees,
                int requiredDegrees
        )
        {
                int deltaSteps = InputDirectionHelper.SignedDeltaSteps(prevDir, currDir);
                prevDir = currDir;
                if (deltaSteps == 0)
                {
                        runSign = 0;
                        accumulatedDegrees = 0;
                        return false;
                }

                int stepSign = deltaSteps > 0 ? 1 : -1;
                int stepDegrees = Math.Abs(deltaSteps) * 45;
                if (runSign != 0 && stepSign != runSign)
                {
                        runSign = stepSign;
                        accumulatedDegrees = stepDegrees;
                        return accumulatedDegrees >= requiredDegrees;
                }

                runSign = stepSign;
                accumulatedDegrees += stepDegrees;
                return accumulatedDegrees >= requiredDegrees;
        }

        public bool MatchesRelativeSequenceBackward(
                int anchorOffset,
                float minTime,
                ReadOnlySpan<RelativeInputDirection> steps,
                bool allowDiagonalTolerance
        )
        {
                int stepIndex = steps.Length - 1;
                bool needsBounce = false;

                for (int offset = anchorOffset; offset >= 0; --offset)
                {
                        InputFrameRecord record = GetHistoryRecord(offset);
                        if (record.SequenceId <= _consumedSequenceId || record.Time < minTime)
                        {
                                break;
                        }

                        bool matchesCurrentStep = InputDirectionHelper.MatchesRelative(
                                record.WorldDirection,
                                steps[stepIndex],
                                record.FacingX,
                                allowDiagonalTolerance
                        );
                        if (TryAdvanceSequenceStep(steps, ref stepIndex, ref needsBounce, matchesCurrentStep))
                        {
                                return true;
                        }
                }

                return false;
        }

        public static bool TryAdvanceSequenceStep(
                ReadOnlySpan<RelativeInputDirection> steps,
                ref int stepIndex,
                ref bool needsBounce,
                bool matchesCurrentStep
        )
        {
                if (needsBounce)
                {
                        if (!matchesCurrentStep)
                        {
                                needsBounce = false;
                        }

                        return false;
                }

                if (!matchesCurrentStep)
                {
                        return false;
                }

                int matchedIndex = stepIndex;
                stepIndex--;
                if (stepIndex < 0)
                {
                        return true;
                }

                needsBounce = steps[stepIndex] == steps[matchedIndex];
                return false;
        }

        public bool HasPriorWorldTapWithBounce(
                int anchorOffset,
                float minTime,
                InputDirection8 worldDirection,
                bool allowDiagonalTolerance
        )
        {
                bool sawReleaseBounce = false;
                for (int offset = anchorOffset - 1; offset >= 0; --offset)
                {
                        InputFrameRecord record = GetHistoryRecord(offset);
                        if (record.SequenceId <= _consumedSequenceId || record.Time < minTime)
                        {
                                break;
                        }

                        bool matches = MatchesWorldDirection(record.WorldDirection, worldDirection, allowDiagonalTolerance);
                        if (!matches)
                        {
                                sawReleaseBounce = true;
                                continue;
                        }

                        if (sawReleaseBounce)
                        {
                                return true;
                        }
                }

                return false;
        }

        public static bool MatchesWorldDirection(
                InputDirection8 recorded,
                InputDirection8 target,
                bool allowDiagonalTolerance
        )
        {
                return allowDiagonalTolerance
                        ? InputDirectionHelper.HasWorldDirectionComponent(recorded, target)
                        : recorded == target;
        }

        public bool HasValidHoldAtRecord(InputHoldTarget heldTarget, float minHoldSeconds, int anchorOffset)
        {
                InputFrameRecord anchorRecord = GetHistoryRecord(anchorOffset);
                if (!IsHoldTargetActive(heldTarget, anchorRecord.WorldDirection, anchorRecord.FacingX, anchorRecord.HeldActions))
                {
                        return false;
                }

                return minHoldSeconds <= 0f
                        || GetHoldDurationAtRecord(heldTarget, anchorOffset) + BufferTimeEpsilon >= minHoldSeconds;
        }
}
