using System.Collections;
using BaseClasses;
using Codes.Base;
using Codes.Ultimate;
using Combat;
using Effects.Vfx;
using Entities;
using Managers;

namespace Codes.Normal
{
    /// <summary>독립 치명·부착을 갖는 연사. 지휘는 현재 강화 상태의 타격 수를 빌린다.</summary>
    public sealed class AmaterasuSunVolley : BaseNormalCode
    {
        public const int NormalHits = 3, EnhancedHits = 5;
        public const float ArrowRatio = .55f, EnhancedRatio = .70f;
        private bool Enhanced => Caster.HasStatusKey(AmaterasuDaybreak.BuffKey);
        public int PlannedHits => Enhanced ? EnhancedHits : NormalHits;
        public int LastHits { get; private set; }
        public override int AttackForm => DamageTag.Shot;
        protected override bool AppliesElementTo(Unit target) => true;
        public AmaterasuSunVolley(NormalCodeContext context) : base(context) => CodeName = "여명을 겨누는 화살";
        protected override int BaseDamage(Unit target)
            => StatDamage(0, BaseEnums.StatType.Attack, Enhanced ? EnhancedRatio : ArrowRatio);
        public override int EstimateCommandedDamage(Unit target) => base.EstimateCommandedDamage(target) * PlannedHits;

        protected override IEnumerator Deliver(Unit target)
        {
            int hits = PlannedHits;
            LastHits = 0;
            for (int i = 0; i < hits; i++)
            {
                if (!DirectAttack.CasterCanContinue(Caster, true) || CurrentCommand != null && !CurrentCommand.Active) yield break;
                Unit chosen = target;
                // 실제 일반행동의 남은 탄은 새 표적을 찾는다. 지휘 사격은 지정 대상에 고정한다.
                if (chosen == null || !chosen.isActive)
                {
                    if (IsCommanded) yield break;
                    chosen = SelectTarget().Find(unit => unit != null && unit.isActive);
                }
                if (chosen == null) yield break;
                // 첫 탄은 일반행동/지휘의 공통 준비에서 이미 개입·공지를 마쳤다.
                if (i > 0)
                {
                    var routing = AttackTargetRouter.Prepare(Caster, new[] { chosen }, CodeType, GetDamageTags(),
                        IsCommanded ? CodeName + "#command" : CodeName);
                    yield return routing.ResolvePreAttack();
                    if (!routing.CanContinue || routing.Targets.Count == 0 || !DirectAttack.CasterCanContinue(Caster, true)) yield break;
                    if (routing.Targets[0] != target && !Targeting.Announce(Caster, routing.Targets)) yield break;
                    chosen = routing.Targets[0];
                }
                target = chosen;
                DamageContext context = BuildContext(target);
                AudioManager.PlayAction(Caster, SfxActionSlot.Normal, SfxCuePhase.Projectile, CodeName);
                yield return DirectAttack.HitOne("amaterasu.normal", Caster, target, () =>
                {
                    Hit(target, context);
                    if (!context.IsCancelled && context.ResolvedDamage > 0) LastHits++;
                }, stopOnControl: true, presentation: impact => PurchasedProjectileFx.Fly(Caster, target, .12f, impact));
            }
        }

        protected override void OnAttackResolved(Unit target, DamageContext context)
        {
            if (!context.IsCancelled && context.ResolvedDamage > 0 && target.isActive)
                target.GrantCombatElement(BaseEnums.UnitElement.Pyro, source: Caster);
        }
    }
}
