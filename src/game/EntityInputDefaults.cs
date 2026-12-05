namespace StarBreaker.Game;

public static class EntityButtons
{
        public static readonly EntityButton Left = new("left");
        public static readonly EntityButton Right = new("right");
        public static readonly EntityButton Special = new("special");
        public static readonly EntityButton MoveLeft = new("move-left");
        public static readonly EntityButton MoveRight = new("move-right");
        public static readonly EntityButton MoveUp = new("move-up");
        public static readonly EntityButton MoveDown = new("move-down");
}

public static class EntityPressModes
{
        public static readonly EntityPressMode Pressed = new("pressed");
        public static readonly EntityPressMode Released = new("released");
        public static readonly EntityPressMode ShortPress = new("short-press");
        public static readonly EntityPressMode LongPress = new("long-press");
        public static readonly EntityPressMode ShortPressAfterPause = new("short-press-after-pause");
        public static readonly EntityPressMode LongPressAfterPause = new("long-press-after-pause");
}
