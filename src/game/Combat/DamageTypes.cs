#nullable enable

using System;
using Microsoft.Xna.Framework;

namespace StarBreaker.Combat;

public enum DamageType
{
        Physical = 0,
}

public readonly record struct DamageEntry
{
        public DamageType Type { get; }
        public float BaseDamage { get; }
        public float ActionValue { get; }
        public int PierceLevel { get; }

        public DamageEntry(
                DamageType type,
                float baseDamage,
                float actionValue = 1f,
                int pierceLevel = 0
        )
        {
                ArgumentOutOfRangeException.ThrowIfNegative(baseDamage);
                ArgumentOutOfRangeException.ThrowIfNegative(actionValue);
                ArgumentOutOfRangeException.ThrowIfNegative(pierceLevel);

                Type = type;
                BaseDamage = baseDamage;
                ActionValue = actionValue;
                PierceLevel = pierceLevel;
        }

        public static DamageEntry Physical(
                float baseDamage,
                float actionValue = 1f,
                int pierceLevel = 0
        )
        {
                return new DamageEntry(DamageType.Physical, baseDamage, actionValue, pierceLevel);
        }
}

public readonly record struct DamageEntryResult(
        DamageType Type,
        float InputDamage,
        float AfterDefenseDamage,
        float MultipliedDamage,
        int FinalDamage
);

public readonly record struct DamageCalculationResult(
        int TotalDamage,
        int EntryCount,
        int PhysicalDamage,
        Vector2 Knockback,
        float InvulnerabilityDuration,
        bool IsBlocked = false,
        bool CausesStagger = false
);

public readonly record struct DamageApplyResult(
        bool HitAccepted,
        int AppliedAmount,
        bool Fatal,
        Vector2 Knockback,
        DamageCalculationResult Calculation
);
