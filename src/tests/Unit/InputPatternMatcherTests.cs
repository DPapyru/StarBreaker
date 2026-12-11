#nullable enable

using System;
using Microsoft.Xna.Framework;
using StarBreaker.Entities.Components;
using StarBreaker.Input;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 验证实体输入模式查询原语在旋转、相对序列、双击、修饰组合、蓄力前置及不同帧率时间窗下的行为。
/// </summary>
public sealed class InputPatternMatcherTests
{
        private static readonly Vector2 DirN = new(0f, -1f);
        private static readonly Vector2 DirNW = new(-1f, -1f);
        private static readonly Vector2 DirW = new(-1f, 0f);
        private static readonly Vector2 DirSW = new(-1f, 1f);
        private static readonly Vector2 DirS = new(0f, 1f);
        private static readonly Vector2 DirSE = new(1f, 1f);
        private static readonly Vector2 DirE = new(1f, 0f);
        private static readonly Vector2 DirNE = new(1f, -1f);

        /// <summary>
        /// 验证 1 圈旋转在纯四向、含斜向、顺逆时针、任意起手、中立间隙及纯方向触发下的命中与参数校验。
        /// </summary>
        [Fact]
        public void MatchesSpin_OneTurn_SupportsCardinalDiagonalBothSensesAndPureDirection()
        {
                var cardinalCcw = new EntityInputComponent();
                FeedDirections(cardinalCcw, 0.04f, DirN, DirW, DirS);
                cardinalCcw.UpdateFrame(0.04f, DirE, (uint)EntityActionIntent.Attack);

                InputMatchResult ccwMatch = cardinalCcw.MatchesSpin(1, 0.5f, EntityActionIntent.Attack);
                Assert.True(ccwMatch.Matched);
                Assert.Equal((uint)EntityActionIntent.Attack, ccwMatch.TriggerActionMask);

                var diagonalAndNeutral = new EntityInputComponent();
                FeedDirections(diagonalAndNeutral, 0.03f, DirN, DirNW, Vector2.Zero, DirW, DirSW, DirS, DirSE, DirE);
                diagonalAndNeutral.UpdateFrame(0.03f, Vector2.Zero, (uint)EntityActionIntent.Attack);
                Assert.True(diagonalAndNeutral.MatchesSpin(1, 0.5f, EntityActionIntent.Attack).Matched);

                var clockwiseNonWStart = new EntityInputComponent();
                FeedDirections(clockwiseNonWStart, 0.04f, DirE, DirS, DirW);
                clockwiseNonWStart.UpdateFrame(0.04f, DirN, (uint)EntityActionIntent.Attack);
                Assert.True(clockwiseNonWStart.MatchesSpin(1, 0.5f, EntityActionIntent.Attack).Matched);

                var pureSpin = new EntityInputComponent();
                FeedDirections(pureSpin, 0.04f, DirN, DirW, DirS, DirE, Vector2.Zero);
                InputMatchResult pureMatch = pureSpin.MatchesSpin(1, 0.5f, EntityActionIntent.None, bufferSeconds: 0.15f);
                Assert.True(pureMatch.Matched);
                Assert.Equal(0u, pureMatch.TriggerActionMask);
                Assert.Equal(0L, pureSpin.ConsumedSequenceId);

                Assert.False(pureSpin.MatchesSpin(0, 0.5f).Matched);
                Assert.False(pureSpin.MatchesSpin(1, -0.1f).Matched);
                Assert.False(pureSpin.MatchesSpin(1, 0.5f, bufferSeconds: -0.1f).Matched);
                Assert.False(pureSpin.MatchesSpin(1, 0.5f, minDegreesOverride: 0).Matched);
                Assert.False(pureSpin.MatchesSpin(1, 0.5f, minDegreesOverride: 360).Matched);
                Assert.False(new EntityInputComponent().MatchesSpin(1, 0.5f).Matched);
        }

        /// <summary>
        /// 验证 2 圈旋转（630°）命中与优先级先判 2 圈再回退 1 圈及消费防重入行为。
        /// </summary>
        [Fact]
        public void MatchesSpin_TwoTurns_SupportsPriorityBeforeOneTurnAndFallback()
        {
                var twoTurnInput = new EntityInputComponent();
                FeedDirections(twoTurnInput, 0.04f, DirN, DirW, DirS, DirE, Vector2.Zero, DirN, DirW, DirS);
                twoTurnInput.UpdateFrame(0.04f, DirE, (uint)EntityActionIntent.Attack);

                InputMatchResult twoTurnResult = twoTurnInput.MatchesSpin(2, 0.8f, EntityActionIntent.Attack);
                InputMatchResult oneTurnPeek = twoTurnInput.MatchesSpin(1, 0.8f, EntityActionIntent.Attack);
                Assert.True(twoTurnResult.Matched);
                Assert.True(oneTurnPeek.Matched);
                Assert.Equal(0L, twoTurnInput.ConsumedSequenceId);

                twoTurnInput.Consume(twoTurnResult);
                Assert.False(twoTurnInput.MatchesSpin(2, 0.8f, EntityActionIntent.Attack).Matched);
                Assert.False(twoTurnInput.MatchesSpin(1, 0.8f, EntityActionIntent.Attack).Matched);

                var oneTurnOnly = new EntityInputComponent();
                FeedDirections(oneTurnOnly, 0.04f, DirN, DirW, DirS);
                oneTurnOnly.UpdateFrame(0.04f, DirE, (uint)EntityActionIntent.Attack);

                Assert.False(oneTurnOnly.MatchesSpin(2, 0.8f, EntityActionIntent.Attack).Matched);
                Assert.Equal(0L, oneTurnOnly.ConsumedSequenceId);
                Assert.True(oneTurnOnly.MatchesSpin(1, 0.8f, EntityActionIntent.Attack).Matched);
        }

        /// <summary>
        /// 验证来回抖动、180° 往返、半圈不足及时间窗或缓冲过期不会误判为旋转。
        /// </summary>
        [Fact]
        public void MatchesSpin_RejectsJitterPartialSpinsAndExpiredWindows()
        {
                var orthogonalJitter = new EntityInputComponent();
                FeedDirections(orthogonalJitter, 0.03f, DirN, DirE, DirN, DirE, DirN);
                orthogonalJitter.UpdateFrame(0.03f, DirE, (uint)EntityActionIntent.Attack);
                Assert.False(orthogonalJitter.MatchesSpin(1, 0.5f, EntityActionIntent.Attack).Matched);

                var oppositeJitter = new EntityInputComponent();
                FeedDirections(oppositeJitter, 0.03f, DirW, DirE, DirW, DirE, DirW);
                oppositeJitter.UpdateFrame(0.03f, DirE, (uint)EntityActionIntent.Attack);
                Assert.False(oppositeJitter.MatchesSpin(1, 0.5f, EntityActionIntent.Attack).Matched);

                var partialSpin = new EntityInputComponent();
                FeedDirections(partialSpin, 0.04f, DirN, DirW);
                partialSpin.UpdateFrame(0.04f, DirS, (uint)EntityActionIntent.Attack);
                Assert.False(partialSpin.MatchesSpin(1, 0.5f, EntityActionIntent.Attack).Matched);

                var expiredWindow = new EntityInputComponent();
                FeedDirections(expiredWindow, 0.1f, DirN, DirW, DirS, DirE);
                FeedIdle(expiredWindow, 0.1f, 5);
                expiredWindow.UpdateFrame(0.05f, Vector2.Zero, (uint)EntityActionIntent.Attack);
                Assert.False(expiredWindow.MatchesSpin(1, 0.4f, EntityActionIntent.Attack).Matched);

                expiredWindow.UpdateFrame(0.05f, DirN, 0u);
                FeedDirections(expiredWindow, 0.03f, DirW, DirS, DirE);
                InputMatchResult pureMatch = expiredWindow.MatchesSpin(1, 0.4f);
                Assert.True(pureMatch.Matched);
                expiredWindow.Consume(pureMatch);
                expiredWindow.UpdateFrame(0.03f, DirN, 0u);
                Assert.False(expiredWindow.MatchesSpin(1, 0.4f).Matched);
        }

        /// <summary>
        /// 验证面朝右/左下的相对方向序列（双击前进→后退+攻击）、斜向容错以及持续按住不回弹的负例。
        /// </summary>
        [Fact]
        public void MatchesSequence_SupportsFacingRightLeftDiagonalToleranceAndRejectsHold()
        {
                ReadOnlySpan<RelativeInputDirection> command =
                [
                        RelativeInputDirection.Forward,
                        RelativeInputDirection.Forward,
                        RelativeInputDirection.Back,
                ];

                var facingRight = new EntityInputComponent();
                facingRight.UpdateFrame(0.04f, DirE, 0u, facingX: 1);
                facingRight.UpdateFrame(0.04f, Vector2.Zero, 0u);
                facingRight.UpdateFrame(0.04f, DirE, 0u);
                facingRight.UpdateFrame(0.04f, DirW, (uint)EntityActionIntent.Attack);
                facingRight.UpdateFrame(0.04f, Vector2.Zero, 0u);

                InputMatchResult rightMatch = facingRight.MatchesSequence(command, 0.4f, EntityActionIntent.Attack);
                Assert.True(rightMatch.Matched);
                Assert.Equal((uint)EntityActionIntent.Attack, rightMatch.TriggerActionMask);

                var facingLeft = new EntityInputComponent();
                facingLeft.UpdateFrame(0.04f, DirW, 0u, facingX: -1);
                facingLeft.UpdateFrame(0.04f, Vector2.Zero, 0u);
                facingLeft.UpdateFrame(0.04f, DirW, 0u);
                facingLeft.UpdateFrame(0.04f, DirE, (uint)EntityActionIntent.Attack);

                Assert.True(facingLeft.MatchesSequence(command, 0.4f, EntityActionIntent.Attack).Matched);

                var diagonalInput = new EntityInputComponent();
                diagonalInput.UpdateFrame(0.04f, DirNE, 0u, facingX: 1);
                diagonalInput.UpdateFrame(0.04f, Vector2.Zero, 0u);
                diagonalInput.UpdateFrame(0.04f, DirSE, 0u);
                diagonalInput.UpdateFrame(0.04f, DirSW, (uint)EntityActionIntent.Attack);

                Assert.True(diagonalInput.MatchesSequence(command, 0.4f, EntityActionIntent.Attack, allowDiagonalTolerance: true).Matched);
                Assert.False(diagonalInput.MatchesSequence(command, 0.4f, EntityActionIntent.Attack, allowDiagonalTolerance: false).Matched);

                var heldWithoutBounce = new EntityInputComponent();
                heldWithoutBounce.UpdateFrame(0.04f, DirE, 0u, facingX: 1);
                heldWithoutBounce.UpdateFrame(0.04f, DirE, (uint)EntityActionIntent.Attack2);
                heldWithoutBounce.UpdateFrame(0.04f, DirE, 0u);
                heldWithoutBounce.UpdateFrame(0.04f, DirW, (uint)EntityActionIntent.Attack);
                Assert.False(heldWithoutBounce.MatchesSequence(command, 0.4f, EntityActionIntent.Attack).Matched);

                var pureSequence = new EntityInputComponent();
                pureSequence.UpdateFrame(0.04f, DirE, 0u, facingX: 1);
                pureSequence.UpdateFrame(0.04f, Vector2.Zero, 0u);
                pureSequence.UpdateFrame(0.04f, DirE, 0u);
                pureSequence.UpdateFrame(0.04f, DirW, 0u);
                Assert.True(pureSequence.MatchesSequence(command, 0.4f).Matched);
                Assert.False(pureSequence.MatchesSequence(ReadOnlySpan<RelativeInputDirection>.Empty, 0.4f).Matched);
        }

        /// <summary>
        /// 验证 #40 世界方向双击疾跑的中立回弹要求、斜向容错以及消费后防单次点击续接。
        /// </summary>
        [Fact]
        public void MatchesDoubleTap_RequiresBounceAndPreventsConsumedTapReuse()
        {
                var sprintInput = new EntityInputComponent();
                sprintInput.UpdateFrame(0.04f, DirE, 0u);
                sprintInput.UpdateFrame(0.04f, Vector2.Zero, 0u);
                sprintInput.UpdateFrame(0.04f, DirE, 0u);

                InputMatchResult firstTap = sprintInput.MatchesDoubleTap(InputDirection8.E, 0.3f);
                Assert.True(firstTap.Matched);
                Assert.Equal(0u, firstTap.TriggerActionMask);

                sprintInput.Consume(firstTap);
                sprintInput.UpdateFrame(0.04f, Vector2.Zero, 0u);
                sprintInput.UpdateFrame(0.04f, DirE, 0u);
                Assert.False(sprintInput.MatchesDoubleTap(InputDirection8.E, 0.3f).Matched);

                sprintInput.UpdateFrame(0.04f, Vector2.Zero, 0u);
                sprintInput.UpdateFrame(0.04f, DirE, 0u);
                Assert.True(sprintInput.MatchesDoubleTap(InputDirection8.E, 0.3f).Matched);

                var heldWiggle = new EntityInputComponent();
                heldWiggle.UpdateFrame(0.04f, DirE, 0u);
                heldWiggle.UpdateFrame(0.04f, DirNE, 0u);
                heldWiggle.UpdateFrame(0.04f, DirE, 0u);
                Assert.False(heldWiggle.MatchesDoubleTap(InputDirection8.E, 0.3f, allowDiagonalTolerance: true).Matched);
                Assert.True(heldWiggle.MatchesDoubleTap(InputDirection8.E, 0.3f, allowDiagonalTolerance: false).Matched);

                Assert.False(heldWiggle.MatchesDoubleTap(InputDirection8.Neutral, 0.3f).Matched);
        }

        /// <summary>
        /// 验证修饰键组合（minHoldSeconds = 0）支持按住动作键或方向键的同时触发攻击及释放后缓冲。
        /// </summary>
        [Fact]
        public void MatchesHoldAndTrigger_ZeroMinHold_SupportsActionAndDirectionModifiers()
        {
                var actionChord = new EntityInputComponent();
                actionChord.UpdateFrame(0.02f, Vector2.Zero, (uint)(EntityActionIntent.Attack2 | EntityActionIntent.Attack));
                actionChord.UpdateFrame(0.03f, Vector2.Zero, 0u);

                InputMatchResult actionMatch = actionChord.MatchesHoldAndTrigger(
                        EntityActionIntent.Attack2,
                        0f,
                        EntityActionIntent.Attack
                );
                Assert.True(actionMatch.Matched);
                Assert.Equal((uint)EntityActionIntent.Attack, actionMatch.TriggerActionMask);

                var dirChord = new EntityInputComponent();
                dirChord.UpdateFrame(0.02f, DirSW, (uint)EntityActionIntent.Attack, facingX: 1);

                Assert.True(dirChord.MatchesHoldAndTrigger(
                        InputHoldTarget.FromRelativeDirection(RelativeInputDirection.Back),
                        0f,
                        EntityActionIntent.Attack
                ).Matched);
                Assert.True(dirChord.MatchesHoldAndTrigger(
                        InputHoldTarget.FromRelativeDirection(RelativeInputDirection.Down),
                        0f,
                        EntityActionIntent.Attack
                ).Matched);
                Assert.False(dirChord.MatchesHoldAndTrigger(
                        InputHoldTarget.FromRelativeDirection(RelativeInputDirection.Forward),
                        0f,
                        EntityActionIntent.Attack
                ).Matched);
                Assert.False(dirChord.MatchesHoldAndTrigger(
                        InputHoldTarget.None,
                        0f,
                        EntityActionIntent.Attack
                ).Matched);
                Assert.False(dirChord.MatchesHoldAndTrigger(
                        EntityActionIntent.Attack2,
                        0f,
                        EntityActionIntent.None
                ).Matched);
        }

        /// <summary>
        /// 验证蓄力前置（minHoldSeconds > 0）对按住方向键与动作键的时长要求及松手后预输入缓冲命中。
        /// </summary>
        [Fact]
        public void MatchesHoldAndTrigger_PositiveMinHold_ValidatesChargeDurationAndBufferedRelease()
        {
                var dirCharge = new EntityInputComponent();
                for (int i = 0; i < 19; ++i)
                {
                        dirCharge.UpdateFrame(0.02f, DirW, 0u, facingX: 1);
                }

                dirCharge.UpdateFrame(0.02f, DirW, (uint)EntityActionIntent.Attack);
                dirCharge.UpdateFrame(0.02f, Vector2.Zero, 0u);

                InputHoldTarget backTarget = InputHoldTarget.FromRelativeDirection(RelativeInputDirection.Back);
                InputMatchResult dirMatch = dirCharge.MatchesHoldAndTrigger(backTarget, 0.4f, EntityActionIntent.Attack);
                Assert.True(dirMatch.Matched);

                var actionCharge = new EntityInputComponent();
                for (int i = 0; i < 19; ++i)
                {
                        actionCharge.UpdateFrame(0.02f, Vector2.Zero, (uint)EntityActionIntent.Jump);
                }

                actionCharge.UpdateFrame(0.02f, Vector2.Zero, (uint)(EntityActionIntent.Jump | EntityActionIntent.Attack));
                actionCharge.UpdateFrame(0.03f, Vector2.Zero, 0u);
                Assert.True(actionCharge.MatchesHoldAndTrigger(EntityActionIntent.Jump, 0.4f, EntityActionIntent.Attack).Matched);

                var underCharged = new EntityInputComponent();
                for (int i = 0; i < 15; ++i)
                {
                        underCharged.UpdateFrame(0.02f, DirW, 0u, facingX: 1);
                }

                underCharged.UpdateFrame(0.02f, DirW, (uint)EntityActionIntent.Attack);
                Assert.False(underCharged.MatchesHoldAndTrigger(backTarget, 0.4f, EntityActionIntent.Attack).Matched);

                var releasedBeforeTrigger = new EntityInputComponent();
                for (int i = 0; i < 22; ++i)
                {
                        releasedBeforeTrigger.UpdateFrame(0.02f, DirW, 0u, facingX: 1);
                }

                releasedBeforeTrigger.UpdateFrame(0.02f, Vector2.Zero, (uint)EntityActionIntent.Attack);
                Assert.False(releasedBeforeTrigger.MatchesHoldAndTrigger(backTarget, 0.4f, EntityActionIntent.Attack).Matched);
        }

        /// <summary>
        /// 验证特殊攻击预输入与招式优先级链：未命中查询不污染状态，显式消费后高低优先级均不再重复触发。
        /// </summary>
        [Fact]
        public void PriorityChain_And_SpecialAttackBuffer_PreserveHistoryUntilConsumed()
        {
                var input = new EntityInputComponent();
                FeedDirections(input, 0.04f, DirN, DirW, DirS);
                input.UpdateFrame(0.04f, DirE, (uint)EntityActionIntent.Attack);
                input.UpdateFrame(0.03f, Vector2.Zero, 0u);

                Assert.False(input.MatchesSpin(2, 0.8f, EntityActionIntent.Attack).Matched);
                Assert.False(input.MatchesHoldAndTrigger(EntityActionIntent.Jump, 0.4f, EntityActionIntent.Attack).Matched);
                Assert.Equal(0L, input.ConsumedSequenceId);

                InputMatchResult spinOne = input.MatchesSpin(1, 0.8f, EntityActionIntent.Attack);
                Assert.True(spinOne.Matched);
                Assert.True(input.HasBufferedPress(EntityActionIntent.Attack));

                input.Consume(spinOne);
                Assert.False(input.MatchesSpin(1, 0.8f, EntityActionIntent.Attack).Matched);
                Assert.False(input.HasBufferedPress(EntityActionIntent.Attack));

                input.UpdateFrame(0.02f, Vector2.Zero, (uint)EntityActionIntent.SpecialAttack);
                input.UpdateFrame(0.04f, Vector2.Zero, 0u);
                Assert.True(input.TryFindBufferedPress(EntityActionIntent.SpecialAttack, 0.15f, out InputMatchResult special));
                input.Consume(special);
                Assert.False(input.HasBufferedPress(EntityActionIntent.SpecialAttack));
        }

        /// <summary>
        /// 验证 30 FPS 与 60 FPS 下旋转、序列、双击与蓄力在相同秒级时间窗内保持一致的命中与过期行为。
        /// </summary>
        [Fact]
        public void TimeWindows_AreConsistentBetween30FpsAnd60Fps()
        {
                EntityInputComponent spin30 = CreateTimedSpinInput(1f / 30f, 3);
                EntityInputComponent spin60 = CreateTimedSpinInput(1f / 60f, 6);
                Assert.True(spin30.MatchesSpin(1, 0.5f, EntityActionIntent.Attack, bufferSeconds: 0.15f).Matched);
                Assert.True(spin60.MatchesSpin(1, 0.5f, EntityActionIntent.Attack, bufferSeconds: 0.15f).Matched);

                FeedIdle(spin30, 1f / 30f, 3);
                FeedIdle(spin60, 1f / 60f, 6);
                Assert.False(spin30.MatchesSpin(1, 0.5f, EntityActionIntent.Attack, bufferSeconds: 0.15f).Matched);
                Assert.False(spin60.MatchesSpin(1, 0.5f, EntityActionIntent.Attack, bufferSeconds: 0.15f).Matched);

                EntityInputComponent charge30 = CreateTimedChargeInput(1f / 30f, 12);
                EntityInputComponent charge60 = CreateTimedChargeInput(1f / 60f, 24);
                InputHoldTarget backTarget = InputHoldTarget.FromRelativeDirection(RelativeInputDirection.Back);
                Assert.True(charge30.MatchesHoldAndTrigger(backTarget, 0.4f, EntityActionIntent.Attack).Matched);
                Assert.True(charge60.MatchesHoldAndTrigger(backTarget, 0.4f, EntityActionIntent.Attack).Matched);

                EntityInputComponent shortCharge30 = CreateTimedChargeInput(1f / 30f, 11);
                EntityInputComponent shortCharge60 = CreateTimedChargeInput(1f / 60f, 22);
                Assert.False(shortCharge30.MatchesHoldAndTrigger(backTarget, 0.4f, EntityActionIntent.Attack).Matched);
                Assert.False(shortCharge60.MatchesHoldAndTrigger(backTarget, 0.4f, EntityActionIntent.Attack).Matched);

                ReadOnlySpan<RelativeInputDirection> seq = [RelativeInputDirection.Forward, RelativeInputDirection.Forward, RelativeInputDirection.Back];
                EntityInputComponent seq30 = CreateTimedSequenceInput(1f / 30f, 3);
                EntityInputComponent seq60 = CreateTimedSequenceInput(1f / 60f, 6);
                Assert.True(seq30.MatchesSequence(seq, 0.4f, EntityActionIntent.Attack).Matched);
                Assert.True(seq60.MatchesSequence(seq, 0.4f, EntityActionIntent.Attack).Matched);
        }

        private static void FeedDirections(EntityInputComponent input, float dt, params Vector2[] directions)
        {
                foreach (Vector2 dir in directions)
                {
                        input.UpdateFrame(dt, dir, 0u);
                }
        }

        private static void FeedIdle(EntityInputComponent input, float dt, int frames)
        {
                for (int i = 0; i < frames; ++i)
                {
                        input.UpdateFrame(dt, Vector2.Zero, 0u);
                }
        }

        private static EntityInputComponent CreateTimedSpinInput(float dt, int framesPerStep)
        {
                var input = new EntityInputComponent();
                Vector2[] dirs = [DirN, DirW, DirS];
                foreach (Vector2 dir in dirs)
                {
                        for (int i = 0; i < framesPerStep; ++i)
                        {
                                input.UpdateFrame(dt, dir, 0u);
                        }
                }

                input.UpdateFrame(dt, DirE, (uint)EntityActionIntent.Attack);
                FeedIdle(input, dt, framesPerStep);
                return input;
        }

        private static EntityInputComponent CreateTimedChargeInput(float dt, int totalHoldFrames)
        {
                var input = new EntityInputComponent();
                for (int i = 0; i < totalHoldFrames - 1; ++i)
                {
                        input.UpdateFrame(dt, DirW, 0u, facingX: 1);
                }

                input.UpdateFrame(dt, DirW, (uint)EntityActionIntent.Attack, facingX: 1);
                input.UpdateFrame(dt, Vector2.Zero, 0u);
                return input;
        }

        private static EntityInputComponent CreateTimedSequenceInput(float dt, int framesPerStep)
        {
                var input = new EntityInputComponent();
                Vector2[] steps = [DirE, Vector2.Zero, DirE];
                foreach (Vector2 dir in steps)
                {
                        for (int i = 0; i < framesPerStep; ++i)
                        {
                                input.UpdateFrame(dt, dir, 0u, facingX: 1);
                        }
                }

                input.UpdateFrame(dt, DirW, (uint)EntityActionIntent.Attack, facingX: 1);
                return input;
        }
}
