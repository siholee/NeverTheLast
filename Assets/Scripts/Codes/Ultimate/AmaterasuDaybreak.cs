using System.Collections;
using BaseClasses;
using Codes.Base;
using Effects.Buffs;
using Effects.Vfx;
using Entities.Status;

namespace Codes.Ultimate
{
    /// <summary>다음 실제 일반행동 3회를 5연사로 강화한다.</summary>
    public sealed class AmaterasuDaybreak : BaseUltimateCode
    {
        public const string BuffKey = "amaterasu_daybreak";
        public const int DurationNormals = 3;
        protected override bool RequiresCompletionEvidence => true;
        public AmaterasuDaybreak(UltimateCodeContext context) : base(context) => CodeName = "천조 · 일륜 개방";
        public override bool HasValidTarget() => AliveEnemies().Count > 0 && !Caster.HasStatusKey(BuffKey);
        protected override IEnumerator Perform()
        {
            yield return Combat.DirectAttack.HitOne("amaterasu.ultimate", Caster, Caster, () =>
            {
                if (!Combat.DirectAttack.CasterCanContinue(Caster, true)) return;
                var status = BuffStatus.Create(70241, BuffKey, CodeName, Caster, Caster,
                    new MarkerBuffEffect(), DurationNormals, isBeneficial: true,
                    description: "실제 일반행동 3회 동안 일반공격을 공격력70% 5연사로 변경. 지휘 사격은 기간을 소모하지 않습니다.");
                status.NormalActionDuration = true;
                status.AffectedVfxPartId = StatusAffectedVfx.SuppressPartId;
                Caster.AddStatus(status);
                MarkEffectApplied();
                Managers.AudioManager.PlayAction(Caster, Managers.SfxActionSlot.Ultimate, Managers.SfxCuePhase.Resolve, CodeName);
            });
        }
    }
}