using System;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Combat;
using Effects.Base;
using Effects.Buffs;
using Entities;
using Entities.Status;
using Managers;
using UnityEngine;
using static BaseClasses.BaseEnums;

namespace Codes.Restored
{
    /// <summary>오디세이의 부활 표시와 적별 격파·부활 반응.</summary>
    public sealed class OdysseyEnemyTrait : UniquePassiveCode
    {
        public const string HeadsKey = "odyssey_trait";
        public const string LivesKey = "odyssey_lives";
        private bool _active;
        private int _startingLives, _crossedThresholds;
        private Action<EventContext> _cleanup;
        public int Heads { get; private set; } = 6;
        public bool ArmorBroken { get; private set; }
        private bool IsScylla => Caster.ID == 13090;

        /// <summary>오디세이 표식만 실제 보유 수를 표시한다. 다른 상태는 -1.</summary>
        public static int DisplayCount(UnitStatus status)
        {
            if (status?.Key != HeadsKey && status?.Key != LivesKey) return -1;
            var effect = status.Effects.Select(e => e.EffectObject).OfType<OdysseyEffect>().FirstOrDefault();
            return effect == null ? -1 : effect.Count;
        }

        public OdysseyEnemyTrait(PassiveCodeContext context) : base(context)
            => CodeName = RestoredEnemyKit.Find(Caster)?.passiveName ?? "부활";

        public override void CastCode()
        {
            if (_active || Caster == null || !Caster.IsOnField) return;
            _active = true;
            _startingLives = Caster.LivesRemaining;
            Heads = 6;
            ArmorBroken = false;
            _crossedThresholds = 0;
            _cleanup = _ => StopCode();
            Caster.AddListener(UnitEventType.OnDeath, _cleanup);
            Caster.AddListener(UnitEventType.OnRoundEnd, _cleanup);
            ActionScheduler.AnyActionStarted += Started;
            Toughness.Broken += Broken;
            ShowLives();
            if (IsScylla) ShowHeads();
        }

        private void Started(Unit unit, ActionScheduler.ActionKind kind, string label)
        {
            if (unit != Caster || kind != ActionScheduler.ActionKind.Normal) return;
            if (ArmorBroken && Caster.ToughnessCurr > 0) ArmorBroken = false;
        }

        private void Broken(CombatDefeatContext context)
        {
            if (!_active || context.Grantor != Caster) return;
            if (IsScylla) { if (!context.IsLifeLost) LoseHeads(1); return; }
            if (Caster.ID == 11146) ArmorBroken = true;
            if (!context.IsLifeLost) InterruptCharge();
        }

        internal void OnLifeLost(bool alsoBroke)
        {
            if (!_active) return;
            if (alsoBroke && Caster.ID == 11146) ArmorBroken = true;
            ShowLives();
#if !NTL_SIMULATION
            Effects.StatusPopup.ShowOdysseyRebirth(Caster);
#endif
            if (IsScylla)
            {
                int thresholds = (int)((long)(_startingLives - Caster.LivesRemaining) * 3 / _startingLives);
                LoseHeads((thresholds - _crossedThresholds) * 2 + (alsoBroke ? 1 : 0));
                _crossedThresholds = thresholds;
            }
            else InterruptCharge();
        }

        private void InterruptCharge()
        {
            if (Caster.ActiveNormalCode is RestoredEnemyNormal normal && normal.Charged && normal.DefersChargeMana)
            {
                Concentration.End(Caster, "restored_charge", Concentration.EndReason.Interrupted);
#if !NTL_SIMULATION
                Effects.StatusPopup.ShowOdysseyChargeInterrupted(Caster);
#endif
                Caster.AddUltimateResource(-Mathf.CeilToInt(Caster.ManaCurr * .5f));
            }
        }

        private void LoseHeads(int amount)
        {
            if (amount <= 0 || Heads <= 1) return;
            int previous = Heads;
            Heads = Mathf.Max(1, Heads - amount);
#if !NTL_SIMULATION
            Effects.StatusPopup.ShowScyllaHeadLost(Caster, previous, Heads);
#endif
            ShowHeads();
        }

        private void ShowLives()
        {
            string next = Caster.LivesRemaining > 1 ? "체력이 0이 되면 부활합니다." : "체력이 0이 되면 사망합니다.";
            Caster.AddStatus(BuffStatus.Create(74007, LivesKey, $"남은 목숨 {Caster.LivesRemaining}", Caster, Caster,
                new OdysseyEffect(this, false), category: StatusCategory.Neutral,
                description: $"남은 목숨 {Caster.LivesRemaining}/{_startingLives}. {next}"));
        }

        private void ShowHeads() => Caster.AddStatus(BuffStatus.Create(74006, HeadsKey, $"남은 머리 {Heads}", Caster, Caster,
            new OdysseyEffect(this, true), category: StatusCategory.Neutral,
            description: $"남은 머리 {Heads}개. 일반행동은 머리마다 무작위 단일 25%."));

        public override void StopCode()
        {
            if (!_active) return;
            _active = false;
            ActionScheduler.AnyActionStarted -= Started;
            Toughness.Broken -= Broken;
            Caster?.RemoveListener(UnitEventType.OnDeath, _cleanup);
            Caster?.RemoveListener(UnitEventType.OnRoundEnd, _cleanup);
            Caster?.RemoveStatusByKey(LivesKey);
            Caster?.RemoveStatusByKey(HeadsKey);
            Concentration.End(Caster, "restored_charge", Concentration.EndReason.RoundEnd);
        }

        private sealed class OdysseyEffect : BaseEffect
        {
            private readonly OdysseyEnemyTrait _trait;
            private readonly bool _heads;
            public int Count => _heads ? _trait.Heads : _trait.Caster.LivesRemaining;
            public OdysseyEffect(OdysseyEnemyTrait trait, bool heads) : base(0) { _trait = trait; _heads = heads; }
            public override float OutgoingDamageModifier(Unit actor, Unit target, DamageContext damage)
            {
                if (!_trait._active || actor != Target) return 1f;
                return actor.ID == 11142 && target != null && (long)target.HpCurr * 2 <= target.HpMax ? 1.25f : 1f;
            }
            public override float ReceivingDamageModifier(Unit unit, DamageContext damage)
            {
                if (!_trait._active || unit != Target || unit.ID != 11146) return 1f;
                return _trait.ArmorBroken ? 1f : .85f;
            }
        }
    }
}
