using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Combat;
using Effects.Base;
using Effects.Buffs;
using Effects.Negative;
using Entities;
using Entities.Status;
using Managers;
using UnityEngine;
using static BaseClasses.BaseEnums;

namespace Codes.Passive.Reward
{
    /// <summary>실제 피해·행동 완료·현재 스탯을 기준으로 판정하는 보상 코드.</summary>
    public sealed class NewRewardCode : RewardPassiveCode
    {
        public const int Invisible = 670, DivineComedy = 671, Nature = 672, Guillotine = 673,
            SelfHarmGold = 674, Gambler = 675, Barbarian = 676, Drummer = 677,
            Fusion = 790, Aegis = 791, Walls = 792, Vajra = 859, RepeatedTarget = 794,
            ThunderMachine = 860, Challenge = 796, TimeTraveler = 938, Otherworld = 939, Echo = 940;
        public static readonly int[] Ids = { Invisible, DivineComedy, Nature, Guillotine, SelfHarmGold,
            Gambler, Barbarian, Drummer, Fusion, Aegis, Walls, Vajra, RepeatedTarget, ThunderMachine, Challenge, TimeTraveler, Otherworld, Echo };

        public const float EchoPower = .40f;
        private const float TachyonBonus = .12f, OtherworldStat = .04f;
        private const int TachyonLimit = 10, OtherworldSpeed = 2;
        private const float InvisibleHp = .60f, NatureHeal = .10f, DefenseReduction = -.15f,
            SelfHarmChance = .20f, SelfHarmGoldRatio = .03f, GamblerChance = .30f, GamblerGoldRatio = .05f,
            OpeningAdvance = .50f, ShieldRatio = 1.50f, WallBonus = .08f, RepeatBonus = .05f,
            ChallengeRatioPerMana = .02f;
        private const int DebuffTurns = 2, GoldLimit = 10, FusionMana = 4, WallLimit = 6,
            SpeedPerAction = 3, RepeatLimit = 8, SpeedDivisor = 10, AttackPerSpeedStep = 3;
        private readonly HashSet<Unit> _attackers = new();
        private readonly HashSet<Unit> _actionTargets = new();
        private readonly Dictionary<Unit, (int action, int mana)> _spentMana = new();
        private readonly HashSet<(Unit actor, int action)> _retaliated = new();
        private readonly List<(Unit target, UnitStatus status)> _appliedDebuffs = new();
        private int _goldCount, _goldAction = -1, _debuffAction = -1, _repeatAction = -1,
            _speedStacks, _repeatStacks, _speedAttack;
        private Unit _previousTarget;
        private bool _refreshing;
        private int _tachyon, _journeys;
        private readonly HashSet<(Unit actor, int action)> _started = new();
        private readonly Dictionary<int, int> _tachyonSpent = new();
        private string TachyonKey => StatusKey("_tachyon");
        internal bool ProvidesEcho => RewardId == Echo && Working;
        public int TachyonStacks => _tachyon;
        public static int TachyonCount(UnitStatus status) => status?.Effects?.Select(e => e.EffectObject)
            .OfType<TachyonMark>().Select(e => Mathf.RoundToInt(e.Coefficient)).FirstOrDefault() ?? 0;
        private OpeningUsed _opening;
        private bool Working => HolderWorking && !Caster.IsDying && Caster.HpCurr > 0;
        private static ActionScheduler Scheduler => GameManager.Instance?.ActionScheduler;

        public NewRewardCode(PassiveCodeContext context, int id) : base(context, id) { }
        public override int BaseShieldAmount => RewardId == Aegis && Caster != null
            ? Mathf.RoundToInt((Caster.StatValue(StatType.Attack) + Caster.StatValue(StatType.SpecialAttack)) * ShieldRatio) : 0;

        protected override void OnCast()
        {
            Reset();
            if (RewardId is TimeTraveler or Otherworld)
            {
                ActionScheduler.AnyActionStarted += Started;
                ActionScheduler.AnyActionFinished += Finished;
            }
            if (RewardId == TimeTraveler) Unit.AnyDamageIncoming += AdditionalIncoming;
            AddStatus(Caster, new HolderEffect(this), category: StatusCategory.Neutral);
            if (RewardId is DivineComedy or Guillotine or Gambler or SelfHarmGold) Unit.AnyDamageDealt += Dealt;
            if (RewardId is Walls or Challenge)
                Caster.AddListener<EventContext>(UnitEventType.OnAfterDamageTaken, Taken);
            if (RewardId is Fusion or Vajra)
                Caster.AddListener<EventContext>(UnitEventType.OnNormalActionResolved, NormalResolved);
            if (RewardId == RepeatedTarget) Unit.AnyDamageIncoming += Incoming;
            if (RewardId == ThunderMachine) { Unit.AnyAttributesUpdated += AttributesChanged; AttributesChanged(Caster); }
            if (RewardId == Challenge) Unit.AnyUltimateManaSpent += ManaSpent;
            if (RewardId is Aegis or Drummer) _opening = OpeningMarker();
            if (RewardId == Aegis && Working && _opening.TryUse()) Caster.AddShield(BaseShieldAmount, Caster);
        }

        protected override void OnStop()
        {
            ActionScheduler.AnyActionStarted -= Started;
            ActionScheduler.AnyActionFinished -= Finished;
            Unit.AnyDamageIncoming -= AdditionalIncoming;
            Caster?.RemoveStatusByKey(TachyonKey);
            if (RewardId == Echo) Caster?.ClearManaRewardState(Echo);
            Unit.AnyDamageDealt -= Dealt;
            Unit.AnyDamageIncoming -= Incoming;
            Unit.AnyUltimateManaSpent -= ManaSpent;
            Unit.AnyAttributesUpdated -= AttributesChanged;
            Caster?.RemoveListener<EventContext>(UnitEventType.OnAfterDamageTaken, Taken);
            Caster?.RemoveListener<EventContext>(UnitEventType.OnNormalActionResolved, NormalResolved);
            foreach (var applied in _appliedDebuffs)
                if (applied.target != null && applied.target.GetAllStatuses().Contains(applied.status))
                    applied.target.RemoveStatus(applied.status);
            Reset();
        }

        private void Reset()
        {
            _attackers.Clear(); _actionTargets.Clear(); _spentMana.Clear(); _retaliated.Clear();
            _appliedDebuffs.Clear(); _opening = null;
            _goldCount = _speedStacks = _repeatStacks = _speedAttack = 0;
            _goldAction = _debuffAction = _repeatAction = -1;
            _previousTarget = null;
            _tachyon = _journeys = 0; _started.Clear(); _tachyonSpent.Clear();
        }

        private void Started(Unit actor, ActionScheduler.ActionKind kind, string label)
        {
            if (!Working || actor == null || !_started.Add((actor, Scheduler.CurrentActionId))) return;
            if (RewardId == TimeTraveler && actor != Caster && actor.IsEnemy == Caster.IsEnemy &&
                ActionScheduler.IsAdditional(kind))
            {
                _tachyon = Mathf.Min(TachyonLimit, _tachyon + 1);
                ShowTachyon();
            }
            if (RewardId == Otherworld && actor == Caster && kind == ActionScheduler.ActionKind.Special)
            {
                _journeys++;
                Caster.RefreshAttributesWithMaxHpGain();
            }
        }

        private void Finished(Unit actor, ActionScheduler.ActionKind kind)
        {
            if (actor == Caster) _tachyonSpent.Remove(Scheduler.CurrentActionId);
        }

        private void ShowTachyon()
        {
            if (_tachyon == 0) { Caster.RemoveStatusByKey(TachyonKey); return; }
            var mark = BuffStatus.Create(StatusId(2), TachyonKey, "타키온", null, Caster,
                new TachyonMark(_tachyon), category: StatusCategory.Neutral,
                description: $"타키온 {_tachyon}/{TachyonLimit}. 다음 추가공격 피해 +{_tachyon * TachyonBonus:P0}. 전투 종료·해제 시 초기화.");
            mark.AffectedVfxPartId = Effects.Vfx.StatusAffectedVfx.SuppressPartId;
            Caster.AddStatus(mark);
        }

        private sealed class TachyonMark : BaseEffect
        {
            public TachyonMark(int count) : base(0, count) { }
        }

        // 라우팅을 거치지 않는 기존 직접 피해 경로도 첫 판정 전에 같은 행동 스냅샷을 잡는다.
        private void AdditionalIncoming(Unit target, DamageContext context)
        {
            if (context?.Attacker == Caster && Direct(context))
                BeginAdditionalAttack(Caster, context.DamageTags);
        }

        internal static void BeginAdditionalAttack(Unit actor, IReadOnlyList<int> tags)
        {
            if (actor == null || tags == null || !tags.Contains(DamageTag.AdditionalAttack) ||
                tags.Contains(DamageTag.BonusDamage) || tags.Contains(DamageTag.ElementalReaction)) return;
            foreach (var code in actor.ActivePassiveCodesResolved().OfType<NewRewardCode>())
            {
                if (code.RewardId != TimeTraveler || !code.Working || Scheduler?.ExecutingUnit != actor ||
                    Scheduler.CurrentActionId < 0 || code._tachyonSpent.ContainsKey(Scheduler.CurrentActionId)) continue;
                code._tachyonSpent[Scheduler.CurrentActionId] = code._tachyon;
                code._tachyon = 0;
                code.ShowTachyon();
            }
        }

        // 재시전·해제 후 재장착으로 개전 보상을 복제하지 않는다. 라운드 종료 때만 표식을 걷는다.
        private OpeningUsed OpeningMarker()
        {
            string key = "reward_opening_" + RewardId;
            var existing = Caster.GetAllStatuses().Where(s => s.Key == key).SelectMany(s => s.Effects)
                .Select(e => e.EffectObject).OfType<OpeningUsed>().FirstOrDefault();
            if (existing != null) return existing;
            var marker = new OpeningUsed(key);
            var status = BuffStatus.Create(StatusId(1), key, CodeName, null, Caster,
                marker, category: StatusCategory.Neutral);
            status.AffectedVfxPartId = Effects.Vfx.StatusAffectedVfx.SuppressPartId;
            Caster.AddStatus(status);
            return marker;
        }

        internal static bool Direct(DamageContext context) => context != null && !context.IsDamageOverTime &&
            !context.IsSharedDamage && context.CodeType != CodeType.Effect &&
            !context.HasTag(DamageTag.PassiveAttack) && !context.HasTag(DamageTag.BonusDamage) &&
            !context.HasTag(DamageTag.ElementalReaction);

        private void NormalResolved(EventContext context)
        {
            if (!Working || !Caster.IsResolvingScheduledNormalAction || Caster.IsSummon) return;
            if (RewardId == Fusion) Caster.RecoverMana(FusionMana);
            if (RewardId == Vajra) { _speedStacks++; Caster.RefreshAttributes(); }
        }

        private void Dealt(DamageResolvedContext hit)
        {
            // 실제 사망 처리 직전의 피해 이벤트에서 치명상도 획득 기회로 센다.
            if (RewardId == SelfHarmGold && HolderWorking && hit?.Target == Caster && hit.Attacker != null &&
                hit.Attacker.IsEnemy != Caster.IsEnemy && hit.DamageDealt > 0 && Direct(hit.DamageContext))
                TryGold(SelfHarmChance, SelfHarmGoldRatio);
            if (!Working || hit?.Attacker != Caster || hit.Target == null || hit.Target.IsEnemy == Caster.IsEnemy ||
                hit.DamageDealt <= 0 || !Direct(hit.DamageContext)) return;
            var damage = hit.DamageContext;
            int action = Scheduler?.CurrentActionId ?? -1;
            if (RewardId == Gambler && damage.HasTag(DamageTag.NormalAttack) && _goldAction != action)
            {
                _goldAction = action; // 실패한 확률도 이 행동의 시도권을 소모한다.
                TryGold(GamblerChance, GamblerGoldRatio);
            }
            if (hit.Target.HpCurr <= 0 || !hit.Target.isActive) return;
            bool ultimate = damage.CodeType == CodeType.Ultimate && damage.HasTag(DamageTag.UltAttack);
            bool normal = damage.CodeType == CodeType.Normal && Caster.IsResolvingScheduledNormalAction;
            if (!(RewardId == DivineComedy && ultimate || RewardId == Guillotine && normal)) return;
            if (_debuffAction != action) { _debuffAction = action; _actionTargets.Clear(); }
            if (!_actionTargets.Add(hit.Target)) return;
            if (RewardId == DivineComedy)
            {
                UnitStatus previous = hit.Target.GetAllStatuses().FirstOrDefault(s => s.Key == HealingReductionStatus.StatusKey);
                HealingReductionStatus.Apply(hit.Target, Caster, DebuffTurns, CodeName);
                UnitStatus applied = hit.Target.GetAllStatuses().FirstOrDefault(s => s.Key == HealingReductionStatus.StatusKey);
                if (applied != null && applied != previous && applied.Caster == Caster)
                    _appliedDebuffs.Add((hit.Target, applied));
            }
            else
            {
                var status = BuffStatus.Create(StatusId(), "reward_guillotine", CodeName, Caster, hit.Target,
                    new StatModifierEffect(StatType.Defense, DefenseReduction, true), duration: DebuffTurns,
                    category: StatusCategory.Negative, description: Entry.description);
                status.AffectedVfxPartId = Effects.Vfx.StatusAffectedVfx.SuppressPartId;
                hit.Target.AddStatus(status);
                if (status.ApplicationSucceeded) _appliedDebuffs.Add((hit.Target, status));
            }
        }

        private void Taken(EventContext hit)
        {
            DamageContext damage = hit?.DmgCtx;
            Unit attacker = damage?.Attacker;
            if (!Working || attacker == null || attacker.IsEnemy == Caster.IsEnemy ||
                damage.ResolvedDamage <= 0 || !Direct(damage)) return;
            if (RewardId == Walls && _attackers.Count < WallLimit && _attackers.Add(attacker)) Caster.RefreshAttributes();
            if (RewardId != Challenge || damage.CodeType != CodeType.Ultimate || !damage.HasTag(DamageTag.UltAttack) ||
                !_spentMana.TryGetValue(attacker, out var spent) || spent.mana <= 0 ||
                spent.action != Scheduler?.CurrentActionId || !_retaliated.Add((attacker, spent.action))) return;
            int amount = Mathf.RoundToInt(Mathf.Max(Caster.StatValue(StatType.Attack),
                Caster.StatValue(StatType.SpecialAttack)) * ChallengeRatioPerMana * spent.mana);
            foreach (Unit target in CombatTargets.AliveEnemies(Caster).ToList())
                SingleAttackRewardCode.Bonus(Caster, target, amount);
        }

        private void ManaSpent(Unit actor, int amount)
        {
            if (Working && actor != null && actor.IsEnemy != Caster.IsEnemy)
                _spentMana[actor] = (Scheduler?.CurrentActionId ?? -1, amount);
        }

        private void TryGold(float chance, float ratio)
        {
            if (Caster.IsEnemy || Caster.IsSummon || _goldCount >= GoldLimit || CombatRandom.value >= chance) return;
            var game = GameManager.Instance;
            if (game?.inventoryManager == null) return;
            _goldCount++;
            game.inventoryManager.AddGold(Mathf.Max(1, Mathf.RoundToInt(game.BaseBattleGoldReward * ratio)));
        }

        private void Incoming(Unit target, DamageContext context)
        {
            if (!Working || context?.Attacker != Caster || target == null || target.IsEnemy == Caster.IsEnemy ||
                !Direct(context) || context.HasTag(DamageTag.AllTarget) || context.HasTag(DamageTag.MultiTarget) ||
                Scheduler?.ExecutingUnit != Caster || _repeatAction == Scheduler.CurrentActionId) return;
            _repeatAction = Scheduler.CurrentActionId;
            _repeatStacks = target == _previousTarget ? Mathf.Min(RepeatLimit, _repeatStacks + 1) : 0;
            _previousTarget = target;
        }

        // Attack가 Speed보다 먼저 계산되는 스탯 캐시 순서에 의존하지 않고, 갱신된 속도로 한 번 더 반영한다.
        private void AttributesChanged(Unit unit)
        {
            if (_refreshing || unit != Caster || !Working) return;
            int bonus = Mathf.FloorToInt(Caster.SpeedCurr / SpeedDivisor) * AttackPerSpeedStep;
            if (bonus == _speedAttack) return;
            _speedAttack = bonus;
            _refreshing = true;
            try { Caster.RefreshAttributes(); }
            finally { _refreshing = false; }
        }

        /// <summary>공격 대상 확정 단계에서만 사용한다. 전체·아군 대상은 그대로 반환한다.</summary>
        internal static List<Unit> RandomizeTargets(Unit attacker, List<Unit> selected, IReadOnlyList<int> tags)
        {
            if (attacker == null || tags?.Contains(DamageTag.AllTarget) == true ||
                !attacker.ActivePassiveCodesResolved().OfType<NewRewardCode>().Any(c => c.RewardId == Barbarian && c.Working) ||
                selected.Count == 0 || selected.Any(u => u.IsEnemy == attacker.IsEnemy)) return selected;
            var pool = CombatTargets.AliveEnemies(attacker).Where(u => u.isActive && u.HpCurr > 0).ToList();
            var result = new List<Unit>();
            int count = selected.Distinct().Count();
            while (result.Count < count && pool.Count > 0)
            {
                int index = CombatRandom.Range(0, pool.Count);
                result.Add(pool[index]); pool.RemoveAt(index);
            }
            return result;
        }

        private sealed class OpeningUsed : BaseEffect
        {
            private readonly string _key;
            private bool _used;
            public OpeningUsed(string key) : base(0) => _key = key;
            public bool TryUse()
            {
                if (_used) return false;
                _used = true;
                return true;
            }
            public override void OnApply() => Target.AddListener<EventContext>(UnitEventType.OnRoundEnd, End);
            public override void OnRemove() => Target?.RemoveListener<EventContext>(UnitEventType.OnRoundEnd, End);
            private void End(EventContext _) => Target.RemoveStatusByKey(_key);
        }

        private sealed class HolderEffect : BaseEffect
        {
            private readonly NewRewardCode _owner;
            public HolderEffect(NewRewardCode owner) : base(0) => _owner = owner;
            public override int TargetPriorityAdditiveModifier(Unit unit) => _owner.Working && unit == Target &&
                _owner.RewardId == Invisible && unit.HpCurr <= unit.HpMax * InvisibleHp ? -1 : 0;
            public override void OnOwnerTurn()
            {
                if (_owner.Working && _owner.RewardId == Nature)
                    Target.Heal(Mathf.RoundToInt((Target.HpMax - Target.HpCurr) * NatureHeal), Target);
            }
            public override float RoundStartActionAdjustment(Unit unit) => _owner.Working && unit == Target &&
                _owner.RewardId == Drummer && RewardT3Util.InColumn(unit, false) && _owner._opening.TryUse() ? OpeningAdvance : 0;
            public override float StatPercentModifier(Unit unit, StatType stat)
            {
                if (!_owner.Working || unit != Target) return 0;
                if (_owner.RewardId == Otherworld && stat is StatType.MaxHp or StatType.Attack or StatType.Defense or StatType.SpecialAttack or StatType.SpecialDefense)
                    return _owner._journeys * OtherworldStat;
                return _owner.RewardId == Walls && stat is StatType.Defense or StatType.SpecialDefense ? _owner._attackers.Count * WallBonus : 0;
            }
            public override float StatFlatModifier(Unit unit, StatType stat)
            {
                if (!_owner.Working || unit != Target) return 0;
                if (_owner.RewardId == Otherworld && stat == StatType.Speed) return _owner._journeys * OtherworldSpeed;
                if (_owner.RewardId == Vajra && stat == StatType.Speed) return _owner._speedStacks * SpeedPerAction;
                return _owner.RewardId == ThunderMachine && stat == StatType.Attack ? _owner._speedAttack : 0;
            }
            public override float OutgoingDamageModifier(Unit attacker, Unit target, DamageContext context)
            {
                if (!_owner.Working || attacker != Target || !Direct(context)) return 1;
                if (_owner.RewardId == TimeTraveler && context.HasTag(DamageTag.AdditionalAttack) &&
                    Scheduler?.ExecutingUnit == attacker && _owner._tachyonSpent.TryGetValue(Scheduler.CurrentActionId, out int stacks))
                    return 1 + stacks * TachyonBonus;
                return _owner.RewardId == RepeatedTarget ? 1 + _owner._repeatStacks * RepeatBonus : 1;
            }
        }
    }
}
