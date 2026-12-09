#nullable enable

using System;
using Microsoft.Xna.Framework;

namespace StarBreaker.Entities.Components;

public readonly record struct DamagePacket(
        int Amount,
        int SourceTeam = 0,
        long HitId = 0,
        Vector2 Knockback = default,
        float InvulnerabilityDuration = 0f
);

public readonly record struct DamageResult(
        bool Applied,
        int AppliedAmount,
        bool Fatal,
        Vector2 Knockback
);

public sealed class HealthComponent
{
        public const int MaxTrackedHits = 32;

        public readonly long[] _recentHitIds = new long[MaxTrackedHits];
        public int _hitWriteIndex;
        public int MaxHealth;
        public int CurrentHealth;
        public int Team;
        public float InvulnerabilityRemaining;
        public float DefaultInvulnerabilityDuration;

        public bool IsAlive => CurrentHealth > 0;
        public bool IsInvulnerable => InvulnerabilityRemaining > 0f;

        public HealthComponent(
                int maxHealth,
                int team = 0,
                float defaultInvulnerabilityDuration = 0f
        )
        {
                ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxHealth);
                ArgumentOutOfRangeException.ThrowIfNegative(defaultInvulnerabilityDuration);

                MaxHealth = maxHealth;
                CurrentHealth = maxHealth;
                Team = team;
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

        public bool CanTakeDamage(int sourceTeam, long hitId = 0)
        {
                if (!IsAlive || IsInvulnerable)
                {
                        return false;
                }

                if (Team != 0 && sourceTeam == Team)
                {
                        return false;
                }

                if (hitId > 0 && HasRecordedHit(hitId))
                {
                        return false;
                }

                return true;
        }

        public DamageResult TryApplyDamage(in DamagePacket packet)
        {
                ArgumentOutOfRangeException.ThrowIfNegative(packet.Amount);
                ArgumentOutOfRangeException.ThrowIfNegative(packet.InvulnerabilityDuration);

                if (packet.Amount == 0 || !CanTakeDamage(packet.SourceTeam, packet.HitId))
                {
                        return default;
                }

                int applied = Math.Min(CurrentHealth, packet.Amount);
                CurrentHealth -= applied;
                if (packet.HitId > 0)
                {
                        RecordHit(packet.HitId);
                }

                float invuln = packet.InvulnerabilityDuration > 0f
                        ? packet.InvulnerabilityDuration
                        : DefaultInvulnerabilityDuration;
                if (invuln > 0f)
                {
                        InvulnerabilityRemaining = MathF.Max(InvulnerabilityRemaining, invuln);
                }

                return new DamageResult(true, applied, CurrentHealth == 0, packet.Knockback);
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
                _recentHitIds[_hitWriteIndex] = hitId;
                _hitWriteIndex = (_hitWriteIndex + 1) % _recentHitIds.Length;
        }
}
