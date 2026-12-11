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
                if (turns <= 0 || !AreTimingWindowsValid(maxWindowSeconds, bufferSeconds) || _historyCount == 0)
                {
                        return InputMatchResult.None;
                }

                int requiredDegrees = minDegreesOverride ?? (360 * (turns - 1) + 270);
                if (requiredDegrees <= 0)
                {
                        return InputMatchResult.None;
                }

                int anchorOffset = FindAnchorOffset(triggerAction, bufferSeconds);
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

                int anchorOffset = FindAnchorOffset(
                        triggerAction,
                        bufferSeconds,
                        relativeDirection: steps[^1],
                        allowDiagonalTolerance: allowDiagonalTolerance
                );
                if (anchorOffset < 0)
                {
                        return InputMatchResult.None;
                }

                InputFrameRecord anchorRecord = GetHistoryRecord(anchorOffset);
                float minTime = anchorRecord.Time - maxWindowSeconds - BufferTimeEpsilon;
                if (!MatchesSequenceBackward(anchorOffset, minTime, steps, InputDirection8.Neutral, allowDiagonalTolerance))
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

                int anchorOffset = FindAnchorOffset(
                        EntityActionIntent.None,
                        bufferSeconds,
                        worldDirection: worldDirection,
                        allowDiagonalTolerance: allowDiagonalTolerance
                );
                if (anchorOffset < 0)
                {
                        return InputMatchResult.None;
                }

                InputFrameRecord anchorRecord = GetHistoryRecord(anchorOffset);
                float minTime = anchorRecord.Time - maxWindowSeconds - BufferTimeEpsilon;
                if (!MatchesSequenceBackward(
                        anchorOffset,
                        minTime,
                        ReadOnlySpan<RelativeInputDirection>.Empty,
                        worldDirection,
                        allowDiagonalTolerance))
                {
                        return InputMatchResult.None;
                }

                return CreateMatchResult(in anchorRecord, EntityActionIntent.None);
        }

        public InputMatchResult MatchesHoldAndTrigger(
                EntityActionIntent heldAction,
                float minHoldSeconds,
                EntityActionIntent triggerAction,
                float bufferSeconds = DefaultBufferSeconds
        ) =>
                MatchesHoldAndTrigger(CreateHoldTarget(heldAction), minHoldSeconds, triggerAction, bufferSeconds);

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

        public static bool AreTimingWindowsValid(float primarySeconds, float bufferSeconds) =>
                float.IsFinite(primarySeconds)
                        && primarySeconds >= 0f
                        && float.IsFinite(bufferSeconds)
                        && bufferSeconds >= 0f;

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

        public bool IsRecordWithinBuffer(in InputFrameRecord record, float bufferSeconds) =>
                record.SequenceId > _consumedSequenceId
                        && _elapsedTime - record.Time <= bufferSeconds + BufferTimeEpsilon;

        public bool IsRecordWithinWindow(in InputFrameRecord record, float minTime) =>
                record.SequenceId > _consumedSequenceId && record.Time >= minTime;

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

        public int FindAnchorOffset(
                EntityActionIntent triggerAction,
                float bufferSeconds,
                InputDirection8 worldDirection = InputDirection8.Neutral,
                RelativeInputDirection? relativeDirection = null,
                bool allowDiagonalTolerance = true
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

                        if (MatchesAnchorDirection(in record, worldDirection, relativeDirection, allowDiagonalTolerance))
                        {
                                return offset;
                        }
                }

                return -1;
        }

        public static bool MatchesAnchorDirection(
                in InputFrameRecord record,
                InputDirection8 worldDirection,
                RelativeInputDirection? relativeDirection,
                bool allowDiagonalTolerance
        )
        {
                if (relativeDirection is RelativeInputDirection targetRelative)
                {
                        return InputDirectionHelper.MatchesRelative(
                                record.WorldDirection,
                                targetRelative,
                                record.FacingX,
                                allowDiagonalTolerance
                        );
                }

                if (worldDirection != InputDirection8.Neutral)
                {
                        return MatchesWorldDirection(record.WorldDirection, worldDirection, allowDiagonalTolerance);
                }

                return record.WorldDirection != InputDirection8.Neutral;
        }

        public int FindWindowStartOffset(int anchorOffset, float minTime)
        {
                int startOffset = anchorOffset;
                for (int offset = anchorOffset - 1; offset >= 0; --offset)
                {
                        InputFrameRecord record = GetHistoryRecord(offset);
                        if (!IsRecordWithinWindow(in record, minTime))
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
                if (runSign != 0 && stepSign != runSign)
                {
                        accumulatedDegrees = 0;
                }

                runSign = stepSign;
                accumulatedDegrees += Math.Abs(deltaSteps) * 45;
                return accumulatedDegrees >= requiredDegrees;
        }

        public bool MatchesSequenceBackward(
                int anchorOffset,
                float minTime,
                ReadOnlySpan<RelativeInputDirection> relativeSteps,
                InputDirection8 worldDoubleTapDirection,
                bool allowDiagonalTolerance
        )
        {
                int stepIndex = relativeSteps.IsEmpty ? 1 : relativeSteps.Length - 1;
                bool needsBounce = false;

                for (int offset = anchorOffset; offset >= 0; --offset)
                {
                        InputFrameRecord record = GetHistoryRecord(offset);
                        if (!IsRecordWithinWindow(in record, minTime))
                        {
                                break;
                        }

                        bool matches = MatchesSequenceStep(
                                in record,
                                relativeSteps,
                                stepIndex,
                                worldDoubleTapDirection,
                                allowDiagonalTolerance
                        );
                        bool bounceIfMatched = stepIndex > 0
                                && (relativeSteps.IsEmpty || relativeSteps[stepIndex - 1] == relativeSteps[stepIndex]);
                        if (TryAdvanceSequenceStep(ref stepIndex, ref needsBounce, matches, bounceIfMatched))
                        {
                                return true;
                        }
                }

                return false;
        }

        public static bool MatchesSequenceStep(
                in InputFrameRecord record,
                ReadOnlySpan<RelativeInputDirection> relativeSteps,
                int stepIndex,
                InputDirection8 worldDoubleTapDirection,
                bool allowDiagonalTolerance
        ) =>
                relativeSteps.IsEmpty
                        ? MatchesWorldDirection(record.WorldDirection, worldDoubleTapDirection, allowDiagonalTolerance)
                        : InputDirectionHelper.MatchesRelative(
                                record.WorldDirection,
                                relativeSteps[stepIndex],
                                record.FacingX,
                                allowDiagonalTolerance
                        );

        public static bool TryAdvanceSequenceStep(
                ref int stepIndex,
                ref bool needsBounce,
                bool matchesCurrentStep,
                bool requiresBounceAfterMatch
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

                stepIndex--;
                if (stepIndex < 0)
                {
                        return true;
                }

                needsBounce = requiresBounceAfterMatch;
                return false;
        }

        public static bool MatchesWorldDirection(
                InputDirection8 recorded,
                InputDirection8 target,
                bool allowDiagonalTolerance
        ) =>
                allowDiagonalTolerance
                        ? InputDirectionHelper.HasWorldDirectionComponent(recorded, target)
                        : recorded == target;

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
