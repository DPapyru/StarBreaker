#nullable enable

using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using StarBreaker.Combat;

namespace StarBreaker.Entities.Components;

public sealed class DamageComponent
{
        public bool Enabled;
        public long CurrentHitId;
        public bool IgnoreFaction;
        public readonly List<DamageEntry> Entries = new();
        public float AdditiveDamageBonus;
        public float MultiplicativeDamageMultiplier = 1f;
        public Vector2 Knockback;
        public float InvulnerabilityDuration;

        public DamageComponent(bool enabled = false)
        {
                if (enabled)
                {
                        BeginAttack();
                }
        }

        public DamageComponent(
                DamageEntry entry,
                bool enabled = false,
                Vector2 knockback = default,
                float invulnerabilityDuration = 0f,
                bool ignoreFaction = false
        )
        {
                ArgumentOutOfRangeException.ThrowIfNegative(invulnerabilityDuration);

                Knockback = knockback;
                InvulnerabilityDuration = invulnerabilityDuration;
                IgnoreFaction = ignoreFaction;
                Entries.Add(entry);
                if (enabled)
                {
                        BeginAttack();
                }
        }

        public long BeginAttack()
        {
                Enabled = true;
                CurrentHitId++;
                return CurrentHitId;
        }

        public long BeginAttack(long hitId)
        {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(hitId);
                Enabled = true;
                CurrentHitId = hitId;
                return CurrentHitId;
        }

        public void EndAttack()
        {
                Enabled = false;
        }

        public void AddEntry(in DamageEntry entry)
        {
                Entries.Add(entry);
        }

        public void ClearEntries()
        {
                Entries.Clear();
        }

        public void StackMultiplicativeBonus(float factor)
        {
                ArgumentOutOfRangeException.ThrowIfNegative(factor);
                MultiplicativeDamageMultiplier *= factor;
        }

        public void ResetModifiers()
        {
                AdditiveDamageBonus = 0f;
                MultiplicativeDamageMultiplier = 1f;
        }
}
