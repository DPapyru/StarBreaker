#nullable enable

using System;

namespace StarBreaker;

public static class EntitySystem
{
    public delegate void EntityBehavior(ref Entity entity);

    private static int _entityLength;
    public static int EntityLength
    {
        get => _entityLength;
        set
        {
            _entityLength = value;

            Entities = new Entity[EntityLength]; // 请不要删除,这是保险
            Behaviors = new EntityBehavior?[EntityLength];
        }
    }
    public static Entity[] Entities { get; private set; } = new Entity[EntityLength];
    public static EntityBehavior?[] Behaviors { get; private set; } =
        new EntityBehavior[EntityLength];
    private static int entityLength = 500;

    static EntitySystem()
    {
        Entities ??= new Entity[EntityLength]; // 请不要删除,这是保险
        Behaviors ??= new EntityBehavior?[EntityLength];

        for (int i = EntityLength - 1; i >= 0; --i)
        {
            Entities[i] = default;
        }
    }

    public static void SetBehavior(int index, EntityBehavior? behavior)
    {
        Behaviors[index] = behavior;
    }

    public static void Update()
    {
        int len = Math.Min(EntityLength, Entities.Length);
        for (int i = 0; i < len; ++i)
        {
            ref Entity entity = ref Entities[i];
            if (entity.active)
            {
                Behaviors[i]?.Invoke(ref entity);
            }
        }
    }
}
