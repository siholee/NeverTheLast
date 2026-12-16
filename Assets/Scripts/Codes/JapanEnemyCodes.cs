using System;
using System.Collections.Generic;
using BaseClasses;
using Codes.Base;
using Combat;
using Effects.Base;
using Effects.Buffs;
using Entities;
using Managers;
using UnityEngine;

namespace Codes.Restored
{
    /// <summary>창공의 타격 방어층과 지상의 지속피해 침식을 관리한다.</summary>
    public sealed class JapanEnemyTrait : UniquePassiveCode
    {
        public const string StateKey = "japan_front";
        private readonly RestoredEnemyKitData _kit;
        private readonly HashSet<long> _dotRoots = new();
        private readonly Dictionary<(int action, ulong actor), int> _comboHits = new();
        private bool _working, _eroded;
        private int _ultimatePressure;
        private Action<EventContext> _cleanup;
        public int Layers { get; private set; }
        public int Pressure { get; private set; }
        public bool IsSky => _kit.passiveMode == "JapanSky";
        private bool IsBoss => Caster.UnitTier == "boss";
        private int LayerCap => Mathf.Max(1, _kit.wardHits);
        public JapanEnemyTrait(PassiveCodeContext context) : base(context)
        {
            _kit = RestoredEnemyKit.Find(Caster) ?? new RestoredEnemyKitData();
            CodeName = _kit.passiveName;
        }
        public override void CastCode()
        {
            if (_working || Caster == null || !Caster.IsOnField) return;
            _working = true;
            Layers = IsSky ? LayerCap : 0;
            Pressure = IsBoss ? 3 : 0;
            _eroded = false;
            _dotRoots.Clear();
            _comboHits.Clear();
            _cleanup = _ => StopCode();
            Caster.AddListener(BaseEnums.UnitEventType.OnDeath, _cleanup);
            Caster.AddListener(BaseEnums.UnitEventType.OnRoundEnd, _cleanup);
            Unit.AnyDamageDealt += Damaged;
            ActionScheduler.AnyActionStarted += Started;
            ActionScheduler.AnyActionFinished += Finished;
            if (IsSky) RestoreMaterial();
            ShowState();
        }
        private void Started(Unit actor, ActionScheduler.ActionKind kind, string label)
        {
            if (!_working || actor != Caster) return;
            if (kind == ActionScheduler.ActionKind.Ultimate)
            {
                _ultimatePressure = Pressure;
                Pressure = 0;
            }
            if (kind == ActionScheduler.ActionKind.Normal)
            {
                if (IsSky)
                {
                    Layers = Mathf.Min(LayerCap, Layers + 1);
                    RestoreMaterial();
                }
                else _eroded = false;
                if (IsBoss) Pressure = Mathf.Min(6, Pressure + 2);
            }
            ShowState();
        }
        private void Finished(Unit actor, ActionScheduler.ActionKind kind)
        {
            _dotRoots.Clear();
            _comboHits.Clear();
        }
        private (int action, ulong actor) ComboKey(DamageContext damage)
        {
            var scheduler = GameManager.Instance?.ActionScheduler;
            Unit actor = CommandedAttackScope.Of(damage)?.Attacker ?? damage?.Attacker;
            return scheduler?.ExecutingUnit != null && actor != null &&
                   damage.IsDamageOverTime == false && DirectAttack.IsDirect(damage)
                ? (scheduler.CurrentActionId, EntityId.ToULong(actor.GetEntityId())) : (-1, 0UL);
        }
        private int PreviousComboHits(DamageContext damage)
        {
            var key = ComboKey(damage);
            return key.action >= 0 && _comboHits.TryGetValue(key, out int hits) ? hits : 0;
        }
        private void Damaged(DamageResolvedContext hit)
        {
            if (!_working || hit?.Target != Caster || !Caster.isActive || hit.DamageDealt <= 0 ||
                hit.Attacker == null || hit.Attacker.IsEnemy == Caster.IsEnemy) return;
            DamageContext damage = hit.DamageContext;
            if (IsSky)
            {
                if (!DirectAttack.IsDirect(damage) || damage.IsDamageOverTime) return;
                if (IsBoss)
                {
                    var key = ComboKey(damage);
                    if (key.action >= 0)
                    {
                        int previousHits = PreviousComboHits(damage);
                        _comboHits[key] = previousHits + 1;
                        // 지휘도 원 공격자별로 센다. 반응·덧붙는 피해·첫 탄은 충전하지 않는다.
                        if (previousHits > 0 && previousHits <= _kit.comboHitManaTriggers)
                            hit.Attacker.RecoverEffectMana(_kit.comboHitManaGain);
                    }
                }
                int previous = Layers;
                Layers = Mathf.Max(0, Layers - 1);
                Pressure = Mathf.Max(0, Pressure - 1);
                if (previous > 0 && Layers == 0) RestoreMaterial();
            }
            else
            {
                if (!damage.IsDamageOverTime || damage.DotTrigger == DotTriggerKind.Derived ||
                    damage.DotRootId > 0 && !_dotRoots.Add(damage.DotRootId)) return;
                _eroded = true;
                Pressure = Mathf.Max(0, Pressure - 1);
            }
            ShowState();
        }
        private void RestoreMaterial()
        {
            if (Enum.TryParse(Caster.Element, out BaseEnums.UnitElement material))
                Caster.GrantCombatElement(material, source: Caster, suppressReaction: true);
        }
        private void ShowState()
        {
            string name = IsSky ? $"풍막 {Layers}" : _eroded ? "지맥 침식" : "지맥 갑피";
            string pressure = IsBoss ? $" 초월기 피해 +{Pressure * 8}%." : "";
            string description = IsSky
                ? $"풍막 {Layers}/{LayerCap}. 남아 있으면 받는 피해 −35%, 소진 후 받는 피해 +25%. 직접 적중마다 1개 소모, 일반행동 시작에 1개 회복."
                : $"지속피해를 {Mathf.RoundToInt((_kit.dotTakenMultiplier - 1f) * 100)}% 더 받습니다. 직접 피해는 20% 경감하며, 지속피해를 받으면 다음 일반행동 시작까지 경감이 해제됩니다.";
            if (IsBoss && IsSky)
                description += $" 같은 행동·공격자의 2타부터 직접 피해 +{Mathf.RoundToInt(_kit.comboHitDamageBonus * 100)}%씩, 최대 +{Mathf.RoundToInt(_kit.comboHitDamageBonus * _kit.comboHitDamageStacks * 100)}%. 2타 이후 {_kit.comboHitManaTriggers}회까지 피해 출처의 기본 마나 +{_kit.comboHitManaGain}(공통 효율 적용).";
            if (IsBoss && !IsSky)
                description += $" 침식 중에는 직접 피해도 {Mathf.RoundToInt((_kit.erodedDirectMultiplier - 1f) * 100)}% 더 받습니다.";
            Caster.AddStatus(BuffStatus.Create(74020, StateKey, name, Caster, Caster, new FrontEffect(this),
                category: BaseEnums.StatusCategory.Neutral, description: description + pressure));
        }
        public override void StopCode()
        {
            if (!_working) return;
            _working = false;
            Unit.AnyDamageDealt -= Damaged;
            ActionScheduler.AnyActionStarted -= Started;
            ActionScheduler.AnyActionFinished -= Finished;
            Caster?.RemoveListener(BaseEnums.UnitEventType.OnDeath, _cleanup);
            Caster?.RemoveListener(BaseEnums.UnitEventType.OnRoundEnd, _cleanup);
            Caster?.RemoveStatusByKey(StateKey);
            _dotRoots.Clear();
            _comboHits.Clear();
        }
        private sealed class FrontEffect : BaseEffect
        {
            private readonly JapanEnemyTrait _trait;
            public FrontEffect(JapanEnemyTrait trait) : base(0) => _trait = trait;
            public override float ReceivingDamageModifier(Unit unit, DamageContext damage)
            {
                if (!_trait._working || unit != Target) return 1f;
                if (_trait.IsSky)
                {
                    float wind = _trait.Layers > 0 ? .65f : 1.25f;
                    if (_trait.IsBoss)
                        wind *= 1f + _trait._kit.comboHitDamageBonus * Mathf.Min(_trait._kit.comboHitDamageStacks, _trait.PreviousComboHits(damage));
                    return wind;
                }
                if (damage?.IsDamageOverTime == true) return _trait._kit.dotTakenMultiplier;
                if (DirectAttack.IsDirect(damage)) return _trait._eroded ? _trait._kit.erodedDirectMultiplier : .80f;
                return 1f;
            }
            public override float OutgoingDamageModifier(Unit actor, Unit target, DamageContext damage)
                => _trait._working && actor == Target && damage != null && !damage.IsDamageOverTime &&
                   damage.HasTag(DamageTag.UltAttack) ? 1f + _trait._ultimatePressure * .08f : 1f;
        }
    }
}
