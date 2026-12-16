#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Codes.Restored;
using Combat;
using Core;
using Entities;
using UnityEngine;
using static BaseClasses.BaseEnums;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private IEnumerator ScenarioColosseumSpecs(VerifyScenarioRequest config)
        {
            _yvFailures.Clear();
            var game = GameManager.Instance;
            int[] ids = { 11020, 11021, 11022, 11023, 11024, 11025, 12004, 13003 };
            var round = new RoundManager(game.dataManager);
            foreach (int stage in new[] { 41, 48, 49, 88, 89, 96 })
            {
                round.InitializeStage(stage);
                BaiumCheck("6테마 순환 " + stage, stage is 49 ? 24 : stage is 88 ? 26 : 22, round.CurrentThemeId);
            }
            foreach (int stage in new[] { 41, 56, 64, 80, 104 })
            {
                var saved = new RunSaveData { version = 18, currentStage = stage, currentRound = ProgressionLayout.ThemeOf(stage), gold = 9876,
                    triggeredEventIds = new() { "colosseum_before_the_crown" }, pendingEventIds = new() { "kept" } };
                SaveSystem.UpgradeProgression(saved);
                var copy = JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(saved));
                var legacy = new RoundManager(game.dataManager);
                legacy.RestoreThemeRotation(copy.themeRotationIds); legacy.InitializeStage(stage); legacy.RestoreTheme(saved.currentThemeId);
                int[] oldIds = { 24, 23, 21, 25, 26 };
                BaiumCheck("v18 진행·이력 보존 " + stage, true, copy.version == 19 && copy.gold == 9876 && copy.currentStage == stage &&
                    copy.pendingEventIds.SequenceEqual(new[] { "kept" }) && copy.triggeredEventIds.Count == 1 &&
                    legacy.CurrentThemeId == oldIds[(ProgressionLayout.ThemeOf(stage) - 1) % 5]);
                SaveSystem.UpgradeProgression(copy);
                BaiumCheck("저장 반복 이관·5테마 유지 " + stage, true, legacy.CaptureThemeRotation().SequenceEqual(copy.themeRotationIds));
            }
            for (int slot = 1; slot <= 8; slot++)
            {
                yield return PrepareStage(config, 40 + slot, false, false, false, 5);
                Unit enemy = AliveEnemies().Single();
                BaiumCheck("단독 편성·중앙·등급 " + slot, true, enemy.ID == ids[slot - 1] && enemy.currentCell.xPos == 1 &&
                    enemy.currentCell.yPos == 2 && enemy.UnitTier == (slot == 8 ? "boss" : "elite") &&
                    game.RoundManager.CurrentCombatKind == (slot == 8 ? StageKind.Boss : StageKind.Normal));
                BaiumCheck("SD5포즈·코드 연결 " + slot, true, enemy.currentCell.Card.StageProxy?.Frames?.Ready == true &&
                    enemy.ActiveNormalCode is ColosseumNormal && enemy.ActiveUltimateCode is ColosseumUltimate);
                BaiumCheck("승리 정산 보완 " + slot, slot == 8 ? 0 : 2, game.ColosseumClearCompensationKills);
                if (!Application.isBatchMode) { yield return WaitUnscaled(.2f); yield return CaptureStill("arena_prep_" + slot); }
            }
            // 실제 스케줄러로 일반·초월기와 상태 수명을 검사한다. 아군 패시브만 정지한 기능 fixture다.
            for (int slot = 1; slot <= 8; slot++)
            {
                yield return LegionManualStage(config, 40 + slot);
                Unit enemy = AliveEnemies().Single();
                foreach (Unit unit in AliveAllies().Append(enemy)) CfNoCrit(unit);
                CfEnsureEffectHit(enemy, AliveAllies());
                var hits = new List<DamageResolvedContext>();
                void Hit(DamageResolvedContext hit) { if (hit.Attacker == enemy) hits.Add(hit); }
                Unit.AnyDamageDealt += Hit;
                try
                {
                    yield return NordAction(enemy, ActionScheduler.ActionKind.Normal, s => s.AdvanceAction(enemy, 1));
                    BaiumCheck("일반 타격 수 " + slot, slot == 6 ? 2 : 1, hits.Count);
                    if (slot == 3) BaiumCheck("그물은 속도 감소·정화 대상", true,
                        hits[0].Target.HasStatusKey(ColosseumKit.NetKey) && !hits[0].Target.isControlled);
                    hits.Clear();
                    enemy.ClearUltimateResource();
                    yield return NordAction(enemy, ActionScheduler.ActionKind.Ultimate, _ => enemy.FillUltimateResource());
                    BaiumCheck("초월기 실제 완료 " + slot, true, ((BaseUltimateCode)enemy.ActiveUltimateCode).CompletedNormally);
                    BaiumCheck("초월기 타격 수 " + slot, slot == 6 ? 3 : slot >= 7 ? AliveAllies().Count : 1, hits.Count);
                    if (slot == 2) BaiumCheck("초월기 방어85% 인정", true, hits.All(h => Mathf.Abs(h.DamageContext.DefenseStatMultiplier - .85f) < .001f));
                    if (slot == 4) BaiumCheck("출혈2회·20%·재부여 갱신", true,
                        hits[0].Target.GetAllStatuses().Any(s => s.Key == ActionDot.Key(ActionDotKind.Bleed) && s.RemainingTurns == 2 && s.NormalActionDuration));
                    if (slot == 7)
                    {
                        var buff = enemy.GetAllStatuses().Single(s => s.Key == ColosseumKit.RallyKey);
                        BaiumCheck("공격 강화3회·해제 가능", true, buff.IsBeneficial && buff.RemainingTurns == 3 && buff.NormalActionDuration);
                        enemy.RemoveStatusByKey(ColosseumKit.RallyKey);
                        BaiumCheck("강화 실제 해제", false, enemy.HasStatusKey(ColosseumKit.RallyKey));
                    }
                }
                finally { Unit.AnyDamageDealt -= Hit; }
            }
            yield return LegionManualStage(config, 48);
            Unit boss = AliveEnemies().Single(), ally = AliveAllies().First();
            var trait = boss.ActivePassiveCodes.OfType<ColosseumResolve>().Single();
            int beforeKills = game.KillCount;
            boss.TakeDamage(new DamageContext(ally, boss.HpCurr / 2 + 1, CodeType.Effect, new() { DamageTag.TrueDamage }));
            int hp = boss.HpCurr;
            BaiumCheck("50% 투지는 추가 처치·회복·추가행동 없음", true, trait.Triggered && boss.HasStatusKey(ColosseumKit.ResolveKey) && game.KillCount == beforeKills);
            boss.Heal(boss.HpMax, boss);
            boss.TakeDamage(new DamageContext(ally, boss.HpCurr / 2 + 1, CodeType.Effect, new() { DamageTag.TrueDamage }));
            BaiumCheck("회복 후 재진입도 투지1개", 1, boss.GetAllStatuses().Count(s => s.Key == ColosseumKit.ResolveKey));
            trait.StopCode();
            BaiumCheck("투지 구독·상태 정리", false, boss.HasStatusKey(ColosseumKit.ResolveKey));
            game.DebugResetBattle();
            yield return LegionManualStage(config, 46);
            Unit flurry = AliveEnemies().Single();
            int cancelledHits = 0, resolved = 0;
            void Cancel(DamageResolvedContext hit)
            {
                if (hit.Attacker != flurry || hit.DamageContext.CodeType != CodeType.Normal) return;
                cancelledHits++;
                flurry.ControlStarts(new ControlContext(AliveAllies().First(), 1));
            }
            void Resolved(EventContext _) => resolved++;
            Unit.AnyDamageDealt += Cancel;
            flurry.AddListener(UnitEventType.OnNormalActionResolved, (Action<EventContext>)Resolved);
            try { yield return NordAction(flurry, ActionScheduler.ActionKind.Normal, s => s.AdvanceAction(flurry, 1)); }
            finally
            {
                Unit.AnyDamageDealt -= Cancel;
                flurry.RemoveListener(UnitEventType.OnNormalActionResolved, (Action<EventContext>)Resolved);
            }
            BaiumCheck("연격 중 제어는 남은 타격·정상 완료를 취소", true, cancelledHits == 1 && resolved == 0);
            yield return LegionManualStage(config, 48);
            boss = AliveEnemies().Single(); ally = AliveAllies().First();
            beforeKills = game.KillCount;
            boss.TakeDamage(new DamageContext(ally, boss.HpMax + 1, CodeType.Effect, new() { DamageTag.TrueDamage }));
            BaiumCheck("한 방 처치·추가 목숨 없음", true, !boss.isActive && game.KillCount == beforeKills + 1 && !boss.HasStatusKey(ColosseumKit.ResolveKey));
            // 전투 중 약한 아군 선택도 대상 불가를 우회하지 않는다.
            yield return PrepareStage(config, 45, false, false, false, 5);
            var allies = AliveAllies();
            foreach (Unit unit in allies) unit.RestoreHpOutsideCombat(unit.HpMax);
            Unit weak = allies.Last(); weak.ModifyHp(Mathf.Max(1, weak.HpMax / 2));
            BaiumCheck("추격은 현재 최저 HP 비율", weak, ColosseumKit.Pick(AliveEnemies().Single(), "Hunt"));
            var run = RunManager.Instance;
            weak.TryGrantRewardCode(601);
            var snapshot = run.CaptureDebugSnapshot();
            BaiumCheck("신규 저장의6테마 목록", true, snapshot.themeRotationIds.SequenceEqual(new[] { 24, 23, 21, 25, 26, 22 }));
            snapshot.version = 18; snapshot.currentStage = 80; snapshot.currentThemeId = 26;
            snapshot.triggeredEventIds.Add("theme_intro_26");
            run.RestoreDebugSnapshot(JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(snapshot)));
            yield return WaitForState(GameState.Preparation, 5);
            var restored = run.CaptureDebugSnapshot();
            BaiumCheck("v18 실제 복원은80층 츠치구모·동일 레벨", true, game.RoundManager.CurrentThemeId == 26 &&
                AliveEnemies().Single().ID == 13092 && AliveEnemies().Single().Level == 80 && restored.themeRotationIds.Count == 5);
            BaiumCheck("v18 실제 파티·HP·보상·재화 보존", true, restored.gold == snapshot.gold &&
                restored.heroUnits.Count == snapshot.heroUnits.Count && restored.heroUnits.All(u => snapshot.heroUnits.Any(old =>
                    old.unitId == u.unitId && old.level == u.level && old.currentHP == u.currentHP &&
                    old.activeRewardCodeSlots.SequenceEqual(u.activeRewardCodeSlots))));
            game.DebugResetBattle();
            game.RoundManager.RestoreThemeRotation(null);
            foreach (int stage in new[] { 41, 48 })
            {
                yield return PrepareStage(config, stage, false, false, false, 5);
                Unit hero = AliveAllies().First(); int heroId = hero.ID;
                int TotalExp(Unit unit) => Enumerable.Range(1, unit.Level - 1).Sum(Unit.RequiredExpForLevel) + unit.Exp;
                int exp = TotalExp(hero), gold = game.inventoryManager.Gold, kills = game.KillCount;
                game.enabled = false; game.StartRound(); game.AddBattleGoldBonus(.20f);
                Unit target = AliveEnemies().Single();
                target.TakeDamage(new DamageContext(hero, target.HpMax + 1, CodeType.Effect, new() { DamageTag.TrueDamage }));
                game.EndRoundByEnemyDefeat();
                hero = AliveAllies().Single(u => u.ID == heroId);
                BaiumCheck("승리 EXP 실지급 " + stage, stage == 41 ? 529 : 509, TotalExp(hero) - exp);
                BaiumCheck("골드 보완·20% 보너스1회 " + stage, stage == 41 ? 4980 : 2940, game.inventoryManager.Gold - gold);
                BaiumCheck("승리 보완은 처치 수를 늘리지 않음 " + stage, 1, game.KillCount - kills);
                game.uiManager.HideBattleResult(); game.DebugResetBattle(); game.enabled = true;
            }
            OsFinish(true);
        }

        private IEnumerator ScenarioColosseumCancellation(VerifyScenarioRequest config)
        {
            _yvFailures.Clear();
            foreach (bool ultimate in new[] { false, true })
            foreach (bool beforeHit in new[] { true, false })
            {
                yield return LegionManualStage(config, 46);
                Unit enemy = AliveEnemies().Single();
                Code code = ultimate ? enemy.ActiveUltimateCode : enemy.ActiveNormalCode;
                int hits = 0, resolved = 0;
                void Hit(DamageResolvedContext hit)
                {
                    if (hit.Attacker != enemy) return;
                    hits++;
                    if (!beforeHit && hits == 1) code.StopCode();
                }
                void Resolved(EventContext _) => resolved++;
                Unit.AnyDamageDealt += Hit;
                enemy.AddListener(UnitEventType.OnNormalActionResolved, (Action<EventContext>)Resolved);
                try
                {
                    code.CastCode();
                    if (beforeHit) code.StopCode();
                    yield return WaitUnscaled(1.5f);
                }
                finally
                {
                    Unit.AnyDamageDealt -= Hit;
                    enemy.RemoveListener(UnitEventType.OnNormalActionResolved, (Action<EventContext>)Resolved);
                }
                BaiumCheck($"외부 취소 후 지연 타격 차단 {ultimate}/{beforeHit}", beforeHit ? 0 : 1, hits);
                BaiumCheck($"외부 취소 후 완료·시전 정리 {ultimate}/{beforeHit}", true, resolved == 0 && !enemy.isCasting &&
                    (!ultimate || !((BaseUltimateCode)code).CompletedNormally));
                BaiumCheck($"외부 취소 후 접촉 모션 복귀 {ultimate}/{beforeHit}", false, enemy.currentCell.Card.IsContactMotion);
            }
            yield return LegionManualStage(config, 46);
            Unit pausedEnemy = AliveEnemies().Single(); int pausedHits = 0;
            void Pause(DamageResolvedContext hit)
            {
                if (hit.Attacker != pausedEnemy) return;
                pausedHits++;
                if (pausedHits == 1) DebugMode.SetTimeScale(0);
            }
            Unit.AnyDamageDealt += Pause;
            try
            {
                pausedEnemy.ActiveNormalCode.CastCode();
                float deadline = Time.realtimeSinceStartup + 5;
                while (pausedHits == 0 && Time.realtimeSinceStartup < deadline) yield return null;
                yield return WaitUnscaled(.35f);
                BaiumCheck("일시정지 중 연격·피해 정지", 1, pausedHits);
                DebugMode.SetTimeScale(5);
                yield return WaitUnscaled(1.5f);
                BaiumCheck("재개 후 남은1타만 처리", 2, pausedHits);
            }
            finally { Unit.AnyDamageDealt -= Pause; DebugMode.SetTimeScale(5); }
            GameManager.Instance.DebugResetBattle(); OsFinish(true);
        }

        private IEnumerator ScenarioColosseumVisual(VerifyScenarioRequest config)
        {
            _yvFailures.Clear();
            foreach (int stage in new[] { 46, 47, 48 })
            {
                yield return LegionManualStage(config, stage);
                Unit enemy = AliveEnemies().Single();
                DebugMode.SetTimeScale(1);
                yield return CaptureActionWindowRealtimeAtInterval("arena_motion_" + stage, 3f, .10f, () =>
                {
                    if (stage == 46) enemy.ActiveNormalCode.CastCode();
                    else { enemy.FillUltimateResource(); enemy.CastUltimateCode(); }
                });
                BaiumCheck("실제 표시 행동 종료 " + stage, false, enemy.isCasting);
            }
            GameManager.Instance.DebugResetBattle(); OsFinish(true);
        }

        [Serializable] private sealed class ArenaCampaignRow
        {
            public string party, outcome, rest;
            public int stage, seed, goldBefore, goldAfter, levelsBefore, levelsAfter, foodBefore, foodAfter, kills, enemyDeaths, maxEnemies;
            public float cycles;
            public JapanAffinityUnit[] before, after;
        }

        private IEnumerator ScenarioColosseumCampaign(VerifyScenarioRequest config)
        {
            var game = GameManager.Instance;
            int[] seeds = config.balanceSeeds.Length > 0 ? config.balanceSeeds : new[] { 6112021 };
            foreach (int seed in seeds)
            {
                yield return BuildFreshRun(ResolveLineup(config));
                yield return PrepareStage(new VerifyScenarioRequest { partyLevel = 41, timeScale = 5 }, 41, false, false, false, 5);
                foreach (Unit unit in AliveAllies())
                {
                    foreach (int id in AffinityBuild(unit.ID, "")) unit.TryGrantRewardCode(id);
                    unit.RestoreHpOutsideCombat(unit.HpMax);
                }
                using var random = CombatRandom.BeginSeed(seed);
                UnityEngine.Random.InitState(seed);
                for (int stage = 41; stage <= 48; stage++)
                {
                    var grid = GridManager.Instance;
                    var party = grid.heroList.Where(u => u != null && !u.IsEnemy && u.currentCell != null && !grid.IsBenchCell(u.currentCell)).ToList();
                    var row = new ArenaCampaignRow { party = config.balanceLabel, stage = stage, seed = seed, rest = "none",
                        foodBefore = game.inventoryManager.FoodUnits, goldBefore = game.inventoryManager.Gold, levelsBefore = party.Sum(u => u.Level) };
                    if (party.Any(u => !u.isActive || u.HpCurr / (float)u.HpMax < .65f))
                    {
                        if (party.Any(u => !u.isActive) || game.ShortRestCharges == 0)
                        { if (game.TryLongRest()) row.rest = "long"; }
                        else if (game.TryShortRest()) row.rest = "short";
                    }
                    row.foodAfter = game.inventoryManager.FoodUnits;
                    row.before = party.Select(AffinitySnapshot).ToArray();
                    int kills = game.KillCount;
                    void Died(Unit target, Unit source) { if (target.IsEnemy && !target.IsSummon) row.enemyDeaths++; }
                    Unit.AnyUnitDied += Died;
                    try
                    {
                        DebugMode.SuiteRunning = false; DebugMode.AllyInvincible = DebugMode.EnemyInvincible = false;
                        game.enabled = true; game.StartRound();
                        float deadline = Time.realtimeSinceStartup + 120;
                        while (game.gameState == GameState.RoundInProgress && Time.realtimeSinceStartup < deadline)
                        {
                            row.maxEnemies = Mathf.Max(row.maxEnemies, AliveEnemies().Count);
                            yield return null;
                        }
                        row.cycles = game.ActionScheduler.ReferenceCyclesElapsed;
                        row.outcome = game.gameState == GameState.RoundEnd ? "win" : game.gameState == GameState.GameOver ? "loss" : "timeout";
                        row.goldAfter = game.inventoryManager.Gold; row.kills = game.KillCount - kills;
                        if (row.outcome == "win")
                            BaiumCheck("콜로세움 기본 골드 정산 " + stage, stage < 48 ? 50 + 100 * stage : 50 + 50 * stage,
                                row.goldAfter - row.goldBefore);
                        row.after = grid.heroList.Where(u => u != null && !grid.IsBenchCell(u.currentCell)).Select(AffinitySnapshot).ToArray();
                        row.levelsAfter = row.after.Sum(u => u.level);
                        File.AppendAllText(Path.Combine(_requestDirectory, "arena-campaign.jsonl"), JsonUtility.ToJson(row) + Environment.NewLine);
                        RecordMechanic("연속8전 " + row.party + "/" + stage + "/" + seed, "실제 단독전·처치·정산1회", row.outcome,
                            row.outcome != "timeout" && row.maxEnemies <= 1 && (row.outcome != "win" || row.kills == 1 && row.enemyDeaths == 1));
                    }
                    finally { Unit.AnyUnitDied -= Died; DebugMode.SuiteRunning = true; }
                    if (row.outcome != "win") break;
                    game.uiManager.HideBattleResult(); game.uiManager.HideRewardPanel();
                    if (stage == 48) break;
                    RunManager.Instance.AdvanceToNextStage();
                    yield return WaitForState(GameState.Preparation, 5);
                }
                game.DebugResetBattle();
            }
            OsFinish(true);
        }
    }
}
#endif
