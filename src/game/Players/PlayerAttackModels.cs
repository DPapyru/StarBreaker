#nullable enable

using Microsoft.Xna.Framework;
using StarBreaker.Entities.Components;

namespace StarBreaker.Players;

public enum PlayerAttackId
{
        None, Slash1, Slash2, Slash3, Uppercut, SpinSlash, DashCrossSlash, PowerUppercut, AirSlam
}

public enum PlayerAttackPhase
{
        None, Startup, Active, Recovery, AirFall, ImpactRecovery
}

public enum PlayerComboWindow
{
        Combo, Pause
}

public enum PlayerAttackCurveKind
{
        Linear, SmoothStep, EaseOutCubic, EaseInQuad, CrossSlashDual, FullSpin360
}

public readonly record struct PlayerComboTransition(
        PlayerAttackId From, EntityActionIntent Trigger, PlayerComboWindow Window, PlayerAttackId Next
);

public readonly record struct PlayerPoseKey(
        float TorsoYaw, float PelvisDrop, float TorsoLean,
        Vector3 RightHandLocal, Vector3 LeftHandLocal,
        float WeaponPitch, float WeaponYaw, float WeaponLength
);

public readonly record struct PlayerAttackMove(
        PlayerAttackId Id, float StartupSeconds, float ActiveSeconds, float RecoverySeconds,
        PlayerPoseKey Windup, PlayerPoseKey Strike, PlayerAttackCurveKind Curve,
        float StartupSpeed = 0f, float ActiveSpeed = 0f, float? FallVelocity = null,
        float PauseDelaySeconds = 0.06f
);

public readonly record struct PlayerAttackSample(PlayerAttackId Id, PlayerAttackPhase Phase, PlayerPoseKey Pose);

public readonly record struct PlayerAttackStep(bool Attacking, Vector2 Velocity, float? VerticalVelocity);

public readonly record struct PlayerWeaponSegment(bool Active, Vector3 Start, Vector3 End, PlayerAttackPhase Phase);
