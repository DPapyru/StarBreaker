#nullable enable

using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using StarBreaker.Combat;
using StarBreaker.Entities;
using StarBreaker.Entities.Components;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 伤害系统战斗门禁、重叠结算、防御兜底、零伤害处理与死亡实体扫描清理的单元测试。
/// </summary>
[Collection("StaticSystems")]
public sealed class DamageSystemTests
{
        /// <summary>
        /// 在每个测试运行前初始化实体池并重置注册制阵营系统。
        /// </summary>
        public DamageSystemTests()
        {
                EntitySystem.Initialize(16, clearBlueprints: true);
                FactionSystem.Reset();
        }

        /// <summary>
        /// 验证战斗门禁对空参数、实体激活状态、自伤、伤害开关及无血量实体的拦截行为。
        /// </summary>
        [Fact]
        public void CanAttack_And_TryApplyAttack_ValidateStateSelfAndComponents()
        {
                EntitySystem.RegisterBlueprint("unit");
                Entity attacker = EntitySystem.Spawn("unit");
                Entity defender = EntitySystem.Spawn("unit");

                Assert.Throws<ArgumentNullException>(() => DamageSystem.CanAttack(null!, defender));
                Assert.Throws<ArgumentNullException>(() => DamageSystem.CanAttack(attacker, null!));
                Assert.Throws<ArgumentNullException>(() => DamageSystem.TryApplyAttack(null!, defender));
                Assert.Throws<ArgumentNullException>(() => DamageSystem.TryApplyAttack(attacker, null!));
                Assert.Throws<ArgumentNullException>(() => DamageSystem.ResolveOverlaps(null!, new List<Entity>()));
                Assert.Throws<ArgumentNullException>(() => DamageSystem.ResolveOverlaps(attacker, null!));

                Assert.False(DamageSystem.CanAttack(attacker, defender));
                Assert.False(DamageSystem.TryApplyAttack(attacker, defender).HitAccepted);

                var attackerDamage = attacker.AddComponent(new DamageComponent(DamageEntry.Physical(25f), enabled: false));
                defender.AddComponent(new DefenseComponent(defenseLevel: 1, physicalDefense: 5f));

                Assert.False(DamageSystem.CanAttack(attacker, defender));
                attackerDamage.BeginAttack();
                Assert.False(DamageSystem.CanAttack(attacker, defender));
                Assert.False(DamageSystem.TryApplyAttack(attacker, defender).HitAccepted);

                defender.AddComponent(new HealthComponent(maxHealth: 100));
                Assert.False(DamageSystem.CanAttack(attacker, attacker));
                Assert.False(DamageSystem.TryApplyAttack(attacker, attacker).HitAccepted);
                Assert.True(DamageSystem.CanAttack(attacker, defender));

                attackerDamage.EndAttack();
                Assert.False(DamageSystem.CanAttack(attacker, defender));
                Assert.False(DamageSystem.TryApplyAttack(attacker, defender).HitAccepted);

                attackerDamage.BeginAttack();
                EntitySystem.Despawn(defender);
                Assert.False(DamageSystem.CanAttack(attacker, defender));
                Assert.False(DamageSystem.TryApplyAttack(attacker, defender).HitAccepted);

                Entity activeDefender = EntitySystem.Spawn("unit");
                activeDefender.AddComponent(new HealthComponent(maxHealth: 100));
                EntitySystem.Despawn(attacker);
                Assert.False(DamageSystem.CanAttack(attacker, activeDefender));
                Assert.False(DamageSystem.TryApplyAttack(attacker, activeDefender).HitAccepted);
        }

        /// <summary>
        /// 验证缺失防御组件时走零防御兜底结算，且致命攻击不会直接销毁目标实体。
        /// </summary>
        [Fact]
        public void TryApplyAttack_UsesZeroDefenseFallbackAndDefersDespawn()
        {
                EntitySystem.RegisterBlueprint("combatant");
                Entity attacker = EntitySystem.Spawn("combatant");
                Entity defender = EntitySystem.Spawn("combatant");

                attacker.AddComponent(new FactionComponent(FactionSystem.Player));
                attacker.AddComponent(
                        new DamageComponent(
                                DamageEntry.Physical(35f),
                                enabled: true,
                                knockback: new Vector2(6f, -2f),
                                invulnerabilityDuration: 0.4f
                        )
                );

                defender.AddComponent(new FactionComponent(FactionSystem.Enemy));
                var defenderHealth = defender.AddComponent(new HealthComponent(maxHealth: 30));
                EntityHandle defenderHandle = defender.Handle;

                Assert.True(DamageSystem.CanAttack(attacker, defender));
                DamageApplyResult result = DamageSystem.TryApplyAttack(attacker, defender);

                Assert.True(result.HitAccepted);
                Assert.Equal(30, result.AppliedAmount);
                Assert.True(result.Fatal);
                Assert.Equal(new Vector2(6f, -2f), result.Knockback);
                Assert.Equal(35, result.Calculation.TotalDamage);
                Assert.Equal(0, defenderHealth.CurrentHealth);
                Assert.False(defenderHealth.IsAlive);
                Assert.True(defender.Active);
                Assert.True(EntitySystem.IsAlive(defenderHandle));
                Assert.False(DamageSystem.CanAttack(attacker, defender));
        }

        /// <summary>
        /// 验证伤害系统遵循阵营关系、自定义阵营覆盖与 IgnoreFaction 开关。
        /// </summary>
        [Fact]
        public void TryApplyAttack_EnforcesFactionRulesAndIgnoreFaction()
        {
                EntitySystem.RegisterBlueprint("unit");
                Entity attacker = EntitySystem.Spawn("unit");
                Entity ally = EntitySystem.Spawn("unit");
                Entity neutral = EntitySystem.Spawn("unit");

                attacker.AddComponent(new FactionComponent(FactionSystem.Player));
                var damage = attacker.AddComponent(new DamageComponent(DamageEntry.Physical(20f), enabled: true));

                ally.AddComponent(new FactionComponent(FactionSystem.Player));
                var allyHealth = ally.AddComponent(new HealthComponent(maxHealth: 100));

                neutral.AddComponent(new FactionComponent(FactionSystem.Neutral));
                var neutralHealth = neutral.AddComponent(new HealthComponent(maxHealth: 100));

                Assert.False(DamageSystem.CanAttack(attacker, ally));
                Assert.False(DamageSystem.TryApplyAttack(attacker, ally).HitAccepted);
                Assert.Equal(100, allyHealth.CurrentHealth);

                damage.IgnoreFaction = true;
                Assert.True(DamageSystem.CanAttack(attacker, ally));
                DamageApplyResult friendlyFire = DamageSystem.TryApplyAttack(attacker, ally);
                Assert.True(friendlyFire.HitAccepted);
                Assert.Equal(20, friendlyFire.AppliedAmount);
                Assert.Equal(80, allyHealth.CurrentHealth);

                damage.IgnoreFaction = false;
                FactionSystem.SetRelation(FactionSystem.Player, FactionSystem.Neutral, FactionRelation.Friendly);
                Assert.False(DamageSystem.CanAttack(attacker, neutral));
                Assert.Equal(100, neutralHealth.CurrentHealth);

                FactionSystem.SetRelation(FactionSystem.Player, FactionSystem.Neutral, FactionRelation.Hostile);
                Assert.True(DamageSystem.CanAttack(attacker, neutral));
                Assert.True(DamageSystem.TryApplyAttack(attacker, neutral).HitAccepted);
                Assert.Equal(80, neutralHealth.CurrentHealth);
        }

        /// <summary>
        /// 验证攻击开关、HitId 去重以及受击后无敌时间窗口的联动行为。
        /// </summary>
        [Fact]
        public void TryApplyAttack_EnforcesBeginEndAttackHitIdAndInvulnerabilityWindow()
        {
                EntitySystem.RegisterBlueprint("fighter");
                Entity attacker = EntitySystem.Spawn("fighter");
                Entity defender = EntitySystem.Spawn("fighter");

                attacker.AddComponent(new FactionComponent(FactionSystem.Player));
                var damage = attacker.AddComponent(
                        new DamageComponent(
                                DamageEntry.Physical(25f),
                                enabled: false,
                                invulnerabilityDuration: 0.5f
                        )
                );

                defender.AddComponent(new FactionComponent(FactionSystem.Enemy));
                var health = defender.AddComponent(new HealthComponent(maxHealth: 100));
                defender.AddComponent(new DefenseComponent(defenseLevel: 0, physicalDefense: 5f));

                Assert.False(DamageSystem.CanAttack(attacker, defender));

                long firstHitId = damage.BeginAttack();
                Assert.Equal(1L, firstHitId);
                DamageApplyResult first = DamageSystem.TryApplyAttack(attacker, defender);
                Assert.True(first.HitAccepted);
                Assert.Equal(20, first.AppliedAmount);
                Assert.Equal(80, health.CurrentHealth);
                Assert.True(health.IsInvulnerable);

                DamageApplyResult duplicate = DamageSystem.TryApplyAttack(attacker, defender);
                Assert.False(duplicate.HitAccepted);

                long secondHitId = damage.BeginAttack();
                Assert.Equal(2L, secondHitId);
                Assert.False(DamageSystem.CanAttack(attacker, defender));
                Assert.False(DamageSystem.TryApplyAttack(attacker, defender).HitAccepted);
                Assert.False(health.HasRecordedHit(secondHitId));

                health.Tick(0.6f);
                Assert.False(health.IsInvulnerable);
                Assert.True(DamageSystem.CanAttack(attacker, defender));
                DamageApplyResult second = DamageSystem.TryApplyAttack(attacker, defender);
                Assert.True(second.HitAccepted);
                Assert.Equal(20, second.AppliedAmount);
                Assert.Equal(60, health.CurrentHealth);

                damage.EndAttack();
                Assert.False(DamageSystem.CanAttack(attacker, defender));
        }

        /// <summary>
        /// 验证公式结算为 0 伤害时仍会记录 HitId 防止重复判定，同时不会触发受击无敌帧。
        /// </summary>
        [Fact]
        public void TryApplyAttack_ZeroDamageHitRecordsHitIdWithoutTriggeringInvulnerability()
        {
                EntitySystem.RegisterBlueprint("unit");
                Entity weakAttacker = EntitySystem.Spawn("unit");
                Entity strongAttacker = EntitySystem.Spawn("unit");
                Entity defender = EntitySystem.Spawn("unit");

                weakAttacker.AddComponent(new FactionComponent(FactionSystem.Player));
                weakAttacker.AddComponent(
                        new DamageComponent(
                                DamageEntry.Physical(20f),
                                enabled: true,
                                invulnerabilityDuration: 1.0f
                        )
                );
                weakAttacker.GetComponent<DamageComponent>().BeginAttack(7L);

                strongAttacker.AddComponent(new FactionComponent(FactionSystem.Player));
                strongAttacker.AddComponent(new DamageComponent(DamageEntry.Physical(150f), enabled: true));
                strongAttacker.GetComponent<DamageComponent>().BeginAttack(8L);

                defender.AddComponent(new FactionComponent(FactionSystem.Enemy));
                var health = defender.AddComponent(new HealthComponent(maxHealth: 100));
                defender.AddComponent(new DefenseComponent(defenseLevel: 0, physicalDefense: 100f));

                DamageApplyResult zeroHit = DamageSystem.TryApplyAttack(weakAttacker, defender);
                Assert.True(zeroHit.HitAccepted);
                Assert.Equal(0, zeroHit.AppliedAmount);
                Assert.False(zeroHit.Fatal);
                Assert.Equal(0, zeroHit.Calculation.TotalDamage);
                Assert.True(health.HasRecordedHit(7L));
                Assert.False(health.IsInvulnerable);
                Assert.False(DamageSystem.CanAttack(weakAttacker, defender));

                DamageApplyResult followUpHit = DamageSystem.TryApplyAttack(strongAttacker, defender);
                Assert.True(followUpHit.HitAccepted);
                Assert.Equal(50, followUpHit.AppliedAmount);
                Assert.Equal(50, health.CurrentHealth);
        }

        /// <summary>
        /// 验证碰撞重叠结算只命中有效敌方血量实体并按组件启用状态清理缓存与结果列表。
        /// </summary>
        [Fact]
        public void ResolveOverlaps_FiltersTargetsAndPopulatesAcceptedResults()
        {
                EntitySystem.RegisterBlueprint("actor");
                Entity attacker = EntitySystem.Spawn("actor", new Vector2(0f, 0f));
                Entity hostile = EntitySystem.Spawn("actor", new Vector2(10f, 0f));
                Entity ally = EntitySystem.Spawn("actor", new Vector2(10f, 0f));
                Entity prop = EntitySystem.Spawn("actor", new Vector2(10f, 0f));
                Entity maskedOut = EntitySystem.Spawn("actor", new Vector2(10f, 0f));
                Entity distant = EntitySystem.Spawn("actor", new Vector2(100f, 0f));

                var attackerCollider = attacker.AddComponent(new ColliderComponent(new Vector2(20f, 20f), layer: 1u, mask: 2u, isTrigger: true));
                var attackerDamage = attacker.AddComponent(new DamageComponent(DamageEntry.Physical(25f), enabled: false));
                attacker.AddComponent(new FactionComponent(FactionSystem.Player));

                hostile.AddComponent(new ColliderComponent(new Vector2(20f, 20f), layer: 2u, mask: 0u));
                hostile.AddComponent(new FactionComponent(FactionSystem.Enemy));
                var hostileHealth = hostile.AddComponent(new HealthComponent(maxHealth: 50));

                ally.AddComponent(new ColliderComponent(new Vector2(20f, 20f), layer: 2u, mask: 0u));
                ally.AddComponent(new FactionComponent(FactionSystem.Player));
                var allyHealth = ally.AddComponent(new HealthComponent(maxHealth: 50));

                prop.AddComponent(new ColliderComponent(new Vector2(20f, 20f), layer: 2u, mask: 0u));
                prop.AddComponent(new FactionComponent(FactionSystem.Enemy));

                maskedOut.AddComponent(new ColliderComponent(new Vector2(20f, 20f), layer: 4u, mask: 0u));
                maskedOut.AddComponent(new FactionComponent(FactionSystem.Enemy));
                var maskedOutHealth = maskedOut.AddComponent(new HealthComponent(maxHealth: 50));

                distant.AddComponent(new ColliderComponent(new Vector2(20f, 20f), layer: 2u, mask: 0u));
                distant.AddComponent(new FactionComponent(FactionSystem.Enemy));
                var distantHealth = distant.AddComponent(new HealthComponent(maxHealth: 50));

                var overlapBuffer = new List<Entity> { prop };
                var results = new List<DamageApplyResult> { new(true, 99, false, Vector2.Zero, default) };

                Assert.Equal(0, DamageSystem.ResolveOverlaps(attacker, overlapBuffer, results));
                Assert.Empty(overlapBuffer);
                Assert.Empty(results);

                attackerDamage.BeginAttack();
                attackerCollider.Enabled = false;
                Assert.Equal(0, DamageSystem.ResolveOverlaps(attacker, overlapBuffer, results));

                attackerCollider.Enabled = true;
                int hitCount = DamageSystem.ResolveOverlaps(attacker, overlapBuffer, results);

                Assert.Equal(1, hitCount);
                Assert.Single(results);
                Assert.True(results[0].HitAccepted);
                Assert.Equal(25, results[0].AppliedAmount);
                Assert.Equal(25, hostileHealth.CurrentHealth);
                Assert.Equal(50, allyHealth.CurrentHealth);
                Assert.Equal(50, maskedOutHealth.CurrentHealth);
                Assert.Equal(50, distantHealth.CurrentHealth);

                attackerDamage.BeginAttack();
                Assert.Equal(1, DamageSystem.ResolveOverlaps(attacker, overlapBuffer));
                Assert.Equal(0, hostileHealth.CurrentHealth);
                Assert.False(hostileHealth.IsAlive);
        }

        /// <summary>
        /// 验证统一扫描销毁接口会回收全部死亡血量实体并保留存活与无血量实体。
        /// </summary>
        [Fact]
        public void DespawnDeadEntities_SweepsAllDeadHealthEntitiesAndReturnsCount()
        {
                Assert.Equal(0, DamageSystem.DespawnDeadEntities());

                EntitySystem.RegisterBlueprint("entity");
                Entity attacker = EntitySystem.Spawn("entity");
                attacker.AddComponent(new FactionComponent(FactionSystem.Player));
                attacker.AddComponent(new DamageComponent(DamageEntry.Physical(20f), enabled: true));

                Entity deadByCombat = EntitySystem.Spawn("entity");
                deadByCombat.AddComponent(new FactionComponent(FactionSystem.Enemy));
                deadByCombat.AddComponent(new HealthComponent(maxHealth: 15));
                EntityHandle deadByCombatHandle = deadByCombat.Handle;

                Entity deadByDirectDeduct = EntitySystem.Spawn("entity");
                var directHealth = deadByDirectDeduct.AddComponent(new HealthComponent(maxHealth: 20));
                EntityHandle deadByDirectHandle = deadByDirectDeduct.Handle;

                Entity aliveEntity = EntitySystem.Spawn("entity");
                var aliveHealth = aliveEntity.AddComponent(new HealthComponent(maxHealth: 30));
                EntityHandle aliveHandle = aliveEntity.Handle;

                Entity noHealthEntity = EntitySystem.Spawn("entity");
                EntityHandle noHealthHandle = noHealthEntity.Handle;

                Assert.True(DamageSystem.TryApplyAttack(attacker, deadByCombat).Fatal);
                Assert.Equal(20, directHealth.DeductHealth(20));
                Assert.Equal(10, aliveHealth.DeductHealth(10));

                Assert.Equal(5, EntitySystem.ActiveCount);

                int despawned = DamageSystem.DespawnDeadEntities();
                Assert.Equal(2, despawned);
                Assert.False(EntitySystem.IsAlive(deadByCombatHandle));
                Assert.False(EntitySystem.IsAlive(deadByDirectHandle));
                Assert.True(EntitySystem.IsAlive(aliveHandle));
                Assert.True(EntitySystem.IsAlive(noHealthHandle));
                Assert.True(EntitySystem.IsAlive(attacker.Handle));
                Assert.Equal(3, EntitySystem.ActiveCount);

                Assert.Equal(0, DamageSystem.DespawnDeadEntities());
        }
}
