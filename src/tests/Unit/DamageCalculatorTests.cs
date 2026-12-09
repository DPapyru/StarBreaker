#nullable enable

using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using StarBreaker.Combat;
using StarBreaker.Entities.Components;
using Xunit;

namespace StarBreaker.Tests.Unit;

/// <summary>
/// 伤害条目、伤害组件、防御组件与基础伤害公式计算的单元测试。
/// </summary>
public sealed class DamageCalculatorTests
{
        /// <summary>
        /// 验证伤害条目的工厂方法与参数非负校验行为。
        /// </summary>
        [Fact]
        public void DamageEntry_ValidatesInputsAndConstructsPhysicalEntries()
        {
                DamageEntry physical = DamageEntry.Physical(42.5f, actionValue: 1.5f, pierceLevel: 2);
                Assert.Equal(DamageType.Physical, physical.Type);
                Assert.Equal(42.5f, physical.BaseDamage);
                Assert.Equal(1.5f, physical.ActionValue);
                Assert.Equal(2, physical.PierceLevel);

                DamageEntry zeroEntry = new(DamageType.Physical, 0f, 0f, 0);
                Assert.Equal(0f, zeroEntry.BaseDamage);
                Assert.Equal(0f, zeroEntry.ActionValue);
                Assert.Equal(0, zeroEntry.PierceLevel);

                Assert.Throws<ArgumentOutOfRangeException>(() => new DamageEntry(DamageType.Physical, -1f));
                Assert.Throws<ArgumentOutOfRangeException>(() => new DamageEntry(DamageType.Physical, 10f, -0.1f));
                Assert.Throws<ArgumentOutOfRangeException>(() => new DamageEntry(DamageType.Physical, 10f, 1f, -1));
        }

        /// <summary>
        /// 验证防御计算函数在三种穿刺分支（含零穿刺对抗零防御走减防御）下的计算结果。
        /// </summary>
        /// <param name="inputDamage">防御计算输入伤害。</param>
        /// <param name="pierceLevel">攻击穿刺等级。</param>
        /// <param name="defenseLevel">目标通用防御等级。</param>
        /// <param name="defenseValue">目标对应伤害类型防御值。</param>
        /// <param name="expected">预期经过防御计算后的伤害值。</param>
        [Theory]
        [InlineData(100f, 0, 0, 25f, 75f)]
        [InlineData(100f, 0, 2, 25f, 75f)]
        [InlineData(100f, 1, 2, 25f, 75f)]
        [InlineData(100f, 2, 2, 25f, 50f)]
        [InlineData(100f, 3, 2, 25f, 100f)]
        [InlineData(100f, 1, 0, 25f, 100f)]
        public void ApplyDefenseFormula_HandlesAllPierceBranches(
                float inputDamage,
                int pierceLevel,
                int defenseLevel,
                float defenseValue,
                float expected
        )
        {
                float actual = DamageSystem.ApplyDefenseFormula(inputDamage, pierceLevel, defenseLevel, defenseValue);
                Assert.Equal(expected, actual);
        }

        /// <summary>
        /// 验证目标未挂载 DefenseComponent 时按零防御兜底计算伤害并保留击退与无敌时间。
        /// </summary>
        [Fact]
        public void CalculateDamage_NullDefense_UsesZeroDefenseFallback()
        {
                var damage = new DamageComponent(
                        DamageEntry.Physical(40f, actionValue: 1.5f, pierceLevel: 0),
                        enabled: true,
                        knockback: new Vector2(12f, -4f),
                        invulnerabilityDuration: 0.35f
                );
                damage.AdditiveDamageBonus = 0.25f;
                damage.StackMultiplicativeBonus(1.2f);

                var entryResults = new List<DamageEntryResult>
                {
                        new(DamageType.Physical, 1f, 1f, 1f, 999),
                };

                DamageCalculationResult result = DamageSystem.CalculateDamage(damage, defense: null, entryResults);

                Assert.Equal(90, result.TotalDamage);
                Assert.Equal(90, result.PhysicalDamage);
                Assert.Equal(1, result.EntryCount);
                Assert.Equal(new Vector2(12f, -4f), result.Knockback);
                Assert.Equal(0.35f, result.InvulnerabilityDuration);
                Assert.False(result.IsBlocked);
                Assert.False(result.CausesStagger);

                Assert.Single(entryResults);
                Assert.Equal(60f, entryResults[0].InputDamage);
                Assert.Equal(60f, entryResults[0].AfterDefenseDamage);
                Assert.Equal(90f, entryResults[0].MultipliedDamage);
                Assert.Equal(90, entryResults[0].FinalDamage);
        }

        /// <summary>
        /// 验证多伤害条目逐项向下取整并钳制非负后求和，同时验证通用防御等级与分类型防御/抗性隔离。
        /// </summary>
        [Fact]
        public void CalculateDamage_MultiEntryFloorsPerEntryAndIsolatesPerTypeDefenses()
        {
                const DamageType elemental = (DamageType)1;
                const DamageType unconfigured = (DamageType)2;

                var damage = new DamageComponent();
                damage.AddEntry(DamageEntry.Physical(baseDamage: 15.9f, actionValue: 1f, pierceLevel: 0));
                damage.AddEntry(new DamageEntry(elemental, baseDamage: 10.9f, actionValue: 1f, pierceLevel: 2));
                damage.AddEntry(new DamageEntry(unconfigured, baseDamage: 8f, actionValue: 1f, pierceLevel: 3));
                damage.AddEntry(DamageEntry.Physical(baseDamage: 3f, actionValue: 1f, pierceLevel: 0));

                var defense = new DefenseComponent(defenseLevel: 2, physicalDefense: 5f, physicalResistance: 1f);
                defense.SetDefense(elemental, 100f);
                defense.SetResistance(elemental, 1f);

                var details = new List<DamageEntryResult>();
                DamageCalculationResult result = DamageSystem.CalculateDamage(damage, defense, details);

                Assert.Equal(4, result.EntryCount);
                Assert.Equal(4, details.Count);

                Assert.Equal(10.9f, details[0].MultipliedDamage, 4);
                Assert.Equal(10, details[0].FinalDamage);

                Assert.Equal(5.45f, details[1].AfterDefenseDamage, 4);
                Assert.Equal(5, details[1].FinalDamage);

                Assert.Equal(0f, defense.GetDefense(unconfigured));
                Assert.Equal(1f, defense.GetResistance(unconfigured));
                Assert.Equal(8f, details[2].AfterDefenseDamage, 4);
                Assert.Equal(8, details[2].FinalDamage);

                Assert.Equal(-2f, details[3].AfterDefenseDamage, 4);
                Assert.Equal(0, details[3].FinalDamage);

                Assert.Equal(10, result.PhysicalDamage);
                Assert.Equal(23, result.TotalDamage);
        }

        /// <summary>
        /// 验证攻击乘算加伤、受击路径 A 乘算减伤连乘、加算加减伤差值钳制以及独立抗性倍率。
        /// </summary>
        [Fact]
        public void CalculateDamage_AppliesAdditivePathAMultiplicativeAndResistanceFactors()
        {
                const DamageType arcane = (DamageType)1;

                var damage = new DamageComponent(DamageEntry.Physical(200f, actionValue: 1f, pierceLevel: 1));
                damage.AddEntry(new DamageEntry(arcane, baseDamage: 200f, actionValue: 1f, pierceLevel: 1));
                damage.AdditiveDamageBonus = 0.5f;
                damage.StackMultiplicativeBonus(1.25f);
                damage.StackMultiplicativeBonus(1.2f);

                var defense = new DefenseComponent(defenseLevel: 0, physicalDefense: 0f, physicalResistance: 0.75f);
                defense.SetResistance(arcane, 0.5f);
                defense.AdditiveDamageReduction = 0.2f;
                defense.StackMultiplicativeDamageTaken(1f - 10f * 0.005f);
                defense.StackMultiplicativeDamageTaken(0.8f);

                Assert.Equal(0.76f, defense.MultiplicativeDamageTakenMultiplier, 5);

                DamageCalculationResult directResult = DamageSystem.CalculateDamage(damage, defense);

                float expectedPhysical = 200f * 1.3f * 1.5f * defense.MultiplicativeDamageTakenMultiplier * 0.75f;
                float expectedArcane = 200f * 1.3f * 1.5f * defense.MultiplicativeDamageTakenMultiplier * 0.5f;
                int expectedTotal = Math.Max(0, (int)MathF.Floor(expectedPhysical)) + Math.Max(0, (int)MathF.Floor(expectedArcane));

                Assert.Equal(Math.Max(0, (int)MathF.Floor(expectedPhysical)), directResult.PhysicalDamage);
                Assert.Equal(expectedTotal, directResult.TotalDamage);
                Assert.Equal(2, directResult.EntryCount);

                damage.ResetModifiers();
                defense.ResetModifiers();
                Assert.Equal(0f, damage.AdditiveDamageBonus);
                Assert.Equal(1f, damage.MultiplicativeDamageMultiplier);
                Assert.Equal(0f, defense.AdditiveDamageReduction);
                Assert.Equal(1f, defense.MultiplicativeDamageTakenMultiplier);
                Assert.Equal(0.75f, defense.GetResistance(DamageType.Physical));
        }

        /// <summary>
        /// 验证高防御、高加算减伤或零抗性等边界条件下伤害下限钳制为 0 且可复用清空条目列表。
        /// </summary>
        [Fact]
        public void CalculateDamage_ClampsTotalDamageFloorAtZero()
        {
                var damage = new DamageComponent(DamageEntry.Physical(30f, actionValue: 1f, pierceLevel: 0));
                var highDefense = new DefenseComponent(defenseLevel: 0, physicalDefense: 50f, physicalResistance: 1f);
                Assert.Equal(0, DamageSystem.CalculateDamage(damage, highDefense).TotalDamage);

                var clampedAdditiveDefense = new DefenseComponent(defenseLevel: 0, physicalDefense: 0f, physicalResistance: 1f)
                {
                        AdditiveDamageReduction = 1.5f,
                };
                Assert.Equal(0, DamageSystem.CalculateDamage(damage, clampedAdditiveDefense).TotalDamage);

                var immuneDefense = new DefenseComponent(defenseLevel: 0, physicalDefense: 0f, physicalResistance: 0f);
                Assert.Equal(0, DamageSystem.CalculateDamage(damage, immuneDefense).TotalDamage);

                damage.ClearEntries();
                var details = new List<DamageEntryResult>
                {
                        new(DamageType.Physical, 10f, 10f, 10f, 10),
                };
                DamageCalculationResult emptyResult = DamageSystem.CalculateDamage(damage, highDefense, details);
                Assert.Equal(0, emptyResult.TotalDamage);
                Assert.Equal(0, emptyResult.EntryCount);
                Assert.Equal(0, emptyResult.PhysicalDamage);
                Assert.Empty(details);
        }

        /// <summary>
        /// 验证攻击生命周期控制、HitId 自增与显式指定、以及组件参数合法性校验。
        /// </summary>
        [Fact]
        public void DamageAndDefenseComponents_ManageAttackStateAndValidateArguments()
        {
                var defaultDamage = new DamageComponent();
                Assert.False(defaultDamage.Enabled);
                Assert.Equal(0L, defaultDamage.CurrentHitId);
                Assert.Equal(1f, defaultDamage.MultiplicativeDamageMultiplier);

                Assert.Equal(1L, defaultDamage.BeginAttack());
                Assert.True(defaultDamage.Enabled);
                Assert.Equal(1L, defaultDamage.CurrentHitId);

                defaultDamage.EndAttack();
                Assert.False(defaultDamage.Enabled);
                Assert.Equal(1L, defaultDamage.CurrentHitId);

                Assert.Equal(2L, defaultDamage.BeginAttack());
                Assert.True(defaultDamage.Enabled);

                Assert.Equal(10L, defaultDamage.BeginAttack(10L));
                Assert.Equal(11L, defaultDamage.BeginAttack());

                var enabledDamage = new DamageComponent(enabled: true);
                Assert.True(enabledDamage.Enabled);
                Assert.Equal(1L, enabledDamage.CurrentHitId);

                var configuredDamage = new DamageComponent(
                        DamageEntry.Physical(25f),
                        enabled: true,
                        knockback: new Vector2(3f, 0f),
                        invulnerabilityDuration: 0.25f,
                        ignoreFaction: true
                );
                Assert.True(configuredDamage.Enabled);
                Assert.True(configuredDamage.IgnoreFaction);
                Assert.Equal(1L, configuredDamage.CurrentHitId);
                Assert.Single(configuredDamage.Entries);

                Assert.Throws<ArgumentOutOfRangeException>(() => defaultDamage.BeginAttack(0));
                Assert.Throws<ArgumentOutOfRangeException>(() => defaultDamage.BeginAttack(-5));
                Assert.Throws<ArgumentOutOfRangeException>(() => defaultDamage.StackMultiplicativeBonus(-0.1f));
                Assert.Throws<ArgumentOutOfRangeException>(() => new DamageComponent(DamageEntry.Physical(10f), invulnerabilityDuration: -0.1f));

                var defense = new DefenseComponent();
                Assert.Throws<ArgumentOutOfRangeException>(() => new DefenseComponent(defenseLevel: -1));
                Assert.Throws<ArgumentOutOfRangeException>(() => new DefenseComponent(physicalDefense: -1f));
                Assert.Throws<ArgumentOutOfRangeException>(() => new DefenseComponent(physicalResistance: -1f));
                Assert.Throws<ArgumentOutOfRangeException>(() => defense.SetDefense(DamageType.Physical, -1f));
                Assert.Throws<ArgumentOutOfRangeException>(() => defense.SetResistance(DamageType.Physical, -1f));
                Assert.Throws<ArgumentOutOfRangeException>(() => defense.StackMultiplicativeDamageTaken(-0.5f));

                Assert.Throws<ArgumentNullException>(() => DamageSystem.CalculateDamage(null!));
                Assert.Throws<ArgumentNullException>(() => DamageSystem.CalculateDamage(defaultDamage, defense, null!));
        }
}
