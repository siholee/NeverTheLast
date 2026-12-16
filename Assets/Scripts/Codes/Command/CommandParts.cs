using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Combat;
using Effects.Base;
using Effects.Buffs;
using Effects.Vfx;
using Entities;
using Managers;
using UnityEngine;

namespace Codes.Command
{
    // 기존 피해/지원/상태 입구만 조합한다. 경감·치명·치유 공식을 소유하지 않는다.
    public static class CommandParts
    {
        public static List<Unit> Allies(Unit source) => GridManager.Instance == null ? new() :
            GridManager.Instance.heroList.Concat(GridManager.Instance.enemyList).Concat(GridManager.Instance.summonList)
                .Where(u => u != null && u.isActive && u.IsOnField && u.IsEnemy == source.IsEnemy).Distinct().ToList();
        public static void Buff(Unit source, Unit target, int id, string name, BaseEffect effect, int duration,
            bool negative = false, float chance = .75f)
        {
            if (target == null || !target.isActive) return;
            var status = BuffStatus.Create(id, "command.skill." + id, name, source, target, effect, duration,
                category: negative ? BaseEnums.StatusCategory.Negative : BaseEnums.StatusCategory.Positive,
                isBeneficial: !negative);
            if (negative)
            {
                if (!DamageMitigation.RollEffectHit(source, target, chance, EffectHitScaling.Proportional)) return;
                status.SkipEffectHitRoll = true; // 상태 저항은 AddStatus가 한 번 더 확인한다.
            }
            target.AddStatus(status);
        }
        public static void ApplyHostileParts(Unit source, Unit target, CommandActionData data)
        {
            if (target == null || !target.isActive) return;
            if (data.curse && DamageMitigation.RollEffectHit(source, target, data.hitChance, EffectHitScaling.Proportional))
                ActionDot.Apply(source, target, ActionDotKind.Curse, data.duration, inheritedHit: true);
            if (data.poison && DamageMitigation.RollEffectHit(source, target, data.hitChance, EffectHitScaling.Proportional))
                ActionDot.Apply(source, target, ActionDotKind.Poison, data.duration, inheritedHit: true);
            if (data.specialDefenseReduction > 0) Buff(source, target, data.code+300000, data.name,
                new StatModifierEffect(BaseEnums.StatType.SpecialDefense, -data.specialDefenseReduction, true), data.duration, true, data.hitChance);
            if (data.defenseReduction > 0) Buff(source, target, data.code+100000, data.name,
                new StatModifierEffect(BaseEnums.StatType.Defense, -data.defenseReduction, true), data.duration, true, data.hitChance);
            if (data.specialAttackReduction > 0) Buff(source, target, data.code+200000, data.name,
                new StatModifierEffect(BaseEnums.StatType.SpecialAttack, -data.specialAttackReduction, true), data.duration, true, data.hitChance);
            if (data.electroSourceVulnerability) Buff(source, target, data.code, data.name,
                new ConditionalReceivingDamageMultiplierEffect(ctx => ctx?.Attacker != null &&
                    DirectAttack.InnateElement(ctx.Attacker) == BaseEnums.UnitElement.Electro, 1+data.damageBonus),
                data.duration, true, data.hitChance);
            if (data.dispelEvasion && target.GetAllStatuses().Any(IsEvasionBuff))
            {
                var signal = DebuffSignal(source, target, data.code, data.name);
                if (DamageMitigation.RollEffectHit(source, target, data.hitChance, EffectHitScaling.Proportional) &&
                    !target.ResistsNegativeStatus(signal) && target.RemoveBeneficialStatuses(IsEvasionBuff) > 0)
                    target.NotifyDebuffApplied(source, signal);
            }
            if (data.outgoingReduction > 0) Buff(source, target, data.code, data.name,
                new OutgoingDamageMultiplierEffect(1-data.outgoingReduction), data.duration, true, data.hitChance);
            if (data.healingReduction > 0)
                Effects.Negative.HealingReductionStatus.Apply(target, source, data.duration, data.name,
                    data.healingReduction, EffectHitScaling.Proportional, data.hitChance);
            if (data.dispel && target.GetAllStatuses().Any(s => !s.IsBattleRule &&
                (s.IsBeneficial || s.Category == BaseEnums.StatusCategory.Positive)))
            {
                var signal = DebuffSignal(source, target, data.code, data.name);
                if (DamageMitigation.RollEffectHit(source, target, data.hitChance, EffectHitScaling.Proportional) &&
                    !target.ResistsNegativeStatus(signal) && target.RemoveAllBeneficialStatuses() > 0)
                    target.NotifyDebuffApplied(source, signal);
            }
        }
        public static bool IsEvasionBuff(Entities.Status.UnitStatus status) => !status.IsBattleRule &&
            (status.IsBeneficial || status.Category == BaseEnums.StatusCategory.Positive) &&
            status.Effects.Any(e => e.EffectObject.IsEvasionBuff);
        public static void GrantHitCountAttack(Unit source, CommandActionData data, int hits)
        {
            if (data.hitCountAttackBonus <= 0 || hits <= 0) return;
            float bonus = Mathf.Min(data.cap, hits * data.hitCountAttackBonus);
            foreach (var ally in Allies(source).Where(u => DirectAttack.InnateElement(u) == BaseEnums.UnitElement.Electro))
                Buff(source, ally, data.code, data.name, new StatModifierEffect(BaseEnums.StatType.Attack, bonus, true), data.duration);
        }
        public static Entities.Status.UnitStatus DebuffSignal(Unit source, Unit target, int id, string name)
            => new Entities.Status.UnitStatus(new Entities.Status.StatusDefinition { Id=id, Key="command.signal."+id,
                Name=name, Category=BaseEnums.StatusCategory.Negative }, source, target);
        public static int TargetDamage(Unit target, CommandActionData data, int baseDamage) =>
            Mathf.RoundToInt(DebuffDamage(target, data, baseDamage) * (target.HasDamageOverTimeStatus() ? 1+data.dotTargetBonus : 1));
        public static int DebuffDamage(Unit target, CommandActionData data, int baseDamage)
            => Mathf.RoundToInt(baseDamage * (1 + Mathf.Min(data.debuffDamageCap,
                target.GetAllStatuses().Count(s => s.CountsAsDebuff)) * data.debuffDamageBonus));
        public static void Attach(Unit source, Unit target, CommandActionData data)
        {
            if (data.elementChance > 0 && target != null && target.isActive)
                target.GrantCombatElement(data.element != BaseEnums.UnitElement.None ? data.element : DirectAttack.InnateElement(source), source: source,
                    baseChance: data.elementChance, hitScaling: EffectHitScaling.Proportional);
        }
        public static void Support(Unit source, IEnumerable<Unit> targets, CommandActionData data)
        {
            foreach (var target in targets.ToList())
            {
                if (!DirectAttack.CasterCanContinue(source, true) || target == null || !target.isActive) break;
                if (data.casterSpecialAttackBonus > 0)
                {
                    bool enhanced = DirectAttack.InnateElement(target) is BaseEnums.UnitElement.Hydro or BaseEnums.UnitElement.Electro;
                    // 재시전은 이전 자신의 실을 제외한 현재 특공을 스냅샷하여 자기 재증폭을 막는다.
                    float power = source.StatValueExcludingEffects(BaseEnums.StatType.SpecialAttack, e => e is WeaveSpecialAttack);
                    Buff(source, target, data.code, data.name, new WeaveSpecialAttack(power *
                        (data.casterSpecialAttackBonus + (enhanced ? data.waterElectroBonus : 0))), enhanced ? data.waterElectroDuration : data.duration);
                }
                if (data.kind == "Ultimate" && data.statBonus > 0)
                {
                    Buff(source, target, data.code, data.name, new StatModifierEffect(BaseEnums.StatType.Attack, data.statBonus, true), data.duration);
                    Buff(source, target, data.code+100000, data.name, new StatModifierEffect(BaseEnums.StatType.SpecialAttack, data.statBonus, true), data.duration);
                }
                if (data.manaRecovery > 0 && target != source && target.UltimateResourceType == BaseEnums.UltimateResourceType.Mana)
                    target.AddUltimateResource(Mathf.RoundToInt(target.ManaMax * data.manaRecovery));
                if (data.shieldRatio > 0) target.AddShield(Mathf.RoundToInt(source.StatValue(BaseEnums.StatType.Defense) * data.shieldRatio), source);
                if (data.healRatio > 0)
                {
                    if (data.regeneration) Buff(source, target, data.code, data.name, new Regeneration(data.healRatio), data.duration);
                    else target.Heal(Mathf.RoundToInt((data.casterHealth ? source.HpMax : target.HpMax) * data.healRatio), source);
                }
                if (data.advance > 0) GameManager.Instance?.ActionScheduler?.AdvanceAction(target, data.advance);
                if (data.damageBonus > 0) Buff(source, target, data.code, data.name, new OutgoingDamageMultiplierEffect(1 + data.damageBonus), data.duration);
                if (data.cleanse) target.RemoveAllNegativeStatuses(source);
                if (data.cleanseCount > 0) target.CleanseNegativeStatuses(data.cleanseCount, source);
                if (data.toughnessEfficiencyRatio > 0)
                {
                    float power = source.StatValue(BaseEnums.StatType.SpecialAttack);
                    float bonus = data.toughnessEfficiencyBase + data.toughnessEfficiencyRatio * power / (power + UnitStats.ArmorConstant(source.Level));
                    var status = BuffStatus.Create(data.code, "orpheus_lament", data.name, source, target,
                        new ToughnessEfficiencyEffect(bonus), data.duration, isBeneficial: true);
                    status.NormalActionDuration = true;
                    target.AddStatus(status);
                }
                if (data.dotBonus > 0) Buff(source, target, data.code+200000, data.name,
                    new ConditionalOutgoingDamageMultiplierEffect(ctx => ctx?.IsDamageOverTime == true, 1+data.dotBonus), data.duration);
                if (data.field) CommandPhase3Trait.SummonField(source, data);
                if (data.healRatio > 0)
                { if (source.ID == 82) NordFx.FreyaEmergency(target); else VfxComposer.PlayAffectedSlot("marie.emergency", 0, source, target); }
                else if (data.shieldRatio > 0) GeoFx.StoneShield(target, composedSkillKey: "sei.genesis");
            }
        }
        public static IEnumerator Attack(Unit source, CommandActionData data, BaseEnums.CodeType type,
            Func<Unit, List<int>, DamageContext> build)
        {
            int count = data.hits > 1 ? data.hits : 1;
            for (int i = 0; i < count; i++)
            {
                if (!DirectAttack.CasterCanContinue(source, true)) yield break;
                var pool = CombatTargets.AliveEnemies(source);
                if (pool.Count == 0) yield break;
                var targets = data.hits > 1 ? new List<Unit> { pool[CombatRandom.Range(0, pool.Count)] } : pool;
                var tags = new List<int> { data.hits > 1 ? DamageTag.MultiTarget : DamageTag.AllTarget,
                    type == BaseEnums.CodeType.Passive ? DamageTag.AdditionalAttack : DamageTag.UltAttack,
                    DamageTag.NonContactAttack, DamageTag.Spell };
                if (type == BaseEnums.CodeType.Passive) tags.Add(DamageTag.PassiveAttack);
                if (data.specialDamage) tags.Add(DamageTag.SpecialDamage);
                var routing = AttackTargetRouter.Prepare(source, targets, type, tags, data.name);
                yield return routing.ResolvePreAttack();
                if (!routing.CanContinue || !Targeting.Announce(source, routing.Targets)) yield break;
                foreach (var target in routing.Targets.ToList())
                {
                    var context = build(target, tags);
                    yield return LokapalaFx.Normal(source.ID == 4 ? "gaudi.normal" : source.ID == 1 ? "sei.bigbang" : "vayu.gust", source, target, () =>
                    {
                        if (!DirectAttack.CasterCanContinue(source, true) || target == null || !target.isActive) return;
                        target.TakeDamage(context);
                        CommandWeaveGardenTrait.Bloom(source, target, data, type, context);
                        Attach(source, target, data);
                        ApplyHostileParts(source, target, data);
                        if (data.damageBonus > 0 && !data.electroSourceVulnerability) Buff(source, target, data.code, data.name,
                            new ReceivingDamageMultiplierEffect(1 + data.damageBonus), data.duration, true, data.hitChance);
                    });
                }
            }
        }
        public static int UltimateRawDamage(Unit source, CommandActionData data) => Mathf.Max(0, Mathf.RoundToInt(data.flat +
            (data.allySpecialAttackSum ? Allies(source).Sum(u => u.StatValue(BaseEnums.StatType.SpecialAttack)) : source.StatValue(data.stat)) * data.ratio));
        private sealed class WeaveSpecialAttack : BaseEffect
        {
            private readonly float _amount;
            public WeaveSpecialAttack(float amount) : base(0) => _amount = amount;
            public override bool IsBeneficial => true;
            public override float StatFlatModifier(Unit unit, BaseEnums.StatType stat) => stat == BaseEnums.StatType.SpecialAttack ? _amount : 0;
        }
        private sealed class Regeneration : BaseEffect
        {
            private readonly float _ratio;
            public Regeneration(float ratio) : base(0) => _ratio = ratio;
            public override bool IsBeneficial => true;
            public override void OnOwnerTurn()
            { if (Caster != null && Target != null && Target.isActive) Target.Heal(Mathf.RoundToInt(Caster.HpMax * _ratio), Caster); }
        }
    }

    public sealed class CatalogNormal : BaseNormalCode
    {
        private readonly CommandActionData _data;
        public CatalogNormal(NormalCodeContext context, int id) : base(context)
        { _data = CommandSkillCatalog.Find(id); CodeName = _data.name; }
        private bool Attack => !_data.hostileUtility && (_data.target is CommandTarget.EnemyAll or CommandTarget.EnemySingle or CommandTarget.EnemyUpTo);
        public override int AttackForm => Attack ? (_data.code == 30160 || Caster.ID == 165 ? DamageTag.Shot : DamageTag.Spell) : 0;
        public override int BaseShieldAmount => Mathf.RoundToInt(Caster.DefCurr * _data.shieldRatio);
        protected override ProjectileStyle ProjectileFor(Unit target) => _data.element == BaseEnums.UnitElement.None ?
            base.ProjectileFor(target) : ProjectileFx.ElementStyle(_data.element);
        protected override bool AppliesElementTo(Unit target) => _data.elementChance > 0;
        protected override int BaseDamage(Unit target) => CommandParts.TargetDamage(target, _data, StatDamage(_data.flat, _data.stat, _data.ratio));
        public override bool HasValidTarget() => Caster.CommandCandidates(_data).Count > 0;
        protected override List<Unit> SelectTarget() => _data.shockedOnly || _data.attachedElectroOnly ? Caster.CommandCandidates(_data) : _data.target == CommandTarget.EnemyAll ? GetAvailableEnemies() : base.SelectTarget();
        protected override List<int> GetDamageTags()
        {
            var tags = base.GetDamageTags();
            if (_data.target == CommandTarget.EnemyAll) { tags.Remove(DamageTag.SingleTarget); tags.Add(DamageTag.AllTarget); }
            if (_data.specialDamage) tags.Add(DamageTag.SpecialDamage);
            return tags;
        }
        protected override IEnumerator Deliver(Unit target)
        {
            if (_data.toughnessReduction >= 0 || Caster.ID == 45)
            {
                var commandHit = BuildContext(target);
                commandHit.ToughnessReduction = _data.toughnessReduction;
                yield return DirectAttack.HitOne(Caster.ID == 25 ? "orpheus.melody" : "tsukuyomi.normal", Caster, target, () => Hit(target, commandHit));
                yield break;
            }
            if (_data.shockedOnly)
            {
                if (!target.HasStatusKey(ActionDot.Key(ActionDotKind.Shock))) yield break;
                var hit = BuildContext(target);
                CardMotion.Throw(Caster, target);
                AudioManager.PlayAction(Caster, SfxActionSlot.Normal, SfxCuePhase.Projectile, CodeName);
                yield return ProjectileFx.Fly(Caster, target, ProjectileFor(target), () =>
                {
                    if (target != null && target.HasStatusKey(ActionDot.Key(ActionDotKind.Shock))) Hit(target, hit);
                });
                yield break;
            }
            if (Caster.ID is not (1 or 4 or 64)) { yield return base.Deliver(target); yield break; }
            var context = BuildContext(target);
            if (Caster.ID == 1)
                yield return GeoFx.RadiantVolley(Caster, target, () => Hit(target, context));
            else if (Caster.ID is 4 or 64)
                yield return LokapalaFx.Normal(Caster.ID == 4 ? "gaudi.normal" : "vayu.gust", Caster, target, () => Hit(target, context));
        }
        private readonly HashSet<Unit> _hitTargets = new();
        protected override IEnumerator SkillCoroutine()
        {
            if (Attack)
            {
                _hitTargets.Clear();
                yield return base.SkillCoroutine();
                yield break;
            }
            bool ready = false; yield return WaitForCast(ok => ready = ok);
            if (!ready) { StopCode(); yield break; }
            AudioManager.PlayAction(Caster, SfxActionSlot.Normal, SfxCuePhase.Cast, CodeName);
            if (_data.hostileUtility)
            {
                foreach (var target in Caster.CurrentCommandTargets.ToList())
                {
                    if (!DirectAttack.CasterCanContinue(Caster, true)) { StopCode(); yield break; }
                    if (target == null || !target.isActive || target.IsUntargetable) continue;
                    yield return DirectAttack.HitOne(Caster.ID == 25 ? "orpheus.melody" : "tsukuyomi.normal", Caster, target, () =>
                    {
                        if (!DirectAttack.CasterCanContinue(Caster, true) || target == null || !target.isActive || target.IsUntargetable) return;
                        CommandParts.ApplyHostileParts(Caster, target, _data);
                        if (_data.toughnessReduction > 0) target.ReduceToughnessByCommand(Caster, _data.toughnessReduction);
                    });
                }
            }
            else CommandParts.Support(Caster, Caster.CurrentCommandTargets, _data);
            if (_data.hostileUtility && !DirectAttack.CasterCanContinue(Caster, true)) { StopCode(); yield break; }
            AudioManager.PlayAction(Caster, SfxActionSlot.Normal, SfxCuePhase.Resolve, CodeName);
            NotifyActionResolved(); StopCode();
        }
        protected override void OnBeforeActionResolved()
        {
            if (DirectAttack.CasterCanContinue(Caster, false)) CommandParts.GrantHitCountAttack(Caster, _data, _hitTargets.Count);
        }
        protected override void OnAttackResolved(Unit target, DamageContext context)
        {
            if (context.IsCancelled) return;
            if (context.ResolvedDamage > 0) _hitTargets.Add(target);
            CommandWeaveGardenTrait.Bloom(Caster, target, _data, BaseEnums.CodeType.Normal, context);
            CommandParts.Attach(Caster, target, _data);
            CommandParts.ApplyHostileParts(Caster, target, _data);
            if (_data.resourceGain > 0 && _data.resource == CommandTrait.Crystals && Caster.ActivePassiveCodesResolved().OfType<CommandTrait>().FirstOrDefault() is { } trait)
                trait.GainCrystals(_data.resourceGain);
        }
    }

    public sealed class CatalogUltimate : BaseUltimateCode
    {
        private readonly CommandActionData _data;
        public CatalogUltimate(UltimateCodeContext context, int id) : base(context)
        { _data = CommandSkillCatalog.Find(id, "Ultimate"); CodeName = _data.name; }
        public override int AttackForm => _data.target == CommandTarget.EnemyAll ? DamageTag.Spell : 0;
        public override bool IsAutoCast =>
            (string.IsNullOrEmpty(_data.resource) || Caster.GetCombatResource(_data.resource) >= _data.autoResourceAtLeast) &&
            CommandParts.Allies(Caster).Any(u => (float)u.HpCurr / u.HpMax < _data.autoAllyHpBelow);
        public override int BaseShieldAmount => Mathf.RoundToInt(Caster.DefCurr * _data.shieldRatio);
        protected override bool AppliesElement => _data.elementChance > 0;
        public override bool HasValidTarget() => _data.target == CommandTarget.AllyAll ? CommandParts.Allies(Caster).Count > 0 : base.HasValidTarget();
        protected override bool RequiresCompletionEvidence => _data.toughnessEfficiencyRatio > 0;
        protected override IEnumerator Perform()
        {
            if (_data.toughnessEfficiencyRatio > 0)
            {
                yield return DirectAttack.HitOne("orpheus.lament", Caster, Caster, () =>
                {
                    if (!DirectAttack.CasterCanContinue(Caster, true)) return;
                    CommandParts.Support(Caster, CommandParts.Allies(Caster), _data);
                    if (CommandParts.Allies(Caster).Any(u => u.HasStatusKey("orpheus_lament"))) MarkEffectApplied();
                    AudioManager.PlayAction(Caster, SfxActionSlot.Ultimate, SfxCuePhase.Hit, CodeName);
                });
                yield break;
            }
            if (_data.code == 31082)
            {
                int warmth = Caster.GetCombatResource(CommandTrait.Warmth);
                Caster.TryConsumeCombatResource(CommandTrait.Warmth, warmth);
                float fraction = warmth / (float)Mathf.Max(1, Caster.HpMax);
                foreach (var ally in CommandParts.Allies(Caster))
                {
                    CommandParts.Buff(Caster, ally, _data.code, CodeName,
                        new OutgoingDamageMultiplierEffect(1 + Mathf.Min(_data.cap, fraction * _data.damageBonus)), _data.duration);
                    CommandParts.Buff(Caster, ally, _data.code + 100000, CodeName,
                        new StatModifierEffect(BaseEnums.StatType.CritDamage, Mathf.Min(_data.cap, fraction * _data.critBonus)), _data.duration);
                }
                yield break;
            }
            if (_data.target == CommandTarget.AllyAll || _data.shieldRatio > 0)
                CommandParts.Support(Caster, CommandParts.Allies(Caster), _data);
            if (_data.target != CommandTarget.EnemyAll) yield break;
            int raw = CommandParts.UltimateRawDamage(Caster, _data); // 시전 시점 합을 모든 대상이 공유한다.
            yield return CommandParts.Attack(Caster, _data, BaseEnums.CodeType.Ultimate,
                (target, tags) => BuildContext(CommandParts.TargetDamage(target, _data,
                    _data.allySpecialAttackSum ? raw : StatDamage(_data.flat, _data.stat, _data.ratio)), tags, target));
        }
    }

    public sealed class VayuWandering : BaseSpecialCode
    {
        public override int OpenOrder => -100;
        public VayuWandering(SpecialCodeContext context) : base(context) => CodeName = CommandSkillCatalog.Find(33064, "Special").name;
        protected override IEnumerator Perform()
        {
            var data = CommandSkillCatalog.Find(33064, "Special");
            foreach (var target in Enemies())
                CommandParts.Buff(Caster, target, data.code, data.name,
                    new ConditionalReceivingDamageMultiplierEffect(ctx => ctx?.CodeType == BaseEnums.CodeType.Special, 1 + data.damageBonus),
                    data.duration, true, data.hitChance);
            AudioManager.PlayAction(Caster, SfxActionSlot.Special, SfxCuePhase.Resolve, CodeName);
            yield break;
        }
    }
}
