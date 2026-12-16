using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Effects.Base;
using Effects.Buffs;
using Entities;
using Entities.Status;
using Managers;
using UnityEngine;

namespace Combat
{
    public enum DotTriggerKind { Unspecified, Natural, Immediate, Derived }

    public enum ActionDotKind { Shock, Burn, Poison, Curse, Bleed }

    /// <summary>지속피해의 자연 발동과 대상 일반행동 2회 시계를 분리한다. 즉시 발동은 시계를 건드리지 않는다.</summary>
    public static class ActionDot
    {
        private static long _nextRoot;
        public static long NextRootId() => ++_nextRoot;
        public static event System.Action<NaturalDotTickContext> NaturalTickResolved;
        public static event System.Action<Unit, Unit, ActionDotKind> FirstApplied;
        public sealed class NaturalDotTickContext
        {
            public readonly Unit Target;
            public readonly ActionDotEffect Effect;
            public readonly DamageContext Damage;
            public NaturalDotTickContext(Unit target, ActionDotEffect effect, DamageContext damage)
            { Target = target; Effect = effect; Damage = damage; }
        }
        public static void ResolveNaturalTick(Unit target, ActionDotEffect effect)
        {
            if (target == null || !target.IsOnField || effect == null) return;
            bool found = false;
            var statuses = target.GetStatuses();
            for (int i = 0; i < statuses.Count && !found; i++)
            {
                var effects = statuses[i].Effects;
                for (int j = 0; j < effects.Count; j++)
                {
                    if (effects[j].EffectObject != effect) continue;
                    found = true;
                    break;
                }
            }
            if (!found) return;
            var damage = effect.CreateDamageOverTimeTick();
            damage.DotTrigger = DotTriggerKind.Natural;
            target.TakeDamage(damage);
            if (damage.ResolvedDamage > 0) NaturalTickResolved?.Invoke(new NaturalDotTickContext(target, effect, damage));
        }
        private static readonly HashSet<Unit> NormalActors = new();
        private static readonly HashSet<Unit> PendingTurns = new();
        private static readonly HashSet<Unit> BleedTriggered = new();
        private static readonly HashSet<(Unit actor, int action)> AttackCompletions = new();
        private static readonly HashSet<(Unit actor, int action)> BleedNormalCompletions = new();
        private static readonly Stack<List<Unit>> TargetListPool = new();
        private static readonly Stack<HashSet<Unit>> TargetSetPool = new();
        private static bool _observingAttacks;
        public static bool IsNormalActionRunning(Unit actor) => NormalActors.Contains(actor);
        public static void ResetClock()
        {
            NormalActors.Clear(); AttackCompletions.Clear(); BleedNormalCompletions.Clear();
            PendingTurns.Clear(); BleedTriggered.Clear();
        }
        private static void ObserveAttack(DamageResolvedContext context)
        {
            var scheduler = GameManager.Instance?.ActionScheduler;
            Unit actor = scheduler?.ExecutingUnit;
            if (actor == null || context == null || !DirectAttack.IsDirect(context.DamageContext) ||
                context.DamageDealt <= 0 || (context.Attacker != actor && context.Attacker != actor.SummonOwner)) return;
            AttackCompletions.Add((actor, scheduler.CurrentActionId));
        }
        public static void OnActionFinished(Unit actor, ActionScheduler.ActionKind kind)
        {
            var key = (actor, GameManager.Instance?.ActionScheduler?.CurrentActionId ?? -1);
            if (actor != null && AttackCompletions.Remove(key) && actor.isActive &&
                (kind != ActionScheduler.ActionKind.Normal || !actor.HasClasses ||
                 (GameManager.Instance?.ActionScheduler?.IsSurgeAction(actor) != true && BleedTriggered.Add(actor))))
                foreach (var status in actor.GetAllStatuses())
                foreach (var entry in status.Effects)
                {
                    if (entry.EffectObject is not ActionDotEffect effect) continue;
                    if (actor.isActive && actor.GetStatuses().Contains(status) && effect.Kind == ActionDotKind.Bleed)
                        ResolveNaturalTick(actor, effect);
                }
            // 일반 완료 알림은 코루틴 안에서 먼저 난다. 마지막 출혈 틱 뒤에만 기간을 소모한다.
            if (actor != null && BleedNormalCompletions.Remove(key))
                foreach (var status in actor.GetAllStatuses())
                    if (IsBleed(status)) AdvanceDuration(actor,status);
            if (kind != ActionScheduler.ActionKind.Normal) return;
            NormalActors.Remove(actor);
            if (actor != null && PendingTurns.Contains(actor)) return;
            if (actor != null) foreach (var status in actor.GetAllStatuses()) status.SkipCurrentNormalCompletion = false;
        }
        public static void RememberSource(Unit source)
        {
            if (GridManager.Instance == null) return;
            var heroes = GridManager.Instance.heroList;
            var enemies = GridManager.Instance.enemyList;
            var summons = GridManager.Instance.summonList;
            if (heroes == null) throw new System.ArgumentNullException("first");
            if (enemies == null || summons == null) throw new System.ArgumentNullException("second");
            RememberTargets(heroes);
            RememberTargets(enemies);
            RememberTargets(summons);

            void RememberTargets(List<Unit> targets)
            {
                foreach (Unit target in targets)
                {
                    if (target == null) continue;
                    foreach (var status in target.GetAllStatuses())
                    foreach (var entry in status.Effects)
                    {
                        if (entry.EffectObject is not ActionDotEffect effect) continue;
                        if (effect.Caster == source) effect.RememberPower();
                    }
                }
            }
        }
        public static string Key(ActionDotKind kind) => kind == ActionDotKind.Shock ? "reaction_shock" : kind.ToString().ToLowerInvariant();

        public static bool Apply(Unit source, Unit target, ActionDotKind kind, int duration = 2, bool inheritedHit = false, float reactionMultiplier = 1)
        {
            if (source == null || target == null || !target.isActive || duration < 1) return false;
            float ratio = kind switch { ActionDotKind.Shock => .60f, ActionDotKind.Burn => .20f, ActionDotKind.Curse => .50f, ActionDotKind.Bleed => .30f, _ => .015f };
            var status = BuffStatus.Create(kind switch { ActionDotKind.Shock => 5910, ActionDotKind.Burn => 5911, ActionDotKind.Poison => 5915, ActionDotKind.Bleed => 5917, _ => 5916 }, Key(kind), Name(kind), source, target,
                new ActionDotEffect(kind, ratio, reactionMultiplier), duration: duration,
                stackPolicy: BaseEnums.StatusStackPolicy.RefreshDuration, category: BaseEnums.StatusCategory.Negative,
                description: $"대상의 일반행동 {duration}회 동안 유지됩니다. 같은 지속피해 재부여는 기간을 갱신합니다.");
            status.NormalActionDuration = true;
            status.SkipEffectHitRoll = inheritedHit;
            bool existed = target.HasStatusKey(Key(kind));
            bool applied = target.TryAddStatus(status);
            if (applied && !existed) FirstApplied?.Invoke(source, target, kind);
            return applied;
        }

        private static string Name(ActionDotKind kind) => kind switch
        { ActionDotKind.Shock => "감전", ActionDotKind.Burn => "화상", ActionDotKind.Poison => "맹독", ActionDotKind.Bleed => "출혈", _ => "저주" };

        public static void OnActionStarted(Unit actor, ActionScheduler.ActionKind kind)
        {
            if (actor == null || !actor.isActive) return;
            if (!_observingAttacks) { _observingAttacks = true; Unit.AnyDamageDealt += ObserveAttack; }
            bool normal = kind == ActionScheduler.ActionKind.Normal;
            if (normal && actor.HasClasses && actor.ClassCommandIndex > 0)
            {
                NormalActors.Add(actor);
                return;
            }
            if (normal) actor.RecoverToughnessOnNormalAction();
            if (normal && GameManager.Instance?.ActionScheduler?.ExecutingUnit == actor) NormalActors.Add(actor);
            // 복사본을 순회한다. 틱으로 사망·정화가 일어나면 남은 효과를 다시 확인한다.
            foreach (UnitStatus status in actor.GetAllStatuses())
            foreach (var entry in status.Effects)
            {
                if (entry.EffectObject is not ActionDotEffect effect) continue;
                if (!actor.isActive || !actor.GetStatuses().Contains(status)) continue;
                if (effect.Kind == ActionDotKind.Burn || normal && effect.Kind is ActionDotKind.Shock or ActionDotKind.Poison)
                    ResolveNaturalTick(actor, effect);
            }
            if (!normal || !actor.isActive || GridManager.Instance == null) return;
            var heroes = GridManager.Instance.heroList;
            var enemies = GridManager.Instance.enemyList;
            var summons = GridManager.Instance.summonList;
            if (heroes == null) throw new System.ArgumentNullException("first");
            if (enemies == null || summons == null) throw new System.ArgumentNullException("second");
            var targets = TargetListPool.Count > 0 ? TargetListPool.Pop() : new List<Unit>();
            var seen = TargetSetPool.Count > 0 ? TargetSetPool.Pop() : new HashSet<Unit>();
            try
            {
                foreach (Unit target in heroes) if (seen.Add(target)) targets.Add(target);
                foreach (Unit target in enemies) if (seen.Add(target)) targets.Add(target);
                foreach (Unit target in summons) if (seen.Add(target)) targets.Add(target);
                foreach (Unit target in targets)
                {
                    if (target == null || !target.isActive || !target.IsOnField) continue;
                    foreach (UnitStatus status in target.GetAllStatuses())
                    foreach (var entry in status.Effects)
                    {
                        if (entry.EffectObject is not ActionDotEffect effect) continue;
                        if (target.isActive && actor.isActive && effect.Kind == ActionDotKind.Curse && effect.Caster == actor)
                            ResolveNaturalTick(target, effect);
                    }
                }
            }
            finally
            {
                targets.Clear();
                seen.Clear();
                TargetListPool.Push(targets);
                TargetSetPool.Push(seen);
            }
        }

        public static void OnNormalResolved(Unit actor)
        {
            if (actor.HasClasses && GameManager.Instance?.ActionScheduler?.TurnOwner == actor)
            {
                PendingTurns.Add(actor);
                return;
            }
            foreach (UnitStatus status in actor.GetAllStatuses())
            {
                if (!status.NormalActionDuration) continue;
                if (IsBleed(status) && IsNormalActionRunning(actor))
                {
                    BleedNormalCompletions.Add((actor, GameManager.Instance?.ActionScheduler?.CurrentActionId ?? -1));
                    continue;
                }
                AdvanceDuration(actor,status);
            }
            // 일반 실제 종료 때까지 보관하여 출혈의 마지막 틱과 재부여 시계를 일치시킨다.
            foreach (var completion in BleedNormalCompletions)
                if (completion.actor == actor) return;
            NormalActors.Remove(actor);
        }

        // 여러 명령에 걸친 수명은 차례가 닫힐 때 한 번만 줄인다. 출혈 피해는 첫 직접 공격에서 이미 처리했다.
        internal static void CloseCommandTurn(Unit actor)
        {
            BleedTriggered.Remove(actor);
            NormalActors.Remove(actor);
            if (!PendingTurns.Remove(actor)) return;
            foreach (var status in actor.GetAllStatuses())
                if (status.NormalActionDuration) AdvanceDuration(actor, status);
        }
        private static bool IsBleed(UnitStatus status)
        {
            foreach (var entry in status.Effects)
                if (entry.EffectObject is ActionDotEffect effect && effect.Kind == ActionDotKind.Bleed) return true;
            return false;
        }
        private static void AdvanceDuration(Unit actor,UnitStatus status)
        {
            if (status.SkipCurrentNormalCompletion) { status.SkipCurrentNormalCompletion = false; return; }
            status.ElapsedTurns++;
            if (status.RemainingTurns == 0) actor.RemoveStatusByKey(status.Key);
        }
    }

    public sealed class ActionDotEffect : BaseEffect
    {
        public readonly ActionDotKind Kind;
        private readonly float _ratio;
        private readonly float _reactionMultiplier;
        private float _lastPower;
        public override bool IsDamageOverTime => true;
        public ActionDotEffect(ActionDotKind kind, float ratio, float reactionMultiplier = 1) : base(0, ratio)
        { Kind = kind; _ratio = ratio; _reactionMultiplier = reactionMultiplier; Category = BaseEnums.EffectCategory.Negative; }
        public override void OnApply() => RememberPower();
        internal void RememberPower()
        { if (Caster != null && Caster.isActive) _lastPower = Caster.StatValue(BaseEnums.StatType.SpecialAttack); }
        public override int EstimateDamagePerTurn()
        {
            RememberPower();
            float raw = Kind == ActionDotKind.Poison ? (Target?.HpMax ?? 0) * _ratio : _lastPower * _ratio;
            if (Kind is ActionDotKind.Shock or ActionDotKind.Burn) raw *= Effects.Negative.ElementalReaction.HarmfulPotency(Caster) * _reactionMultiplier;
            return Mathf.Max(1, Mathf.RoundToInt(raw));
        }
        public override DamageContext CreateDamageOverTimeTick() => new DamageContext(Caster, EstimateDamagePerTurn(),
            BaseEnums.CodeType.Effect, Kind is ActionDotKind.Shock or ActionDotKind.Burn
                ? new List<int> { DamageTag.ElementalReaction } : new List<int>())
            { IsDamageOverTime = true, StatusVfxKey = ActionDot.Key(Kind), DotKind = Kind, DotRootId = ActionDot.NextRootId() };
    }
}
