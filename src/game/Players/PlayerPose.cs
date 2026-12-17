#nullable enable

using System;
using Microsoft.Xna.Framework;

namespace StarBreaker.Players;

public enum PlayerPart
{
        Head, Neck, UpperBody, LowerBody,
        LeftUpperArm, LeftForearm, LeftHand, LeftThigh, LeftShin, LeftFoot,
        RightUpperArm, RightForearm, RightHand, RightThigh, RightShin, RightFoot
}

public readonly record struct PlayerBone(PlayerPart Part, Vector3 Start, Vector3 End, float FacingRadians);

public sealed partial class PlayerPose
{
        public const float HipHeight = 28f;
        public const float LowerBodyHeight = 7f;
        public const float UpperBodyHeight = 10f;
        public const float NeckHeight = 3f;
        public const float HeadHeight = 9f;
        public const float StandingHeight = HipHeight + LowerBodyHeight + UpperBodyHeight + NeckHeight + HeadHeight;
        public const float LegSegment = 16f;
        public const float ShoulderOffset = 6f;
        public readonly PlayerBone[] _bones = new PlayerBone[(int)PlayerPart.RightFoot + 1];
        public ReadOnlySpan<PlayerBone> Bones => _bones;

        public PlayerPose() => Update(Vector2.Zero, MathHelper.PiOver2, false, true, 0f);

        public void Update(Vector2 displacement, float facingRadians, bool sprinting, bool grounded, float dt) =>
                Update(displacement, facingRadians, sprinting, grounded, dt, default);

        public void Update(Vector2 displacement, float facingRadians, bool sprinting, bool grounded, float dt, PlayerAttackSample attack)
        {
                Vector3 forward = new(MathF.Cos(facingRadians), MathF.Sin(facingRadians), 0f);
                Vector3 lateral = new(forward.Y, -forward.X, 0f);
                UpdateFeet(displacement, forward, lateral, sprinting, grounded, dt);

                Vector3 offset = lateral * HipOffset;
                float height = MathF.Min(HipHeight, MathF.Min(HipLimit(_left - offset), HipLimit(_right + offset)));
                float yaw = facingRadians + attack.Pose.TorsoYaw;
                Vector3 torsoForward = new(MathF.Cos(yaw), MathF.Sin(yaw), 0f);
                float lean = attack.Pose.TorsoLean;
                Vector3 spine = Vector3.UnitZ * MathF.Cos(lean) + torsoForward * MathF.Sin(lean);
                Vector3 pelvis = Vector3.UnitZ * (height - attack.Pose.PelvisDrop);
                Vector3 waist = pelvis + Vector3.UnitZ * LowerBodyHeight;
                Vector3 chest = waist + spine * UpperBodyHeight;
                Vector3 chin = chest + Vector3.UnitZ * NeckHeight;
                Set(PlayerPart.LowerBody, pelvis, waist, facingRadians);
                Set(PlayerPart.UpperBody, waist, chest, yaw);
                Set(PlayerPart.Neck, chest, chin, yaw);
                Set(PlayerPart.Head, chin, chin + Vector3.UnitZ * HeadHeight, yaw);

                if (attack.Phase == PlayerAttackPhase.None)
                {
                        Weapon = default;
                        float swing = (_right.Z - _left.Z) / 6f;
                        SetArm(PlayerPart.LeftUpperArm, chest, lateral, forward, swing, facingRadians);
                        SetArm(PlayerPart.RightUpperArm, chest, -lateral, forward, -swing, facingRadians);
                }
                else
                        SetCombatArms(chest, torsoForward, yaw, attack);

                SetLeg(PlayerPart.LeftThigh, pelvis + offset, _left, forward, facingRadians);
                SetLeg(PlayerPart.RightThigh, pelvis - offset, _right, forward, facingRadians);
        }

        public static float HipLimit(Vector3 foot) =>
                foot.Z + MathF.Sqrt(MathF.Max(0f, 4f * LegSegment * LegSegment - foot.X * foot.X - foot.Y * foot.Y));

        public void SetArm(PlayerPart arm, Vector3 chest, Vector3 side, Vector3 forward, float swing, float facing)
        {
                Vector3 shoulder = chest + side * ShoulderOffset;
                Vector3 hand = chest + side * 8f + forward * (2f + swing * 9f) - Vector3.UnitZ * 15f;
                float angle = facing + swing * MathHelper.PiOver4;
                SolveArm(arm, shoulder, hand, forward, facing - swing * 0.4f, angle);
        }

        public void SolveArm(PlayerPart arm, Vector3 shoulder, Vector3 hand, Vector3 forward, float facing, float angle)
        {
                var (elbow, wrist) = SolveLimb(shoulder, hand, -forward, 9f);
                Set(arm, shoulder, elbow, facing);
                Set(arm + 1, elbow, wrist, angle);
                Set(arm + 2, wrist, wrist - Vector3.UnitZ * 4f, angle);
        }

        public void SetLeg(PlayerPart thigh, Vector3 hip, Vector3 foot, Vector3 forward, float facing)
        {
                var (knee, ankle) = SolveLimb(hip, foot, forward, LegSegment);
                float bend = foot.Z * 0.1f;
                Set(thigh, hip, knee, facing + bend);
                Set(thigh + 1, knee, ankle, facing - bend);
                Set(thigh + 2, ankle, ankle + forward * 6f, facing);
        }

        public static (Vector3 Joint, Vector3 End) SolveLimb(Vector3 root, Vector3 target, Vector3 bend, float length)
        {
                Vector3 delta = target - root;
                float distance = delta.Length();
                if (distance >= 2f * length)
                {
                        Vector3 segment = delta * (length / distance);
                        return (root + segment, root + segment * 2f);
                }

                Vector3 axis = distance == 0f ? Vector3.UnitZ : delta / distance;
                Vector3 normal = Vector3.Cross(axis, bend);
                if (normal.LengthSquared() < 1e-6f)
                        normal = Vector3.Cross(axis, MathF.Abs(axis.X) < 0.9f ? Vector3.UnitX : Vector3.UnitY);

                Vector3 perpendicular = Vector3.Normalize(Vector3.Cross(normal, axis));
                float radius = MathF.Sqrt(length * length - distance * distance * 0.25f);
                return (root + delta * 0.5f + perpendicular * radius, target);
        }

        public void Set(PlayerPart part, Vector3 start, Vector3 end, float angle) =>
                _bones[(int)part] = new PlayerBone(part, start, end, angle);
}
