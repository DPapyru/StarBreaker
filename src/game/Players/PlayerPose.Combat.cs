#nullable enable

using System;
using Microsoft.Xna.Framework;

namespace StarBreaker.Players;

public sealed partial class PlayerPose
{
        public PlayerWeaponSegment Weapon { get; set; }

        public void SetCombatArms(Vector3 chest, Vector3 forward, float yaw, PlayerAttackSample attack)
        {
                Vector3 right = new(-forward.Y, forward.X, 0f);
                var key = attack.Pose;
                Vector3 leftHand = chest + ToWorld(key.LeftHandLocal, forward, right);
                Vector3 rightHand = chest + ToWorld(key.RightHandLocal, forward, right);
                SolveArm(PlayerPart.LeftUpperArm, chest - right * Profile.ShoulderOffset, leftHand, forward, yaw, yaw);
                SolveArm(PlayerPart.RightUpperArm, chest + right * Profile.ShoulderOffset, rightHand, forward, yaw, yaw + key.WeaponYaw);

                Vector3 grip = _bones[(int)PlayerPart.RightHand].End;
                Vector3 sweep = forward * MathF.Cos(key.WeaponYaw) + right * MathF.Sin(key.WeaponYaw);
                Vector3 blade = sweep * MathF.Cos(key.WeaponPitch) + Vector3.UnitZ * MathF.Sin(key.WeaponPitch);
                Weapon = new(true, grip, grip + blade * key.WeaponLength, attack.Phase);
        }

        public static Vector3 ToWorld(Vector3 local, Vector3 forward, Vector3 right) =>
                forward * local.X + right * local.Y + Vector3.UnitZ * local.Z;
}
