using Microsoft.Xna.Framework;

namespace StarBreaker;

// 强调: 更好的性能分配
public struct Entity
{
        // 所有实体必然有自己位置,设计如此
        public Vector2 entity_Pos;
        public int id;
        public bool active;
}
