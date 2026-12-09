#nullable enable

using System;

namespace StarBreaker.Entities.Components;

public sealed class HealthComponent
{
        public const int MaxTrackedHits = 32;

        public readonly long[] _recentHitIds = new long[MaxTrackedHits];
        public int _hitWriteIndex;
        public int MaxHealth;
        public int CurrentHealth;
        public float InvulnerabilityRemaining;
        public float DefaultInvulnerabilityDuration;

        public bool IsAlive => CurrentHealth > 0;
        public bool IsInvulnerable => InvulnerabilityRemaining > 0f;

        public HealthComponent(int maxHealth, float defaultInvulnerabilityDuration = 0f)
        {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxHealth);
                ArgumentOutOfRangeException.ThrowIfNegative(defaultInvulnerabilityDuration);

                MaxHealth = maxHealth;
                CurrentHealth = maxHealth;
                DefaultInvulnerabilityDuration = defaultInvulnerabilityDuration;
        }

        public void Tick(float dt)
        {
                ArgumentOutOfRangeException.ThrowIfNegative(dt);
                if (InvulnerabilityRemaining <= 0f)
                {
                        return;
                }

                InvulnerabilityRemaining = MathF.Max(0f, InvulnerabilityRemaining - dt);
        }

        public bool CanAcceptHit(long hitId = 0)
        {
                if (!IsAlive || IsInvulnerable)
                {
                        return false;
                }

                if (hitId > 0 && HasRecordedHit(hitId))
                {
                        return false;
                }

                return true;
        }

        public int DeductHealth(int amount)
        {
                ArgumentOutOfRangeException.ThrowIfNegative(amount);
                if (!IsAlive || amount == 0)
                {
                        return 0;
                }

                int deducted = Math.Min(CurrentHealth, amount);
                CurrentHealth -= deducted;
                return deducted;
        }

        public int ApplyCalculatedDamage(int amount, long hitId = 0, float invulnerabilityDuration = 0f)
        {
                ArgumentOutOfRangeException.ThrowIfNegative(amount);
                ArgumentOutOfRangeException.ThrowIfNegative(invulnerabilityDuration);

                if (!CanAcceptHit(hitId))
                {
                        return 0;
                }

                int applied = Math.Min(CurrentHealth, amount);
                CurrentHealth -= applied;
                if (hitId > 0)
                {
                        RecordHit(hitId);
                }

                if (applied > 0)
                {
                        ApplyInvulnerability(invulnerabilityDuration);
                }

                return applied;
        }

        public void ApplyInvulnerability(float invulnerabilityDuration)
        {
                float invuln = invulnerabilityDuration > 0f
                        ? invulnerabilityDuration
                        : DefaultInvulnerabilityDuration;
                if (invuln > 0f)
                {
                        InvulnerabilityRemaining = MathF.Max(InvulnerabilityRemaining, invuln);
                }
        }

        public int Heal(int amount)
        {
                ArgumentOutOfRangeException.ThrowIfNegative(amount);
                if (!IsAlive || amount == 0)
                {
                        return 0;
                }

                int healed = Math.Min(MaxHealth - CurrentHealth, amount);
                CurrentHealth += healed;
                return healed;
        }

        public void ResetHealth(int? newMaxHealth = null)
        {
                if (newMaxHealth is int maxHp)
                {
                        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxHp);
                        MaxHealth = maxHp;
                }

                CurrentHealth = MaxHealth;
                InvulnerabilityRemaining = 0f;
                ClearHitHistory();
        }

        public void ClearHitHistory()
        {
                Array.Clear(_recentHitIds);
                _hitWriteIndex = 0;
        }

        public bool HasRecordedHit(long hitId)
        {
                if (hitId <= 0)
                {
                        return false;
                }

                for (int i = 0; i < _recentHitIds.Length; ++i)
                {
                        if (_recentHitIds[i] == hitId)
                        {
                                return true;
                        }
                }

                return false;
        }

        public void RecordHit(long hitId)
        {
                if (hitId <= 0)
                {
                        return;
                }

                _recentHitIds[_hitWriteIndex] = hitId;
                _hitWriteIndex = (_hitWriteIndex + 1) % _recentHitIds.Length;
        }
}
