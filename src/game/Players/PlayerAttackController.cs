#nullable enable

using System;
using Microsoft.Xna.Framework;
using StarBreaker.Entities.Components;
using StarBreaker.Input;
using static StarBreaker.Players.PlayerAttackCatalog;

namespace StarBreaker.Players;

public sealed class PlayerAttackController
{
        public PlayerAttackCatalog Catalog { get; }
        public PlayerAttackMove Move { get; set; }
        public PlayerAttackPhase Phase { get; set; }
        public float PhaseElapsed { get; set; }
        public PlayerAttackId _bufferedNext;
        public long _recoveryStartSequenceId;
        public PlayerPoseKey _startPose;
        public PlayerAttackSample CurrentSample => new(Move.Id, Phase, SamplePose());

        public PlayerAttackController(PlayerAttackCatalog? catalog = null) => Catalog = catalog ?? Default;

        public PlayerAttackStep Update(EntityInputComponent input, PlayerLocomotion motion, bool isGrounded, float dt)
        {
                if (Phase != PlayerAttackPhase.None)
                        Advance(input, motion, dt);

                if (Phase == PlayerAttackPhase.None)
                {
                        if (!input.TryFindBufferedPress(EntityActionIntent.Attack, 0f, out var attackMatch))
                                return default;

                        PlayerAttackId opener = SelectOpener(input, motion, isGrounded);
                        input.Consume(attackMatch);
                        motion.CancelSprint();
                        Start(opener, Rest);
                }

                if (isGrounded)
                        OnLanding();

                return GetStep(motion.FacingAngle);
        }

        public PlayerAttackId SelectOpener(EntityInputComponent input, PlayerLocomotion motion, bool grounded)
        {
                if (!grounded)
                        return PlayerAttackId.AirSlam;

                InputDirection8 forward = InputDirectionHelper.FromAngle(motion.FacingAngle);
                if (DoubleTapped(input, forward))
                        return PlayerAttackId.DashCrossSlash;

                if (!motion.IsTurning && DoubleTapped(input, InputDirectionHelper.Opposite(forward)))
                        return PlayerAttackId.PowerUppercut;

                return PlayerAttackId.Slash1;
        }

        public bool DoubleTapped(EntityInputComponent input, InputDirection8 direction)
        {
                int last = FindTap(input, direction, input.HistoryCount - 1);
                if (last < 0 || !input.IsRecordWithinBuffer(input.GetHistoryRecord(last), Catalog.CommandTriggerWindowSeconds))
                        return false;

                float tapTime = input.GetHistoryRecord(last).Time;
                int first = FindTap(input, direction, last - 1);
                float earliest = tapTime - Catalog.DoubleTapWindowSeconds - EntityInputComponent.BufferTimeEpsilon;
                return first >= 0 && input.IsRecordWithinWindow(input.GetHistoryRecord(first), earliest);
        }

        public static int FindTap(EntityInputComponent input, InputDirection8 direction, int offset)
        {
                for (int i = offset; i >= 0; --i)
                {
                        if (input.GetHistoryRecord(i).WorldDirection != direction)
                                continue;

                        if (i == 0 || input.GetHistoryRecord(i - 1).WorldDirection != direction)
                                return i;
                }

                return -1;
        }

        public void Start(PlayerAttackId id, PlayerPoseKey from)
        {
                Move = Catalog.Moves[id];
                Phase = PlayerAttackPhase.Startup;
                PhaseElapsed = 0f;
                _startPose = from;
                _bufferedNext = PlayerAttackId.None;
                _recoveryStartSequenceId = 0;
        }

        public void Advance(EntityInputComponent input, PlayerLocomotion motion, float dt)
        {
                PhaseElapsed += dt;
                if (Phase is PlayerAttackPhase.Recovery or PlayerAttackPhase.ImpactRecovery)
                {
                        UpdateRecovery(input, motion);
                        return;
                }

                if (Phase == PlayerAttackPhase.AirFall)
                        return;

                if (_bufferedNext == PlayerAttackId.None)
                        _bufferedNext = ConsumeTransition(input, PlayerComboWindow.Combo);

                if (Phase == PlayerAttackPhase.Startup && PhaseElapsed >= Move.StartupSeconds)
                {
                        PhaseElapsed -= Move.StartupSeconds;
                        Phase = Move.FallVelocity.HasValue ? PlayerAttackPhase.AirFall : PlayerAttackPhase.Active;
                }

                if (Phase == PlayerAttackPhase.Active && PhaseElapsed >= Move.ActiveSeconds)
                        FinishSwing(input, motion);
        }

        public void FinishSwing(EntityInputComponent input, PlayerLocomotion motion)
        {
                if (_bufferedNext != PlayerAttackId.None)
                {
                        Chain(_bufferedNext, input, motion);
                        return;
                }

                Phase = PlayerAttackPhase.Recovery;
                PhaseElapsed = 0f;
                _recoveryStartSequenceId = input.GetHistoryRecord(input.HistoryCount - 1).SequenceId;
        }

        public void UpdateRecovery(EntityInputComponent input, PlayerLocomotion motion)
        {
                if (PhaseElapsed >= Move.RecoverySeconds)
                {
                        Phase = PlayerAttackPhase.None;
                        Move = default;
                        PhaseElapsed = 0f;
                        return;
                }

                if (Phase != PlayerAttackPhase.Recovery || PhaseElapsed < Move.PauseDelaySeconds)
                        return;

                PlayerAttackId next = ConsumeTransition(input, PlayerComboWindow.Pause);
                if (next != PlayerAttackId.None)
                        Chain(next, input, motion);
        }

        public PlayerAttackId ConsumeTransition(EntityInputComponent input, PlayerComboWindow window)
        {
                foreach (var edge in Catalog.Transitions)
                {
                        if (edge.From != Move.Id || edge.Window != window)
                                continue;

                        if (!input.TryFindBufferedPress(edge.Trigger, Catalog.ComboBufferSeconds, out var match)
                                || match.ConsumedSequenceId <= _recoveryStartSequenceId)
                        {
                                continue;
                        }

                        input.Consume(match);
                        return edge.Next;
                }

                return PlayerAttackId.None;
        }

        public void Chain(PlayerAttackId next, EntityInputComponent input, PlayerLocomotion motion)
        {
                motion.SnapFacing(input.MoveIntent);
                Start(next, SamplePose());
        }

        public void OnLanding()
        {
                if (Move.FallVelocity.HasValue && Phase is PlayerAttackPhase.Startup or PlayerAttackPhase.AirFall)
                {
                        Phase = PlayerAttackPhase.ImpactRecovery;
                        PhaseElapsed = 0f;
                }
        }

        public PlayerAttackStep GetStep(float angle)
        {
                float speed = Phase switch
                {
                        PlayerAttackPhase.Startup => Move.StartupSpeed,
                        PlayerAttackPhase.Active => Move.ActiveSpeed,
                        _ => 0f
                };
                Vector2 velocity = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * speed;
                return new(Phase != PlayerAttackPhase.None, velocity, Phase == PlayerAttackPhase.AirFall ? Move.FallVelocity : null);
        }

        public PlayerPoseKey SamplePose() =>
                Phase switch
                {
                        PlayerAttackPhase.Startup => Interpolate(_startPose, Move.Windup, SmoothStep(PhaseElapsed / Move.StartupSeconds)),
                        PlayerAttackPhase.Active or PlayerAttackPhase.AirFall => Swing(Move, MathF.Min(1f, PhaseElapsed / Move.ActiveSeconds), Catalog.CrossStrokeFraction),
                        PlayerAttackPhase.Recovery or PlayerAttackPhase.ImpactRecovery => RecoverPose(),
                        _ => default
                };

        public PlayerPoseKey RecoverPose()
        {
                var end = Swing(Move, 1f, Catalog.CrossStrokeFraction);
                end = end with { TorsoYaw = MathHelper.WrapAngle(end.TorsoYaw) };
                return Interpolate(end, Rest, SmoothStep(PhaseElapsed / Move.RecoverySeconds));
        }
}
