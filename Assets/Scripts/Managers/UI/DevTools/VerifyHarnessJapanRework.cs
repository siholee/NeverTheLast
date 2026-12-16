#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Normal;
using Codes.Passive;
using Codes.Restored;
using Codes.Ultimate;
using Combat;
using Core;
using Effects.Buffs;
using Entities;
using Managers.Stage;
using UnityEngine;
using static BaseClasses.BaseEnums;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private IEnumerator ScenarioSolarSupportCore(VerifyScenarioRequest config)
        {
            _yvFailures.Clear();
            yield return BuildFreshRun("party5_solar_rework");
            bool wasEnabled = true;
            yield return YvPrepareScene(config, value => wasEnabled = value);
            DebugMode.AllyInvincible = DebugMode.EnemyInvincible = false;
            Unit sun = CfAlly(40), napoleon = CfAlly(161), marie = CfAlly(160), moon = CfAlly(45);
            Unit enemy = AliveEnemies().First();
            var normal = (AmaterasuSunVolley)sun.ActiveNormalCode;
            var support = marie.ActivePassiveCodes.OfType<MarieSupply>().Single();
            foreach (Unit unit in AliveAllies().Concat(AliveEnemies())) CfNoCrit(unit);
            CfEnsureEffectHit(sun, AliveEnemies());
            foreach (Unit ally in AliveAllies()) ally.ModifyHp(ally.HpMax);
            using (var log = new CfLog(AliveAllies()))
            {
                yield return NordAction(sun, ActionScheduler.ActionKind.Normal, scheduler => scheduler.AdvanceAction(sun, 1));
                var hits = log.Dealt.Where(hit => hit.Attacker == sun && DirectAttack.IsDirect(hit.DamageContext)).ToList();
                BaiumCheck("아마테라스 일반공격 3타·단일 태그", true,
                    hits.Count == 3 && hits.All(hit => hit.DamageContext.HasTag(DamageTag.NormalAttack) && hit.DamageContext.HasTag(DamageTag.SingleTarget)));
                BaiumCheck("연사 일반행동 완료 1회", 1, log.NormalResolved.GetValueOrDefault(sun));
            }
            yield return NordAction(sun, ActionScheduler.ActionKind.Ultimate, _ => sun.FillUltimateResource());
            BaiumCheck("일륜 개방 3회 강화·공격 초월기 아님", true, sun.HasStatusKey(AmaterasuDaybreak.BuffKey) &&
                sun.GetAllStatuses().Single(status => status.Key == AmaterasuDaybreak.BuffKey).RemainingTurns == 3);
            sun.ClearUltimateResource();
            using (var log = new CfLog(AliveAllies()))
            {
                yield return normal.PerformCommandedAttack(enemy, napoleon);
                var hits = log.Dealt.Where(hit => hit.Attacker == sun && DirectAttack.IsDirect(hit.DamageContext)).ToList();
                BaiumCheck("강화 지휘는 5연사·피해60%", true, hits.Count == 5 &&
                    hits.All(hit => Mathf.Abs(hit.DamageContext.OutgoingDamageMultiplier - .60f) < .001f));
                BaiumCheck("지휘가 일반 완료·마나·강화 기간을 소비하지 않음", true,
                    log.NormalResolved.GetValueOrDefault(sun) == 0 && sun.ManaCurr == 0 &&
                    sun.GetAllStatuses().Single(status => status.Key == AmaterasuDaybreak.BuffKey).RemainingTurns == 3);
            }
            for (int i = 0; i < 3; i++)
            {
                yield return NordAction(sun, ActionScheduler.ActionKind.Normal, scheduler => scheduler.AdvanceAction(sun, 1));
                BaiumCheck("강화 연사 타수 " + i, 5, normal.LastHits);
            }
            BaiumCheck("강화는 실제 일반행동 3회 뒤 종료", false, sun.HasStatusKey(AmaterasuDaybreak.BuffKey));
            BaiumCheck("마리 치유 일반행동은 지휘에 참여하지 않음", false, marie.ActiveNormalCode.CanJoinCommand);
            support.StopCode();
            sun.ModifyHp(sun.HpMax * 3 / 4);
            moon.ModifyHp(moon.HpMax * 4 / 5);
            int before = sun.HpCurr;
            yield return NordAction(marie, ActionScheduler.ActionKind.Normal, scheduler => scheduler.AdvanceAction(marie, 1));
            BaiumCheck("마리 최저 체력 비율 아군 공격력200% 치유", true, sun.HpCurr > before);
            foreach (Unit ally in AliveAllies()) ally.ModifyHp(ally.HpMax);
            support.CastCode();
            int stacks = support.Stacks;
            sun.ModifyHp(sun.HpMax / 2);
            before = sun.HpCurr;
            yield return NordAction(enemy, ActionScheduler.ActionKind.Additional, scheduler =>
                scheduler.EnqueueAdditional(enemy, "marie_wound", "긴급 치유 검사", () =>
                    sun.TakeDamage(new DamageContext(enemy, 1, CodeType.Effect, new() { DamageTag.TrueDamage }))));
            BaiumCheck("마리 긴급 치유가 실제 중첩과 체력을 사용", true, sun.HpCurr > before && support.Stacks < stacks);
            foreach (Unit ally in AliveAllies()) ally.ModifyHp(ally.HpMax);
            support.StopCode();
            support.CastCode();
            stacks = support.Stacks;
            bool reserved = false;
            yield return NordAction(enemy, ActionScheduler.ActionKind.Additional, scheduler =>
                scheduler.EnqueueAdditional(enemy, "marie_refund", "치유 조건 해소", () =>
                {
                    sun.ModifyHp(sun.HpMax / 2);
                    sun.TakeDamage(new DamageContext(enemy, 1, CodeType.Effect, new() { DamageTag.TrueDamage }));
                    reserved = support.Stacks == stacks - 1;
                    sun.Heal(sun.HpMax, marie);
                }));
            BaiumCheck("긴급지원 조건 해소 시 예약 반환", true, reserved && support.Stacks == stacks);
            CfEnsureEffectHit(marie, AliveEnemies());
            YvAddTestStatus(marie, 99870, "verify_marie_cryo",
                new StatModifierEffect(StatType.SpecialAttack, AliveEnemies().Max(unit => unit.StatValue(StatType.SpecialDefense)) * 6));
            yield return NordAction(marie, ActionScheduler.ActionKind.Ultimate, _ => marie.FillUltimateResource());
            BaiumCheck("마리 마나형 초월기·전체 약화·중첩 보충", true,
                marie.UltimateResourceType == UltimateResourceType.Mana && support.Stacks == 3 &&
                AliveEnemies().All(unit => unit.HasStatusKey(MarieEmergencySupply.DebuffKey)));
            BaiumCheck("마리 특공 투자 후 얼음 부착", true, AliveEnemies().All(unit => unit.HasAttachedElement(UnitElement.Cryo)));
            int volleys = 0;
            void Volley(Unit actor, Unit target, int participants) { if (actor == napoleon) volleys++; }
            Codes.Special.NapoleonGrandVolley.AnyVolleyStarted += Volley;
            try
            {
                yield return NordAction(napoleon, ActionScheduler.ActionKind.Special, _ => napoleon.FillUltimateResource());
            }
            finally { Codes.Special.NapoleonGrandVolley.AnyVolleyStarted -= Volley; }
            BaiumCheck("나폴레옹 초월기가 일제사격 1회 예약", 1, volleys);
            BaiumCheck("나폴레옹 특공 비례 일반공격 지원", true,
                ((NapoleonGrandBattery)napoleon.ActiveUltimateCode).SnapshotBonus > NapoleonGrandBattery.BaseBonus);
            OsFinish(wasEnabled);
        }

        private IEnumerator ScenarioJapanFronts(VerifyScenarioRequest config)
        {
            _yvFailures.Clear();
            yield return BuildFreshRun("party5_solar_rework");
            var game = GameManager.Instance;
            foreach (int stage in new[] { 25, 26, 32, 33, 34, 40, 73, 80, 81, 88 })
            {
                yield return PrepareStage(config, stage, false, false, false);
                int block = (stage - 1) / 8 % 6;
                int theme = block == 3 ? 25 : 26;
                BaiumCheck(stage + "층 일본 전선 순환", theme, game.RoundManager.CurrentThemeId);
                foreach (Unit unit in AliveEnemies())
                {
                    var rig = unit.currentCell?.Card.StageProxy?.Frames;
                    BaiumCheck(unit.UnitName + " 전용 5포즈 SD", true, rig != null && rig.Ready);
                    BaiumCheck(unit.UnitName + " 전투 코드 연결", true,
                        unit.ActiveNormalCode != null && unit.ActiveUltimateCode != null &&
                        unit.ActivePassiveCodes.OfType<JapanEnemyTrait>().Count() == 1);
                }
            }
            yield return LegionManualStage(config, 25);
            Unit sun = CfAlly(40), source = CfAlly(1);
            foreach (Unit enemy in AliveEnemies()) YvBoostEnemy(enemy);
            Unit sky = AliveEnemies().First();
            var wind = sky.ActivePassiveCodes.OfType<JapanEnemyTrait>().Single();
            int initial = wind.Layers;
            var direct = new DamageContext(source, 10, CodeType.Normal, new() { DamageTag.NormalAttack, DamageTag.SingleTarget, DamageTag.TrueDamage });
            for (int i = 0; i < initial; i++) sky.TakeDamage(new DamageContext(source, 10, CodeType.Normal,
                new() { DamageTag.NormalAttack, DamageTag.SingleTarget, DamageTag.TrueDamage }));
            BaiumCheck("창공의 직접 다단이 풍막 소진", 0, wind.Layers);
            sky.TakeDamage(direct);
            BaiumCheck("풍막 소진 뒤 취약 피해", Mathf.RoundToInt(10 * 1.25f), direct.ResolvedDamage);
            CfNoCrit(sun);
            CfEnsureEffectHit(sun, AliveEnemies());
            sun.currentNormalTarget = sky;
            int melts = 0;
            void Melt(Unit actor, Unit target, string name) { if (actor == sun && target == sky && name == "융해") melts++; }
            Unit.AnyElementalReaction += Melt;
            try
            {
                yield return NordAction(sun, ActionScheduler.ActionKind.Normal, scheduler => scheduler.AdvanceAction(sun, 1));
            }
            finally { Unit.AnyElementalReaction -= Melt; }
            BaiumCheck("창공 노출 얼음에 연사가 실제 융해 발생", true, melts > 0);
            var normal = (AmaterasuSunVolley)sun.ActiveNormalCode;
            int cancelledHits = 0;
            using (var attack = new JapanCommandCancellation(normal.BeginCommandedAttack(sky, CfAlly(161))))
            {
                void CancelAfterHit(DamageResolvedContext hit)
                {
                    if (hit.Attacker != sun || !DirectAttack.IsDirect(hit.DamageContext)) return;
                    cancelledHits++;
                    attack.Command.Cancel();
                }
                Unit.AnyDamageDealt += CancelAfterHit;
                try
                {
                    yield return attack.Command.Prepare();
                    yield return attack.Command.Deliver();
                }
                finally { Unit.AnyDamageDealt -= CancelAfterHit; }
            }
            BaiumCheck("연사 지휘 취소 뒤 남은 탄 차단·범위 정리", true, cancelledHits == 1 && !normal.IsCommanded);
            yield return LegionManualStage(config, 32);
            Unit skyBoss = AliveEnemies().Single();
            YvBoostEnemy(skyBoss);
            sun = CfAlly(40);
            Unit other = CfAlly(161);
            sun.ClearUltimateResource();
            other.ClearUltimateResource();
            YvAddTestStatus(sun, 99871, "verify_japan_action_mana", new JapanActionManaProbe());
            var comboDamage = new List<DamageContext>();
            var nonDirect = new DamageContext(sun, 100, CodeType.Effect, new() { DamageTag.TrueDamage, DamageTag.ElementalReaction });
            var otherHit = new DamageContext(other, 100, CodeType.Normal, new() { DamageTag.TrueDamage, DamageTag.NormalAttack });
            yield return NordAction(sun, ActionScheduler.ActionKind.Additional, scheduler =>
                scheduler.EnqueueAdditional(sun, "japan_combo", "보스 연속 적중", () =>
                {
                    for (int i = 0; i < 5; i++)
                    {
                        var shot = new DamageContext(sun, 100, CodeType.Normal, new() { DamageTag.TrueDamage, DamageTag.NormalAttack });
                        comboDamage.Add(shot);
                        skyBoss.TakeDamage(shot);
                    }
                    skyBoss.TakeDamage(nonDirect);
                    skyBoss.TakeDamage(otherHit);
                }));
            BaiumCheck("창공 보스 연타 보너스 15%씩·45% 상한", true,
                comboDamage.Select((hit, i) => hit.ResolvedDamage == Mathf.RoundToInt(100 * .65f * (1 + .15f * Mathf.Min(i, 3)))).All(value => value));
            BaiumCheck("창공 보스 2·3타 기본 마나24·일반행동 충전 아님", 24, sun.ManaCurr);
            BaiumCheck("반응·다른 공격자의 첫 탄은 연타 보너스 제외", true,
                nonDirect.ResolvedDamage == 65 && otherHit.ResolvedDamage == 65 && other.ManaCurr == 0);
            var nextActionHit = new DamageContext(sun, 100, CodeType.Normal, new() { DamageTag.TrueDamage, DamageTag.NormalAttack });
            yield return NordAction(sun, ActionScheduler.ActionKind.Additional, scheduler =>
                scheduler.EnqueueAdditional(sun, "japan_combo_reset", "새 행동 첫 탄", () => skyBoss.TakeDamage(nextActionHit)));
            BaiumCheck("새 행동은 연타 초기화·첫 탄 추가 마나 없음", true, nextActionHit.ResolvedDamage == 125 && sun.ManaCurr == 24);
            sun.RemoveStatusByKey("verify_japan_action_mana");
            yield return LegionManualStage(config, 40);
            Unit ground = AliveEnemies().Single();
            YvBoostEnemy(ground);
            source = CfAlly(161);
            var earth = ground.ActivePassiveCodes.OfType<JapanEnemyTrait>().Single();
            int pressure = earth.Pressure;
            var protectedHit = new DamageContext(source, 100, CodeType.Normal, new() { DamageTag.NormalAttack, DamageTag.TrueDamage });
            ground.TakeDamage(protectedHit);
            BaiumCheck("지상 보스 비특화 직접 경감20% 유지", 80, protectedHit.ResolvedDamage);
            var dot = new DamageContext(source, 100, CodeType.Effect, new() { DamageTag.TrueDamage })
                { IsDamageOverTime = true, DotKind = ActionDotKind.Curse, DotTrigger = DotTriggerKind.Natural, DotRootId = ActionDot.NextRootId() };
            ground.TakeDamage(dot);
            BaiumCheck("지상 보스 지속피해60% 우대", 160, dot.ResolvedDamage);
            BaiumCheck("지상 지속피해가 보스 충전 감소", pressure - 1, earth.Pressure);
            var hit = new DamageContext(source, 100, CodeType.Normal, new() { DamageTag.NormalAttack, DamageTag.SingleTarget, DamageTag.TrueDamage });
            ground.TakeDamage(hit);
            BaiumCheck("지속피해 침식 후 직접 피해15% 취약", 115, hit.ResolvedDamage);
            OsFinish(true);
        }

        private sealed class JapanCommandCancellation : IDisposable
        {
            public readonly Codes.Base.NormalCode.CommandedAttack Command;
            public JapanCommandCancellation(Codes.Base.NormalCode.CommandedAttack command) => Command = command;
            public void Dispose() => Command?.End();
        }

        private sealed class JapanActionManaProbe : Effects.Base.BaseEffect
        {
            public JapanActionManaProbe() : base(0) { }
            public override float ActionManaRecoveryMultiplier(Unit unit) => 2f;
        }

        private IEnumerator ScenarioJapanCombat(VerifyScenarioRequest config)
        {
            _yvFailures.Clear();
            int stage = Stage(config, 32);
            yield return PrepareStage(config, stage, false, false, false);
            var game = GameManager.Instance;
            int actions = 0, hits = 0, dots = 0;
            void Finished(Unit actor, ActionScheduler.ActionKind kind) => actions++;
            void Damaged(DamageResolvedContext hit)
            {
                if (hit?.Attacker == null || hit.Attacker.IsEnemy || hit.Target == null || !hit.Target.IsEnemy) return;
                if (hit.DamageContext.IsDamageOverTime) dots++;
                else if (DirectAttack.IsDirect(hit.DamageContext)) hits++;
            }
            Unit.AnyDamageDealt += Damaged;
            ActionScheduler.AnyActionFinished += Finished;
            IDisposable seed = CombatRandom.BeginSeed(6111900 + stage);
            try
            {
                DebugMode.AllyInvincible = DebugMode.EnemyInvincible = false;
                DebugMode.SuiteRunning = false;
                game.enabled = true;
                game.StartRound();
                float deadline = Time.realtimeSinceStartup + 180f;
                while (game.gameState == GameState.RoundInProgress && Time.realtimeSinceStartup < deadline) yield return null;
                BaiumCheck("일본 자연 전투가 승패로 종료", true, game.gameState is GameState.RoundEnd or GameState.GameOver);
                RecordMechanic("일본 자연 전투 결과", "고정 편성·레벨·시드 관측",
                    $"stage={stage}, level={config.partyLevel}, state={game.gameState}, alive={AliveAllies().Count}, " +
                    $"actions={actions}, hits={hits}, dots={dots}, hp={string.Join(",", AliveAllies().Select(unit => unit.ID + "=" + unit.HpCurr))}",
                    game.gameState == GameState.RoundEnd);
                yield return CaptureStill("japan_battle_result_" + stage);
            }
            finally
            {
                Unit.AnyDamageDealt -= Damaged;
                ActionScheduler.AnyActionFinished -= Finished;
                seed.Dispose();
            }
            OsFinish(true);
        }
    }
}
#endif
