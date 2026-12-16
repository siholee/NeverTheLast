using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Effects.Base;
using Effects.Buffs;
using Entities;
using Managers;
using UnityEngine;

namespace Codes.Command
{
    public sealed class CommandFleetTrait : UniquePassiveCode
    {
        private readonly CommandActionData _data;
        private readonly HashSet<Unit> _holders = new();
        private readonly HashSet<Unit> _hitTargets = new();
        private int _hitAction = -1;
        private bool _working;
        private bool Working => _working && Caster != null && Caster.isActive && Caster.IsOnField;
        private string Key => "command.fleet." + _data.code + "." + Caster.GetEntityId();
        public CommandFleetTrait(PassiveCodeContext context, int id) : base(context)
        { _data = CommandSkillCatalog.Find(id, "Passive"); CodeName = _data.name; }
        public override void CastCode()
        {
            if (_working || Caster == null) return;
            _working = true;
            Unit.AnyDamageDealt += Damaged;
            Unit.AnyUltimateCast += Ultimate;
            ActionScheduler.AnyActionStarted += Started;
            Caster.AddListener<EventContext>(BaseEnums.UnitEventType.OnDeath, Cleanup);
            Caster.AddListener<EventContext>(BaseEnums.UnitEventType.OnRoundEnd, Cleanup);
            RefreshAura();
        }
        private void Cleanup(EventContext _) => StopCode();
        private void Started(Unit unit, ActionScheduler.ActionKind kind, string label)
        {
            if (unit == Caster) { _hitTargets.Clear(); _hitAction = GameManager.Instance.ActionScheduler.CurrentActionId; }
            RefreshAura();
        }
        private void RefreshAura()
        {
            if (!Working) return;
            foreach (var ally in (_data.code == 34101 ? new List<Unit> { Caster } : CommandParts.Allies(Caster)))
            {
                if (ally.HasStatusKey(Key)) continue;
                ally.AddStatus(BuffStatus.Create(_data.code, Key, CodeName, Caster, ally, new FleetAura(this), isBeneficial: true));
                _holders.Add(ally);
            }
        }
        private void Ultimate(Unit unit)
        {
            if (Working && _data.code == 34100 && unit != Caster && unit != null && unit.isActive && unit.IsOnField && unit.IsEnemy == Caster.IsEnemy)
                Caster.RecoverEffectMana(_data.resourceGain);
        }
        private void Damaged(DamageResolvedContext hit)
        {
            var ctx = hit?.DamageContext;
            var scheduler = GameManager.Instance?.ActionScheduler;
            if (!Working || _data.code != 34101 || ctx == null || hit.Attacker != Caster || hit.Target == null ||
                hit.Target.IsEnemy == Caster.IsEnemy || ctx == null || ctx.IsCancelled || ctx.IsDamageOverTime || ctx.IsSharedDamage ||
                ctx.HasTag(DamageTag.BonusDamage) || ctx.HasTag(DamageTag.ElementalReaction) || hit.DamageDealt <= 0 ||
                ctx.CodeType != BaseEnums.CodeType.Normal || scheduler?.ExecutingUnit != Caster ||
                scheduler.ActingKind != ActionScheduler.ActionKind.Normal) return;
            if (_hitAction != scheduler.CurrentActionId) { _hitAction = scheduler.CurrentActionId; _hitTargets.Clear(); }
            _hitTargets.Add(hit.Target);
        }
        public static float AttackManaMultiplier(Unit unit)
        {
            var scheduler = GameManager.Instance?.ActionScheduler;
            var trait = unit.ActivePassiveCodesResolved().OfType<CommandFleetTrait>().FirstOrDefault(t => t.Working && t._data.code == 34101);
            return trait == null || trait._hitAction != scheduler?.CurrentActionId ? 1 :
                1 + Mathf.Min(trait._data.manaTargetCap, Mathf.Max(0, trait._hitTargets.Count - 1) * trait._data.manaTargetBonus);
        }
        public override void StopCode()
        {
            _working = false;
            Unit.AnyDamageDealt -= Damaged; Unit.AnyUltimateCast -= Ultimate;
            ActionScheduler.AnyActionStarted -= Started;
            Caster?.RemoveListener<EventContext>(BaseEnums.UnitEventType.OnDeath, Cleanup);
            Caster?.RemoveListener<EventContext>(BaseEnums.UnitEventType.OnRoundEnd, Cleanup);
            foreach (var ally in _holders) ally?.RemoveStatusByKey(Key);
            _holders.Clear(); _hitTargets.Clear(); _hitAction = -1;
        }
        private sealed class FleetAura : BaseEffect
        {
            private readonly CommandFleetTrait _trait;
            public FleetAura(CommandFleetTrait trait) : base(0) => _trait = trait;
            public override bool IsBeneficial => true;
            public override float UltimateDamageBonus(Unit actor) => _trait.Working && actor == Target && actor.IsOnField && _trait._data.code == 34101 ?
                Mathf.Min(_trait._data.cap, _trait.Caster.StatValue(BaseEnums.StatType.SpecialAttack) * _trait._data.damageBonus) : 0;
            public override float CritDamageBonusAgainst(Unit attacker, Unit target, BaseEnums.CodeType type) =>
                _trait.Working && attacker == Target && attacker.IsOnField && _trait._data.code == 34100 && type == BaseEnums.CodeType.Ultimate ?
                    _trait.Caster.StatValue(BaseEnums.StatType.CritDamage) * _trait._data.critBonus : 0;
        }
    }
}
