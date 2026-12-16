#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Command;
using Combat;
using Core;
using Entities;
using Entities.Status;
using UnityEngine;
using M = Codes.Command.MartialCommands;
using Kind = Managers.ActionScheduler.ActionKind;
using Dot = Combat.ActionDotKind;
using Element = BaseClasses.BaseEnums.UnitElement;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private IEnumerator ScenarioClassMartial(VerifyScenarioRequest config)
        {
            _yvFailures.Clear();
            _cfActionIdSequence = 0;
            var run = RunManager.Instance;
            var original = run.CaptureDebugSnapshot();
            bool wasEnabled = true;
            yield return CommandPrepareScene(config, value => wasEnabled = value);
            var game = GameManager.Instance;
            var scheduler = game.ActionScheduler;
            bool manual = scheduler.DebugManualCommandInput, automatic = CommandBattle.ForceAutomatic;
            bool allySafe = DebugMode.AllyInvincible, enemySafe = DebugMode.EnemyInvincible;
            var heroes = AliveAllies();
            var enemies = AliveEnemies();
            Unit scout = CfAlly(165), knight = CfAlly(81), guard = CfAlly(3), marie = CfAlly(160), ally = CfAlly(168);
            int poisonTicks = 0, bleedTicks = 0, poisonGrants = 0, normal = 0, ended = 0, flurryHits = 0;
            int knightCosts = 0, paid = 0, reacts = 0, resonance = 0, emergencies = 0;
            bool forcedCrit = false;
            var ids = new HashSet<int>();
            var sweepDamage = new List<int>();
            var smiteCounts = new List<int>();
            var woundHits = new List<DamageResolvedContext>();
            void Check(string label, bool pass, string actual = "")
                => YvCheck("클래스·마셜 " + label, "명령·차례·비용 계약", CommandObserved(pass, actual), pass);
            void Normal(EventContext _)
            {
                normal++;
                ids.Add(scheduler.CurrentActionId);
            }
            void Ended(EventContext _) => ended++;
            void Paid(Unit owner, int amount)
            {
                if (owner == knight) { knightCosts++; paid += amount; }
            }
            void Hit(DamageResolvedContext hit)
            {
                if (hit.DamageContext.DotTrigger == DotTriggerKind.Immediate &&
                    scheduler.ExecutingUnit?.ExecutingCommand?.code == M.Pursuit) woundHits.Add(hit);
                if (hit.Target == scout && hit.DamageContext.DotKind == Dot.Poison) poisonTicks++;
                if (hit.Target == scout && hit.DamageContext.DotKind == Dot.Bleed) bleedTicks++;
                if (hit.Attacker != scout || !DirectAttack.IsDirect(hit.DamageContext)) return;
                switch (scout.ExecutingCommand?.code)
                {
                    case M.Ambush: forcedCrit = hit.DamageContext.IsCrit; break;
                    case M.Flurry: flurryHits++; break;
                    case M.Sweep: sweepDamage.Add(hit.DamageContext.Damage); break;
                }
            }
            void Grant(Unit owner, Unit target, UnitStatus status)
            {
                if (owner == scout && target.IsEnemy && status.Key == ActionDot.Key(Dot.Poison)) poisonGrants++;
            }
            void React(Unit owner, Unit target, string name)
            {
                if (owner != knight) return;
                reacts++;
                if (name == "공명") resonance++;
            }
            void Heal(Unit target, Unit source, int amount, int overflow)
            {
                if (source == marie && target == ally && amount > 0 && scheduler.ActingKind == Kind.PriorityAdditional)
                    emergencies++;
            }
            void Train(Unit unit, string branch)
            {
                M.Reset(unit);
                while (unit.ClassLevel < 8)
                {
                    if (!unit.AdvanceClass(new ClassStep { school = "마셜", branch = branch }, 8)) break;
                    if (branch == "나이트") smiteCounts.Add(M.MaxSmites(unit));
                }
                Check(branch + " 8레벨", unit.MartialBranch == branch && unit.MartialLevel == 8 &&
                    unit.ActionsPerTurn == 3 && !unit.AdvanceClass(null, 8), unit.ClassSummary);
            }
            IEnumerator Open(Unit owner)
            {
                // 시계만 다시 연다. 유닛의 자연 차례·전투당 소비·휴식 잔여는 보존한다.
                CommandBeginRound();
                scheduler.AdvanceAction(owner, 1);
                yield return CommandTickUntil(() => scheduler.IsWaitingForCommand && scheduler.CommandOwner == owner,
                    owner.UnitName + " 차례");
            }
            IEnumerator Play(Unit owner, int id, Unit target = null)
            {
                var command = owner.CommandData(id);
                string reason = "미습득";
                int count = scheduler.ActionCount;
                bool usable = command != null && owner.CanUseCommand(command, out reason);
                bool ok = usable && scheduler.SubmitCommand(command, target ?? owner.PickAutoCommandTarget(command));
                Check($"{owner.UnitName} {command?.name ?? id.ToString()} 제출", ok, reason);
                if (!ok) yield break;
                yield return CommandTickUntil(() => scheduler.ActionCount > count && !owner.isCasting &&
                    !scheduler.IsPresenting && scheduler.DebugQueuedCount(Kind.PriorityAdditional) == 0,
                    owner.UnitName + " " + command.name);
            }
            IEnumerator Close(Unit owner)
            {
                if (scheduler.CommandOwner == owner) { Check("남은 명령 없음", false); yield break; }
                yield return CommandTickUntil(() => scheduler.TurnOwner != owner, owner.UnitName + " 차례 닫기");
            }
            try
            {
                Check("전용 편성", scout != null && guard != null && knight != null && marie != null &&
                    ally != null && enemies.Count == 3 && heroes.All(h => h.HasClasses), config.lineup);
                if (_yvFailures.Count > 0) yield break;
                DebugMode.AllyInvincible = DebugMode.EnemyInvincible = false;
                CommandBattle.ForceAutomatic = false;
                scheduler.DebugManualCommandInput = true;
                scheduler.EndRound();
                TmQuiet();
                foreach (var hero in heroes)
                {
                    hero.PrepareRoundResources();
                    hero.RestoreHpOutsideCombat(hero.HpMax);
                    hero.RecoverCommandCharges(true);
                }
                foreach (var enemy in enemies)
                {
                    enemy.Stats.Set(BaseEnums.StatType.MaxHp, 1000000);
                    enemy.RefreshAttributes();
                    enemy.RestoreHpOutsideCombat(enemy.HpMax);
                    enemy.ResetCombatElements();
                }
                Unit foe = enemies[0];
                Train(scout, "스카우트");
                smiteCounts.Add(M.MaxSmites(knight));
                Train(knight, "나이트");
                Train(guard, "가디언");
                Check("강타 성장", smiteCounts.SequenceEqual(new[] { 1, 2, 2, 3, 3, 4, 5, 6 }),
                    string.Join(",", smiteCounts));
                Check("스카우트 초기 독·전직 중복 없음", scout.CommandActions.Count(c => c.code == M.Poison) == 1 &&
                    M.MaxSmites(scout) == 2 && M.MaxSmites(guard) == 2);
                if (_yvFailures.Count > 0) yield break;
                // 기술이 소진된 저장을 메모리에서 복원한다. 마리 고유기만 뒤의 구조 사례에서 활성화한다.
                var save = new UnitSaveData { currentHP = marie.HpMax, unitId = marie.ID };
                marie.WriteRunState(save);
                foreach (var entry in save.commandCharges) entry.remaining = 0;
                marie.RestoreRunState(save);
                foreach (var unit in heroes.Where(u => u != marie)) unit.CastPassiveCode();
                CfEnsureEffectHit(scout, enemies);
                scout.AddListener<EventContext>(BaseEnums.UnitEventType.OnNormalActionResolved, Normal);
                scout.AddListener<EventContext>(BaseEnums.UnitEventType.OnTurnEnd, Ended);
                Unit.AnyDamageDealt += Hit;
                Unit.AnyNegativeStatusGranted += Grant;
                Unit.AnyElementalReaction += React;
                Unit.AnyHealed += Heal;
                HealthCost.AnyPaid += Paid;
                var surge = scout.CommandData(M.Surge);
                var ambush = scout.CommandData(M.Ambush);
                var flurry = scout.CommandData(M.Flurry);
                Check("지속피해 준비", ActionDot.Apply(foe, scout, Dot.Poison, inheritedHit: true) &&
                    ActionDot.Apply(foe, scout, Dot.Bleed, inheritedHit: true));
                yield return Open(scout);
                Check("폭증 3→4, 충전 2→1", scheduler.CommandChoicesRemaining == 3 &&
                    scheduler.SubmitCommand(surge, scout) && scheduler.CommandChoicesRemaining == 4 &&
                    scout.CommandCharges(surge) == 1 && normal == 0 && scheduler.ActionCount == 0);
                Check("중복 폭증·동시 준비 차단", !scheduler.SubmitCommand(surge, scout) &&
                    !scheduler.SubmitCommand(scout.CommandData(M.Ready), scout));
                yield return Play(scout, M.Meditate);
                Check("명상 마나 30", scout.ManaCurr == 30, scout.ManaCurr.ToString());
                yield return Play(scout, M.Poison);
                Check("독 지불·공격 없음", scout.ManaCurr == 10 && M.HasCoating(scout) && poisonGrants == 0,
                    $"{scout.ManaCurr}, 부여 {poisonGrants}");
                yield return Play(scout, M.Ambush, foe);
                Check("첫 차례 기습 치명·출혈·횟수", forcedCrit && bleedTicks == 1 && !scout.CanUseCommand(ambush, out _),
                    $"치명 {forcedCrit}, 출혈 {bleedTicks}");
                yield return Play(scout, M.Flurry, foe);
                yield return Close(scout);
                Check("3+1 행동 완료와 차례 구분", normal == 4 && ids.Count == 4 && ended == 1 && scout.TurnCount == 1,
                    $"완료 {normal}, ID {string.Join(",", ids)}, 종료 {ended}, 차례 {scout.TurnCount}");
                Check("4타에도 독 1회 및 자연 발동 1회", flurryHits == 4 && poisonGrants == 2 &&
                    poisonTicks == 1 && bleedTicks == 1 && scout.GetStatus(5915)?.RemainingTurns == 1,
                    $"연타 {flurryHits}, 적 맹독 {poisonGrants}, 자신 맹독 {poisonTicks}, 출혈 {bleedTicks}");
                if (_yvFailures.Count > 0) yield break;
                yield return Open(scout);
                Check("다음 차례 연타 대기·기습 불가", M.Cooldown(scout, flurry) == 2 && !scout.CanUseCommand(ambush, out _));
                Check("남은 폭증 소진", scheduler.SubmitCommand(surge, scout) && scout.CommandCharges(surge) == 0);
                for (int i = 0; i < 3; i++) yield return Play(scout, M.Block);
                yield return Play(scout, M.Basic, foe);
                yield return Close(scout);
                Check("폭증분 첫 공격은 출혈 생략·수명 만료", poisonTicks == 2 && bleedTicks == 1 &&
                    !scout.HasStatusKey(ActionDot.Key(Dot.Bleed)) && !scout.HasStatusKey(ActionDot.Key(Dot.Poison)),
                    $"맹독 {poisonTicks}, 출혈 {bleedTicks}");
                scout.RecoverCommandCharges(false);
                yield return Open(scout);
                Check("짧은 휴식 폭증 2회·쿨타임 불변", scout.CommandCharges(surge) == 2 && M.Cooldown(scout, flurry) == 1);
                Check("준비는 일반행동을 만들지 않음", scheduler.SubmitCommand(scout.CommandData(M.Ready), scout) &&
                    scheduler.CommandChoicesRemaining == 0 && scheduler.ActionCount == 0 && normal == 8);
                yield return Close(scout);
                yield return Open(scout);
                Check("4턴 연타 재개·연속 준비 금지", M.Cooldown(scout, flurry) == 0 && !scout.CanUseCommand(scout.CommandData(M.Ready), out _));
                int raw = Mathf.RoundToInt(Mathf.RoundToInt(scout.StatValue(BaseEnums.StatType.Attack) * .7f) * 2.1f);
                yield return Play(scout, M.Sweep);
                Check("준비 휩쓸기 세 대상", sweepDamage.Count == 3 && sweepDamage.All(x => x == raw),
                    $"원시 피해 {string.Join(",", sweepDamage)}, 기대 {raw}");
                yield return Play(scout, M.Block);
                yield return Play(scout, M.Block);
                yield return Close(scout);
                Check("무기 부여 3턴 만료", !M.HasCoating(scout));
                if (_yvFailures.Count > 0) yield break;
                // 기존 맹독과 다른 아군이 남긴 출혈을 함께 둔다. 즉시 발동은 원 생성자에게 귀속한다.
                Check("상흔 추격 준비", foe.HasStatusKey(ActionDot.Key(Dot.Poison)) &&
                    ActionDot.Apply(ally, foe, Dot.Bleed, inheritedHit: true));
                var wound = foe.GetStatus(5917);
                var venom = foe.GetStatus(5915);
                int bleedLife = wound?.RemainingTurns ?? 0, poisonLife = venom?.RemainingTurns ?? 0;
                var pursuit = scout.CommandData(M.Pursuit);
                yield return Open(scout);
                Check("상흔 추격 대상 취소", pursuit != null && !scheduler.SubmitCommand(pursuit, null) &&
                    M.Cooldown(scout, pursuit) == 0 && scheduler.CommandChoicesRemaining == 3);
                if (_yvFailures.Count > 0) yield break;
                yield return Play(scout, M.Pursuit, foe);
                Check("상흔 추격 출혈 우선·귀속과 두 수명 유지", woundHits.Count == 1 &&
                    woundHits[0].Target == foe && woundHits[0].Attacker == ally && woundHits[0].DamageContext.DotKind == Dot.Bleed &&
                    foe.GetStatus(5917) == wound && wound.RemainingTurns == bleedLife &&
                    foe.GetStatus(5915) == venom && venom.RemainingTurns == poisonLife &&
                    M.Cooldown(scout, pursuit) == 3 && !scout.CanUseCommand(pursuit, out _),
                    $"즉시 발동 {woundHits.Count}, 출혈 {wound?.RemainingTurns}, 맹독 {venom?.RemainingTurns}");
                foe.RemoveStatus(wound);
                yield return Play(scout, M.Block);
                yield return Play(scout, M.Block);
                yield return Close(scout);
                // 수르트의 고유 피해·강타 후속기·확정 반응을 같은 자연 차례에서 확인한다.
                foreach (var enemy in enemies) enemy.ResetCombatElements();
                bool Attach(Unit u, Element element) => u.GrantCombatElement(element, source: ally,
                    suppressReaction: true, effectHitResolved: true);
                var smite = knight.CommandData(M.Smite);
                var elementSmite = knight.CommandData(M.ElementSmite);
                var area = knight.CommandData(M.AreaSmite);
                var echo = knight.CommandData(M.Echo);
                int hpCost = knight.HpMax / 10;
                yield return Open(knight);
                Check("강타 대상 취소·사전 공명 일격 차단", !scheduler.SubmitCommand(elementSmite, null) &&
                    M.Remaining(knight, smite) == 6 && !knight.CanUseCommand(echo, out _) && knightCosts == 0);
                Check("얼음 사전 부착", Attach(foe, Element.Cryo));
                yield return Play(knight, M.ElementSmite, foe);
                Check("융해 1회·새 부착 없음·후속 제한", reacts == 1 && resonance == 0 && !foe.HasAnyCombatElement &&
                    knight.CommandCandidates(echo).SequenceEqual(new[] { foe }) && M.Remaining(knight, area) == 5,
                    $"반응 {reacts}, 공명 {resonance}, 잔여 {M.Remaining(knight, area)}");
                yield return Play(knight, M.Echo, foe);
                yield return Play(knight, M.ElementSmite, foe);
                yield return Close(knight);
                Check("미부착 시 반응 없음·행동별 10% 자해", reacts == 1 && !foe.HasAnyCombatElement &&
                    knightCosts == 3 && paid == hpCost * 3 && M.Remaining(knight, smite) == 4,
                    $"반응 {reacts}, 지불 {knightCosts}회 {paid}, 기대 {hpCost * 3}");
                yield return Open(knight);
                Check("같은 원소·공허 사전 부착", Attach(foe, Element.Pyro) && Attach(enemies[1], Element.Void));
                yield return Play(knight, M.AreaSmite);
                Check("광역 강타 1회·공명 2명", resonance == 2 && reacts == 3 && M.Remaining(knight, smite) == 3 &&
                    M.Cooldown(knight, area) == 3 && !enemies.Any(u => u.HasAnyCombatElement) && knightCosts == 4,
                    $"공명 {resonance}, 반응 {reacts}, 잔여 {M.Remaining(knight, smite)}, 지불 {knightCosts}");
                yield return Play(knight, M.Smite, foe);
                yield return Play(knight, M.Smite, foe);
                yield return Close(knight);
                knight.RestoreHpOutsideCombat(knight.HpMax);
                yield return Open(knight);
                knight.ModifyHp(10);
                yield return Play(knight, M.Smite, foe);
                Check("강타 6회 공유·HP 1 하한", knight.HpCurr == 1 && paid == hpCost * 6 + 9 &&
                    M.Remaining(knight, smite) == 0 && M.Remaining(knight, elementSmite) == 0 &&
                    M.Remaining(knight, area) == 0 && !knight.CanUseCommand(elementSmite, out _),
                    $"HP {knight.HpCurr}, 총 지불 {paid}, 기대 {hpCost * 6 + 9}");
                yield return Play(knight, M.Basic, foe);
                Check("HP 1에서 자해 신호·직전 강타 후속 없음", knightCosts == 7 && !knight.CanUseCommand(echo, out _));
                yield return Play(knight, M.Wind);
                yield return Close(knight);
                Check("자기 회복과 강타 자원 분리", knight.HpCurr == 1 + Mathf.RoundToInt(knight.HpMax * .25f)
                    && knight.CommandCharges(knight.CommandData(M.Wind)) == 0 && M.Remaining(knight, smite) == 0);
                knight.RestoreHpOutsideCombat(knight.HpMax);
                if (_yvFailures.Count > 0) yield break;
                // 휴식 충전이 전부 소진된 마리의 긴급 치유와 가디언의 엄호는 독립한다.
                marie.CastPassiveCode();
                var heals = marie.CommandActions.Where(Unit.IsRestCommand).ToList();
                Check("마리 디바인 횟수 소진", heals.Count >= 2 && heals.All(a => marie.CommandCharges(a) == 0));
                yield return Open(guard);
                ally.ModifyHp(ally.HpMax / 3);
                yield return Play(guard, M.Taunt);
                Check("도발 및 고유 긴급 치유", guard.CombatEffects().Any(f => f.TargetPriorityAdditiveModifier(guard) == 100)
                    && emergencies == 1 && heals.All(a => marie.CommandCharges(a) == 0),
                    $"긴급 치유 {emergencies}, 우선도 {guard.CommandPriority}");
                ally.ModifyHp(ally.HpMax / 3);
                yield return Play(guard, M.Cover, ally);
                yield return Play(guard, M.Pursuit, foe);
                Check("출혈이 없으면 맹독만 즉시 발동", woundHits.Count == 2 &&
                    woundHits[1].Attacker == scout && woundHits[1].DamageContext.DotKind == Dot.Poison &&
                    foe.GetStatus(5915) == venom && venom.RemainingTurns == poisonLife,
                    $"즉시 발동 {woundHits.Count}, 맹독 {venom?.RemainingTurns}");
                yield return Close(guard);
                Check("연속 명령에 긴급 치유 중복 없음", emergencies == 1, emergencies.ToString());
                var all = AttackTargetRouter.Prepare(foe, new[] { ally }, BaseEnums.CodeType.Normal,
                    new[] { DamageTag.NormalAttack, DamageTag.AllTarget });
                yield return all.ResolvePreAttack();
                var single = new[] { DamageTag.NormalAttack, DamageTag.SingleTarget };
                var first = AttackTargetRouter.Prepare(foe, new[] { ally }, BaseEnums.CodeType.Normal, single);
                yield return first.ResolvePreAttack();
                var second = AttackTargetRouter.Prepare(foe, new[] { ally }, BaseEnums.CodeType.Normal, single);
                yield return second.ResolvePreAttack();
                Check("광역 제외·첫 단일만 엄호", all.Targets.SingleOrDefault() == ally &&
                    first.Targets.SingleOrDefault() == guard && second.Targets.SingleOrDefault() == ally);
                var probe = CfNormalProbe(foe);
                float multiplier = guard.CombatEffects().Aggregate(1f,
                    (v, effect) => v * effect.ReceivingDamageModifier(guard, probe));
                Check("도발과 엄호 직접 피해 계수", Mathf.Abs(multiplier - .3f) < .0001f, multiplier.ToString("F4"));
            }
            finally
            {
                if (scout != null)
                {
                    scout.RemoveListener<EventContext>(BaseEnums.UnitEventType.OnNormalActionResolved, Normal);
                    scout.RemoveListener<EventContext>(BaseEnums.UnitEventType.OnTurnEnd, Ended);
                }
                Unit.AnyDamageDealt -= Hit;
                Unit.AnyNegativeStatusGranted -= Grant;
                Unit.AnyElementalReaction -= React;
                Unit.AnyHealed -= Heal;
                HealthCost.AnyPaid -= Paid;
                scheduler.EndRound();
                scheduler.DebugManualCommandInput = manual;
                CommandBattle.ForceAutomatic = automatic;
                DebugMode.AllyInvincible = allySafe;
                DebugMode.EnemyInvincible = enemySafe;
                game.enabled = wasEnabled;
                game.DebugResetBattle();
                run.RestoreDebugSnapshot(original);
                ResolveOdysseyRecruitForVerification();
                OsFinish(wasEnabled);
            }
        }
    }
}
#endif
