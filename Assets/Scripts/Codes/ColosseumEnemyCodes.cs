using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Combat;
using Effects.Buffs;
using Entities;
using Managers;
using UnityEngine;
using static BaseClasses.BaseEnums;

namespace Codes.Restored
{
    public static class ColosseumKit
    {
        public const string NetKey = "colosseum_net";
        public const string RallyKey = "colosseum_rally";
        public const string ResolveKey = "colosseum_resolve";

        public static Unit Pick(Unit caster, string mode)
        {
            var candidates = CombatTargets.AliveEnemies(caster);
            if (mode == "Hunt")
                return candidates.OrderBy(u => u.HpCurr / (float)Mathf.Max(1, u.HpMax)).FirstOrDefault();
            if (mode == "Net")
            {
                Unit netted = candidates.FirstOrDefault(u => u.GetAllStatuses().Any(s => s.Key == NetKey && s.Caster == caster));
                if (netted != null) return netted;
            }
            return CombatTargets.PickByPriority(candidates);
        }

        public static List<int> Tags(bool ultimate, bool sweep = false) => new()
        {
            sweep ? DamageTag.MultiTarget : DamageTag.SingleTarget,
            ultimate ? DamageTag.UltAttack : DamageTag.NormalAttack,
            DamageTag.ContactAttack, 50004,
        };

        public static void Net(Unit source, Unit target)
        {
            var status = BuffStatus.Create(74120, NetKey, "검투사의 그물", source, target,
                new StatModifierEffect(StatType.Speed, -.15f, true), duration: 2,
                category: StatusCategory.Negative, description: "속도 -15%. 대상 일반행동 2회. 정화 가능.");
            status.NormalActionDuration = true;
            target.AddStatus(status);
        }

        public static void Bleed(Unit source, Unit target)
        {
            var status = BuffStatus.Create(5917, ActionDot.Key(ActionDotKind.Bleed), "출혈", source, target,
                new ActionDotEffect(ActionDotKind.Bleed, .20f), duration: 2,
                stackPolicy: StatusStackPolicy.RefreshDuration, category: StatusCategory.Negative,
                description: "공격 행동 후 시전자 특공20% 출혈. 대상 일반행동 2회. 재부여 시 기간 갱신.");
            status.NormalActionDuration = true;
            target.AddStatus(status);
        }

        public static void Rally(Unit caster)
        {
            var status = BuffStatus.Create(74121, RallyKey, "월계관의 기세", caster, caster,
                new OutgoingDamageMultiplierEffect(1.15f), duration: 3, isBeneficial: true,
                description: "가하는 피해 +15%. 자신의 일반행동 3회. 강화 해제 가능.");
            status.NormalActionDuration = true;
            caster.AddStatus(status);
        }
    }

    /// <summary>정예 단독전의 일반공격. 연격은 한 행동으로 완료하며 각 타격에서 취소를 확인한다.</summary>
    public sealed class ColosseumNormal : BaseNormalCode
    {
        private readonly RestoredEnemyKitData _kit;
        private int _castVersion;
        public override int AttackForm => 50004;
        protected override bool IsContact => true;
        public ColosseumNormal(NormalCodeContext context) : base(context)
        { _kit = RestoredEnemyKit.Find(Caster) ?? new(); CodeName = _kit.normalName; }
        public override void CastCode() { _castVersion++; base.CastCode(); }
        public override void StopCode() { _castVersion++; base.StopCode(); }
        protected override int BaseDamage(Unit target) => StatDamage(0, StatType.Attack, _kit.normalRatio);
        protected override List<int> GetDamageTags() => ColosseumKit.Tags(false);
        protected override List<Unit> SelectTarget()
        {
            Unit target = ColosseumKit.Pick(Caster, _kit.normalMode == "Hunt" ? "Hunt" : "Single");
            return target != null ? new() { target } : new();
        }
        protected override IEnumerator SkillCoroutine()
        {
            int version = _castVersion;
            bool completed = true;
            yield return WaitForCast(ok => completed = ok);
            if (version != _castVersion) yield break;
            if (!completed) { StopCode(); yield break; }
            var routing = AttackTargetRouter.Prepare(Caster, SelectTarget(), CodeType, GetDamageTags(), CodeName);
            yield return routing.ResolvePreAttack();
            if (version != _castVersion) yield break;
            if (!routing.CanContinue || !Targeting.Announce(Caster, routing.Targets)) { StopCode(); yield break; }
            AudioManager.PlayAction(Caster, SfxActionSlot.Normal, SfxCuePhase.Cast, CodeName);
            Unit target = routing.Targets[0];
            IEnumerator Strikes()
            {
                int hits = _kit.normalMode == "Flurry" ? 2 : 1;
                for (int i = 0; i < hits; i++)
                {
                    if (version != _castVersion || !DirectAttack.CasterCanContinue(Caster, true) || !target.IsOnField) yield break;
                    var damage = BuildContext(target);
                    yield return DirectAttack.HitOne(RestoredEnemyKit.Fx(Caster), Caster, target,
                        () => { if (version == _castVersion) Hit(target, damage); }, true);
                }
            }
            yield return Effects.Vfx.CardMotion.ContactSequence(Caster, routing.Targets, Strikes());
            if (version != _castVersion) yield break;
            if (DirectAttack.CasterCanContinue(Caster, true)) NotifyActionResolved();
            StopCode();
        }
        protected override void OnAttackResolved(Unit target, DamageContext damage)
        {
            if (damage.ResolvedDamage > 0 && target.IsOnField && _kit.normalMode == "Net") ColosseumKit.Net(Caster, target);
        }
    }

    public sealed class ColosseumUltimate : BaseUltimateCode
    {
        private readonly RestoredEnemyKitData _kit;
        private int _castVersion;
        public override int AttackForm => 50004;
        protected override bool RequiresCompletionEvidence => true;
        public ColosseumUltimate(UltimateCodeContext context) : base(context)
        { _kit = RestoredEnemyKit.Find(Caster) ?? new(); CodeName = _kit.ultimateName; }
        public override void CastCode() { _castVersion++; base.CastCode(); }
        protected override void OnStoppedExternally() => _castVersion++;
        protected override IEnumerator Perform()
        {
            int version = _castVersion;
            var tags = ColosseumKit.Tags(true);
            var routing = PrepareTargets(new[] { ColosseumKit.Pick(Caster, _kit.ultimateMode) }, tags);
            yield return routing.ResolvePreAttack();
            if (version != _castVersion || !routing.CanContinue || !Targeting.Announce(Caster, routing.Targets)) yield break;
            Unit primary = routing.Targets[0];
            IEnumerator Strikes()
            {
                for (int i = 0; i < _kit.ultimateHits; i++)
                {
                    if (version != _castVersion || !DirectAttack.CasterCanContinue(Caster, true) || !primary.IsOnField) yield break;
                    yield return DirectAttack.HitOne(RestoredEnemyKit.Fx(Caster, true), Caster, primary,
                        () => { if (version == _castVersion) Strike(primary, tags, _kit.ultimateRatio / _kit.ultimateHits); }, true);
                }
                if (version != _castVersion || _kit.ultimateSplashRatio <= 0 || !DirectAttack.CasterCanContinue(Caster, true)) yield break;
                var waveTags = ColosseumKit.Tags(true, true);
                var wave = PrepareTargets(AliveEnemies().Where(u => u != primary).ToList(), waveTags);
                yield return wave.ResolvePreAttack();
                if (version != _castVersion || !wave.CanContinue || !Targeting.Announce(Caster, wave.Targets)) yield break;
                yield return DirectAttack.HitEach(RestoredEnemyKit.Fx(Caster, true), Caster, wave.Targets,
                    target => { if (version == _castVersion) Strike(target, waveTags, _kit.ultimateSplashRatio); }, stopOnControl: true);
            }
            yield return Effects.Vfx.CardMotion.ContactSequence(Caster, routing.Targets, Strikes(), area: _kit.ultimateSplashRatio > 0);
            if (version == _castVersion && _kit.passiveMode == "ArenaRally" && DirectAttack.CasterCanContinue(Caster, true))
            { ColosseumKit.Rally(Caster); MarkEffectApplied(); }
        }
        private void Strike(Unit target, List<int> tags, float ratio)
        {
            var damage = BuildContext(StatDamage(0, StatType.Attack, ratio), new(tags), target);
            damage.DefenseStatMultiplier = 1f - _kit.armorIgnore;
            target.TakeDamage(damage);
            MarkEffectApplied();
            AudioManager.PlayAction(Caster, SfxActionSlot.Ultimate, SfxCuePhase.Hit, CodeName);
            if (damage.ResolvedDamage > 0 && target.IsOnField && _kit.ultimateMode == "Bleed") ColosseumKit.Bleed(Caster, target);
        }
    }

    /// <summary>한 목숨의 후반 투지. 체력 회복·즉시 행동·추가 처치를 만들지 않는다.</summary>
    public sealed class ColosseumResolve : UniquePassiveCode
    {
        private bool _working;
        private Action<EventContext> _cleanup;
        public bool Triggered { get; private set; }
        public ColosseumResolve(PassiveCodeContext context) : base(context) { CodeName = "꺾이지 않는 투지"; }
        public override void CastCode()
        {
            if (_working || Caster == null || !Caster.IsOnField) return;
            _working = true;
            Triggered = false;
            Unit.AnyDamageDealt += Damaged;
            _cleanup = _ => StopCode();
            Caster.AddListener(UnitEventType.OnDeath, _cleanup);
            Caster.AddListener(UnitEventType.OnRoundEnd, _cleanup);
        }
        private void Damaged(DamageResolvedContext hit)
        {
            if (!_working || Triggered || hit.Target != Caster || !Caster.IsOnField || Caster.HpCurr * 2L > Caster.HpMax) return;
            Triggered = true;
            Caster.AddStatus(BuffStatus.Create(74122, ColosseumKit.ResolveKey, "꺾이지 않는 투지", Caster, Caster,
                new OutgoingDamageMultiplierEffect(1.15f), category: StatusCategory.Neutral,
                description: "가하는 피해 +15%. 이번 전투에 한 번 활성화. 해제 불가."));
        }
        public override void StopCode()
        {
            if (!_working) return;
            _working = false;
            Unit.AnyDamageDealt -= Damaged;
            if (Caster != null)
            {
                Caster.RemoveListener(UnitEventType.OnDeath, _cleanup);
                Caster.RemoveListener(UnitEventType.OnRoundEnd, _cleanup);
                Caster.RemoveStatusByKey(ColosseumKit.ResolveKey);
            }
        }
    }
}
