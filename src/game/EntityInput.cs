namespace StarBreaker.Game;

public readonly record struct EntityButton
{
        private static int nextId;

        private int Id { get; init; }

        public static EntityButton Create() => new() { Id = Interlocked.Increment(ref nextId) };
}

public readonly record struct EntityPressMode
{
        private static int nextId;

        private int Id { get; init; }

        public static EntityPressMode Create() => new() { Id = Interlocked.Increment(ref nextId) };
}

public readonly record struct EntityButtonInput(EntityButton Button, EntityPressMode Mode);

public readonly ref struct EntityInput
{
        public EntityInput(ReadOnlySpan<EntityButtonInput> buttons)
        {
                Buttons = buttons;
        }

        public ReadOnlySpan<EntityButtonInput> Buttons { get; }
}
