#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Linq;
using BaseClasses;
using Codes.Command;
using Combat;
using Core;
using Entities;
using Entities.View;
using Managers.UI.HUD;
using UnityEngine;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private IEnumerator ScenarioCommandBattleFleet(VerifyScenarioRequest config)
        {
            _yvFailures.Clear(); bool enabled = true;
            yield return CommandPrepareScene(config, value => enabled = value);
            var game = GameManager.Instance; var scheduler = game.ActionScheduler;
            bool manual = scheduler.DebugManualCommandInput, automatic = CommandBattle.ForceAutomatic;
            var allies = AliveAllies(); var enemies = AliveEnemies();
            Unit oct = allies.FirstOrDefault(u => u.ID == 101), agr = allies.FirstOrDefault(u => u.ID == 100),
                sei = allies.FirstOrDefault(u => u.ID == 1), sabah = allies.FirstOrDefault(u => u.ID == 3), gaudi = allies.FirstOrDefault(u => u.ID == 4);
            void Check(string name, bool pass, string actual = "") => YvCheck("함대 명령 " + name, "확정 키트 계약", CommandObserved(pass, actual), pass);
            try
            {
                if (oct == null || agr == null || sei == null || sabah == null || gaudi == null || enemies.Count != 3)
                { FailCurrent("함대 명령 전용 101/100/1/3/4 편성과 고정 적3체 필요"); yield break; }
                TmQuiet(); CommandBattle.ForceAutomatic = false; scheduler.DebugManualCommandInput = true;
                foreach (var enemy in enemies)
                { enemy.Stats.Set(BaseEnums.StatType.MaxHp, 1000000); enemy.Stats.Set(BaseEnums.StatType.SpecialDefense, 1); enemy.RefreshAttributes(); enemy.RestoreHpOutsideCombat(enemy.HpMax); }
                // TmQuiet은 고유 특성도 멈춘다. 검사할 특성만 다시 시작해 다른 보정과 격리한다.
                oct.CastPassiveCode(); agr.CastPassiveCode(); sei.CastPassiveCode();
                bool UltimateButtonEnabled()
                {
                    var hud = FindAnyObjectByType<BattleHud>();
                    hud?.CommandPanelForVerification?.Tick(true);
                    return hud?.CommandPanelForVerification?.CanSelectUltimate(oct) == true;
                }
                Check("최대200·필요100", oct.ManaMax == oct.UltimateManaRequired * 2 && oct.UltimateManaRequired == 100);
                oct.AddUltimateResource(99); Check("99 버튼 불가", !oct.CanCastUltimateCode() && !UltimateButtonEnabled());
                oct.AddUltimateResource(1); Check("100 버튼 가능", oct.CanCastUltimateCode() && UltimateButtonEnabled());
                var card = FindObjectsByType<UnitCardView>().FirstOrDefault(v => v.BoundUnit == oct);
                card?.Tick();
                Check("HUD 필요 마나 표식", card != null && card.GetComponentsInChildren<UnityEngine.UI.Image>(true).Any(i => i.name == "UltimateManaThreshold" && i.gameObject.activeSelf));
                oct.AddUltimateResource(50);
                scheduler.EndRound(); scheduler.BeginRound();
                Check("150 초월 예약", scheduler.RequestUltimate(oct));
                yield return CommandTickUntil(() => scheduler.ActionCount > 0 && !scheduler.IsPresenting && !oct.isCasting, "부분 소모 초월");
                Check("100만 소모·잔여50·버튼 꺼짐", oct.ManaCurr == 50 && !oct.CanCastUltimateCode());
                Check("다른 아군 초월1회 마나20", agr.ManaCurr == 20);
                oct.ClearUltimateResource();
                foreach (var enemy in enemies) enemy.ResetCombatElements();
                Check("땅고르기 공유 정의", ReferenceEquals(oct.CommandData(30010), sei.CommandData(30010)));
                yield return P2Command(oct, 30010);
                Check("옥타비아 바위 부착·결정 없음", enemies.Any(e => e.HasAttachedElement(BaseEnums.UnitElement.Geo)) && oct.GetCombatResource(CommandTrait.Crystals) == 0);
                Check("단일 기본마나12", oct.ManaCurr == Unit.ManaPerNormalAction);
                int crystals = sei.GetCombatResource(CommandTrait.Crystals);
                yield return P2Command(sei, 30010);
                Check("세이 결정 정상+1", sei.GetCombatResource(CommandTrait.Crystals) == crystals + 1);
                Check("검격 공유 정의", ReferenceEquals(agr.CommandData(30003), sabah.CommandData(30003)));
                foreach (var enemy in enemies) enemy.ResetCombatElements();
                agr.ClearUltimateResource(); yield return P2Command(agr, 30003);
                Check("마나형 검격 스택+1 무효", agr.ManaCurr == Unit.ManaPerNormalAction && enemies.Any(e => e.HasAttachedElement(BaseEnums.UnitElement.Electro)),
                    $"mana={agr.ManaCurr} expected={Unit.ManaPerNormalAction} electro={string.Join(",",enemies.Select(e=>e.HasAttachedElement(BaseEnums.UnitElement.Electro)))} skillElement={agr.CommandData(30003).element}");
                oct.ClearUltimateResource(); oct.RecoverCommandCharges(true);
                Check("적3·슬롯6 자동 눈보라", oct.PickAutoCommand()?.code == 30102);
                yield return P2Command(oct, 30101);
                Check("광역3명 마나1.8배·슬롯2", oct.ManaCurr == Mathf.RoundToInt(Unit.ManaPerNormalAction * 1.8f) && oct.SpellSlotsRemaining == 4);
                foreach (var enemy in enemies) enemy.ResetCombatElements();
                yield return P2Command(oct, 30102);
                Check("눈보라 슬롯4·얼음 부착", oct.SpellSlotsRemaining == 0 && enemies.Any(e => e.HasAttachedElement(BaseEnums.UnitElement.Cryo)));
                Check("슬롯 부족 비활성·실행 거부", !oct.CanUseCommand(oct.CommandData(30101), out _) && !oct.CanUseCommand(oct.CommandData(30102), out _) && !oct.ExecuteCommand(oct.CommandData(30101), null));
                oct.RecoverCommandCharges(false); Check("짧은 휴식+1", oct.SpellSlotsRemaining == 1);
                Check("슬롯1 자동 땅고르기", oct.PickAutoCommand()?.code == 30010);
                oct.RecoverCommandCharges(true); Check("긴 휴식6", oct.SpellSlotsRemaining == 6);
                // 동일한 고정3체 중 한 표적만 후보에서 잠시 제외해 실제 2명 적중을 비교한다.
                enemies[2].AddUntargetableSource();
                try
                {
                    oct.ClearUltimateResource();
                    Check("적2 자동 방출", oct.PickAutoCommand()?.code == 30101);
                    yield return P2Command(oct, 30101);
                    Check("광역2명 마나1.4배", oct.ManaCurr == Mathf.RoundToInt(Unit.ManaPerNormalAction * 1.4f));
                }
                finally { enemies[2].RemoveUntargetableSource(); }
                var aura = oct.CombatEffects().First(e => e.UltimateDamageBonus(oct) > 0);
                float oldSp = oct.StatValue(BaseEnums.StatType.SpecialAttack);
                oct.Stats.Set(BaseEnums.StatType.SpecialAttack, 100); oct.RefreshAttributes();
                Check("특공100 초월+10%", Mathf.Abs(aura.UltimateDamageBonus(oct) - .1f) < .001f);
                oct.Stats.Set(BaseEnums.StatType.SpecialAttack, 5000); oct.RefreshAttributes();
                Check("특공 증가 상한100%", Mathf.Abs(aura.UltimateDamageBonus(oct) - 1f) < .001f);
                oct.Stats.Set(BaseEnums.StatType.SpecialAttack, oldSp); oct.RefreshAttributes();
                var crit = oct.CombatEffects().First(e => e.CritDamageBonusAgainst(oct, enemies[0], BaseEnums.CodeType.Ultimate) > 0);
                Check("초월기만 치피15%p", Mathf.Abs(crit.CritDamageBonusAgainst(oct, enemies[0], BaseEnums.CodeType.Ultimate) - agr.StatValue(BaseEnums.StatType.CritDamage) * .3f) < .001f && crit.CritDamageBonusAgainst(oct, enemies[0], BaseEnums.CodeType.Normal) == 0 && crit.CritDamageBonusAgainst(oct, enemies[0], BaseEnums.CodeType.Special) == 0);
                agr.Stats.Set(BaseEnums.StatType.CritDamage, 1); agr.RefreshAttributes();
                Check("현재 치피 동적 반영", Mathf.Abs(crit.CritDamageBonusAgainst(oct, enemies[0], BaseEnums.CodeType.Ultimate) - .3f) < .001f);
                Check("전격전 자신 제외", !agr.CommandCandidates(agr.CommandData(30100)).Contains(agr));
                foreach (var ally in allies) ally.ClearUltimateResource();
                oct.AddUltimateResource(159); agr.RecoverCommandCharges(true);
                Check("80% 미만 전격전 자동 제외", agr.PickAutoCommand()?.code != 30100,
                    $"choice={agr.PickAutoCommand()?.code} octMana={oct.ManaCurr}/{oct.ManaMax} slots={agr.SpellSlotsRemaining}");
                oct.AddUltimateResource(1);
                var auto = agr.PickAutoCommand(); var blitz = agr.CommandData(30100);
                bool blitzUsable = agr.CanUseCommand(blitz, out string blitzReason);
                Check("80% 아군 전격전 자동 선택", auto?.code == 30100 && agr.PickAutoCommandTarget(blitz) == oct,
                    $"choice={auto?.code} target={agr.PickAutoCommandTarget(blitz)?.ID} octMana={oct.ManaCurr}/{oct.ManaMax} slots={agr.SpellSlotsRemaining} usable={blitzUsable} reason={blitzReason} candidates=[{string.Join(",",agr.CommandCandidates(blitz).Select(u=>$"{u.ID}:{u.ManaCurr}/{u.ManaMax}:{u.UltimateResourceType}"))}] rules=[" +
                    string.Join(";", ((System.Collections.Generic.List<CommandAutoRule>)typeof(Unit).GetField("_commandRules", System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(agr)).Select(r=>JsonUtility.ToJson(r))) + "]");
                int advances = 0;
                void Advanced(Unit unit, bool forward) { if (unit == oct && forward) advances++; }
                ActionScheduler.AnyActionOrderAdjusted += Advanced;
                try { yield return P2Command(agr, 30100); }
                finally { ActionScheduler.AnyActionOrderAdjusted -= Advanced; }
                Check("전격전100%·슬롯2 실제 실행", advances == 1 && scheduler.ActionProgress(oct) >= .999f && agr.SpellSlotsRemaining == 2);
                oct.ClearUltimateResource();
                agr.AddUltimateResource(40);
                Check("방패 공유 정의·자동 규칙", ReferenceEquals(agr.CommandData(30900), sei.CommandData(30900)) && ReferenceEquals(agr.CommandData(30900), gaudi.CommandData(30900)) && agr.PickAutoCommand()?.code == 30900);
                yield return P2Command(agr, 30900); Check("전원 방패", allies.All(u => u.ShieldCurr > 0));
                Check("방패 충족시 검격", agr.PickAutoCommand()?.code == 30003);
                foreach (var ally in allies) ally.ClearUltimateResource();
                yield return P2Ultimate(agr);
                Check("아그리파 전량 소모·자기 회복 없음", agr.ManaCurr == 0);
                Check("마나형 전원20%·옥타비아40·스택 무회복", allies.Where(u => u != agr && u.UltimateResourceType == BaseEnums.UltimateResourceType.Mana).All(u => u.ManaCurr == Mathf.RoundToInt(u.ManaMax * .2f)) && oct.ManaCurr == 40 && sabah.ManaCurr == 0);
                Check("공격·특공20%3턴", allies.All(u => u.GetAllStatuses().Count(s => (s.Key == "command.skill.31100" || s.Key == "command.skill.131100") && s.Duration == 3) == 2));
                // 실제 치명 피해까지 비교: 일반에는 오라가 없고 초월에는 아그리파 현재 치피의30%가 더해진다.
                oct.RemoveStatusByKey("verify_cf_nocrit"); oct.Stats.Set(BaseEnums.StatType.CritRate, 1); oct.RefreshAttributes();
                using (var log = new CfLog(allies))
                {
                    yield return P2Ultimate(oct);
                    int raw = Mathf.RoundToInt(Mathf.RoundToInt(oct.SpAtkCurr * oct.CommandUltimate.ratio) * (1 + oct.StatValue(BaseEnums.StatType.CritDamage) + agr.StatValue(BaseEnums.StatType.CritDamage) * .3f));
                    Check("연계 실제 초월 치명 컨텍스트", log.Dealt.Any(h => h.Attacker == oct && h.DamageContext.CodeType == BaseEnums.CodeType.Ultimate && h.DamageContext.IsCrit && Mathf.Abs(h.DamageContext.Damage - raw) <= 1));
                }
                Check("최대200 초월 후100잔여·버튼 유지·아그리파20", oct.ManaCurr == 100 && oct.CanCastUltimateCode() && agr.ManaCurr == 20);
                agr.ActivePassiveCodesResolved().OfType<CommandFleetTrait>().Single().StopCode();
                Check("오라 정지 즉시 무효", crit.CritDamageBonusAgainst(oct, enemies[0], BaseEnums.CodeType.Ultimate) == 0);
            }
            finally
            {
                scheduler.EndRound(); scheduler.DebugManualCommandInput = manual; CommandBattle.ForceAutomatic = automatic;
                foreach (var unit in allies) { foreach (var passive in unit.ActivePassiveCodesResolved()) passive.StopCode(); unit.StopAllCoroutines(); unit.isCasting = false; }
                game.enabled = enabled; game.gameState = BaseEnums.GameState.Preparation;
            }
            OsFinish(enabled);
        }
    }
}
#endif
