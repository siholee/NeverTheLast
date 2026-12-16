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
    public sealed class CommandPhase3Trait : UniquePassiveCode
    {
        public const string BlazeKey = "command.himiko.blaze", FieldKey = "command.himiko.field";
        public const int BurstId = 134044;
        private readonly CommandActionData _data = CommandSkillCatalog.Find(34044, "Passive");
        private readonly HashSet<Unit> _marked = new();
        private bool _working, _bursting;
        private bool Working => _working && Caster != null && Caster.isActive && Caster.IsOnField;
        private string MarkKey => BlazeKey + "." + Caster.GetEntityId();
        public CommandPhase3Trait(PassiveCodeContext context) : base(context) => CodeName = _data.name;
        public override void CastCode()
        {
            if (_working) return;
            _working = true;
            Unit.AnyNegativeStatusGranted += Negative;
            ActionScheduler.AnyActionStarted += Started;
            Caster.AddListener<EventContext>(BaseEnums.UnitEventType.OnDeath, Cleanup);
            Caster.AddListener<EventContext>(BaseEnums.UnitEventType.OnRoundEnd, Cleanup);
        }
        private void Cleanup(EventContext _) => StopCode();
        public override void StopCode()
        {
            if (!_working) return;
            _working = false;
            Unit.AnyNegativeStatusGranted -= Negative;
            ActionScheduler.AnyActionStarted -= Started;
            Caster?.RemoveListener<EventContext>(BaseEnums.UnitEventType.OnDeath, Cleanup);
            Caster?.RemoveListener<EventContext>(BaseEnums.UnitEventType.OnRoundEnd, Cleanup);
            Caster?.RemoveStatusByKey(FieldKey);
            foreach (var target in _marked) target?.RemoveStatusByKey(MarkKey);
            _marked.Clear();
        }
        private void Negative(Unit source, Unit target, UnitStatus status)
        {
            if (!Working || _bursting || status?.Key == "command.signal." + BurstId || source == null ||
                target == null || !target.isActive || source.IsEnemy != Caster.IsEnemy || target.IsEnemy == Caster.IsEnemy) return;
            var mark = BuffStatus.Create(34044, MarkKey, "맹화", Caster, target, new MarkerBuffEffect(), 0,
                stackPolicy: BaseEnums.StatusStackPolicy.Stack, category: BaseEnums.StatusCategory.Neutral);
            // 성공한 디버프의 파생 중립 표식. 재판정하지 않으며 디버프 정화 대상도 아니다.
            mark.SkipEffectHitRoll = mark.SkipStatusResistanceRoll = true;
            mark.AffectedVfxPartId = StatusAffectedVfx.SuppressPartId;
            if (!target.TryAddStatus(mark)) return;
            _marked.Add(target);
            if (target.GetAllStatuses().Count(s => s.Key == MarkKey) < _data.capacity) return;
            _bursting = true;
            try
            {
                target.RemoveStatusByKey(MarkKey);
                // 상태를 만들지 않는 순간 디버프 1회. 다른 반응은 수신하지만 맹화는 재진입하지 않는다.
                target.NotifyDebuffApplied(Caster, CommandParts.DebuffSignal(Caster, target, BurstId, "맹화 폭발"));
                EmberFx.Blaze(target, detonate: true);
                target.TakeDamage(new DamageContext(Caster, Mathf.RoundToInt(Caster.SpAtkCurr * _data.ratio),
                    BaseEnums.CodeType.Passive, new List<int> { DamageTag.SingleTarget, DamageTag.PassiveAttack,
                        DamageTag.NonContactAttack, DamageTag.TrueDamage }));
            }
            finally { _bursting = false; }
        }
        public static void SummonField(Unit source, CommandActionData data)
        {
            var status = BuffStatus.Create(data.code, FieldKey, data.name, source, source, new MarkerBuffEffect(),
                data.duration, isBeneficial: true, description: "적 행동마다 방어력 감소 판정. 히미코 자신의 턴에 수명 감소.");
            source.AddStatus(status);
        }
        private void Started(Unit actor, ActionScheduler.ActionKind kind, string label)
        {
            if (!Working || actor == null || !actor.isActive || !actor.IsOnField || actor.IsEnemy == Caster.IsEnemy ||
                !Caster.HasStatusKey(FieldKey)) return;
            var field = CommandSkillCatalog.Find(30442);
            CommandParts.Buff(Caster, actor, field.code + 100000, "불타는 대지 · 침식",
                new StatModifierEffect(BaseEnums.StatType.Defense, -field.statBonus, true),
                field.attackDuration, true, field.hitChance);
        }
    }
}
