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
using UnityEngine;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        // class-arcane. vfxPartyIds=[101,166,100,164,1], vfxFrontIds=[1,164], vfxMechanicsOnly=true.
        private void CheckArcaneGrowth(Unit mage, string branch, int[] slots, int[] grades)
        {
            bool battle = branch == "배틀메이지";
            int[] counts = battle ? new[] { 4, 6, 9, 11, 14, 16, 18, 20 } : new[] { 4, 6, 8, 9, 11, 12, 13, 14 };
            for (int i = 0; i < 8; i++)
            {
                if (i > 0)
                {
                    var preview = mage.PlanClass(new ClassStep { school = "아케인", branch = branch });
                    if (i == 2)
                    {
                        var choices = preview.SkillOptions.SelectMany(row => row).ToList();
                        bool valid = branch switch
                        {
                            "아크메이지" => choices.Contains(32023) && !choices.Contains(32029),
                            "배틀메이지" => choices.Contains(32071) && choices.Contains(32088) &&
                                Enumerable.Range(32021, 16).All(choices.Contains) && !choices.Contains(32041),
                            _ => choices.Contains(32095) && choices.All(id => ArcaneCommands.IsPriestSpell(id) &&
                                ArcaneCommands.Find(id).amount <= 2)
                        };
                        ClassCheck(branch + " 전직 후보", valid, string.Join(",", choices.Distinct()));
                    }
                    ClassAdvance(mage, "아케인", branch);
                }
                var spells = mage.CommandActions.Where(a => ArcaneCommands.IsLearnable(a.code) &&
                    a.code != ArcaneCommands.StartingCantrip(mage)).ToList();
                int grade = spells.Select(a => a.amount).DefaultIfEmpty(-1).Max();
                ClassCheck(branch + " " + (i + 1) + "레벨 주문·슬롯·등급",
                    mage.ArcaneLevel == i + 1 && mage.SpellSlotsMax == slots[i] && mage.SpellSlotsRemaining == slots[i] &&
                    mage.CommandData(ArcaneCommands.Recovery) != null && spells.Count == counts[i] && grade == grades[i] &&
                    (branch != "프리스트" || spells.Skip(6).All(a => ArcaneCommands.IsPriestSpell(a.code))),
                    $"주문={spells.Count} 슬롯={mage.SpellSlotsRemaining}/{mage.SpellSlotsMax} 등급={grade}");
            }
        }

        private void ArcaneAlternatives(Unit mage, int fourth, int fifth)
        {
            for (int level = 7; level <= 8; level++)
            {
                var preview = mage.PlanClass(new ClassStep { school = "아케인" });
                int id = level == 7 ? fourth : fifth;
                var row = preview.SkillOptions.Single();
                ClassCheck(mage.UnitName + " " + level + "레벨 원소 선택과 추천 순서",
                    row.Length == 2 && row[0] < 32101 && row[1] == id &&
                    row.All(i => ArcaneCommands.Find(i).amount == level - 3 &&
                        ArcaneCommands.CanOvercharge(mage, ArcaneCommands.Find(i))), string.Join(",", row));
                ClassAdvance(mage, "아케인", skill: id);
                ClassCheck(mage.UnitName + " " + level + "레벨 택일 반영",
                    mage.CommandData(id) != null && mage.CommandData(row[0]) == null &&
                    mage.CommandActions.Count(a => ArcaneCommands.IsLearnable(a.code) &&
                        a.code != ArcaneCommands.StartingCantrip(mage)) == level + 6, mage.ClassSummary);
            }
        }

        // class-elements. 얼음·바람은 기초 디바인 1점을 유지한 채 아케인 7까지 간다.
        private IEnumerator ArcaneElementChoices()
        {
            var fire = CfAlly(44);
            var bolt = CfAlly(166);
            var rock = CfAlly(100);
            var wind = CfAlly(64);
            var frost = CfAlly(160);
            foreach (var (unit, fourth) in new[] { (fire, 32111), (bolt, 32117), (rock, 32123), (wind, 32121), (frost, 32119) })
            {
                while (unit.ArcaneLevel < 6) ClassAdvance(unit, "아케인", "아크메이지");
                if (unit.ClassLevel == 6) ArcaneAlternatives(unit, fourth, fourth + 1);
                else
                {
                    ClassAdvance(unit, "아케인", skill: fourth);
                    ClassCheck(unit.UnitName + " 복수 클래스 원소 주문 한도", unit.ArcaneLevel == 7 &&
                        unit.CommandData(fourth) != null && unit.PlanClass() == null, unit.ClassSummary);
                }
            }
            CommandQuietWithTraits();
            var foes = AliveEnemies();
            foreach (Unit ally in AliveAllies()) CfEnsureEffectHit(ally, foes);
            var victim = foes[0];
            using var log = new YvRecorder();
            void Reset()
            {
                foreach (var foe in foes)
                {
                    foe.ResetCombatElements();
                    foe.RemoveAllNegativeStatuses();
                }
                log.Dealt.Clear();
            }
            IEnumerator Cast(Unit mage, int id, int expected)
            {
                log.Dealt.Clear();
                int before = mage.SpellSlotsRemaining;
                var spell = mage.CommandData(id);
                yield return ClassSingle(mage, id, victim);
                int hits = log.Dealt.Count(hit => hit.Attacker == mage && DirectAttack.IsDirect(hit.DamageContext));
                ClassCheck(spell.name + " 대상 수와 비용", hits == expected && before - mage.SpellSlotsRemaining == spell.amount,
                    $"적중={hits}, 슬롯={before}→{mage.SpellSlotsRemaining}");
            }
            Reset();
            yield return Cast(fire, 32112, 3);
            ClassCheck("잿불 장막 화상과 부착 분리", foes.All(e => e.HasStatusKey(ActionDot.Key(ActionDotKind.Burn)) &&
                !e.HasAttachedElement(BaseEnums.UnitElement.Pyro)), victim.GetCombatElementDisplay());
            float burning = ArcaneCommands.PreviewRatio(fire, fire.CommandData(32111), victim, true, 1);
            yield return Cast(fire, 32111, 1);
            ClassCheck("화형은 화상에 추가 계수", burning >= 3.19f, burning.ToString());
            Reset();
            ActionDot.Apply(bolt, victim, ActionDotKind.Shock, inheritedHit: true);
            yield return Cast(bolt, 32117, 3);
            ClassCheck("유도 전류는 기존 감전만 약화", victim.HasStatusKey("command.skill.32117") &&
                foes.Skip(1).All(u => !u.HasStatusKey("command.skill.32117")), victim.GetCombatElementDisplay());
            Reset();
            ActionDot.Apply(bolt, foes[1], ActionDotKind.Shock, inheritedHit: true);
            yield return Cast(bolt, 32118, 2);
            Reset();
            yield return Cast(rock, 32123, 3);
            ClassCheck("함몰의 강인도 삭감", log.Dealt.Count(h => h.Attacker == rock &&
                h.DamageContext.ToughnessReduction == 50) == 3, rock.ClassSummary);
            victim.AddShield(1000);
            int shield = victim.ShieldCurr, hp = victim.HpCurr;
            yield return Cast(rock, 32124, 1);
            ClassCheck("파성추는 보호막 유지·체력 직접 감소", shield > 0 && victim.ShieldCurr == shield && victim.HpCurr < hp,
                $"보호막={shield}→{victim.ShieldCurr}, 체력={hp}→{victim.HpCurr}");
            victim.RemoveShield(victim.ShieldCurr);
            Reset();
            yield return Cast(frost, 32119, 1);
            Reset();
            yield return Cast(wind, 32121, 3);
        }

        private IEnumerator ScenarioClassArcane(VerifyScenarioRequest config, bool elements = false)
        {
            _yvFailures.Clear();
            _cfActionIdSequence = 0;
            var game = GameManager.Instance;
            var scheduler = game.ActionScheduler;
            var run = RunManager.Instance;
            var original = run.CaptureDebugSnapshot();
            bool enabled = game.enabled, manual = scheduler.DebugManualCommandInput, automatic = CommandBattle.ForceAutomatic;
            try
            {
                int[] party = elements ? new[] { 44, 166, 100, 64, 160 } : new[] { 101, 166, 100, 164, 1 };
                if (run.ClassCap != 1 || !party.All(id => CfAlly(id) != null))
                    throw new InvalidOperationException("class-arcane에 필요한 새 런 편성 " + string.Join(",", party));
                yield return CommandPrepareScene(config, value => enabled = value);
                scheduler.DebugManualCommandInput = true;
                CommandBattle.ForceAutomatic = false;
                if (elements) yield return ArcaneElementChoices();
                else yield return ArcaneStandardChoices(game, run, scheduler);
            }
            finally
            {
                scheduler.EndRound();
                scheduler.DebugManualCommandInput = manual;
                CommandBattle.ForceAutomatic = automatic;
                game.enabled = enabled;
                game.DebugResetBattle();
                run.RestoreDebugSnapshot(original);
                ResolveOdysseyRecruitForVerification();
            }
            OsFinish(enabled);
        }

        private IEnumerator ArcaneStandardChoices(GameManager game, RunManager run, ActionScheduler scheduler)
        {
            var arch = CfAlly(101);
            var battle = CfAlly(166);
            var priest = CfAlly(100);
            var poison = CfAlly(164);
            var sei = CfAlly(1);
            var enemies = AliveEnemies();
            var electives = Enumerable.Range(32111, 14).Select(ArcaneCommands.Find).ToArray();
            ClassCheck("아크메이지 7원소별 4·5등급 대안과 설명",
                electives.All(a => a != null && a.cost == CommandCost.SpellSlot && a.ratio > 0 &&
                    !string.IsNullOrWhiteSpace(a.description) && a.element != BaseEnums.UnitElement.None) &&
                electives.Select(a => a.name).Distinct().Count() == 14 &&
                electives.GroupBy(a => a.element).Count(g => g.Select(a => a.amount).SequenceEqual(new[] { 4, 5 })) == 7,
                string.Join(",", electives.Select(a => a?.name)));
            CheckArcaneGrowth(arch, "아크메이지", new[] { 2, 3, 5, 6, 8, 9, 10, 12 }, new[] { 1, 1, 2, 2, 3, 3, 4, 5 });
            CheckArcaneGrowth(battle, "배틀메이지", new[] { 2, 3, 3, 4, 4, 5, 5, 6 }, new[] { 1, 1, 2, 2, 2, 2, 2, 2 });
            CheckArcaneGrowth(priest, "프리스트", new[] { 2, 3, 4, 5, 6, 7, 8, 9 }, new[] { 1, 1, 2, 2, 3, 3, 3, 4 });
            for (int i = 2; i <= 5; i++) ClassAdvance(poison, "아케인", "아크메이지");
            ClassCheck("초기 소마법·고유 회복 구분", ReferenceEquals(sei.CommandData(32007), arch.CommandData(32007)) &&
                sei.CommandData(32000) == null && sei.SpellSlotsMax == 0, $"세이 슬롯={sei.SpellSlotsMax}");

            CommandQuietWithTraits();
            foreach (Unit enemy in enemies)
            {
                enemy.Stats.Set(BaseEnums.StatType.MaxHp, 1000000);
                enemy.RefreshAttributes();
                enemy.RestoreHpOutsideCombat(enemy.HpMax);
            }
            foreach (Unit ally in AliveAllies()) CfEnsureEffectHit(ally, enemies);
            void ResetTargets()
            {
                foreach (Unit enemy in enemies)
                {
                    enemy.ClearUltimateResource();
                    enemy.ResetCombatElements();
                    enemy.RemoveAllNegativeStatuses();
                }
            }
            ResetTargets();
            bool Usable(Unit unit, int code) => unit.CanUseCommand(unit.CommandData(code), out _);
            var target = arch.CommandCandidates(arch.CommandData(32011)).First();
            using var log = new YvRecorder();
            List<DamageContext> Direct(Unit unit) => log.Dealt.Where(hit => hit.Attacker == unit &&
                DirectAttack.IsDirect(hit.DamageContext)).Select(hit => hit.DamageContext).ToList();
            yield return ClassSingle(arch, 32011, target);
            ClassCheck("마법 화살 3타, 슬롯 1회 차감", Direct(arch).Count == 3 && arch.SpellSlotsRemaining == 11,
                $"타격={Direct(arch).Count} 슬롯={arch.SpellSlotsRemaining}");
            arch.ClearUltimateResource();
            arch.AddUltimateResource(80);
            int neighbor = priest.ManaCurr;
            yield return ClassSingle(arch, 32000);
            ClassCheck("비전 회복 빈 슬롯 1칸·파티 마나 없음", arch.ManaCurr == 60 && arch.SpellSlotsRemaining == 12 &&
                priest.ManaCurr == neighbor && !Usable(arch, 32000),
                $"마나={arch.ManaCurr} 슬롯={arch.SpellSlotsRemaining} 동료={neighbor}→{priest.ManaCurr}");

            yield return ClassSingle(arch, 32070);
            ClassCheck("과충전 예약", arch.HasStatusKey("command.skill.32070") && arch.SpellSlotsRemaining == 10,
                $"슬롯={arch.SpellSlotsRemaining}");
            log.Dealt.Clear();
            yield return ClassSingle(arch, 32023, target);
            var amplified = Direct(arch);
            ClassCheck("물대포 과충전·고유 원소·부착", arch.SpellSlotsRemaining == 8 && !arch.HasStatusKey("command.skill.32070") &&
                amplified.Count == 1 && Mathf.Abs(amplified[0].OutgoingDamageMultiplier - 1.2f * 1.6f) < .001f &&
                target.HasAttachedElement(BaseEnums.UnitElement.Hydro) && target.HasStatusKey("command.skill.32023"),
                $"배율={amplified.FirstOrDefault()?.OutgoingDamageMultiplier} 슬롯={arch.SpellSlotsRemaining}");
            log.Dealt.Clear();
            yield return ClassSingle(arch, 32048);
            ClassCheck("대홍수 5슬롯·적 전체", arch.SpellSlotsRemaining == 3 && Direct(arch).Count == enemies.Count &&
                !Usable(arch, 32070), $"슬롯={arch.SpellSlotsRemaining} 타격={Direct(arch).Count}");
            yield return ClassSingle(arch, 32046);
            yield return ClassSingle(arch, 32002, target);
            ClassCheck("빈 슬롯에서 소마법", arch.SpellSlotsRemaining == 0 && Usable(arch, 32002) && !Usable(arch, 32011),
                $"슬롯={arch.SpellSlotsRemaining}");
            foreach (int mana in new[] { 19, 20, 39, 40 })
            {
                arch.ClearUltimateResource();
                arch.AddUltimateResource(mana);
                ClassCheck("비전 회복 경계 " + mana, ArcaneCommands.RecoverableSlots(arch) == mana / 20 &&
                    Usable(arch, 32000) == (mana >= 20), $"가능 칸={ArcaneCommands.RecoverableSlots(arch)}");
            }
            yield return ClassSingle(arch, 32000);
            ClassCheck("비전 회복 2칸·마나 40", arch.ManaCurr == 0 && arch.SpellSlotsRemaining == 2,
                $"마나={arch.ManaCurr} 슬롯={arch.SpellSlotsRemaining}");
            arch.RecoverCommandCharges(false);
            ClassCheck("짧은 휴식 슬롯 1칸", arch.SpellSlotsRemaining == 3, $"슬롯={arch.SpellSlotsRemaining}");

            ResetTargets();
            ClassCheck("천벌 유효 부착 필요", !Usable(battle, 32028), $"후보={battle.CommandCandidates(battle.CommandData(32028)).Count}");
            foreach (Unit enemy in enemies) enemy.GrantCombatElement(BaseEnums.UnitElement.Electro,
                source: battle, suppressReaction: true, effectHitResolved: true);
            yield return ClassSingle(battle, 32028);
            float attack = CfModifier(battle, "command.skill.32028", e => e.StatPercentModifier(battle, BaseEnums.StatType.Attack));
            ClassCheck("천벌은 적중 대상당 번개 아군 공격력 +8%", Mathf.Abs(attack - enemies.Count * .08f) < .001f &&
                !priest.HasStatusKey("command.skill.32028"), $"공격력 가산={attack}");
            ResetTargets();
            yield return ClassSingle(battle, 32102);
            yield return ClassSingle(battle, 31000, target);
            ClassCheck("물 소마법 연계 원소 부여", target.HasAttachedElement(BaseEnums.UnitElement.Hydro) &&
                battle.SpellSlotsRemaining == 3 && battle.HasStatusKey("command.skill.32201"),
                $"부착={target.GetCombatElementDisplay()} 슬롯={battle.SpellSlotsRemaining}");
            log.Dealt.Clear();
            yield return ClassSingle(battle, 32021, target);
            var rays = Direct(battle);
            ClassCheck("공용 공격 연계는 작열 광선 세 타격 모두 적용", rays.Count == 3 &&
                rays.All(hit => Mathf.Abs(hit.OutgoingDamageMultiplier - 1.25f) < .001f) && battle.SpellSlotsRemaining == 1,
                $"타격={rays.Count} 배율={string.Join(",", rays.Select(hit => hit.OutgoingDamageMultiplier))}");

            yield return ClassSingle(priest, 32085, arch);
            yield return ClassSingle(priest, 32091);
            ClassCheck("프리스트 단일 버프와 전체 집중 병행", arch.HasStatusKey("command.skill.32085") &&
                AliveAllies().All(a => a.HasStatusKey("command.skill.32091")) &&
                Concentration.TurnsLeft(priest, "command.skill.32091") == 3,
                $"남은 집중={Concentration.TurnsLeft(priest, "command.skill.32091")}");
            yield return ClassSingle(priest, 32093);
            ClassCheck("집중 교체 시 기존 전원 해제", priest.SpellSlotsRemaining == 0 &&
                AliveAllies().All(a => !a.HasStatusKey("command.skill.32091") && a.HasStatusKey("command.skill.32093")) &&
                arch.HasStatusKey("command.skill.32085"), $"슬롯={priest.SpellSlotsRemaining}");

            ResetTargets();
            yield return ClassSingle(poison, 32049);
            string poisonKey = ActionDot.Key(ActionDotKind.Poison);
            ClassCheck("독무 다중 대상과 집중 하나", enemies.All(e => e.HasStatusKey(poisonKey)) &&
                Concentration.IsActive(poison, "command.skill.32049"), $"맹독={enemies.Count(e => e.HasStatusKey(poisonKey))}");
            target.RemoveStatusByKey(poisonKey);
            ClassCheck("한 대상 정화 후 나머지 집중 유지", Concentration.IsActive(poison, "command.skill.32049") &&
                enemies.Count(e => e.HasStatusKey(poisonKey)) == enemies.Count - 1, $"맹독={enemies.Count(e => e.HasStatusKey(poisonKey))}");
            Concentration.End(poison, "command.skill.32049", Concentration.EndReason.Interrupted);
            ClassCheck("집중 종료 시 나머지 맹독 해제", enemies.All(e => !e.HasStatusKey(poisonKey)),
                $"맹독={enemies.Count(e => e.HasStatusKey(poisonKey))}");
            yield return ClassSingle(sei, 32007, target);
            ClassCheck("땅 고르기 결정은 세이 특성만", sei.GetCombatResource(CommandTrait.Crystals) == 1 &&
                arch.GetCombatResource(CommandTrait.Crystals) == 0, $"세이 결정={sei.GetCombatResource(CommandTrait.Crystals)}");

            ResetTargets();
            ClassAdvance(poison, "아케인");
            ArcaneAlternatives(poison, 32115, 32116);
            poison.RecoverCommandCharges(true);
            ActionDot.Apply(arch, target, ActionDotKind.Shock, inheritedHit: true);
            var shock = target.GetStatuses().Single(s => s.Key == ActionDot.Key(ActionDotKind.Shock));
            int duration = shock.Duration;
            var column = ArcaneCommands.PreviewTargets(poison, poison.CommandData(32115), target);
            yield return ClassSingle(poison, 32115, target);
            ClassCheck("뿌리 그물은 지정 열과 집중 공유", column.Count == 3 &&
                column.All(u => u.HasStatusKey("command.skill.32115")) &&
                Concentration.IsActive(poison, "command.skill.32115"), $"열={column.Count}");
            log.Detonations.Clear();
            yield return ClassSingle(poison, 32116, target);
            ClassCheck("숲의 수확은 감전 1회 즉발·귀속과 기간 보존",
                log.Detonations.Count(d => d.Trigger == poison && d.Target == target &&
                    d.Context.Attacker == arch && d.Context.DotKind == ActionDotKind.Shock) == 1 &&
                target.GetStatuses().Contains(shock) && shock.Duration == duration &&
                poison.SpellSlotsRemaining == 3 && !column.Any(u => u.HasStatusKey("command.skill.32115")),
                $"발동={log.Detonations.Count}, 기간={shock.Duration}, 슬롯={poison.SpellSlotsRemaining}");
            ResetTargets();

            // 같은 격리 런의 첫 성장부터 선택을 다시 구성한다. 실제 저장에는 쓰지 않는다.
            scheduler.EndRound();
            arch.RestoreRunState(new UnitSaveData { currentHP = arch.HpCurr });
            priest.RestoreRunState(new UnitSaveData { currentHP = priest.HpCurr });
            for (int level = 2; level <= 8; level++)
            {
                if (level <= 6) ClassAdvance(arch, "아케인", "아크메이지");
                ClassAdvance(priest, "아케인", "프리스트", level switch { 3 => 32095, 5 => 32096, 8 => 32097, _ => 0 });
            }
            ArcaneAlternatives(arch, 32113, 32114);
            ClassCheck("프리스트 7레벨 이상 집중 연장 표시",
                ArcaneCommands.Description(priest.CommandData(32096), priest.ArcaneBranch, priest.ArcaneLevel).Contains("집중 3턴") &&
                ArcaneCommands.Description(priest.CommandData(32097), priest.ArcaneBranch, priest.ArcaneLevel).Contains("집중 4턴"),
                priest.ClassSummary);
            log.Dealt.Clear();
            yield return ClassSingle(arch, 32113, target);
            ClassCheck("씻어 내는 파도는 한 열에 적용", Direct(arch).Count == 3 && arch.SpellSlotsRemaining == 8,
                $"적중={Direct(arch).Count}, 슬롯={arch.SpellSlotsRemaining}");
            yield return ClassSingle(arch, 32070);
            log.Dealt.Clear();
            yield return ClassSingle(arch, 32114, target);
            ClassCheck("푸른 해류의 열·과충전·동료 행동 당김", Direct(arch).Count == 3 &&
                Direct(arch).All(d => Mathf.Abs(d.OutgoingDamageMultiplier - 1.92f) < .001f) &&
                !arch.HasStatusKey("command.skill.32070") && scheduler.ActionProgress(priest) >= .299f,
                $"타격={Direct(arch).Count}, 진행={scheduler.ActionProgress(priest)}");
            yield return ClassSingle(priest, 32095, arch);
            ClassCheck("돌격 신호는 자신을 제외하고 한 명의 행동 당김",
                !priest.CommandCandidates(priest.CommandData(32095)).Contains(priest) &&
                scheduler.ActionProgress(arch) >= .499f && priest.SpellSlotsRemaining == 7,
                $"진행={scheduler.ActionProgress(arch)}, 슬롯={priest.SpellSlotsRemaining}");
            yield return ClassSingle(priest, 32096, arch);
            bool oath = arch.HasStatusKey("command.skill.32096");
            log.Dealt.Clear();
            yield return P2Ultimate(arch);
            ClassCheck("초월의 서약은 광역 초월기 완료 후 1회 소진", oath &&
                Direct(arch).Count(d => d.CodeType == BaseEnums.CodeType.Ultimate) == 3 &&
                !arch.HasStatusKey("command.skill.32096") && !Concentration.IsActive(priest, "command.skill.32096"),
                $"적용={oath}, 타격={Direct(arch).Count}");
            yield return ClassSingle(priest, 32097);
            bool protectedAll = AliveAllies().All(a => a.HasStatusKey("command.skill.32097"));
            int[] received = new int[2];
            bool finished = false;
            scheduler.EnqueueAdditional(target, "verify.rescue", "구원의 종 검증", () =>
            {
                // 공통 장면 준비에서 켠 아군 무적은 피해 이벤트를 막는다. 두 타격에만 실제 피해 경로를 연다.
                bool previous = DebugMode.AllyInvincible;
                try
                {
                    DebugMode.AllyInvincible = false;
                    for (int n = 0; n < received.Length; n++)
                    {
                        var strike = new DamageContext(target, 100, BaseEnums.CodeType.Normal, new List<int> { DamageTag.NormalAttack });
                        arch.TakeDamage(strike);
                        received[n] = strike.ResolvedDamage;
                    }
                    finished = true;
                }
                finally { DebugMode.AllyInvincible = previous; }
            });
            yield return CommandTickUntil(() => finished && !scheduler.IsPresenting, "구원의 종 다단 피격");
            ClassCheck("구원의 종 1인 소진 후 다른 동료 집중 유지", protectedAll && priest.SpellSlotsRemaining == 0 &&
                received[0] > 0 && received[1] == received[0] &&
                !arch.HasStatusKey("command.skill.32097") && AliveAllies().Where(a => a != arch).All(a => a.HasStatusKey("command.skill.32097")) &&
                Concentration.IsActive(priest, "command.skill.32097"), $"전원={protectedAll}, 실제 피해={string.Join(",", received)}");
            Concentration.End(priest, "command.skill.32097", Concentration.EndReason.Interrupted);
            ClassCheck("구원의 종 해제 후 전원 정리", !AliveAllies().Any(a => a.HasStatusKey("command.skill.32097")), priest.ClassSummary);

            scheduler.EndRound();
            game.gameState = BaseEnums.GameState.Preparation;
            var saved = run.CaptureDebugSnapshot();
            saved.lastClassBossStage = 56;
            var tested = new[] { 101, 164, 100 };
            var before = saved.heroUnits.Where(h => tested.Contains(h.unitId)).ToDictionary(h => h.unitId);
            game.DebugResetBattle();
            run.RestoreDebugSnapshot(JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(saved)));
            ResolveOdysseyRecruitForVerification();
            yield return null;
            bool replayed = tested.All(id =>
            {
                var mage = CfAlly(id);
                var after = new UnitSaveData();
                if (mage == null || !before.TryGetValue(id, out var prior)) return false;
                mage.WriteRunState(after);
                return prior.classSteps.Count == 8 && after.classSteps.Count == 8 &&
                       after.commandSpellSlots.remaining == prior.commandSpellSlots.remaining &&
                       after.classSteps.SelectMany(step => step.skills).SequenceEqual(prior.classSteps.SelectMany(step => step.skills));
            });
            ClassCheck("8레벨 선택 주문과 잔여 슬롯 저장 복원", replayed &&
                new[] { 32113, 32114 }.All(id => CfAlly(101).CommandData(id) != null) &&
                new[] { 32115, 32116 }.All(id => CfAlly(164).CommandData(id) != null) &&
                new[] { 32095, 32096, 32097 }.All(id => CfAlly(100).CommandData(id) != null),
                $"전직 {before.Count}명, 동일={replayed}");
        }
    }
}
#endif
