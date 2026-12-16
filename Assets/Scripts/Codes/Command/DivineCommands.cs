using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Combat;
using Effects.Base;
using Effects.Buffs;
using Effects.Vfx;
using Entities;
using Entities.Status;
using Managers;
using UnityEngine;

namespace Codes.Command
{
    // 비용과 잔여 횟수는 Unit의 공통 명령 경로가 지불한다. 고유기에는 이 보정을 적용하지 않는다.
    public static class DivineCommands
    {
        private const int Cleanse = 33002, Shield = 33003, Prayer = 33006, Blessing = 33008,
            Smite = 33011, Oath = 33012, Sanctuary = 33013, Call = 33014, Resonance = 33015,
            Brand = 33016, Veil = 33017;
        public const int Release = 33018;

        // 실제 변신을 시작한 고유기가 유지하는 상태 키. 외형 전환·격노·소환수 취급은 제외한다.
        public const string TransformationKey = "command.divine.transformed";

        public static NormalCode Create(Unit caster, CommandActionData action)
            => new DivineAction(new NormalCodeContext { Caster = caster }, action);

        public static bool AcceptTarget(Unit caster, CommandActionData action, Unit target)
        {
            if (target == null || !target.isActive || !target.IsOnField) return false;
            if (action.excludeCaster && caster == target) return false;
            if (action.code is Cleanse or Release)
                return target.ActiveStatuses.Any(s => !s.IsBattleRule && s.CountsAsDebuff);
            if (action.code == Sanctuary)
                return target.currentCell != null && GridManager.Instance != null &&
                       target.currentCell.xPos == GridManager.Instance.GetFrontColumn(target.IsEnemy);
            return true;
        }

        public static bool CanUse(Unit caster, CommandActionData action, out string reason)
        {
            reason = "";
            if (action.code is Call or Resonance)
            {
                var bond = BondOf(caster);
                if (bond == null || !bond.HasPartner) reason = "자신의 고유 변신 또는 소환수 필요";
                else if (bond.Empowered) reason = "이미 야생 강화 중";
            }
            return reason.Length == 0;
        }

        private static bool Paladin(Unit caster, int level)
            => caster.DivineLevel >= level && caster.DivineBranch == "팔라딘";
        private static float Care(Unit caster) => caster.DivineLevel >= 8 ? 1.2f : caster.DivineLevel >= 4 ? 1.1f : 1f;
        private static bool Direct(DamageContext hit) => DirectAttack.IsDirect(hit) && !hit.IsDamageOverTime;

        private static void Heal(Unit caster, Unit target, CommandActionData action)
        {
            float bonus = !action.regeneration && Paladin(caster, 8) && target.HpCurr <= target.HpMax / 2 ? 1.2f : 1f;
            target.Heal(Mathf.RoundToInt(target.HpMax * action.healRatio * Care(caster) * bonus), caster);
        }

        private static int Purify(Unit caster, Unit target, CommandActionData action)
        {
            int amount = action.cleanseCount;
            if (action.code is Cleanse or Oath or Release && Paladin(caster, 8)) amount++;
            return amount > 0 ? target.CleanseNegativeStatuses(amount, caster) : 0;
        }

        private sealed class DivineAction : BaseNormalCode
        {
            private readonly CommandActionData _action;
            public DivineAction(NormalCodeContext context, CommandActionData action) : base(context)
            {
                _action = action;
                CatalogId = action.code;
                CodeName = action.name;
            }

            public override bool HasValidTarget() => CanUse(Caster, _action, out _) && Caster.CommandCandidates(_action).Count > 0;
            public override int AttackForm => _action.code == Smite ? (Caster.IsRangedWeapon ? DamageTag.Shot : DamageTag.Slash)
                : _action.ratio > 0 ? DamageTag.Spell : 0;
            protected override bool IsContact => _action.code == Smite && !Caster.IsRangedWeapon;
            public override bool CanJoinCommand => false; // 지휘 사격으로 휴식 제한 기술을 복제하지 않는다.
            public override int BaseShieldAmount => Mathf.RoundToInt(Caster.StatValue(BaseEnums.StatType.Defense) *
                (_action.code == Oath && Paladin(Caster, 6) ? 1.6f : _action.shieldRatio) * Care(Caster));
            protected override int BaseDamage(Unit target) => StatDamage(_action.flat, _action.stat, _action.ratio);
            protected override List<Unit> SelectTarget() => Caster.CurrentCommandTargets.ToList();
            protected override List<int> GetDamageTags()
            {
                var tags = base.GetDamageTags();
                if (_action.target == CommandTarget.EnemyAll)
                {
                    tags.Remove(DamageTag.SingleTarget);
                    tags.Add(DamageTag.AllTarget);
                }
                if (_action.specialDamage) tags.Add(DamageTag.SpecialDamage);
                return tags;
            }

            private int WeaknessTurns => _action.duration + (Caster.DivineLevel >= 7 && Caster.DivineBranch == "워락" ? 1 : 0);
            protected override void OnAttackResolved(Unit target, DamageContext context)
            {
                if (context.IsCancelled || !target.isActive) return;
                if (_action.code != Brand)
                {
                    CommandParts.ApplyHostileParts(Caster, target, _action);
                    return;
                }

                // 가하는 피해 감소의 지속만 연장한다. 공통 저주는 별도의 명중과 원래 수명을 쓴다.
                CommandParts.Buff(Caster, target, Brand, CodeName,
                    new OutgoingDamageMultiplierEffect(1 - _action.outgoingReduction), WeaknessTurns, true, _action.hitChance);
                if (_action.curse && DamageMitigation.RollEffectHit(Caster, target, _action.hitChance, EffectHitScaling.Proportional))
                    ActionDot.Apply(Caster, target, ActionDotKind.Curse, _action.duration, inheritedHit: true);
            }

            protected override IEnumerator SkillCoroutine()
            {
                if (AttackForm != 0)
                {
                    yield return base.SkillCoroutine();
                    yield break;
                }

                bool ready = false;
                yield return WaitForCast(ok => ready = ok);
                if (!ready || !DirectAttack.CasterCanContinue(Caster, true)) { StopCode(); yield break; }
                var targets = Caster.CurrentCommandTargets.Where(t => AcceptTarget(Caster, _action, t)).ToList();
                if (targets.Count == 0) { StopCode(); yield break; }
                AudioManager.PlayAction(Caster, SfxActionSlot.Normal, SfxCuePhase.Cast, CodeName);
                if (_action.code == Veil)
                {
                    // 피격 순서나 방금 건 취약 때문에 다른 약화의 발동 조건이 바뀌지 않는다.
                    var weakened = targets.Where(t => t.HasNegativeStatus()).ToHashSet();
                    yield return DirectAttack.HitEach("tsukuyomi.normal", Caster, targets, target =>
                    {
                        if (target.IsUntargetable) return;
                        float bonus = Caster.DivineLevel >= 8 ? .30f : _action.damageBonus;
                        CommandParts.Buff(Caster, target, Veil, CodeName,
                            new ReceivingDamageMultiplierEffect(1 + bonus), WeaknessTurns, true, _action.hitChance);
                        if (weakened.Contains(target))
                            CommandParts.Buff(Caster, target, Veil + 300000, CodeName,
                                new StatModifierEffect(BaseEnums.StatType.SpecialDefense, -_action.specialDefenseReduction, true),
                                WeaknessTurns, true, _action.hitChance);
                    }, stopOnControl: true);
                }
                else if (_action.code is Call or Resonance)
                {
                    BondOf(Caster)?.Empower(_action);
                }
                else if (_action.code == Oath) ApplyOath(targets[0]);
                else
                {
                    var focus = _action.code is Shield or Prayer or Blessing or Sanctuary ? new Focus(Caster, _action) : null;
                    foreach (var target in targets)
                    {
                        if (!DirectAttack.CasterCanContinue(Caster, true)) break;
                        if (target == null || !target.isActive) continue;
                        if (_action.code == Release && Purify(Caster, target, _action) == 0) continue;
                        if (_action.healRatio > 0 && !_action.regeneration) Heal(Caster, target, _action);
                        if (_action.code != Release) Purify(Caster, target, _action);
                        if (_action.advance > 0) GameManager.Instance?.ActionScheduler?.AdvanceAction(target, _action.advance);
                        focus?.Apply(target, BaseShieldAmount);
                    }
                    focus?.Complete();
                }
                if (DirectAttack.CasterCanContinue(Caster, true))
                {
                    AudioManager.PlayAction(Caster, SfxActionSlot.Normal, SfxCuePhase.Resolve, CodeName);
                    NotifyActionResolved();
                }
                StopCode();
            }

            private void ApplyOath(Unit ally)
            {
                string key = "command.skill." + Oath;
                string shieldKey = key + "." + Caster.GetEntityId();
                int amount = BaseShieldAmount;
                Caster.RemoveStatusByKey(key);
                var stance = BuffStatus.Create(Oath, key, CodeName, Caster, Caster,
                    new OathPriority(_action.priority), _action.duration, isBeneficial: true);
                void Died(EventContext _) => Caster.RemoveStatus(stance);
                stance.AddEffect(new LifetimeMarkerEffect(() =>
                {
                    Caster?.RemoveListener<EventContext>(BaseEnums.UnitEventType.OnDeath, Died);
                    Caster?.RemoveStatusByKey(shieldKey);
                    ally?.RemoveStatusByKey(shieldKey);
                }));
                if (!Caster.TryAddStatus(stance)) return;
                Caster.AddListener<EventContext>(BaseEnums.UnitEventType.OnDeath, Died);
                Caster.RefreshTimedShield(shieldKey, CodeName, amount, -1, Caster);
                ally.RefreshTimedShield(shieldKey, CodeName, amount, -1, Caster);
                Purify(Caster, ally, _action);
            }
        }

        private sealed class OathPriority : BaseEffect
        {
            private readonly int _priority;
            public OathPriority(int priority) : base(0) => _priority = priority;
            public override int TargetPriorityAdditiveModifier(Unit unit)
            {
                int taunt = 0;
                foreach (var effect in unit.CombatEffects().OfType<TargetPriorityModifierEffect>())
                    taunt = Mathf.Max(taunt, effect.TargetPriorityAdditiveModifier(unit));
                return Mathf.Max(0, _priority - taunt);
            }
        }

        private sealed class Regeneration : BaseEffect
        {
            private readonly CommandActionData _action;
            private int _ticks;
            public Regeneration(CommandActionData action) : base(0) => _action = action;
            public override bool IsBeneficial => true;
            public override void OnOwnerTurn()
            {
                if (!DirectAttack.CasterCanContinue(Caster, true) || !Target.isActive || _ticks >= _action.limit) return;
                _ticks++;
                Heal(Caster, Target, _action);
            }
        }

        // 집중은 시전자에게 하나만 열고, 실제로 붙은 대상별 인스턴스만 회수한다.
        private sealed class Focus
        {
            private readonly Unit _caster;
            private readonly CommandActionData _action;
            private readonly string _key;
            private readonly List<UnitStatus> _active = new();
            private bool _applying = true, _ended;

            public Focus(Unit caster, CommandActionData action)
            {
                _caster = caster;
                _action = action;
                _key = "command.skill." + action.code;
                Concentration.Begin(caster, _key, action.duration, End);
            }

            public void Apply(Unit target, int shield)
            {
                if (_ended || !target.isActive) return;
                string key = _key + "." + _caster.GetEntityId();
                UnitStatus status;
                if (_action.code == Shield)
                {
                    target.RefreshTimedShield(key, _action.name, shield, -1, _caster);
                    status = target.ActiveStatuses.FirstOrDefault(s => s.Key == key);
                    if (status == null) return;
                    GeoFx.StoneShield(target, composedSkillKey: "sei.genesis");
                }
                else
                {
                    BaseEffect effect = _action.code switch
                    {
                        Prayer => new Regeneration(_action),
                        Blessing => new StatModifierEffect(BaseEnums.StatType.CritRate, _action.critBonus),
                        _ => new ConditionalReceivingDamageMultiplierEffect(Direct, 1 - _action.damageReduction)
                    };
                    status = BuffStatus.Create(_action.code, key, _action.name, _caster, target, effect, isBeneficial: true);
                    if (!target.TryAddStatus(status)) return;
                }
                if (_ended) { target.RemoveStatus(status); return; }
                _active.Add(status);
                void Died(EventContext _) => target.RemoveStatus(status);
                target.AddListener<EventContext>(BaseEnums.UnitEventType.OnDeath, Died);
                status.AddEffect(new LifetimeMarkerEffect(() =>
                {
                    target.RemoveListener<EventContext>(BaseEnums.UnitEventType.OnDeath, Died);
                    _active.Remove(status);
                    if (!_applying) CloseIfEmpty();
                }));
            }

            public void Complete() { _applying = false; CloseIfEmpty(); }
            private void CloseIfEmpty()
            {
                if (!_ended && _active.Count == 0) Concentration.End(_caster, _key, Concentration.EndReason.Expired);
            }
            private void End(Concentration.EndReason _)
            {
                _ended = true;
                foreach (var status in _active.ToArray()) status.Owner?.RemoveStatus(status);
                _active.Clear();
            }
        }

        // 고유 특성이 개전 소환수를 만들기 전에 불러야 외부 소환을 구별할 수 있다.
        private const string BondKey = "command.divine.bond";
        public static void BeginBattle(Unit caster)
        {
            if (caster == null || !caster.IsOnField || caster.DivineLevel < 3 || caster.DivineBranch != "드루이드" ||
                caster.HasStatusKey(BondKey)) return;
            var bond = BuffStatus.Create(133014, BondKey, "야생의 유대", caster, caster,
                new WildBond(), category: BaseEnums.StatusCategory.Neutral);
            bond.IsBattleRule = true;
            caster.AddStatus(bond);
        }

        private static WildBond BondOf(Unit caster) => caster.CombatEffects().OfType<WildBond>().FirstOrDefault();

        private sealed class WildBond : BaseEffect
        {
            private const string GuardKey = BondKey + ".guard";
            private const string PowerKey = BondKey + ".power";
            private readonly HashSet<Unit> _summons = new();
            private readonly HashSet<Unit> _selected = new();
            private readonly HashSet<int> _actions = new();
            private CommandActionData _power;
            private UnitStatus _marker;
            private int _expires, _left;
            public WildBond() : base(0) { }

            private bool InForm => Caster.HasStatusKey(TransformationKey);
            public bool HasPartner => InForm || _summons.Any(u => u != null && u.IsOnField);
            public bool Empowered => _power != null;

            public override void OnApply()
            {
                Summons.AnySummonCreated += Created;
                Unit.AnyUnitDied += Died;
                Unit.AnyStatusChanged += Changed;
                Unit.AnyDamageDealt += Damaged;
                Unit.AnyHealed += Healed;
                Unit.AnyShieldGranted += Shielded;
                ActionScheduler.AnyActionFinished += Finished;
                Caster.AddListener<EventContext>(BaseEnums.UnitEventType.OnTurnEnd, TurnEnded);
                Caster.AddListener<EventContext>(BaseEnums.UnitEventType.OnDeath, OwnerDied);
            }

            public override void OnRemove()
            {
                Summons.AnySummonCreated -= Created;
                Unit.AnyUnitDied -= Died;
                Unit.AnyStatusChanged -= Changed;
                Unit.AnyDamageDealt -= Damaged;
                Unit.AnyHealed -= Healed;
                Unit.AnyShieldGranted -= Shielded;
                ActionScheduler.AnyActionFinished -= Finished;
                Caster.RemoveListener<EventContext>(BaseEnums.UnitEventType.OnTurnEnd, TurnEnded);
                Caster.RemoveListener<EventContext>(BaseEnums.UnitEventType.OnDeath, OwnerDied);
                EndPower();
                foreach (var summon in _summons.ToArray())
                    if (summon != null) summon.RemoveBattleRuleStatus(GuardKey);
                _summons.Clear();
            }

            private void OwnerDied(EventContext _) => Caster.RemoveBattleRuleStatus(BondKey);
            private void Created(Unit owner, Unit summon, SummonSource source, object tag)
            {
                if (owner != Caster || source != SummonSource.Own || summon == null || summon.SummonOwner != owner ||
                    !_summons.Add(summon)) return;
                var guard = BuffStatus.Create(133015, GuardKey, "야생의 유대", owner, summon,
                    new SummonGuard(this), category: BaseEnums.StatusCategory.Neutral);
                guard.IsBattleRule = true;
                summon.AddStatus(guard);
            }

            private void Died(Unit unit, Unit attacker)
            {
                if (!_summons.Remove(unit)) return;
                unit.RemoveBattleRuleStatus(GuardKey);
                if (_selected.Remove(unit) && _selected.Count == 0) EndPower();
            }

            private void Changed(Unit owner, UnitStatus status, bool added)
            {
                if (owner == Caster && !added && status.Key == TransformationKey && _selected.Contains(Caster))
                    EndPower();
            }

            public void Empower(CommandActionData action)
            {
                if (Empowered || !HasPartner) return;
                if (InForm) _selected.Add(Caster);
                else _selected.UnionWith(_summons.Where(s => s != null && s.IsOnField));
                _power = action;
                _expires = Caster.TurnCount + action.duration;
                _left = action.limit + (action.code == Resonance && Caster.DivineLevel >= 7 ? 1 : 0);
                _marker = BuffStatus.Create(action.code, PowerKey, action.name, Caster, Caster,
                    new LifetimeMarkerEffect(ClearPower), isBeneficial: true);
                _marker.DisplayStackCount = _left;
                if (!Caster.TryAddStatus(_marker)) ClearPower();
            }

            private void TurnEnded(EventContext _)
            {
                if (Empowered && Caster.TurnCount >= _expires) EndPower();
            }

            private void EndPower()
            {
                if (_marker != null) Caster.RemoveStatus(_marker);
                ClearPower();
            }

            private void ClearPower()
            {
                _marker = null;
                _power = null;
                _actions.Clear();
                _selected.Clear();
            }

            private bool Eligible(Unit actor)
                => actor != null && actor.IsOnField && (actor == Caster ? InForm : _summons.Contains(actor));

            private static ActionScheduler Scheduler => GameManager.Instance?.ActionScheduler;
            private bool Amplified(Unit actor) => Empowered && _selected.Contains(actor) &&
                Scheduler?.ExecutingUnit != null && (_left > 0 || _actions.Contains(Scheduler.CurrentActionId));

            // 배율 조회는 예측 피해에도 쓰인다. 실효 이벤트가 난 행동만 소모하고, 마지막 행동은 끝까지 강화한다.
            private void Spend(Unit actor)
            {
                if (Amplified(actor) && _actions.Add(Scheduler.CurrentActionId))
                    _marker.DisplayStackCount = --_left;
            }
            private void Finished(Unit actor, ActionScheduler.ActionKind kind)
            {
                if (Empowered && Scheduler != null && _actions.Remove(Scheduler.CurrentActionId) &&
                    _left == 0 && _actions.Count == 0) EndPower();
            }

            private Unit AttackingActor(DamageContext hit)
            {
                if (!Direct(hit) || hit.Attacker != Caster || hit.IsSummonOverflow || hit.IsSharedDamage) return null;
                if (hit.SummonActor != null) return hit.SummonActor;
                return hit.HasTag(DamageTag.SummonAttack) ? null : Caster;
            }

            private void Damaged(DamageResolvedContext result)
            {
                if (Empowered && result.Attacker == Caster) Spend(AttackingActor(result.DamageContext));
            }

            public override float OutgoingDamageModifier(Unit attacker, Unit target, DamageContext context)
            {
                Unit actor = AttackingActor(context);
                if (!Eligible(actor)) return 1f;
                float bonus = Caster.DivineLevel >= 8 ? .35f : .20f;
                return 1f + bonus + (Amplified(actor) ? _power.damageBonus : 0);
            }

            // 서기관은 주인 명의로 치유한다. 실제 시전 중인 고유기만 세고 주기 회복이나 클래스 치유는 제외한다.
            private Unit SupportActor(Unit source)
            {
                Unit actor = Scheduler?.ExecutingUnit;
                if (source != Caster || actor == null || !actor.isCasting || !Eligible(actor)) return null;
                if (Scheduler.ActingKind is not (ActionScheduler.ActionKind.Normal or ActionScheduler.ActionKind.Ultimate))
                    return null;
                return actor.ExecutingCommand?.code is >= 33001 and < 34000 ? null : actor;
            }

            private float SupportFactor(Unit source)
                => Empowered && Amplified(SupportActor(source)) ? 1 + _power.statBonus : 1;
            private void Healed(Unit target, Unit source, int effective, int overflow)
            {
                if (Empowered && source == Caster) Spend(SupportActor(source));
            }
            private void Shielded(Unit target, Unit source, int amount)
            {
                if (Empowered && source == Caster) Spend(SupportActor(source));
            }
            public override float OutgoingHealingMultiplierModifier(Unit source, Unit target) => SupportFactor(source);
            public override float OutgoingShieldMultiplierModifier(Unit source, Unit target) => SupportFactor(source);

            public override float ReceivingDamageModifier(Unit unit, DamageContext context)
            {
                if (!Eligible(unit)) return 1f;
                float factor = Caster.DivineLevel >= 4 ? .85f : 1f;
                if (Empowered && _selected.Contains(unit) && Direct(context)) factor *= 1f - _power.damageReduction;
                return factor;
            }

            private sealed class SummonGuard : BaseEffect
            {
                private readonly WildBond _bond;
                public SummonGuard(WildBond bond) : base(0) => _bond = bond;
                public override float ReceivingDamageModifier(Unit unit, DamageContext context)
                    => _bond.ReceivingDamageModifier(unit, context);
            }
        }
    }
}
