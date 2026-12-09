#nullable enable

using System;
using System.Collections.Generic;
using StarBreaker.Combat;

namespace StarBreaker.Entities.Components;

public sealed class DefenseComponent
{
        public int DefenseLevel;
        public readonly Dictionary<DamageType, float> _defenses = new();
        public readonly Dictionary<DamageType, float> _resistances = new();
        public float AdditiveDamageReduction;
        public float MultiplicativeDamageTakenMultiplier = 1f;

        public DefenseComponent(
                int defenseLevel = 0,
                float physicalDefense = 0f,
                float physicalResistance = 1f
        )
        {
                ArgumentOutOfRangeException.ThrowIfNegative(defenseLevel);
                DefenseLevel = defenseLevel;
                SetDefense(DamageType.Physical, physicalDefense);
                SetResistance(DamageType.Physical, physicalResistance);
        }

        public float GetDefense(DamageType type)
        {
                return _defenses.TryGetValue(type, out float value) ? value : 0f;
        }

        public void SetDefense(DamageType type, float value)
        {
                ArgumentOutOfRangeException.ThrowIfNegative(value);
                _defenses[type] = value;
        }

        public float GetResistance(DamageType type)
        {
                return _resistances.TryGetValue(type, out float value) ? value : 1f;
        }

        public void SetResistance(DamageType type, float value)
        {
                ArgumentOutOfRangeException.ThrowIfNegative(value);
                _resistances[type] = value;
        }

        public void StackMultiplicativeDamageTaken(float factor)
        {
                ArgumentOutOfRangeException.ThrowIfNegative(factor);
                MultiplicativeDamageTakenMultiplier *= factor;
        }

        public void ResetModifiers()
        {
                AdditiveDamageReduction = 0f;
                MultiplicativeDamageTakenMultiplier = 1f;
        }
}
