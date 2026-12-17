#nullable enable

using System;
using Microsoft.Xna.Framework;
using StarBreaker.Entities.Components;
using StarBreaker.Input;
using StarBreaker.States;

namespace StarBreaker.Players;

public sealed class PlayerLocomotion
{
        public static readonly float DefaultWalkSpeed = 120f;
        public static readonly float DefaultSprintSpeed = 240f;
        public static readonly float DefaultDoubleTapSeconds = 0.3f;
        public static readonly float DefaultTurnDelaySeconds = 0.2f;
        public static readonly float DefaultTurnRadiansPerSecond = 5f * MathF.PI;

        public float WalkSpeed { get; set; } = DefaultWalkSpeed;
        public float SprintSpeed { get; set; } = DefaultSprintSpeed;
        public float DoubleTapSeconds { get; set; } = DefaultDoubleTapSeconds;
        public float TurnDelaySeconds { get; set; } = DefaultTurnDelaySeconds;
        public float TurnRadiansPerSecond { get; set; } = DefaultTurnRadiansPerSecond;

        public Vector2 Velocity { get; set; }
        public float FacingAngle { get; set; } = MathHelper.PiOver2;
        public int FacingX { get; set; } = 1;
        public bool IsSprinting { get; set; }
        public bool IsBackpedaling { get; set; }
        public bool IsTurning { get; set; }

        public InputDirection8 _direction;
        public bool _sprintRequested;
        public float _turnDelay;

        public void CancelSprint()
        {
                _sprintRequested = false;
                IsSprinting = false;
                Velocity = Vector2.Zero;
        }

        public void SnapFacing(Vector2 move)
        {
                if (InputDirectionHelper.FromVector(move) == InputDirection8.Neutral)
                        return;

                FacingAngle = MathF.Atan2(move.Y, move.X);
                FacingX = PlayerInputBridge.ResolveFacingX(move, FacingX);
                IsTurning = false;
                IsBackpedaling = false;
                _turnDelay = 0f;
        }

        public void SampleAndUpdate(GameSettings settings, EntityInputComponent input, float dt)
        {
                ArgumentNullException.ThrowIfNull(input);
                input.SetFacingX(FacingX);
                PlayerInputBridge.SampleInto(settings, input, dt, lockFacing: true);
                Update(input, dt);
        }

        public void Update(EntityInputComponent input, float dt)
        {
                ArgumentNullException.ThrowIfNull(input);
                if (!float.IsFinite(dt) || dt < 0f)
                        throw new ArgumentOutOfRangeException(nameof(dt));

                Vector2 move = input.MoveIntent;
                if (_direction != input.CurrentWorldDirection)
                        BeginDirection(input, move);

                if (_direction != InputDirection8.Neutral)
                        TurnTowards(move, dt);

                IsSprinting = _sprintRequested && !IsBackpedaling;
                Velocity = move * (IsSprinting ? SprintSpeed : WalkSpeed);
                input.SetFacingX(FacingX);
        }

        public void BeginDirection(EntityInputComponent input, Vector2 move)
        {
                _direction = input.CurrentWorldDirection;
                _sprintRequested = input.MatchesDoubleTap(_direction, DoubleTapSeconds, bufferSeconds: 0f).Matched;
                IsTurning = false;
                float difference = MathHelper.WrapAngle(MathF.Atan2(move.Y, move.X) - FacingAngle);
                IsBackpedaling = _direction != InputDirection8.Neutral && MathF.Abs(difference) > MathHelper.PiOver2 + 1e-5f;
                _turnDelay = IsBackpedaling ? TurnDelaySeconds : 0f;
        }

        public void TurnTowards(Vector2 move, float dt)
        {
                float wait = MathF.Min(dt, _turnDelay);
                _turnDelay -= wait;
                float step = TurnRadiansPerSecond * (dt - wait);
                if (step <= 1e-5f)
                        return;

                float target = MathF.Atan2(move.Y, move.X);
                float difference = MathHelper.WrapAngle(target - FacingAngle);
                IsTurning = MathF.Abs(difference) > step + 1e-5f;
                if (IsTurning)
                {
                        FacingAngle = MathHelper.WrapAngle(FacingAngle + MathF.CopySign(step, difference));
                        return;
                }

                FacingAngle = target;
                FacingX = PlayerInputBridge.ResolveFacingX(move, FacingX);
                IsBackpedaling = false;
        }
}
