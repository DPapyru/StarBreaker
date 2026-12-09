#nullable enable

using System;
using System.Collections.Generic;
using StarBreaker.Entities.Components;

namespace StarBreaker.Combat;

public static class DamageSystem
{
        public static DamageCalculationResult CalculateDamage(
                DamageComponent damage,
                DefenseComponent? defense = null
        )
        {
                return CalculateDamageCore(damage, defense, null);
        }

        public static DamageCalculationResult CalculateDamage(
                DamageComponent damage,
                DefenseComponent? defense,
                List<DamageEntryResult> entryResults
        )
        {
                ArgumentNullException.ThrowIfNull(entryResults);
                return CalculateDamageCore(damage, defense, entryResults);
        }

        public static DamageCalculationResult CalculateDamageCore(
                DamageComponent damage,
                DefenseComponent? defense,
                List<DamageEntryResult>? entryResults
        )
        {
                ArgumentNullException.ThrowIfNull(damage);
                entryResults?.Clear();

                float additiveFactor = MathF.Max(0f, 1f + damage.AdditiveDamageBonus - (defense?.AdditiveDamageReduction ?? 0f));
                float mulBonus = MathF.Max(0f, damage.MultiplicativeDamageMultiplier);
                float mulTaken = MathF.Max(0f, defense?.MultiplicativeDamageTakenMultiplier ?? 1f);

                int totalDamage = 0;
                int physicalDamage = 0;
                int count = damage.Entries.Count;
                for (int i = 0; i < count; ++i)
                {
                        DamageEntry entry = damage.Entries[i];
                        DamageEntryResult entryResult = CalculateEntry(entry, defense, additiveFactor, mulBonus, mulTaken);
                        entryResults?.Add(entryResult);
                        totalDamage += entryResult.FinalDamage;
                        if (entryResult.Type == DamageType.Physical)
                        {
                                physicalDamage += entryResult.FinalDamage;
                        }
                }

                return new DamageCalculationResult(
                        totalDamage,
                        count,
                        physicalDamage,
                        damage.Knockback,
                        damage.InvulnerabilityDuration
                );
        }

        public static DamageEntryResult CalculateEntry(
                in DamageEntry entry,
                DefenseComponent? defense,
                float additiveFactor,
                float mulBonus,
                float mulTaken
        )
        {
                float inputDamage = entry.BaseDamage * entry.ActionValue;
                int defenseLevel = defense?.DefenseLevel ?? 0;
                float defenseValue = defense?.GetDefense(entry.Type) ?? 0f;
                float afterDefense = ApplyDefenseFormula(inputDamage, entry.PierceLevel, defenseLevel, defenseValue);
                float resistance = MathF.Max(0f, defense?.GetResistance(entry.Type) ?? 1f);
                float multiplied = afterDefense * additiveFactor * mulBonus * mulTaken * resistance;
                int finalDamage = Math.Max(0, (int)MathF.Floor(multiplied));
                return new DamageEntryResult(entry.Type, inputDamage, afterDefense, multiplied, finalDamage);
        }

        public static float ApplyDefenseFormula(
                float inputDamage,
                int pierceLevel,
                int defenseLevel,
                float defenseValue
        )
        {
                if (pierceLevel <= 0 || pierceLevel < defenseLevel)
                {
                        return inputDamage - defenseValue;
                }

                if (pierceLevel == defenseLevel)
                {
                        return inputDamage * 0.5f;
                }

                return inputDamage;
        }
}
