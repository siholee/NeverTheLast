#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BaseClasses;
using Codes.Base;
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
        private sealed class Phase4TurnProbe : BaseEffect
        {
            public int Starts;
            public Phase4TurnProbe() : base(0) { }
            public override void OnOwnerTurn() => Starts++;
        }
        private sealed class Phase4EvasionProbe : BaseEffect
        {
            public Phase4EvasionProbe() : base(0) { }
            public override bool IsBeneficial => true;
            public override bool IsEvasionBuff => true;
        }
        private IEnumerator ScenarioCommandBattlePhase4(VerifyScenarioRequest config)
        {
            _yvFailures.Clear(); bool enabled = true;
            yield return CommandPrepareScene(config, value => enabled = value);
            var scheduler = GameManager.Instance.ActionScheduler;
            bool manual = scheduler.DebugManualCommandInput, automatic = CommandBattle.ForceAutomatic;
            var allies = AliveAllies(); var enemies = AliveEnemies();
            Unit atalante = allies.FirstOrDefault(u => u.ID == 165), nicol = allies.FirstOrDefault(u => u.ID == 168),
                marie = allies.FirstOrDefault(u => u.ID == 160), sabah = allies.FirstOrDefault(u => u.ID == 3);
            if (atalante == null || nicol == null || marie == null || sabah == null || enemies.Count < 3)
            { FailCurrent("명령4 전용 편성과 적3체 이상 필요"); yield break; }
            void Check(string name, bool pass, string actual = "") => YvCheck("명령4 " + name, "확정 키트 계약", CommandObserved(pass, actual), pass);
            var target = enemies[0]; int completed = 0, ended = 0;
            Action<EventContext> onNormal = _ => completed++, onEnd = _ => ended++;
            var surge = atalante.CommandData(30902);
            var injected = (List<CommandActionData>)nicol.CommandActions;
            var codes = (Dictionary<int, NormalCode>)typeof(Unit).GetField("_commandCodes", BindingFlags.Instance|BindingFlags.NonPublic).GetValue(nicol);
            IEnumerator Open(Unit owner)
            {
                scheduler.EndRound(); scheduler.BeginRound(); scheduler.DebugManualCommandInput = true;
                scheduler.AdvanceAction(owner, 1); scheduler.Tick(.01f);
                yield return CommandTickUntil(() => scheduler.IsWaitingForCommand && scheduler.CommandOwner == owner, "명령4 차례 열기");
            }
            IEnumerator Choose(Unit owner, int id)
            {
                var action = owner.CommandData(id);
                int count = scheduler.ActionCount;
                Check(action.name + " 제출", scheduler.SubmitCommand(action, owner.PickAutoCommandTarget(action)));
                yield return CommandTickUntil(() => scheduler.ActionCount > count && !scheduler.IsPresenting && !owner.isCasting, action.name);
            }
            try
            {
                CommandQuietWithTraits(); CommandBattle.ForceAutomatic = false; scheduler.DebugManualCommandInput = true;
                foreach (var enemy in enemies)
                {
                    enemy.Stats.Set(BaseEnums.StatType.MaxHp, 1000000); enemy.RefreshAttributes();
                    enemy.RestoreHpOutsideCombat(enemy.HpMax);
                }
                foreach (var ally in allies) { CfNoCrit(ally); CfEnsureEffectHit(ally, enemies); }
                Check("사격 같은 기술 정의", ReferenceEquals(atalante.CommandData(30160), marie.CommandData(30160)));
                float aAttack = atalante.Stats.LeveledBase(BaseEnums.StatType.Attack), nAttack = nicol.Stats.LeveledBase(BaseEnums.StatType.Attack);
                Check("전원 공격 오라15%·자기 재귀 없음", Mathf.Abs(marie.StatValue(BaseEnums.StatType.Attack)-marie.Stats.LeveledBase(BaseEnums.StatType.Attack)-aAttack*.15f)<.02f);
                Check("번개 아군만 니콜15%", Mathf.Abs(sabah.StatValue(BaseEnums.StatType.Attack)-sabah.Stats.LeveledBase(BaseEnums.StatType.Attack)-aAttack*.15f-nAttack*.15f)<.02f);
                float oldHp = (float)marie.HpCurr/marie.HpMax;
                atalante.Stats.Set(BaseEnums.StatType.Attack, aAttack+100); atalante.RefreshAttributes();
                Check("오라 공격력 변경·HP 비율", Mathf.Abs(marie.StatValue(BaseEnums.StatType.Attack)-marie.Stats.LeveledBase(BaseEnums.StatType.Attack)-(aAttack+100)*.15f)<.02f && Mathf.Abs((float)marie.HpCurr/marie.HpMax-oldHp)<.001f);
                atalante.Stats.Set(BaseEnums.StatType.Attack, aAttack); atalante.RefreshAttributes();
                atalante.RecoverCommandCharges(true); atalante.ClearUltimateResource();
                var turns = new Phase4TurnProbe(); CommandParts.Buff(atalante, atalante, 149000, "턴 시계", turns, 10);
                atalante.AddListener(BaseEnums.UnitEventType.OnNormalActionResolved,onNormal); atalante.AddListener(BaseEnums.UnitEventType.OnTurnEnd,onEnd);
                yield return Open(atalante);
                Check("폭증 차례 유지·충전1", scheduler.SubmitCommand(surge,atalante) && scheduler.CommandOwner==atalante && scheduler.CommandChoicesRemaining==2 && completed==0 && atalante.ManaCurr==0 && atalante.CommandCharges(surge)==0);
                Check("폭증 같은 차례 재사용 불가", !scheduler.SubmitCommand(surge,atalante));
                yield return Choose(atalante,30160);
                Check("첫 행동 후 둘째 입력", scheduler.CommandOwner==atalante && scheduler.CommandChoicesRemaining==1 && completed==1 && ended==0);
                yield return Choose(atalante,30160);
                yield return CommandTickUntil(()=>scheduler.TurnOwner!=atalante,"명령4 턴 닫기");
                Check("중복2회 완료·마나24·턴효과1회",completed==2 && atalante.ManaCurr==2*Unit.ManaPerNormalAction && turns.Starts==1 && ended==1);
                var save = new UnitSaveData{currentHP=atalante.HpCurr}; atalante.WriteRunState(save);
                atalante.RecoverCommandCharges(false); Check("짧은 휴식 폭증 회복",atalante.CommandCharges(surge)==1);
                atalante.RestoreRunState(JsonUtility.FromJson<UnitSaveData>(JsonUtility.ToJson(save)));
                Check("폭증0 충전 저장 복원",atalante.CommandCharges(surge)==0);
                atalante.RecoverCommandCharges(false);
                yield return Open(atalante); atalante.ClearUltimateResource(); atalante.AddUltimateResource(atalante.ManaMax-Unit.ManaPerNormalAction);
                Check("재회복 폭증 사용",scheduler.SubmitCommand(surge,atalante));
                yield return Choose(atalante,30160);
                Check("두 행동 사이 초월 예약",scheduler.RequestUltimate(atalante));
                yield return CommandTickUntil(()=>atalante.ManaCurr==0&&!scheduler.IsPresenting&&!atalante.isCasting,"명령4 사이 초월");
                Check("초월 후 같은 차례 둘째 입력",scheduler.CommandOwner==atalante&&scheduler.CommandChoicesRemaining==1);
                yield return Choose(atalante,30160);
                Check("둘째 기존 일반 마나12",atalante.ManaCurr==Unit.ManaPerNormalAction);
                atalante.RemoveStatusByKey("command.skill.149000");

                // 다른 캐릭터도 공유 폭증을 가질 수 있다. 테스트에서만 니콜의 메모리 기술 목록에 연결한다.
                injected.Add(surge); codes.Add(surge.code,CodeFactory.CreateNormalCode(surge.code,new NormalCodeContext{Caster=nicol}));
                nicol.RecoverCommandCharges(true);
                yield return Open(nicol); Check("공유 폭증 니콜 사용",scheduler.SubmitCommand(surge,nicol));
                yield return Choose(nicol,30681); Check("첫 유도 슬롯1 차감",nicol.SpellSlotsRemaining==3);
                yield return Choose(nicol,30681); Check("중복 유도 각각 슬롯1 차감",nicol.SpellSlotsRemaining==2);
                nicol.RecoverCommandCharges(true);
                foreach(var enemy in enemies) enemy.ResetCombatElements();
                var alternator=nicol.CommandData(30682);
                Check("교류 대상0 비활성",!nicol.CanUseCommand(alternator,out _)&&!nicol.ExecuteCommand(alternator,null)&&nicol.SpellSlotsRemaining==4);
                target.GrantCombatElement(BaseEnums.UnitElement.Electro,source:nicol,suppressReaction:true,effectHitResolved:true);
                Check("실제 부착1명만 후보",nicol.CommandCandidates(alternator).Count==1);
                yield return P2Command(nicol,30682);
                var bonus=sabah.GetAllStatuses().FirstOrDefault(s=>s.Key=="command.skill.30682");
                Check("교류1명8%·2턴·슬롯2",bonus?.Duration==2&&Mathf.Abs(bonus.Effects[0].EffectObject.StatPercentModifier(sabah,BaseEnums.StatType.Attack)-.08f)<.001f&&nicol.SpellSlotsRemaining==2&&!marie.HasStatusKey("command.skill.30682"));
                Check("교류5명 상한40%",alternator.cap==.4f); CommandParts.GrantHitCountAttack(nicol,alternator,99);
                Check("교류 부품 상한 적용",Mathf.Abs(sabah.GetAllStatuses().Single(s=>s.Key=="command.skill.30682").Effects[0].EffectObject.StatPercentModifier(sabah,BaseEnums.StatType.Attack)-.4f)<.001f);
                foreach(var enemy in enemies) enemy.GrantCombatElement(BaseEnums.UnitElement.Electro,source:nicol,suppressReaction:true,effectHitResolved:true);
                nicol.RecoverCommandCharges(true); yield return P2Command(nicol,30682);
                Check("교류 실제3명24%",Mathf.Abs(sabah.GetAllStatuses().Single(s=>s.Key=="command.skill.30682").Effects[0].EffectObject.StatPercentModifier(sabah,BaseEnums.StatType.Attack)-.24f)<.001f);
                Check("번개 반응 양방향20%·비번개 제외",Mathf.Abs(CommandPhase4Trait.ElectroReactionMultiplier(nicol,BaseEnums.UnitElement.Hydro,BaseEnums.UnitElement.Electro)-1.2f)<.001f&&Mathf.Abs(CommandPhase4Trait.ElectroReactionMultiplier(target,BaseEnums.UnitElement.Electro,BaseEnums.UnitElement.Cryo)-1.2f)<.001f&&CommandPhase4Trait.ElectroReactionMultiplier(nicol,BaseEnums.UnitElement.Pyro,BaseEnums.UnitElement.Dendro)==1, $"forward={CommandPhase4Trait.ElectroReactionMultiplier(nicol,BaseEnums.UnitElement.Hydro,BaseEnums.UnitElement.Electro)} reverse={CommandPhase4Trait.ElectroReactionMultiplier(target,BaseEnums.UnitElement.Electro,BaseEnums.UnitElement.Cryo)} other={CommandPhase4Trait.ElectroReactionMultiplier(nicol,BaseEnums.UnitElement.Pyro,BaseEnums.UnitElement.Dendro)}");
                // 공통 감전 피해에 반응 배율이 한 번만 전달되는지 실제 반응으로 비교한다.
                foreach(var enemy in enemies){enemy.ResetCombatElements();enemy.RemoveAllNegativeStatuses();}
                target.GrantCombatElement(BaseEnums.UnitElement.Hydro,source:nicol,suppressReaction:true,effectHitResolved:true);
                target.GrantCombatElement(BaseEnums.UnitElement.Electro,source:nicol,effectHitResolved:true);
                var shock=target.GetAllStatuses().SelectMany(s=>s.Effects).Select(e=>e.EffectObject).OfType<ActionDotEffect>().FirstOrDefault(e=>e.Kind==ActionDotKind.Shock);
                Check("공통 감전20% 적용",shock!=null&&shock.EstimateDamagePerTurn()==Mathf.RoundToInt(nicol.SpAtkCurr*.6f*1.2f), $"shock={shock?.EstimateDamagePerTurn()} expected={Mathf.RoundToInt(nicol.SpAtkCurr*.6f*1.2f)}");

                target.RemoveAllNegativeStatuses();
                target.AddStatus(BuffStatus.Create(149010,"verify.evasion","회피 분류",target,target,new Phase4EvasionProbe(),5,isBeneficial:true));
                target.AddStatus(BuffStatus.Create(149011,"verify.ordinary","일반 공격 버프",target,target,new StatModifierEffect(BaseEnums.StatType.Attack,.1f,true),5,isBeneficial:true));
                nicol.RecoverCommandCharges(true); yield return P2Command(nicol,30681);
                Check("회피 분류만 제거·다른 버프 보존",!target.HasStatusKey("verify.evasion")&&target.HasStatusKey("verify.ordinary"));
                Check("방어·특공20%2턴",target.GetAllStatuses().Where(s=>s.Key=="command.skill.130681"||s.Key=="command.skill.230681").Count(s=>s.Duration==2)==2);
                yield return P2Ultimate(nicol);
                var tesla=target.GetAllStatuses().FirstOrDefault(s=>s.Key=="command.skill.31168");
                Check("테슬라3턴·마나전부",tesla?.Duration==3&&nicol.ManaCurr==0);
                if(tesla!=null)
                {
                    var fx=tesla.Effects[0].EffectObject;
                    Check("테슬라 번개 속성 공격자만20%",Mathf.Abs(fx.ReceivingDamageModifier(target,new DamageContext(sabah,100,BaseEnums.CodeType.Normal,new()))-1.2f)<.001f&&fx.ReceivingDamageModifier(target,new DamageContext(atalante,100,BaseEnums.CodeType.Normal,new()))==1);
                }
                // 치피 보정은 크게 올려도 맹독 치명은 1.5배로 고정한다. 부여자는 마리다.
                atalante.RemoveStatusByKey("verify_cf_nocrit");
                atalante.Stats.Set(BaseEnums.StatType.CritRate,1); atalante.Stats.Set(BaseEnums.StatType.CritDamage,9); atalante.RefreshAttributes();
                var poison=new DamageContext(marie,100,BaseEnums.CodeType.Effect,new()){IsDamageOverTime=true,DotKind=ActionDotKind.Poison};
                CommandPhase4Trait.ResolvePoisonCritical(target,poison); CommandPhase4Trait.ResolvePoisonCritical(target,poison);
                Check("부여자 무관 맹독 치명50%·중복없음",poison.IsCrit&&Mathf.Abs(poison.OutgoingDamageMultiplier-1.5f)<.001f,$"crit={poison.IsCrit} multiplier={poison.OutgoingDamageMultiplier}");
                atalante.Stats.Set(BaseEnums.StatType.CritRate,0); atalante.RefreshAttributes();
                var plain=new DamageContext(marie,1000,BaseEnums.CodeType.Effect,new()){IsDamageOverTime=true,DotKind=ActionDotKind.Poison};
                target.TakeDamage(plain);
                atalante.Stats.Set(BaseEnums.StatType.CritRate,1); atalante.RefreshAttributes();
                var critical=new DamageContext(marie,1000,BaseEnums.CodeType.Effect,new()){IsDamageOverTime=true,DotKind=ActionDotKind.Poison,DotTrigger=DotTriggerKind.Derived};
                target.TakeDamage(critical);
                Check("공통 TakeDamage 실제 맹독1.5배",critical.IsCrit&&!plain.IsCrit&&Mathf.Abs(critical.ResolvedDamage-plain.ResolvedDamage*1.5f)<=1,$"crit={critical.IsCrit} plainCrit={plain.IsCrit} critical={critical.ResolvedDamage} plain={plain.ResolvedDamage}");
                ActionDot.Apply(marie,target,ActionDotKind.Poison,inheritedHit:true);
                var poisonFx=target.GetAllStatuses().SelectMany(st=>st.Effects).Select(e=>e.EffectObject).OfType<ActionDotEffect>().First(e=>e.Kind==ActionDotKind.Poison);
                int naturalCrit=0,immediateCrit=0;
                void DotCritical(DamageResolvedContext hit)
                {
                    if(hit.Target!=target||hit.DamageContext.DotKind!=ActionDotKind.Poison||!hit.DamageContext.IsCrit)return;
                    if(hit.DamageContext.DotTrigger==DotTriggerKind.Natural)naturalCrit++;
                    if(hit.DamageContext.DotTrigger==DotTriggerKind.Immediate)immediateCrit++;
                }
                Unit.AnyDamageDealt+=DotCritical;
                try { ActionDot.ResolveNaturalTick(target,poisonFx); DamageOverTimeDetonation.Detonate(target,1,nicol); }
                finally { Unit.AnyDamageDealt-=DotCritical; }
                Check("실제 자연·즉시 맹독 치명",naturalCrit==1&&immediateCrit==1,$"natural={naturalCrit} immediate={immediateCrit}");
                var bleed=new DamageContext(marie,100,BaseEnums.CodeType.Effect,new()){IsDamageOverTime=true,DotKind=ActionDotKind.Bleed};
                CommandPhase4Trait.ResolvePoisonCritical(target,bleed); Check("출혈 치명 예외 제외",!bleed.IsCrit&&bleed.OutgoingDamageMultiplier==1);
                var hunt=atalante.CommandUltimate; target.RemoveAllNegativeStatuses();
                Check("칼리돈 DOT없음",CommandParts.TargetDamage(target,hunt,100)==100);
                ActionDot.Apply(marie,target,ActionDotKind.Poison,inheritedHit:true);
                Check("칼리돈 기존DOT50%",CommandParts.TargetDamage(target,hunt,100)==150);
                yield return P2Ultimate(atalante); Check("칼리돈 초월 맹독·마나0",enemies.All(e=>e.HasStatusKey("poison"))&&atalante.ManaCurr==0);
                var trait=atalante.ActivePassiveCodesResolved().OfType<CommandPhase4Trait>().Single(); trait.StopCode();
                var absent=new DamageContext(marie,100,BaseEnums.CodeType.Effect,new()){IsDamageOverTime=true,DotKind=ActionDotKind.Poison};
                CommandPhase4Trait.ResolvePoisonCritical(target,absent); Check("정지 뒤 맹독 치명 없음",!absent.IsCrit);
                Check("정지 뒤 공격 오라 제거",!marie.GetAllStatuses().Any(s=>s.Key.StartsWith("command.trait.34165.")));
            }
            finally
            {
                atalante.RemoveListener(BaseEnums.UnitEventType.OnNormalActionResolved,onNormal); atalante.RemoveListener(BaseEnums.UnitEventType.OnTurnEnd,onEnd);
                injected.Remove(surge); codes.Remove(surge.code);
                scheduler.EndRound(); scheduler.DebugManualCommandInput=manual; CommandBattle.ForceAutomatic=automatic;
                foreach(var unit in allies){foreach(var passive in unit.ActivePassiveCodesResolved())passive.StopCode();unit.StopAllCoroutines();unit.isCasting=false;}
                GameManager.Instance.enabled=enabled;GameManager.Instance.gameState=BaseEnums.GameState.Preparation;
            }
            OsFinish(enabled);
        }
    }
}
#endif
