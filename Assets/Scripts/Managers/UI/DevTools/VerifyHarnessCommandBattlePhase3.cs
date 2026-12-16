#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Command;
using Combat;
using Core;
using Effects.Base;
using Effects.Buffs;
using Entities;
using Entities.Status;
using UnityEngine;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private sealed class Phase3SlotBonus : BaseEffect
        {
            public Phase3SlotBonus() : base(0) { }
            public override int ShortRestSpellSlotRecoveryBonus(Unit unit) => unit == Target ? 2 : 0;
        }
        private IEnumerator ScenarioCommandBattlePhase3(VerifyScenarioRequest config)
        {
            _yvFailures.Clear(); bool enabled = true;
            yield return CommandPrepareScene(config, value => enabled = value);
            var scheduler = GameManager.Instance.ActionScheduler;
            bool manual = scheduler.DebugManualCommandInput, automatic = CommandBattle.ForceAutomatic;
            var allies = AliveAllies(); var enemies = AliveEnemies();
            void Check(string name, bool pass, string actual = "") => YvCheck("명령3 " + name, "확정 키트 계약", CommandObserved(pass, actual), pass);
            Unit himiko = allies.FirstOrDefault(u => u.ID == 44), eresh = allies.FirstOrDefault(u => u.ID == 167),
                sabah = allies.FirstOrDefault(u => u.ID == 3);
            if (himiko == null || eresh == null || sabah == null || enemies.Count < 3)
            { FailCurrent("명령3 전용 편성과 적3체 이상 필요"); yield break; }
            var target = enemies[0]; int burst = 0, dispel = 0;
            void Signal(Unit source, Unit victim, UnitStatus status)
            {
                if (status.Key == "command.signal." + CommandPhase3Trait.BurstId) burst++;
                if (status.Key == "command.signal.30672") dispel++;
            }
            Unit.AnyNegativeStatusGranted += Signal;
            try
            {
                CommandQuietWithTraits(); CommandBattle.ForceAutomatic = false; scheduler.DebugManualCommandInput = true;
                foreach (var enemy in enemies)
                {
                    enemy.Stats.Set(BaseEnums.StatType.MaxHp, 1000000); enemy.RefreshAttributes();
                    enemy.RestoreHpOutsideCombat(enemy.HpMax);
                }
                foreach (var ally in allies) { CfNoCrit(ally); CfEnsureEffectHit(ally, enemies); }
                var curse = himiko.CommandData(30441); var field = himiko.CommandData(30442);
                himiko.RecoverCommandCharges(true);
                yield return P2Command(himiko, 30441);
                Check("슬롯1 차감·저주2턴", himiko.SpellSlotsRemaining == 3 && target.HasStatusKey("command.skill.30441"));
                yield return P2Command(himiko, 30442);
                Check("슬롯3 차감·부족 비활성", himiko.SpellSlotsRemaining == 0 && !himiko.CanUseCommand(curse, out _) && !himiko.CanUseCommand(field, out _));
                Check("부족 명령 실행 거부·차감 없음",!himiko.ExecuteCommand(curse,target)&&himiko.SpellSlotsRemaining==0);
                var save = new UnitSaveData { currentHP = himiko.HpCurr };
                himiko.WriteRunState(save);
                var copy = SaveSystem.ReadUnitRunState(JsonUtility.ToJson(save));
                himiko.RecoverCommandCharges(true); himiko.RestoreRunState(copy);
                Check("0슬롯 JSON 저장·복원", himiko.SpellSlotsRemaining == 0);
                himiko.RecoverCommandCharges(false); Check("짧은 휴식+1", himiko.SpellSlotsRemaining == 1);
                CommandParts.Buff(himiko, himiko, 148000, "슬롯 회복 검증", new Phase3SlotBonus(), 5);
                Check("회복량 계산 훅", himiko.ShortRestSpellSlotRecovery == 3);
                himiko.RecoverCommandCharges(false); Check("훅 적용·최대 제한", himiko.SpellSlotsRemaining == 4);
                himiko.RemoveStatusByKey("command.skill.148000");
                himiko.RestoreRunState(SaveSystem.ReadUnitRunState("{\"currentHP\":950}"));
                Check("구저장 누락 시 가득", himiko.SpellSlotsRemaining == 4);
                yield return P2Command(himiko, 30441); himiko.RecoverCommandCharges(true);
                Check("긴 휴식 전부", himiko.SpellSlotsRemaining == himiko.SpellSlotsMax);

                var trait = himiko.ActivePassiveCodesResolved().OfType<CommandPhase3Trait>().Single();
                trait.StopCode(); trait.CastCode(); target.RemoveAllNegativeStatuses(); burst = 0;
                P2Debuff(eresh, target, 148010); P2Debuff(eresh, target, 148011);
                Check("부여자 무관 맹화2·중립", target.GetAllStatuses().Count(s => s.Key.StartsWith(CommandPhase3Trait.BlazeKey)) == 2 &&
                    target.GetAllStatuses().Where(s => s.Key.StartsWith(CommandPhase3Trait.BlazeKey)).All(s => !s.CountsAsDebuff));
                target.RemoveAllNegativeStatuses();
                Check("정화로 맹화 제거 안 됨", target.GetAllStatuses().Count(s => s.Key.StartsWith(CommandPhase3Trait.BlazeKey)) == 2);
                sabah.ClearUltimateResource(); int hp = target.HpCurr;
                yield return NordAction(eresh, ActionScheduler.ActionKind.Special, s => s.EnqueueSpecial(eresh, "phase3.blaze", "폭발 검사", () =>
                    target.NotifyDebuffApplied(eresh, CommandParts.DebuffSignal(eresh, target, 148012, "검증 성공"))));
                Check("맹화 폭발·재진입0·고정피해", burst == 1 && !target.GetAllStatuses().Any(s => s.Key.StartsWith(CommandPhase3Trait.BlazeKey)) &&
                    hp-target.HpCurr == Mathf.RoundToInt(himiko.SpAtkCurr));
                Check("사바흐 행동당 스택 연동", sabah.ManaCurr == 1, $"mana={sabah.ManaCurr} burst={burst}");
                trait.StopCode(); // 다음 실험은 상태별 수치를 고립한다.

                CommandPhase3Trait.SummonField(himiko, field); trait.CastCode();
                yield return NordAction(target, ActionScheduler.ActionKind.Special, s => s.EnqueueSpecial(target, "phase3.field", "결계 검사", () => { }));
                var shred = target.GetAllStatuses().FirstOrDefault(s => s.Key == "command.skill.130442");
                Check("적 행동마다 방어20%·1턴", shred?.Duration == 1 && shred.Effects.Any(e =>
                    Mathf.Abs(e.EffectObject.StatPercentModifier(target, BaseEnums.StatType.Defense) + .2f) < .001f));
                // 수명은 추가행동 수가 아니라 히미코 BeginTurn에서만 전진한다.
                himiko.BeginTurn(); himiko.BeginTurn(); Check("결계2턴 뒤 유지", himiko.HasStatusKey(CommandPhase3Trait.FieldKey));
                himiko.BeginTurn(); Check("결계3턴 만료", !himiko.HasStatusKey(CommandPhase3Trait.FieldKey));
                trait.StopCode();

                foreach (var enemy in enemies) enemy.RemoveAllNegativeStatuses();
                var wound = eresh.CommandData(30670);
                for (int i = 0; i < 7; i++) P2Debuff(eresh, target, 148020+i);
                Check("디버프 피해5개 상한", CommandParts.DebuffDamage(target, wound, 100) == 160);
                Check("자동 대상 디버프 우선", eresh.PickAutoCommandTarget(wound) == target);
                var feast = eresh.ActivePassiveCodesResolved().OfType<CommandDotFeast>().Single();
                foreach (var ally in allies) ally.ModifyHp(ally.HpMax/4);
                int before = himiko.HpCurr, heal = Mathf.RoundToInt(eresh.HpMax * feast.HealRatio);
                yield return NordAction(eresh, ActionScheduler.ActionKind.Special, s => s.EnqueueSpecial(eresh, "phase3.dot", "회복 예산", () =>
                {
                    for (int i=0;i<5;i++)
                    {
                        long root=ActionDot.NextRootId();
                        for(int repeat=0;repeat<2;repeat++) target.TakeDamage(new DamageContext(eresh,10,BaseEnums.CodeType.Effect,new List<int>())
                        {IsDamageOverTime=true,DotRootId=root,DotTrigger=repeat==0?DotTriggerKind.Natural:DotTriggerKind.Derived});
                    }
                }));
                Check("실제DOT 회복3회·원본틱 파생중복 없음", himiko.HpCurr-before == heal*3 && feast.HealsThisAction == 3, $"hpDelta={himiko.HpCurr-before} expectedHeal={heal} count={feast.HealsThisAction}");
                before = himiko.HpCurr;
                void DotProbe() => target.TakeDamage(new DamageContext(eresh, 10, BaseEnums.CodeType.Effect, new List<int>())
                    { IsDamageOverTime=true, DotRootId=ActionDot.NextRootId() });
                IEnumerator Child() { DotProbe(); yield break; }
                IEnumerator Parent()
                {
                    try
                    {
                        for(int i=0;i<3;i++) DotProbe();
                        yield return scheduler.RunPreAttackInterrupt(sabah,"명령3 예산 개입",Child);
                        for(int i=0;i<3;i++) DotProbe();
                    }
                    finally { eresh.isCasting=false; }
                }
                yield return NordAction(eresh,ActionScheduler.ActionKind.Special,s=>s.EnqueueSpecial(eresh,"phase3.nested","중첩 예산",()=>
                    { eresh.isCasting=true; eresh.StartCoroutine(Parent()); }));
                Check("선제개입 뒤 부모 예산 보존",himiko.HpCurr-before==heal*4,$"hpDelta={himiko.HpCurr-before} expected={heal*4}");
                eresh.FillUltimateResource();
                yield return P2Command(eresh,30671);
                Check("고통스러운 상처 전체 적용·마나40",eresh.ManaCurr==60&&enemies.All(u=>u.HasStatusKey(Effects.Negative.HealingReductionStatus.StatusKey)));
                var healing = target.GetAllStatuses().Single(s=>s.Key==Effects.Negative.HealingReductionStatus.StatusKey);
                Check("치유량50%·3턴", healing.Duration==3 && healing.Effects.Any(e=>e.EffectObject.HealingReceivedMultiplierModifier(target)==.5f));
                CommandParts.Buff(target,target,148030,"제거1",new StatModifierEffect(BaseEnums.StatType.Attack,.1f,true),5);
                CommandParts.Buff(target,target,148031,"제거2",new MarkerBuffEffect(),5);
                CommandParts.ApplyHostileParts(eresh,target,new CommandActionData{code=30672,dispel=true,hitChance=0});
                Check("버프 제거 명중실패 보존",target.HasStatusKey("command.skill.148030")&&dispel==0);
                CommandParts.Buff(target,target,148032,"저항",new NegativeStatusWardEffect(),5);
                CommandParts.ApplyHostileParts(eresh,target,eresh.CommandData(30672));
                Check("버프 제거 상태저항 보존",target.HasStatusKey("command.skill.148030")&&dispel==0);
                target.RemoveStatusByKey("command.skill.148032");
                var rule=BuffStatus.Create(148033,"phase3.rule","전투 규칙",target,target,new MarkerBuffEffect(),isBeneficial:true);
                rule.IsBattleRule=true; target.AddStatus(rule);
                CommandParts.ApplyHostileParts(eresh,target,eresh.CommandData(30672));
                Check("버프 전부 제거·디버프 신호1", !target.HasStatusKey("command.skill.148030")&&!target.HasStatusKey("command.skill.148031")&&dispel==1);
                Check("전투 규칙 해제 제외",target.HasStatusKey("phase3.rule"));
                CommandParts.ApplyHostileParts(eresh,target,eresh.CommandData(30672));
                Check("제거할 버프 없으면 신호 없음",dispel==1);
                var reduction = target.GetAllStatuses().Single(s=>s.Key==Effects.Negative.HealingReductionStatus.StatusKey);
                Effects.Negative.HealingReductionStatus.Apply(target,eresh,9,"실패 갱신",.5f,EffectHitScaling.Proportional,0);
                Check("치유 감소 실패 시 기존 상태 보존",target.GetAllStatuses().Contains(reduction));
                CommandParts.Buff(target,target,148034,"실제 제거",new MarkerBuffEffect(),5);
                eresh.FillUltimateResource(); yield return P2Command(eresh,30672);
                Check("평등한 안식 실제 공격·마나50",eresh.ManaCurr==50&&!target.HasStatusKey("command.skill.148034"));
                foreach(var ally in allies) { ally.ModifyHp(ally.HpMax/4); P2Debuff(target,ally,148040); }
                before=himiko.HpCurr; yield return P2Ultimate(eresh);
                Check("명계의 문 대상HP25%·마나전부",himiko.HpCurr-before==Mathf.RoundToInt(himiko.HpMax*.25f)&&eresh.ManaCurr==0);
                Check("명계의 문 전원 정화·DOT만25%",allies.All(u=>!u.HasNegativeStatus()&&u.HasStatusKey("command.skill.231167")));
                var dotBuff=himiko.GetAllStatuses().Single(s=>s.Key=="command.skill.231167");
                var dot=new DamageContext(himiko,100,BaseEnums.CodeType.Effect,new List<int>()){IsDamageOverTime=true};
                var direct=new DamageContext(himiko,100,BaseEnums.CodeType.Normal,new List<int>());
                Check("DOT 버프3턴·직접피해 제외",dotBuff.Duration==3 && dotBuff.Effects.Any(e=>e.EffectObject.OutgoingDamageModifier(himiko,target,dot)==1.25f&&e.EffectObject.OutgoingDamageModifier(himiko,target,direct)==1));
            }
            finally
            {
                Unit.AnyNegativeStatusGranted -= Signal; scheduler.EndRound(); scheduler.DebugManualCommandInput=manual; CommandBattle.ForceAutomatic=automatic;
                foreach(var ally in allies) foreach(var passive in ally.ActivePassiveCodesResolved()) passive.StopCode();
                GameManager.Instance.enabled=enabled; GameManager.Instance.gameState=BaseEnums.GameState.Preparation;
            }
            OsFinish(enabled);
        }
    }
}
#endif
