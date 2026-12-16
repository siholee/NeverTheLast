using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Combat;
using Effects.Base;
using Effects.Buffs;
using Entities;
using Managers;
using UnityEngine;

namespace Codes.Command
{
    public sealed class CommandPhase4Trait : UniquePassiveCode
    {
        private readonly CommandActionData _data;
        private readonly List<Unit> _holders = new();
        private bool _working, _refreshing;
        private string Key => "command.trait." + _data.code + "." + Caster.GetEntityId();
        internal bool Working => _working && Caster != null && Caster.isActive && Caster.IsOnField;
        public CommandPhase4Trait(PassiveCodeContext context, int id) : base(context)
        { _data = CommandSkillCatalog.Find(id, "Passive"); CodeName = _data.name; }
        public override void CastCode()
        {
            if (_working || Caster == null) return;
            _working = true;
            Unit.AnyAttributesUpdated += Changed;
            ActionScheduler.AnyActionStarted += Started;
            Caster.AddListener<EventContext>(BaseEnums.UnitEventType.OnDeath, Cleanup);
            Caster.AddListener<EventContext>(BaseEnums.UnitEventType.OnRoundEnd, Cleanup);
            RefreshAura();
        }
        private void Cleanup(EventContext _) => StopCode();
        private void Changed(Unit unit) { if (unit == Caster) RefreshAura(); }
        private void Started(Unit unit, ActionScheduler.ActionKind kind, string label) => RefreshAura();
        private void RefreshAura()
        {
            if (!_working || _refreshing) return;
            _refreshing = true;
            try
            {
                if (!Working)
                {
                    foreach (var holder in _holders) holder?.RemoveStatusByKey(Key);
                    _holders.Clear();
                    return;
                }
                foreach (var ally in CommandParts.Allies(Caster))
                {
                    if (ally.HasStatusKey(Key)) continue;
                    ally.AddStatus(BuffStatus.Create(_data.code, Key, CodeName, Caster, ally,
                        new AttackAura(this), isBeneficial: true));
                    _holders.Add(ally);
                }
                foreach (var ally in _holders.Where(u => u != null && u.isActive)) ally.RefreshAttributes();
            }
            finally { _refreshing = false; }
        }
        public override void StopCode()
        {
            if (!_working) return;
            _working = false;
            Unit.AnyAttributesUpdated -= Changed;
            ActionScheduler.AnyActionStarted -= Started;
            Caster?.RemoveListener<EventContext>(BaseEnums.UnitEventType.OnDeath, Cleanup);
            Caster?.RemoveListener<EventContext>(BaseEnums.UnitEventType.OnRoundEnd, Cleanup);
            foreach (var ally in _holders) ally?.RemoveStatusByKey(Key);
            _holders.Clear();
        }
        private sealed class AttackAura : BaseEffect
        {
            private readonly CommandPhase4Trait _trait;
            public AttackAura(CommandPhase4Trait trait) : base(0) => _trait = trait;
            public override bool IsBeneficial => true;
            public override float StatFlatModifier(Unit unit, BaseEnums.StatType stat)
            {
                if (!_trait.Working || unit != Target || !unit.IsOnField || stat != BaseEnums.StatType.Attack ||
                    _trait._data.code == 34168 && DirectAttack.InnateElement(unit) != BaseEnums.UnitElement.Electro) return 0;
                // 두 공격 오라가 서로를 재증폭하지 않는다. 이 오라군을 뺀 시전자의 현재 공격력을 따른다.
                return _trait.Caster.StatValueExcludingEffects(BaseEnums.StatType.Attack, e => e is AttackAura) * _trait._data.statBonus;
            }
        }
        public static float ElectroReactionMultiplier(Unit source, BaseEnums.UnitElement first, BaseEnums.UnitElement second)
        {
            if (source == null || first != BaseEnums.UnitElement.Electro && second != BaseEnums.UnitElement.Electro) return 1;
            if (GridManager.Instance == null) return 1;
            return 1 + GridManager.Instance.heroList.Concat(GridManager.Instance.enemyList).Concat(GridManager.Instance.summonList)
                .Where(u => u != null && u.isActive && u.IsOnField).SelectMany(u => u.ActivePassiveCodesResolved()).OfType<CommandPhase4Trait>()
                .Where(p => p.Working && p._data.code == 34168).Select(p => p._data.damageBonus).DefaultIfEmpty(0).Max();
        }
        internal CommandActionData CriticalData => _data;
        // 이전 하네스/호출자도 같은 공통 판정으로 들어간다.
        public static void ResolvePoisonCritical(Unit target, DamageContext context) => CommandDotCritical.Resolve(target, context);
    }
}
