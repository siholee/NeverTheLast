#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Linq;
using System.Reflection;
using Core;
using Managers.UI.Screens;
using UnityEngine;
using UnityEngine.UI;
using static BaseClasses.BaseEnums;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private static void StorySeekRecruit(GameManager game)
        {
            var story = game.ThemeStory;
            if (story == null) return;
            if (story.TitleVisible) story.Advance();
            for (int i=0;i<40 && game.ThemeStoryActive && !story.WaitingForRecruit && !story.BannerVisible;i++)
            {
                if (game.ThemeStoryCompanion && story.CurrentText.Contains("내 노래가 쓸모")) break;
                story.Advance();
            }
        }

        private static void StoryLine(ThemeStoryScreen story, int line)
        {
            if (story.TitleVisible) story.Advance();
            for (int i=0;i<50 && story.LineIndex<line && !story.WaitingForRecruit && !story.BannerVisible;i++) story.Advance();
            story.Advance(); // 타자 즉시 완성
        }

        private static EventScreen StoryEventScreen() => typeof(UIManager).GetField("_event",BindingFlags.Instance|BindingFlags.NonPublic)
            ?.GetValue(GameManager.Instance.uiManager) as EventScreen;

        private IEnumerator ScenarioOdysseyBackdrop(VerifyScenarioRequest config)
        {
            foreach(int stage in new[]{17,24})
            {
                GameManager.Instance.enabled=true;
                yield return PrepareStage(config,stage,true,true,true);
                yield return WaitUnscaled(.35f);
                FreezeBattleForManualCapture();
                var game=GameManager.Instance;
                game.enabled=false;
                game.gameState=GameState.RoundInProgress;
                game.uiManager.UpdateGameStatusWithEnemyCount(GameState.RoundInProgress,0,AliveEnemies().Count);
                yield return CaptureStill(stage==17 ? "odyssey_backdrop_three_scouts" : "odyssey_backdrop_scylla");
            }
            GameManager.Instance.enabled=true;
        }

        private IEnumerator ScenarioThemeStory(VerifyScenarioRequest config)
        {
            DebugMode.BeginSession();
            _yvFailures.Clear();
            yield return PrepareStage(config,1,false,false,false);
            var game=GameManager.Instance;
            var run=RunManager.Instance;
            game.enabled=true;
            var baseline=run.CaptureDebugSnapshot();
            RunSaveData Setup(int stage, int theme, bool full=false, bool companion=false, int recruitId=25)
            {
                var save=JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(baseline));
                save.currentStage=stage; save.currentThemeId=theme; save.pendingThemeStoryId=0;
                save.triggeredEventIds.Clear();
                save.heroUnits.RemoveAll(u=>u.isBench || u.unitId==recruitId);
                if(companion) save.heroUnits.Add(new UnitSaveData{unitId=recruitId,isBench=true,currentHP=1000});
                if(full)
                {
                    var ids=save.heroUnits.Select(u=>u.unitId).ToHashSet();
                    foreach(int id in game.unitDataList.units.Select(u=>u.id).Where(id=>id!=recruitId && !ids.Contains(id)).Distinct().Take(5))
                        save.heroUnits.Add(new UnitSaveData{unitId=id,isBench=true,currentHP=1000});
                }
                run.RestoreDebugSnapshot(save);
                return save;
            }
            Setup(1,24);
            yield return WaitUnscaled(.4f);
            BaiumCheck("바이움 준비 직전 스토리",GameState.EventStage,game.gameState);
            yield return CaptureStill("baium_title");
            StoryLine(game.ThemeStory,1);
            yield return WaitUnscaled(.32f);
            yield return CaptureStill("baium_sei_solo");
            var timer=typeof(GameManager).GetField("currentPreparationTime",BindingFlags.Instance|BindingFlags.NonPublic);
            var active=typeof(GameManager).GetField("isPreparationTimerActive",BindingFlags.Instance|BindingFlags.NonPublic);
            float before=(float)timer.GetValue(game);
            yield return WaitUnscaled(.3f);
            BaiumCheck("스토리 준비 타이머 정지",before,(float)timer.GetValue(game));
            BaiumCheck("스토리 타이머 비활성",false,(bool)active.GetValue(game));
            run.SaveCurrentRun();
            var mid=SaveSystem.LoadRun();
            BaiumCheck("진행 중 테마 저장",24,mid.pendingThemeStoryId);
            run.LoadSavedRun();
            BaiumCheck("재개 첫 줄·제목부터",true,game.ThemeStory.LineIndex==0 && game.ThemeStory.TitleVisible);
            game.ThemeStory.Skip();
            yield return WaitUnscaled(.32f);
            BaiumCheck("종료 후 준비",GameState.Preparation,game.gameState);
            BaiumCheck("종료 후 기존 수동 준비 타이머 유지",false,(bool)active.GetValue(game));
            BaiumCheck("테마 완료 기록",true,run.HasTriggeredEvent(GameManager.ThemeStoryEventId(24)));
            yield return WaitUnscaled(1.1f);
            yield return CaptureStill("story_return_preparation");
            game.EnterPreparationAfterReward();
            BaiumCheck("같은 테마 재진입 미표시",false,game.ThemeStoryActive);
            var cycle=run.CaptureDebugSnapshot(); cycle.currentStage=25; cycle.currentThemeId=24;
            run.RestoreDebugSnapshot(cycle);
            BaiumCheck("다음 순환 바이움 미표시",false,game.ThemeStoryActive);
            Setup(9,23);
            StoryLine(game.ThemeStory,0);
            yield return CaptureStill("legion_narration");
            game.ThemeStory.Skip(); yield return WaitUnscaled(.32f);
            BaiumCheck("레기온 완료 기록",true,run.HasTriggeredEvent(GameManager.ThemeStoryEventId(23)));
            cycle=run.CaptureDebugSnapshot(); cycle.currentStage=33; cycle.currentThemeId=23;
            run.RestoreDebugSnapshot(cycle);
            BaiumCheck("다음 순환 레기온 미표시",false,game.ThemeStoryActive);
            Setup(17,21);
            string field=OdysseyField(run.CaptureDebugSnapshot());
            StoryLine(game.ThemeStory,4);
            yield return WaitUnscaled(.32f);
            yield return CaptureStill("odyssey_orpheus_speaking");
            StoryLine(game.ThemeStory,5);
            yield return WaitUnscaled(.3f);
            yield return CaptureStill("odyssey_sei_speaking");
            StorySeekRecruit(game);
            BaiumCheck("합류 배너 노출",true,game.ThemeStory.BannerVisible);
            yield return CaptureStill("odyssey_recruit_banner");
            OdysseyJoinState("스토리 합류",field,1,1,true);
            var joined=JsonUtility.FromJson<RunSaveData>(JsonUtility.ToJson(run.CaptureDebugSnapshot()));
            run.RestoreDebugSnapshot(joined);
            BaiumCheck("합류 뒤 재개도 시작부터",0,game.ThemeStory.LineIndex);
            StorySeekRecruit(game);
            BaiumCheck("재개 중 중복 합류 없음",1,run.CaptureDebugSnapshot().heroUnits.Count(u=>u.unitId==25));
            ResolveOdysseyRecruitForVerification(); yield return null;
            Setup(17,21,true);
            StorySeekRecruit(game);
            yield return WaitUnscaled(.3f);
            var confirm=GameObject.Find("ReplaceRecruit").GetComponent<Button>();
            BaiumCheck("미선택 교체 버튼 비활성",false,confirm.interactable);
            BaiumCheck("만원 중 스토리 대사창·건너뛰기 숨김",true,
                game.ThemeStory.transform.Find("StoryDialogue").gameObject.activeSelf == false &&
                game.ThemeStory.transform.Find("StorySkip").gameObject.activeSelf == false);
            yield return CaptureStill("roster_unselected_disabled");
            var candidate=GridManager.Instance.heroList.First(u=>u!=null && u.isActive && u.IsBench);
            StoryEventScreen().SelectRecruitCandidate(candidate.ID);
            BaiumCheck("선택 후 교체 활성",true,confirm.interactable);
            yield return CaptureStill("roster_selected_enabled");
            confirm.onClick.Invoke();
            BaiumCheck("교체 후 스토리 배너 복귀",true,game.ThemeStory.BannerVisible);
            BaiumCheck("교체 후 스토리 조작부 복원",true,
                game.ThemeStory.transform.Find("StoryDialogue").gameObject.activeSelf &&
                game.ThemeStory.transform.Find("StorySkip").gameObject.activeSelf);
            ResolveOdysseyRecruitForVerification(); yield return null;
            Setup(17,21,true); StorySeekRecruit(game); game.CancelRecruitForRoster();
            game.ThemeStory.Advance();
            yield return WaitUnscaled(.32f);
            yield return CaptureStill("odyssey_declined_last_line");
            BaiumCheck("포기 마지막 줄", "괜찮아. 지금 동료들로도 충분히 갈 수 있어.",game.ThemeStory.CurrentText);
            BaiumCheck("포기 기록",true,run.HasTriggeredEvent(GameManager.OdysseyRecruitEventId));
            ResolveOdysseyRecruitForVerification(); yield return null;
            Setup(17,21,false,true);
            StoryLine(game.ThemeStory,3);
            yield return WaitUnscaled(.3f);
            yield return CaptureStill("odyssey_companion_variant");
            BaiumCheck("동행 갈래 원고",true,game.ThemeStory.CurrentText.Contains("내 노래가 쓸모"));
            ResolveOdysseyRecruitForVerification(); yield return null;
            Setup(17,21); game.ThemeStory.Skip();
            BaiumCheck("건너뛰기 합류 실행",true,game.ThemeStory.BannerVisible && run.HasTriggeredEvent(GameManager.OdysseyRecruitEventId));
            yield return CaptureStill("odyssey_skip_recruit");
            yield return WaitUnscaled(1.8f);
            BaiumCheck("건너뛰기 준비 복귀",GameState.Preparation,game.gameState);
            cycle=run.CaptureDebugSnapshot(); cycle.currentStage=41; cycle.currentThemeId=21;
            run.RestoreDebugSnapshot(cycle);
            BaiumCheck("다음 순환 오디세이 미표시",false,game.ThemeStoryActive);
            Setup(17,21,true); game.ThemeStory.Skip();
            BaiumCheck("건너뛰기 만원 선택 필수",true,game.ThemeStory.WaitingForRecruit);
            game.CancelRecruitForRoster(); yield return WaitUnscaled(.32f);
            BaiumCheck("건너뛰기 포기 준비 복귀",GameState.Preparation,game.gameState);
            // 오디세이의 기존 기대값은 위에 유지하고, 동일 경로의 지상 전선 영입을 별도로 검증한다.
            SaveSystem.SeedEmptyDebugAccount();
            Setup(33,26,recruitId:45);
            BaiumCheck("B 지상 첫 진입 이야기·해금 전",true,game.PendingThemeStoryId==26&&!SaveSystem.IsStarterUnlocked(45));
            var groundBefore=run.CaptureDebugSnapshot();run.RestoreDebugSnapshot(groundBefore);
            BaiumCheck("B 합류 전 저장 재개",true,game.ThemeStoryActive&&!SaveSystem.IsStarterUnlocked(45));
            StorySeekRecruit(game);
            var groundJoined=run.CaptureDebugSnapshot();
            BaiumCheck("B 대기석 합류·즉시 해금·알림",true,groundJoined.heroUnits.Count(u=>u.unitId==45&&u.isBench)==1&&
                SaveSystem.IsStarterUnlocked(45)&&CharacterUnlockDialog.IsOpen&&run.HasTriggeredEvent(GameManager.ThemeRecruitEventId(26)));
            string groundText=game.ThemeStory.CurrentText;game.ThemeStory.Advance();
            BaiumCheck("B 해금 알림 뒤 이야기 입력 차단",groundText,game.ThemeStory.CurrentText);
            ConfirmUnlockNotifications();yield return null;
            run.RestoreDebugSnapshot(groundJoined);StorySeekRecruit(game);
            BaiumCheck("B 합류 후 저장 재개 중복 없음",1,run.CaptureDebugSnapshot().heroUnits.Count(u=>u.unitId==45));
            ResolveOdysseyRecruitForVerification();yield return null;
            game.EnterPreparationAfterReward();
            BaiumCheck("B 같은 런 완료 후 이야기 없음",false,game.ThemeStoryActive);
            Setup(33,26,recruitId:45);game.ThemeStory.Skip();
            BaiumCheck("B 다음 런 해금 보유자도 합류 제안",true,run.CaptureDebugSnapshot().heroUnits.Any(u=>u.unitId==45&&u.isBench)&&!CharacterUnlockDialog.IsOpen);
            ResolveOdysseyRecruitForVerification();yield return null;

            SaveSystem.SeedEmptyDebugAccount();Setup(33,26,true,recruitId:45);StorySeekRecruit(game);
            System.Collections.Generic.List<Entities.Unit> GroundCandidates() =>
                (System.Collections.Generic.List<Entities.Unit>)typeof(GameManager).GetMethod("GetDismissableUnits",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(game,new object[]{true});
            BaiumCheck("B 만원 대기석 선택 필수·미해금",true,game.ThemeStory.WaitingForRecruit&&!SaveSystem.IsStarterUnlocked(45));
            BaiumCheck("B 교체 후보 대기석 한정",true,GroundCandidates().All(u=>u.IsBench));
            game.CancelRecruitForRoster();
            BaiumCheck("B 합류 포기도 즉시 해금",true,SaveSystem.IsStarterUnlocked(45)&&CharacterUnlockDialog.IsOpen&&
                !run.CaptureDebugSnapshot().heroUnits.Any(u=>u.unitId==45));
            ConfirmUnlockNotifications();yield return null;
            var declined=run.CaptureDebugSnapshot();run.RestoreDebugSnapshot(declined);
            game.ThemeStory.Skip();yield return WaitUnscaled(.35f);
            BaiumCheck("B 포기 저장 재개 중복 없음",true,!game.ThemeStoryActive&&!run.CaptureDebugSnapshot().heroUnits.Any(u=>u.unitId==45));

            SaveSystem.SeedEmptyDebugAccount();Setup(33,26,true,recruitId:45);StorySeekRecruit(game);
            var leaving=GroundCandidates().First();game.DismissUnitForRecruit(leaving.ID);
            BaiumCheck("B 만원 대기 동료 교체 합류",true,run.CaptureDebugSnapshot().heroUnits.Count(u=>u.unitId==45&&u.isBench)==1&&SaveSystem.IsStarterUnlocked(45));
            ConfirmUnlockNotifications();ResolveOdysseyRecruitForVerification();yield return null;
            Setup(33,26,false,true,45);
            BaiumCheck("B 이미 대기석이면 동행",true,game.ThemeStoryCompanion&&run.HasTriggeredEvent(GameManager.ThemeRecruitEventId(26)));
            StoryLine(game.ThemeStory,2);
            BaiumCheck("B 츠쿠요미 동행 원고",true,game.ThemeStory.CurrentText.Contains("이미 곁에 있으니"));
            ResolveOdysseyRecruitForVerification();yield return null;
            var fieldCompanion=Setup(33,26,recruitId:45);
            fieldCompanion.heroUnits.First(u=>!u.isBench).unitId=45;run.RestoreDebugSnapshot(fieldCompanion);
            BaiumCheck("B 이미 출발 필드면 동행",true,game.ThemeStoryCompanion&&!run.CaptureDebugSnapshot().heroUnits.Any(u=>u.unitId==45&&u.isBench));
            ResolveOdysseyRecruitForVerification();yield return null;
            BaiumCheck("B 오디세이 저장 ID 유지",GameManager.OdysseyRecruitEventId,GameManager.ThemeRecruitEventId(21));
            OsFinish(true);
        }
    }
}
#endif
