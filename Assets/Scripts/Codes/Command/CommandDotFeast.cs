using System.Collections.Generic;
using BaseClasses;
using Codes.Base;
using Codes.Passive;
using Combat;
using Entities;
using Managers;
using UnityEngine;

namespace Codes.Command
{
    public sealed class CommandDotFeast : DotRosterPassive
    {
        private readonly CommandActionData _data = CommandSkillCatalog.Find(34167, "Passive");
        public float HealRatio => _data.healRatio;
        public int HealLimit => _data.limit;
        private sealed class HealBudget
        {
            public readonly HashSet<long> Roots = new();
            public int Count;
        }
        private readonly Dictionary<(Unit actor, int action), HealBudget> _budgets = new();
        private int _outsideAction = -1, _count;
        public int HealsThisAction => _count;
        public CommandDotFeast(PassiveCodeContext context) : base(context) => CodeName = "명계의 양식";
        protected override void StartObserving()
        {
            _outsideAction = -1; _count = 0; _budgets.Clear();
            Unit.AnyDamageDealt += Damaged; ActionScheduler.AnyActionFinished += Finished;
        }
        protected override void StopObserving()
        {
            Unit.AnyDamageDealt -= Damaged; ActionScheduler.AnyActionFinished -= Finished;
            _budgets.Clear(); _count = 0; _outsideAction = -1;
        }
        private void Finished(Unit actor, ActionScheduler.ActionKind kind)
            => _budgets.Remove((actor, GameManager.Instance?.ActionScheduler?.CurrentActionId ?? -1));
        private void Damaged(DamageResolvedContext hit)
        {
            var damage = hit?.DamageContext;
            if (!Working || damage == null || !damage.IsDamageOverTime || damage.IsSharedDamage || hit.DamageDealt <= 0 ||
                hit.Attacker == null || hit.Target == null || hit.Attacker.IsEnemy != Caster.IsEnemy || hit.Target.IsEnemy == Caster.IsEnemy) return;
            var scheduler = GameManager.Instance?.ActionScheduler;
            Unit actor = scheduler?.ExecutingUnit; int action = scheduler?.CurrentActionId ?? -1;
            if (actor == null && action != _outsideAction)
            { _budgets.Remove((null, _outsideAction)); _outsideAction = action; }
            // 선제 개입 뒤 부모 행동으로 돌아와도 그 행동의 소비량을 보존한다.
            var key = (actor, action);
            if (!_budgets.TryGetValue(key, out var budget)) _budgets[key] = budget = new HealBudget();
            _count = budget.Count;
            long root = damage.DotRootId > 0 ? damage.DotRootId : ActionDot.NextRootId();
            if (budget.Count >= HealLimit || !budget.Roots.Add(root)) return;
            _count = ++budget.Count;
            foreach (Unit ally in CombatTargets.AliveAlliesIncludingSelf(Caster))
            {
                ally.Heal(Mathf.Max(1, Mathf.RoundToInt(ally.HpMax * HealRatio)), Caster);
                // Heal의 성공 경로가 회복 표시를 한 번만 소유한다.
            }
            AudioManager.PlayAction(Caster, SfxActionSlot.Passive, SfxCuePhase.Resolve, CodeName);
        }
    }
}
