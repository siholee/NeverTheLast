using System.Collections;
using BaseClasses;
using Codes.Base;
using Combat;
using Entities;

namespace Codes.Normal
{
    public sealed class MarieIceShot : NormalCode
    {
        public const float HealRatio = 2f;
        public MarieIceShot(NormalCodeContext context) : base(context)
        { CodeName = "돌아오는 온기"; CodeType = BaseEnums.CodeType.Normal; }
        public override bool HasValidTarget() => CombatTargets.AliveAlliesIncludingSelf(Caster).Count > 0;
        public override void CastCode()
        {
            if (!HasValidTarget()) return;
            Caster.isCasting = true;
            CurrSkillCoroutine = Caster.StartCoroutine(SkillCoroutine());
        }
        protected override IEnumerator SkillCoroutine()
        {
            var allies = CombatTargets.AliveAlliesIncludingSelf(Caster);
            allies.Sort((a, b) => ((float)a.HpCurr / a.HpMax).CompareTo((float)b.HpCurr / b.HpMax));
            Unit target = allies.Count > 0 ? allies[0] : null;
            if (target == null) { StopCode(); yield break; }
            Managers.AudioManager.PlayAction(Caster, Managers.SfxActionSlot.Normal, Managers.SfxCuePhase.Cast, CodeName);
            yield return Effects.Vfx.VfxComposer.PlaySingleTarget("marie.emergency", Caster, target, () =>
            {
                if (DirectAttack.CasterCanContinue(Caster, true) && target.isActive)
                    target.Heal(UnityEngine.Mathf.RoundToInt(Caster.StatValue(BaseEnums.StatType.Attack) * HealRatio), Caster);
            });
            if (DirectAttack.CasterCanContinue(Caster, true))
                Caster.Invoke(BaseEnums.UnitEventType.OnNormalActionResolved, new EventContext(Caster));
            StopCode();
        }
        public override void StopCode() { base.StopCode(); if (Caster != null) Caster.isCasting = false; }
    }
    public sealed class TsukuyomiMoonShot : BaseNormalCode
    {
        public override int AttackForm => DamageTag.Spell;
        public TsukuyomiMoonShot(NormalCodeContext context) : base(context) => CodeName = "말없는 저주";
        protected override int BaseDamage(Unit target) => StatDamage(0, BaseEnums.StatType.Attack, .70f);
        protected override IEnumerator Deliver(Unit target)
        {
            var context = BuildContext(target);
            yield return DirectAttack.HitOne("tsukuyomi.normal", Caster, target, () => Hit(target, context),
                presentation: impact => Effects.Vfx.VedicTrioFx.Single("tsukuyomi.normal", Caster, target, impact));
        }
        protected override void OnAttackResolved(Unit target, DamageContext context)
        { if (!context.IsCancelled) ActionDot.Apply(Caster, target, ActionDotKind.Curse); }
    }
}
