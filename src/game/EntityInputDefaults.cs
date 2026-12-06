namespace StarBreaker.Game;

public static class EntityButtons
{
        public static readonly EntityButton Left = EntityButton.Create();
        public static readonly EntityButton Right = EntityButton.Create();
        public static readonly EntityButton Special = EntityButton.Create();
        public static readonly EntityButton MoveLeft = EntityButton.Create();
        public static readonly EntityButton MoveRight = EntityButton.Create();
        public static readonly EntityButton MoveUp = EntityButton.Create();
        public static readonly EntityButton MoveDown = EntityButton.Create();
}

public static class EntityPressModes
{
        public static readonly EntityPressMode Pressed = EntityPressMode.Create();
        public static readonly EntityPressMode Released = EntityPressMode.Create();
        public static readonly EntityPressMode ShortPress = EntityPressMode.Create();
        public static readonly EntityPressMode LongPress = EntityPressMode.Create();
        public static readonly EntityPressMode ShortPressAfterPause = EntityPressMode.Create();
        public static readonly EntityPressMode LongPressAfterPause = EntityPressMode.Create();
}
