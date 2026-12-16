using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Combat;
using Effects.Buffs;
using Effects.Negative;
using Effects.Vfx;
using Entities;
using Entities.Status;
using Managers;
using UnityEngine;
using Element = BaseClasses.BaseEnums.UnitElement;

namespace Entities
{
    public partial class Unit
    {
        // 전투마다 비운다. 휴식 충전은 Unit.Commands가 별도로 보존한다.
        internal Codes.Command.MartialCommands.Battle MartialBattle;
    }
}

namespace Codes.Command
{
    public static class MartialCommands
    {
        public const int Basic = 31000, Block = 31001, Meditate = 31002, Ready = 31003, Sweep = 31004,
            Smite = 31005, Ambush = 31006, Rend = 31007, Poison = 31008, Charge = 31009, Surge = 31010,
            ElementSmite = 31011, Wind = 31012, Expose = 31013, Taunt = 31014, Rage = 31015, Cover = 31016,
            Intimidate = 31017, Pierce = 31018, Flurry = 31019, Echo = 31020, AreaSmite = 31021,
            Press = 31022, Retaliate = 31023, Pursuit = 31024;

        private const string WeaponKey = "martial.weapon", MagicKey = "martial.magic",
            RageKey = "martial.rage", CoverKey = "martial.cover", TauntKey = "martial.taunt";

        internal sealed class Battle
        {
            internal int UsedSmites, UsedRage, PreparedTurn = -1, RageStart, PriorHits;
            internal bool UsedAmbush, UsedCharge;
            internal int LastSmite = -1, CurrentIndex = -1;
            internal readonly Dictionary<int, TurnCooldown> Cooldowns = new();
            internal readonly HashSet<int> Hits = new();
            internal readonly HashSet<Unit> SmiteTargets = new();
            internal Element Imbued;
            internal int MagicCoats;
        }

        private static Battle State(Unit owner) => owner.MartialBattle ??= new Battle();

        public static NormalCode Create(Unit caster, CommandActionData action)
            => new ActionCode(caster, action);

        public static void Reset(Unit caster) => caster.MartialBattle = null;

        public static void BeginTurn(Unit caster)
        {
            // 막기는 차례 시작 피해보다 먼저 끝난다.
            if (caster.HasStatusKey("command.skill." + Block)) caster.RemoveStatusByKey("command.skill." + Block);
            if (caster.MartialBattle is { } state)
            {
                state.PriorHits = caster.TurnCount <= 1 ? 0 : state.Hits.Count;
                state.Hits.Clear();
                state.LastSmite = state.CurrentIndex = -1;
                state.SmiteTargets.Clear();
            }
            if (caster.ID == 160 && !caster.IsEnemy)
                foreach (var trait in caster.ActivePassiveCodesResolved().OfType<CommandTrait>())
                    trait.StartNaturalTurn();
        }

        // 다단 피격과 보호막 피해를 실제 적 행동 ID로 묶는다.
        public static void RecordHit(DamageResolvedContext hit)
        {
            var owner = hit.Target;
            if (owner == null || owner.MartialLevel < 5 || owner.MartialBranch != "가디언" ||
                hit.DamageDealt <= 0 || hit.Attacker == null || hit.Attacker.IsEnemy == owner.IsEnemy ||
                hit.DamageContext.IsSharedDamage || hit.DamageContext.IsDamageOverTime ||
                !DirectAttack.IsDirect(hit.DamageContext)) return;
            var scheduler = GameManager.Instance?.ActionScheduler;
            if (scheduler?.ExecutingUnit == null || scheduler.ExecutingUnit.IsEnemy == owner.IsEnemy) return;
            var hits = State(owner).Hits;
            if (hits.Count < 3) hits.Add(scheduler.CurrentActionId);
        }

        public static bool IsSmite(int code) => code is Smite or ElementSmite or AreaSmite;
        public static int MaxSmites(Unit caster)
        {
            int level = caster.MartialLevel;
            if (level <= 0) return 0;
            if (level == 1) return 1;
            return caster.MartialBranch == "나이트" && level >= 4 ? 3 + Mathf.Max(0, level - 5) : 2;
        }

        public static int Remaining(Unit caster, CommandActionData action)
        {
            var state = caster.MartialBattle;
            if (IsSmite(action.code)) return Mathf.Max(0, MaxSmites(caster) - (state?.UsedSmites ?? 0));
            return action.code switch
            {
                Ambush => state?.UsedAmbush == true || caster.TurnCount > 1 ? 0 : 1,
                Charge => state?.UsedCharge == true ? 0 : 1,
                Rage => Mathf.Max(0, action.charges - (state?.UsedRage ?? 0)),
                _ => -1
            };
        }

        public static int Cooldown(Unit caster, CommandActionData action)
            => caster.MartialBattle is { } state && state.Cooldowns.TryGetValue(action.code, out var cd) ?
                cd.Remaining(caster) : 0;

        private static int CooldownTurns(int code) => code switch
        {
            Cover => 2,
            Sweep or Rend or Expose or Taunt or Intimidate or Pierce or Flurry or Echo or AreaSmite or Press or Retaliate or Pursuit => 3,
            _ => 0
        };

        public static bool CanUse(Unit caster, CommandActionData action, out string reason)
        {
            reason = "";
            int id = action.code;
            if (id == Meditate && caster.UltimateResourceType != BaseEnums.UltimateResourceType.Mana) reason = "마나 미사용";
            else if (id == Meditate && caster.ManaCurr >= caster.ManaMax) reason = "마나 가득 참";
            else if (id == Ready && caster.ClassCommandIndex != 0) reason = "첫 명령에만 사용";
            else if (id == Ready && caster.MartialBattle?.PreparedTurn >= caster.TurnCount) reason = "연속 준비 불가";
            else if (id == Ambush && caster.TurnCount > 1) reason = "첫 차례에만 사용";
            else if (id == Rage && caster.HasStatusKey(RageKey)) reason = "격노 유지 중";
            else if (id == Echo && !AfterSmite(caster)) reason = "직전 명령에 강타 적중 필요";
            else if (Remaining(caster, action) == 0) reason = IsSmite(id) ? "강타 소진" : "전투 횟수 소진";
            else if (Cooldown(caster, action) > 0) reason = $"재사용 대기 {Cooldown(caster, action)}턴";
            return reason.Length == 0;
        }

        public static bool AcceptTarget(Unit caster, CommandActionData action, Unit target)
        {
            if (target == null || !target.isActive) return false;
            return action.code != Echo || AfterSmite(caster) && State(caster).SmiteTargets.Contains(target);
        }

        private static bool AfterSmite(Unit caster)
        {
            if (caster.MartialBattle is not { LastSmite: >= 0 } state) return false;
            // 실행 직전 검증과 실제 타격 사이에 스케줄러가 남은 횟수를 먼저 줄일 수 있다.
            int index = caster.isCasting && caster.ExecutingCommand?.code == Echo ?
                state.CurrentIndex : caster.ClassCommandIndex;
            return state.LastSmite + 1 == index && state.SmiteTargets.Count > 0;
        }

        // 스케줄러에서 명령을 확정할 때만 호출한다. 일반행동·시전·자원 배분을 열지 않는다.
        public static void Prepare(Unit caster) => State(caster).PreparedTurn = caster.TurnCount + 1;
        public static bool HasCoating(Unit caster) => caster.HasStatusKey(WeaponKey);
        public static bool HasMagicCoating(Unit caster) => caster.HasStatusKey(MagicKey);

        public static void Imbue(Unit caster, Element element)
        {
            State(caster).Imbued = element;
            WeaponStatus(caster, WeaponKey, element == Element.None ? "독 바르기" : "원소 부여");
        }

        public static void Coat(Unit caster)
        {
            State(caster).MagicCoats = 2;
            WeaponStatus(caster, MagicKey, "마력 코팅");
        }

        // 시전 차례의 나머지 명령과 그 뒤 세 자연 차례에 적용한다.
        private static void WeaponStatus(Unit caster, string key, string name)
        {
            int expiry = caster.TurnCount + 3;
            void End(EventContext _)
            {
                if (caster.TurnCount >= expiry) caster.RemoveStatusByKey(key);
            }
            var lifetime = new LifetimeMarkerEffect(() =>
                caster.RemoveListener<EventContext>(BaseEnums.UnitEventType.OnTurnEnd, End));
            var status = BuffStatus.Create(key == WeaponKey ? 131008 : 131009, key, name, caster, caster,
                lifetime, duration: 4, isBeneficial: true);
            if (caster.TryAddStatus(status) && caster.ActiveStatuses.Contains(status))
                caster.AddListener<EventContext>(BaseEnums.UnitEventType.OnTurnEnd, End);
        }

        private static void Protect(Unit caster, Unit target)
        {
            void End(EventContext _) => target.RemoveStatusByKey(CoverKey);
            var marker = new LifetimeMarkerEffect(() =>
            {
                caster.RemoveListener<EventContext>(BaseEnums.UnitEventType.OnTurnStart, End);
                caster.RemoveListener<EventContext>(BaseEnums.UnitEventType.OnDeath, End);
            });
            var status = BuffStatus.Create(Cover, CoverKey, "엄호", caster, target, marker, isBeneficial: true);
            if (!target.TryAddStatus(status) || !target.ActiveStatuses.Contains(status)) return;
            caster.AddListener<EventContext>(BaseEnums.UnitEventType.OnTurnStart, End);
            caster.AddListener<EventContext>(BaseEnums.UnitEventType.OnDeath, End);
        }

        internal static bool TryCover(AttackTargetRoutingContext context, Unit target, out Unit guardian)
        {
            guardian = null;
            if (!target.HasStatusKey(CoverKey) || context.Attacker.IsEnemy == target.IsEnemy ||
                context.DamageTags == null || !context.DamageTags.Contains(DamageTag.SingleTarget) ||
                context.DamageTags.Contains(DamageTag.AllTarget) || context.DamageTags.Contains(DamageTag.MultiTarget))
                return false;
            var status = target.ActiveStatuses.FirstOrDefault(s => s.Key == CoverKey);
            var owner = status?.Caster;
            if (owner == null || !owner.IsOnField || !owner.isActive || owner.IsLegionCommander || owner == target) return false;
            guardian = owner;
            target.RemoveStatus(status);
            int action = context.ActionId;
            var key = "martial.cover.hit." + action;
            void Finish(Unit _, ActionScheduler.ActionKind __)
            {
                if (GameManager.Instance?.ActionScheduler?.CurrentActionId == action) owner.RemoveStatusByKey(key);
            }
            float reduction = owner.CommandData(Cover)?.damageReduction ?? .5f;
            var mitigation = new ConditionalReceivingDamageMultiplierEffect(hit => DirectAttack.IsDirect(hit) &&
                GameManager.Instance?.ActionScheduler?.CurrentActionId == action, 1f - reduction);
            var shield = BuffStatus.Create(131016, key, "엄호", owner, owner, mitigation, 1, isBeneficial: true);
            shield.AddEffect(new LifetimeMarkerEffect(() => ActionScheduler.AnyActionFinished -= Finish));
            if (owner.TryAddStatus(shield) && owner.ActiveStatuses.Contains(shield)) ActionScheduler.AnyActionFinished += Finish;
            return true;
        }

        private sealed class ActionCode : BaseNormalCode
        {
            private readonly CommandActionData _data;
            private readonly Dictionary<Unit, Element[]> _attached = new();
            private readonly Dictionary<Unit, int> _extra = new();
            private readonly HashSet<Unit> _hit = new();
            private DamageOverTimeDetonation.Entry _wound;
            private float _power, _accuracy;
            private int _healthBonus, _magicBonus;
            private bool _poison;
            private Element _element;
            private bool Attack => _data.target is CommandTarget.EnemySingle or CommandTarget.EnemyAll;
            public override int AttackForm => !Attack ? 0 : IsContact ? DamageTag.Slash : DamageTag.Shot;
            protected override bool IsContact => !Caster.IsRangedWeapon;

            internal ActionCode(Unit caster, CommandActionData action) : base(new NormalCodeContext { Caster = caster })
            {
                _data = action;
                CatalogId = action.code;
                CodeName = action.name;
            }

            public override bool HasValidTarget() => Caster != null && Caster.CommandCandidates(_data).Count > 0;
            protected override List<Unit> SelectTarget() => Caster.CurrentCommandTargets.ToList();
            protected override List<int> GetDamageTags()
            {
                var tags = base.GetDamageTags();
                if (_data.target == CommandTarget.EnemyAll)
                {
                    tags.Remove(DamageTag.SingleTarget);
                    tags.Add(DamageTag.AllTarget);
                }
                return tags;
            }

            public override void CastCode()
            {
                var state = State(Caster);
                state.CurrentIndex = Caster.ClassCommandIndex;
                int id = _data.code, duration = CooldownTurns(id);
                if (duration > 0)
                {
                    if (!state.Cooldowns.TryGetValue(id, out var cd))
                        state.Cooldowns[id] = cd = new TurnCooldown(duration);
                    cd.Use(Caster);
                }
                if (IsSmite(id))
                {
                    state.UsedSmites++;
                    state.LastSmite = state.CurrentIndex;
                    state.SmiteTargets.Clear();
                }
                if (id == Ambush) state.UsedAmbush = true;
                if (id == Charge) state.UsedCharge = true;
                if (id == Rage) state.UsedRage++;
                if (Attack) StartAttack(state);
                base.CastCode();
            }

            private void StartAttack(Battle state)
            {
                _hit.Clear();
                _extra.Clear();
                _attached.Clear();
                _healthBonus = Caster.ID == 81 ? CommandTrait.PaySurtr(Caster) : 0;
                _accuracy = _power = 1f;
                _magicBonus = 0;
                if (_data.code == Basic)
                {
                    _power = ArcaneCommands.BeginBasicAttack(Caster);
                    if (HasMagicCoating(Caster) && state.MagicCoats > 0)
                    {
                        _magicBonus = Mathf.RoundToInt(Caster.SpAtkCurr * (Caster.ArcaneLevel >= 7 ? .8f : .6f));
                        if (--state.MagicCoats == 0) Caster.RemoveStatusByKey(MagicKey);
                    }
                }
                else if (state.PreparedTurn == Caster.TurnCount)
                {
                    _power += Caster.CommandData(Ready)?.damageBonus ?? 1.1f;
                    state.PreparedTurn = -1;
                }
                if (Caster.HasStatusKey(RageKey) && Caster.TurnCount >= state.RageStart)
                {
                    _power *= 1 + (Caster.CommandData(Rage)?.damageBonus ?? .6f);
                    _accuracy = 1f - .1f * Mathf.Clamp(Caster.TurnCount - state.RageStart, 0, 2);
                }
                if (_data.code == Charge) _power *= 1 + Mathf.Min(_data.cap, Caster.SpeedCurr * _data.damageBonus);
                bool weapon = HasCoating(Caster);
                _poison = weapon && state.Imbued == Element.None;
                _element = _data.code is ElementSmite or AreaSmite ? DirectAttack.InnateElement(Caster) :
                    weapon ? state.Imbued : Element.None;
            }

            protected override int BaseDamage(Unit target)
            {
                float ratio = _data.ratio;
                if (_data.code == Retaliate) ratio = Mathf.Min(_data.cap, ratio + State(Caster).PriorHits * _data.damageBonus);
                return StatDamage(0, _data.stat, ratio);
            }

            protected override IEnumerator SkillCoroutine()
            {
                if (Attack)
                {
                    yield return base.SkillCoroutine();
                    yield break;
                }
                bool ready = false;
                yield return WaitForCast(ok => ready = ok);
                if (!ready || !DirectAttack.CasterCanContinue(Caster, true)) { StopCode(); yield break; }
                AudioManager.PlayAction(Caster, SfxActionSlot.Normal, SfxCuePhase.Cast, CodeName);
                switch (_data.code)
                {
                    case Block:
                        CommandParts.Buff(Caster, Caster, Block, CodeName,
                            new ReceivingDamageMultiplierEffect(1 - _data.damageReduction), _data.duration);
                        break;
                    case Meditate:
                        Caster.AddUltimateResource(Mathf.Min(Caster.ManaMax - Caster.ManaCurr, Mathf.RoundToInt(_data.manaRecovery)));
                        break;
                    case Poison:
                        Imbue(Caster, Element.None);
                        break;
                    case Wind:
                        Caster.Heal(Mathf.RoundToInt(Caster.HpMax * _data.healRatio), Caster);
                        break;
                    case Taunt:
                        Caster.RemoveStatusByKey(RageKey);
                        var wall = BuffStatus.Create(Taunt, TauntKey, CodeName, Caster, Caster,
                            new TargetPriorityModifierEffect(_data.priority), _data.duration,
                            isBeneficial: true, description: _data.description);
                        wall.AddEffect(new ConditionalReceivingDamageMultiplierEffect(DirectAttack.IsDirect, 1 - _data.damageReduction));
                        Caster.AddStatus(wall);
                        break;
                    case Rage:
                        Caster.RemoveStatusByKey(TauntKey);
                        State(Caster).RageStart = Caster.TurnCount + 1;
                        Caster.AddStatus(BuffStatus.Create(Rage, RageKey, CodeName, Caster, Caster,
                            new MarkerBuffEffect(), _data.duration + 1, isBeneficial: true, description: _data.description));
                        break;
                    case Cover:
                        var ally = Caster.CurrentCommandTargets.FirstOrDefault();
                        if (ally == null || !ally.IsOnField || ally == Caster) { StopCode(); yield break; }
                        Protect(Caster, ally);
                        break;
                    default:
                        // 준비와 폭증은 스케줄러가 자체 처리한다.
                        StopCode();
                        yield break;
                }
                AudioManager.PlayAction(Caster, SfxActionSlot.Normal, SfxCuePhase.Resolve, CodeName);
                NotifyActionResolved();
                StopCode();
            }

            // 경호·선제 개입이 모두 끝난 뒤 전체 대상의 부착을 함께 기록한다.
            private void Snapshot()
            {
                var targets = TargetUnits.Where(t => t != null && t.isActive).Distinct().ToList();
                for (int i = 0; i < targets.Count; ++i)
                {
                    var target = targets[i];
                    _attached[target] = _element == Element.None ? System.Array.Empty<Element>() : target.AttachedElements.ToArray();
                    _extra[target] = CommandTrait.DamageShare(_healthBonus, i, targets.Count);
                    if (_data.code == Pursuit)
                    {
                        // 단일 공격의 실제 대상에 이번 타격으로 붙는 독은 발동시키지 않는다.
                        var dots = DamageOverTimeDetonation.Snapshot(target);
                        _wound = dots.Find(e => e.Effect is ActionDotEffect { Kind: ActionDotKind.Bleed });
                        if (_wound.Instance == null)
                            _wound = dots.Find(e => e.Effect is ActionDotEffect { Kind: ActionDotKind.Poison });
                    }
                }
            }

            protected override IEnumerator Deliver(Unit target)
            {
                if (IsCommanded) { yield return base.Deliver(target); yield break; }
                if (_attached.Count == 0) Snapshot();
                bool miss = _accuracy < 1 && CombatRandom.value >= _accuracy;
                for (int n = 0; n < _data.hits; ++n)
                {
                    if (!DirectAttack.CasterCanContinue(Caster, true) || !target.isActive) yield break;
                    DamageContext context = miss ? null : Context(target);
                    void Apply()
                    {
                        if (!target.isActive || !DirectAttack.CasterCanContinue(Caster, true)) return;
                        if (miss) Effects.CombatFeedback.PlayEvade(target);
                        else Hit(target, context);
                    }
                    if (IsContact)
                    {
                        yield return CardMotion.Charge(Caster, target, (point, direction) =>
                        {
                            if (!miss) ImpactFx.Slam(point, direction, ElementPalette.ColorFor(Caster.Element),
                                context.IsCrit ? 1.25f : 1f);
                            Apply();
                        });
                    }
                    else
                    {
                        CardMotion.Throw(Caster, target);
                        AudioManager.PlayAction(Caster, SfxActionSlot.Normal, SfxCuePhase.Projectile, CodeName);
                        yield return ProjectileFx.Fly(Caster, target, ProjectileFor(target), Apply);
                    }
                    if (miss) yield break;
                }
            }

            private DamageContext Context(Unit target)
            {
                var tags = GetDamageTags();
                bool crit = RollCriticalFor(Caster, Caster, target, CodeType, out float multiplier,
                    tags, guaranteed: _data.code == Ambush, damageBonus: _data.critBonus);
                int damage = Mathf.RoundToInt(BaseDamage(target) * multiplier * _power);
                bool first = !_hit.Contains(target);
                // 고정 추가분은 준비·치명 보정을 받지 않는다. 원 타격의 경감과 피해 보정은 그대로 쓴다.
                if (first) damage += _extra.GetValueOrDefault(target) + _magicBonus;
                return new DamageContext(Caster, Mathf.Max(1, damage), CodeType, tags, crit)
                {
                    DefenseStatMultiplier = _data.code == Pierce ? .5f : 1f,
                    ToughnessReduction = first ? -1 : 0,
                    AppliesElement = first && _element != Element.None && _data.code is not (ElementSmite or AreaSmite)
                        && _attached[target].Length == 0
                };
            }

            protected override void OnAttackResolved(Unit target, DamageContext context)
            {
                if (IsCommanded || context.IsCancelled || !_hit.Add(target)) return;
                if (IsSmite(_data.code)) State(Caster).SmiteTargets.Add(target);
                if (!target.isActive) return;
                if (_data.code == Pursuit)
                {
                    DamageOverTimeDetonation.DetonateOne(target, _wound, Caster);
                    if (!target.isActive) return;
                }
                if (_element != Element.None)
                {
                    var before = _attached[target];
                    if (before.Length > 0) ElementalReaction.ResolveWeaponReaction(target, _element, Caster, before);
                    else if (_data.code is not (ElementSmite or AreaSmite))
                        target.GrantCombatElement(_element, Unit.CommonElementAuraDuration, Caster, hitScaling: EffectHitScaling.Proportional);
                }
                if (!target.isActive) return;
                // 무기에 바른 독은 3턴, 실제 적에게 걸린 맹독은 2턴이다.
                if (_poison && DamageMitigation.RollEffectHit(Caster, target,
                    Caster.CommandData(Poison)?.hitChance ?? .75f, EffectHitScaling.Proportional))
                    ActionDot.Apply(Caster, target, ActionDotKind.Poison, 2, inheritedHit: true);
                if (_data.code == Rend && DamageMitigation.RollEffectHit(Caster, target, _data.hitChance, EffectHitScaling.Proportional))
                    ActionDot.Apply(Caster, target, ActionDotKind.Bleed, _data.duration, inheritedHit: true);
                if (_data.code == Expose) CommandParts.ApplyHostileParts(Caster, target, _data);
                if (_data.code == Intimidate)
                    CommandParts.Buff(Caster, target, Intimidate, CodeName,
                        new ConditionalOutgoingDamageMultiplierEffect(DirectAttack.IsDirect, 1 - _data.outgoingReduction),
                        _data.duration, true, _data.hitChance);
            }

            protected override void OnBeforeActionResolved()
            {
                if (_data.code == Basic && Caster.ID == 3 && Caster.DefaultCommand == Basic &&
                    Caster.UltimateResourceType == BaseEnums.UltimateResourceType.Stack &&
                    DirectAttack.CasterCanContinue(Caster, false) && !IsCommanded)
                    Caster.AddUltimateResource(1);
            }

            public override void StopCode()
            {
                _attached.Clear();
                _hit.Clear();
                _extra.Clear();
                _wound = default;
                base.StopCode();
            }
        }
    }
}
