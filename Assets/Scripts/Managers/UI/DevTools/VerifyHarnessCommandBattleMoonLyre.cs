#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using BaseClasses;
using Codes.Passive;
using Combat;
using Core;
using Entities;
using UnityEngine;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private IEnumerator ScenarioCommandBattleMoonLyre(VerifyScenarioRequest config)
        {
            _yvFailures.Clear(); bool enabled = true;
            yield return CommandPrepareScene(config, value => enabled = value);
            var game = GameManager.Instance; var scheduler = game.ActionScheduler;
            bool manual = scheduler.DebugManualCommandInput, automatic = CommandBattle.ForceAutomatic;
            var allies = AliveAllies(); var enemies = AliveEnemies();
            var moon = allies.Single(u => u.ID == 45); var lyre = allies.Single(u => u.ID == 25);
            void Check(string name, bool pass, string actual = "") => YvCheck("달·리라 " + name, "명령·노출 계약", CommandObserved(pass, actual), pass);
            try
            {
                TmQuiet(); CommandBattle.ForceAutomatic = false; scheduler.DebugManualCommandInput = true;
                foreach (var enemy in enemies)
                { enemy.Stats.Set(BaseEnums.StatType.MaxHp, 1000000); enemy.RefreshAttributes(); enemy.RestoreHpOutsideCombat(enemy.HpMax); }
                foreach (var ally in allies) { CfNoCrit(ally); CfEnsureEffectHit(ally, enemies); }
                moon.CastPassiveCode(); lyre.CastPassiveCode();
                Check("기존 특성·마나·슬롯 없음", moon.ActivePassiveCodesResolved().Any(p => p is TsukuyomiNight) &&
                    lyre.ActivePassiveCodesResolved().Any(p => p is OrpheusCheatedDeath) && moon.ManaMax == 140 && lyre.ManaMax == 100 &&
                    moon.SpellSlotsMax == 0 && lyre.SpellSlotsMax == 0);
                Check("전용 기술·공유 없음", moon.CommandActions.Select(a => a.code).SequenceEqual(new[]{30045,30046,30047}) &&
                    lyre.CommandActions.Select(a => a.code).SequenceEqual(new[]{30025,30026,30027}) && game.unitDataList.units.Where(u=>u.id!=45&&u.id!=25)
                        .All(u=>u.skillIds==null || !u.skillIds.Intersect(new[]{30045,30046,30047,30025,30026,30027}).Any()));
                Check("P245 새 특공 기준 오라", Mathf.Abs(TsukuyomiNight.DotMultiplier(lyre) - (1 + .2f * moon.SpAtkCurr / UnitStats.ArmorConstant(moon.Level))) < .001f);
                Check("P225 모든 표적 강인도 생성", enemies.All(u=>u.ToughnessMax>0));
                moon.RecoverCommandCharges(true);
                foreach(var ally in allies) {ally.RemoveAllNegativeStatuses();ally.RemoveShield(ally.ShieldCurr);ally.RestoreHpOutsideCombat(ally.HpMax);}
                Check("자동 장막 우선",moon.PickAutoCommand()?.code==30047);
                moon.ClearUltimateResource(); lyre.ClearUltimateResource();
                Check("부족 비용 거부", !moon.CanUseCommand(moon.CommandData(30046),out _) && !lyre.CanUseCommand(lyre.CommandData(30026),out _));
                // 기본 마나12 검사는 격파 처치 마나10이 섞이지 않는 표적으로 분리한다.
                foreach(var enemy in enemies) { enemy.ClearToughness(); enemy.GrantToughness(150,lyre); }
                int freeManaBefore=moon.ManaCurr,freeBreaks=0;
                void FreeBroken(CombatDefeatContext ctx) { if(ctx.Grantee==moon) freeBreaks++; }
                Toughness.Broken+=FreeBroken;
                try
                {
                    yield return P2Command(moon,30045);
                    int cursed=enemies.Count(u=>u.HasStatusKey(ActionDot.Key(ActionDotKind.Curse)));
                    Check("단일 저주·무료 마나", cursed==1 && moon.ManaCurr-freeManaBefore==Unit.ManaPerNormalAction && freeBreaks==0,
                        $"curseCount={cursed}/1 mana={freeManaBefore}->{moon.ManaCurr} delta={moon.ManaCurr-freeManaBefore} expected={Unit.ManaPerNormalAction} breaks={freeBreaks}/0 targets=["+
                        string.Join(";",enemies.Select((u,i)=>$"{i}:id={u.ID} curse={u.HasStatusKey(ActionDot.Key(ActionDotKind.Curse))} toughness={u.ToughnessCurr}/{u.ToughnessMax}"))+"]");
                    // 기존 실패 조건도 보존해 무료12+격파10을 별도로 확인한다.
                    foreach(var enemy in enemies) { enemy.RemoveAllNegativeStatuses(); enemy.ClearToughness(); enemy.GrantToughness(30,lyre); }
                    moon.ClearUltimateResource(); freeManaBefore=moon.ManaCurr; freeBreaks=0;
                    yield return P2Command(moon,30045);
                    Check("무료 격파 마나12+10",freeBreaks==1 && moon.ManaCurr-freeManaBefore==Unit.ManaPerNormalAction+Unit.ManaPerKill,
                        $"mana={freeManaBefore}->{moon.ManaCurr} delta={moon.ManaCurr-freeManaBefore} normal={Unit.ManaPerNormalAction} kill={Unit.ManaPerKill} breaks={freeBreaks}/1");
                }
                finally { Toughness.Broken-=FreeBroken; }
                foreach(var enemy in enemies)enemy.RemoveAllNegativeStatuses();
                var curseData=moon.CommandData(30045);float chance=curseData.hitChance;
                try
                {
                    curseData.hitChance=0;
                    yield return P2Command(moon,30045);
                    Check("저주 공통 명중 실패시 미부여",enemies.All(u=>!u.HasStatusKey(ActionDot.Key(ActionDotKind.Curse))));
                }
                finally {curseData.hitChance=chance;}
                moon.ClearUltimateResource(); moon.AddUltimateResource(40);
                foreach(var ally in allies)ally.AddShield(1,moon);
                Check("자동 월식 조건",moon.PickAutoCommand()?.code==30046);
                int hpBeforeEclipse=enemies.Sum(u=>u.HpCurr);
                yield return P2Command(moon,30046);
                Check("월식 전체 저주·40 전량·무피해", enemies.All(u=>u.HasStatusKey(ActionDot.Key(ActionDotKind.Curse))) && moon.ManaCurr==0&&enemies.Sum(u=>u.HpCurr)==hpBeforeEclipse);
                foreach(var ally in allies) ally.RemoveShield(ally.ShieldCurr);
                yield return P2Command(moon,30047);
                Check("장막 전원 방어300%·충전0", allies.All(u=>u.ShieldCurr>=Mathf.RoundToInt(moon.DefCurr*3)) && moon.CommandCharges(moon.CommandData(30047))==0);
                Check("장막 소진 거부", !moon.CanUseCommand(moon.CommandData(30047),out _));
                var chargeSave=new UnitSaveData{currentHP=moon.HpCurr}; moon.WriteRunState(chargeSave);
                moon.RecoverCommandCharges(false); Check("장막 짧은 휴식 복원",moon.CommandCharges(moon.CommandData(30047))==1);
                moon.RestoreRunState(JsonUtility.FromJson<UnitSaveData>(JsonUtility.ToJson(chargeSave)));
                Check("장막0 JSON 유지",moon.CommandCharges(moon.CommandData(30047))==0);
                foreach(var enemy in enemies) { enemy.RemoveAllNegativeStatuses(); enemy.ClearToughness(); enemy.GrantToughness(150,lyre); }
                float power=moon.SpAtkCurr; int shieldBefore=moon.ShieldCurr;
                yield return P2Ultimate(moon);
                Check("계약 특공20%·보호막550%·마나0·저주 없음",Mathf.Abs(moon.SpAtkCurr-power*1.2f)<1 &&
                    moon.ShieldCurr-shieldBefore>=Mathf.RoundToInt(moon.DefCurr*5.5f) && moon.ManaCurr==0 && enemies.All(u=>!u.HasStatusKey(ActionDot.Key(ActionDotKind.Curse))));
                yield return P2Command(moon,30045); Check("계약 자신의1행동 뒤 유지",moon.SpAtkCurr>power);
                yield return P2Command(moon,30045); Check("계약 자신의2행동 뒤 종료",Mathf.Abs(moon.SpAtkCurr-power)<1);
                foreach(var enemy in enemies) { enemy.RemoveAllNegativeStatuses(); enemy.ResetCombatElements(); enemy.ClearToughness(); enemy.GrantToughness(150,lyre); }
                lyre.ClearUltimateResource();
                yield return P2Command(lyre,30025);
                Check("선율 피해·바람·삭감15",enemies.Count(u=>u.ToughnessCurr==135)==1 && enemies.Any(u=>u.HasAttachedElement(BaseEnums.UnitElement.Anemo)));
                lyre.ClearUltimateResource(); lyre.AddUltimateResource(30);
                Check("자동 현 최대 강인도 후보",lyre.PickAutoCommand()?.code==30026&&lyre.PickAutoCommandTarget(lyre.CommandData(30026)).ToughnessCurr==lyre.CommandCandidates(lyre.CommandData(30026)).Max(u=>u.ToughnessCurr));
                int hp=enemies.Sum(u=>u.HpCurr),tough=enemies.Sum(u=>u.ToughnessCurr);
                yield return P2Command(lyre,30026);
                Check("현 무피해·삭감60·마나0",enemies.Sum(u=>u.HpCurr)==hp && enemies.Sum(u=>u.ToughnessCurr)==tough-60 && lyre.ManaCurr==0);
                // 가상 처치 연계와 경제 불변을 실제 공통 Publish까지 확인한다.
                foreach(var enemy in enemies) {enemy.ClearToughness();enemy.GrantToughness(30,lyre);}
                int gold=game.inventoryManager.Gold;
                int broken=0,dead=0; void Broken(CombatDefeatContext _) => broken++; void Dead(Unit _,Unit __)=>dead++;
                Toughness.Broken+=Broken; Unit.AnyUnitDied+=Dead;
                try { lyre.AddUltimateResource(30); yield return P2Command(lyre,30026); }
                finally {Toughness.Broken-=Broken;Unit.AnyUnitDied-=Dead;}
                Check("현 격파1·실사망0·골드 불변",broken==1&&dead==0&&enemies.All(u=>u.isActive)&&game.inventoryManager.Gold==gold);
                foreach(var ally in allies)
                {
                    // RestoreHpOutsideCombat는 더하는 회복량이다. 절반 HP 설정에는 ModifyHp를 쓴다.
                    ally.RemoveAllNegativeStatuses();ally.ModifyHp(Mathf.Max(1,ally.HpMax/2));
                    for(int i=0;i<2;i++)
                    {
                        var status=Effects.Buffs.BuffStatus.Create(993450+i,"verify_moon_cleanse_"+i,"정화 검증",moon,ally,
                            new Effects.Buffs.StatModifierEffect(BaseEnums.StatType.Defense,-.1f,true),duration:5,category:BaseEnums.StatusCategory.Negative,isBeneficial:false);
                        status.SkipEffectHitRoll=true;ally.AddStatus(status);
                    }
                }
                Check("자동 위로 낮은HP·해로운 상태",lyre.PickAutoCommand()?.code==30027);
                int[] beforeHp=allies.Select(u=>u.HpCurr).ToArray();
                int[] beforeDebuffs=allies.Select(u=>u.GetAllStatuses().Count(s=>s.CountsAsDebuff)).ToArray();
                int chargesBefore=lyre.CommandCharges(lyre.CommandData(30027));
                Check("위로 준비 HP절반·디버프2·충전1",allies.All(u=>u.HpCurr==Mathf.Max(1,u.HpMax/2)) && beforeDebuffs.All(n=>n==2) && chargesBefore==1,
                    $"charges={chargesBefore}/1 allies=["+string.Join(";",allies.Select((u,i)=>$"id={u.ID} hp={u.HpCurr}/{u.HpMax} debuffs={beforeDebuffs[i]}/2"))+"]");
                yield return P2Command(lyre,30027);
                int chargesAfter=lyre.CommandCharges(lyre.CommandData(30027));
                Check("위로 대상HP10%·정화1·충전0",allies.Select((u,i)=>u.HpCurr==beforeHp[i]+Mathf.RoundToInt(u.HpMax*.1f) && beforeDebuffs[i]==2 && u.GetAllStatuses().Count(s=>s.CountsAsDebuff)==1).All(x=>x)&&chargesBefore==1&&chargesAfter==0,
                    $"charges={chargesBefore}->{chargesAfter} expected=1->0 allies=["+string.Join(";",allies.Select((u,i)=>$"id={u.ID} hp={beforeHp[i]}->{u.HpCurr}/{u.HpMax} heal={u.HpCurr-beforeHp[i]} expected={Mathf.RoundToInt(u.HpMax*.1f)} debuffs={beforeDebuffs[i]}->{u.GetAllStatuses().Count(s=>s.CountsAsDebuff)} remaining=[{string.Join(",",u.GetAllStatuses().Where(s=>s.CountsAsDebuff).Select(s=>s.Key))}]"))+"]");
                lyre.RecoverCommandCharges(false);Check("위로 짧은 휴식 복원",lyre.CommandCharges(lyre.CommandData(30027))==1,
                    $"charges={chargesAfter}->{lyre.CommandCharges(lyre.CommandData(30027))} expected=0->1");
                foreach(var ally in allies)ally.RemoveAllNegativeStatuses();
                yield return P2Ultimate(lyre);
                float bonus=.1f+.4f*lyre.SpAtkCurr/(lyre.SpAtkCurr+UnitStats.ArmorConstant(lyre.Level));
                Check("연주 전원 효율·3일반행동·마나0",allies.All(u=>Mathf.Abs(Toughness.Efficiency(u)-(1+bonus))<.001f && u.GetAllStatuses().Any(s=>s.Key=="orpheus_lament"&&s.Duration==3&&s.NormalActionDuration))&&lyre.ManaCurr==0);
                int[] exposed={1,3,4,25,44,45,64,81,82,100,101,160,164,165,166,167,168};
                var data=game.unitDataList.units;
                Check("노출 정확히17명",data.Where(u=>u.enabled).Select(u=>u.id).OrderBy(id=>id).SequenceEqual(exposed));
                foreach(var unit in data.Where(u=>u.enabled)) SaveSystem.AddStarterUnlock(unit.id);
                Check("17명 해금 뒤 선택 가능·숨김 타일 없음",data.Where(u=>u.enabled).All(CharacterSelectionManager.IsUnlocked)&&
                    data.Where(u=>!u.enabled).All(u=>!CharacterSelectionManager.IsUnlocked(u)&&!CharacterSelectionManager.IsPendingUnlock(u)&&!game.CanRecruitUnit(u.id)));
                var offer=typeof(GameManager).GetMethod("CanOfferEvent",BindingFlags.Instance|BindingFlags.NonPublic);
                Check("숨김 동료 영입 사건 실제 제안 차단",data.Where(u=>!u.enabled).All(u=>!(bool)offer.Invoke(game,new object[]{new StageEventData
                {id="verify_hidden_recruit_"+u.id,allowUnlockedRecruit=true,choices=new(){new StageEventChoiceData{id="join",grantUnitId=u.id}}}})));
                var candidateMethod=typeof(Screens.CharacterSelectScreen).GetMethod("Candidates",BindingFlags.Instance|BindingFlags.NonPublic);
                var candidates=(System.Collections.Generic.List<UnitData>)candidateMethod.Invoke(new Screens.CharacterSelectScreen(),null);
                Check("실제 선택 목록17명·비공개 잠금 없음",candidates.Select(u=>u.id).OrderBy(id=>id).SequenceEqual(exposed));
                var selection=CharacterSelectionManager.Instance;
                int[] previous=selection.Lineup.Select(e=>e.UnitId).ToArray();
                try {foreach(int id in exposed){selection.ClearLineup();Check(id+" 실제 선택 허용",selection.AddHero(id));}}
                finally {selection.ClearLineup();foreach(int id in previous)selection.AddHeroForVerification(id);}
                foreach(int id in exposed)
                {
                    var rec=SynergyCatalog.RecommendationFor(id);
                    Check(id+" 추천 공개4인",rec!=null&&new[]{rec.best,rec.basic}.Any(l=>l!=null)&&new[]{rec.best,rec.basic}.Where(l=>l!=null).All(l=>l.members.Count==4&&l.members.Distinct().Count()==4&&l.members.All(m=>m!=id&&exposed.Contains(m))));
                    var select=new Screens.CharacterSelectScreen();
                    typeof(Screens.CharacterSelectScreen).GetMethod("BuildRecommendation",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(select,new object[]{id,false});
                    var picked=(System.Collections.Generic.List<int>)typeof(Screens.CharacterSelectScreen).GetField("_recommended",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(select);
                    Check(id+" 실제 선택 추천4인",picked.Count==4&&picked.All(m=>m!=id&&exposed.Contains(m)));
                }
                Check("상점 니콜 유지",data.Where(u=>u.enabled&&u.shopRecruitPrice>0).Select(u=>u.id).SequenceEqual(new[]{168}));
                // 실제 Wiki의 캐릭터 항목에 비공개 ID가 없는지 확인한다.
                var unitsMethod=typeof(Screens.WikiScreen).GetMethod("Units",BindingFlags.Static|BindingFlags.NonPublic);
                Check("도감 공개17명",((System.Collections.Generic.List<UnitData>)unitsMethod.Invoke(null,null)).Select(u=>u.id).OrderBy(id=>id).SequenceEqual(exposed));
                // 기존 런에 비공개 유닛이 있는 경우: 실제 RunManager 스냅샷 복원 입구로 JSON 왕복한다.
                scheduler.EndRound(); game.gameState=BaseEnums.GameState.Preparation;
                var hidden=GridManager.Instance.SpawnUnit(0,0,false,21,true);
                Check("비공개 정의 디버그 생성·선택 거부",hidden!=null&&!CharacterSelectionManager.Instance.AddHero(21));
                if(hidden!=null)
                {
                    var save=RunManager.Instance.CaptureDebugSnapshot();
                    RunManager.Instance.RestoreDebugSnapshot(JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(save)));
                    Check("기존 런 비공개21 복원",GridManager.Instance.heroList.Any(u=>u.ID==21||u.LastActiveId==21));
                }
            }
            finally
            {
                scheduler.EndRound(); scheduler.DebugManualCommandInput=manual; CommandBattle.ForceAutomatic=automatic;
                foreach(var unit in allies.Where(u=>u!=null)) {foreach(var passive in unit.ActivePassiveCodesResolved())passive.StopCode();unit.StopAllCoroutines();unit.isCasting=false;}
                game.enabled=enabled;game.gameState=BaseEnums.GameState.Preparation;
            }
            OsFinish(enabled);
        }
    }
}
#endif
