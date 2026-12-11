#nullable enable

using StarBreaker.Combat;

namespace StarBreaker.Entities.Components;

public sealed class FactionComponent
{
        public FactionId Faction;

        public FactionComponent(FactionId faction = default)
        {
                Faction = faction;
        }
}
