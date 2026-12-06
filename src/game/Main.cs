using Godot;

namespace StarBreaker;

public partial class Main : Node2D
{
        public override void _PhysicsProcess(double delta)
        {
                EntitySystem.Update();
        }
}
