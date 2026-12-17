#nullable enable

using System;
using Microsoft.Xna.Framework;

namespace StarBreaker.Players;

public sealed partial class PlayerPose
{
        public Vector3 _left;
        public Vector3 _right;
        public bool _leftSwing = true;
        public float _phase;
        public Vector3 _takeoff;
        public bool _airborne;

        public void UpdateFeet(Vector2 displacement, Vector3 forward, Vector3 lateral, bool sprinting, bool grounded, float dt)
        {
                if (!grounded || _airborne)
                {
                        _airborne = !grounded;
                        _phase = 0f;
                        _left = lateral * Profile.HipOffset;
                        _right = -_left;
                        if (!grounded)
                        {
                                _left += forward * Profile.AirFrontFootForward + Vector3.UnitZ * Profile.AirFrontFootLift;
                                _right += -forward * Profile.AirFrontFootForward + Vector3.UnitZ * Profile.AirBackFootLift;
                        }
                        return;
                }

                float distance = displacement.Length();
                if (distance == 0f)
                {
                        SettleIdleFeet(lateral, dt);
                        return;
                }

                Vector3 direction = new(displacement / distance, 0f);
                float stride = sprinting ? Profile.SprintStride : Profile.WalkStride;
                while (distance > 0f)
                {
                        float travel = MathF.Min(distance, stride * (1f - _phase));
                        AdvanceFoot(direction, lateral, stride, travel);
                        distance -= travel;
                }
        }

        public void SettleIdleFeet(Vector3 lateral, float dt)
        {
                if (_phase > 0f)
                {
                        ref Vector3 foot = ref (_leftSwing ? ref _left : ref _right);
                        foot.Z = MathF.Max(0f, foot.Z - Profile.FootSettleSpeed * dt);
                        if (foot.Z == 0f)
                                FinishStep();

                        return;
                }

                float maxStep = Profile.IdleRecenterSpeed * dt;
                if (maxStep <= 0f)
                        return;

                Vector3 leftNeutral = lateral * Profile.HipOffset;
                _left = MoveTowards(_left, leftNeutral, maxStep);
                _right = MoveTowards(_right, -leftNeutral, maxStep);
        }

        public static Vector3 MoveTowards(Vector3 current, Vector3 target, float maxDelta)
        {
                Vector3 delta = target - current;
                float distanceSquared = delta.LengthSquared();
                if (distanceSquared <= maxDelta * maxDelta || distanceSquared <= 1e-8f)
                        return target;

                return current + delta * (maxDelta / MathF.Sqrt(distanceSquared));
        }

        public void AdvanceFoot(Vector3 direction, Vector3 lateral, float stride, float travel)
        {
                ref Vector3 swing = ref (_leftSwing ? ref _left : ref _right);
                ref Vector3 planted = ref (_leftSwing ? ref _right : ref _left);
                if (_phase == 0f)
                        _takeoff = swing;

                Vector3 movement = direction * travel;
                planted -= movement;
                _takeoff -= movement;
                _phase += travel / stride;
                Vector3 offset = lateral * (_leftSwing ? Profile.HipOffset : -Profile.HipOffset);
                Vector3 target = offset + direction * (stride * 0.5f);
                if (_phase >= 0.99999f || (planted + offset).LengthSquared() >= Profile.MaxFootSpan * Profile.MaxFootSpan)
                {
                        swing = target;
                        FinishStep();
                        return;
                }

                Vector3 landing = target + direction * ((1f - _phase) * stride);
                swing = Vector3.SmoothStep(_takeoff, landing, _phase);
                swing.Z = stride * _phase * (1f - _phase);
        }

        public void FinishStep()
        {
                _phase = 0f;
                _leftSwing = !_leftSwing;
        }
}
