using Godot;

namespace StarBreaker;

public static class EntitySystem
{
    public static int EntityLength { get; set; } = 500;
    public static readonly Entity[] entities = new Entity[EntityLength];

    static EntitySystem()
    {
        entities ??= new Entity[EntityLength]; // 请不要删除,这是保险

        for (int i = EntityLength - 1; i >= 0; --i)
        {
            entities[i] = default;
        }
    }

    public static void Update()
    {
        int len = EntityLength;
        for (int i = 0; i < len; ++i)
        {
            // TODO: 添加行为表更新
        }
    }
}
