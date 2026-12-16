using System;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Combat;
using Effects.Vfx;
using Entities;
using Managers;
using UnityEngine;

namespace Codes.Passive
{
    /// <summary>낮은 체력의 아군에게 중첩을 예약해 긴급 치유한다.</summary>
    public sealed class MarieSupply : UniquePassiveCode
    {
        public const string Resource = "marie_emergency";
        public const int MaxStacks = 3, OpeningStacks = 2;
        public const float Threshold = .50f, HealRatio = 2.80f;
        private bool _working, _pending;
        private int _generation, _serial;
        private Action<EventContext> _cleanup;
        public int Stacks => Caster?.GetCombatResource(Resource) ?? 0;
        public MarieSupply(PassiveCodeContext context) : base(context)
        {
            CodeName = "돌아올 자리는 남겨둘게";
            CombatResourceLabels.Register(Resource, "긴급지원");
        }
        private bool Working => _working && Caster != null && Caster.isActive && Caster.IsOnField;
        private bool Eligible(Unit target) => Working && target != null && target.isActive && target.IsOnField &&
            target.IsEnemy == Caster.IsEnemy && target.HpCurr > 0 && target.HpCurr <= target.HpMax * Threshold;

        public override void CastCode()
        {
            if (_working || Caster == null) return;
            _working = true;
            _generation++;
            Caster.SetCombatResourceMaximum(Resource, MaxStacks, resetCurrent: true);
            Caster.AddCombatResource(Resource, OpeningStacks);
            _cleanup = _ => StopCode();
            Caster.AddListener(BaseEnums.UnitEventType.OnDeath, _cleanup);
            Caster.AddListener(BaseEnums.UnitEventType.OnRoundEnd, _cleanup);
            Unit.AnyDamageDealt += Damaged;
            ActionScheduler.AnyActionFinished += Finished;
            RequestHeal();
        }
        public void GainStacks(int amount)
        {
            if (!Working) return;
            Caster.AddCombatResource(Resource, amount);
            RequestHeal();
        }
        private void Damaged(DamageResolvedContext hit)
        {
            if (hit?.DamageContext.HpDamage > 0 && Eligible(hit.Target)) RequestHeal();
        }
        private void Finished(Unit actor, ActionScheduler.ActionKind kind) => RequestHeal();

        private void RequestHeal()
        {
            if (!Working || _pending || Stacks <= 0) return;
            Unit target = CombatTargets.AliveAlliesIncludingSelf(Caster).Where(Eligible)
                .OrderBy(unit => (float)unit.HpCurr / unit.HpMax).ThenBy(unit => unit.GetEntityId()).FirstOrDefault();
            var scheduler = GameManager.Instance?.ActionScheduler;
            if (target == null || scheduler == null || !Caster.TryConsumeCombatResource(Resource, 1)) return;
            _pending = true;
            int generation = _generation;
            bool reserved = true;
            void Refund()
            {
                if (!reserved) return;
                reserved = false;
                if (generation != _generation) return;
                _pending = false;
                if (Working) Caster.AddCombatResource(Resource, 1);
            }
            bool CanRun()
            {
                if (generation == _generation && Eligible(target) && !Caster.isControlled) return true;
                Refund();
                return false;
            }
            if (!scheduler.EnqueuePriorityAdditional(Caster, $"marie_support_{generation}_{++_serial}", "긴급지원", () =>
            {
                if (!CanRun()) return;
                reserved = false;
                _pending = false;
                target.Heal(Mathf.RoundToInt(Caster.StatValue(BaseEnums.StatType.Attack) * HealRatio), Caster);
                AudioManager.PlayCue("marie.emergency.cast");
                VfxComposer.PlayAffectedSlot("marie.emergency", 0, Caster, target);
            }, CanRun, Refund)) Refund();
        }
        public override void StopCode()
        {
            if (!_working) return;
            _working = false;
            _generation++;
            _pending = false;
            Unit.AnyDamageDealt -= Damaged;
            ActionScheduler.AnyActionFinished -= Finished;
            Caster?.RemoveListener(BaseEnums.UnitEventType.OnDeath, _cleanup);
            Caster?.RemoveListener(BaseEnums.UnitEventType.OnRoundEnd, _cleanup);
            if (Caster != null) Caster.AddCombatResource(Resource, -Stacks);
        }
    }
}