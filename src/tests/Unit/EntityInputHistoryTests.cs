#nullable enable

using System;
using Microsoft.Xna.Framework;
using StarBreaker.Entities.Components;
using StarBreaker.Input;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证实体输入方向工具、零分配历史缓冲、按住时长追踪以及纯只读预输入消费机制的单元测试。
/// </summary>
public sealed class EntityInputHistoryTests
{
        /// <summary>
        /// 验证 FNA 2D 坐标系下的 8 向量化、死区过滤、步长索引以及有符号旋转步差计算。
        /// </summary>
        [Fact]
        public void InputDirectionHelper_QuantizesVectorsAndComputesSignedDeltas()
        {
                Assert.Equal(InputDirection8.Neutral, InputDirectionHelper.FromVector(Vector2.Zero));
                Assert.Equal(InputDirection8.Neutral, InputDirectionHelper.FromVector(new Vector2(0.2f, 0f)));
                Assert.Equal(InputDirection8.Neutral, InputDirectionHelper.FromVector(new Vector2(float.NaN, 0f)));
                Assert.Equal(InputDirection8.N, InputDirectionHelper.FromVector(new Vector2(0f, -1f)));
                Assert.Equal(InputDirection8.NE, InputDirectionHelper.FromVector(new Vector2(1f, -1f)));
                Assert.Equal(InputDirection8.E, InputDirectionHelper.FromVector(new Vector2(1f, 0f)));
                Assert.Equal(InputDirection8.SE, InputDirectionHelper.FromVector(new Vector2(1f, 1f)));
                Assert.Equal(InputDirection8.S, InputDirectionHelper.FromVector(new Vector2(0f, 1f)));
                Assert.Equal(InputDirection8.SW, InputDirectionHelper.FromVector(new Vector2(-1f, 1f)));
                Assert.Equal(InputDirection8.W, InputDirectionHelper.FromVector(new Vector2(-1f, 0f)));
                Assert.Equal(InputDirection8.NW, InputDirectionHelper.FromVector(new Vector2(-1f, -1f)));
                Assert.Equal(InputDirection8.E, InputDirectionHelper.FromVector(new Vector2(0.05f, 0f), deadzone: 0f));

                Assert.Equal(-1, InputDirectionHelper.ToStepIndex(InputDirection8.Neutral));
                Assert.Equal(0, InputDirectionHelper.ToStepIndex(InputDirection8.N));
                Assert.Equal(7, InputDirectionHelper.ToStepIndex(InputDirection8.NW));

                Assert.Equal(1, InputDirectionHelper.SignedDeltaSteps(InputDirection8.N, InputDirection8.NE));
                Assert.Equal(2, InputDirectionHelper.SignedDeltaSteps(InputDirection8.N, InputDirection8.E));
                Assert.Equal(3, InputDirectionHelper.SignedDeltaSteps(InputDirection8.N, InputDirection8.SE));
                Assert.Equal(1, InputDirectionHelper.SignedDeltaSteps(InputDirection8.NW, InputDirection8.N));
                Assert.Equal(-1, InputDirectionHelper.SignedDeltaSteps(InputDirection8.N, InputDirection8.NW));
                Assert.Equal(-2, InputDirectionHelper.SignedDeltaSteps(InputDirection8.N, InputDirection8.W));
                Assert.Equal(-3, InputDirectionHelper.SignedDeltaSteps(InputDirection8.N, InputDirection8.SW));
                Assert.Equal(0, InputDirectionHelper.SignedDeltaSteps(InputDirection8.N, InputDirection8.S));
                Assert.Equal(0, InputDirectionHelper.SignedDeltaSteps(InputDirection8.NE, InputDirection8.SW));
                Assert.Equal(0, InputDirectionHelper.SignedDeltaSteps(InputDirection8.E, InputDirection8.E));
                Assert.Equal(0, InputDirectionHelper.SignedDeltaSteps(InputDirection8.Neutral, InputDirection8.E));
                Assert.Equal(0, InputDirectionHelper.SignedDeltaSteps(InputDirection8.E, InputDirection8.Neutral));
        }

        /// <summary>
        /// 验证面朝方向归一化、相对前后上下映射（含斜向容错开关）、世界方向分量检查及按住目标构造。
        /// </summary>
        [Fact]
        public void InputDirectionHelper_ResolvesRelativeAndWorldComponents()
        {
                Assert.Equal(-1, InputDirectionHelper.NormalizeFacingX(-5));
                Assert.Equal(1, InputDirectionHelper.NormalizeFacingX(0));
                Assert.Equal(1, InputDirectionHelper.NormalizeFacingX(3));

                Assert.True(InputDirectionHelper.MatchesRelative(InputDirection8.Neutral, RelativeInputDirection.Neutral, 1));
                Assert.False(InputDirectionHelper.MatchesRelative(InputDirection8.E, RelativeInputDirection.Neutral, 1));

                Assert.True(InputDirectionHelper.MatchesRelative(InputDirection8.E, RelativeInputDirection.Forward, 1));
                Assert.True(InputDirectionHelper.MatchesRelative(InputDirection8.NE, RelativeInputDirection.Forward, 1, allowDiagonalTolerance: true));
                Assert.False(InputDirectionHelper.MatchesRelative(InputDirection8.NE, RelativeInputDirection.Forward, 1, allowDiagonalTolerance: false));
                Assert.True(InputDirectionHelper.MatchesRelative(InputDirection8.W, RelativeInputDirection.Back, 1));
                Assert.True(InputDirectionHelper.MatchesRelative(InputDirection8.SW, RelativeInputDirection.Back, 1));

                Assert.True(InputDirectionHelper.MatchesRelative(InputDirection8.W, RelativeInputDirection.Forward, -1));
                Assert.True(InputDirectionHelper.MatchesRelative(InputDirection8.NW, RelativeInputDirection.Forward, -1));
                Assert.True(InputDirectionHelper.MatchesRelative(InputDirection8.E, RelativeInputDirection.Back, -1));

                Assert.True(InputDirectionHelper.MatchesRelative(InputDirection8.NE, RelativeInputDirection.Up, 1));
                Assert.False(InputDirectionHelper.MatchesRelative(InputDirection8.NE, RelativeInputDirection.Up, 1, allowDiagonalTolerance: false));
                Assert.True(InputDirectionHelper.MatchesRelative(InputDirection8.SW, RelativeInputDirection.Down, 1));

                Assert.True(InputDirectionHelper.HasWorldDirectionComponent(InputDirection8.NE, InputDirection8.N));
                Assert.True(InputDirectionHelper.HasWorldDirectionComponent(InputDirection8.NE, InputDirection8.E));
                Assert.True(InputDirectionHelper.HasWorldDirectionComponent(InputDirection8.NE, InputDirection8.NE));
                Assert.False(InputDirectionHelper.HasWorldDirectionComponent(InputDirection8.N, InputDirection8.NE));
                Assert.False(InputDirectionHelper.HasWorldDirectionComponent(InputDirection8.NE, InputDirection8.W));
                Assert.False(InputDirectionHelper.HasWorldDirectionComponent(InputDirection8.Neutral, InputDirection8.N));
                Assert.False(InputDirectionHelper.HasWorldDirectionComponent(InputDirection8.N, InputDirection8.Neutral));

                Assert.True(InputHoldTarget.FromActionMask(0u).IsNone);
                Assert.True(InputHoldTarget.FromWorldDirection(InputDirection8.Neutral).IsNone);
                Assert.True(InputHoldTarget.FromRelativeDirection(RelativeInputDirection.Neutral).IsNone);
                Assert.Equal(InputHoldTargetKind.Action, InputHoldTarget.FromActionMask((uint)EntityActionIntent.Attack).Kind);
                Assert.Equal(InputHoldTargetKind.WorldDirection, InputHoldTarget.FromWorldDirection(InputDirection8.W).Kind);
                Assert.Equal(InputHoldTargetKind.RelativeDirection, InputHoldTarget.FromRelativeDirection(RelativeInputDirection.Forward).Kind);
        }

        /// <summary>
        /// 验证非玩家实体可绕开 InputSystem 直接通过 UpdateFrame 喂入逻辑帧并去重记录转换历史。
        /// </summary>
        [Fact]
        public void UpdateFrame_SupportsDirectNonPlayerInputWithoutInputSystem()
        {
                var aiInput = new EntityInputComponent();

                Assert.Throws<ArgumentOutOfRangeException>(() => new EntityInputComponent(0));
                Assert.Throws<ArgumentOutOfRangeException>(() => aiInput.UpdateFrame(-0.01f, Vector2.Zero, 0u));
                Assert.Throws<ArgumentOutOfRangeException>(() => aiInput.CommitFrame(float.NaN));

                aiInput.UpdateFrame(1f / 60f, Vector2.Zero, 0u);
                Assert.Equal(1, aiInput.HistoryCount);
                Assert.Equal(1L, aiInput.GetHistoryRecord(0).SequenceId);
                Assert.Equal(InputDirection8.Neutral, aiInput.GetHistoryRecord(0).WorldDirection);

                aiInput.UpdateFrame(1f / 60f, Vector2.Zero, 0u);
                Assert.Equal(1, aiInput.HistoryCount);

                aiInput.UpdateFrame(1f / 60f, new Vector2(1f, 0f), (uint)EntityActionIntent.Attack, facingX: -1);
                Assert.Equal(2, aiInput.HistoryCount);
                Assert.Equal(-1, aiInput.FacingX);
                Assert.Equal(InputDirection8.E, aiInput.CurrentWorldDirection);
                Assert.True(aiInput.IsPressed(EntityActionIntent.Attack));

                InputFrameRecord latest = aiInput.GetHistoryRecord(1);
                Assert.Equal(2L, latest.SequenceId);
                Assert.Equal(-1, latest.FacingX);
                Assert.Equal(InputDirection8.E, latest.WorldDirection);
                Assert.Equal((uint)EntityActionIntent.Attack, latest.HeldActions);
                Assert.Equal((uint)EntityActionIntent.Attack, latest.PressedActions);
                Assert.Equal(0u, latest.ReleasedActions);

                aiInput.UpdateFrame(1f / 60f, new Vector2(1f, 0f), (uint)EntityActionIntent.Attack);
                Assert.Equal(2, aiInput.HistoryCount);
                Assert.Equal(-1, aiInput.FacingX);
                Assert.False(aiInput.IsPressed(EntityActionIntent.Attack));
                Assert.True(aiInput.IsHeld(EntityActionIntent.Attack));
        }

        /// <summary>
        /// 验证 30 FPS 与 60 FPS 在按秒计时下的按住时长统计与预输入缓冲时间窗表现一致。
        /// </summary>
        [Fact]
        public void TimeWindows_RemainConsistentBetween30FpsAnd60Fps()
        {
                var input30 = new EntityInputComponent();
                var input60 = new EntityInputComponent();

                for (int i = 0; i < 15; ++i)
                {
                        input30.UpdateFrame(1f / 30f, Vector2.Zero, (uint)EntityActionIntent.Attack2);
                }

                for (int i = 0; i < 30; ++i)
                {
                        input60.UpdateFrame(1f / 60f, Vector2.Zero, (uint)EntityActionIntent.Attack2);
                }

                Assert.Equal(0.5f, input30.GetHoldDuration(EntityActionIntent.Attack2), 3);
                Assert.Equal(0.5f, input60.GetHoldDuration(EntityActionIntent.Attack2), 3);

                input30.UpdateFrame(1f / 30f, Vector2.Zero, (uint)EntityActionIntent.SpecialAttack);
                input60.UpdateFrame(1f / 60f, Vector2.Zero, (uint)EntityActionIntent.SpecialAttack);
                Assert.Equal(0.5f, input30.GetLastHoldDuration(EntityActionIntent.Attack2), 3);
                Assert.Equal(0.5f, input60.GetLastHoldDuration(EntityActionIntent.Attack2), 3);

                for (int i = 0; i < 3; ++i)
                {
                        input30.UpdateFrame(1f / 30f, Vector2.Zero, 0u);
                }

                for (int i = 0; i < 6; ++i)
                {
                        input60.UpdateFrame(1f / 60f, Vector2.Zero, 0u);
                }

                Assert.True(input30.HasBufferedPress(EntityActionIntent.SpecialAttack, 0.15f));
                Assert.True(input60.HasBufferedPress(EntityActionIntent.SpecialAttack, 0.15f));

                for (int i = 0; i < 3; ++i)
                {
                        input30.UpdateFrame(1f / 30f, Vector2.Zero, 0u);
                }

                for (int i = 0; i < 6; ++i)
                {
                        input60.UpdateFrame(1f / 60f, Vector2.Zero, 0u);
                }

                Assert.False(input30.HasBufferedPress(EntityActionIntent.SpecialAttack, 0.15f));
                Assert.False(input60.HasBufferedPress(EntityActionIntent.SpecialAttack, 0.15f));
        }

        /// <summary>
        /// 验证动作键、世界 4 向及相对前后方向的按住时长、松手保留时长与历史时刻按住回溯计算。
        /// </summary>
        [Fact]
        public void HoldDurations_TrackActionsDirectionsAndBufferedHistoryAfterRelease()
        {
                var input = new EntityInputComponent();

                for (int i = 0; i < 10; ++i)
                {
                        input.UpdateFrame(0.1f, Vector2.Zero, 0u);
                }

                input.UpdateFrame(0.2f, new Vector2(0f, -1f), (uint)EntityActionIntent.Attack2, facingX: 1);
                input.UpdateFrame(0.3f, new Vector2(1f, -1f), (uint)EntityActionIntent.Attack2);

                Assert.Equal(0.5f, input.GetHoldDuration(EntityActionIntent.Attack2), 3);
                Assert.Equal(0.5f, input.GetHoldDuration(InputHoldTarget.FromWorldDirection(InputDirection8.N)), 3);
                Assert.Equal(0.3f, input.GetHoldDuration(InputHoldTarget.FromWorldDirection(InputDirection8.E)), 3);
                Assert.Equal(0.3f, input.GetHoldDuration(InputHoldTarget.FromRelativeDirection(RelativeInputDirection.Forward)), 3);
                Assert.Equal(0.5f, input.GetHoldDuration(InputHoldTarget.FromRelativeDirection(RelativeInputDirection.Up)), 3);

                input.UpdateFrame(0.05f, new Vector2(1f, -1f), (uint)(EntityActionIntent.Attack2 | EntityActionIntent.Attack));
                int attackOffset = input.HistoryCount - 1;

                input.UpdateFrame(0.05f, new Vector2(1f, -1f), 0u, facingX: -1);

                Assert.Equal(0f, input.GetHoldDuration(EntityActionIntent.Attack2));
                Assert.Equal(0.55f, input.GetLastHoldDuration(EntityActionIntent.Attack2), 3);
                Assert.Equal(0f, input.GetHoldDuration(InputHoldTarget.FromRelativeDirection(RelativeInputDirection.Forward)));
                Assert.Equal(0.35f, input.GetLastHoldDuration(InputHoldTarget.FromRelativeDirection(RelativeInputDirection.Forward)), 3);
                Assert.Equal(0.05f, input.GetHoldDuration(InputHoldTarget.FromRelativeDirection(RelativeInputDirection.Back)), 3);
                Assert.Equal(0.40f, input.GetHoldDuration(InputHoldTarget.FromWorldDirection(InputDirection8.E)), 3);

                Assert.Equal(0.55f, input.GetHoldDurationAtRecord(EntityInputComponent.CreateHoldTarget(EntityActionIntent.Attack2), attackOffset), 3);
                Assert.Equal(0.55f, input.GetHoldDurationAtRecord(InputHoldTarget.FromWorldDirection(InputDirection8.N), attackOffset), 3);
                Assert.Equal(0.35f, input.GetHoldDurationAtRecord(InputHoldTarget.FromRelativeDirection(RelativeInputDirection.Forward), attackOffset), 3);
                Assert.Equal(0f, input.GetHoldDurationAtRecord(InputHoldTarget.FromWorldDirection(InputDirection8.S), attackOffset));
                Assert.Equal(0f, input.GetHoldDurationAtRecord(InputHoldTarget.None, attackOffset));
                Assert.Equal(0f, input.GetHoldDurationAtRecord(EntityInputComponent.CreateHoldTarget(EntityActionIntent.Attack2), -1));
                Assert.Equal(0f, input.GetHoldDurationAtRecord(EntityInputComponent.CreateHoldTarget(EntityActionIntent.Attack2), 999));

                Assert.True(EntityInputComponent.IsHoldTargetActive(
                        InputHoldTarget.FromRelativeDirection(RelativeInputDirection.Back),
                        InputDirection8.E,
                        -1,
                        0u
                ));
                Assert.Throws<ArgumentOutOfRangeException>(() => input.GetHistoryRecord(input.HistoryCount));
        }

        /// <summary>
        /// 验证超过默认环形缓冲容量的输入切换会正确回绕并保持 SequenceId 单调递增与最旧到最新顺序。
        /// </summary>
        [Fact]
        public void RingBuffer_WrapsAroundOverCapacityWhilePreservingMonotonicOrder()
        {
                var input = new EntityInputComponent();
                const int totalTransitions = 160;

                for (int i = 0; i < totalTransitions; ++i)
                {
                        Vector2 move = (i & 1) == 0 ? new Vector2(1f, 0f) : new Vector2(-1f, 0f);
                        uint actions = (i % 4) == 0 ? (uint)EntityActionIntent.Jump : 0u;
                        input.UpdateFrame(1f / 60f, move, actions);
                }

                Assert.Equal(EntityInputComponent.DefaultHistoryCapacity, input.HistoryCount);

                long expectedFirstSeq = totalTransitions - EntityInputComponent.DefaultHistoryCapacity + 1L;
                InputFrameRecord oldest = input.GetHistoryRecord(0);
                InputFrameRecord newest = input.GetHistoryRecord(input.HistoryCount - 1);
                Assert.Equal(expectedFirstSeq, oldest.SequenceId);
                Assert.Equal(totalTransitions, newest.SequenceId);

                for (int i = 1; i < input.HistoryCount; ++i)
                {
                        InputFrameRecord previous = input.GetHistoryRecord(i - 1);
                        InputFrameRecord current = input.GetHistoryRecord(i);
                        Assert.Equal(previous.SequenceId + 1L, current.SequenceId);
                        Assert.True(current.Time >= previous.Time);
                }

                Assert.False(input.TryGetHistoryRecord(-1, out _));
                Assert.False(input.TryGetHistoryRecord(input.HistoryCount, out _));
        }

        /// <summary>
        /// 验证预输入缓冲查询保持纯只读不修改状态，且显式消费后不再重复命中旧触发但仍允许新按压命中。
        /// </summary>
        [Fact]
        public void BufferedPress_IsReadOnlyUntilExplicitlyConsumed()
        {
                var input = new EntityInputComponent();

                input.UpdateFrame(0.02f, Vector2.Zero, (uint)EntityActionIntent.Attack);
                input.UpdateFrame(0.04f, Vector2.Zero, 0u);

                Assert.True(input.HasBufferedPress(EntityActionIntent.Attack));
                Assert.True(input.TryFindBufferedPress(EntityActionIntent.Attack, EntityInputComponent.DefaultBufferSeconds, out InputMatchResult firstRead));
                Assert.True(input.TryFindBufferedPress(EntityActionIntent.Attack, EntityInputComponent.DefaultBufferSeconds, out InputMatchResult secondRead));
                Assert.Equal(firstRead, secondRead);
                Assert.Equal(0L, input.ConsumedSequenceId);

                input.Consume(InputMatchResult.None);
                Assert.Equal(0L, input.ConsumedSequenceId);
                Assert.True(input.HasBufferedPress(EntityActionIntent.Attack));

                input.Consume(firstRead);
                Assert.Equal(firstRead.ConsumedSequenceId, input.ConsumedSequenceId);
                Assert.False(input.HasBufferedPress(EntityActionIntent.Attack));
                Assert.False(input.TryFindBufferedPress(EntityActionIntent.Attack, EntityInputComponent.DefaultBufferSeconds, out _));

                input.UpdateFrame(0.02f, Vector2.Zero, (uint)EntityActionIntent.SpecialAttack);
                Assert.True(input.TryFindBufferedPress(EntityActionIntent.SpecialAttack, EntityInputComponent.DefaultBufferSeconds, out InputMatchResult specialMatch));
                Assert.True(specialMatch.Matched);
                Assert.True(specialMatch.ConsumedSequenceId > firstRead.ConsumedSequenceId);

                input.ConsumeUpTo(firstRead.ConsumedSequenceId);
                Assert.Equal(firstRead.ConsumedSequenceId, input.ConsumedSequenceId);
                Assert.True(input.HasBufferedPress(EntityActionIntent.SpecialAttack));

                input.Consume(specialMatch);
                Assert.False(input.HasBufferedPress(EntityActionIntent.SpecialAttack));
        }
}
