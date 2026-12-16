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
using UnityEngine;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private void P2Check(string name, bool pass, string actual = "") => YvCheck("명령2 " + name, "확정 키트 계약", CommandObserved(pass, actual), pass);
        private IEnumerator P2Command(Unit unit, int id)
        {
            var scheduler = GameManager.Instance.ActionScheduler;
            CommandBeginRound(); scheduler.DebugManualCommandInput = true;
            scheduler.AdvanceAction(unit, 1); scheduler.Tick(.01f);
            var action = unit.CommandData(id);
            // 턴 시작의 긴급 치유 등 선행 추가행동을 끝낸 뒤 실제 명령 소유자에게 제출한다.
            yield return CommandTickUntil(() => scheduler.IsWaitingForCommand && scheduler.CommandOwner == unit, action.name + " 입력 준비");
            var target = unit.PickAutoCommandTarget(action);
            bool submitted = scheduler.SubmitCommand(action, target);
            unit.CanUseCommand(action, out string reason);
            P2Check(action.name + " 제출", submitted, $"submitted={submitted} owner={scheduler.CommandOwner?.ID} target={target?.ID} usableReason={reason} slots={unit.SpellSlotsRemaining}");
            bool finished = false;
            void End(Unit actor, ActionScheduler.ActionKind kind) { if (actor == unit && kind == ActionScheduler.ActionKind.Normal) finished = true; }
            ActionScheduler.AnyActionFinished += End;
            try
            {
                yield return CommandTickUntil(() => finished && !scheduler.IsPresenting && !unit.isCasting &&
                    scheduler.DebugQueuedCount(ActionScheduler.ActionKind.PriorityAdditional) == 0 &&
                    scheduler.DebugQueuedCount(ActionScheduler.ActionKind.Additional) == 0, action.name);
            }
            finally { ActionScheduler.AnyActionFinished -= End; }
        }
        private IEnumerator P2Ultimate(Unit unit)
        {
            var scheduler = GameManager.Instance.ActionScheduler;
            CommandBeginRound(); unit.FillUltimateResource();
            bool finished = false;
            void End(Unit actor, ActionScheduler.ActionKind kind) { if (actor == unit && kind == ActionScheduler.ActionKind.Ultimate) finished = true; }
            ActionScheduler.AnyActionFinished += End;
            try
            {
                P2Check(unit.UnitName + " 초월 예약", scheduler.RequestUltimate(unit, unit.CommandCandidates(unit.CommandUltimate).FirstOrDefault()));
                yield return CommandTickUntil(() => finished && !scheduler.IsPresenting && !unit.isCasting &&
                    scheduler.DebugQueuedCount(ActionScheduler.ActionKind.PriorityAdditional) == 0, unit.UnitName + " 초월");
            }
            finally { ActionScheduler.AnyActionFinished -= End; }
        }
        private static void P2Debuff(Unit source, Unit target, int id)
        {
            var status = BuffStatus.Create(id, "verify.phase2." + id, "검증 디버프", source, target,
                new StatModifierEffect(BaseEnums.StatType.Speed, -.01f, true), 5, category: BaseEnums.StatusCategory.Negative);
            status.SkipEffectHitRoll = true; target.AddStatus(status);
        }
        private IEnumerator ScenarioCommandBattlePhase2(VerifyScenarioRequest config)
        {
            _yvFailures.Clear(); bool enabled = true;
            yield return CommandPrepareScene(config, value => enabled = value);
            var scheduler = GameManager.Instance.ActionScheduler;
            bool manual = scheduler.DebugManualCommandInput, automatic = CommandBattle.ForceAutomatic;
            var allies = AliveAllies(); var enemies = AliveEnemies();
            void Check(string name, bool pass, string actual = "") => P2Check(name, pass, actual);
            int hits = 0; var hitTargets = new List<Unit>();
            void Hit(DamageResolvedContext hit)
            { if (hit.Attacker?.ID is 1 or 4 && hit.Target.IsEnemy) { hits++; hitTargets.Add(hit.Target); } }
            Unit.AnyDamageDealt += Hit;
            try
            {
                CommandQuietWithTraits(); CommandBattle.ForceAutomatic = false; scheduler.DebugManualCommandInput = true;
                foreach (var enemy in enemies) { enemy.Stats.Set(BaseEnums.StatType.MaxHp, 1000000); enemy.RefreshAttributes(); enemy.RestoreHpOutsideCombat(enemy.HpMax); }
                foreach (var unit in allies) { CfNoCrit(unit); unit.RestoreHpOutsideCombat(unit.HpMax); }
                var freya = allies.FirstOrDefault(u => u.ID == 82); var marie = allies.FirstOrDefault(u => u.ID == 160);
                var sei = allies.FirstOrDefault(u => u.ID == 1); var surtr = allies.FirstOrDefault(u => u.ID == 81);
                var sabah = allies.FirstOrDefault(u => u.ID == 3); var gaudi = allies.FirstOrDefault(u => u.ID == 4);
                var vayu = allies.FirstOrDefault(u => u.ID == 64);
                if (freya == null || marie == null || sei == null || enemies.Count < 3)
                { FailCurrent("명령2 전용 편성과 적3체 이상 필요"); yield break; }
                Check("치유의 노래 정의 단일성", ReferenceEquals(freya.CommandData(30901), marie.CommandData(30901)));
                var song = freya.CommandData(30901);
                freya.RecoverCommandCharges(true); marie.RecoverCommandCharges(true);
                freya.ModifyHp(freya.HpMax / 2); int hp = freya.HpCurr;
                yield return P2Command(freya, 30901);
                Check("공유 기술 충전 유닛별 분리",freya.CommandCharges(song)==2 && marie.CommandCharges(song)==3);
                Check("치유의 노래 대상 최대HP",freya.HpCurr-hp==Mathf.RoundToInt(freya.HpMax*song.healRatio));
                int energy = freya.GetCombatResource(CommandTrait.Warmth);
                freya.RestoreHpOutsideCombat(freya.HpMax); freya.Heal(10000, freya);
                Check("과잉치유 온기 제외",freya.GetCombatResource(CommandTrait.Warmth)==energy);
                freya.ModifyHp(freya.HpMax-100); freya.Heal(100,marie);
                Check("다른 치유사 온기 제외",freya.GetCombatResource(CommandTrait.Warmth)==energy);
                freya.ModifyHp(freya.HpMax-100); freya.Heal(100,freya);
                Check("순수 치유 기록·상한",freya.GetCombatResource(CommandTrait.Warmth)==Mathf.Min(energy+100,freya.GetCombatResourceMaximum(CommandTrait.Warmth)), $"warmth={freya.GetCombatResource(CommandTrait.Warmth)} before={energy} cap={freya.GetCombatResourceMaximum(CommandTrait.Warmth)}");
                yield return P2Command(freya,30084);
                freya.ModifyHp(freya.HpMax/2); hp=freya.HpCurr;
                foreach(var effect in freya.GetAllStatuses().Single(s=>s.Key=="command.skill.30084").Effects) effect.EffectObject.OnOwnerTurn();
                Check("지속회복 시전자HP·온기",freya.HpCurr-hp==Mathf.RoundToInt(freya.HpMax*.06f));
                yield return P2Ultimate(freya);
                Check("브리싱가멘 온기·마나 전부 소모",freya.GetCombatResource(CommandTrait.Warmth)==0&&freya.ManaCurr==0);
                Check("전원 피해·치피 버프",allies.All(u=>u.HasStatusKey("command.skill.31082")&&u.HasStatusKey("command.skill.131082")));
                foreach(var u in allies){u.RemoveStatusByKey("command.skill.31082");u.RemoveStatusByKey("command.skill.131082");}
                if(surtr!=null&&sabah!=null)
                {
                    // 회복 추가행동을 경계 실험과 분리한다.
                    foreach(var p in marie.ActivePassiveCodesResolved())p.StopCode();
                    surtr.RemoveStatusByKey("command.skill.134082"); surtr.RemoveStatusByKey("command.skill.134081");
                    int max=surtr.HpMax; surtr.ModifyHp(Mathf.CeilToInt(max*.4f)-1);hp=surtr.HpCurr;
                    CommandTrait.PaySurtr(surtr);
                    Check("40% 미만 소모·버프 없음",surtr.HpCurr==hp&&!surtr.HasStatusKey("command.skill.134081"));
                    surtr.ModifyHp(Mathf.CeilToInt(max*.4f)); float attack=surtr.StatValue(BaseEnums.StatType.Attack);
                    int paid=0;
                    void Paid(Unit unit,int amount){if(unit==surtr)paid+=amount;}
                    HealthCost.AnyPaid+=Paid;
                    try{CommandTrait.PaySurtr(surtr);}finally{HealthCost.AnyPaid-=Paid;}
                    Check("40% 경계 소모·이번 공격 버프",paid==Mathf.RoundToInt(max*.1f)&&surtr.HasStatusKey("command.skill.134081")&&Mathf.Abs(surtr.StatValue(BaseEnums.StatType.Attack)/attack-1.25f)<.01f, $"paid={paid} attackBefore={attack} attackAfter={surtr.StatValue(BaseEnums.StatType.Attack)} hp={surtr.HpCurr}/{surtr.HpMax} beforeMax={max}");
                    Check("프레이아 자해 연동·HP비율 보존",surtr.HpMax==Mathf.RoundToInt(max*1.15f)&&Mathf.Abs((float)surtr.HpCurr/surtr.HpMax-.3f)<.003f, $"hp={surtr.HpCurr}/{surtr.HpMax} beforeMax={max}");
                    foreach(var ally in allies)ally.SetShield(0);
                    surtr.ModifyHp(surtr.HpMax/3);
                    yield return P2Command(surtr,30081);
                    int shield=surtr.ShieldCurr;
                    Check("수르트 실제 공격 전원 보호막",allies.All(u=>u.ShieldCurr>0));
                    yield return P2Ultimate(surtr);
                    Check("초월 다중적중 비중첩 갱신",surtr.ShieldCurr==shield);
                    var timed=surtr.GetAllStatuses().FirstOrDefault(s=>s.Key.StartsWith("command.trait.34081.") && s.Key.EndsWith(".shield"));
                    Check("수르트 기간 보호막 상태 존재",timed!=null);
                    if(timed!=null) foreach(var e in timed.Effects)e.EffectObject.OnRemove();
                    Check("기간 보호막 만료",surtr.ShieldCurr==0);
                    sabah.ClearUltimateResource();
                    Action<EventContext> grant=_=>{foreach(var foe in enemies){P2Debuff(surtr,foe,147001);P2Debuff(surtr,foe,147001);}};
                    sabah.AddListener(BaseEnums.UnitEventType.OnNormalActivates,grant);
                    try{yield return P2Command(sabah,30003);}finally{sabah.RemoveListener(BaseEnums.UnitEventType.OnNormalActivates,grant);}
                    Check("디버프 여러 대상·갱신 행동당1 + 검격1",sabah.ManaCurr==2,sabah.ManaCurr.ToString());
                    foreach(var foe in enemies)foreach(var status in foe.GetAllStatuses().Where(s=>s.CountsAsDebuff).ToList())foe.RemoveStatusByKey(status.Key);
                    for(int n=0;n<5;n++)P2Debuff(surtr,enemies[0],147010+n);
                    var probe=new DamageContext(sabah,100,BaseEnums.CodeType.Normal,new(){DamageTag.NormalAttack,DamageTag.SingleTarget});
                    float bonus=sabah.CombatEffects().Aggregate(1f,(v,e)=>v*e.OutgoingDamageModifier(sabah,enemies[0],probe));
                    Check("디버프 피해 최대3개·45%",Mathf.Abs(bonus-1.45f)<.001f,bonus.ToString());
                    sabah.AddUltimateResource(100);Check("스택 최대7",sabah.ManaCurr==7);
                    yield return P2Ultimate(sabah);Check("아즈라엘 스택 전부 소모",sabah.ManaCurr==0);
                }
                if(gaudi!=null&&vayu!=null)
                {
                    Check("대지의 방패 정의 단일성",ReferenceEquals(gaudi.CommandData(30900),sei.CommandData(30900)));
                    Check("풀 반응20%·비풀 제외",Mathf.Abs(CommandTrait.GrassReactionMultiplier(vayu,BaseEnums.UnitElement.Dendro,BaseEnums.UnitElement.Electro)-1.2f)<.001f && CommandTrait.GrassReactionMultiplier(vayu,BaseEnums.UnitElement.Hydro,BaseEnums.UnitElement.Electro)==1, $"grass={CommandTrait.GrassReactionMultiplier(vayu,BaseEnums.UnitElement.Dendro,BaseEnums.UnitElement.Electro)} other={CommandTrait.GrassReactionMultiplier(vayu,BaseEnums.UnitElement.Hydro,BaseEnums.UnitElement.Electro)}");
                    Check("가우디 풀·바위 특공·특방 오라",sei.StatValue(BaseEnums.StatType.SpecialAttack)>sei.Stats.LeveledBase(BaseEnums.StatType.SpecialAttack));
                    hits=0;hitTargets.Clear(); yield return P2Ultimate(gaudi);Check("유산 바운스 정확히6",hits==6,hits.ToString());
                    vayu.ClearUltimateResource();Check("서풍 마나 부족",!vayu.CanUseCommand(vayu.CommandData(30065),out _));
                    vayu.AddUltimateResource(40);
                    float beforeAv=0;
                    yield return P2Command(vayu,30065);
                    Check("서풍 마나40 소비",vayu.ManaCurr==0);
                    // 직접 공통 앞당김 부품은 동일 대상의 AV로 확인한다.
                    CommandBeginRound();beforeAv=scheduler.ActionProgress(sei);
                    CommandParts.Support(vayu,new[]{sei},vayu.CommandData(30065));
                    Check("서풍 행동50% 앞당김",scheduler.ActionProgress(sei)>beforeAv);
                    CfEnsureEffectHit(vayu,enemies);
                    var reactionTarget=enemies[0];reactionTarget.RemoveStatusByKey("command.skill.134064");
                    Unit.NotifyElementalReaction(vayu,reactionTarget,"검증 확산",BaseEnums.UnitElement.Anemo,BaseEnums.UnitElement.Pyro);
                    Check("바람 반응 방어 감소2턴",reactionTarget.HasStatusKey("command.skill.134064")&&reactionTarget.GetAllStatuses().Single(s=>s.Key=="command.skill.134064").Duration==2);
                    reactionTarget.RemoveStatusByKey("command.skill.134064");
                    Unit.NotifyElementalReaction(vayu,reactionTarget,"검증 비바람",BaseEnums.UnitElement.Geo,BaseEnums.UnitElement.Pyro);
                    Check("비바람 반응 제외",!reactionTarget.HasStatusKey("command.skill.134064"));
                    yield return P2Ultimate(vayu);
                    Check("방랑자 취약2턴",enemies.All(u=>u.HasStatusKey("command.skill.31064")));
                    Check("바유 특수행동 없음",vayu.ActiveSpecialCode==null&&!vayu.HasSpecialAction&&!SpecialAction.CanUse(vayu));
                    Check("바유 로카팔라 참여 없음",!SpecialAction.Participants(vayu).Contains(vayu));
                    var opening=Codes.Base.CodeFactory.CreateUltimateCode(63,new UltimateCodeContext{Caster=vayu});
                    Check("인드라 개시 인터페이스 유지",opening is ISpecialGateOpener);
                    Check("바유 묶음 개시 불가",!SpecialAction.CanOpen(vayu));
                }
                // 결정은 초월 마나와 독립. 6→7 뒤 실제 큐에서 7발을 센다.
                sei.AddCombatResource(CommandTrait.Crystals,6-sei.GetCombatResource(CommandTrait.Crystals));
                hits=0; yield return P2Command(sei,30010);
                yield return CommandTickUntil(()=>sei.GetCombatResource(CommandTrait.Crystals)==0&&!sei.isCasting,"세이7결정 추가행동");
                Check("땅고르기1+추가7발",hits==8,$"hits={hits} crystals={sei.GetCombatResource(CommandTrait.Crystals)}");
                sei.AddCombatResource(CommandTrait.Crystals,3);hits=0;yield return P2Ultimate(sei);
                Check("세이 초월 마나 소모·결정 유지",sei.ManaCurr==0&&sei.GetCombatResource(CommandTrait.Crystals)==3);
                // 마리 추가행동은 자신의 차례 사이 한 번. 다른 아군 행동으로 재발동시키지 않는다.
                foreach(var ally in allies)ally.RestoreHpOutsideCombat(ally.HpMax);
                // 낮은 HP에서 먼저 재시작하면 예약 직후 다음 검사 시계가 큐를 비워 _pending만 남는다.
                foreach(var p in marie.ActivePassiveCodesResolved())p.CastCode();
                var marieTrait=marie.ActivePassiveCodesResolved().OfType<CommandTrait>().Single();
                bool usedBeforeTurn=marieTrait.DebugMarieUsed;
                // 앞선 core 검사에서 이미 긴급 치유를 썼을 수 있다. 실제 일반 차례로 다음 사용권을 연다.
                yield return P2Command(marie,30160);
                Check("마리 일반 차례 예산 재개",!marieTrait.DebugMarieUsed&&!marieTrait.DebugMariePending,
                    $"usedBeforeTurn={usedBeforeTurn} used={marieTrait.DebugMarieUsed} pending={marieTrait.DebugMariePending}");
                var patient=sei;patient.ModifyHp(Mathf.RoundToInt(patient.HpMax*.1f));hp=patient.HpCurr;
                int emergencyHeals=0, emergencyFinished=0, healedHp=0;
                bool reserved=false, usedAtReservation=false;
                void ObserveReservation(Unit actor,ActionScheduler.ActionKind kind,string label)
                {
                    if(actor!=freya||kind!=ActionScheduler.ActionKind.Normal)return;
                    reserved=marieTrait.DebugMariePending;
                    usedAtReservation=marieTrait.DebugMarieUsed;
                }
                void ObserveEmergency(Unit target,Unit source,int actual,int overflow)
                {if(source==marie&&target==patient){emergencyHeals++;healedHp=target.HpCurr;}}
                void EmergencyFinished(Unit actor,ActionScheduler.ActionKind kind)
                {if(actor==marie&&kind==ActionScheduler.ActionKind.PriorityAdditional)emergencyFinished++;}
                ActionScheduler.AnyActionStarted+=ObserveReservation;
                ActionScheduler.AnyActionFinished+=EmergencyFinished;
                Unit.AnyHealed+=ObserveEmergency;
                try
                {
                    yield return P2Command(freya,30084);
                    yield return CommandTickUntil(()=>emergencyFinished==1&&!marie.isCasting&&scheduler.DebugQueuedCount(ActionScheduler.ActionKind.PriorityAdditional)==0,"마리 긴급 치유");
                }
                finally
                {
                    ActionScheduler.AnyActionStarted-=ObserveReservation;
                    ActionScheduler.AnyActionFinished-=EmergencyFinished;
                    Unit.AnyHealed-=ObserveEmergency;
                }
                Check("마리 최저HP 추가 치유",reserved&&!usedAtReservation&&emergencyHeals==1&&emergencyFinished==1&&marieTrait.DebugMarieUsed&&patient.HpCurr>=hp+Mathf.RoundToInt(patient.HpMax*.25f),
                    $"target={patient.ID} hpBefore={hp}/{patient.HpMax} hpAtHeal={healedHp} hpAfter={patient.HpCurr} reserved={reserved} usedAtReservation={usedAtReservation} used={marieTrait.DebugMarieUsed} pending={marieTrait.DebugMariePending} heals={emergencyHeals} finished={emergencyFinished}");
                int heals=0;void CountHeal(Unit target,Unit source,int actual,int overflow){if(source==marie)heals++;}
                Unit.AnyHealed+=CountHeal;
                try{patient.ModifyHp(Mathf.RoundToInt(patient.HpMax*.1f));yield return P2Command(freya,30084);}
                finally{Unit.AnyHealed-=CountHeal;}
                Check("마리 차례 사이 1회 제한",heals==0&&marieTrait.DebugMarieUsed&&!marieTrait.DebugMariePending,
                    $"heals={heals} target={patient.ID} hp={patient.HpCurr}/{patient.HpMax} used={marieTrait.DebugMarieUsed} pending={marieTrait.DebugMariePending}");
                P2Debuff(enemies[0],patient,147100);yield return P2Ultimate(marie);
                Check("혁명의 메아리 모든 디버프 정화",allies.All(u=>!u.GetAllStatuses().Any(s=>s.CountsAsDebuff)));
            }
            finally
            {
                Unit.AnyDamageDealt-=Hit;scheduler.EndRound();scheduler.DebugManualCommandInput=manual;CommandBattle.ForceAutomatic=automatic;
                foreach(var unit in allies){foreach(var passive in unit.ActivePassiveCodesResolved())passive.StopCode();unit.StopAllCoroutines();unit.isCasting=false;}
                GameManager.Instance.enabled=enabled;GameManager.Instance.gameState=BaseEnums.GameState.Preparation;
            }
            OsFinish(enabled);
        }
    }
}
#endif
