using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Combat;
using Effects.Buffs;
using Effects.Vfx;
using Entities;
using Entities.Status;
using Managers;
using UnityEngine;

namespace Codes.Command
{
    public sealed class CommandStrike : BaseNormalCode
    {
        private readonly int _id;
        private bool _delivered;
        private int _healthBonus;
        private CommandActionData Data => Caster.CommandData(_id);
        public CommandStrike(NormalCodeContext context, int id) : base(context)
        { _id = id; CodeName = CommandSkillCatalog.Find(id).name; }
        public override int AttackForm => DamageTag.Slash;
        protected override bool IsContact => true;
        protected override bool AppliesElementTo(Unit target) => true;
        public override void CastCode()
        {
            _delivered = false;
            _stackGranted = false;
            _healthBonus = _id == 30081 ? CommandTrait.PaySurtr(Caster) : 0;
            base.CastCode();
        }
        protected override int BaseDamage(Unit target) => Data.normalizeFlatToBaseStat ?
            StatDamage(0, BaseEnums.StatType.Attack, Data.ratio + Data.flat / Mathf.Max(1, Caster.Stats.LeveledBase(BaseEnums.StatType.Attack))) :
            StatDamage(Data.flat, _id == 30081 ? BaseEnums.StatType.Attack : BaseEnums.StatType.SpecialAttack, Data.ratio);
        protected override List<Unit> SelectTarget()
            => _id == 30005 ? GetAvailableEnemies() : base.SelectTarget();
        protected override List<int> GetDamageTags() => new() {
            _id == 30005 ? DamageTag.AllTarget : _id == 30004 ? DamageTag.MultiTarget : DamageTag.SingleTarget,
            DamageTag.NormalAttack, DamageTag.ContactAttack, DamageTag.Slash,
            _id == 30081 ? DamageTag.ContactAttack : DamageTag.SpecialDamage };
        protected override IEnumerator Deliver(Unit target)
        {
            if (_id == 30081)
            {
                var context = BuildContext(target);
                if (!IsCommanded && _healthBonus > 0)
                    context = new DamageContext(Caster, context.Damage + _healthBonus, CodeType,
                        context.DamageTags, context.IsCrit) { AppliesElement = context.AppliesElement };
                yield return NordFx.SurtrStrike(Caster, target, () => Hit(target, context));
            }
            else if (_id == 30003)
            {
                var context = BuildContext(target);
                yield return SabahFx.ShadowAmbush(Caster, target, () => Hit(target, context));
            }
            else
            {
                if (_delivered) yield break;
                _delivered = true;
                var targets = TargetUnits.Where(u => u != null && u.isActive).ToList();
                var contexts = targets.ToDictionary(u => u, BuildContext);
                yield return SabahFx.LightningSweep(Caster, targets, u => { if (contexts.TryGetValue(u, out var hit)) Hit(u, hit); });
            }
        }
        private bool _stackGranted;
        protected override void OnAttackResolved(Unit target, DamageContext context)
        {
            if (context.IsCancelled) return;
            if (target.isActive) target.GrantCombatElement(Data.element != BaseEnums.UnitElement.None ? Data.element : DirectAttack.InnateElement(Caster), Unit.CommonElementAuraDuration, Caster, hitScaling: EffectHitScaling.Proportional);
            var scheduler = GameManager.Instance?.ActionScheduler;
            if (_id == 30003 && Caster.UltimateResourceType == BaseEnums.UltimateResourceType.Stack && !IsCommanded && scheduler?.ExecutingUnit == Caster &&
                scheduler.ActingKind == ActionScheduler.ActionKind.Normal && !_stackGranted)
            { _stackGranted = true; Caster.AddUltimateResource(1); }
        }
    }

    public sealed class SurtrCommandUtility : BaseNormalCode
    {
        private readonly bool _heal;
        public SurtrCommandUtility(NormalCodeContext context, bool heal) : base(context)
        { _heal = heal; CodeName = CommandSkillCatalog.Find(heal ? 30083 : 30082).name; }
        protected override int BaseDamage(Unit target) => 0;
        public override bool HasValidTarget() => Caster != null && Caster.IsOnField;
        protected override IEnumerator SkillCoroutine()
        {
            bool ready = false;
            yield return WaitForCast(value => ready = value);
            if (!ready) { StopCode(); yield break; }
            var data = Caster.CommandData(_heal ? 30083 : 30082);
            if (_heal) Caster.Heal(Mathf.RoundToInt(Caster.HpMax * data.healRatio));
            else
            {
                var status = new UnitStatus(new StatusDefinition { Id = 108200, Key = "command.surtr.wall",
                    Name = CodeName, Description = data.description, Duration = data.duration,
                    Category = BaseEnums.StatusCategory.Positive, IsBeneficial = true }, Caster, Caster);
                status.AddEffect(new TargetPriorityModifierEffect(data.priority));
                status.AddEffect(new ReceivingDamageMultiplierEffect(1 - data.damageReduction));
                Caster.AddStatus(status);
            }
            NotifyActionResolved();
            StopCode();
        }
    }

    public sealed class CommandUltimate : BaseUltimateCode
    {
        private readonly bool _surtr;
        public CommandUltimate(UltimateCodeContext context, bool surtr) : base(context)
        { _surtr = surtr; CodeName = CommandSkillCatalog.Find(surtr ? 30081 : 30003, "Ultimate").name; }
        public override int AttackForm => DamageTag.Slash;
        protected override bool AppliesElement => !_surtr;
        protected override bool RequiresCompletionEvidence => true;
        protected override IEnumerator Perform()
        {
            int healthBonus = _surtr ? CommandTrait.PaySurtr(Caster) : 0;
            var tags = new List<int> { DamageTag.AllTarget, DamageTag.UltAttack, DamageTag.Slash,
                _surtr ? DamageTag.NonContactAttack : DamageTag.ContactAttack };
            if (!_surtr) tags.Add(DamageTag.SpecialDamage);
            var routing = PrepareTargets(AliveEnemies(), tags);
            yield return routing.ResolvePreAttack();
            if (!routing.CanContinue || !Targeting.Announce(Caster, routing.Targets)) yield break;
            var data = Caster.CommandUltimate;
            int raw = data.normalizeFlatToBaseStat ? StatDamage(0, BaseEnums.StatType.Attack,
                data.ratio + data.flat / Mathf.Max(1, Caster.Stats.LeveledBase(BaseEnums.StatType.Attack))) :
                StatDamage(data.flat, _surtr ? BaseEnums.StatType.Attack : BaseEnums.StatType.SpecialAttack, data.ratio);
            var contexts = new Dictionary<Unit, DamageContext>();
            if (_surtr)
            {
                var living = routing.Targets.Where(t => t != null && t.isActive).Distinct().ToList();
                for (int i = 0; i < living.Count; i++)
                {
                    Unit target = living[i];
                    var hit = BuildContext(raw, new List<int>(tags), target);
                    int share = CommandTrait.DamageShare(healthBonus, i, living.Count);
                    contexts[target] = new DamageContext(Caster, hit.Damage + share,
                        BaseEnums.CodeType.Ultimate, hit.DamageTags, hit.IsCrit);
                }
            }
            else
            {
                // 기존 아즈라엘처럼 한 번 굴린 치명 결과를 모든 대상이 공유한다.
                var shared = BuildContext(raw, new List<int>(tags));
                contexts = routing.Targets.ToDictionary(u => u, _ => new DamageContext(Caster, shared.Damage,
                    BaseEnums.CodeType.Ultimate, new List<int>(tags), shared.IsCrit) { AppliesElement = true });
            }
            void HitTarget(Unit target) {
                if (!DirectAttack.CasterCanContinue(Caster, true) || target == null || !target.isActive) return;
                target.TakeDamage(contexts[target]); MarkEffectApplied();
                if (!_surtr && target.isActive) target.GrantCombatElement(DirectAttack.InnateElement(Caster), source: Caster, hitScaling: EffectHitScaling.Proportional);
            }
            if (_surtr)
                yield return DirectAttack.HitEach("command.ultimate", Caster, routing.Targets, HitTarget,
                    stopOnControl: true, presentation: (targets, impact) => NordFx.SurtrUltimate(Caster, targets, false, impact));
            else yield return SabahFx.Azrael(Caster, routing.Targets, HitTarget);
        }
    }
}
