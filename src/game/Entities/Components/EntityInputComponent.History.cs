#nullable enable

using System;
using StarBreaker.Input;

namespace StarBreaker.Entities.Components;

public sealed partial class EntityInputComponent
{
        public const int WorldDirectionSlotCount = 8;
        public const int RelativeHorizontalSlotCount = 2;
        public const float BufferTimeEpsilon = 1e-5f;

        public readonly InputFrameRecord[] _history;
        public readonly float[] _historyFrameStartTimes;
        public readonly float[] _actionHoldDurations = new float[ActionSlotCount];
        public readonly float[] _actionLastHoldDurations = new float[ActionSlotCount];
        public readonly float[] _worldDirectionHoldDurations = new float[WorldDirectionSlotCount];
        public readonly float[] _worldDirectionLastHoldDurations = new float[WorldDirectionSlotCount];
        public readonly float[] _relativeHoldDurations = new float[RelativeHorizontalSlotCount];
        public readonly float[] _relativeLastHoldDurations = new float[RelativeHorizontalSlotCount];

        public int _historyHead;
        public int _historyCount;
        public long _nextSequenceId;
        public InputDirection8 _lastRecordedDirection;
        public int _lastRecordedFacingX = 1;
        public uint _lastRecordedHeldActions;
        public uint _previousTrackedActions;
        public byte _previousTrackedWorldDirections;
        public byte _previousTrackedRelative;

        public int HistoryCount => _historyCount;

        public static InputHoldTarget CreateHoldTarget(EntityActionIntent action) =>
                InputHoldTarget.FromActionMask((uint)action);

        public static bool IsHoldTargetActive(
                InputHoldTarget target,
                InputDirection8 worldDir,
                int facingX,
                uint heldActions
        )
        {
                return target.Kind switch
                {
                        InputHoldTargetKind.Action => (heldActions & target.ActionMask) != 0u,
                        InputHoldTargetKind.WorldDirection => InputDirectionHelper.HasWorldDirectionComponent(
                                worldDir,
                                target.WorldDirection
                        ),
                        InputHoldTargetKind.RelativeDirection => target.RelativeDirection != RelativeInputDirection.Neutral
                                && InputDirectionHelper.MatchesRelative(worldDir, target.RelativeDirection, facingX),
                        _ => false,
                };
        }

        public bool TryGetHistoryRecord(int offsetFromOldest, out InputFrameRecord record)
        {
                if ((uint)offsetFromOldest >= (uint)_historyCount)
                {
                        record = default;
                        return false;
                }

                record = _history[GetPhysicalHistoryIndex(offsetFromOldest)];
                return true;
        }

        public InputFrameRecord GetHistoryRecord(int offsetFromOldest)
        {
                if (!TryGetHistoryRecord(offsetFromOldest, out InputFrameRecord record))
                {
                        throw new ArgumentOutOfRangeException(nameof(offsetFromOldest));
                }

                return record;
        }

        public float GetHoldDuration(EntityActionIntent action) => GetHoldDuration(CreateHoldTarget(action));

        public float GetLastHoldDuration(EntityActionIntent action) => GetLastHoldDuration(CreateHoldTarget(action));

        public float GetHoldDuration(InputHoldTarget target) =>
                ReadHoldDuration(
                        target,
                        _actionHoldDurations,
                        _worldDirectionHoldDurations,
                        _relativeHoldDurations
                );

        public float GetLastHoldDuration(InputHoldTarget target) =>
                ReadHoldDuration(
                        target,
                        _actionLastHoldDurations,
                        _worldDirectionLastHoldDurations,
                        _relativeLastHoldDurations
                );

        public float GetHoldDurationAtRecord(InputHoldTarget target, int offsetFromOldest)
        {
                if (target.Kind == InputHoldTargetKind.None || !TryGetHistoryRecord(offsetFromOldest, out InputFrameRecord targetRecord))
                {
                        return 0f;
                }

                if (!IsHoldTargetActive(target, targetRecord.WorldDirection, targetRecord.FacingX, targetRecord.HeldActions))
                {
                        return 0f;
                }

                int earliestOffset = offsetFromOldest;
                for (int offset = offsetFromOldest - 1; offset >= 0; --offset)
                {
                        InputFrameRecord previous = GetHistoryRecord(offset);
                        if (!IsHoldTargetActive(target, previous.WorldDirection, previous.FacingX, previous.HeldActions))
                        {
                                break;
                        }

                        earliestOffset = offset;
                }

                float startTime = _historyFrameStartTimes[GetPhysicalHistoryIndex(earliestOffset)];
                return MathF.Max(0f, targetRecord.Time - startTime);
        }

        public bool HasBufferedPress(EntityActionIntent action, float bufferSeconds = DefaultBufferSeconds) =>
                TryFindBufferedPress(action, bufferSeconds, out _);

        public bool TryFindBufferedPress(
                EntityActionIntent action,
                float bufferSeconds,
                out InputMatchResult result
        )
        {
                uint actionMask = (uint)action;
                if (actionMask == 0u || !float.IsFinite(bufferSeconds) || bufferSeconds < 0f)
                {
                        result = InputMatchResult.None;
                        return false;
                }

                for (int offset = _historyCount - 1; offset >= 0; --offset)
                {
                        InputFrameRecord record = GetHistoryRecord(offset);
                        if (record.SequenceId <= _consumedSequenceId)
                        {
                                break;
                        }

                        if (_elapsedTime - record.Time > bufferSeconds + BufferTimeEpsilon)
                        {
                                break;
                        }

                        uint matchedActions = record.PressedActions & actionMask;
                        if (matchedActions != 0u)
                        {
                                result = new InputMatchResult(true, record.SequenceId, matchedActions, record.Time);
                                return true;
                        }
                }

                result = InputMatchResult.None;
                return false;
        }

        public void Consume(InputMatchResult result)
        {
                if (!result.Matched)
                {
                        return;
                }

                ConsumeUpTo(result.ConsumedSequenceId);
        }

        public void ConsumeUpTo(long sequenceId)
        {
                if (sequenceId > _consumedSequenceId)
                {
                        _consumedSequenceId = sequenceId;
                }
        }

        public void RecordFrameHistory(InputDirection8 worldDirection, float dt)
        {
                uint pressedActions = HeldActions & ~PreviousActions;
                uint releasedActions = ~HeldActions & PreviousActions;
                if (!ShouldRecordTransition(worldDirection, pressedActions, releasedActions))
                {
                        return;
                }

                long sequenceId = ++_nextSequenceId;
                var record = new InputFrameRecord(
                        sequenceId,
                        _elapsedTime,
                        worldDirection,
                        _facingX,
                        HeldActions,
                        pressedActions,
                        releasedActions
                );
                PushHistoryRecord(in record, MathF.Max(0f, _elapsedTime - dt));
                _lastRecordedDirection = worldDirection;
                _lastRecordedFacingX = _facingX;
                _lastRecordedHeldActions = HeldActions;
        }

        public bool ShouldRecordTransition(
                InputDirection8 worldDirection,
                uint pressedActions,
                uint releasedActions
        )
        {
                return _historyCount == 0
                        || worldDirection != _lastRecordedDirection
                        || _facingX != _lastRecordedFacingX
                        || HeldActions != _lastRecordedHeldActions
                        || pressedActions != 0u
                        || releasedActions != 0u;
        }

        public void PushHistoryRecord(in InputFrameRecord record, float frameStartTime)
        {
                int writeIndex;
                if (_historyCount < _history.Length)
                {
                        writeIndex = GetPhysicalHistoryIndex(_historyCount);
                        _historyCount++;
                }
                else
                {
                        writeIndex = _historyHead;
                        _historyHead = (_historyHead + 1) % _history.Length;
                }

                _history[writeIndex] = record;
                _historyFrameStartTimes[writeIndex] = frameStartTime;
        }

        public int GetPhysicalHistoryIndex(int offsetFromOldest) =>
                (_historyHead + offsetFromOldest) % _history.Length;

        public void UpdateHoldDurations(float dt, InputDirection8 worldDirection)
        {
                UpdateActionHolds(dt);
                UpdateWorldDirectionHolds(dt, worldDirection);
                UpdateRelativeHolds(dt, worldDirection);
        }

        public void UpdateActionHolds(float dt)
        {
                for (int i = 0; i < ActionSlotCount; ++i)
                {
                        uint bit = 1u << i;
                        UpdateHoldSlot(
                                (HeldActions & bit) != 0u,
                                (_previousTrackedActions & bit) != 0u,
                                dt,
                                ref _actionHoldDurations[i],
                                ref _actionLastHoldDurations[i]
                        );
                }

                _previousTrackedActions = HeldActions;
        }

        public void UpdateWorldDirectionHolds(float dt, InputDirection8 worldDirection)
        {
                byte activeMask = 0;
                for (int i = 0; i < WorldDirectionSlotCount; ++i)
                {
                        var direction = (InputDirection8)(i + 1);
                        bool isActive = InputDirectionHelper.HasWorldDirectionComponent(worldDirection, direction);
                        byte bit = (byte)(1 << i);
                        if (isActive)
                        {
                                activeMask |= bit;
                        }

                        UpdateHoldSlot(
                                isActive,
                                (_previousTrackedWorldDirections & bit) != 0,
                                dt,
                                ref _worldDirectionHoldDurations[i],
                                ref _worldDirectionLastHoldDurations[i]
                        );
                }

                _previousTrackedWorldDirections = activeMask;
        }

        public void UpdateRelativeHolds(float dt, InputDirection8 worldDirection)
        {
                bool forwardActive = InputDirectionHelper.MatchesRelative(
                        worldDirection,
                        RelativeInputDirection.Forward,
                        _facingX
                );
                bool backActive = InputDirectionHelper.MatchesRelative(
                        worldDirection,
                        RelativeInputDirection.Back,
                        _facingX
                );
                UpdateHoldSlot(
                        forwardActive,
                        (_previousTrackedRelative & 1) != 0,
                        dt,
                        ref _relativeHoldDurations[0],
                        ref _relativeLastHoldDurations[0]
                );
                UpdateHoldSlot(
                        backActive,
                        (_previousTrackedRelative & 2) != 0,
                        dt,
                        ref _relativeHoldDurations[1],
                        ref _relativeLastHoldDurations[1]
                );
                _previousTrackedRelative = (byte)((forwardActive ? 1 : 0) | (backActive ? 2 : 0));
        }

        public static void UpdateHoldSlot(
                bool isActive,
                bool wasActive,
                float dt,
                ref float holdDuration,
                ref float lastHoldDuration
        )
        {
                if (isActive)
                {
                        holdDuration += dt;
                        return;
                }

                if (wasActive)
                {
                        lastHoldDuration = holdDuration;
                        holdDuration = 0f;
                }
        }

        public static float ReadHoldDuration(
                InputHoldTarget target,
                float[] actionDurations,
                float[] worldDurations,
                float[] relativeDurations
        )
        {
                return target.Kind switch
                {
                        InputHoldTargetKind.Action => ReadActionMaskDuration(target.ActionMask, actionDurations),
                        InputHoldTargetKind.WorldDirection => ReadWorldDirectionDuration(
                                target.WorldDirection,
                                worldDurations
                        ),
                        InputHoldTargetKind.RelativeDirection => ReadRelativeDuration(
                                target.RelativeDirection,
                                worldDurations,
                                relativeDurations
                        ),
                        _ => 0f,
                };
        }

        public static float ReadActionMaskDuration(uint actionMask, float[] actionDurations)
        {
                float maxDuration = 0f;
                for (int i = 0; i < ActionSlotCount; ++i)
                {
                        if ((actionMask & (1u << i)) != 0u && actionDurations[i] > maxDuration)
                        {
                                maxDuration = actionDurations[i];
                        }
                }

                return maxDuration;
        }

        public static float ReadWorldDirectionDuration(InputDirection8 direction, float[] worldDurations)
        {
                int index = InputDirectionHelper.ToStepIndex(direction);
                return index >= 0 ? worldDurations[index] : 0f;
        }

        public static float ReadRelativeDuration(
                RelativeInputDirection direction,
                float[] worldDurations,
                float[] relativeDurations
        )
        {
                return direction switch
                {
                        RelativeInputDirection.Forward => relativeDurations[0],
                        RelativeInputDirection.Back => relativeDurations[1],
                        RelativeInputDirection.Up => worldDurations[0],
                        RelativeInputDirection.Down => worldDurations[4],
                        _ => 0f,
                };
        }

        public void ResetHistoryAndHolds()
        {
                _historyHead = 0;
                _historyCount = 0;
                _nextSequenceId = 0;
                _lastRecordedDirection = InputDirection8.Neutral;
                _lastRecordedFacingX = 1;
                _lastRecordedHeldActions = 0;
                _previousTrackedActions = 0;
                _previousTrackedWorldDirections = 0;
                _previousTrackedRelative = 0;
                Array.Clear(_history);
                Array.Clear(_historyFrameStartTimes);
                Array.Clear(_actionHoldDurations);
                Array.Clear(_actionLastHoldDurations);
                Array.Clear(_worldDirectionHoldDurations);
                Array.Clear(_worldDirectionLastHoldDurations);
                Array.Clear(_relativeHoldDurations);
                Array.Clear(_relativeLastHoldDurations);
        }
}
