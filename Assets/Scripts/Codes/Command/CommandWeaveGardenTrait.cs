using System;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Passive;
using Combat;
using Effects.Base;
using Effects.Buffs;
using Entities;
using Managers;
using UnityEngine;

namespace Codes.Command
{
    // 기존 아탈란테와 네이트가 공유하는 DOT 치명 입구. 직접 공격 치피 훅은 호출하지 않는다.
    public static class CommandDotCritical
    {
        public static void Resolve(Unit target, DamageContext context)
        {
            if (context.DotCriticalChecked || context.PoisonCriticalChecked || context.IsSharedDamage || !context.IsDamageOverTime ||
                context.DotKind is not (ActionDotKind.Poison or ActionDotKind.Shock) ||
                context.Attacker == null || context.Attacker.IsEnemy || target == null || !target.IsEnemy) return;
            context.DotCriticalChecked = true;
            if (context.DotKind == ActionDotKind.Poison) context.PoisonCriticalChecked = true;
            var holders = CommandParts.Allies(context.Attacker);
            var candidates = new List<(Unit unit, float bonus)>();
            foreach (var unit in holders)
            foreach (var passive in unit.ActivePassiveCodesResolved())
            {
                if (context.DotKind == ActionDotKind.Poison && passive is CommandPhase4Trait p && p.Working && p.CriticalData.code == 34165)
                    candidates.Add((unit, p.CriticalData.critBonus));
                if (context.DotKind == ActionDotKind.Shock && passive is CommandWeaveGardenTrait n && n.Working && n.Data.code == 34166)
                    candidates.Add((unit, n.Data.critBonus));
            }
            if (candidates.Count == 0) return;
            var selected = candidates.OrderByDescending(p => p.unit.CritChanceCurr).First();
            context.IsCrit = CombatRandom.value < selected.unit.CritChanceCurr;
            if (context.IsCrit) context.OutgoingDamageMultiplier *= 1 + selected.bonus;
        }
    }

    public sealed class CommandWeaveGardenTrait : DotRosterPassive
    {
        internal readonly CommandActionData Data;
        private readonly HashSet<Unit> _marked = new();
        private readonly HashSet<DamageContext> _ticks = new();
        private string MarkKey => EyeKey(Caster);
        private static string EyeKey(Unit owner) => "command.nephthys.eye." + owner.GetEntityId();
        public CommandWeaveGardenTrait(PassiveCodeContext context, int id) : base(context)
        { Data = CommandSkillCatalog.Find(id, "Passive"); CodeName = Data.name; }
        protected override void StartObserving()
        {
            if (Data.code != 34164) return;
            ActionDot.FirstApplied += Applied;
            Unit.AnyDamageDealt += Damaged;
        }
        protected override void StopObserving()
        {
            ActionDot.FirstApplied -= Applied;
            Unit.AnyDamageDealt -= Damaged;
            foreach (var target in _marked) target?.RemoveStatusByKey(MarkKey);
            _marked.Clear(); _ticks.Clear();
        }
        private bool Enemy(Unit target) => Working && target != null && target.isActive && target.IsOnField && target.IsEnemy != Caster.IsEnemy;
        private void Applied(Unit source, Unit target, ActionDotKind kind)
        { if (kind == ActionDotKind.Poison && Enemy(target)) AddEye(target); }
        private void Damaged(DamageResolvedContext hit)
        {
            if (!Enemy(hit?.Target) || hit.DamageDealt <= 0 || hit.DamageContext.IsSharedDamage ||
                !hit.DamageContext.IsDamageOverTime || hit.DamageContext.DotKind != ActionDotKind.Poison || !_ticks.Add(hit.DamageContext)) return;
            AddEye(hit.Target);
        }
        private void AddEye(Unit target)
        {
            int count = (int)Math.Min(Math.Max(1, Data.markCap), (long)Eyes(Caster, target) + 1);
            var mark = BuffStatus.Create(Data.code, MarkKey, "독안", Caster, target, new EyeEffect(count),
                category: BaseEnums.StatusCategory.Neutral, description: $"독안 {count}중첩. 개화·정원으로 소비. 정화·강화 해제 불가.");
            mark.SkipEffectHitRoll = mark.SkipStatusResistanceRoll = true;
            mark.DisplayStackCount = count;
            target.AddStatus(mark); _marked.Add(target);
        }
        public static int Eyes(Unit source, Unit target) => source == null || target == null ? 0 : target.GetAllStatuses()
            .Where(s => s.Key == EyeKey(source)).SelectMany(s => s.Effects).Select(e => e.EffectObject)
            .OfType<EyeEffect>().Select(e => e.Count).FirstOrDefault();
        public static int EyeDamage(Unit source, int eyes, CommandActionData data) => (int)Math.Min(int.MaxValue,
            Math.Max(0, Math.Round((double)source.SpAtkCurr * data.eyeDamageRatio * eyes)));
        public static void Bloom(Unit source, Unit target, CommandActionData data, BaseEnums.CodeType type, DamageContext direct)
        {
            if (data.eyeDamageRatio <= 0 || direct.IsCancelled || !DirectAttack.CasterCanContinue(source, true)) return;
            int eyes = Eyes(source, target);
            if (eyes <= 0) return;
            int raw = EyeDamage(source, eyes, data);
            try
            {
                if (target.isActive && raw > 0)
                    target.TakeDamage(new DamageContext(source, raw, type, new List<int> {
                        DamageTag.TrueDamage, DamageTag.NonContactAttack, DamageTag.Spell,
                        data.target == CommandTarget.EnemyAll ? DamageTag.AllTarget : DamageTag.SingleTarget }));
            }
            finally { target.RemoveStatusByKey(EyeKey(source)); }
        }
        private sealed class EyeEffect : BaseEffect
        {
            public readonly int Count;
            public EyeEffect(int count) : base(0) { Count = count; Category = BaseEnums.EffectCategory.Neutral; }
        }
    }
}
