using System;
using System.Collections;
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
    public sealed class CommandTrait : UniquePassiveCode
    {
        public const string Crystals = "sei_genesis_crystal", Warmth = "freya_brisingamen";
        private readonly CommandActionData _data;
        private bool _working, _pending, _marieUsed;
        private int _generation, _lastStackAction = int.MinValue, _stackCount;
        private readonly List<Unit> _holders = new();
        private float _marieCrit;
        private bool _auraBusy, _releasing;
        private string Key => "command.trait." + _data.code + "." + Caster.GetEntityId();
        private bool Working => _working && Caster != null && Caster.isActive && Caster.IsOnField;
        public CommandTrait(PassiveCodeContext context, int id) : base(context)
        { _data = CommandSkillCatalog.Find(id, "Passive"); CodeName = _data.name; }
        public override int AttackForm => _data.code == 34001 ? DamageTag.Spell : 0;
        public override void CastCode()
        {
            if (_working || Caster == null) return;
            _working = true; _generation++; _pending = _marieUsed = false;
            _lastStackAction = int.MinValue; _stackCount = 0;
            if (_data.code == 34001)
            {
                CombatResourceLabels.Register(Crystals, "창세의 결정");
                Caster.SetCombatResourceMaximum(Crystals, Mathf.RoundToInt(_data.capacity), true);
            }
            if (_data.code == 34082)
            {
                CombatResourceLabels.Register(Warmth, "온기");
                Caster.SetCombatResourceMaximum(Warmth, Mathf.RoundToInt(Caster.HpMax * _data.capacity), true);
            }
            Unit.AnyNegativeStatusGranted += Negative;
            Unit.AnyDamageDealt += Damaged;
            Unit.AnyHealed += Healed;
            Unit.AnyAttributesUpdated += AttributesChanged;
            Unit.AnyElementalReactionResolved += Reacted;
            HealthCost.AnyPaid += HealthPaid;
            ActionScheduler.AnyActionStarted += Started;
            ActionScheduler.AnyActionFinished += Finished;
            Caster.AddListener<EventContext>(BaseEnums.UnitEventType.OnDeath, Cleanup);
            Caster.AddListener<EventContext>(BaseEnums.UnitEventType.OnRoundEnd, Cleanup);
            ApplyAuras(); RequestMarie();
        }
        private void Cleanup(EventContext _) => StopCode();
        public override void StopCode()
        {
            if (!_working) return;
            _working = false; _generation++; _pending = false;
            Unit.AnyNegativeStatusGranted -= Negative; Unit.AnyDamageDealt -= Damaged;
            Unit.AnyHealed -= Healed; Unit.AnyElementalReactionResolved -= Reacted;
            Unit.AnyAttributesUpdated -= AttributesChanged;
            HealthCost.AnyPaid -= HealthPaid;
            ActionScheduler.AnyActionStarted -= Started; ActionScheduler.AnyActionFinished -= Finished;
            Caster?.RemoveListener<EventContext>(BaseEnums.UnitEventType.OnDeath, Cleanup);
            Caster?.RemoveListener<EventContext>(BaseEnums.UnitEventType.OnRoundEnd, Cleanup);
            foreach (var holder in _holders) holder?.RemoveStatusByKey(Key);
            _holders.Clear();
            if (_releasing && Caster != null)
            { if (CurrSkillCoroutine != null) Caster.StopCoroutine(CurrSkillCoroutine); Caster.isCasting = false; _releasing = false; }
            if (Caster != null && _data.code == 34082) Caster.AddCombatResource(Warmth, -Caster.GetCombatResource(Warmth));
            if (Caster != null && _data.code == 34001) Caster.AddCombatResource(Crystals, -Caster.GetCombatResource(Crystals));
        }
        internal void StartNaturalTurn()
        {
            if (Working && _data.code == 34160) _marieUsed = false;
        }

        private void Started(Unit actor, ActionScheduler.ActionKind kind, string label)
        {
            if (!Working) return;
            ApplyAuras(); RequestMarie();
        }
        private void Finished(Unit actor, ActionScheduler.ActionKind kind) { if (Working) RequestMarie(); }
        private void Negative(Unit source, Unit target, Entities.Status.UnitStatus status)
        {
            if (!Working || _data.code != 34003 || source == null || target == null ||
                source.IsEnemy != Caster.IsEnemy || target.IsEnemy == Caster.IsEnemy) return;
            var scheduler = GameManager.Instance?.ActionScheduler;
            if (scheduler?.ExecutingUnit == null) return; // 행동 밖 부여는 행동당 상한을 우회하지 않는다.
            int id = scheduler.CurrentActionId;
            if (id != _lastStackAction) { _lastStackAction = id; _stackCount = 0; }
            if (_stackCount >= _data.limit) return;
            _stackCount++; Caster.AddUltimateResource(1);
        }
        private void Damaged(DamageResolvedContext hit)
        {
            if (!Working || hit?.DamageContext == null) return;
            RequestMarie();
        }
        // 자해는 피해 이벤트를 열지 않는다. 프레이아의 최대 체력 증가가 일어나기 전의 실제 지불량을 고정한다.
        public static int PaySurtr(Unit caster)
        {
            if (caster == null || caster.ID != 81 || !caster.isActive || caster.HpCurr <= 1) return 0;
            var data = CommandSkillCatalog.Find(34081, "Passive");
            int paid = HealthCost.Pay(caster, Mathf.Max(1, (int)(caster.HpMax * (decimal)data.healthCost)));
            return Mathf.RoundToInt(paid * data.attackPerHealth);
        }
        internal static int DamageShare(int total, int index, int count)
            => count <= 0 ? 0 : total / count + (index < total % count ? 1 : 0);
        private void Healed(Unit target, Unit source, int actual, int overflow)
        {
            if (!Working || _data.code != 34082 || source != Caster || actual <= 0 || target == null || target.IsEnemy != Caster.IsEnemy) return;
            Caster.SetCombatResourceMaximum(Warmth, Mathf.RoundToInt(Caster.HpMax * _data.capacity));
            Caster.AddCombatResource(Warmth, actual);
        }
        private void HealthPaid(Unit target, int amount)
        {
            if (!Working || _data.code != 34082 || target == null || !target.isActive || !target.IsOnField || target.IsEnemy != Caster.IsEnemy || amount <= 0) return;
            CommandParts.Buff(Caster, target, 134082, "봄의 온기", new StatModifierEffect(BaseEnums.StatType.MaxHp, _data.statBonus, true), _data.duration);
        }
        private void Reacted(ElementalReactionContext reaction)
        {
            if (!Working || _data.code != 34064 || reaction == null || !reaction.Contains(BaseEnums.UnitElement.Anemo) ||
                reaction.Source == null || reaction.Source.IsEnemy != Caster.IsEnemy || reaction.Target == null || reaction.Target.IsEnemy == Caster.IsEnemy) return;
            CommandParts.Buff(Caster, reaction.Target, 134064, "바람의 침식",
                new Codes.Passive.VayuErosion.DefenseOnlyShredEffect(_data.statBonus), _data.duration, true, _data.hitChance);
        }
        private void ApplyAuras()
        {
            if (!Working || _auraBusy || _data.code is not (34003 or 34004 or 34160)) return;
            _auraBusy = true;
            try
            {
            if (_data.code == 34160)
                _marieCrit = Mathf.Max(0, Caster.StatValue(BaseEnums.StatType.CritDamage) - (Caster.HasStatusKey(Key) ? _marieCrit : 0)) * _data.critBonus;
            foreach (var ally in _data.code == 34003 ? new List<Unit> { Caster } : CommandParts.Allies(Caster))
            {
                if (ally.HasStatusKey(Key)) continue;
                var status = BuffStatus.Create(_data.code, Key, CodeName, Caster, ally, new TraitAura(this), isBeneficial: true);
                ally.AddStatus(status); _holders.Add(ally);
            }
            foreach (var holder in _holders.Where(u => u != null && u.isActive)) holder.RefreshAttributes();
            }
            finally { _auraBusy = false; }
        }
        private void AttributesChanged(Unit unit)
        {
            if (unit != Caster || !Working) return;
            if (_data.code == 34082) Caster.SetCombatResourceMaximum(Warmth, Mathf.RoundToInt(Caster.HpMax * _data.capacity));
            ApplyAuras();
        }
        public void GainCrystals(int amount)
        {
            if (!Working || _data.code != 34001 || _pending) return;
            int maximum = Mathf.RoundToInt(_data.capacity);
            if (Caster.AddCombatResource(Crystals, amount) < maximum) return;
            var scheduler = GameManager.Instance?.ActionScheduler;
            if (scheduler == null) return;
            _pending = true; int generation = _generation;
            bool CanRun() => generation == _generation && Working && !Caster.isControlled && Caster.GetCombatResource(Crystals) >= maximum;
            if (!scheduler.EnqueuePriorityAdditional(Caster, "command.genesis", "창세의 결정 파쇄", () =>
            {
                if (!CanRun()) { _pending = false; return; }
                Caster.TryConsumeCombatResource(Crystals, maximum); Caster.isCasting = true; _releasing = true;
                CurrSkillCoroutine = Caster.StartCoroutine(ReleaseCrystals(generation));
            }, CanRun, () => { if (generation == _generation) _pending = false; })) _pending = false;
        }
        private IEnumerator ReleaseCrystals(int generation)
        {
            var data = CommandSkillCatalog.Find(32001, "Additional");
            yield return CommandParts.Attack(Caster, data, BaseEnums.CodeType.Passive, (target, tags) =>
            {
                bool crit = RollCritical(target, tags, out float multiplier);
                return new DamageContext(Caster, Mathf.RoundToInt(StatDamage(data.flat, data.stat, data.ratio) * multiplier),
                    BaseEnums.CodeType.Passive, tags, crit) { AppliesElement = true };
            });
            if (generation == _generation) _pending = false;
            Caster.isCasting = false;
            _releasing = false;
        }
        #if UNITY_EDITOR || DEVELOPMENT_BUILD
        public bool DebugMariePending => _data.code == 34160 && _pending;
        public bool DebugMarieUsed => _data.code == 34160 && _marieUsed;
        #endif
        private Unit MarieTarget() => CommandParts.Allies(Caster).Where(u => u.HpCurr <= u.HpMax * (decimal)_data.threshold)
            .OrderBy(u => (float)u.HpCurr / u.HpMax).ThenBy(u => u.GetEntityId()).FirstOrDefault();
        private void RequestMarie()
        {
            if (!Working || _data.code != 34160 || _pending || _marieUsed || MarieTarget() == null) return;
            var scheduler = GameManager.Instance?.ActionScheduler;
            if (scheduler == null) return;
            _pending = true; int generation = _generation;
            bool CanRun() => generation == _generation && Working && !Caster.isControlled && MarieTarget() != null;
            if (!scheduler.EnqueuePriorityAdditional(Caster, "command.marie", "긴급 치유", () =>
            {
                if (!CanRun()) { _pending = false; return; }
                _pending = false; _marieUsed = true;
                var target = MarieTarget(); target.Heal(Mathf.RoundToInt(target.HpMax * _data.healRatio), Caster);
                Effects.Vfx.VfxComposer.PlayAffectedSlot("marie.emergency", 0, Caster, target);
            }, CanRun, () => { if (generation == _generation) _pending = false; })) _pending = false;
        }
        public static float GrassReactionMultiplier(Unit source, BaseEnums.UnitElement first, BaseEnums.UnitElement second)
        {
            if (source == null || first != BaseEnums.UnitElement.Dendro && second != BaseEnums.UnitElement.Dendro) return 1;
            return 1 + CommandParts.Allies(source).SelectMany(u => u.ActivePassiveCodesResolved()).OfType<CommandTrait>()
                .Where(t => t.Working && t._data.code == 34004).Select(t => t._data.damageBonus).DefaultIfEmpty(0).Max();
        }
        private sealed class TraitAura : BaseEffect
        {
            private readonly CommandTrait _trait;
            public TraitAura(CommandTrait trait) : base(0) => _trait = trait;
            private bool Active => _trait.Working && Target != null && Target.IsOnField;
            public override float OutgoingDamageModifier(Unit attacker, Unit target, DamageContext context) =>
                Active && _trait._data.code == 34003 && attacker == Target && DirectAttack.IsDirect(context) && target != null ?
                    1 + Mathf.Min(_trait._data.cap, target.GetAllStatuses().Count(s => s.CountsAsDebuff)) * _trait._data.damageBonus : 1;
            public override float StatFlatModifier(Unit unit, BaseEnums.StatType stat)
            {
                if (!Active || unit != Target) return 0;
                if (_trait._data.code == 34160 && stat == BaseEnums.StatType.CritDamage)
                    return _trait._marieCrit;
                if (_trait._data.code == 34004 && stat is BaseEnums.StatType.SpecialAttack or BaseEnums.StatType.SpecialDefense &&
                    DirectAttack.InnateElement(unit) is BaseEnums.UnitElement.Dendro or BaseEnums.UnitElement.Geo)
                    return _trait.Caster.DefCurr * _trait._data.statBonus;
                return 0;
            }
        }
    }
}
