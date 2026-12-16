#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Linq;
using BaseClasses;
using Combat;
using Core;
using Entities;
using UnityEngine;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private IEnumerator ScenarioBattleEnrage(VerifyScenarioRequest config)
        {
            _yvFailures.Clear();
            bool wasEnabled = true;
            yield return YvPrepareScene(config, value => wasEnabled = value);
            var game = GameManager.Instance;
            var rule = game.ActionScheduler.Enrage;
            var savedOverride = BattleEnrage.MeasurementOverride;
            Unit enemy = AliveEnemies().First(), ally = AliveAllies().First();
            void Check(string label, bool pass, string actual = "")
                => YvCheck("격앙 " + label, "데이터·AV 경계·공통 전투 경로", actual, pass);
            try
            {
                BattleEnrage.MeasurementOverride = null;
                var defaults = BattleEnrage.Resolve();
                foreach (Unit unit in new[] { enemy, ally })
                {
                    foreach (var passive in unit.ActivePassiveCodes.ToList()) passive.StopCode();
                    foreach (var status in unit.GetAllStatuses().ToList()) unit.RemoveStatus(status);
                    unit.RemoveShield(unit.ShieldCurr);
                }
                rule.End();
                ally.ModifyHp(1); ally.Heal(100); int baselineHeal = ally.HpCurr - 1;
                ally.AddShield(100); int baselineShield = ally.ShieldCurr;
                ally.RemoveShield(ally.ShieldCurr);
                float attack = enemy.StatValue(BaseEnums.StatType.Attack);
                float special = enemy.StatValue(BaseEnums.StatType.SpecialAttack);
                float hpRatio = (float)enemy.HpCurr / enemy.HpMax;
                rule.Begin(StageKind.Normal);
                rule.Advance(defaults.normalStartAv - .01f);
                Check("시작 전 0중첩", rule.MaxStacks == 0 && !enemy.HasStatusKey(BattleEnrage.StatusKey));
                float previousAttack = attack, previousSpecial = special, attackDelta = 0, specialDelta = 0;
                for (int k = 0; k < 4; k++)
                {
                    rule.Advance(defaults.normalStartAv + defaults.stepAv * k);
                    Check("시작+step×" + k, rule.MaxStacks == k + 1, rule.MaxStacks.ToString());
                    float currentAttack = enemy.StatValue(BaseEnums.StatType.Attack), currentSpecial = enemy.StatValue(BaseEnums.StatType.SpecialAttack);
                    if (k == 0) { attackDelta = currentAttack - previousAttack; specialDelta = currentSpecial - previousSpecial; }
                    Check("최종 스탯 선형 가산 " + k, Mathf.Abs(currentAttack - previousAttack - attackDelta) < .02f &&
                        Mathf.Abs(currentSpecial - previousSpecial - specialDelta) < .02f);
                    previousAttack = currentAttack; previousSpecial = currentSpecial;
                }
                Check("첫 실제 적용 AV", rule.FirstAv == defaults.normalStartAv);
                var marker = enemy.GetAllStatuses().Single(s => s.Key == BattleEnrage.StatusKey);
                Check("공격력·특공 가산", marker.Effects.Sum(e => e.EffectObject.StatPercentModifier(enemy, BaseEnums.StatType.Attack)) == defaults.atkPerStack * 4 &&
                    marker.Effects.Sum(e => e.EffectObject.StatPercentModifier(enemy, BaseEnums.StatType.SpecialAttack)) == defaults.atkPerStack * 4 &&
                    enemy.StatValue(BaseEnums.StatType.Attack) > attack && enemy.StatValue(BaseEnums.StatType.SpecialAttack) > special);
                Check("체력 비율 유지", Mathf.Abs((float)enemy.HpCurr / enemy.HpMax - hpRatio) < .001f);
                float cut = Mathf.Pow(1 - defaults.sustainCutPerStack, 4);
                ally.ModifyHp(1); ally.Heal(100);
                Check("아군 치유 감소", Mathf.Abs(ally.HpCurr - 1 - Mathf.RoundToInt(baselineHeal * cut)) <= 1);
                ally.AddShield(100);
                Check("아군 보호막 감소", Mathf.Abs(ally.ShieldCurr - Mathf.RoundToInt(baselineShield * cut)) <= 1);
                Check("적 치유 배율 유지", rule.SustainMultiplier(enemy) == 1);
                Check("중첩 표시", marker.DisplayStackCount == 4 && Managers.UI.Theme.StatusIcons.DisplayCount(marker) == 4);
                Check("긍정·디버프 제외", marker.Category == BaseEnums.StatusCategory.Positive && !marker.CountsAsDebuff && marker.IsBattleRule);
                enemy.RemoveStatus(marker); enemy.RemoveStatus(marker.StatusId); enemy.RemoveStatusByKey(BattleEnrage.StatusKey);
                Check("정화·해제 거부", enemy.HasStatusKey(BattleEnrage.StatusKey));
                // 사망 정리와 같은 컨테이너 정리 후 합류·부활 적용 입구를 재사용한다.
                enemy.RemoveBattleRuleStatus(BattleEnrage.StatusKey); rule.Apply(enemy);
                Check("재합류 현재 중첩", enemy.HasStatusKey(BattleEnrage.StatusKey));
                rule.End();
                Check("종료 정리", !enemy.HasStatusKey(BattleEnrage.StatusKey) && rule.SustainMultiplier(ally) == 1);
                rule.Begin(StageKind.Normal);
                Check("다음 전투 0부터", rule.MaxStacks == 0 && rule.FirstAv == null);
                var partial = "{\"normalStartAv\":123,\"atkPerStack\":0.25}";
                var merged = BattleEnrage.Resolve(partial);
                Check("plan 부분 덮어쓰기", merged.normalStartAv == 123 && merged.atkPerStack == .25f && merged.stepAv == defaults.stepAv && merged.enabled);
                BattleEnrage.MeasurementOverride = partial; rule.Begin(StageKind.Normal); rule.Advance(123);
                Check("plan 실제 적용", rule.MaxStacks == 1);
                BattleEnrage.MeasurementOverride = "{\"enabled\":false}";
                rule.Begin(StageKind.Boss); rule.Advance(3000);
                Check("enabled false", rule.MaxStacks == 0 && rule.FirstAv == null && !enemy.HasStatusKey(BattleEnrage.StatusKey));
                Check("보스 경계", BattleEnrage.StacksAt(defaults, StageKind.Boss, defaults.bossStartAv - .01f) == 0 &&
                    BattleEnrage.StacksAt(defaults, StageKind.MidBoss, defaults.bossStartAv) == 1);
            }
            finally
            {
                rule.End(); BattleEnrage.MeasurementOverride = savedOverride;
                game.enabled = wasEnabled;
            }
            OsFinish(true);
        }
    }
}
#endif
