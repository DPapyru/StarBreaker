#nullable enable

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using Microsoft.Xna.Framework;
using StarBreaker.Entities.Components;

namespace StarBreaker.Players;

public sealed class PlayerAttackCatalog
{
        public static readonly float DefaultDoubleTapWindowSeconds = PlayerLocomotion.DefaultDoubleTapSeconds;
        public static readonly float DefaultCommandTriggerWindowSeconds = 0.22f;
        public static readonly float DefaultComboBufferSeconds = EntityInputComponent.DefaultBufferSeconds;
        public static readonly float DefaultBladeLength = 30f;
        public static readonly float DefaultCrossStrokeFraction = 0.4f;

        public static readonly PlayerPoseKey Rest = new(
                0f, 0f, 0f, new(2, 8, -15), new(2, -8, -15), -1.1f, 0f, DefaultBladeLength
        );

        public static readonly PlayerPoseKey Spin = new(
                -0.8f, 5, 0.1f, new(14, 13, 0), new(-8, -10, -2), 0f, 0.5f, DefaultBladeLength
        );

        public static PlayerAttackCatalog Default { get; } = new(
                [
                        new(PlayerAttackId.Slash1, 0.09f, 0.16f, 0.26f,
                                new(0.65f, 2, -0.1f, new(5, 13, 12), new(9, -7, -6), 1.05f, 0.6f, DefaultBladeLength),
                                new(-0.8f, 5, 0.35f, new(14, 1, -9), new(-6, -10, -8), -0.7f, -0.55f, DefaultBladeLength),
                                PlayerAttackCurveKind.EaseOutCubic, ActiveSpeed: 52f),
                        new(PlayerAttackId.Slash2, 0.07f, 0.15f, 0.21f,
                                new(-0.95f, 4, 0.25f, new(11, -2, -6), new(-6, -10, -8), -0.45f, -0.7f, DefaultBladeLength),
                                new(0.85f, 2, 0.1f, new(12, 13, 5), new(7, -5, -6), 0.4f, 0.75f, DefaultBladeLength),
                                PlayerAttackCurveKind.SmoothStep, ActiveSpeed: 60f),
                        new(PlayerAttackId.Slash3, 0.16f, 0.21f, 0.32f,
                                new(0.55f, 1, -0.4f, new(0, 6, 17), new(3, -3, 12), 2f, 0.45f, DefaultBladeLength),
                                new(-0.6f, 9, 0.65f, new(13, 3, -11), new(10, -3, -10), -0.95f, -0.25f, DefaultBladeLength),
                                PlayerAttackCurveKind.EaseInQuad, ActiveSpeed: 80f),
                        new(PlayerAttackId.Uppercut, 0.12f, 0.18f, 0.24f,
                                new(0.45f, 6, 0.4f, new(8, 9, -13), new(10, -5, -5), -1f, 0.25f, DefaultBladeLength),
                                new(-0.35f, 0, -0.18f, new(11, 6, 11), new(-3, -9, -11), 1.25f, 0f, DefaultBladeLength),
                                PlayerAttackCurveKind.EaseOutCubic, ActiveSpeed: 45f),
                        new(PlayerAttackId.SpinSlash, 0.11f, 0.35f, 0.24f,
                                Spin, Spin, PlayerAttackCurveKind.FullSpin360),
                        new(PlayerAttackId.DashCrossSlash, 0.13f, 0.22f, 0.18f,
                                new(0.75f, 6, 0.38f, new(8, 12, 10), new(-8, -12, -8), 0.95f, 0.45f, DefaultBladeLength),
                                new(-0.75f, 4, 0.2f, new(14, 1, -9), new(4, -10, -6), -0.8f, -0.45f, DefaultBladeLength),
                                PlayerAttackCurveKind.CrossSlashDual, StartupSpeed: 620f),
                        new(PlayerAttackId.PowerUppercut, 0.065f, 0.12f, 0.16f,
                                new(0.8f, 11, 0.6f, new(4, 10, -16), new(14, -4, -4), -1.4f, 0.4f, DefaultBladeLength),
                                new(-0.7f, 0, -0.52f, new(2, 6, 18), new(-7, -11, -12), 1.95f, 0f, DefaultBladeLength),
                                PlayerAttackCurveKind.EaseOutCubic, ActiveSpeed: 95f),
                        new(PlayerAttackId.AirSlam, 0.05f, 0.05f, 0.22f,
                                new(0.25f, 0, -0.25f, new(2, 5, 16), new(3, -4, 14), 1.7f, 0f, DefaultBladeLength),
                                new(0f, 10, 0.72f, new(9, 3, -14), new(8, -3, -12), -1.35f, 0f, DefaultBladeLength),
                                PlayerAttackCurveKind.Linear, FallVelocity: -26f)
                ],
                [
                        new(PlayerAttackId.Slash1, EntityActionIntent.Attack, PlayerComboWindow.Combo, PlayerAttackId.Slash2),
                        new(PlayerAttackId.Slash2, EntityActionIntent.Attack, PlayerComboWindow.Combo, PlayerAttackId.Slash3),
                        new(PlayerAttackId.Slash1, EntityActionIntent.Attack2, PlayerComboWindow.Combo, PlayerAttackId.Uppercut),
                        new(PlayerAttackId.Slash1, EntityActionIntent.Attack, PlayerComboWindow.Pause, PlayerAttackId.SpinSlash)
                ]
        );

        public FrozenDictionary<PlayerAttackId, PlayerAttackMove> Moves { get; }
        public ImmutableArray<PlayerComboTransition> Transitions { get; }
        public float DoubleTapWindowSeconds { get; init; } = DefaultDoubleTapWindowSeconds;
        public float CommandTriggerWindowSeconds { get; init; } = DefaultCommandTriggerWindowSeconds;
        public float ComboBufferSeconds { get; init; } = DefaultComboBufferSeconds;
        public float CrossStrokeFraction { get; init; } = DefaultCrossStrokeFraction;

        public PlayerAttackCatalog(IEnumerable<PlayerAttackMove> moves, IEnumerable<PlayerComboTransition> transitions)
        {
                Moves = moves.ToFrozenDictionary(move => move.Id);
                Transitions = [.. transitions];
        }

        public static float Linear(float t) => t;

        public static float SmoothStep(float t) => MathHelper.SmoothStep(0f, 1f, t);

        public static float EaseOutCubic(float t) => 1f - (1f - t) * (1f - t) * (1f - t);

        public static float EaseInQuad(float t) => t * t;

        public static PlayerPoseKey Interpolate(PlayerPoseKey from, PlayerPoseKey to, float t) =>
                new(
                        MathHelper.Lerp(from.TorsoYaw, to.TorsoYaw, t),
                        MathHelper.Lerp(from.PelvisDrop, to.PelvisDrop, t),
                        MathHelper.Lerp(from.TorsoLean, to.TorsoLean, t),
                        Vector3.Lerp(from.RightHandLocal, to.RightHandLocal, t),
                        Vector3.Lerp(from.LeftHandLocal, to.LeftHandLocal, t),
                        MathHelper.Lerp(from.WeaponPitch, to.WeaponPitch, t),
                        MathHelper.Lerp(from.WeaponYaw, to.WeaponYaw, t),
                        MathHelper.Lerp(from.WeaponLength, to.WeaponLength, t)
                );

        public static PlayerPoseKey FullSpin360(PlayerPoseKey from, PlayerPoseKey to, float t) =>
                Interpolate(from, to with { TorsoYaw = to.TorsoYaw + MathF.Tau }, t);

        public static PlayerPoseKey ReverseSweep(PlayerPoseKey key) =>
                key with { TorsoYaw = -key.TorsoYaw, WeaponYaw = -key.WeaponYaw };

        public static PlayerPoseKey CrossSlashDual(PlayerPoseKey from, PlayerPoseKey to, float t, float? crossStrokeFraction = null)
        {
                float stroke = crossStrokeFraction ?? DefaultCrossStrokeFraction;
                float secondStart = 1f - stroke;
                if (t < stroke)
                        return Interpolate(from, to, t / stroke);

                if (t < secondStart)
                        return Interpolate(to, ReverseSweep(from), (t - stroke) / (secondStart - stroke));

                return Interpolate(ReverseSweep(from), ReverseSweep(to), (t - secondStart) / stroke);
        }

        public static PlayerPoseKey Swing(PlayerAttackMove move, float t, float? crossStrokeFraction = null) =>
                move.Curve switch
                {
                        PlayerAttackCurveKind.CrossSlashDual => CrossSlashDual(move.Windup, move.Strike, t, crossStrokeFraction),
                        PlayerAttackCurveKind.FullSpin360 => FullSpin360(move.Windup, move.Strike, t),
                        PlayerAttackCurveKind.SmoothStep => Interpolate(move.Windup, move.Strike, SmoothStep(t)),
                        PlayerAttackCurveKind.EaseOutCubic => Interpolate(move.Windup, move.Strike, EaseOutCubic(t)),
                        PlayerAttackCurveKind.EaseInQuad => Interpolate(move.Windup, move.Strike, EaseInQuad(t)),
                        _ => Interpolate(move.Windup, move.Strike, Linear(t))
                };
}
