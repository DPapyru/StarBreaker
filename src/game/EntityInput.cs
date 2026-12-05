namespace StarBreaker.Game;

public readonly record struct EntityButton(string Id);

public readonly record struct EntityPressMode(string Id);

public readonly record struct EntityButtonInput(EntityButton Button, EntityPressMode Mode);

public readonly record struct EntityInput(ReadOnlyMemory<EntityButtonInput> Buttons);
