#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using StarBreaker.Entities;
using StarBreaker.Entities.Components;

namespace StarBreaker.Combat;

public readonly record struct FactionId(int Value)
{
        public static readonly FactionId None = new(0);

        public bool IsNone => Value == 0;
}

public enum FactionRelation
{
        Friendly,
        Hostile,
}

public static class FactionSystem
{
        public const int FirstDynamicId = 4;

        public static readonly FactionId None = FactionId.None;
        public static readonly FactionId Player = new(1);
        public static readonly FactionId Enemy = new(2);
        public static readonly FactionId Neutral = new(3);

        public static readonly Dictionary<string, FactionId> _nameToId = new(StringComparer.OrdinalIgnoreCase);
        public static readonly Dictionary<FactionId, string> _idToName = new();
        public static readonly Dictionary<(FactionId Attacker, FactionId Defender), FactionRelation> _relations = new();
        public static int _nextFactionId = FirstDynamicId;

        static FactionSystem()
        {
                Reset();
        }

        public static void Reset()
        {
                _nameToId.Clear();
                _idToName.Clear();
                _relations.Clear();
                _nextFactionId = FirstDynamicId;
                RegisterBuiltIn("none", None);
                RegisterBuiltIn("player", Player);
                RegisterBuiltIn("enemy", Enemy);
                RegisterBuiltIn("neutral", Neutral);
        }

        public static FactionId Register(string name)
        {
                ArgumentException.ThrowIfNullOrWhiteSpace(name);
                if (_nameToId.TryGetValue(name, out FactionId existing))
                {
                        return existing;
                }

                var factionId = new FactionId(_nextFactionId++);
                _nameToId.Add(name, factionId);
                _idToName.Add(factionId, name);
                return factionId;
        }

        public static bool TryGetId(string name, out FactionId factionId)
        {
                if (string.IsNullOrWhiteSpace(name))
                {
                        factionId = FactionId.None;
                        return false;
                }

                return _nameToId.TryGetValue(name, out factionId);
        }

        public static bool TryGetName(FactionId factionId, [NotNullWhen(true)] out string? name)
        {
                return _idToName.TryGetValue(factionId, out name);
        }

        public static void SetRelation(
                FactionId attacker,
                FactionId defender,
                FactionRelation relation,
                bool bidirectional = false
        )
        {
                if (attacker.IsNone)
                {
                        throw new ArgumentException("FactionId.None cannot have explicit relations.", nameof(attacker));
                }

                if (defender.IsNone)
                {
                        throw new ArgumentException("FactionId.None cannot have explicit relations.", nameof(defender));
                }

                _relations[(attacker, defender)] = relation;
                if (bidirectional)
                {
                        _relations[(defender, attacker)] = relation;
                }
        }

        public static FactionRelation GetRelation(FactionId attacker, FactionId defender)
        {
                if (attacker.IsNone || defender.IsNone)
                {
                        return FactionRelation.Hostile;
                }

                if (_relations.TryGetValue((attacker, defender), out FactionRelation relation))
                {
                        return relation;
                }

                return attacker == defender ? FactionRelation.Friendly : FactionRelation.Hostile;
        }

        public static bool CanDamage(FactionId attacker, FactionId defender)
        {
                return GetRelation(attacker, defender) == FactionRelation.Hostile;
        }

        public static FactionId GetEntityFaction(Entity entity)
        {
                ArgumentNullException.ThrowIfNull(entity);
                return entity.TryGetComponent(out FactionComponent? component) ? component.Faction : FactionId.None;
        }

        public static bool CanDamage(Entity attacker, Entity defender)
        {
                return CanDamage(GetEntityFaction(attacker), GetEntityFaction(defender));
        }

        public static void RegisterBuiltIn(string name, FactionId factionId)
        {
                _nameToId[name] = factionId;
                _idToName[factionId] = name;
        }
}
