#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BaseClasses;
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
        [Serializable]
        private sealed class JapanAffinityUnit
        {
            public int id, level, x, y, hp, maxHp, shield, mana;
            public float attack, specialAttack, defense, specialDefense, speed, crit, critDamage;
            public int[] rewardCodes;
        }

        [Serializable]
        private sealed class JapanAffinityContribution
        {
            public int id, normals, ultimates, directHits, directDamage, dotDamage, reactionDamage, healing, commandedHits, commandedDamage;
        }

        [Serializable]
        private sealed class JapanAffinityResult
        {
            public string party, build, variant, outcome;
            public int stage, seed, level, actions, allyActions, enemyActions, enemyUltimates, allyDeaths;
            public int directHits, dotHits, reactionHits, directDamage, dotDamage, reactionDamage, enemyDamage, healing;
            public int windProtectedHits, windExposedHits, amplifications;
            public int[] enemyUltimatePressure;
            public bool finished, won;
            public float cycles, actionValue, cycleLimitAv, seconds, hpRatio;
            public JapanAffinityUnit[] alliesBefore, alliesAfter, enemiesBefore, enemiesAfter;
            public JapanAffinityContribution[] contributions;
        }

        private static JapanAffinityUnit AffinitySnapshot(Unit unit) => new()
        {
            id = unit.ID, level = unit.Level, x = unit.currentCell?.xPos ?? 0, y = unit.currentCell?.yPos ?? 0,
            hp = unit.HpCurr, maxHp = unit.HpMax, shield = unit.ShieldCurr, mana = unit.ManaCurr,
            attack = unit.StatValue(StatType.Attack), specialAttack = unit.StatValue(StatType.SpecialAttack),
            defense = unit.StatValue(StatType.Defense), specialDefense = unit.StatValue(StatType.SpecialDefense),
            speed = unit.StatValue(StatType.Speed), crit = unit.StatValue(StatType.CritRate), critDamage = unit.StatValue(StatType.CritDamage),
            rewardCodes = unit.RewardCodeSlots.Where(id => id > 0).ToArray(),
        };

        // 전원 T2 여섯 칸. 태양/단타 비교의 지원진·보상은 동일하며 캐리만 바꾼다.
        private static int[] AffinityBuild(int id, string variant)
        {
            if (variant == "initial_mana" && id is 40 or 67 or 21 or 2)
                return new[] { 601, 605, 606, 607, 608, 669 };
            return id switch
            {
            40 or 67 or 165 => new[] { 601, 605, 606, 607, 608, 611 },
            21 => new[] { 601, 606, 607, 608, 609, 614 },
            161 => new[] { 602, 603, 604, 605, 606, 622 },
            160 => new[] { 601, 602, 603, 604, 606, 623 },
            83 => new[] { 601, 602, 603, 604, 605, 606 },
            1 => new[] { 602, 603, 604, 605, 606, 624 },
            45 or 167 => new[] { 602, 603, 604, 605, 606, 617 },
            61 => new[] { 602, 604, 605, 606, 617, 618 },
            164 or 166 => new[] { 602, 604, 605, 606, 617, 622 },
            2 => new[] { 601, 606, 607, 608, 609, 614 },
            44 => new[] { 602, 603, 604, 605, 606, 618 },
            60 => new[] { 602, 603, 604, 606, 623, 624 },
            82 or 162 => new[] { 601, 602, 603, 604, 606, 623 },
            100 => new[] { 602, 603, 604, 605, 606, 622 },
            66 => new[] { 602, 603, 604, 605, 606, 624 },
            25 => new[] { 602, 603, 604, 605, 606, 622 },
            _ => new[] { 601, 602, 603, 604, 605, 606 },
            };
        }

        private IEnumerator ScenarioJapanAffinity(VerifyScenarioRequest config)
        {
            _yvFailures.Clear();
            int[] stages = config.balanceStages?.Length > 0 ? config.balanceStages : new[] { 32, 40 };
            int[] seeds = config.balanceSeeds?.Length > 0 ? config.balanceSeeds : new[] { 6111921, 6111922, 6111923 };
            string outputPath = Path.Combine(_requestDirectory, "japan-affinity.jsonl");
            string party = config.balanceLabel ?? ResolveLineup(config);
            string build = config.balanceNoRewardCodes ? "no_rewards" : !string.IsNullOrEmpty(config.balanceBuildVariant)
                ? "six_T2_" + config.balanceBuildVariant : "six_T2_per_unit";
            string variant = config.balanceNeutralJapan ? "trait_off_innate_retained" : "live";
            var completed = new HashSet<string>();
            string Key(string p, string b, string v, int stage, int seed, int level) => $"{p}/{b}/{v}/{stage}/{seed}/{level}";
            if (File.Exists(outputPath))
                foreach (string line in File.ReadLines(outputPath))
                {
                    var previous = JsonUtility.FromJson<JapanAffinityResult>(line);
                    if (previous?.finished == true) completed.Add(Key(previous.party, previous.build, previous.variant, previous.stage, previous.seed, previous.level));
                }
            StackTraceLogType previousLog = Application.GetStackTraceLogType(LogType.Log);
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                foreach (int stage in stages)
                foreach (int seed in seeds)
                {
                    int level = config.partyLevel > 0 ? config.partyLevel : stage % 8 == 0 ? stage : (stage - 1) / 8 * 8 + 1;
                    if (completed.Contains(Key(party, build, variant, stage, seed, level))) continue;
                    yield return BuildFreshRun(ResolveLineup(config));
                    var preparation = new VerifyScenarioRequest { partyLevel = level, timeScale = 5f, allyInvincible = 0, enemyInvincible = 0 };
                    yield return PrepareStage(preparation, stage, false, false, false, 5f);
                    var game = GameManager.Instance;
                    var allies = AliveAllies().ToList();
                    var enemies = AliveEnemies().ToList();
                    bool codesValid = true;
                    foreach (Unit unit in allies)
                    {
                        if (!config.balanceNoRewardCodes)
                            codesValid &= AffinityBuild(unit.ID, config.balanceBuildVariant).All(id => unit.TryGrantRewardCode(id)) && unit.RewardCodeSlots.Count(id => id > 0) == 6;
                        unit.RestoreHpOutsideCombat(unit.HpMax);
                        unit.ClearUltimateResource();
                        if (config.balanceBuildVariant == "slow_carry" && unit.ID == config.vfxPartyIds.FirstOrDefault())
                            YvAddTestStatus(unit, 99971, "verify_arena_slow", new Effects.Buffs.StatModifierEffect(StatType.Speed, -.15f, true));
                    }
                    if (!codesValid) { FailCurrent("전선 비교용 T2 여섯 칸 지급 실패"); yield break; }
                    var record = new JapanAffinityResult
                    {
                        party = party, stage = stage, seed = seed, level = level, build = build, variant = variant,
                    };
                    var pressures = new List<int>();
                    var contributions = allies.ToDictionary(unit => unit.ID, unit => new JapanAffinityContribution { id = unit.ID });
                    void Started(Unit actor, ActionScheduler.ActionKind kind, string label)
                    {
                        if (!actor.IsEnemy && kind == ActionScheduler.ActionKind.Ultimate && contributions.TryGetValue(actor.ID, out var contribution))
                            contribution.ultimates++;
                        if (!actor.IsEnemy || kind != ActionScheduler.ActionKind.Ultimate) return;
                        record.enemyUltimates++;
                        pressures.Add(actor.ActivePassiveCodes.OfType<JapanEnemyTrait>().FirstOrDefault()?.Pressure ?? 0);
                    }
                    void Finished(Unit actor, ActionScheduler.ActionKind kind)
                    {
                        record.actions++;
                        if (actor.IsEnemy) record.enemyActions++; else record.allyActions++;
                        if (!actor.IsEnemy && kind == ActionScheduler.ActionKind.Normal && contributions.TryGetValue(actor.ID, out var contribution))
                            contribution.normals++;
                    }
                    void Damaged(DamageResolvedContext hit)
                    {
                        if (hit?.Attacker == null || hit.Target == null) return;
                        if (!hit.Target.IsEnemy) { if (hit.Attacker.IsEnemy) record.enemyDamage += hit.DamageDealt; return; }
                        if (hit.Attacker.IsEnemy) return;
                        var damage = hit.DamageContext;
                        if (contributions.TryGetValue(hit.Attacker.ID, out var contribution))
                        {
                            if (CommandedAttackScope.Of(damage) != null)
                            { contribution.commandedHits++; contribution.commandedDamage += hit.DamageDealt; }
                            if (damage.IsDamageOverTime) contribution.dotDamage += hit.DamageDealt;
                            else if (damage.HasTag(DamageTag.ElementalReaction)) contribution.reactionDamage += hit.DamageDealt;
                            else if (DirectAttack.IsDirect(damage)) { contribution.directHits++; contribution.directDamage += hit.DamageDealt; }
                        }
                        if (damage.IsDamageOverTime) { record.dotHits++; record.dotDamage += hit.DamageDealt; }
                        else if (damage.HasTag(DamageTag.ElementalReaction)) { record.reactionHits++; record.reactionDamage += hit.DamageDealt; }
                        else if (DirectAttack.IsDirect(damage))
                        {
                            record.directHits++; record.directDamage += hit.DamageDealt;
                            var wind = hit.Target.ActivePassiveCodes.OfType<JapanEnemyTrait>().FirstOrDefault();
                            if (!config.balanceNeutralJapan && wind?.IsSky == true)
                            {
                                // 적 특성보다 먼저 구독했으므로 소모 전 층수를 읽는다.
                                if (wind.Layers > 0) record.windProtectedHits++; else record.windExposedHits++;
                            }
                        }
                    }
                    void Healed(Unit target, Unit source, int effective, int overflow)
                    {
                        if (source == null || source.IsEnemy) return;
                        record.healing += effective;
                        if (contributions.TryGetValue(source.ID, out var contribution)) contribution.healing += effective;
                    }
                    void Died(Unit target, Unit source)
                    { if (!target.IsEnemy && !target.IsSummon && allies.Contains(target)) record.allyDeaths++; }
                    void Reaction(Unit source, Unit target, string name)
                    { if (source != null && !source.IsEnemy && name is "융해" or "연소") record.amplifications++; }
                    ActionScheduler.AnyActionStarted += Started;
                    ActionScheduler.AnyActionFinished += Finished;
                    Unit.AnyDamageDealt += Damaged;
                    Unit.AnyHealed += Healed;
                    Unit.AnyUnitDied += Died;
                    Unit.AnyElementalReaction += Reaction;
                    float start = Time.realtimeSinceStartup;
                    IDisposable random = CombatRandom.BeginSeed(seed);
                    UnityEngine.Random.InitState(seed);
                    try
                    {
                        DebugMode.SuiteRunning = false;
                        DebugMode.AllyInvincible = DebugMode.EnemyInvincible = false;
                        game.enabled = true;
                        game.StartRound();
                        if (game.RoundManager.CurrentThemeHasTag("Colosseum"))
                            BaiumCheck("콜로세움 실제 단독전·일반 예산 미적용", true,
                                enemies.Count == 1 && enemies.All(u => !u.HasStatusKey(EnemyCombatBudget.StatusKey)));
                        if (config.enforceCycleLimit)
                            game.ActionScheduler.ActionValueLimit = ActionScheduler.SimulationCycleActionValueLimit(game.RoundManager.CurrentCombatKind);
                        record.cycleLimitAv = game.ActionScheduler.ActionValueLimit;
                        if (config.balanceNeutralJapan)
                            foreach (Unit enemy in enemies)
                            {
                                foreach (var trait in enemy.ActivePassiveCodes.OfType<JapanEnemyTrait>()) trait.StopCode();
                                foreach (var trait in enemy.ActivePassiveCodes.OfType<ColosseumResolve>()) trait.StopCode();
                            }
                        record.alliesBefore = allies.Select(AffinitySnapshot).ToArray();
                        record.enemiesBefore = enemies.Select(AffinitySnapshot).ToArray();
                        float deadline = Time.realtimeSinceStartup + 120f;
                        while (game.gameState == GameState.RoundInProgress && !game.ActionScheduler.ActionValueLimitReached && Time.realtimeSinceStartup < deadline) yield return null;
                        bool cycleLimit = game.ActionScheduler.ActionValueLimitReached;
                        record.finished = cycleLimit || game.gameState is GameState.RoundEnd or GameState.GameOver;
                        record.won = game.gameState == GameState.RoundEnd;
                        record.outcome = cycleLimit ? "cycle_limit" : record.finished ? record.won ? "win" : "loss" : "wall_timeout_inconclusive";
                        record.cycles = game.ActionScheduler.ReferenceCyclesElapsed;
                        record.actionValue = game.ActionScheduler.CombatActionValueElapsed;
                        record.seconds = Time.realtimeSinceStartup - start;
                        record.hpRatio = allies.Sum(unit => Mathf.Max(0, unit.HpCurr)) / (float)allies.Sum(unit => unit.HpMax);
                        record.alliesAfter = allies.Select(AffinitySnapshot).ToArray();
                        record.enemiesAfter = enemies.Select(AffinitySnapshot).ToArray();
                        record.enemyUltimatePressure = pressures.ToArray();
                        record.contributions = contributions.Values.OrderBy(item => item.id).ToArray();
                        File.AppendAllText(outputPath, JsonUtility.ToJson(record) + Environment.NewLine);
                        RecordMechanic($"전선 비교 {record.party}/{stage}/{seed}/{record.variant}/{record.build}",
                            "실제 승패·조건·행동량 기록(승리 자체를 합격 조건으로 두지 않음)",
                            $"{record.outcome}, cycles={record.cycles:F3}, hp={record.hpRatio:P1}", record.finished);
                    }
                    finally
                    {
                        random.Dispose();
                        ActionScheduler.AnyActionStarted -= Started;
                        ActionScheduler.AnyActionFinished -= Finished;
                        Unit.AnyDamageDealt -= Damaged;
                        Unit.AnyHealed -= Healed;
                        Unit.AnyUnitDied -= Died;
                        Unit.AnyElementalReaction -= Reaction;
                        DebugMode.SuiteRunning = true;
                        game.DebugResetBattle();
                    }
                }
            }
            finally { Application.SetStackTraceLogType(LogType.Log, previousLog); }
            OsFinish(true);
        }
    }
}
#endif
