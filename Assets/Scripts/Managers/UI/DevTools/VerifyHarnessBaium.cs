#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Combat;
using Core;
using Entities;
using UnityEngine;
using static BaseClasses.BaseEnums;
using Kind = Managers.ActionScheduler.ActionKind;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private void BaiumCheck(string name, object expected, object actual)
            => YvCheck(name, expected.ToString(), actual.ToString(), expected.Equals(actual));

        private IEnumerator ScenarioBaiumLayout(VerifyScenarioRequest config)
        {
            _yvFailures.Clear();
            var game = GameManager.Instance;
            var layouts = new[]
            {
                "1,1=11062;1,2=11062;1,3=11062;2,1=11062;2,2=11062",
                "1,1=11086;1,2=11086",
                "1,1=11094;2,1=11102",
                "1,1=11062;2,1=11062;2,2=11062;2,3=11062;2,4=11062",
                "1,1=11078;1,2=11086",
                "1,1=11110;2,1=11102",
                "2,1=11102;2,2=11102",
                "1,1=12042"
            };
            BaiumCheck("운영 적 로스터", "11062,11078,11086,11094,11102,11110,12042",
                string.Join(",", game.dataManager.FetchEnemyDataList().enemies.Where(enemy => enemy.themeId == 24).Select(enemy => enemy.id).OrderBy(id => id)));
            foreach (int stage in new[] { 1, 2, 3, 4, 5, 6, 7, 8, 25, 32, 49, 50, 56 })
            {
                yield return PrepareStage(config, stage, false, false, false);
                int slot = (stage - 1) % 8 + 1;
                var round = game.RoundManager;
                BaiumCheck($"{stage}층 바이움·슬롯·종류", $"24/바이움/{(stage - 1) / 8 + 1}/{slot}/8/{(slot == 8 ? StageKind.Boss : StageKind.Normal)}/False/False",
                    $"{round.CurrentThemeId}/{round.CurrentThemeName}/{round.Round}/{round.StageInRound}/{round.SlotsInCurrentTheme}/{round.CurrentCombatKind}/{round.IsCurrentRestStage}/{round.IsCurrentFixedBossStage}");
                var enemies = AliveEnemies().OrderBy(enemy => enemy.currentCell.xPos).ThenBy(enemy => enemy.currentCell.yPos).ToList();
                BaiumCheck($"{stage}층 적 좌표", layouts[slot - 1], string.Join(";", enemies.Select(enemy => $"{enemy.currentCell.xPos},{enemy.currentCell.yPos}={enemy.ID}")));
                int expectedLevel = slot == 8 ? stage : stage - slot + 1;
                BaiumCheck($"{stage}층 적 레벨", string.Join(",", enemies.Select(_ => expectedLevel)),
                    string.Join(",", enemies.Select(enemy => enemy.Level)));
                if (stage == 1)
                    BaiumCheck("프리즘 다섯 기의 개체 기초 스탯", true, enemies.Count == 5 && enemies.All(enemy =>
                        enemy.HpMax == 170 && enemy.AtkCurr == 71 && enemy.SpAtkCurr == 48 && enemy.DefCurr == 19 &&
                        enemy.SpDefCurr == 28 && enemy.SpeedCurr == 90 && enemy.ManaMax == 80));
            }

            // HP = 1500 + 235 × (31 × 0.6 + L - 32) + 1692 × max(0, L - 168).
            foreach (var check in new[] { (168, 37831, 12172, 302.75f), (176, 53247, 18028, 344.75f), (496, 669887, 252268, 2024.75f) })
            {
                yield return PrepareStage(config, 8, false, false, false);
                var crusher = AliveEnemies().Single();
                crusher.DebugSetLevel(check.Item1);
                BaiumCheck($"{check.Item1}층 분쇄자 체력", check.Item2, crusher.HpMax);
                BaiumCheck($"{check.Item1}층 분쇄자 공격력", check.Item3, crusher.AtkCurr);
                BaiumCheck($"{check.Item1}층 분쇄자 속도", check.Item4, crusher.SpeedCurr);
            }

            yield return PrepareStage(config, 8, false, false, false);
            var run = RunManager.Instance;
            var hero = AliveAllies().First();
            int heroId = hero.ID;
            int hp = hero.HpMax / 2;
            hero.ModifyHp(hp);
            BaiumCheck("전진 전 체력 준비", hp, hero.HpCurr);
            run.AdvanceToNextStage();
            yield return WaitForState(GameState.Preparation, 5f);
            yield return WaitUnscaled(0.3f);
            BaiumCheck("보스 다음 전진", "9/1/Preparation", $"{game.RoundManager.Stage}/{game.RoundManager.StageInRound}/{game.gameState}");
            BaiumCheck("바이움 경계 자동 회복 없음", hp, AliveAllies().FirstOrDefault(unit => unit.ID == heroId)?.HpCurr ?? -1);

            foreach (var test in new[] { (15, 33, 33), (16, 32, 32), (17, 33, 33), (17, 34, 33), (17, 35, 33), (17, 68, 65), (17, 69, 65) })
            {
                var save = new RunSaveData { version = test.Item1, currentStage = test.Item2, currentThemeId = 23, gold = 314,
                    pendingEventIds = new List<string> { "old_pending" }, triggeredEventIds = new List<string> { "old_completed" } };
                SaveSystem.UpgradeProgression(save);
                SaveSystem.UpgradeProgression(save);
                BaiumCheck($"v{test.Item1} 저장 {test.Item2}층 이관", $"19/{test.Item3}/{(test.Item3 - 1) / 8 + 1}/24/314/0/old_completed",
                    $"{save.version}/{save.currentStage}/{save.currentRound}/{save.currentThemeId}/{save.gold}/{save.pendingEventIds.Count}/{string.Join(",", save.triggeredEventIds)}");
            }
            var snapshot = run.CaptureDebugSnapshot();
            snapshot.version = 17;
            snapshot.currentStage = 34;
            snapshot.currentThemeId = 23;
            snapshot.gold = 314;
            run.RestoreDebugSnapshot(snapshot);
            yield return WaitForState(GameState.Preparation, 5f);
            yield return WaitUnscaled(0.3f);
            BaiumCheck("v17 고정 보스 저장 실제 복원", $"33/1/23/314/{hp}",
                $"{game.RoundManager.Stage}/{game.RoundManager.StageInRound}/{game.RoundManager.CurrentThemeId}/{game.inventoryManager.Gold}/{AliveAllies().FirstOrDefault(unit => unit.ID == heroId)?.HpCurr ?? -1}");
            bool wasEnabled = game.enabled;
            try
            {
                yield return LegionManualStage(config, 8);
                yield return CaptureStill("baium_crusher_battle_stage_8");
            }
            finally { game.enabled = wasEnabled; }
            OsFinish(game.enabled);
        }

        private IEnumerator ScenarioBaiumKits(VerifyScenarioRequest config)
        {
            _yvFailures.Clear();
            var game = GameManager.Instance;
            foreach (var test in new[] { (2, 11086), (3, 11102), (6, 11110), (8, 12042) })
            {
                yield return PrepareStage(config, test.Item1, true, false, false);
                BaiumCheck($"{test.Item1}층 개전 보정 없음", true, AliveEnemies().All(enemy => !enemy.HasStatusKey(EnemyCombatBudget.StatusKey)));
                FreezeBattleForManualCapture();
                bool enabled = game.enabled;
                game.enabled = false;
                game.gameState = GameState.RoundInProgress;
                try
                {
                    var allies = AliveAllies();
                    var actor = AliveEnemies().FirstOrDefault(enemy => enemy.ID == test.Item2);
                    if (actor == null) { BaiumCheck($"{test.Item1}층 검사 적 스폰", test.Item2, -1); continue; }
                    foreach (Unit unit in allies)
                    {
                        foreach (var code in unit.ActivePassiveCodes) code.StopCode();
                        YvBoostEnemy(unit);
                        unit.ClearUltimateResource();
                    }
                    foreach (Unit enemy in AliveEnemies()) enemy.ClearUltimateResource();
                    CfNoCrit(actor);
                    if (actor.ID == 11086) CfEnsureEffectHit(actor, allies);
                    var damage = new List<DamageResolvedContext>();
                    void OnDamage(DamageResolvedContext hit) { if (hit.Attacker == actor && DirectAttack.IsDirect(hit.DamageContext)) damage.Add(hit); }
                    Unit.AnyDamageDealt += OnDamage;
                    try
                    {
                        if (actor.ID == 11086 || actor.ID == 11102)
                        {
                            yield return NordAction(actor, Kind.Normal, scheduler => scheduler.AdvanceAction(actor, 1));
                            var hit = damage.FirstOrDefault();
                            BaiumCheck($"{actor.ID} 일반행동 단일", true, damage.Count == 1 && hit.DamageContext.DamageTags.Contains(DamageTag.SingleTarget));
                            if (actor.ID == 11086)
                            {
                                BaiumCheck("늑대 일반 출혈", true, hit?.Target.HasStatusKey("bleed") == true);
                                hit?.Target.RemoveStatusByKey("bleed");
                            }
                            damage.Clear();
                        }
                        var positions = allies.ToDictionary(unit => unit, unit => (unit.currentCell.xPos, unit.currentCell.yPos));
                        var shields = AliveEnemies().ToDictionary(enemy => enemy, enemy => enemy.ShieldCurr);
                        yield return NordAction(actor, Kind.Ultimate, _ => actor.FillUltimateResource());
                        if (actor.ID == 11086)
                            BaiumCheck("늑대 초월 출혈", true, damage.Count == 1 && damage[0].Target.HasStatusKey("bleed"));
                        else if (actor.ID == 11102)
                        {
                            var primary = damage.Where(hit => hit.DamageContext.DamageTags.Contains(DamageTag.SingleTarget)).ToList();
                            BaiumCheck("사수 초월 본타 150%", true, primary.Count == 1 &&
                                primary[0].DamageContext.Damage == Mathf.RoundToInt(actor.StatValue(StatType.Attack) * 1.5f));
                            if (primary.Count == 1 && positions.TryGetValue(primary[0].Target, out var center))
                            {
                                var expected = positions.Where(pos => Mathf.Abs(pos.Value.xPos - center.xPos) +
                                    Mathf.Abs(pos.Value.yPos - center.yPos) == 1).Select(pos => pos.Key.ID).OrderBy(id => id).ToArray();
                                var wave = damage.Where(hit => hit.DamageContext.DamageTags.Contains(DamageTag.MultiTarget)).ToList();
                                BaiumCheck("사수 파장 상하좌우 대상", string.Join(",", expected), string.Join(",", wave.Select(hit => hit.Target.ID).OrderBy(id => id)));
                                BaiumCheck("사수 파장 55%, 대각·본타 제외", true, expected.Length > 0 && expected.Length < allies.Count - 1 &&
                                    wave.All(hit => hit.DamageContext.Damage == Mathf.RoundToInt(actor.StatValue(StatType.Attack) * 0.55f)));
                            }
                            else BaiumCheck("사수 파장 중심 좌표 확보", true, false);
                        }
                        else if (actor.ID == 11110)
                        {
                            int expected = Mathf.RoundToInt(actor.StatValue(StatType.Defense) * 1.1f);
                            BaiumCheck("선봉대 초월 전원 방어력 110% 보호막", string.Join(",", shields.Select(_ => expected)),
                                string.Join(",", shields.Select(pair => pair.Key.ShieldCurr - pair.Value)));
                            BaiumCheck("선봉대 초월 공격 없음", 0, damage.Count);
                        }
                        else
                        {
                            BaiumCheck("분쇄자 초월 전체 공격", true, damage.Count == allies.Count &&
                                damage.Select(hit => hit.Target).Distinct().Count() == allies.Count &&
                                damage.All(hit => hit.DamageContext.DamageTags.Contains(DamageTag.AllTarget)));
                        }
                    }
                    finally { Unit.AnyDamageDealt -= OnDamage; }
                }
                finally { game.enabled = enabled; }
            }
            OsFinish(game.enabled);
        }

        private IEnumerator ScenarioBaiumNatural(VerifyScenarioRequest config)
        {
            _yvFailures.Clear();
            var game = GameManager.Instance;
            int stage = Mathf.Max(1, config.stage);
            yield return PrepareStage(config, stage, false, false, false, 5f);
            using var seed = CombatRandom.BeginSeed(1107);
            var allies = AliveAllies().Select(unit => $"{unit.ID}:Lv{unit.Level}({unit.currentCell.xPos},{unit.currentCell.yPos})").ToArray();
            int normals = 0;
            void OnFinished(Unit unit, Kind kind) { if (kind == Kind.Normal) normals++; }
            ActionScheduler.AnyActionFinished += OnFinished;
            try
            {
                game.StartRound();
                float until = Time.realtimeSinceStartup + 70f;
                while (Time.realtimeSinceStartup < until && game.gameState is not GameState.RewardSelection and not GameState.GameOver)
                    yield return null;
            }
            finally { ActionScheduler.AnyActionFinished -= OnFinished; }
            bool completed = game.gameState is GameState.RewardSelection or GameState.GameOver;
            YvCheck($"{stage}층 자연 전투 종료", "RewardSelection 또는 GameOver",
                $"{game.gameState}; 일반행동 {normals}; 생존 {AliveAllies().Count}/{allies.Length}; 체력 {string.Join(",", AliveAllies().Select(unit => $"{unit.ID}:{unit.HpCurr}/{unit.HpMax}"))}; 시드 1107; {string.Join(" ", allies)}", completed && normals > 0);
            OsFinish(game.enabled);
        }
    }
}
#endif
