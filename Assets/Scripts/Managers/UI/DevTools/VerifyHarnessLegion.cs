#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Linq;
using BaseClasses;
using Codes.Restored;
using Combat;
using Core;
using Effects.Buffs;
using Entities;
using UnityEngine;
using static BaseClasses.BaseEnums;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private static void LegionKill(Unit unit, Unit source)
            => unit.TakeDamage(new DamageContext(source, 1000000, CodeType.Effect, new() { DamageTag.TrueDamage }));

        private IEnumerator LegionManualStage(VerifyScenarioRequest config, int stage)
        {
            GameManager.Instance.enabled = true;
            yield return PrepareStage(config, stage, true, false, false);
            FreezeBattleForManualCapture();
            var game = GameManager.Instance;
            game.enabled = false;
            game.gameState = GameState.RoundInProgress;
            foreach (Unit hero in AliveAllies())
                foreach (var passive in hero.ActivePassiveCodes.ToList()) passive.StopCode();
            foreach (Unit unit in GridManager.Instance.enemyList.Concat(GridManager.Instance.heroList))
                unit.ClearUltimateResource();
        }

        private IEnumerator LegionScheduled(Action action)
        {
            var scheduler = GameManager.Instance.ActionScheduler;
            scheduler.BeginRound();
            bool done = false;
            scheduler.EnqueueAdditional(AliveAllies().First(), "legion_probe", "레기온 검증", () => { action(); done = true; });
            float deadline = Time.realtimeSinceStartup + 10f;
            while (!done && Time.realtimeSinceStartup < deadline)
            {
                scheduler.Tick(.1f);
                yield return null;
            }
            BaiumCheck("검증 행동 실제 실행", true, done);
        }

        private IEnumerator ScenarioLegionTheme(VerifyScenarioRequest config)
        {
            _yvFailures.Clear();
            var game = GameManager.Instance;
            bool wasEnabled = game.enabled;
            try
            {
                VerifyEnemyHpGrowth(game.dataManager.FetchEnemyDataList());
                foreach (var test in new[] { (8, 24), (9, 23), (16, 23), (17, 21), (24, 21), (25, 25), (33, 26), (41, 24), (56, 23) })
                {
                    yield return PrepareStage(config, test.Item1, false, false, false);
                    BaiumCheck($"{test.Item1}층 테마", test.Item2, game.RoundManager.CurrentThemeId);
                    var snapshot = RunManager.Instance.CaptureDebugSnapshot();
                    var loaded = JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(snapshot));
                    SaveSystem.UpgradeProgression(loaded);
                    RunManager.Instance.RestoreDebugSnapshot(loaded);
                    yield return WaitForState(GameState.Preparation, 5f);
                    BaiumCheck($"{test.Item1}층 저장 복원 테마", test.Item2, game.RoundManager.CurrentThemeId);
                }

                var layouts = new[]
                {
                    "1,1=11030;1,2=11030;1,3=11030;2,1=11035;2,2=11035",
                    "1,1=11030;1,2=11030;1,3=11031;1,4=11031;2,1=11035",
                    "1,1=11031;1,2=11031;1,3=11031;2,1=11036",
                    "1,1=11033;1,2=11033;1,3=11030;1,4=11030;2,1=11035;2,2=11035",
                    "1,1=11032;1,2=11032;1,3=11031;1,4=11031;2,1=11037",
                    "1,1=11034;1,2=11030;1,3=11030;1,4=11030;2,1=11036;2,2=11038",
                    "1,1=11032;1,2=11033;1,3=11033;1,4=11031;2,1=11035;2,2=11037"
                };
                // Lv.1은 성장분 0이므로 hpBase 합계가 그대로 유지된다.
                int[] hp = { 840, 950, 840, 1060, 1150, 1260, 1220 };
                // Lv.9: 개체별 RoundToInt(hpBase + hpGrowth × (8 × 0.6))를 합산한다.
                int[] hp9 = { 1172, 1324, 1165, 1474, 1596, 1754, 1691 };
                var data = game.dataManager.FetchEnemyDataList().enemies;
                for (int slot = 1; slot <= 7; slot++)
                {
                    yield return PrepareStage(config, 8 + slot, false, false, false);
                    var enemies = AliveEnemies().OrderBy(unit => unit.currentCell.xPos).ThenBy(unit => unit.currentCell.yPos).ToList();
                    BaiumCheck($"레기온 {slot} ID·열·수", layouts[slot - 1],
                        string.Join(";", enemies.Select(unit => $"{unit.currentCell.xPos},{unit.currentCell.yPos}={unit.ID}")));
                    BaiumCheck($"레기온 {slot} 묶음 레벨", true, enemies.All(unit => unit.Level == 9));
                    BaiumCheck($"레기온 {slot} Lv.9 총 체력", hp9[slot - 1], enemies.Sum(unit => unit.HpMax));
                    foreach (Unit enemy in enemies)
                    {
                        enemy.DebugSetLevel(1);
                        BaiumCheck($"{enemy.ID} Lv.1 체력", (int)data.Single(row => row.id == enemy.ID).hpBase, enemy.HpMax);
                    }
                    BaiumCheck($"레기온 {slot} Lv.1 총 체력", hp[slot - 1], enemies.Sum(unit => unit.HpMax));
                }

                var legion = data.Where(row => row.themeId == 23).Select(row => row.id).ToHashSet();
                var allies = game.unitDataList.units.Select(row => row.id).ToHashSet();
                var theme = game.dataManager.FetchStageThemeDataList().stageThemes.Single(row => row.id == 23);
                BaiumCheck("레기온 적 11종·아군 ID 제외", true,
                    legion.Count == 11 && !legion.Contains(12006) && !legion.Contains(12007) && !legion.Overlaps(allies));
                BaiumCheck("레기온 모든 편성 ID", true, theme.stagePatterns.SelectMany(row => row.patterns)
                    .SelectMany(pattern => pattern.frontIds.Concat(pattern.rearIds)).All(id => legion.Contains(id) && !allies.Contains(id)));

                yield return LegionManualStage(config, 14);
                var officer = AliveEnemies().Single(unit => unit.ID == 11034);
                var tribune = AliveEnemies().Single(unit => unit.ID == 11038);
                var hastati = AliveEnemies().First(unit => unit.ID == 11030);
                float attack = hastati.StatValue(StatType.Attack), speed = hastati.StatValue(StatType.Speed);
                LegionKill(officer, AliveAllies().First());
                BaiumCheck("센츄리온 공격 오라 즉시 사망 해제", true,
                    hastati.StatValue(StatType.Attack) < attack && !hastati.GetAllStatuses().Any(status => status.Caster == officer));
                LegionKill(tribune, AliveAllies().First());
                BaiumCheck("트리뷴 속도 오라 즉시 사망 해제", true, Mathf.Abs(speed - 8f - hastati.StatValue(StatType.Speed)) < .001f);

                yield return LegionManualStage(config, 16);
                var boss = GridManager.Instance.enemyList.Single(unit => unit.IsLegionCommander);
                var command = boss.ActivePassiveCodes.OfType<CaesarLegion>().Single();
                var kit = RestoredEnemyKit.Find(boss);
                BaiumCheck("카이사르 16·56·96·136층 처치 요구", "8/10/12/12",
                    string.Join("/", new[] { 16, 56, 96, 136 }.Select(kit.LegionCollapseCountAt)));
                var hero = AliveAllies().First();
                yield return CaptureStill("legion_caesar_four_guards_full_hp");
                BaiumCheck("카이사르 후열 y2·Lv16", "2/2/16", $"{boss.currentCell.xPos}/{boss.currentCell.yPos}/{boss.Level}");
                foreach (int type in new[] { 1, 2, 3 })
                    BaiumCheck($"대상 선택 {type} 카이사르 제외", false, Target.GetTargets(hero, type).Contains(boss));
                bool randomExcluded = true;
                for (int i = 0; i < 64; i++) randomExcluded &= !Target.GetRandomSingleEnemy(hero).Contains(boss);
                BaiumCheck("무작위 대상 카이사르 제외", true, randomExcluded);
                BaiumCheck("공통 필터 카이사르 제외", false, CombatTargets.AliveEnemies(hero).Contains(boss));
                int fullHp = boss.HpCurr;
                foreach (int tag in new[] { DamageTag.SingleTarget, DamageTag.AllTarget, DamageTag.BonusDamage, DamageTag.TrueDamage })
                {
                    var damage = new DamageContext(hero, 1000000, CodeType.Effect, new() { tag });
                    boss.TakeDamage(damage);
                    BaiumCheck($"카이사르 피해 차단 {tag}", "0/0", $"{damage.ResolvedDamage}/{damage.HpDamage}");
                }
                BaiumCheck("카이사르 직접 체력 불변", fullHp, boss.HpCurr);
                var debuff = BuffStatus.Create(74004, "legion_probe", "검증 약화", hero, boss,
                    new StatModifierEffect(StatType.Defense, -.15f, true), category: StatusCategory.Negative);
                debuff.SkipEffectHitRoll = true;
                debuff.SkipStatusResistanceRoll = true;
                BaiumCheck("확정 디버프도 면역", false, boss.TryAddStatus(debuff));
                BaiumCheck("확정 원소 부착도 면역", false, boss.GrantCombatElement(UnitElement.Pyro, source: hero, effectHitResolved: true));

                int deaths = 0;
                void Died(Unit unit, Unit killer) { if (unit.IsEnemy && !unit.IsSummon) deaths++; }
                Unit.AnyUnitDied += Died;
                try
                {
                    yield return LegionScheduled(() =>
                    {
                        LegionKill(CaesarLegion.Guards(boss).First(), hero);
                        BaiumCheck("1기 처치·7/8 체력", fullHp * 7 / 8, boss.HpCurr);
                        BaiumCheck("행동 중 보충 없음", 3, CaesarLegion.Guards(boss).Count);
                    });
                    BaiumCheck("행동 종료 후 4기 보충", 4, CaesarLegion.Guards(boss).Count);
                    var before = CaesarLegion.Guards(boss).ToList();
                    yield return LegionScheduled(() =>
                    {
                        foreach (Unit guard in before.Take(3)) LegionKill(guard, hero);
                        BaiumCheck("같은 광역 행동 3기·4/8 체력", fullHp * 4 / 8, boss.HpCurr);
                        BaiumCheck("광역 행동 중 새 개체 없음", 1, CaesarLegion.Guards(boss).Count);
                    });
                    BaiumCheck("광역 행동 종료 후 4기", 4, CaesarLegion.Guards(boss).Count);
                    var added = CaesarLegion.Guards(boss).Except(before).ToList();
                    BaiumCheck("새 개체 피격 없음·동일 레벨·마나0·버프없음", true,
                        added.Count == 3 && added.All(unit => unit.HpCurr == unit.HpMax && unit.Level == 16 && unit.ManaCurr == 0 && unit.ActiveStatuses.Count == 0));
                    for (int count = 4; count < 7; count++)
                        yield return LegionScheduled(() => LegionKill(CaesarLegion.Guards(boss).First(), hero));
                    BaiumCheck("7기째 카이사르 생존·1/8 체력", true, boss.isActive && boss.HpCurr == fullHp / 8);
                    // 마지막 처치 직후 EndRound가 파티를 복원하므로 원본 영웅은 여기서만 참조한다.
                    LegionKill(CaesarLegion.Guards(boss).First(), hero);
                    BaiumCheck("8기째 정확히 0", 0, boss.HpCurr);
                    BaiumCheck("남은 근위대 퇴각 처치 이벤트 없음", 8, deaths);
                    BaiumCheck("군단 붕괴 누적", 8, command.Collapsed);
                    BaiumCheck("즉시 전투 승리", true, game.gameState != GameState.RoundInProgress && game.gameState != GameState.GameOver);
                }
                finally { Unit.AnyUnitDied -= Died; }
            }
            finally { game.enabled = wasEnabled; }
            OsFinish(wasEnabled);
        }

        private void VerifyEnemyHpGrowth(EnemyDataList list)
        {
            BaiumCheck("적 초반 HP 설정·로더 연결", true,
                list.earlyHpGrowth != null && list.earlyHpGrowth.untilLevel == 32 &&
                Mathf.Approximately(list.earlyHpGrowth.scale, .6f) &&
                list.enemies.All(row => ReferenceEquals(row.earlyHpGrowth, list.earlyHpGrowth)));
            foreach (var test in new[] { (12042, 8, 2487f), (12042, 24, 4743f),
                (12042, 40, 7751f), (12042, 200, 99495f), (11901, 16, 332f), (11901, 32, 504.8f) })
            {
                var source = list.enemies.Single(row => row.id == test.Item1);
                var stats = new UnitStats();
                stats.Load(source);
                // HP = base + growth × (min(L-1,31) × 0.6 + max(0,L-32)) + late × max(0,L-start).
                BaiumCheck($"{test.Item1} Lv.{test.Item2} 초반 HP 공식", true,
                    Mathf.Abs(stats.LeveledBase(StatType.MaxHp, test.Item2) - test.Item3) < .02f);
                foreach (var setting in new[] { new EarlyHpGrowthData { untilLevel = 32, scale = 1f }, null })
                {
                    // 원본 데이터는 변경하지 않고 scale 1 / 설정 누락의 기존 공식 호환을 검사한다.
                    stats.Load(new EnemyData { hpBase = source.hpBase, hpGrowth = source.hpGrowth,
                        earlyHpGrowth = setting, lateGrowthStartLevel = source.lateGrowthStartLevel,
                        lateGrowth = source.lateGrowth });
                    float late = source.lateGrowth != null && source.lateGrowth.TryGetValue(StatType.MaxHp, out float value) ? value : 0f;
                    float original = source.hpBase + source.hpGrowth * (test.Item2 - 1) +
                        late * Mathf.Max(0, test.Item2 - source.lateGrowthStartLevel);
                    BaiumCheck($"{test.Item1} Lv.{test.Item2} HP {(setting == null ? "설정 누락" : "scale 1")} 기존 공식", true,
                        Mathf.Abs(stats.LeveledBase(StatType.MaxHp, test.Item2) - original) < .02f);
                }
            }
        }
    }
}
#endif
