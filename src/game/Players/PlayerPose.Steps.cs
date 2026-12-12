#nullable enable

using System;
using Microsoft.Xna.Framework;

namespace StarBreaker.Players;

public sealed partial class PlayerPose
{
        private const float HipOffset = 3f;
        private Vector3 _left = Vector3.UnitX * HipOffset;
        private Vector3 _right = -Vector3.UnitX * HipOffset;
        private bool _leftSwing = true;
        private float _phase;
        private Vector3 _takeoff;
        private bool _airborne;

        private void UpdateFeet(Vector2 displacement, Vector3 forward, Vector3 lateral, bool sprinting, bool grounded, float dt)
        {
                if (!grounded || _airborne)
                {
                        _airborne = !grounded;
                        _phase = 0f;
                        _left = lateral * HipOffset;
                        _right = -_left;
                        if (!grounded)
                        {
                                _left += forward * 5f + Vector3.UnitZ * 6f;
                                _right += -forward * 5f + Vector3.UnitZ * 3f;
                        }
                        return;
                }

                float distance = displacement.Length();
                if (distance == 0f)
                {
                        SettleFoot(dt);
                        return;
                }

                Vector3 direction = new(displacement / distance, 0f);
                float stride = sprinting ? 24f : 16f;
                while (distance > 0f)
                {
                        float travel = MathF.Min(distance, stride * (1f - _phase));
                        AdvanceFoot(direction, lateral, stride, travel);
                        distance -= travel;
                }
        }

        private void SettleFoot(float dt)
        {
                if (_phase == 0f)
                        return;

                ref Vector3 foot = ref (_leftSwing ? ref _left : ref _right);
                foot.Z = MathF.Max(0f, foot.Z - 60f * dt);
                if (foot.Z == 0f)
                        FinishStep();
        }

        private void AdvanceFoot(Vector3 direction, Vector3 lateral, float stride, float travel)
        {
                ref Vector3 swing = ref (_leftSwing ? ref _left : ref _right);
                ref Vector3 planted = ref (_leftSwing ? ref _right : ref _left);
                if (_phase == 0f)
                        _takeoff = swing;

                Vector3 movement = direction * travel;
                planted -= movement;
                _takeoff -= movement;
                _phase += travel / stride;
                Vector3 offset = lateral * (_leftSwing ? HipOffset : -HipOffset);
                Vector3 target = offset + direction * (stride * 0.5f);
                if (_phase >= 0.99999f || (planted + offset).LengthSquared() >= 24f * 24f)
                {
                        swing = target;
                        FinishStep();
                        return;
                }

                Vector3 landing = target + direction * ((1f - _phase) * stride);
                swing = Vector3.SmoothStep(_takeoff, landing, _phase);
                swing.Z = stride * _phase * (1f - _phase);
        }

        private void FinishStep()
        {
                _phase = 0f;
                _leftSwing = !_leftSwing;
        }
}
