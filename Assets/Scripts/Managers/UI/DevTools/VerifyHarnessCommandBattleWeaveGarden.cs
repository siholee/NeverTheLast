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

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private IEnumerator ScenarioCommandBattleWeaveGarden(VerifyScenarioRequest config)
        {
            _yvFailures.Clear(); bool enabled = true;
            yield return CommandPrepareScene(config, value => enabled = value);
            var game = GameManager.Instance; var scheduler = game.ActionScheduler;
            bool manual = scheduler.DebugManualCommandInput, automatic = CommandBattle.ForceAutomatic;
            var allies = AliveAllies(); var enemies = AliveEnemies();
            Unit neith = allies.FirstOrDefault(u => u.ID == 166), neph = allies.FirstOrDefault(u => u.ID == 164),
                atalante = allies.FirstOrDefault(u => u.ID == 165), nicol = allies.FirstOrDefault(u => u.ID == 168),
                eresh = allies.FirstOrDefault(u => u.ID == 167);
            void Check(string name, bool pass, string actual = "") => YvCheck("직조·정원 " + name, "확정 키트 계약", CommandObserved(pass, actual), pass);
            var hits = new List<DamageResolvedContext>();
            void Observe(DamageResolvedContext hit) => hits.Add(hit);
            UnitStatus Status(Unit unit, int id) => unit.GetAllStatuses().FirstOrDefault(s => s.Key == "command.skill." + id);
            int Eyes(Unit unit) => CommandWeaveGardenTrait.Eyes(neph, unit);
            try
            {
                if (neith == null || neph == null || atalante == null || nicol == null || eresh == null || enemies.Count != 3)
                { FailCurrent("직조·정원 166/164/165/168/167 편성과 고정 적3체 필요"); yield break; }
                TmQuiet(); CommandBattle.ForceAutomatic = false; scheduler.DebugManualCommandInput = true;
                foreach (var enemy in enemies)
                {
                    enemy.Stats.Set(BaseEnums.StatType.MaxHp, 1000000);
                    enemy.Stats.Set(BaseEnums.StatType.SpecialDefense, 1); enemy.RefreshAttributes(); enemy.RestoreHpOutsideCombat(enemy.HpMax);
                }
                foreach (var ally in allies) { CfNoCrit(ally); CfEnsureEffectHit(ally, enemies); }
                neith.CastPassiveCode(); neph.CastPassiveCode(); atalante.CastPassiveCode();
                Unit.AnyDamageDealt += Observe;
                var target = enemies[0];
                Check("공유 전자포·상처 벌리기 같은 정의", ReferenceEquals(neith.CommandData(30680), nicol.CommandData(30680)) &&
                    ReferenceEquals(neph.CommandData(30670), eresh.CommandData(30670)));
                Check("슬롯 최대4·빈 감전 사용 거부", neith.SpellSlotsMax == 4 && neph.SpellSlotsMax == 4 &&
                    !neith.CanUseCommand(neith.CommandData(30660), out var noShock) && noShock == "감전 대상 없음" &&
                    !neith.ExecuteCommand(neith.CommandData(30660), null) && neith.SpellSlotsRemaining == 4);
                ActionDot.Apply(nicol, target, ActionDotKind.Shock, inheritedHit: true);
                ActionDot.Apply(nicol, enemies[1], ActionDotKind.Shock, inheritedHit: true);
                Check("화살 감전2명만·자동 우선", neith.CommandCandidates(neith.CommandData(30660)).Count == 2 && neith.PickAutoCommand().code == 30660);
                hits.Clear(); yield return P2Command(neith, 30660);
                Check("화살 실제 감전 대상만 피해·특방20%2턴", hits.Where(h => h.Attacker == neith && h.DamageContext.CodeType == BaseEnums.CodeType.Normal).Select(h => h.Target).Distinct().Count() == 2 &&
                    enemies.Take(2).All(u => Status(u, 330660)?.Duration == 2 && Mathf.Abs(Status(u, 330660).Effects[0].EffectObject.StatPercentModifier(u, BaseEnums.StatType.SpecialDefense) + .2f) < .001f) &&
                    Status(enemies[2], 330660) == null && neith.SpellSlotsRemaining == 3);
                foreach (var enemy in enemies) { enemy.RemoveAllNegativeStatuses(); enemy.ResetCombatElements(); }
                neith.RecoverCommandCharges(true);
                // 지원 대상은 명시적으로 제출한다. P2Command의 자동 대상과 독립한다.
                IEnumerator Thread(Unit recipient)
                {
                    CommandBeginRound(); scheduler.DebugManualCommandInput = true;
                    scheduler.AdvanceAction(neith, 1); scheduler.Tick(.01f);
                    yield return CommandTickUntil(() => scheduler.IsWaitingForCommand && scheduler.CommandOwner == neith, "실 입력");
                    int count = scheduler.ActionCount;
                    Check("실 제출", scheduler.SubmitCommand(neith.CommandData(30661), recipient));
                    yield return CommandTickUntil(() => scheduler.ActionCount > count && !scheduler.IsPresenting && !neith.isCasting, "실 완료");
                }
                float plainPower = neith.SpAtkCurr, before = neph.SpAtkCurr;
                yield return Thread(neph);
                Check("비물·번개30%1턴·슬롯3", Status(neph, 30661)?.Duration == 1 && Mathf.Abs(neph.SpAtkCurr - before - plainPower * .3f) <= 1 && neith.SpellSlotsRemaining == 1);
                neph.BeginTurn(); Check("실 일반 대상1턴 만료", Status(neph, 30661) == null);
                neith.RecoverCommandCharges(true); before = nicol.SpAtkCurr; plainPower = neith.SpAtkCurr;
                yield return Thread(nicol);
                Check("번개45%2턴", Status(nicol, 30661)?.Duration == 2 && Mathf.Abs(nicol.SpAtkCurr - before - plainPower * .45f) <= 1);
                nicol.BeginTurn(); Check("강화 실1턴 뒤 유지", Status(nicol, 30661) != null);
                nicol.BeginTurn(); Check("강화 실2턴 만료", Status(nicol, 30661) == null);
                // 물 속성도 같은 공통 부품을 따른다. 원본 유닛 속성은 검사 후 즉시 복원한다.
                string oldElement = nicol.Element;
                try
                {
                    typeof(Unit).GetProperty(nameof(Unit.Element)).SetValue(nicol, "Hydro"); neith.RecoverCommandCharges(true); before = nicol.SpAtkCurr; plainPower = neith.SpAtkCurr;
                    yield return Thread(nicol);
                    Check("물45%2턴", Status(nicol, 30661)?.Duration == 2 && Mathf.Abs(nicol.SpAtkCurr - before - plainPower * .45f) <= 1);
                }
                finally { typeof(Unit).GetProperty(nameof(Unit.Element)).SetValue(nicol, oldElement); nicol.RemoveStatusByKey("command.skill.30661"); }
                neith.RecoverCommandCharges(true); nicol.FillUltimateResource();
                Check("준비된 번개 주딜러 실 자동 대상", neith.PickAutoCommand().code == 30661 && neith.PickAutoCommandTarget(neith.CommandData(30661)) == nicol);
                nicol.ClearUltimateResource();
                Check("준비 아군 없으면 전자포", neith.PickAutoCommand().code == 30680);
                CommandBeginRound(); scheduler.AdvanceAction(neith, 1); scheduler.Tick(.01f);
                yield return CommandTickUntil(() => scheduler.IsWaitingForCommand && scheduler.CommandOwner == neith, "자동 실 차례 열기");
                nicol.FillUltimateResource(); scheduler.DebugManualCommandInput = false; CommandBattle.ForceAutomatic = true;
                bool buffBeforeUltimate = false;
                void UltimateStarted(Unit unit) { if (unit == nicol) buffBeforeUltimate = Status(nicol, 30661) != null; }
                Unit.AnyUltimateCast += UltimateStarted;
                try { yield return CommandTickUntil(() => buffBeforeUltimate && nicol.ManaCurr == 0 && !nicol.isCasting && !scheduler.IsPresenting, "실 후 자동 초월"); }
                finally { Unit.AnyUltimateCast -= UltimateStarted; scheduler.DebugManualCommandInput = true; CommandBattle.ForceAutomatic = false; }
                Check("자동 실 실제 완료 후 대상 초월·슬롯3", buffBeforeUltimate && neith.SpellSlotsRemaining == 1);
                nicol.RemoveStatusByKey("command.skill.30661");
                foreach (var enemy in enemies) { enemy.RemoveAllNegativeStatuses(); enemy.ResetCombatElements(); }
                // 두 치명 특성 동시 활성: 감전/맹독의 담당자만 적용하고 컨텍스트 재진입은 무시한다.
                foreach (var unit in new[] { neith, atalante })
                { unit.RemoveStatusByKey("verify_cf_nocrit"); unit.Stats.Set(BaseEnums.StatType.CritRate, 1); unit.Stats.Set(BaseEnums.StatType.CritDamage, 9); unit.RefreshAttributes(); }
                foreach (var kind in new[] { ActionDotKind.Shock, ActionDotKind.Poison })
                foreach (var trigger in new[] { DotTriggerKind.Natural, DotTriggerKind.Immediate, DotTriggerKind.Derived })
                {
                    var dot = new DamageContext(eresh, 100, BaseEnums.CodeType.Effect, new()) { IsDamageOverTime = true, DotKind = kind, DotTrigger = trigger };
                    CommandDotCritical.Resolve(target, dot); CommandPhase4Trait.ResolvePoisonCritical(target, dot); target.TakeDamage(dot);
                    Check(kind + " " + trigger + " 고정50%·재판정 없음", dot.IsCrit && Mathf.Abs(dot.OutgoingDamageMultiplier - 1.5f) < .001f);
                }
                var bleed = new DamageContext(eresh, 100, BaseEnums.CodeType.Effect, new()) { IsDamageOverTime = true, DotKind = ActionDotKind.Bleed };
                CommandDotCritical.Resolve(target, bleed); Check("출혈 치명 제외", !bleed.IsCrit && bleed.OutgoingDamageMultiplier == 1);
                foreach (var unit in new[] { neith, atalante }) CfNoCrit(unit);
                foreach (var enemy in enemies) { enemy.RemoveAllNegativeStatuses(); enemy.ResetCombatElements(); }
                int raw = CommandParts.UltimateRawDamage(neith, neith.CommandUltimate);
                Check("초월 아군 특공 합80%", raw == Mathf.RoundToInt(CommandParts.Allies(neith).Sum(u => u.SpAtkCurr) * .8f));
                hits.Clear(); yield return P2Ultimate(neith);
                Check("초월 실제 전체 같은 합 피해·번개 시도", hits.Count(h => h.Attacker == neith && h.DamageContext.CodeType == BaseEnums.CodeType.Ultimate && h.DamageContext.Damage == raw) == 3 && neith.ManaCurr == 0 && enemies.All(e => e.HasAttachedElement(BaseEnums.UnitElement.Electro)));

                // 독안 최초 부여와 갱신, 실제 자연/즉시 피해. 기존 중립 정화 규칙을 보존한다.
                foreach (var enemy in enemies) { enemy.RemoveAllNegativeStatuses(); enemy.ResetCombatElements(); }
                var garden = neph.ActivePassiveCodesResolved().OfType<CommandWeaveGardenTrait>().Single(); garden.StopCode(); garden.CastCode();
                ActionDot.Apply(eresh, target, ActionDotKind.Poison, inheritedHit: true); Check("맹독 최초+1", Eyes(target) == 1);
                ActionDot.Apply(eresh, target, ActionDotKind.Poison, inheritedHit: true); Check("기간 갱신 추가 없음", Eyes(target) == 1);
                var poison = target.GetAllStatuses().SelectMany(s => s.Effects).Select(e => e.EffectObject).OfType<ActionDotEffect>().First(e => e.Kind == ActionDotKind.Poison);
                ActionDot.ResolveNaturalTick(target, poison); Check("자연1틱+1·소비 없음", Eyes(target) == 2);
                DamageOverTimeDetonation.Detonate(target, 1, neith); Check("즉시1틱+1", Eyes(target) == 3);
                target.RemoveAllNegativeStatuses(); target.RemoveAllBeneficialStatuses(); Check("중립 독안 정화·강화해제 보존", Eyes(target) == 3);
                ActionDot.Apply(nicol, target, ActionDotKind.Poison, inheritedHit: true); Check("정화 뒤 새 부여+1", Eyes(target) == 4);
                var nonPoison = new DamageContext(neith, 100, BaseEnums.CodeType.Effect, new()) { IsDamageOverTime = true, DotKind = ActionDotKind.Burn };
                target.TakeDamage(nonPoison); Check("다른 DOT 제외", Eyes(target) == 4);
                Check("독안4 개화 자동 대상", neph.PickAutoCommand().code == 30640 && neph.PickAutoCommandTarget(neph.CommandData(30640)) == target);
                int eyeRaw = CommandWeaveGardenTrait.EyeDamage(neph, 4, neph.CommandData(30640));
                hits.Clear(); yield return P2Command(neph, 30640);
                Check("개화 고정40%×4·독안 전부 삭제·슬롯1", hits.Any(h => h.Attacker == neph && h.Target == target && h.DamageContext.HasTag(DamageTag.TrueDamage) && h.DamageContext.Damage == eyeRaw && !h.DamageContext.IsCrit && !h.DamageContext.IsDamageOverTime) && Eyes(target) == 0 && neph.SpellSlotsRemaining == 3);
                foreach (var enemy in enemies) enemy.RemoveAllNegativeStatuses();
                Check("맹독 없음2+ 독무 자동", neph.PickAutoCommand().code == 30641);
                yield return P2Command(neph, 30641);
                Check("독무 실제 전체 맹독·각 독안1·슬롯3", enemies.All(e => e.HasStatusKey("poison") && Eyes(e) == 1) && neph.SpellSlotsRemaining == 0);
                Check("슬롯 부족 무료 폴백", !neph.CanUseCommand(neph.CommandData(30640), out _) && neph.PickAutoCommand().code == 30670);
                var expected = enemies.ToDictionary(e => e, e => CommandWeaveGardenTrait.EyeDamage(neph, Eyes(e), neph.CommandUltimate));
                hits.Clear(); yield return P2Ultimate(neph);
                Check("정원 대상별 고정 피해·독안 삭제", enemies.All(e => Eyes(e) == 0 && hits.Any(h => h.Attacker == neph && h.Target == e && h.DamageContext.HasTag(DamageTag.TrueDamage) && h.DamageContext.Damage == expected[e])) && neph.ManaCurr == 0);
                neph.RecoverCommandCharges(false); Check("짧은 휴식 슬롯+1", neph.SpellSlotsRemaining == 1);
                neph.RecoverCommandCharges(true); Check("긴 휴식 슬롯4", neph.SpellSlotsRemaining == 4);
                garden.StopCode(); ActionDot.ResolveNaturalTick(target, target.GetAllStatuses().SelectMany(s => s.Effects).Select(e => e.EffectObject).OfType<ActionDotEffect>().First(e => e.Kind == ActionDotKind.Poison));
                Check("특성 정지 후 독안 없음", Eyes(target) == 0);
                neith.ActivePassiveCodesResolved().OfType<CommandWeaveGardenTrait>().Single().StopCode();
                var absent = new DamageContext(eresh, 100, BaseEnums.CodeType.Effect, new()) { IsDamageOverTime = true, DotKind = ActionDotKind.Shock };
                CommandDotCritical.Resolve(target, absent); Check("네이트 정지 후 감전 치명 없음", !absent.IsCrit);
            }
            finally
            {
                Unit.AnyDamageDealt -= Observe;
                scheduler.EndRound(); scheduler.DebugManualCommandInput = manual; CommandBattle.ForceAutomatic = automatic;
                foreach (var unit in allies) { foreach (var passive in unit.ActivePassiveCodesResolved()) passive.StopCode(); unit.StopAllCoroutines(); unit.isCasting = false; }
                game.enabled = enabled; game.gameState = BaseEnums.GameState.Preparation;
            }
            OsFinish(enabled);
        }
    }
}
#endif
