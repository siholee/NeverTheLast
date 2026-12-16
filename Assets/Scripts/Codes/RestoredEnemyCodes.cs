using System;
using System.Collections;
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

namespace Codes.Restored
{
    public static class RestoredEnemyKit
    {
        private static DataManager _manager;
        private static Dictionary<int, RestoredEnemyKitData> _profiles;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetCache() { _manager = null; _profiles = null; }
        public static RestoredEnemyKitData Find(Unit unit)
        {
            var manager = GameManager.Instance?.dataManager;
            if (unit == null || manager == null) return null;
            // 공격음의 매 단계에서도 호출된다. 큰 YAML을 타격마다 역직렬화하지 않는다.
            if (_profiles == null || _manager != manager)
            {
                _manager = manager;
                _profiles = manager.FetchEnemyDataList()?.enemies?.Where(e => e.reworkKit != null)
                    .ToDictionary(e => e.id, e => e.reworkKit) ?? new();
            }
            return _profiles.TryGetValue(unit.ID, out var profile) ? profile : null;
        }
        public static List<Unit> Allies(Unit source) => CombatTargets.AliveAlliesIncludingSelf(source);
        public static bool Support(string mode) => mode is "Heal" or "Shield" or "Rally" or "Charge" or "Advance" or "LegionCommand";
        public static string SupportFx(string mode) => mode is "Advance" or "LegionCommand" ? "enemy.support.rally" : "enemy.support." + mode.ToLowerInvariant();
        public static string Fx(Unit source, bool ultimate = false) => source.VfxClass == "archer" ? "enemy.void_marksman.shot" : source.VfxClass == "mage" ? "enemy.void_dragon.shot" : ultimate ? "enemy.ultimate.smash" : "enemy.void_vanguard.charge";
        public static void PostHit(Unit source, Unit target, DamageContext damage, string element, string dot, float healingReduction = 0)
        {
            if (target == null || !target.isActive || damage.ResolvedDamage <= 0) return;
            if (Enum.TryParse(element, out UnitElement applied) && applied is not UnitElement.None and not UnitElement.Void) target.GrantCombatElement(applied, source: source);
            if (Enum.TryParse(dot, out ActionDotKind kind)) ActionDot.Apply(source, target, kind);
            if (healingReduction > 0) HealingReductionStatus.Apply(target, source, 2, "치유 방해", healingReduction);
        }
        public static void SupportImpact(Unit source, string mode, float ratio, bool all)
        {
            var allies = Allies(source);
            if (mode == "Advance")
            {
                foreach (var ally in allies.Where(ally => ally != source))
                    GameManager.Instance?.ActionScheduler?.AdvanceAction(ally, ratio);
                return;
            }
            if (mode == "LegionCommand") allies = CaesarLegion.Guards(source);
            if (!all) allies = allies.OrderBy(a => a.HpCurr / (float)a.HpMax).Take(1).ToList();
            foreach (var ally in allies)
            {
                if (mode == "Heal") ally.Heal(Mathf.RoundToInt(source.HpMax * ratio), source);
                else if (mode == "Shield")
                {
                    int before=ally.ShieldCurr;
                    ally.AddShield(Mathf.RoundToInt(source.StatValue(StatType.Defense) * ratio), source);
                    if(ally.ShieldCurr>before)Effects.Vfx.VfxComposer.PlayAffectedPart(ally,"hit.support.shield",source);
                }
                else
                {
                    var status = BuffStatus.Create(74002, "restored_command", "지휘", source, ally,
                        new OutgoingDamageMultiplierEffect(1.15f), duration: 2, isBeneficial: true, description: "가하는 피해 +15%, 일반행동 2회.");
                    status.NormalActionDuration = true; ally.AddStatus(status);
                    if (ally != source) GameManager.Instance?.ActionScheduler?.AdvanceAction(ally, all ? .15f : .20f);
                }
            }
        }
    }

    public sealed class RestoredEnemyNormal : BaseNormalCode
    {
        public override int BaseShieldAmount => _kit.normalMode == "Shield" ? StatDamage(0, StatType.Defense, _kit.normalRatio) : 0;
        private readonly RestoredEnemyKitData _kit;
        public bool Charged { get; private set; }
        public bool DefersChargeMana => _kit.passiveMode == "Odyssey" && _kit.ultimateMode == "Charge";
        public override int AttackForm => RestoredEnemyKit.Support(_kit.normalMode) ? 0 : _kit.attackForm;
        protected override bool IsContact => _kit.contact;
        public RestoredEnemyNormal(NormalCodeContext context) : base(context) { _kit = RestoredEnemyKit.Find(Caster) ?? new(); CodeName = _kit.normalName ?? "공격"; }
        public void Charge()
        {
            // 기존 집중의 종료 콜백을 먼저 처리한 뒤 새 충전 상태를 설치한다.
            Concentration.Begin(Caster, "restored_charge", DefersChargeMana ? int.MaxValue : 2, _ => { Charged = false; Caster?.RemoveStatusByKey("restored_charge"); }, interruptOnControl: !DefersChargeMana);
            Charged = true;
            Caster.AddStatus(BuffStatus.Create(74003, "restored_charge", Caster.ID == 11145 ? "노래 준비 · 다음 차례 광역" : Caster.ID == 12071 ? "압살 준비 · 다음 차례 광역" : "집중", Caster, Caster, new MarkerBuffEffect(), isBeneficial: true, description: DefersChargeMana ? "다음 일반행동에 광역 방출. 강인도 격파 또는 부활 시 취소 및 마나 50% 손실." : "다음 일반행동이 광역 강타로 바뀝니다. 제어되면 취소됩니다."));
        }
        public override bool IsSubstituteAction => Charged;
        public override string AnnouncementName => Charged ? "집중 방출" : CodeName;
        protected override int BaseDamage(Unit target) => StatDamage(0, StatType.Attack, Charged ? (DefersChargeMana ? _kit.ultimateRatio : 1.65f) : _kit.normalRatio);
        public override bool HasValidTarget() => RestoredEnemyKit.Support(_kit.normalMode) ? Caster != null && Caster.IsOnField && Caster.isActive : base.HasValidTarget();
        protected override List<int> GetDamageTags() => new() { Charged || _kit.normalMode == "Area" ? DamageTag.AllTarget : _kit.normalTargets > 1 ? DamageTag.MultiTarget : DamageTag.SingleTarget, DamageTag.NormalAttack, IsContact ? DamageTag.ContactAttack : DamageTag.NonContactAttack, _kit.attackForm };
        protected override List<Unit> SelectTarget()
        {
            if (Charged || _kit.normalMode == "Area") return GetAvailableEnemies();
            if (_kit.normalTargets > 1) return GetAvailableEnemies().OrderByDescending(x => x.Priority).Take(_kit.normalTargets).ToList();
            return base.SelectTarget();
        }
        protected override IEnumerator SkillCoroutine()
        {
            bool completed = true; yield return WaitForCast(ok => completed = ok);
            if (!completed) { StopCode(); yield break; }
            AudioManager.PlayAction(Caster, SfxActionSlot.Normal, SfxCuePhase.Cast, CodeName);
            if (_kit.normalMode == "Scylla")
            {
                yield return ScyllaBites();
                yield break;
            }
            if (RestoredEnemyKit.Support(_kit.normalMode))
            {
                yield return DirectAttack.HitOne(RestoredEnemyKit.SupportFx(_kit.normalMode), Caster, Caster, () => {
                    RestoredEnemyKit.SupportImpact(Caster, _kit.normalMode, _kit.normalRatio, _kit.normalTargets > 1);
                    AudioManager.PlayAction(Caster, SfxActionSlot.Normal, SfxCuePhase.Hit, CodeName);
                }, true);
            }
            else
            {
                bool releasing = Charged;
                var routing = AttackTargetRouter.Prepare(Caster, SelectTarget(), CodeType, GetDamageTags(), AnnouncementName);
                yield return routing.ResolvePreAttack();
                if (!routing.CanContinue || releasing && !Charged || !Targeting.Announce(Caster, routing.Targets)) { StopCode(); yield break; }
                IEnumerator PresentAttack()
                {
                    if (routing.Targets.Count == 1 && !releasing) yield return Deliver(routing.Targets[0]);
                    else yield return DirectAttack.HitEach(RestoredEnemyKit.Fx(Caster), Caster, routing.Targets,
                        t => { if (!releasing || Charged) Hit(t, AttackContext(t)); }, stopOnControl: true);
                }
                yield return Effects.Vfx.CardMotion.ContactSequence(Caster, routing.Targets, PresentAttack(),
                    area: Charged || _kit.normalMode == "Area", enabled: _kit.contact);
                if (releasing && !Charged) { StopCode(); yield break; }
                if (Charged)
                {
                    if (DefersChargeMana) Caster.ClearUltimateResource();
                    Concentration.End(Caster, "restored_charge", Concentration.EndReason.Expired);
                }
            }
            NotifyActionResolved(); StopCode();
        }
        private IEnumerator ScyllaBites()
        {
            int heads = Caster.ActivePassiveCodes.OfType<OdysseyEnemyTrait>().FirstOrDefault()?.Heads ?? 6;
            for (int i = 0; i < heads; i++)
            {
                if (!DirectAttack.CasterCanContinue(Caster, true)) { StopCode(); yield break; }
                var enemies = GetAvailableEnemies();
                if (enemies.Count == 0) { StopCode(); yield break; }
                Unit picked = enemies[Combat.CombatRandom.Range(0, enemies.Count)];
                var routing = AttackTargetRouter.Prepare(Caster, new[] { picked }, CodeType, GetDamageTags(), CodeName);
                yield return routing.ResolvePreAttack();
                if (!routing.CanContinue || !Targeting.Announce(Caster, routing.Targets)) { StopCode(); yield break; }
                yield return Deliver(routing.Targets[0]);
            }
            NotifyActionResolved();
            StopCode();
        }

        protected override IEnumerator Deliver(Unit target)
        {
            var context = AttackContext(target);
            if (Caster.VfxClass == "mage")
            {
                yield return DirectAttack.HitOne(RestoredEnemyKit.Fx(Caster), Caster, target, () => Hit(target, context), true);
                yield break;
            }
            yield return DirectAttack.HitOne(RestoredEnemyKit.Fx(Caster), Caster, target, () => Hit(target, context), true,
                presentation: impact => Effects.Vfx.EnemyNormalFx.OriginalNormal(Caster, target, impact));
        }
        private DamageContext AttackContext(Unit target)
        {
            var context = BuildContext(target);
            context.DefenseStatMultiplier = 1 - _kit.armorIgnore;
            return context;
        }
        protected override void OnAttackResolved(Unit target, DamageContext context)
            => RestoredEnemyKit.PostHit(Caster, target, context, _kit.normalElement, _kit.normalDot);
    }

    public sealed class RestoredEnemyUltimate : BaseUltimateCode
    {
        public override int BaseShieldAmount => _kit.ultimateMode == "Shield" ? StatDamage(0, StatType.Defense, _kit.ultimateRatio) : 0;
        private readonly RestoredEnemyKitData _kit;
        private int _splashVersion;
        protected override void OnStoppedExternally() => _splashVersion++;
        public override int AttackForm => RestoredEnemyKit.Support(_kit.ultimateMode) ? 0 : _kit.attackForm;
        protected override bool RequiresCompletionEvidence => true;
        public RestoredEnemyUltimate(UltimateCodeContext context) : base(context) { _kit = RestoredEnemyKit.Find(Caster) ?? new(); CodeName = _kit.ultimateName ?? "강타"; }
        public override bool HasValidTarget() => Caster != null && Caster.IsOnField && (RestoredEnemyKit.Support(_kit.ultimateMode) || AliveEnemies().Count > 0);
        protected override IEnumerator Perform()
        {
            // 시전음은 BaseUltimateCode.CastCode에서 이미 한 번 재생한다.
            if (RestoredEnemyKit.Support(_kit.ultimateMode))
            {
                yield return DirectAttack.HitOne(RestoredEnemyKit.SupportFx(_kit.ultimateMode), Caster, Caster, () =>
                {
                    if (_kit.ultimateMode == "Charge") (Caster.ActiveNormalCode as RestoredEnemyNormal)?.Charge();
                    else RestoredEnemyKit.SupportImpact(Caster, _kit.ultimateMode, _kit.ultimateRatio, true);
                    MarkEffectApplied();
                    AudioManager.PlayAction(Caster, SfxActionSlot.Ultimate, SfxCuePhase.Hit, CodeName);
                }, true);
                yield break;
            }
            if (_kit.ultimateMode == "Splash")
            {
                yield return PerformSplash();
                yield break;
            }
            var picked = (_kit.ultimateMode is "Area" or "LegionAssault") ? AliveEnemies() : AliveEnemies().OrderByDescending(t => t.Priority).Take(_kit.ultimateTargets).ToList();
            var tags = new List<int> { (_kit.ultimateMode is "Area" or "LegionAssault") ? DamageTag.AllTarget : _kit.ultimateTargets > 1 ? DamageTag.MultiTarget : DamageTag.SingleTarget, DamageTag.UltAttack, _kit.contact ? DamageTag.ContactAttack : DamageTag.NonContactAttack, _kit.attackForm };
            var routing = PrepareTargets(picked, tags); yield return routing.ResolvePreAttack();
            if (!routing.CanContinue || !Targeting.Announce(Caster, routing.Targets)) yield break;
            IEnumerator PresentAttack()
            {
                for (int i = 0; i < _kit.ultimateHits; i++)
                {
                    if (!DirectAttack.CasterCanContinue(Caster, true)) yield break;
                    yield return DirectAttack.HitEach(RestoredEnemyKit.Fx(Caster, true), Caster, routing.Targets, target =>
                    {
                        bool crit = RollCritical(target, out float multiplier);
                        var damage = new DamageContext(Caster, Mathf.RoundToInt(StatDamage(0, StatType.Attack, _kit.ultimateRatio / _kit.ultimateHits) * multiplier), CodeType, new(tags), crit) { DefenseStatMultiplier = 1 - _kit.armorIgnore };
                        target.TakeDamage(damage);
                        AudioManager.PlayAction(Caster, SfxActionSlot.Ultimate, SfxCuePhase.Hit, CodeName);
                        RestoredEnemyKit.PostHit(Caster, target, damage, _kit.ultimateElement, _kit.ultimateDot, _kit.healingReduction);
                        if (_kit.ultimateMode == "ArmorBreak" && damage.ResolvedDamage > 0)
                        {
                            var status = BuffStatus.Create(74004, "legion_pilum", "방어력 감소", Caster, target,
                                new StatModifierEffect(StatType.Defense, -.15f, true), duration: 2,
                                category: StatusCategory.Negative, description: "방어력 -15%, 일반행동 2회.");
                            status.NormalActionDuration = true;
                            target.AddStatus(status);
                        }
                        if (_kit.lifesteal > 0 && damage.HpDamage > 0) Caster.Heal(Mathf.RoundToInt(damage.HpDamage * _kit.lifesteal), Caster);
                        MarkEffectApplied();
                    }, stopOnControl: true);
                }
            }
            yield return Effects.Vfx.CardMotion.ContactSequence(Caster, routing.Targets, PresentAttack(),
                area: (_kit.ultimateMode is "Area" or "LegionAssault"), enabled: _kit.contact);
            if (_kit.ultimateMode == "LegionAssault" && DirectAttack.CasterCanContinue(Caster, true))
                foreach (var guard in CaesarLegion.Guards(Caster))
                    guard.AddShield(StatDamage(0, StatType.Attack, .3f), Caster);
        }

        private IEnumerator PerformSplash()
        {
            int version = ++_splashVersion;
            var tags = new List<int> { DamageTag.SingleTarget, DamageTag.UltAttack, DamageTag.NonContactAttack, AttackForm };
            var routing = PrepareTargets(new[] { PickPriorityEnemy() }, tags);
            yield return routing.ResolvePreAttack();
            if (!routing.CanContinue || !Targeting.Announce(Caster, routing.Targets)) yield break;
            var primary = routing.Targets[0];
            var center = primary.currentCell;
            bool hit = false;

            yield return DirectAttack.HitOne(RestoredEnemyKit.Fx(Caster, true), Caster, primary, () =>
            {
                if (version == _splashVersion && primary != null && primary.IsOnField)
                    hit = StrikeSplashTarget(primary, tags, _kit.ultimateRatio);
            }, true);
            if (!hit || center == null || version != _splashVersion || !DirectAttack.CasterCanContinue(Caster, true)) yield break;

            var neighbors = AliveEnemies().Where(unit => unit != primary && unit.currentCell != null &&
                Mathf.Abs(unit.currentCell.xPos - center.xPos) + Mathf.Abs(unit.currentCell.yPos - center.yPos) == 1).ToList();
            if (neighbors.Count == 0) yield break;

            var waveTags = new List<int> { DamageTag.MultiTarget, DamageTag.UltAttack, DamageTag.NonContactAttack, AttackForm };
            // 본타가 이미 끝났으므로 파장이 제어로 중단되어도 초월기 발동은 완료로 남긴다.
            var wave = AttackTargetRouter.Prepare(Caster, neighbors, CodeType, waveTags, CodeName);
            yield return wave.ResolvePreAttack();
            if (!wave.CanContinue || version != _splashVersion) yield break;

            yield return DirectAttack.HitEach("enemy.void_marksman.splash", Caster,
                wave.Targets.Where(unit => unit != primary).Distinct().ToList(), target =>
                {
                    if (version == _splashVersion) StrikeSplashTarget(target, waveTags, _kit.ultimateSplashRatio);
                }, stopOnControl: true);
        }

        private bool StrikeSplashTarget(Unit target, List<int> tags, float ratio)
        {
            var damage = BuildContext(StatDamage(0, StatType.Attack, ratio), new List<int>(tags), target);
            target.TakeDamage(damage);
            MarkEffectApplied();
            AudioManager.PlayAction(Caster, SfxActionSlot.Ultimate, SfxCuePhase.Hit, CodeName);
            return damage.ResolvedDamage > 0;
        }
    }

    public sealed class RestoredEnemyPassive : UniquePassiveCode
    {
        public override int BaseShieldAmount => StatDamage(0, StatType.Defense, _kit.shieldRatio);
        private readonly RestoredEnemyKitData _kit;
        private bool _active;
        private int _ward;
        private int _armorShield;
        private DamageContext _blocked;
        private Action<EventContext> _before, _after, _control;
        private Action<DamageResolvedContext> _damage;
        private Action<Unit, Unit, int, int> _healed;
        public RestoredEnemyPassive(PassiveCodeContext context) : base(context) { _kit = RestoredEnemyKit.Find(Caster) ?? new(); CodeName = _kit.passiveName ?? "전투 숙련"; }
        public override void CastCode()
        {
            if (_active || Caster == null || !Caster.IsOnField) return;
            _active = true; _ward = _kit.wardHits;
            if (_kit.passiveMode != "None" || _ward > 0)
                Caster.AddStatus(BuffStatus.Create(74001, "restored_enemy_trait", CodeName, Caster, Caster, new RestoredKitEffect(_kit), isBeneficial: true,
                    description: CodeCatalog.Find(CodeCatalog.Slot.Passive, CatalogId)?.description));
            if (_kit.shieldRatio > 0)
            {
                int before = Caster.ShieldCurr;
                Caster.AddShield(Mathf.RoundToInt(Caster.StatValue(StatType.Defense) * _kit.shieldRatio), Caster);
                _armorShield = Caster.ShieldCurr - before;
            }
            _before = ctx => { if (_ward > 0 && ctx.DmgCtx != null && !ctx.DmgCtx.IsCancelled && ctx.DmgCtx.Damage > 0 && DirectAttack.IsDirect(ctx.DmgCtx)) { _ward--; _blocked = ctx.DmgCtx; _blocked.IsCancelled = true; Effects.StatusPopup.ShowHitWard(Caster, _ward); } };
            // 전투 시작 갑주만 추적한다. 이후 동료가 누적한 보호막은 제어되어도 남는다.
            _after = ctx => {
                // 광역 시전자가 재사용하는 컨텍스트에서 이 대상의 방호만 취소한다.
                if (_blocked != null && ReferenceEquals(ctx.DmgCtx, _blocked)) { _blocked.IsCancelled = false; _blocked = null; }
                if (ctx.DmgCtx != null) _armorShield = Mathf.Max(0, _armorShield - Mathf.Max(0, ctx.DmgCtx.ResolvedDamage - ctx.DmgCtx.HpDamage));
                if (_kit.passiveMode == "Rage" && Caster.isActive) Caster.RefreshAttributes();
            };
            if (_kit.passiveMode == "Rage")
            {
                _healed = (target, source, amount, overflow) => { if (_active && target == Caster && amount > 0) Caster.RefreshAttributes(); };
                Unit.AnyHealed += _healed;
            }
            _control = _ => { if (_kit.passiveMode == "Armor") { Caster.RemoveShield(Mathf.Min(_armorShield, Caster.ShieldCurr)); _armorShield = 0; Caster.RemoveStatusByKey("restored_enemy_trait"); } };
            _damage = ctx => { if (_kit.passiveMode == "Rage" && ctx.DamageDealt > 0 && DirectAttack.IsDirect(ctx.DamageContext)) Caster.Heal(Mathf.RoundToInt(ctx.DamageContext.HpDamage * .08f), Caster); };
            Caster.AddListener(UnitEventType.OnBeforeDamageTaken, _before);
            Caster.AddListener(UnitEventType.OnAfterDamageTaken, _after);
            Caster.AddListener(UnitEventType.OnControlStarts, _control);
            Caster.AddListener(UnitEventType.OnDamageDealt, _damage);
        }
        public override void StopCode()
        {
            if (!_active) return; _active = false;
            Caster?.RemoveListener(UnitEventType.OnBeforeDamageTaken, _before); Caster?.RemoveListener(UnitEventType.OnControlStarts, _control); Caster?.RemoveListener(UnitEventType.OnDamageDealt, _damage);
            Caster?.RemoveListener(UnitEventType.OnAfterDamageTaken, _after);
            if (_healed != null) Unit.AnyHealed -= _healed;
            if (_blocked != null) _blocked.IsCancelled = false;
            _blocked = null;
            Caster?.RemoveStatusByKey("restored_enemy_trait");
            Concentration.End(Caster, "restored_charge", Concentration.EndReason.RoundEnd);
        }
    }

    public sealed class LegionOfficerAura : UniquePassiveCode
    {
        private readonly List<(Unit Owner, UnitStatus Status)> _holders = new();
        private bool _active;
        private Action<EventContext> _cleanup;
        public LegionOfficerAura(PassiveCodeContext context) : base(context)
            => CodeName = RestoredEnemyKit.Find(Caster)?.passiveName ?? "군기";

        public override void CastCode()
        {
            if (_active || Caster == null || !Caster.IsOnField) return;
            _active = true;
            _cleanup = _ => StopCode();
            Caster.AddListener(UnitEventType.OnDeath, _cleanup);
            Caster.AddListener(UnitEventType.OnRoundEnd, _cleanup);
            ActionScheduler.AnyActionStarted += Started;
            Apply();
        }

        private void Started(Unit unit, ActionScheduler.ActionKind kind, string label) => Apply();

        private void Apply()
        {
            if (!_active || !Caster.IsOnField || !Caster.isActive) { StopCode(); return; }
            bool attack = RestoredEnemyKit.Find(Caster)?.passiveMode == "AttackAura";
            foreach (Unit ally in RestoredEnemyKit.Allies(Caster).Where(ally => ally != Caster && ally.IsOnField))
            {
                if (_holders.Any(holder => holder.Owner == ally)) continue;
                var effect = new StatModifierEffect(attack ? StatType.Attack : StatType.Speed,
                    () => _active && Caster.IsOnField && Caster.isActive ? (attack ? .15f : 8f) : 0f, attack);
                var status = BuffStatus.Create(74005, $"legion_aura_{EntityId.ToULong(Caster.GetEntityId())}", CodeName, Caster, ally,
                    effect, duration: 0, isBeneficial: true,
                    description: attack ? "센츄리온이 필드에 있는 동안 공격력 +15%." : "트리뷴이 필드에 있는 동안 속도 +8.");
                if (ally.TryAddStatus(status)) _holders.Add((ally, status));
            }
        }

        public override void StopCode()
        {
            if (!_active) return;
            _active = false;
            ActionScheduler.AnyActionStarted -= Started;
            Caster?.RemoveListener(UnitEventType.OnDeath, _cleanup);
            Caster?.RemoveListener(UnitEventType.OnRoundEnd, _cleanup);
            foreach (var holder in _holders) holder.Owner?.RemoveStatus(holder.Status);
            _holders.Clear();
        }
    }

    internal sealed class RestoredKitEffect : BaseEffect
    {
        private readonly RestoredEnemyKitData _kit;
        private bool _revived;
        public RestoredKitEffect(RestoredEnemyKitData kit) : base(0) => _kit = kit;
        public override bool IsBeneficial => true;
        public override float StatPercentModifier(Unit unit, StatType stat)
        {
            if (unit != Target) return 0;
            if (_kit.passiveMode == "Armor" && stat == StatType.Defense) return .25f;
            if (_kit.passiveMode == "Rage" && stat == StatType.Speed) return .25f * (1-unit.HpCurr/(float)unit.HpMax);
            return 0;
        }
        public override float OutgoingDamageModifier(Unit actor, Unit target, DamageContext damage)
        {
            if (actor != Target) return 1;
            if (_kit.passiveMode == "Formation") return 1 + .03f * Mathf.Min(4, RestoredEnemyKit.Allies(actor).Count-1);
            if (_kit.passiveMode == "Rage") return 1 + .15f * (1-actor.HpCurr/(float)actor.HpMax);
            return 1;
        }
        public override bool TryPreventDeath(Unit unit, Unit attacker)
        {
            if (_kit.passiveMode != "Rebirth" || _revived || unit != Target) return false;
            _revived = true; unit.Heal(Mathf.RoundToInt(unit.HpMax * .35f) - unit.HpCurr, unit); return true;
        }
    }
}
