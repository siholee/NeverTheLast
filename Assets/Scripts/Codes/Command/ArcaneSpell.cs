using System;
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
using Element = BaseClasses.BaseEnums.UnitElement;
using Stat = BaseClasses.BaseEnums.StatType;

namespace Codes.Command
{
    public static partial class ArcaneCommands
    {
        private const int NextSpell = 32201, NextBasic = 32202;
        private static string Key(int code) => "command.skill." + code;

        // 이번 차례의 남은 명령부터 유효하다. 다음 자연 차례가 끝날 때까지 연속 명령·폭증으로 줄지 않는다.
        private static void UntilTurnEnd(UnitStatus status, int turns)
        {
            Unit owner = status.Owner;
            int lastTurn = owner.TurnCount + turns;
            void End(EventContext _)
            {
                if (owner.TurnCount >= lastTurn) owner.RemoveStatus(status);
            }
            status.Duration = turns + 1;
            status.AddEffect(new LifetimeMarkerEffect(() =>
                owner.RemoveListener<EventContext>(BaseEnums.UnitEventType.OnTurnEnd, End)));
            if (owner.TryAddStatus(status) && owner.GetStatuses().Contains(status))
                owner.AddListener<EventContext>(BaseEnums.UnitEventType.OnTurnEnd, End);
        }

        private static void Link(Unit caster, int code, string name, string text)
            => UntilTurnEnd(BuffStatus.Create(code, Key(code), name, caster, caster, new MarkerBuffEffect(),
                isBeneficial: true, description: text), 1);

        public static float BeginBasicAttack(Unit caster)
        {
            if (caster.ArcaneBranch != Battlemage || caster.ArcaneLevel < 4) return 1;
            bool empowered = caster.HasStatusKey(Key(NextBasic));
            if (empowered) caster.RemoveStatusByKey(Key(NextBasic));
            Link(caster, NextSpell, "무기 연계", "다음 아케인 공격 주문 1회의 직접 피해가 증가합니다.");
            return empowered ? 1.2f : 1;
        }

        // 한 시전에서 실제로 적용된 상태만 소유한다. 같은 기술 재시전이나 타인의 재부여로 바뀐 상태는 걷지 않는다.
        private sealed class SustainedCast
        {
            private readonly Unit _caster;
            private readonly string _key;
            private readonly bool _poison;
            private readonly Dictionary<UnitStatus, int> _active = new();
            private bool _ended;

            public SustainedCast(Unit caster, int code, int turns)
            {
                _caster = caster;
                _key = Key(code);
                _poison = code == 32049;
                Concentration.Begin(caster, _key, turns, End);
                Unit.AnyStatusChanged += Changed;
                if (_poison) ActionScheduler.AnyActionStarted += KeepPoison;
            }

            public void Add(UnitStatus status)
            {
                if (_ended) status.Owner.RemoveStatus(status);
                else _active[status] = status.AppliedActionId;
            }

            private void Changed(Unit owner, UnitStatus status, bool added)
            {
                if (!added && _active.Remove(status) && _active.Count == 0)
                    Concentration.End(_caster, _key, Concentration.EndReason.Expired);
            }

            private void KeepPoison(Unit actor, ActionScheduler.ActionKind kind, string label)
            {
                if (kind != ActionScheduler.ActionKind.Normal || actor == null) return;
                // 자연 발동은 공통 지속피해가 처리한다. 집중으로 생긴 맹독만 대상의 일반행동 수명 감소를 건너뛴다.
                foreach (var pair in _active)
                    if (pair.Key.Owner == actor && pair.Value == pair.Key.AppliedActionId)
                        pair.Key.SkipCurrentNormalCompletion = true;
            }

            private void End(Concentration.EndReason reason)
            {
                _ended = true;
                Unit.AnyStatusChanged -= Changed;
                if (_poison) ActionScheduler.AnyActionStarted -= KeepPoison;
                foreach (var pair in _active)
                {
                    var status = pair.Key;
                    if (status.Owner != null && pair.Value == status.AppliedActionId) status.Owner.RemoveStatus(status);
                }
                _active.Clear();
            }
        }

        private sealed class WeaknessField : BaseEffect
        {
            private readonly Dictionary<Unit, int> _turns = new();
            private readonly Dictionary<Unit, UnitStatus> _applied = new();
            public WeaknessField() : base(0) { }
            public override bool IsBeneficial => true;
            public override void OnApply() => ActionScheduler.AnyActionStarted += Started;

            private void Started(Unit actor, ActionScheduler.ActionKind kind, string label)
            {
                if (kind != ActionScheduler.ActionKind.Normal || actor == null || !actor.isActive ||
                    actor.IsEnemy == Caster.IsEnemy || !DirectAttack.CasterCanContinue(Caster, true) ||
                    _turns.TryGetValue(actor, out int turn) && turn == actor.TurnCount) return;
                _turns[actor] = actor.TurnCount;
                if (!DamageMitigation.RollEffectHit(Caster, actor, .75f, EffectHitScaling.Proportional)) return;
                var status = BuffStatus.Create(132069, Key(132069), "쇠약 결계", Caster, actor,
                    new StatModifierEffect(Stat.Defense, -.2f, true), 1, category: BaseEnums.StatusCategory.Negative,
                    description: "방어력이 20% 감소합니다.");
                status.SkipEffectHitRoll = true;
                if (actor.TryAddStatus(status)) _applied[actor] = status;
            }

            public override void OnRemove()
            {
                ActionScheduler.AnyActionStarted -= Started;
                foreach (var pair in _applied) if (pair.Key != null) pair.Key.RemoveStatus(pair.Value);
                _turns.Clear();
                _applied.Clear();
            }
        }

        // 수동 시전과 자동 평가가 같은 후보를 쓴다. 실제 경호·개입 판정은 공격 직전에만 한다.
        internal static bool Column(int id) => id is 32015 or 32024 or 32030 or 32031 or 32034 or 32045
            or 32112 or 32113 or 32114 or 32115 or 32123;
        internal static bool Splash(int id) => id is 32044 or 32047 or 32056 or 32063;
        private static bool Expands(int id) => Column(id) || Splash(id) || id is 32118 or 32122;
        private static bool Shocked(Unit target) => target.HasStatusKey(ActionDot.Key(ActionDotKind.Shock));
        private static bool HalfReady(Unit target) => GameManager.Instance?.ActionScheduler?.ActionProgress(target) >= .5f;

        internal static List<Unit> PreviewTargets(Unit caster, CommandActionData action, Unit primary)
            => ExpandTargets(caster, action.code, caster.SelectedCommandTargets(action, primary));

        private static List<Unit> ExpandTargets(Unit caster, int id, List<Unit> selected)
        {
            if (selected.Count == 0 || !Expands(id)) return selected;
            var center = selected[0].currentCell;
            foreach (Unit unit in CombatTargets.AliveEnemies(caster))
            {
                if (unit == selected[0] || unit.IsLegionCommander) continue;
                if (Column(id) && (center == null || unit.currentCell == null || center.xPos != unit.currentCell.xPos)) continue;
                if (id == 32122 && (center == null || unit.currentCell == null || center.xPos == unit.currentCell.xPos ||
                                   center.yPos != unit.currentCell.yPos)) continue;
                if (id == 32118 && !unit.HasAttachedElement(Element.Electro) && !Shocked(unit)) continue;
                selected.Add(unit);
                if (id == 32031) break;
            }
            return selected;
        }

        private static bool Slowed(Unit unit)
            => unit.CombatEffects().Any(e => e.StatPercentModifier(unit, Stat.Speed) < 0 ||
                                             e.StatFlatModifier(unit, Stat.Speed) < 0);

        private static int DotKinds(Unit unit)
            => unit.GetStatuses().Where(s => s.Effects.Any(e => e.EffectObject.IsDamageOverTime))
                .Select(s => s.Key).Distinct().Take(3).Count();

        private static int Hits(CommandActionData action, bool primary) => action.code == 32056 && !primary ? 1 : action.hits;

        internal static float DefenseFactor(int id) => id switch { 32014 => .75f, 32033 => .7f, 32067 => .6f, _ => 1f };

        internal static float DamageBoost(Unit caster, CommandActionData action)
        {
            float boost = 1f;
            bool own = action.element != Element.None && action.element == DirectAttack.InnateElement(caster);
            if (own && caster.ArcaneBranch == Archmage && caster.ArcaneLevel >= 4)
                boost *= caster.ArcaneLevel >= 8 ? 1.2f : 1.1f;
            if (CanOvercharge(caster, action) && caster.HasStatusKey(Key(Overcharge))) boost *= 1.6f;
            if (caster.HasStatusKey(Key(NextSpell))) boost *= caster.ArcaneLevel >= 8 ? 1.25f : 1.15f;
            return boost;
        }

        private static float Ratio(Unit caster, CommandActionData action, Unit target, bool primary, int count)
            => action.code switch
            {
                32015 when count == 1 => 1.2f,
                32022 when target.HasNegativeStatus() => 1.95f,
                32024 when count == 1 => 1.8f,
                32026 when target.HasStatusKey(ActionDot.Key(ActionDotKind.Poison)) => 1.45f,
                32029 when Slowed(target) => 2.2f,
                32031 when !primary => .7f,
                32032 when target.SpeedCurr > caster.SpeedCurr => 2.1f,
                32042 when target.HasNegativeStatus() => 3f,
                32044 when primary => 3.8f,
                32045 when !primary => .9f,
                32047 when primary => 2.9f,
                32048 when count == 1 => 4.3f,
                32051 => 3.1f + .25f * DotKinds(target),
                32052 when target.HasDamageOverTimeStatus() => 3.4f,
                32055 when target.HasAttachedElement(Element.Electro) => 2.7f,
                32056 or 32063 when !primary => 1.5f,
                32060 when Slowed(target) => 3.5f,
                32062 when GameManager.Instance.ActionScheduler.HasStartedNormalAction(target) => 3f,
                32064 when target.HasAnyCombatElement => 3.35f,
                32111 => action.ratio + .45f * Mathf.Min(3, target.GetAllStatuses().Count(s => s.CountsAsDebuff)),
                32117 when Shocked(target) => 2.65f,
                32118 when !primary => 3.15f,
                32119 when Slowed(target) => 3.5f,
                32120 when target.isControlled => 5.25f,
                32121 when HalfReady(target) => 2.35f,
                32122 when count == 1 => 4.4f,
                32124 when target.ShieldCurr > 0 => 5f,
                _ => action.ratio
            };

        // 직접 피해의 특공 환산 계수. 고유 원소·과충전 배율과 반응·지속피해는 포함하지 않는다.
        internal static float PreviewRatio(Unit caster, CommandActionData action, Unit target, bool primary, int count)
        {
            if (action.code == Spellblade) return 1f + .8f * caster.AtkCurr / Mathf.Max(1, caster.SpAtkCurr);
            float ratio = Ratio(caster, action, target, primary, count) * Hits(action, primary);
            if (action.code == 32009)
                ratio *= 1 + Mathf.Min(action.debuffDamageCap, target.GetAllStatuses().Count(s => s.CountsAsDebuff)) * action.debuffDamageBonus;
            return ratio;
        }

        private sealed class ArcaneSpell : BaseNormalCode
        {
            private readonly CommandActionData _data;
            private readonly HashSet<Unit> _hit = new();
            private int Id => _data.code;
            private bool IsAttack => _data.ratio > 0;
            private bool _begun;
            private bool _physical;
            private bool _lastHit;
            private float _boost = 1;
            private float _ratio;
            private SustainedCast _focus;

            public ArcaneSpell(NormalCodeContext context, CommandActionData data) : base(context)
            {
                _data = data;
                CatalogId = data.code;
                CodeName = data.name;
            }

            public override int AttackForm => IsAttack ? DamageTag.Spell : 0;
            public override bool CanJoinCommand => IsAttack && _data.cost == CommandCost.Free;
            public override bool HasValidTarget() => Caster != null && Caster.CommandCandidates(_data).Count > 0;

            protected override IEnumerator SkillCoroutine()
            {
                _hit.Clear();
                _begun = false;
                _physical = false;
                _boost = 1;
                _focus = null;
                if (IsAttack)
                {
                    yield return base.SkillCoroutine();
                    yield break;
                }
                bool ready = false;
                yield return WaitForCast(value => ready = value);
                if (!ready) { StopCode(); yield break; }
                AudioManager.PlayAction(Caster, SfxActionSlot.Normal, SfxCuePhase.Cast, CodeName);
                if (ApplyUtility() && DirectAttack.CasterCanContinue(Caster, false))
                {
                    AudioManager.PlayAction(Caster, SfxActionSlot.Normal, SfxCuePhase.Resolve, CodeName);
                    OnBeforeActionResolved();
                    NotifyActionResolved();
                }
                StopCode();
            }

            protected override List<Unit> SelectTarget()
            {
                var selected = Caster.CurrentCommandTargets.ToList();
                if (selected.Count == 0 && Caster.ExecutingCommand == null) return base.SelectTarget();
                return ExpandTargets(Caster, Id, selected);
            }

            protected override List<int> GetDamageTags()
            {
                var tags = base.GetDamageTags();
                if (Expands(Id) || _data.target is CommandTarget.EnemyUpTo or CommandTarget.EnemyAll)
                {
                    tags.Remove(DamageTag.SingleTarget);
                    tags.Add(Splash(Id) || _data.target == CommandTarget.EnemyAll ? DamageTag.AllTarget : DamageTag.MultiTarget);
                }
                if (Id == 32124) tags.Add(DamageTag.ShieldPenetration);
                if (!_physical) tags.Add(DamageTag.SpecialDamage);
                return tags;
            }

            private void BeginDamage()
            {
                _begun = true;
                _boost = DamageBoost(Caster, _data);
                if (CanOvercharge(Caster, _data) && Caster.HasStatusKey(Key(Overcharge)))
                    Caster.RemoveStatusByKey(Key(Overcharge));
                if (Caster.HasStatusKey(Key(NextSpell))) Caster.RemoveStatusByKey(Key(NextSpell));
            }

            protected override int BaseDamage(Unit target)
            {
                int raw = _physical ? StatDamage(0, Stat.Attack, .8f) :
                    StatDamage(0, Stat.SpecialAttack, IsCommanded || !_begun ? _data.ratio : _ratio);
                return Id == 32009 ? CommandParts.DebuffDamage(target, _data, raw) : raw;
            }

            protected override bool AppliesElementTo(Unit target) => _data.elementChance > 0 && _lastHit;

            protected override IEnumerator Deliver(Unit target)
            {
                if (!IsCommanded && !_begun) BeginDamage();
                bool primary = TargetUnits.Count > 0 && TargetUnits[0] == target;
                // 다단의 조건은 첫 타격 전에 한 번만 읽고, 부착·약화는 대상별 마지막 유효 타격에서 한 번만 처리한다.
                _ratio = Ratio(Caster, _data, target, primary, TargetUnits.Count);
                bool condition = Id == 32117 && Shocked(target) || Id == 32121 && HalfReady(target);
                int hits = Hits(_data, primary);
                bool landed = false;
                for (int i = 0; i < hits; i++)
                {
                    if (!DirectAttack.CasterCanContinue(Caster, false) || target == null || !target.isActive) break;
                    _physical = Id == Spellblade && i == 0;
                    _lastHit = i == hits - 1;
                    var context = BuildContext(target);
                    context.OutgoingDamageMultiplier *= IsCommanded ? 1 : _boost;
                    context.DefenseStatMultiplier = DefenseFactor(Id);
                    context.ToughnessReduction = _data.toughnessReduction;
                    var style = _data.element == Element.None ? ProjectileFor(target) : ProjectileFx.ElementStyle(_data.element);
                    CardMotion.Throw(Caster, target);
                    AudioManager.PlayAction(Caster, SfxActionSlot.Normal, SfxCuePhase.Projectile, CodeName);
                    yield return ProjectileFx.Fly(Caster, target, style, () =>
                    {
                        if (!DirectAttack.CasterCanContinue(Caster, false) || target == null || !target.isActive) return;
                        Hit(target, context);
                        if (!context.IsCancelled) landed = true;
                    });
                }
                if (!landed || !DirectAttack.CasterCanContinue(Caster, false)) yield break;
                _hit.Add(target);
                if (target.isActive) ApplyOnHit(target, condition);
            }

            private void ApplyOnHit(Unit target, bool condition)
            {
                CommandParts.Attach(Caster, target, _data);
                if (!target.isActive || !DirectAttack.CasterCanContinue(Caster, false)) return;
                CommandParts.ApplyHostileParts(Caster, target, _data);
                switch (Id)
                {
                    case 32012:
                        FocusDebuff(target, new OutgoingDamageMultiplierEffect(.8f));
                        break;
                    case 32023: case 32046:
                        CommandParts.Buff(Caster, target, Id, CodeName, new StatModifierEffect(Stat.Attack, -.15f, true), 2, true);
                        break;
                    case 32025: case 32030: case 32050: case 32057:
                        CommandParts.Buff(Caster, target, Id, CodeName,
                            new StatModifierEffect(Stat.Speed, Id == 32057 ? -.2f : -.15f, true), 2, true);
                        break;
                    case 32049:
                        FocusPoison(target);
                        break;
                    case 32112:
                        if (DamageMitigation.RollEffectHit(Caster, target, _data.hitChance, EffectHitScaling.Proportional))
                            ActionDot.Apply(Caster, target, ActionDotKind.Burn, inheritedHit: true);
                        break;
                    case 32115:
                        FocusDebuff(target, new ConditionalReceivingDamageMultiplierEffect(hit => hit?.IsDamageOverTime == true, 1.5f));
                        break;
                    case 32116:
                        DamageOverTimeDetonation.Detonate(target, 1, Caster);
                        break;
                    case 32117 when condition:
                        CommandParts.Buff(Caster, target, Id, CodeName, new StatModifierEffect(Stat.SpecialDefense, -.25f, true), 2, true);
                        break;
                    case 32119: case 32121 when condition:
                        Delay(target, Id == 32119 ? .35f : .25f);
                        break;
                    case 32120:
                        CommandParts.Buff(Caster, target, Id, CodeName, new StatModifierEffect(Stat.Attack, -.25f, true), 2, true);
                        break;
                }
            }

            private void Delay(Unit target, float fraction)
            {
                var scheduler = GameManager.Instance.ActionScheduler;
                if (scheduler.ActionProgress(target) <= 0f ||
                    !DamageMitigation.RollEffectHit(Caster, target, _data.hitChance, EffectHitScaling.Proportional)) return;
                var signal = CommandParts.DebuffSignal(Caster, target, Id, CodeName);
                if (target.ResistsNegativeStatus(signal)) return;
                scheduler.DelayAction(target, fraction);
                target.NotifyDebuffApplied(Caster, signal);
            }

            protected override void OnBeforeActionResolved()
            {
                if (!DirectAttack.CasterCanContinue(Caster, false)) return;
                if (Id == 32007 && Caster.ID == 1)
                    Caster.ActivePassiveCodesResolved().OfType<CommandTrait>().FirstOrDefault()?.GainCrystals(1);
                if (Id == 32028 && _hit.Count > 0)
                {
                    float power = Mathf.Min(.4f, _hit.Count * .08f);
                    foreach (var target in CommandParts.Allies(Caster).Where(u => DirectAttack.InnateElement(u) == Element.Electro))
                        Support(target, new StatModifierEffect(Stat.Attack, power, true), focus: true);
                }
                if (Id == 32114 && _hit.Count > 0)
                {
                    float advance = Mathf.Min(3, _hit.Count) * .1f;
                    foreach (var ally in CombatTargets.AliveAlliesIncludingSelf(Caster))
                        if (ally != Caster) GameManager.Instance.ActionScheduler.AdvanceAction(ally, advance);
                }
                if (_data.cost == CommandCost.SpellSlot && Caster.ArcaneBranch == Battlemage && Caster.ArcaneLevel >= 8)
                    Link(Caster, NextBasic, "주문 연계", "다음 공용 공격 1회의 직접 피해가 20% 증가합니다.");
            }

            private bool ApplyUtility()
            {
                switch (Id)
                {
                    case Recovery:
                        int count = RecoverableSlots(Caster);
                        if (count < 1) return false;
                        Caster.AddUltimateResource(-20 * count);
                        Caster.RestoreArcaneSlots(count);
                        return true;
                    case Infusion: case >= 32101 and <= 32107:
                        MartialCommands.Imbue(Caster, Id == Infusion ? DirectAttack.InnateElement(Caster) : _data.element);
                        return true;
                    case Coating:
                        MartialCommands.Coat(Caster);
                        return true;
                    case Overcharge:
                        Link(Caster, Id, CodeName, _data.description);
                        return true;
                    case 32069:
                        Support(Caster, new WeaknessField(), focus: true);
                        return true;
                }

                var allies = Caster.CurrentCommandTargets.Where(u => u != null && u.isActive && AcceptTarget(Caster, _data, u)).ToList();
                foreach (Unit target in allies)
                {
                    if (!DirectAttack.CasterCanContinue(Caster, false)) break;
                    switch (Id)
                    {
                        case 32081: Support(target, new StatModifierEffect(Stat.Attack, .2f, true)); break;
                        case 32082: Support(target, new StatModifierEffect(Stat.SpecialAttack, .2f, true)); break;
                        case 32083: Support(target, new StatModifierEffect(Stat.SpecialDefense, .3f, true)); break;
                        case 32084: Support(target, new StatModifierEffect(Stat.Defense, .3f, true)); break;
                        case 32085: Support(target, new StatModifierEffect(Stat.Speed, .25f, true)); break;
                        case 32086: Support(target, new StatModifierEffect(Stat.CritRate, .15f)); break;
                        case 32087: Support(target, new ConditionalOutgoingDamageMultiplierEffect(
                            context => context?.HasTag(DamageTag.ElementalReaction) == true, 1.25f)); break;
                        case 32088: Support(target, new ToughnessEfficiencyEffect(.25f)); break;
                        case 32089: Support(target, new ReceivingDamageMultiplierEffect(.6f), true); break;
                        case 32090: Support(target, new StatModifierEffect(Stat.Defense, .25f, true), true,
                            new StatModifierEffect(Stat.SpecialDefense, .25f, true)); break;
                        case 32091: Support(target, new StatModifierEffect(Stat.Attack, .15f, true), true,
                            new StatModifierEffect(Stat.SpecialAttack, .15f, true)); break;
                        case 32092: Support(target, new StatModifierEffect(Stat.CritDamage, .30f), true); break;
                        case 32093: Support(target, new ConditionalOutgoingDamageMultiplierEffect(DirectAttack.IsDirect, 1.25f),
                            true, new StatModifierEffect(Stat.Speed, .1f, true)); break;
                        case 32094: Support(target, new ReceivingDamageMultiplierEffect(.75f), true,
                            new StatModifierEffect(Stat.SpecialDefense, .15f, true)); break;
                        case 32095: GameManager.Instance.ActionScheduler.AdvanceAction(target, _data.advance); break;
                        case 32096: case 32097: ProtectAction(target, Id == 32096); break;
                    }
                }
                return allies.Count > 0;
            }

            // 실제 피해가 기록된 행동 ID 전체에만 적용한다. 미리 보기나 중첩된 다른 행동은 횟수를 소모하지 않는다.
            private void ProtectAction(Unit target, bool ultimate)
            {
                var scheduler = GameManager.Instance.ActionScheduler;
                int actionId = -1;
                bool Matches(DamageContext hit) => scheduler.ExecutingUnit != null &&
                    (actionId < 0 || scheduler.CurrentActionId == actionId) && DirectAttack.IsDirect(hit) &&
                    !hit.IsSharedDamage && (ultimate
                        ? hit.Attacker == target && scheduler.ExecutingUnit == target && hit.CodeType == BaseEnums.CodeType.Ultimate &&
                          scheduler.ActingKind == ActionScheduler.ActionKind.Ultimate
                        : hit.Attacker.IsEnemy != target.IsEnemy);
                BaseEffect effect = ultimate
                    ? new ConditionalOutgoingDamageMultiplierEffect(Matches, 1.65f)
                    : new ConditionalReceivingDamageMultiplierEffect(Matches, .3f);
                var status = BuffStatus.Create(Id, Key(Id), CodeName, Caster, target, effect, isBeneficial: true,
                    description: Description(_data, Caster.ArcaneBranch, Caster.ArcaneLevel));
                void Damage(DamageResolvedContext hit)
                {
                    if (actionId < 0 && (ultimate || hit.Target == target) && Matches(hit.DamageContext))
                        actionId = scheduler.CurrentActionId;
                }
                void Finished(Unit _, ActionScheduler.ActionKind __)
                {
                    if (actionId >= 0 && scheduler.CurrentActionId == actionId) target.RemoveStatus(status);
                }
                status.AddEffect(new LifetimeMarkerEffect(() =>
                {
                    Unit.AnyDamageDealt -= Damage;
                    ActionScheduler.AnyActionFinished -= Finished;
                }));
                if (!target.TryAddStatus(status) || !target.ActiveStatuses.Contains(status)) return;
                Unit.AnyDamageDealt += Damage;
                ActionScheduler.AnyActionFinished += Finished;
                Bind(status);
            }

            private void Support(Unit target, BaseEffect effect, bool focus = false, BaseEffect second = null)
            {
                var status = BuffStatus.Create(Id, Key(Id), CodeName, Caster, target, effect, isBeneficial: true,
                    description: Description(_data, Caster.ArcaneBranch, Caster.ArcaneLevel));
                if (second != null) status.AddEffect(second);
                if (!focus)
                {
                    UntilTurnEnd(status, Caster.ArcaneBranch == Priest && Caster.ArcaneLevel >= 4 ? 3 : 2);
                    return;
                }
                if (target.TryAddStatus(status)) Bind(status);
            }

            private void FocusDebuff(Unit target, BaseEffect effect)
            {
                if (!DamageMitigation.RollEffectHit(Caster, target, _data.hitChance, EffectHitScaling.Proportional)) return;
                var status = BuffStatus.Create(Id, Key(Id), CodeName, Caster, target, effect,
                    category: BaseEnums.StatusCategory.Negative, description: _data.description);
                status.SkipEffectHitRoll = true;
                if (target.TryAddStatus(status)) Bind(status);
            }

            private void FocusPoison(Unit target)
            {
                if (!DamageMitigation.RollEffectHit(Caster, target, _data.hitChance, EffectHitScaling.Proportional)) return;
                string key = ActionDot.Key(ActionDotKind.Poison);
                var before = target.GetStatuses().FirstOrDefault(s => s.Key == key);
                if (!ActionDot.Apply(Caster, target, ActionDotKind.Poison, inheritedHit: true)) return;
                var poison = target.GetStatuses().FirstOrDefault(s => s.Key == key);
                // 이미 있던 독을 갱신하면 원 소유자의 독을 가져오거나 집중 종료 시 지우지 않는다.
                if (poison != null && poison.Caster == Caster &&
                    (before != poison || Concentration.IsActive(Caster, Key(Id)))) Bind(poison);
            }

            private void Bind(UnitStatus status)
            {
                if (status.Owner == null || !status.Owner.GetStatuses().Contains(status)) return;
                if (!DirectAttack.CasterCanContinue(Caster, true))
                {
                    status.Owner.RemoveStatus(status);
                    return;
                }
                _focus ??= new SustainedCast(Caster, Id, FocusTurns(_data, Caster.ArcaneBranch, Caster.ArcaneLevel));
                _focus.Add(status);
            }
        }
    }
}
