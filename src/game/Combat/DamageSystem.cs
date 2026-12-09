#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using StarBreaker.Entities;
using StarBreaker.Entities.Components;

namespace StarBreaker.Combat;

public static class DamageSystem
{
        public static bool CanAttack(Entity attacker, Entity defender)
        {
                return TryGetCombatParticipants(attacker, defender, out DamageComponent? damage, out HealthComponent? health)
                        && CanAcceptCombatHit(attacker, defender, damage, health);
        }

        public static DamageApplyResult TryApplyAttack(Entity attacker, Entity defender)
        {
                if (!TryGetCombatParticipants(attacker, defender, out DamageComponent? damage, out HealthComponent? health))
                {
                        return default;
                }

                if (!CanAcceptCombatHit(attacker, defender, damage, health))
                {
                        return default;
                }

                defender.TryGetComponent(out DefenseComponent? defense);
                DamageCalculationResult calc = CalculateDamage(damage, defense);
                int applied = health.ApplyCalculatedDamage(
                        calc.TotalDamage,
                        damage.CurrentHitId,
                        damage.InvulnerabilityDuration
                );
                return new DamageApplyResult(true, applied, !health.IsAlive, calc.Knockback, calc);
        }

        public static int ResolveOverlaps(
                Entity attacker,
                List<Entity> overlapBuffer,
                List<DamageApplyResult>? results = null
        )
        {
                ArgumentNullException.ThrowIfNull(attacker);
                ArgumentNullException.ThrowIfNull(overlapBuffer);

                overlapBuffer.Clear();
                results?.Clear();

                if (!TryGetOverlapAttackComponents(attacker, out ColliderComponent? collider))
                {
                        return 0;
                }

                int overlapCount = collider.CollectOverlaps(attacker, overlapBuffer);
                int hitCount = 0;
                for (int i = 0; i < overlapCount; ++i)
                {
                        DamageApplyResult result = TryApplyAttack(attacker, overlapBuffer[i]);
                        if (!result.HitAccepted)
                        {
                                continue;
                        }

                        results?.Add(result);
                        hitCount++;
                }

                return hitCount;
        }

        public static int DespawnDeadEntities()
        {
                int despawned = 0;
                ReadOnlySpan<Entity> active = EntitySystem.ActiveEntities;
                for (int i = active.Length - 1; i >= 0; --i)
                {
                        Entity entity = active[i];
                        if (IsDeadCombatant(entity) && EntitySystem.Despawn(entity))
                        {
                                despawned++;
                        }
                }

                return despawned;
        }

        public static bool TryGetCombatParticipants(
                Entity attacker,
                Entity defender,
                [NotNullWhen(true)] out DamageComponent? damage,
                [NotNullWhen(true)] out HealthComponent? health
        )
        {
                ArgumentNullException.ThrowIfNull(attacker);
                ArgumentNullException.ThrowIfNull(defender);

                if (!attacker.Active || !defender.Active || ReferenceEquals(attacker, defender))
                {
                        damage = null;
                        health = null;
                        return false;
                }

                if (!attacker.TryGetComponent(out damage) || !damage.Enabled)
                {
                        health = null;
                        return false;
                }

                if (!defender.TryGetComponent(out health))
                {
                        return false;
                }

                return true;
        }

        public static bool CanAcceptCombatHit(
                Entity attacker,
                Entity defender,
                DamageComponent damage,
                HealthComponent health
        )
        {
                if (!damage.IgnoreFaction && !FactionSystem.CanDamage(attacker, defender))
                {
                        return false;
                }

                return health.CanAcceptHit(damage.CurrentHitId);
        }

        public static bool TryGetOverlapAttackComponents(
                Entity attacker,
                [NotNullWhen(true)] out ColliderComponent? collider
        )
        {
                if (!attacker.Active || !attacker.TryGetComponent(out DamageComponent? damage) || !damage.Enabled)
                {
                        collider = null;
                        return false;
                }

                if (!attacker.TryGetComponent(out collider) || !collider.Enabled)
                {
                        collider = null;
                        return false;
                }

                return true;
        }

        public static bool IsDeadCombatant(Entity entity)
        {
                return entity.Active
                        && entity.TryGetComponent(out HealthComponent? health)
                        && !health.IsAlive;
        }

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
