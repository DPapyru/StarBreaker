#nullable enable

using System;
using StarBreaker.Combat;
using StarBreaker.Entities;
using StarBreaker.Entities.Components;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 注册制阵营系统、阵营关系覆盖与阵营组件伤害判定的单元测试。
/// </summary>
[Collection("StaticSystems")]
public sealed class FactionSystemTests
{
        /// <summary>
        /// 在每个测试运行前重置阵营注册表与实体池状态。
        /// </summary>
        public FactionSystemTests()
        {
                FactionSystem.Reset();
                EntitySystem.Initialize(16, clearBlueprints: true);
        }

        /// <summary>
        /// 验证内置阵营常量、默认双向名称映射以及重复注册内置名称的幂等性。
        /// </summary>
        [Fact]
        public void BuiltInFactions_HaveStableConstantsAndMappings()
        {
                Assert.True(FactionId.None.IsNone);
                Assert.Equal(FactionId.None, FactionSystem.None);
                Assert.False(FactionSystem.Player.IsNone);
                Assert.False(FactionSystem.Enemy.IsNone);
                Assert.False(FactionSystem.Neutral.IsNone);
                Assert.NotEqual(FactionSystem.Player, FactionSystem.Enemy);
                Assert.NotEqual(FactionSystem.Player, FactionSystem.Neutral);
                Assert.NotEqual(FactionSystem.Enemy, FactionSystem.Neutral);

                Assert.True(FactionSystem.TryGetId("none", out FactionId noneId));
                Assert.Equal(FactionSystem.None, noneId);
                Assert.True(FactionSystem.TryGetId("player", out FactionId playerId));
                Assert.Equal(FactionSystem.Player, playerId);
                Assert.True(FactionSystem.TryGetId("enemy", out FactionId enemyId));
                Assert.Equal(FactionSystem.Enemy, enemyId);
                Assert.True(FactionSystem.TryGetId("neutral", out FactionId neutralId));
                Assert.Equal(FactionSystem.Neutral, neutralId);

                Assert.True(FactionSystem.TryGetName(FactionSystem.None, out string? noneName));
                Assert.Equal("none", noneName);
                Assert.True(FactionSystem.TryGetName(FactionSystem.Player, out string? playerName));
                Assert.Equal("player", playerName);
                Assert.True(FactionSystem.TryGetName(FactionSystem.Enemy, out string? enemyName));
                Assert.Equal("enemy", enemyName);
                Assert.True(FactionSystem.TryGetName(FactionSystem.Neutral, out string? neutralName));
                Assert.Equal("neutral", neutralName);

                Assert.Equal(FactionSystem.None, FactionSystem.Register("none"));
                Assert.Equal(FactionSystem.Player, FactionSystem.Register("player"));
                Assert.Equal(FactionSystem.Enemy, FactionSystem.Register("enemy"));
                Assert.Equal(FactionSystem.Neutral, FactionSystem.Register("neutral"));
        }

        /// <summary>
        /// 验证动态字符串注册阵营具备幂等性、支持查询并拒绝空白名称。
        /// </summary>
        [Fact]
        public void Register_DynamicFactions_IsIdempotentAndValidatesInput()
        {
                Assert.Throws<ArgumentNullException>(() => FactionSystem.Register(null!));
                Assert.Throws<ArgumentException>(() => FactionSystem.Register(string.Empty));
                Assert.Throws<ArgumentException>(() => FactionSystem.Register("   "));

                FactionId slime = FactionSystem.Register("slime");
                FactionId goblin = FactionSystem.Register("goblin");

                Assert.False(slime.IsNone);
                Assert.False(goblin.IsNone);
                Assert.NotEqual(slime, goblin);
                Assert.Equal(slime, FactionSystem.Register("slime"));
                Assert.Equal(slime, FactionSystem.Register("Slime"));

                Assert.True(FactionSystem.TryGetId("slime", out FactionId resolvedSlime));
                Assert.Equal(slime, resolvedSlime);
                Assert.True(FactionSystem.TryGetName(slime, out string? slimeName));
                Assert.Equal("slime", slimeName);

                Assert.False(FactionSystem.TryGetId("missing", out FactionId missingId));
                Assert.Equal(FactionId.None, missingId);
                Assert.False(FactionSystem.TryGetId(" ", out _));
                Assert.False(FactionSystem.TryGetName(new FactionId(999), out string? missingName));
                Assert.Null(missingName);
        }

        /// <summary>
        /// 验证默认关系规则：None 兜底敌对、同阵营友好以及不同阵营敌对。
        /// </summary>
        [Fact]
        public void DefaultRelations_EnforceNoneFallbackSameFriendlyAndDifferentHostile()
        {
                FactionId bandits = FactionSystem.Register("bandits");

                Assert.Equal(FactionRelation.Hostile, FactionSystem.GetRelation(FactionSystem.None, FactionSystem.None));
                Assert.Equal(FactionRelation.Hostile, FactionSystem.GetRelation(FactionSystem.None, FactionSystem.Player));
                Assert.Equal(FactionRelation.Hostile, FactionSystem.GetRelation(FactionSystem.Player, FactionSystem.None));
                Assert.True(FactionSystem.CanDamage(FactionSystem.None, FactionSystem.None));
                Assert.True(FactionSystem.CanDamage(FactionSystem.None, FactionSystem.Player));
                Assert.True(FactionSystem.CanDamage(FactionSystem.Player, FactionSystem.None));

                Assert.Equal(FactionRelation.Friendly, FactionSystem.GetRelation(FactionSystem.Player, FactionSystem.Player));
                Assert.Equal(FactionRelation.Friendly, FactionSystem.GetRelation(bandits, bandits));
                Assert.False(FactionSystem.CanDamage(FactionSystem.Player, FactionSystem.Player));
                Assert.False(FactionSystem.CanDamage(bandits, bandits));

                Assert.Equal(FactionRelation.Hostile, FactionSystem.GetRelation(FactionSystem.Player, FactionSystem.Enemy));
                Assert.Equal(FactionRelation.Hostile, FactionSystem.GetRelation(FactionSystem.Player, bandits));
                Assert.True(FactionSystem.CanDamage(FactionSystem.Player, FactionSystem.Enemy));
                Assert.True(FactionSystem.CanDamage(FactionSystem.Player, bandits));
        }

        /// <summary>
        /// 验证单向与双向关系覆盖、None 参数校验以及 Reset 对动态状态和覆盖表的清理。
        /// </summary>
        [Fact]
        public void SetRelation_AndReset_ManageOverridesAndClearDynamicRegistrations()
        {
                FactionId merchant = FactionSystem.Register("merchant");
                FactionId guard = FactionSystem.Register("guard");

                Assert.Throws<ArgumentException>(() => FactionSystem.SetRelation(FactionSystem.None, merchant, FactionRelation.Friendly));
                Assert.Throws<ArgumentException>(() => FactionSystem.SetRelation(merchant, FactionSystem.None, FactionRelation.Friendly));

                FactionSystem.SetRelation(FactionSystem.Player, merchant, FactionRelation.Friendly);
                Assert.Equal(FactionRelation.Friendly, FactionSystem.GetRelation(FactionSystem.Player, merchant));
                Assert.False(FactionSystem.CanDamage(FactionSystem.Player, merchant));
                Assert.Equal(FactionRelation.Hostile, FactionSystem.GetRelation(merchant, FactionSystem.Player));
                Assert.True(FactionSystem.CanDamage(merchant, FactionSystem.Player));

                FactionSystem.SetRelation(FactionSystem.Player, guard, FactionRelation.Friendly, bidirectional: true);
                Assert.False(FactionSystem.CanDamage(FactionSystem.Player, guard));
                Assert.False(FactionSystem.CanDamage(guard, FactionSystem.Player));

                FactionSystem.SetRelation(guard, guard, FactionRelation.Hostile);
                Assert.True(FactionSystem.CanDamage(guard, guard));

                FactionSystem.Reset();

                Assert.False(FactionSystem.TryGetId("merchant", out _));
                Assert.False(FactionSystem.TryGetName(merchant, out _));
                Assert.Equal(FactionRelation.Hostile, FactionSystem.GetRelation(FactionSystem.Player, FactionSystem.Neutral));
                Assert.True(FactionSystem.TryGetId("player", out FactionId playerAfterReset));
                Assert.Equal(FactionSystem.Player, playerAfterReset);

                FactionSystem.SetRelation(FactionSystem.Player, FactionSystem.Neutral, FactionRelation.Friendly, bidirectional: true);
                Assert.False(FactionSystem.CanDamage(FactionSystem.Player, FactionSystem.Neutral));
                FactionSystem.Reset();
                Assert.True(FactionSystem.CanDamage(FactionSystem.Player, FactionSystem.Neutral));

                FactionId reRegistered = FactionSystem.Register("merchant");
                Assert.Equal(merchant, reRegistered);
        }

        /// <summary>
        /// 验证 FactionComponent 挂载、移除与 Entity 级别伤害判定及空参数保护。
        /// </summary>
        [Fact]
        public void FactionComponent_AttachmentAndRemoval_DriveEntityCanDamage()
        {
                var defaultComponent = new FactionComponent();
                Assert.Equal(FactionId.None, defaultComponent.Faction);

                EntitySystem.RegisterBlueprint("unit");
                Entity attacker = EntitySystem.Spawn("unit");
                Entity defender = EntitySystem.Spawn("unit");

                Assert.Equal(FactionId.None, FactionSystem.GetEntityFaction(attacker));
                Assert.True(FactionSystem.CanDamage(attacker, defender));

                attacker.AddComponent(new FactionComponent(FactionSystem.Player));
                Assert.Equal(FactionSystem.Player, FactionSystem.GetEntityFaction(attacker));
                Assert.True(FactionSystem.CanDamage(attacker, defender));
                Assert.True(FactionSystem.CanDamage(defender, attacker));

                defender.AddComponent(new FactionComponent(FactionSystem.Player));
                Assert.False(FactionSystem.CanDamage(attacker, defender));

                defender.AddOrReplaceComponent(new FactionComponent(FactionSystem.Enemy));
                Assert.True(FactionSystem.CanDamage(attacker, defender));

                Assert.True(defender.RemoveComponent<FactionComponent>());
                Assert.Equal(FactionId.None, FactionSystem.GetEntityFaction(defender));
                Assert.True(FactionSystem.CanDamage(attacker, defender));

                Assert.Throws<ArgumentNullException>(() => FactionSystem.GetEntityFaction(null!));
                Assert.Throws<ArgumentNullException>(() => FactionSystem.CanDamage(null!, defender));
                Assert.Throws<ArgumentNullException>(() => FactionSystem.CanDamage(attacker, null!));
        }
}
