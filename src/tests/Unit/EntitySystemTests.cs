#nullable enable

using Microsoft.Xna.Framework;
using Xunit;

namespace StarBreaker.Tests.Unit;

[Collection("StaticSystems")]
public sealed class EntitySystemTests
{
        public EntitySystemTests()
        {
                EntitySystem.EntityLength = 16;
        }

        [Fact]
        public void Update_InvokesBehaviorOnlyForActiveEntities()
        {
                EntitySystem.Entities[0] = new Entity { id = 1, active = true, entity_Pos = new Vector2(10, 0) };
                EntitySystem.Entities[1] = new Entity { id = 2, active = false, entity_Pos = new Vector2(10, 0) };

                EntitySystem.SetBehavior(0, (ref Entity e) => e.entity_Pos.X += 5);
                EntitySystem.SetBehavior(1, (ref Entity e) => e.entity_Pos.X += 5);

                EntitySystem.Update();

                Assert.Equal(15f, EntitySystem.Entities[0].entity_Pos.X);
                Assert.Equal(10f, EntitySystem.Entities[1].entity_Pos.X);
        }

        [Fact]
        public void EntityLength_ReallocatesAndClearsExistingSlots()
        {
                EntitySystem.Entities[0] = new Entity { id = 9, active = true };
                EntitySystem.SetBehavior(0, (ref Entity e) => e.id = 99);

                EntitySystem.EntityLength = 8;

                Assert.Equal(8, EntitySystem.Entities.Length);
                Assert.False(EntitySystem.Entities[0].active);
                Assert.Null(EntitySystem.Behaviors[0]);
        }
}
