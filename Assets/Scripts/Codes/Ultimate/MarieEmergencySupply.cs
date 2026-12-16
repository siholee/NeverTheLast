using System.Collections;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Codes.Passive;
using Effects.Buffs;
using Entities.Status;

namespace Codes.Ultimate
{
    /// <summary>상대의 공격을 약화하고 긴급지원 중첩을 보충한다.</summary>
    public sealed class MarieEmergencySupply : BaseUltimateCode
    {
        public const string Resource = MarieSupply.Resource;
        public const string DebuffKey = "marie_ceasefire";
        public const float CryoChance = .20f;
        public MarieEmergencySupply(UltimateCodeContext context) : base(context) => CodeName = "전장을 잠재우는 서약";
        protected override bool RequiresCompletionEvidence => true;
        protected override IEnumerator Perform()
        {
            var targets = AliveEnemies();
            if (targets.Count == 0) yield break;
            yield return Effects.Vfx.VfxComposer.PlayMultiTargetHits("marie.normal", Caster, targets, target =>
            {
                if (!Combat.DirectAttack.CasterCanContinue(Caster, true) || target == null || !target.isActive) return;
                var status = BuffStatus.Create(71601, DebuffKey, "휴전의 서약", Caster, target,
                    new OutgoingDamageMultiplierEffect(.80f), 2, category: BaseEnums.StatusCategory.Negative,
                    description: "일반행동 2회 동안 가하는 피해 −20%.");
                status.NormalActionDuration = true;
                target.TryAddStatus(status);
                target.GrantCombatElement(BaseEnums.UnitElement.Cryo, source: Caster,
                    baseChance: CryoChance, hitScaling: Combat.EffectHitScaling.Proportional);
                MarkEffectApplied();
            }, .05f);
            if (!Combat.DirectAttack.CasterCanContinue(Caster, true)) yield break;
            Caster.ActivePassiveCodes.OfType<MarieSupply>().FirstOrDefault()?.GainStacks(2);
            MarkEffectApplied();
            Managers.AudioManager.PlayAction(Caster, Managers.SfxActionSlot.Ultimate, Managers.SfxCuePhase.Resolve, CodeName);
        }
    }
}