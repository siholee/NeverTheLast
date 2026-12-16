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
        // 검증에서만 고유 소환의 생성 경위를 재현한다. 실제 로스터의 기술·활성 여부는 유지한다.
        private sealed class ClassSummonFixture : ISummonerPolicy
        {
            public SummonStyle Style => SummonStyle.Cohort;
            public int Cap => 3;
            public SummonSpec Spec => new()
            {
                Id = 904, Kind = "verify_class", Name = "검증 수호령", Element = "Geo",
                PortraitKey = "ISIS_PORTRAIT", Hp = 100, Speed = 0, Targetable = false
            };
            public void OnOverflow(Unit owner, Unit oldest) { }
        }

        private IEnumerator ScenarioClassDivine(VerifyScenarioRequest config)
        {
            _yvFailures.Clear();
            _cfActionIdSequence = 0;
            var run = RunManager.Instance;
            var game = GameManager.Instance;
            var scheduler = game.ActionScheduler;
            bool wasEnabled = game.enabled, manual = scheduler.DebugManualCommandInput, automatic = CommandBattle.ForceAutomatic;
            var original = run.CaptureDebugSnapshot();
            Unit druid = null, paladin = null;
            Unit Ally(int id) => AliveAllies().First(u => u.ID == id && u.IsOnField);
            int Left(Unit actor, int skill) => actor.CommandCharges(actor.CommandData(skill));
            try
            {
                if (run.ClassCap != 1) throw new InvalidOperationException("class-divine은 새 런이 필요합니다.");
                yield return CommandPrepareScene(config, value => wasEnabled = value);
                scheduler.DebugManualCommandInput = true;
                CommandBattle.ForceAutomatic = false;
                TmQuiet();
                druid = Ally(160);
                paladin = Ally(81);
                var warlock = Ally(3);
                for (int i = 2; i <= 8; i++)
                {
                    ClassAdvance(druid, "디바인", "드루이드", i == 3 ? DivineCommands.Release : 0);
                    ClassAdvance(paladin, "디바인", "팔라딘");
                    ClassAdvance(warlock, "디바인", "워락");
                }
                DivineCommands.BeginBattle(druid);
                var enemy = AliveEnemies().First();
                const string power = "command.divine.bond.power";
                int Stacks() => druid.ActiveStatuses.FirstOrDefault(s => s.Key == power)?.DisplayStackCount ?? 0;
                bool Ready(int id) => druid.CanUseCommand(druid.CommandData(id), out _);
                var bond = druid.ActiveStatuses.Single(s => s.Key == "command.divine.bond").Effects[0].EffectObject;
                float Bonus(Unit summon = null)
                {
                    var context = new DamageContext(druid, 100, BaseEnums.CodeType.Normal, null) { SummonActor = summon };
                    return bond.OutgoingDamageModifier(druid, enemy, context);
                }

                Summons.Register(paladin, new ClassSummonFixture());
                Summons.Register(druid, new ClassSummonFixture());
                var other = Summons.Create(paladin);
                var external = Summons.Create(druid, SummonSource.External);
                ClassCheck("드루이드 동료·외부 소환 제외", other != null && external != null && !Ready(33014) && !Ready(33015) &&
                    Mathf.Approximately(Bonus(external), 1) && Left(druid, 33014) == 3 && Left(druid, 33015) == 1,
                    $"호응={Left(druid, 33014)}, 공명={Left(druid, 33015)}, 외부 배율={Bonus(external)}");

                YvAddTestStatus(druid, 99871, DivineCommands.TransformationKey, new LifetimeMarkerEffect(null));
                ClassCheck("고유 변신 직접 피해", Ready(33014) && Mathf.Approximately(Bonus(), 1.35f), $"배율={Bonus()}");
                yield return ClassSingle(druid, 33014);
                ClassCheck("호응 2회·중첩 불가", Stacks() == 2 && !Ready(33015) && Left(druid, 33014) == 2,
                    $"강화={Stacks()}, 잔여={Left(druid, 33014)}");
                yield return ClassSingle(druid, 31000, enemy);
                ClassCheck("변신 중 직접 공격 횟수 차감", Stacks() == 1, $"강화={Stacks()}");
                yield return ClassSingle(druid, 31000, enemy);
                ClassCheck("호응 소진 후 변신 유지", Stacks() == 0 && Ready(33015) && druid.HasStatusKey(DivineCommands.TransformationKey),
                    $"강화={Stacks()}, 변신={druid.HasStatusKey(DivineCommands.TransformationKey)}");
                yield return ClassSingle(druid, 33014);
                druid.RemoveStatusByKey(DivineCommands.TransformationKey);
                ClassCheck("변신 종료 강화 회수", Stacks() == 0 && !Ready(33014) && Left(druid, 33014) == 1,
                    $"강화={Stacks()}, 잔여={Left(druid, 33014)}");

                var own = Summons.Create(druid);
                var second = Summons.Create(druid);
                ClassCheck("고유 소환만 상시 강화·상한 유지", own != null && second != null && Ready(33015) &&
                    Mathf.Approximately(Bonus(own), 1.35f) && Mathf.Approximately(Bonus(), 1) && Summons.Create(druid) == null,
                    $"소환 배율={Bonus(own)}, 본체={Bonus()}, 소환수={Summons.Of(druid).Count}");
                yield return ClassSingle(druid, 33015);
                var direct = new DamageContext(enemy, 100, BaseEnums.CodeType.Normal, null);
                float guard = bond.ReceivingDamageModifier(own, direct);
                ClassCheck("공명 4회·피해 경감", Stacks() == 4 && Mathf.Approximately(guard, .85f * .75f) &&
                    Left(druid, 33015) == 0, $"강화={Stacks()}, 경감 후={guard}");
                own.Die(null);
                bool retained = Stacks() == 4;
                var replacement = Summons.Create(druid);
                second.Die(null);
                ClassCheck("기존 소환수 전원 사망·재소환 복제 불가", retained && replacement != null &&
                    Stacks() == 0 && Ready(33014) && !Ready(33015), $"기존 1기 유지={retained}, 강화={Stacks()}");

                var front = AliveAllies().Where(u => u.IsOnField && u.currentCell != null &&
                    u.currentCell.xPos == GridManager.Instance.GetFrontColumn(false)).ToList();
                foreach (var unit in front) unit.ModifyHp(unit.HpMax / 2);
                yield return ClassSingle(paladin, 33013);
                ClassCheck("성역 전열 치유·집중", front.Count > 0 && front.All(u => u.HpCurr > u.HpMax / 2) &&
                    Concentration.IsActive(paladin, "command.skill.33013") && Left(paladin, 33013) == 0, $"전열={front.Count}");
                bool simultaneous = false;
                void OnShield(Unit recipient, Unit source, int amount)
                {
                    if (recipient == druid && source == paladin && amount > 0)
                        simultaneous = Concentration.IsActive(paladin, "command.skill.33013");
                }
                Unit.AnyShieldGranted += OnShield;
                try { yield return ClassSingle(paladin, 33012, druid); }
                finally { Unit.AnyShieldGranted -= OnShield; }
                ClassCheck("수호 맹세 보호막·성역 병용", druid.ShieldCurr > 0 && paladin.ShieldCurr > 0 &&
                    simultaneous && !Concentration.IsActive(paladin, "command.skill.33013"),
                    $"보호막={druid.ShieldCurr}/{paladin.ShieldCurr}, 부여 시 집중={simultaneous}, 두 번째 차례 종료 시 만료");

                CfEnsureEffectHit(warlock, AliveEnemies());
                yield return ClassSingle(warlock, 33016, enemy);
                var mark = enemy.ActiveStatuses.FirstOrDefault(s => s.Key == "command.skill.33016");
                ClassCheck("워락 낙인 3턴·단기 3회", mark?.Duration == 3 && Left(warlock, 33016) == 2,
                    $"기간={mark?.Duration}, 잔여={Left(warlock, 33016)}");
                var weakened = AliveEnemies().Where(u => u.HasNegativeStatus()).ToHashSet();
                yield return ClassSingle(warlock, 33017);
                bool veil = AliveEnemies().All(u => u.ActiveStatuses.Any(s => s.Key == "command.skill.33017" && s.Duration == 3) &&
                    u.HasStatusKey("command.skill.333017") == weakened.Contains(u));
                ClassCheck("워락 장막 3턴·기존 약화에만 특방 감소", veil && weakened.Contains(enemy) &&
                    Left(warlock, 33017) == 0, $"기존 약화={weakened.Count}, 장막={veil}");

                var release = druid.CommandData(DivineCommands.Release);
                ClassCheck("해방의 기도 선택·평상시 대상 없음", release != null && !Ready(release.code) &&
                    Left(druid, release.code) == 1, $"습득={release != null}");
                if (release == null) yield break;
                warlock.ModifyHp(warlock.HpMax / 2);
                yield return ClassOpenTurn(druid);
                int hp = warlock.HpCurr;
                float before = scheduler.ActionProgress(warlock);
                ClassCheck("해방의 기도 자신·무효 대상 제외", ActionDot.Apply(enemy, druid, ActionDotKind.Bleed, inheritedHit: true) &&
                    ActionDot.Apply(enemy, warlock, ActionDotKind.Bleed, inheritedHit: true) &&
                    druid.CommandCandidates(release).SequenceEqual(new[] { warlock }) &&
                    !scheduler.SubmitCommand(release, druid) && !scheduler.SubmitCommand(release, paladin) &&
                    Left(druid, release.code) == 1, $"잔여={Left(druid, release.code)}");
                yield return ClassSubmit(druid, release.code, warlock);
                float after = scheduler.ActionProgress(warlock);
                ClassCheck("해방의 기도 정화·치유·행동 전진", druid.HasStatusKey(ActionDot.Key(ActionDotKind.Bleed)) &&
                    !warlock.HasStatusKey(ActionDot.Key(ActionDotKind.Bleed)) &&
                    warlock.HpCurr - hp == Mathf.RoundToInt(warlock.HpMax * .15f * 1.2f) &&
                    Mathf.Abs(after - Mathf.Min(1, before + .4f)) < .001f && Left(druid, release.code) == 0,
                    $"치유={warlock.HpCurr - hp}, 게이지={before:F3}→{after:F3}, 잔여={Left(druid, release.code)}");
                yield return CommandTickUntil(() => scheduler.TurnOwner == null, "해방의 기도 차례 종료");
                druid.RecoverCommandCharges(false);
                ClassCheck("해방의 기도 짧은 휴식·장기 기술 분리", Left(druid, release.code) == 1 &&
                    Left(druid, 33015) == 0, $"기도={Left(druid, release.code)}, 공명={Left(druid, 33015)}");
            }
            finally
            {
                Summons.Unregister(druid);
                Summons.Unregister(paladin);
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
