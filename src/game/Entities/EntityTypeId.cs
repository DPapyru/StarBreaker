#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace StarBreaker.Entities;

public enum EntityCategory
{
        Unknown = 0,
        Player = 1,
        Character = 2,
        Prop = 3,
        Projectile = 4,
        Effect = 5,
        Custom = 6,
}

public readonly record struct EntityTypeId(int Value)
{
        public static readonly EntityTypeId None = new(0);
        public static readonly EntityTypeId Player = new(1);

        public bool IsNone => Value == 0;
}

public static class EntityTypeCatalog
{
        public const int FirstDynamicId = 2;

        public static readonly Dictionary<string, EntityTypeId> _nameToId = new(StringComparer.Ordinal);
        public static readonly Dictionary<EntityTypeId, string> _idToName = new();
        public static readonly Dictionary<EntityTypeId, EntityCategory> _idToCategory = new();
        public static int _nextTypeId = FirstDynamicId;

        static EntityTypeCatalog() => Reset();

        public static void Reset()
        {
                _nameToId.Clear();
                _idToName.Clear();
                _idToCategory.Clear();
                _nextTypeId = FirstDynamicId;
                RegisterBuiltIn("none", EntityTypeId.None, EntityCategory.Unknown);
                RegisterBuiltIn("player", EntityTypeId.Player, EntityCategory.Player);
        }

        public static EntityTypeId Register(string name, EntityCategory category = EntityCategory.Custom)
        {
                ArgumentException.ThrowIfNullOrWhiteSpace(name);
                if (_nameToId.TryGetValue(name, out EntityTypeId existing))
                        return existing;

                var typeId = new EntityTypeId(_nextTypeId++);
                _nameToId.Add(name, typeId);
                _idToName.Add(typeId, name);
                _idToCategory.Add(typeId, category);
                return typeId;
        }

        public static bool TryGetId(string name, out EntityTypeId typeId)
        {
                if (string.IsNullOrWhiteSpace(name))
                {
                        typeId = EntityTypeId.None;
                        return false;
                }

                return _nameToId.TryGetValue(name, out typeId);
        }

        public static bool TryGetName(EntityTypeId typeId, [NotNullWhen(true)] out string? name) =>
                _idToName.TryGetValue(typeId, out name);

        public static EntityCategory GetCategory(EntityTypeId typeId) =>
                _idToCategory.TryGetValue(typeId, out EntityCategory category) ? category : EntityCategory.Unknown;

        public static void RegisterBuiltIn(string name, EntityTypeId typeId, EntityCategory category)
        {
                _nameToId[name] = typeId;
                _idToName[typeId] = name;
                _idToCategory[typeId] = category;
        }
}
