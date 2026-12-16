#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Linq;
using BaseClasses;
using Codes.Command;
using Combat;
using Core;
using Effects.Buffs;
using Entities;
using UnityEngine;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        // class-battle / party5_command_phase4. 기존 런을 건드리지 않고 격리된 하네스 안에서만 실행한다.
        private void ClassCheck(string label, bool pass, string actual)
            => YvCheck("클래스 " + label, "기획 조건 충족", CommandObserved(pass, actual), pass);

        private static void ClassAdvance(Unit unit, string school, string branch = null, int skill = 0)
        {
            var choice = new ClassStep { school = school, branch = branch };
            if (skill != 0) choice.skills.Add(skill);
            if (!unit.AdvanceClass(choice, 8))
                throw new InvalidOperationException($"{unit.UnitName} {unit.ClassSummary}에서 {school} 레벨업 실패");
        }

        private void CheckClassRoster()
        {
            var grid = GridManager.Instance;
            var roster = GameManager.Instance.unitDataList.units.Where(data => data.enabled).ToList();
            ClassCheck("활성 로스터", roster.Count == 17 && roster.All(d => Unit.Schools.Contains(d.baseClass)),
                $"총 {roster.Count}명");
            var divine = Enumerable.Range(33001, 18).Select(id => CommandSkillCatalog.Find(id)).ToList();
            ClassCheck("디바인 행동별 휴식 제한", divine.All(d => d != null && Unit.IsRestCommand(d) && d.charges > 0) &&
                divine.Count(d => d.cost == CommandCost.ShortRest) == 11, $"총 {divine.Count}종");
            foreach (var data in roster)
            {
                var unit = grid.SpawnUnit(0, 0, false, data.id, isBench: true);
                if (unit == null) throw new InvalidOperationException($"대기석 검증 유닛 생성 실패 {data.id}");
                try
                {
                    var initial = new UnitSaveData();
                    unit.WriteRunState(initial);
                    int startingSkills = data.baseClass switch { "마셜" => 3, "아케인" => 4, _ => 2 };
                    bool basic = unit.ClassLevel == 1 && unit.SchoolLevel(data.baseClass) == 1 &&
                        initial.classSteps.Single().skills.Count == startingSkills &&
                        Enumerable.Range(31000, 3).All(id => unit.CommandData(id) != null);
                    bool progression = basic;
                    for (int level = 2; level <= 8; level++)
                    {
                        ClassAdvance(unit, data.baseClass);
                        progression &= unit.ClassLevel == level && unit.SchoolLevel(data.baseClass) == level &&
                            unit.ActionsPerTurn == 1 + unit.MartialLevel / 4 &&
                            Unit.Feats.Count(unit.HasFeat) == level / 3 &&
                            (level == 2 ? string.IsNullOrEmpty(unit.Branch(data.baseClass)) :
                                unit.Branch(data.baseClass) == data.recommendedBranch);
                    }
                    var full = new UnitSaveData();
                    unit.WriteRunState(full);
                    int learned = full.classSteps.Sum(step => step.skills.Count);
                    if (data.baseClass == "아케인")
                    {
                        int slots = data.recommendedBranch switch { "아크메이지" => 12, "프리스트" => 9, _ => 6 };
                        progression &= learned == (data.recommendedBranch == "배틀메이지" ? 20 : 14) &&
                            unit.SpellSlotsMax == slots && unit.SpellSlotsRemaining == slots;
                    }
                    if (data.baseClass == "디바인") progression &= learned == 6 &&
                        full.classSteps.Sum(step => step.extraCharges.Count) == 2;
                    ClassCheck(data.name + " 시작·추천 8레벨", progression &&
                        unit.CommandActions.Select(a => a.code).Distinct().Count() == unit.CommandActions.Count &&
                        full.classSteps.All(step => step.skills.All(id => unit.CommandData(id) != null)) &&
                        !unit.AdvanceClass(null, 9), $"시작={basic} {unit.ClassSummary} 습득={learned} " +
                        $"재주={unit.FeatSummary} 행동={unit.ActionsPerTurn} 슬롯={unit.SpellSlotsRemaining}/{unit.SpellSlotsMax}");
                }
                finally { grid.RetireUnit(unit); }
            }
        }

        private void CheckClassAutoTargets(Unit mage)
        {
            var enemies = mage.CommandCandidates(mage.CommandData(32118));
            if (enemies.Count != 3) throw new InvalidOperationException("자동 주문 대상 검증은 동순위 적 3체가 필요합니다.");
            var hp = enemies.Select(u => u.HpCurr).ToArray();
            int slots = mage.SpellSlotsRemaining;
            const BaseEnums.UnitElement electro = BaseEnums.UnitElement.Electro;
            try
            {
                foreach (var enemy in enemies.Take(2))
                    enemy.GrantCombatElement(electro, source: mage, suppressReaction: true, effectHitResolved: true);
                var chain = mage.PickAutoCommand();
                var center = mage.PickAutoCommandTarget(chain);
                ClassCheck("자동 뇌전 도약은 번개 없는 적을 중심으로 3명 타격", chain?.code == 32118 &&
                    center == enemies[2] && ArcaneCommands.PreviewTargets(mage, chain, center).Count == 3 &&
                    mage.SpellSlotsRemaining == slots && enemies.Take(2).All(u => u.HasAttachedElement(electro)),
                    $"주문={chain?.code} 중심={enemies.IndexOf(center)} 슬롯={mage.SpellSlotsRemaining}");
                foreach (var enemy in enemies)
                {
                    enemy.RemoveCombatElement(electro);
                    enemy.ModifyHp(1);
                }
                var finish = mage.PickAutoCommand();
                ClassCheck("자동 마무리는 저비용 광역 주문 우선", finish?.cost == CommandCost.SpellSlot &&
                    finish.amount <= 3 && ArcaneCommands.PreviewTargets(mage, finish, mage.PickAutoCommandTarget(finish)).Count == 3 &&
                    mage.SpellSlotsRemaining == slots, $"주문={finish?.code} 비용={finish?.amount} 슬롯={mage.SpellSlotsRemaining}");
            }
            finally
            {
                for (int i = 0; i < enemies.Count; i++)
                {
                    enemies[i].RemoveCombatElement(electro);
                    enemies[i].RestoreHpOutsideCombat(hp[i] - enemies[i].HpCurr);
                }
            }
            var allies = mage.CommandCandidates(ArcaneCommands.Find(32095));
            var strongest = allies.Last();
            var boost = YvAddTestStatus(strongest, 992182, "verify.class.specialAttack",
                new StatModifierEffect(BaseEnums.StatType.SpecialAttack, 1000));
            try
            {
                var buff = mage.PickAutoCommandTarget(ArcaneCommands.Find(32082));
                ClassCheck("특공 강화는 최고 특공 아군 지정", buff == strongest,
                    $"대상={buff?.UnitName} 특공={buff?.SpAtkCurr}");
            }
            finally { strongest.RemoveStatus(boost); }

            CommandBeginRound();
            var scheduler = GameManager.Instance.ActionScheduler;
            scheduler.AdvanceAction(allies[0], .48f);
            scheduler.AdvanceAction(allies[1], .65f);
            var signal = mage.PickAutoCommandTarget(ArcaneCommands.Find(32095));
            ClassCheck("돌격 신호는 즉시 행동할 수 있는 아군 우선", signal == allies[1],
                $"대상={signal?.UnitName}, 진행={scheduler.ActionProgress(signal)}");
        }

        private IEnumerator ClassOpenTurn(Unit unit)
        {
            var scheduler = GameManager.Instance.ActionScheduler;
            CommandBeginRound();
            scheduler.AdvanceAction(unit, 1);
            yield return CommandTickUntil(() => scheduler.IsWaitingForCommand && scheduler.CommandOwner == unit,
                unit.UnitName + " 차례 열기");
        }

        private IEnumerator ClassSubmit(Unit actor, int id, Unit target = null)
        {
            var scheduler = GameManager.Instance.ActionScheduler;
            var skill = actor.CommandData(id);
            if (skill == null) throw new InvalidOperationException($"{actor.UnitName} 행동 {id} 누락");
            int count = scheduler.ActionCount;
            if (!scheduler.SubmitCommand(skill, target ?? actor.PickAutoCommandTarget(skill)))
            {
                actor.CanUseCommand(skill, out string reason);
                throw new InvalidOperationException(CommandObserved(false, $"{actor.UnitName} {skill.name} 제출 실패 {reason}"));
            }
            yield return CommandTickUntil(() => scheduler.ActionCount > count && !scheduler.IsPresenting && !actor.isCasting,
                actor.UnitName + " " + skill.name);
        }

        private IEnumerator ClassSingle(Unit actor, int id, Unit target = null)
        {
            yield return ClassOpenTurn(actor);
            yield return ClassSubmit(actor, id, target);
            yield return CommandTickUntil(() => GameManager.Instance.ActionScheduler.TurnOwner == null, "자연 차례 종료");
        }

        private IEnumerator ScenarioClassBattle(VerifyScenarioRequest config)
        {
            _yvFailures.Clear();
            _cfActionIdSequence = 0;
            var run = RunManager.Instance;
            var game = GameManager.Instance;
            var scheduler = game.ActionScheduler;
            bool wasEnabled = game.enabled, manual = scheduler.DebugManualCommandInput, automatic = CommandBattle.ForceAutomatic;
            var original = run.CaptureDebugSnapshot();
            Unit Ally(int id) => AliveAllies().First(u => u.ID == id && u.IsOnField);
            int Left(Unit actor, int skill) => actor.CommandCharges(actor.CommandData(skill));
            try
            {
                if (run.ClassCap != 1 || !new[] { 81, 3, 160, 165, 168 }.All(id => AliveAllies().Any(u => u.ID == id)))
                    throw new InvalidOperationException("class-battle은 새 런의 party5_command_phase4 편성이 필요합니다.");
                CheckClassRoster();
                yield return CommandPrepareScene(config, value => wasEnabled = value);
                scheduler.DebugManualCommandInput = true;
                CommandBattle.ForceAutomatic = false;
                TmQuiet();
                var scout = Ally(165);
                var mage = Ally(168);
                var marie = Ally(160);
                var mixed = Ally(81);
                var sabah = Ally(3);
                foreach (var hero in AliveAllies()) hero.RestoreHpOutsideCombat(hero.HpMax);
                for (int i = 2; i <= 8; i++)
                {
                    ClassAdvance(scout, "마셜");
                    ClassAdvance(mage, "아케인", skill: i == 8 ? 32118 : 0);
                    ClassAdvance(mixed, i <= 4 ? "마셜" : "아케인", i <= 4 ? "나이트" : "배틀메이지");
                    ClassAdvance(sabah, i <= 5 ? "마셜" : "디바인", i <= 5 ? "스카우트" : "워락");
                }
                ClassCheck("4+4 나이트·배틀메이지", mixed.MartialLevel == 4 && mixed.ArcaneLevel == 4 &&
                    mixed.ActionsPerTurn == 2 && mixed.SpellSlotsMax == 4 && MartialCommands.MaxSmites(mixed) == 3 &&
                    mixed.CommandData(31011) != null && mixed.CommandData(ArcaneCommands.Infusion) != null &&
                    Unit.Feats.Count(mixed.HasFeat) == 2, mixed.ClassSummary + " " + mixed.FeatSummary);
                ClassCheck("5+3 스카우트·워락", sabah.MartialLevel == 5 && sabah.DivineLevel == 3 &&
                    sabah.CommandData(31019) != null && sabah.CommandData(33016) != null && sabah.CommandData(33017) == null &&
                    sabah.CommandData(31008).cost == CommandCost.Stack && Unit.Feats.Count(sabah.HasFeat) == 2,
                    sabah.ClassSummary + " " + sabah.FeatSummary);

                CheckClassAutoTargets(mage);
                // 실제 한 차례에만 네 명령을 이어서 쓰며 행동 ID, 강타 공유 한도, 차례 수를 대조한다.
                using (var log = new YvRecorder())
                {
                    yield return ClassOpenTurn(scout);
                    var surge = scout.CommandData(31010);
                    int turn = scout.TurnCount;
                    bool before = scheduler.CommandChoicesRemaining == 3;
                    bool used = scheduler.SubmitCommand(surge, scout);
                    ClassCheck("스카우트 8 행동 폭증", before && used && scheduler.CommandChoicesRemaining == 4 &&
                        scheduler.ActionCount == 0 && Left(scout, 31010) == 1 && !scheduler.SubmitCommand(surge, scout),
                        $"잔여 행동={scheduler.CommandChoicesRemaining}, 폭증={Left(scout, 31010)}");
                    yield return ClassSubmit(scout, 31005);
                    yield return ClassSubmit(scout, 31005);
                    ClassCheck("전투당 강타 2회 소진", !scout.CanUseCommand(scout.CommandData(31005), out _) &&
                        MartialCommands.Remaining(scout, scout.CommandData(31005)) == 0, $"행동={scheduler.ActionCount}");
                    var wounded = scout.CommandCandidates(scout.CommandData(31024)).Last();
                    bool skipped = scout.PickAutoCommand()?.code != 31024;
                    ActionDot.Apply(mage, wounded, ActionDotKind.Poison, inheritedHit: true);
                    var pursuit = scout.PickAutoCommand();
                    ClassCheck("자동 상흔 추격은 상처가 있는 적에게만 사용", skipped && pursuit?.code == 31024 &&
                        scout.PickAutoCommandTarget(pursuit) == wounded, $"맹독 전 제외={skipped}, 맹독 후={pursuit?.code}");
                    wounded.RemoveStatusByKey(ActionDot.Key(ActionDotKind.Poison));
                    yield return ClassSubmit(scout, 31000);
                    yield return ClassSubmit(scout, 31001);
                    var actions = log.Started.Where(e => e.Unit == scout && e.Kind == ActionScheduler.ActionKind.Normal).ToList();
                    ClassCheck("한 차례에 서로 다른 일반행동 4회", scout.TurnCount == turn && scheduler.TurnsTaken == 1 &&
                        actions.Count == 4 && actions.Select(a => a.ActionId).Distinct().Count() == 4 &&
                        scheduler.CommandChoicesRemaining == 0 && log.Dealt.Count(d => d.Attacker == scout) >= 3,
                        $"차례={scheduler.TurnsTaken}, 행동ID={string.Join(",", actions.Select(a => a.ActionId))}");
                    yield return CommandTickUntil(() => scheduler.TurnOwner == null, "폭증 차례 마감");
                }

                mage.ClearUltimateResource();
                yield return ClassSingle(mage, 32011);
                mage.ClearUltimateResource();
                mage.AddUltimateResource(19);
                ClassCheck("슬롯 1칸 사용·마나 19 회복 불가", mage.SpellSlotsRemaining == 11 &&
                    !mage.CanUseCommand(mage.CommandData(32000), out _),
                    $"슬롯={mage.SpellSlotsRemaining}, 마나={mage.ManaCurr}");
                mage.AddUltimateResource(20);
                yield return ClassSingle(mage, 32000);
                ClassCheck("비전 회복 실제 1칸만 지불", mage.SpellSlotsRemaining == 12 && mage.ManaCurr == 19,
                    $"슬롯={mage.SpellSlotsRemaining}, 마나={mage.ManaCurr}");
                yield return ClassSingle(mage, 32011);

                // 기본 디바인 행동만 소진한 뒤 마리의 실제 특성·초월기가 계속 발동하는지 확인한다.
                marie.ClearUltimateResource();
                scout.ModifyHp(scout.HpMax / 2);
                int hp = scout.HpCurr;
                yield return ClassSingle(marie, 33001, scout);
                ClassCheck("대상 체력 치유·기술별 소모", scout.HpCurr - hp == Mathf.RoundToInt(scout.HpMax * .35f) &&
                    Left(marie, 33001) == 1 && Left(marie, 33005) == 1,
                    $"치유={scout.HpCurr - hp}/{scout.HpMax}, 잔여={Left(marie, 33001)}/{Left(marie, 33005)}");
                scout.ModifyHp(scout.HpMax / 2);
                yield return ClassSingle(marie, 33001, scout);
                scout.ModifyHp(scout.HpMax / 2);
                yield return ClassSingle(marie, 33005);
                bool Empty() => Left(marie, 33001) == 0 && Left(marie, 33005) == 0;
                ClassCheck("새 전투·마나 충전으로 휴식 행동 복구 불가", Empty() &&
                    !marie.CanUseCommand(marie.CommandData(33001), out _) && !marie.CanUseCommand(marie.CommandData(33005), out _),
                    $"잔여={Left(marie, 33001)}/{Left(marie, 33005)}");
                CommandBeginRound();
                scout.ModifyHp(1);
                using (var log = new YvRecorder())
                {
                    marie.CastPassiveCode();
                    bool Emergency() => log.Finished.Any(a => a.Unit == marie && a.Kind == ActionScheduler.ActionKind.PriorityAdditional);
                    yield return CommandTickUntil(() => Emergency() && !scheduler.IsPresenting, "긴급 치유");
                    ClassCheck("휴식 소진 후 마리 긴급 치유", Empty() && Emergency() && scout.HpCurr > 1,
                        $"대상 체력={scout.HpCurr}, 잔여={Left(marie, 33001)}/{Left(marie, 33005)}");
                }
                hp = scout.HpCurr;
                yield return P2Ultimate(marie);
                ClassCheck("휴식 소진 후 마리 고유 초월기", Empty() && scout.HpCurr > hp && marie.ManaCurr == 0,
                    $"치유={scout.HpCurr - hp}, 마나={marie.ManaCurr}");
                scheduler.EndRound();
                foreach (var passive in marie.ActivePassiveCodes.ToList()) passive.StopCode();
                ClassAdvance(marie, "디바인");
                ClassCheck("최대 충전 증가분만 지급", Left(marie, 33001) == 1 && marie.CommandData(33001).charges == 3 &&
                    Left(marie, 33005) == 0, $"상처 치료={Left(marie, 33001)}/{marie.CommandData(33001).charges}");
                ClassAdvance(marie, "디바인", "팔라딘", 33003);
                ClassAdvance(marie, "디바인");
                ClassAdvance(marie, "디바인", skill: 33008);
                for (int i = 1; i <= 3; i++) ClassAdvance(marie, "아케인", "프리스트");
                scout.ModifyHp(scout.HpMax / 2);
                yield return ClassSingle(marie, 33001, scout);
                yield return ClassSingle(marie, 33003);
                bool shield = scout.ShieldCurr > 0 && Concentration.IsActive(marie, "command.skill.33003");
                yield return ClassSingle(marie, 33008);
                ClassCheck("집중 교체와 보호막 회수", shield && scout.ShieldCurr == 0 &&
                    !Concentration.IsActive(marie, "command.skill.33003") && Concentration.IsActive(marie, "command.skill.33008"),
                    $"시전 직후 보호막={shield}, 현재={scout.ShieldCurr}");
                yield return ClassSingle(marie, 33012, scout);
                ClassCheck("수호 맹세 2인 보호막", scout.ShieldCurr > 0 && marie.ShieldCurr > 0 &&
                    Left(marie, 33012) == 1 && Empty(), $"자신={marie.ShieldCurr}, 아군={scout.ShieldCurr}");
                sabah.ClearUltimateResource();
                yield return ClassOpenTurn(sabah);
                yield return ClassSubmit(sabah, 33016);
                ClassCheck("마나 없는 워락의 낙인", Left(sabah, 33016) == 1 && scheduler.CommandChoicesRemaining == 1,
                    $"잔여={Left(sabah, 33016)}, 행동={scheduler.CommandChoicesRemaining}");
                yield return ClassSubmit(sabah, 31001);
                yield return CommandTickUntil(() => scheduler.TurnOwner == null, "혼합 차례 마감");

                // 전투 중 저장을 열지 않는다. 준비 단계로 돌아와 게임의 런 저장 DTO와 복원 경로를 사용한다.
                scheduler.EndRound();
                game.gameState = BaseEnums.GameState.Preparation;
                var saved = run.CaptureDebugSnapshot();
                saved.lastClassBossStage = 56;
                var expected = saved.heroUnits.ToDictionary(h => h.unitId, h => JsonUtility.ToJson(h));
                game.DebugResetBattle();
                run.RestoreDebugSnapshot(JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(saved)));
                ResolveOdysseyRecruitForVerification();
                yield return null;
                var restored = run.CaptureDebugSnapshot();
                bool same = restored.heroUnits.Count == expected.Count && restored.heroUnits.All(h =>
                {
                    var before = JsonUtility.FromJson<UnitSaveData>(expected[h.unitId]);
                    return h.classSteps.Count == 8 && h.defaultCommand == before.defaultCommand &&
                        h.classSteps.Select(step => JsonUtility.ToJson(step)).SequenceEqual(before.classSteps.Select(step => JsonUtility.ToJson(step))) &&
                        h.commandCharges.Select(c => (c.code, c.remaining)).SequenceEqual(before.commandCharges.Select(c => (c.code, c.remaining))) &&
                        h.commandSpellSlots.remaining == before.commandSpellSlots.remaining;
                });
                marie = Ally(160);
                sabah = Ally(3);
                mage = Ally(168);
                ClassCheck("56층 보상·8레벨 이력·소진 0회 이어하기", run.ClassCap == 8 && same && Empty() &&
                    mage.SpellSlotsRemaining == 11 && Left(sabah, 33016) == 1 && Ally(81).MartialBranch == "나이트",
                    $"한도={run.ClassCap}, 이력={same}, 치유={Left(marie, 33001)}/{Left(marie, 33005)}, 슬롯={mage.SpellSlotsRemaining}");
                game.RestorePreparationState(false, 2);
                bool shortRest = game.TryShortRest();
                ClassCheck("짧은 휴식은 단기만 충전", shortRest && game.ShortRestCharges == 1 &&
                    Left(marie, 33001) == 3 && Left(marie, 33005) == 0 && Left(sabah, 33016) == 2 &&
                    mage.SpellSlotsRemaining == 12, $"회복={shortRest}, 치유={Left(marie, 33001)}/{Left(marie, 33005)}, 슬롯={mage.SpellSlotsRemaining}");
                game.RestorePreparationState(false, 1);
                game.inventoryManager.AddItem(5003);
                game.inventoryManager.AddItem(5003);
                bool longRest = game.TryLongRest();
                ClassCheck("긴 휴식은 장기·단기·짧은 휴식을 충전", longRest && game.ShortRestCharges == 2 &&
                    Left(marie, 33001) == 3 && Left(marie, 33005) == 1 && Left(marie, 33008) == 1 &&
                    Left(Ally(165), 31010) == 2, $"회복={longRest}, 치유={Left(marie, 33001)}/{Left(marie, 33005)}");
            }
            finally
            {
                scheduler.EndRound();
                scheduler.DebugManualCommandInput = manual;
                CommandBattle.ForceAutomatic = automatic;
                game.enabled = wasEnabled;
                game.DebugResetBattle();
                run.RestoreDebugSnapshot(original);
                ResolveOdysseyRecruitForVerification();
            }
            OsFinish(wasEnabled);
        }
    }
}
#endif
