#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using BaseClasses;
using Core;
using Managers.UI.Screens;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static BaseClasses.BaseEnums;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private void A1Check(string name, bool ok, string actual = "")
        {
            RecordMechanic("A1 " + name, "충족", actual, ok);
        }
        private static ThemeStoryScreen A1Story() => FindFirstObjectByType<ThemeStoryScreen>();
        private IEnumerator A1Wait(Func<bool> ready, string label, float seconds = 12f)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!ready() && Time.realtimeSinceStartup < until) yield return null;
            A1Check(label, ready());
        }
        private static void A1DestroyStory()
        {
            var story = A1Story();
            if (story == null) return;
            story.gameObject.SetActive(false);
            Destroy(story.gameObject);
        }
        // Game 뷰 포커스를 요구하지 않는 IPC 렌더. 런타임 캔버스만 일시적으로 카메라에 연결한다.
        private void A1Capture(string file, Rect zoom)
        {
            string directory = Path.GetFullPath(_request.captureDirectory);
            Directory.CreateDirectory(directory);
            var camera = Camera.main;
            GameObject temporary = null;
            if (camera == null) { temporary = new GameObject("A1CaptureCamera"); camera = temporary.AddComponent<Camera>(); camera.orthographic = true; camera.transform.position = new Vector3(0,0,-100); }
            var overlays = FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                .Where(c => c.enabled && c.renderMode == RenderMode.ScreenSpaceOverlay).ToArray();
            var cameras = overlays.Select(c => c.worldCamera).ToArray();
            var distances = overlays.Select(c => c.planeDistance).ToArray();
            var prior = camera.targetTexture;
            var active = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(1920,1080,24,RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(1920,1080,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture = rt;
                for (int i=0;i<overlays.Length;i++)
                { overlays[i].renderMode=RenderMode.ScreenSpaceCamera; overlays[i].worldCamera=camera; overlays[i].planeDistance=10; }
                Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active=rt;
                pixels.ReadPixels(new Rect(0,0,1920,1080),0,0); pixels.Apply();
                string full = Path.Combine(directory,file + ".png");
                File.WriteAllBytes(full,pixels.EncodeToPNG());
                var detail = new Texture2D((int)zoom.width,(int)zoom.height,TextureFormat.RGB24,false);
                try { detail.SetPixels(pixels.GetPixels((int)zoom.x,(int)zoom.y,(int)zoom.width,(int)zoom.height)); detail.Apply(); File.WriteAllBytes(Path.Combine(directory,file+"_zoom.png"),detail.EncodeToPNG()); }
                finally { Destroy(detail); }
                if(file.StartsWith("a3_"))
                {
                    // 실제 IPC 배경 렌더에서 글자만 잠시 빼고 대비를 잰다. AA 가장자리는 잉크색으로 간주하지 않는다.
                    var labels=FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Exclude)
                        .Where(t=>t.enabled&&(t.name=="RoleRow"||t.name=="Element"||t.name=="Label"&&t.transform.parent.name is "Back" or "Recommend")).ToArray();
                    foreach(var t in labels)t.enabled=false;
                    var background=new Texture2D(1920,1080,TextureFormat.RGB24,false);
                    try
                    {
                        Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=rt;
                        background.ReadPixels(new Rect(0,0,1920,1080),0,0);background.Apply();
                        foreach(var t in labels)
                        {
                            var corners=new Vector3[4];t.rectTransform.GetWorldCorners(corners);
                            var lo=RectTransformUtility.WorldToScreenPoint(camera,corners[0]);var hi=RectTransformUtility.WorldToScreenPoint(camera,corners[2]);
                            float min=100;int samples=0;
                            for(int y=Mathf.Max(0,Mathf.CeilToInt(lo.y)+3);y<Mathf.Min(1080,hi.y-3);y++)
                            for(int x=Mathf.Max(0,Mathf.CeilToInt(lo.x)+3);x<Mathf.Min(1920,hi.x-3);x++)
                            {min=Mathf.Min(min,A3Contrast(t.color,background.GetPixel(x,y)));samples++;}
                            A2Check("A3 렌더 대비 "+file+" "+t.transform.parent.name+"/"+t.name,samples>0&&min>=4.5f,min.ToString("F3"));
                        }
                    }
                    finally{foreach(var t in labels)t.enabled=true;Destroy(background);}
                    if(file=="a3_select_picking")
                    {
                        var strip=new Texture2D(1044,64,TextureFormat.RGB24,false);
                        try
                        {
                            strip.SetPixels(pixels.GetPixels(794,765,1044,64));strip.Apply();
                            // 2배 최근접 확대는 원본 픽셀을 그대로 보존한다.
                            var twice=new Texture2D(2088,128,TextureFormat.RGB24,false);
                            try{for(int y=0;y<128;y++)for(int x=0;x<2088;x++)twice.SetPixel(x,y,strip.GetPixel(x/2,y/2));twice.Apply();File.WriteAllBytes(Path.Combine(directory,"a3_strip_zoom.png"),twice.EncodeToPNG());File.WriteAllBytes(Path.Combine(directory,"a3_strip_zoom_zoom.png"),twice.EncodeToPNG());}
                            finally{Destroy(twice);}
                        }
                        finally{Destroy(strip);}
                    }
                }
                _result.captures.Add(new VerifyCaptureRecord {scenario=_currentScenario,tag=file,path=full,frame=Time.frameCount,realtime=Time.realtimeSinceStartup});
            }
            finally
            {
                camera.targetTexture=prior; RenderTexture.active=active;
                for(int i=0;i<overlays.Length;i++)
                { overlays[i].renderMode=RenderMode.ScreenSpaceOverlay;overlays[i].worldCamera=cameras[i];overlays[i].planeDistance=distances[i]; }
                Canvas.ForceUpdateCanvases(); Destroy(pixels); RenderTexture.ReleaseTemporary(rt);
                if(temporary!=null) Destroy(temporary);
            }
        }
        private void VerifyStarterSwapMigration()
        {
            // 실제 PlayerPrefs가 아닌 디버그 copy-on-write 저장소에 구버전 증거를 주입한다.
            void Text(string key,string value)=>typeof(SaveSystem).GetMethod("WriteString",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{key,value});
            void Number(string key,int value)=>typeof(SaveSystem).GetMethod("WriteInt",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{key,value});
            var bosses=DataManager.LoadEnemyDataList().enemies;
            void EmptyLegacy()
            {
                SaveSystem.SeedEmptyDebugAccount();
                Text("NTL_UnlockedCharacters_v9","");
                foreach(var enemy in bosses) Number("NTL_BossDefeated_v9_"+enemy.id,0);
            }
            EmptyLegacy();
            A1Check("새 계정 테세우스 잠금",!SaveSystem.IsStarterUnlocked(21)&&SaveSystem.LoadTrainedCharacters().starterSwap20261129Applied);
            SaveSystem.SaveRun(new RunSaveData());
            AchievementSystem.RecordRunEnded("starter-new-after-marker",new[]{101},true);
            A1Check("새 계정 플레이 후에도 테세우스 잠금",!SaveSystem.IsStarterUnlocked(21));
            foreach(string evidence in new[]{"account","run","achievement","boss"})
            {
                EmptyLegacy();
                if(evidence=="account")Text("NTL_UnlockedCharacters_v9","{\"unlockedStarterUnitIds\":[82],\"pendingCharacterUnlockIds\":[82]}");
                if(evidence=="run"){Text("NTL_RunSave","{\"version\":19}");Number("NTL_HasSave",1);}
                if(evidence=="achievement")Text("NTL_Achievements_v1","{\"entries\":[{\"id\":\"A001\",\"current\":1,\"countedRunIds\":[\"old-run\"]}],\"selectionHighlightIds\":[82]}");
                if(evidence=="boss")Number("NTL_BossDefeated_v9_"+bosses.First(e=>e.tier=="boss").id,1);
                var migrated=SaveSystem.LoadTrainedCharacters();
                var repeated=SaveSystem.LoadTrainedCharacters();
                A1Check("구계정 테세우스 보존·멱등 "+evidence,migrated.starterSwap20261129Applied&&repeated.unlockedStarterUnitIds.Count(id=>id==21)==1&&!repeated.pendingCharacterUnlockIds.Contains(21));
                if(evidence=="account")A1Check("기존 해금·알림 순서 보존",repeated.unlockedStarterUnitIds.SequenceEqual(new[]{82,21})&&repeated.pendingCharacterUnlockIds.SequenceEqual(new[]{82}));
                if(evidence=="achievement")A1Check("기존 도전과제·강조 보존",SaveSystem.LoadAchievements().selectionHighlightIds.SequenceEqual(new[]{82})&&SaveSystem.LoadAchievements().entries.Single().countedRunIds.SequenceEqual(new[]{"old-run"}));
            }
            EmptyLegacy();Text("NTL_UnlockedCharacters_v9","{broken");
            SaveSystem.LoadTrainedCharacters();
            A1Check("손상 계정 원본 보존",(string)typeof(SaveSystem).GetMethod("ReadString",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{"NTL_UnlockedCharacters_v9",""})=="{broken");
            SaveSystem.SeedEmptyDebugAccount();
        }

        private IEnumerator ScenarioAchievementsA1(VerifyScenarioRequest config)
        {
            DebugMode.BeginSession(); DebugMode.SuiteRunning=true;
            SaveSystem.SeedEmptyDebugAccount();
            string[] userKeys={"NTL_RunSave","NTL_UnlockedCharacters_v9","NTL_Achievements_v1"};
            var userBefore=userKeys.Select(k=>PlayerPrefs.GetString(k,"")).ToArray();
            int existsBefore=PlayerPrefs.GetInt("NTL_HasSave",0);
            VerifyStarterSwapMigration();
            var game=GameManager.Instance; var run=RunManager.Instance;
            game.DebugResetBattle();
            if(game.ThemeStoryActive) { game.ThemeStory.Skip(); yield return WaitUnscaled(.35f); }
            foreach(var hero in GridManager.Instance.heroList.ToList()) GridManager.Instance.RetireUnit(hero);
            GridManager.Instance.ClearActiveEnemies();
            game.gameState=GameState.CharacterSelection;
            game.uiManager.ShowCharacterSelection();
            yield return WaitUnscaled(.4f);
            var expected=new[]{1,3,4,64,81,101,160};
            var available=game.unitDataList.units.Where(CharacterSelectionManager.IsUnlocked).Select(u=>u.id).OrderBy(id=>id).ToArray();
            A1Check("조회 API 정의·목표·미확인 초기화",AchievementSystem.GetAll().Single(e=>e.Definition.id=="A001") is { Target:1, RewardUnitId:82, Current:0, Unconfirmed:false });
            A1Check("빈 계정 시작 7인",available.SequenceEqual(expected),string.Join(",",available));
            A1Check("새 계정 테세우스 숨김",!CharacterSelectionManager.IsPendingUnlock(21) && !CharacterSelectionManager.IsUnlocked(game.unitDataList.units.Single(u=>u.id==21)));
            var starterSelect=A2Select();
            typeof(CharacterSelectScreen).GetMethod("BuildRecommendation",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(starterSelect,new object[]{101,false});
            var starterRecommended=(System.Collections.Generic.List<int>)typeof(CharacterSelectScreen).GetField("_recommended",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(starterSelect);
            A1Check("옥타비아 시작 추천 네 자리",starterRecommended.SequenceEqual(new[]{4,160,1,64}),string.Join(",",starterRecommended));
            A1Check("잠금 조건과 타일",game.unitDataList.units.Where(u=>!expected.Contains(u.id) && u.enabled).All(u=>CharacterSelectionManager.IsPendingUnlock(u) && !string.IsNullOrEmpty(u.unlockCondition)) &&
                GameObject.Find("Unit82")?.transform.Find("Art/Lock")!=null);
            A1Check("미해금 직접 선택 차단",!CharacterSelectionManager.Instance.AddHero(82));
            // 프레이아 미해금 조건을 실제 미리보기에도 표시한다.
            var select=typeof(UIManager).GetField("_characterSelect",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(game.uiManager);
            typeof(CharacterSelectScreen).GetField("_hovered",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(select,82);
            typeof(CharacterSelectScreen).GetMethod("RefreshPreview",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(select,null);
            A1Capture("a1_select_locked",new Rect(90,65,1730,950));
            game.uiManager.HideCharacterSelection();

            run.StartRun(achievementEligible:true);run.RecordDeparture(new[]{21});run.EndFailedRun();
            A1Check("수르트 없는 종료 제외",AchievementSystem.GetAll().Single(e=>e.Definition.id=="A001").Current==0);
            run.StartRun(achievementEligible:true);run.RecordDeparture(new[]{81});
            run.StartRun(achievementEligible:true);run.RecordDeparture(new[]{21});run.EndFailedRun();
            A1Check("새 여정 덮어쓰기 제외",AchievementSystem.GetAll().Single(e=>e.Definition.id=="A001").Current==0);
            run.StartRun();run.RecordDeparture(new[]{81});run.EndFailedRun();
            A1Check("디버그 직행 제외",AchievementSystem.GetAll().Single(e=>e.Definition.id=="A001").Current==0);

            run.StartRun(achievementEligible:true);
            CharacterSelectionManager.Instance.ClearLineup();
            CharacterSelectionManager.Instance.AddHero(81);
            CharacterSelectionManager.Instance.ConfirmSelection();
            if(game.ThemeStoryActive) { game.ThemeStory.Skip();yield return WaitUnscaled(.35f); }
            run.SaveCurrentRun();
            var saved=SaveSystem.LoadRun();string runId=saved.achievementRunId;
            A1Check("출발 편성 저장",saved.achievementEligible && saved.departureUnitIds.SequenceEqual(new[]{81}) && !string.IsNullOrEmpty(runId));
            run.LoadSavedRun();
            A1Check("이어하기 동일 런",run.CaptureDebugSnapshot().achievementRunId==runId);
            if(game.ThemeStoryActive) { game.ThemeStory.Skip();yield return WaitUnscaled(.35f); }
            DebugMode.AllyInvincible=false; DebugMode.EnemyInvincible=true; DebugMode.SuiteRunning=false;
            game.StartRound();
            var foe=AliveEnemies().First();
            foreach(var ally in AliveAllies().ToList())
                ally.TakeDamage(new DamageContext(foe,10000000,CodeType.Effect,new(){DamageTag.TrueDamage},false));
            yield return A1Wait(()=>game.gameState==GameState.GameOver,"실제 전멸 런 종료");
            A1Check("완료·기존 해금 대기열",AchievementSystem.GetAll().Single(e=>e.Definition.id=="A001").Completed && SaveSystem.IsStarterUnlocked(82) && SaveSystem.LoadTrainedCharacters().pendingCharacterUnlockIds.SequenceEqual(new[]{82}) && !SaveSystem.HasSave());
            yield return A1Wait(()=>GameObject.Find("BattleResultCanvas")?.GetComponentsInChildren<Button>().Any(b=>b.name=="Continue")==true,"결과 화면 확인 대기",15f);
            GameObject.Find("BattleResultCanvas").GetComponentsInChildren<Button>().First(b=>b.name=="Continue").onClick.Invoke();
            yield return A1Wait(()=>A1Story()!=null,"메뉴 복귀 소개 연출");
            A1Check("해금 창보다 대화 먼저",GameObject.Find("CharacterUnlock")==null);
            var story=A1Story(); StoryLine(story,2);
            yield return WaitUnscaled(.4f);
            A1Capture("a1_himiko_line3",new Rect(185,55,1550,930));
            StoryLine(story,4);yield return WaitUnscaled(.4f);
            A1Capture("a1_freya_line5",new Rect(185,55,1550,930));

            // 강제 종료처럼 화면만 버리고 계정 상태에서 다시 진입한다.
            A1DestroyStory();yield return null;AchievementPresentation.ShowPending();
            A1Check("대화 도중 재시작은 처음부터",A1Story()!=null && A1Story().LineIndex==0 && AchievementSystem.GetAll().Single(e=>e.Definition.id=="A001").PresentationPending);
            A1Story().Skip();yield return WaitUnscaled(.4f);
            A1Check("건너뛰기 확정",!AchievementSystem.GetAll().Single(e=>e.Definition.id=="A001").PresentationPending && SaveSystem.IsStarterUnlocked(82) && GameObject.Find("CharacterUnlock")!=null);
            A1Capture("a1_unlock_dialog",new Rect(510,270,900,540));
            GameObject.Find("CharacterUnlock").GetComponentsInChildren<Button>().First(b=>b.name=="Confirm").onClick.Invoke();
            yield return null;
            A1Check("알림 확인 저장",SaveSystem.LoadTrainedCharacters().pendingCharacterUnlockIds.Count==0);
            A1Check("완료 미확인 조회",AchievementSystem.GetAll().Single(e=>e.Definition.id=="A001").Unconfirmed);
            AchievementSystem.Acknowledge("A001");
            A1Check("완료 확인 저장",!AchievementSystem.GetAll().Single(e=>e.Definition.id=="A001").Unconfirmed);
            AchievementSystem.RecordRunEnded(runId,new[]{81},true);
            AchievementSystem.RecordRunEnded(Guid.NewGuid().ToString("N"),new[]{81},true);
            AchievementPresentation.ShowPending();
            A1Check("중복 종료·다음 런 멱등",AchievementSystem.GetAll().Single(e=>e.Definition.id=="A001").Current==1 && A1Story()==null && GameObject.Find("CharacterUnlock")==null);
            var newRun=GameObject.Find("NewRun");newRun.GetComponent<Button>().onClick.Invoke();
            yield return WaitForGameReady(12f);game=GameManager.Instance;run=RunManager.Instance;
            yield return WaitUnscaled(.5f);
            A1Check("프레이아 새 해금 강조·자동 편성 없음",GameObject.Find("NewUnlockBadge")!=null && CharacterSelectionManager.Instance.Lineup.Count==0 && GameObject.Find("Unit82").transform.GetSiblingIndex()==0);
            A1Capture("a1_select_freya_highlight",new Rect(90,65,1730,950));
            game.uiManager.HideCharacterSelection();game.uiManager.ShowCharacterSelection();
            yield return null; // 이전 격자 타일의 Destroy가 프레임 끝에 완료된다.
            A1Check("두 번째 편성은 강조 소비",GameObject.Find("NewUnlockBadge")==null);
            game.uiManager.HideCharacterSelection();

            // 정상 출발과 실제 전멸·결과 확인을 한 번 더 반복한다.
            CharacterSelectionManager.Instance.AddHero(81);
            CharacterSelectionManager.Instance.ConfirmSelection();
            if(game.ThemeStoryActive){game.ThemeStory.Skip();yield return WaitUnscaled(.35f);}
            DebugMode.SuiteRunning=false;game.StartRound();foe=AliveEnemies().First();
            foreach(var ally in AliveAllies().ToList())
                ally.TakeDamage(new DamageContext(foe,10000000,CodeType.Effect,new(){DamageTag.TrueDamage},false));
            yield return A1Wait(()=>game.gameState==GameState.GameOver,"두 번째 실제 전멸");
            yield return A1Wait(()=>GameObject.Find("BattleResultCanvas")?.GetComponentsInChildren<Button>().Any(b=>b.name=="Continue")==true,"두 번째 결과 확인");
            GameObject.Find("BattleResultCanvas").GetComponentsInChildren<Button>().First(b=>b.name=="Continue").onClick.Invoke();
            yield return A1Wait(()=>GameObject.Find("MainMenuBrightCanvas")!=null,"두 번째 메뉴 복귀");
            yield return WaitUnscaled(.3f);
            A1Check("반복 자연 경로도 지급·연출 없음",AchievementSystem.GetAll().Single(e=>e.Definition.id=="A001").Current==1 && A1Story()==null && GameObject.Find("CharacterUnlock")==null);

            // 이미 프레이아가 열린 계정도 연출은 한 번, 지급 알림은 중복하지 않는다.
            SaveSystem.SeedEmptyDebugAccount();SaveSystem.AddStarterUnlock(82);
            AchievementSystem.RecordRunEnded("already-owned",new[]{81},true);
            AchievementPresentation.ShowPending();
            A1Check("기존 프레이아 계정 소개",A1Story()!=null && SaveSystem.LoadTrainedCharacters().pendingCharacterUnlockIds.Count==0);
            var owned=A1Story();
            for(int i=0;i<50 && owned!=null && AchievementSystem.GetAll().Single(e=>e.Definition.id=="A001").PresentationPending;i++)
            { if(owned.LineIndex>=6) {owned.Advance();owned.Advance();break;} owned.Advance(); }
            yield return WaitUnscaled(.4f);
            A1Check("끝까지 읽기 확정",!AchievementSystem.GetAll().Single(e=>e.Definition.id=="A001").PresentationPending && A1Story()==null);

            // 손상 계정은 안전하게 빈 기록을 읽는다. 기존 해금 키에는 쓰지 않는다.
            typeof(SaveSystem).GetMethod("WriteString",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,new object[]{"NTL_Achievements_v1","{broken"});
            A1Check("손상 저장 빈 기록",AchievementSystem.GetAll().Single(e=>e.Definition.id=="A001").Current==0);
            SaveSystem.SeedEmptyDebugAccount();
            DebugMode.SuiteRunning=true;
            yield return EnsureGameScene();
            yield return WaitForGameReady(12f);
            yield return BuildFreshRun("party5");
            SaveSystem.SeedEmptyDebugAccount(); // 잠금 니콜 영입을 실제 빈 계정으로 검증한다.
            if(GameManager.Instance.ThemeStoryActive){GameManager.Instance.ThemeStory.Skip();yield return WaitUnscaled(.35f);}
            A1Check("니콜 미해금 유지",!CharacterSelectionManager.IsUnlocked(GameManager.Instance.unitDataList.units.Find(u=>u.id==168)));
            _ruiFailures.Clear();int shopStart=_result.mechanics.Count;yield return ScenarioShopRecruit();
            A1Check("니콜 기존 상점 회귀",_result.mechanics.Skip(shopStart).All(m=>m.passed));
            DebugMode.EnemyInvincible=false;
            yield return VerifyUnlockFlowB(config);
            A1Check("사용자 저장 원본 보존",userKeys.Select(k=>PlayerPrefs.GetString(k,"")).SequenceEqual(userBefore) && PlayerPrefs.GetInt("NTL_HasSave",0)==existsBefore);
        }
        private static AchievementSystem.Entry UnlockEntry(string id) => AchievementSystem.GetAll().Single(e=>e.Definition.id==id);
        private static void ConfirmUnlockNotifications()
        {
            for(int i=0;i<20 && CharacterUnlockDialog.IsOpen;i++)
                GameObject.Find("CharacterUnlock").GetComponentsInChildren<Button>().First(b=>b.name=="Confirm").onClick.Invoke();
        }
        private IEnumerator VerifyUnlockFlowB(VerifyScenarioRequest config)
        {
            SaveSystem.SeedEmptyDebugAccount();
            AchievementSystem.RecordRunEnded("a004-ineligible",new[]{101},false);
            AchievementSystem.RecordRunEnded("a004-other",new[]{21},true);
            A1Check("A004 비적격·옥타비아 미출발 제외",UnlockEntry("A004").Current==0&&!SaveSystem.IsStarterUnlocked(100));
            var a004run=RunManager.Instance;
            a004run.StartRun(achievementEligible:true);a004run.RecordDeparture(new[]{101});a004run.EndFailedRun();
            A1Check("A004 종료·아그리파 계정 해금",UnlockEntry("A004").Completed&&UnlockEntry("A004").Current==1&&SaveSystem.IsStarterUnlocked(100)&&SaveSystem.LoadTrainedCharacters().pendingCharacterUnlockIds.SequenceEqual(new[]{100}));
            var definitions=AchievementSystem.GetAll().Select(e=>e.Definition.id).ToArray();
            A1Check("A004 목록 A002 뒤",Array.IndexOf(definitions,"A004")==Array.IndexOf(definitions,"A002")+1);
            AchievementPresentation.ShowPending();
            A1Check("A004 소개 대사",A1Story()!=null&&DataManager.LoadAchievementDataList().dialogues.Single(d=>d.id=="A004_AGRIPPA").story.dialogue.Count==6);
            A1Story()?.Skip();yield return WaitUnscaled(.4f);
            A1Check("A004 기존 해금창",GameObject.Find("NextSelection")?.GetComponent<TextMeshProUGUI>().text=="도전과제: 옥타비아와 함께한 첫 여정");
            ConfirmUnlockNotifications();yield return null;
            A1Check("A004 선택 강조 저장",SaveSystem.LoadAchievements().selectionHighlightIds.Contains(100));
            CharacterSelectionManager.Instance.ClearLineup();
            GameManager.Instance.gameState=GameState.CharacterSelection;
            GameManager.Instance.uiManager.ShowCharacterSelection();yield return null;
            A1Check("A004 새 동료 강조·자동 편성 없음",GameObject.Find("Unit100/Art/NewUnlockBadge")!=null&&CharacterSelectionManager.Instance.Lineup.Count==0);
            GameManager.Instance.uiManager.HideCharacterSelection();
            AchievementSystem.RecordRunEnded("a004-repeated",new[]{101},true);
            A1Check("A004 재종료 멱등",UnlockEntry("A004").Current==1&&SaveSystem.LoadTrainedCharacters().unlockedStarterUnitIds.Count(id=>id==100)==1&&SaveSystem.LoadTrainedCharacters().pendingCharacterUnlockIds.Count==0&&!UnlockEntry("A004").PresentationPending);

            SaveSystem.SeedEmptyDebugAccount();
            AchievementSystem.RecordRunEnded("b-surtr-only",new[]{81},true);
            A1Check("B 수르트만 출발하면 A002 제외",UnlockEntry("A002").Current==0);
            AchievementSystem.CompletePresentation("A001");SaveSystem.AcknowledgeCharacterUnlock(82);
            var run=RunManager.Instance;
            run.StartRun(achievementEligible:true);run.RecordDeparture(new[]{3});run.EndFailedRun();
            A1Check("B 사바흐 종료·167 지급",UnlockEntry("A002").Completed&&SaveSystem.IsStarterUnlocked(167));
            AchievementPresentation.ShowPending();
            A1Check("B 에레쉬키갈 소개",A1Story()!=null&&DataManager.LoadAchievementDataList().dialogues.Any(d=>d.id=="A002_ERESHKIGAL"));
            A1Story()?.Skip();yield return WaitUnscaled(.4f);
            A1Check("B 해금창 조건 원문",GameObject.Find("NextSelection")?.GetComponent<TextMeshProUGUI>().text=="도전과제: 사바흐와 함께한 첫 여정");
            ConfirmUnlockNotifications();yield return null;
            var game=GameManager.Instance;
            CharacterSelectionManager.Instance.ClearLineup();
            game.gameState=GameState.CharacterSelection;
            game.uiManager.ShowCharacterSelection();yield return null;
            A1Check("B 167 강조·자동 편성 없음",GameObject.Find("Unit167/Art/NewUnlockBadge")!=null&&CharacterSelectionManager.Instance.Lineup.Count==0);
            var select=A2Select();
            typeof(CharacterSelectScreen).GetMethod("BuildRecommendation",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(select,new object[]{3,false});
            var recommended=(System.Collections.Generic.List<int>)typeof(CharacterSelectScreen).GetField("_recommended",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(select);
            A1Check("B 사바흐 추천 마리 대신 에레쉬키갈",recommended.Contains(167)&&!recommended.Contains(160),string.Join(",",recommended));
            game.uiManager.HideCharacterSelection();

            yield return PrepareStage(config,1,false,false,false);
            game=GameManager.Instance;run=RunManager.Instance;
            if(game.ThemeStoryActive){game.ThemeStory.Skip();yield return WaitUnscaled(.35f);}
            game.enabled=false;
            SaveSystem.SeedEmptyDebugAccount();
            var ally=AliveAllies().First();var foe=AliveEnemies().First();
            var summon=GridManager.Instance.SpawnSummon(ally,new Combat.SummonSpec{Id=999,Kind="verify_unlock",Name="검증 소환수",Element="Electro",Hp=1000});
            int Current()=>UnlockEntry("A003").Current;
            bool Apply(Entities.Unit from,Entities.Unit to)=>Combat.ActionDot.Apply(from,to,Combat.ActionDotKind.Bleed,inheritedHit:true);
            run.StartRun(clearSavedRun:false);run.BeginAchievementBattle();Apply(ally,foe);run.FlushAchievementBattle();
            A1Check("B 디버그 자격 런 제외",Current()==0);
            // 사용자 저장은 DebugMode로 격리한 채 정상 런의 판정 자격을 명시적으로 주입한다.
            run.StartRun(clearSavedRun:false,achievementEligible:true);run.BeginAchievementBattle();
            Apply(foe,ally);Apply(ally,ally);
            var debuff=Effects.Buffs.BuffStatus.Create(99897,"verify_unlock_non_dot","검증 약화",ally,foe,
                new Effects.Buffs.StatModifierEffect(StatType.Defense,-.1f,true),duration:2,category:StatusCategory.Negative);
            debuff.SkipEffectHitRoll=true;foe.AddStatus(debuff);
            run.FlushAchievementBattle();A1Check("B 반대 진영·자기 진영·비지속 디버프 제외",Current()==0);
            run.BeginAchievementBattle();bool success=Apply(ally,foe)&&Apply(ally,foe)&&Apply(summon,foe);
            A1Check("B 부착·갱신·소환수 성공, 전투 중 미저장",success&&Current()==0);
            run.FlushAchievementBattle();A1Check("B 전투 종료 3회 반영",Current()==3,Current().ToString());
            run.FlushAchievementBattle();A1Check("B 같은 종료 멱등",Current()==3);
            // 이어하기로 전투 직전 저장을 재현해도 동일 층은 중복 적립하지 않는다.
            run.BeginAchievementBattle();Apply(ally,foe);run.FlushAchievementBattle();A1Check("B 같은 전투 재현 멱등",Current()==3);
            var next=run.CaptureDebugSnapshot();next.currentStage=2;run.RestoreDebugSnapshot(next);
            if(game.ThemeStoryActive){game.ThemeStory.Skip();yield return WaitUnscaled(.35f);}
            ally=AliveAllies().First();foe=AliveEnemies().First();
            run.BeginAchievementBattle();for(int i=3;i<UnlockEntry("A003").Target;i++)Apply(ally,foe);
            run.FlushAchievementBattle();
            var trio=new[]{164,165,166};
            A1Check("B 목표 도달 3명 즉시 해금",UnlockEntry("A003").Completed&&trio.All(SaveSystem.IsStarterUnlocked)&&UnlockEntry("A003").RewardUnitIds.SequenceEqual(trio));
            var queue=SaveSystem.LoadTrainedCharacters().pendingCharacterUnlockIds.ToArray();
            run.FlushAchievementBattle();AchievementSystem.GetAll();
            A1Check("B 3명 지급 멱등",queue.SequenceEqual(trio)&&SaveSystem.LoadTrainedCharacters().pendingCharacterUnlockIds.SequenceEqual(trio));
            AchievementPresentation.ShowPending();A1Check("B 세 사람 소개 연출",A1Story()!=null);
            var trioStory=A1Story();
            var trioLines=DataManager.LoadAchievementDataList().dialogues.Single(d=>d.id=="A003_DOT_TRIO").story.dialogue;
            var expectedSlots=new[]{
                new[]{"HIMIKO_STANDING",null},
                new[]{"HIMIKO_STANDING",null},
                new[]{"HIMIKO_STANDING","NEPHTHYS_STANDING"},
                new[]{"ATALANTE_STANDING","NEPHTHYS_STANDING"},
                new[]{"ATALANTE_STANDING","NEITH_STANDING"},
                new[]{"HIMIKO_STANDING","NEITH_STANDING"}
            };
            A1Check("B A003 입상 검사 줄 수",trioLines.Count==expectedSlots.Length);
            for(int i=0;trioStory!=null && i<trioLines.Count && i<expectedSlots.Length;i++)
            {
                if(i>0)trioStory.Advance();
                trioStory.Advance(); // 타자 완성. 다음 순회에서 한 줄만 진행한다.
                yield return WaitUnscaled(.3f);
                var images=new[]{"StoryLeftStanding","StoryRightStanding"}
                    .Select(name=>trioStory.transform.Find(name).GetComponent<Image>()).ToArray();
                string speaking=trioLines[i].standing;
                A1Check($"B A003 {i+1}줄 현재 화자 입상·강조",trioStory.LineIndex==i && images.Any(image=>
                    image.sprite!=null && image.sprite==Helpers.SpriteResource.LoadStanding(speaking) &&
                    image.color==Color.white && image.GetComponent<CanvasGroup>().alpha>.99f));
                for(int slot=0;slot<2;slot++)
                {
                    string key=expectedSlots[i][slot];
                    var image=images[slot];
                    var original=Helpers.SpriteResource.LoadStanding(key);
                    var expected=key==speaking?original:CompanionUI.Tone(original,.6f);
                    A1Check($"B A003 {i+1}줄 자리 {slot} 최근 발화 유지",image.sprite==expected &&
                        Mathf.Abs(image.GetComponent<CanvasGroup>().alpha-(key==null?0:1))<.01f);
                }
            }
            A1Story()?.Skip();yield return WaitUnscaled(.35f);
            ConfirmUnlockNotifications();yield return null;
            A1Check("B 세 사람 선택 강조 저장",trio.All(SaveSystem.LoadAchievements().selectionHighlightIds.Contains));
            var screen=new AchievementsScreen();screen.Show();yield return null;
            typeof(AchievementsScreen).GetMethod("ShowDetail",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(screen,new object[]{UnlockEntry("A003")});
            yield return null;
            A1Check("B 여러 명 보상 화면",trio.All(id=>GameObject.Find("RewardCard"+id)!=null)&&GameObject.Find("DetailProgress").GetComponent<TextMeshProUGUI>().text==$"{UnlockEntry("A003").Target} / {UnlockEntry("A003").Target}");
            screen.Hide();game.enabled=true;
        }
        private void A2Check(string name,bool ok,string actual="")=>RecordMechanic("A2 "+name,"충족",actual,ok);
        private static float A3Contrast(Color a,Color b)
        {
            float L(Color c){float F(float v)=>v<=.04045f?v/12.92f:Mathf.Pow((v+.055f)/1.055f,2.4f);return .2126f*F(c.r)+.7152f*F(c.g)+.0722f*F(c.b);}
            float x=L(a),y=L(b);return (Mathf.Max(x,y)+.05f)/(Mathf.Min(x,y)+.05f);
        }
        private static float A3Edge(string key,bool right)
        {var r=GameObject.Find(key).GetComponent<RectTransform>();var c=new Vector3[4];r.GetWorldCorners(c);return c[right?2:0].x;}
        private void A3Button(string key,bool enabled)
        {
            var button=GameObject.Find(key).GetComponent<Button>();
            var label=button.GetComponentInChildren<TextMeshProUGUI>();
            var style=button.GetComponent<Managers.UI.Core.UIButtonStyle>();
            var fill=enabled?Color.white:CompanionUI.Hex("#E6E9EF");
            var ink=enabled?CompanionUI.Navy:CompanionUI.Hex("#596374");
            var surface=button.image.sprite.texture.GetPixel(button.image.sprite.texture.width/2,button.image.sprite.texture.height/2);
            A2Check("A3 "+key+" 상태·색·그림자",button.interactable==enabled&&label.color==ink&&Mathf.Abs(surface.r-fill.r)<.01f&&(GameObject.Find(key+"Shadow")!=null)==enabled&&style.enabled);
            int count=CharacterSelectionManager.Instance.Lineup.Count;
            if(!enabled)button.OnPointerClick(new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current){button=UnityEngine.EventSystems.PointerEventData.InputButton.Left});
            A2Check("A3 "+key+" 비활성 클릭 차단",enabled||CharacterSelectionManager.Instance.Lineup.Count==count);
        }
        private static CharacterSelectScreen A2Select()
            =>(CharacterSelectScreen)typeof(UIManager).GetField("_characterSelect",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(GameManager.Instance.uiManager);
        private static void A2Pick(int id)=>typeof(CharacterSelectScreen).GetMethod("OnTileClicked",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(A2Select(),new object[]{id});
        private IEnumerator A2Menu()
        {
            GameManager.Instance?.DebugResetBattle();GameManager.LoadMainMenuScene();yield return WaitUnscaled(.8f);
        }
        private IEnumerator ScenarioAchievementsA2(VerifyScenarioRequest config)
        {
            DebugMode.BeginSession();DebugMode.SuiteRunning=true;
            string[] keys={"NTL_RunSave","NTL_UnlockedCharacters_v9","NTL_Achievements_v1"};
            var before=keys.Select(k=>PlayerPrefs.GetString(k,"")).ToArray();int flag=PlayerPrefs.GetInt("NTL_HasSave",0);
            SaveSystem.SeedEmptyDebugAccount();SaveSystem.DeleteSave();
            yield return A2Menu();
            A2Check("저장 없는 로비",GameObject.Find("Continue")?.GetComponent<Button>().interactable==false&&GameObject.Find("SaveSummary")?.GetComponent<TextMeshProUGUI>().text=="저장된 여정이 없습니다");
            A2Check("A3 저장 없음 화살표 없음",GameObject.Find("Continue").transform.Find("Arrow")==null);
            A2Check("큰 타일 새 여정 유지",GameObject.Find("NewRun")?.GetComponent<RectTransform>().rect.height==206);
            A2Check("도전과제 초기 수·점",GameObject.Find("AchievementSummary")?.GetComponent<TextMeshProUGUI>().text.Contains("달성 0 / 4")==true&&GameObject.Find("NewAchievementDot")==null);
            A1Capture("a2_lobby_nosave",new Rect(1060,120,820,740));
            GameObject.Find("Achievements").GetComponent<Button>().onClick.Invoke();yield return WaitUnscaled(.35f);
            A2Check("도전과제 창 열기",GameObject.Find("AchievementDetail")!=null&&GameObject.Find("AchievementNewRun")!=null);
            A1Capture("a2_achievements_progress",new Rect(735,125,1120,845));
            A2Check("ESC 로비 복귀",ModalScreen.TryEscapeTop()&&GameObject.Find("AchievementDetail")==null);
            var saved=new RunSaveData{currentThemeId=24,currentStage=4,currentRound=1,gold=837,heroUnits=new(){new UnitSaveData{unitId=21,isBench=true},new UnitSaveData{unitId=81},new UnitSaveData{unitId=64},new UnitSaveData{unitId=1},new UnitSaveData{unitId=4},new UnitSaveData{unitId=3}}};
            SaveSystem.SaveRun(saved);yield return A2Menu();
            A2Check("저장 요약 실제 값",GameObject.Find("SaveSummary")?.GetComponent<TextMeshProUGUI>().text=="바이움 · 1-4"&&GameObject.Find("SavePhase")?.GetComponent<TextMeshProUGUI>().text=="준비 단계 · 골드 837");
            A2Check("출전 우선 초상",GameObject.Find("SaveParty0")?.GetComponent<Image>().sprite.name.Contains("SURTR")==true&&GameObject.Find("SaveParty4")!=null&&GameObject.Find("SaveParty5")==null&&Enumerable.Range(0,5).All(i=>!GameObject.Find("SaveParty"+i).GetComponent<Image>().sprite.name.Contains("THESEUS")));
            float modeDiff=Mathf.Abs(A3Edge("TerminalMode",true)-A3Edge("NewRun",true));
            float labelDiff=Mathf.Abs(A3Edge("TerminalLabel",false)-A3Edge("NewRun",false));
            A2Check("A3 로비 라벨 정렬",modeDiff<=1&&labelDiff<=1&&GameObject.Find("TerminalMode").GetComponent<TextMeshProUGUI>().alignment==TextAlignmentOptions.MidlineRight,$"right={modeDiff:F3},left={labelDiff:F3}");
            var mode=GameObject.Find("TerminalMode").GetComponent<TextMeshProUGUI>();mode.ForceMeshUpdate();
            float glyphRight=mode.transform.TransformPoint(mode.textInfo.characterInfo[mode.textInfo.characterCount-1].topRight).x;
            A2Check("A3 무한 모드 실제 글자 오른쪽 ≤1px",Mathf.Abs(glyphRight-A3Edge("NewRun",true))<=1,Mathf.Abs(glyphRight-A3Edge("NewRun",true)).ToString("F3"));
            var resumeArrow=GameObject.Find("Continue").transform.Find("Arrow").GetComponent<Image>();
            A2Check("A3 이어가기 화살표",resumeArrow.sprite==GameObject.Find("NewRun").transform.Find("Arrow").GetComponent<Image>().sprite&&resumeArrow.color==CompanionUI.Navy);
            A2Check("A3 초상 1.5px 테·8px 모서리",Enumerable.Range(0,5).All(i=>GameObject.Find("SavePartyFrame"+i).GetComponent<Mask>()!=null&&GameObject.Find("SavePartyFrame"+i+"/PortraitEdge").GetComponent<Image>().pixelsPerUnitMultiplier==2));
            A1Capture("a3_lobby_save",new Rect(1060,120,820,740));
            A1Capture("a2_lobby_save",new Rect(1060,120,820,740));
            GameObject.Find("Achievements").GetComponent<Button>().onClick.Invoke();yield return null;
            GameObject.Find("AchievementNewRun").GetComponent<Button>().onClick.Invoke();yield return null;
            A2Check("저장 덮어쓰기 확인",GameObject.Find("ConfirmCanvas")!=null&&SaveSystem.HasSave()&&GameStartIntent.SelectionUnitId==0);
            GameObject.Find("ConfirmCanvas").GetComponentsInChildren<Button>().First(b=>b.name=="Confirm").onClick.Invoke();
            yield return WaitForGameReady(12);yield return WaitUnscaled(.6f);
            A2Check("수르트만 1번 사전 선택",CharacterSelectionManager.Instance.Lineup.Select(e=>e.UnitId).SequenceEqual(new[]{81})&&GameObject.Find("Unit81/Art/OrderBadge/Order")?.GetComponent<TextMeshProUGUI>().text=="1");
            var select=A2Select();var order=(System.Collections.Generic.List<int>)typeof(CharacterSelectScreen).GetField("_order",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(select);
            A2Check("시작 7인 지정 순서",order.Take(7).SequenceEqual(new[]{81,101,4,3,1,64,160}),string.Join(",",order.Take(7)));
            A2Pick(81);yield return null;
            A2Check("0명 시작 비활성·추천 없음",!GameObject.Find("Primary").GetComponent<Button>().interactable&&GameObject.Find("RecommendBadge")==null);
            yield return WaitUnscaled(.2f);A3Button("Back",false);A3Button("Recommend",true);
            A1Capture("a3_select_empty",new Rect(745,115,1110,840));
            GameObject.Find("Recommend").GetComponent<Button>().onClick.Invoke();yield return WaitUnscaled(.2f);
            var defaultIds=CharacterSelectionManager.Instance.Lineup.Select(e=>e.UnitId).ToArray();
            A2Check("A3 0명 추천 5명·잠금0·순번1~5",defaultIds.Length==5&&defaultIds.All(id=>!CharacterSelectionManager.IsPendingUnlock(id))&&defaultIds.Select((id,i)=>GameObject.Find("Unit"+id+"/Art/OrderBadge/Order").GetComponent<TextMeshProUGUI>().text==(i+1).ToString()).All(x=>x),string.Join(",",defaultIds));
            A3Button("Back",true);A3Button("Recommend",false);
            A1Capture("a3_select_recommended",new Rect(745,115,1110,840));
            GameObject.Find("Back").GetComponent<Button>().onClick.Invoke();yield return null;
            A2Check("기본 미리보기 열린 수르트",GameObject.Find("PreviewName")?.GetComponent<TextMeshProUGUI>().text=="수르트");
            A2Pick(81);A2Pick(64);A2Pick(1);yield return WaitUnscaled(.35f);
            A2Check("순번 배지",new[]{81,64,1}.Select((id,i)=>GameObject.Find("Unit"+id+"/Art/OrderBadge/Order")?.GetComponent<TextMeshProUGUI>().text==(i+1).ToString()).All(x=>x));
            A2Check("추천 배지 열린 미선택 후보만",FindObjectsByType<Image>(FindObjectsInactive.Exclude).Any(i=>i.name=="RecommendBadge")&&new[]{81,64,1,82}.All(id=>GameObject.Find("Unit"+id+"/Art/RecommendBadge")?.activeInHierarchy!=true));
            Canvas.ForceUpdateCanvases();var corners=new Vector3[4];GameObject.Find("Primary").GetComponent<RectTransform>().GetWorldCorners(corners);float right=corners[2].x;
            GameObject.Find("RosterPane").GetComponent<RectTransform>().GetWorldCorners(corners);float diff=Mathf.Abs(right-corners[2].x);
            A2Check("시작·동료 판 오른쪽 ≤1px",diff<=1,diff.ToString("F3"));
            A1Capture("a2_select_picking",new Rect(745,170,1110,780));
            var stripTexts=new[]{81,101,4,3,1,64,160}.SelectMany(id=>GameObject.Find("Unit"+id+"/Art/InformationBand").GetComponentsInChildren<TextMeshProUGUI>()).ToArray();
            foreach(var t in stripTexts)t.ForceMeshUpdate();
            A2Check("A3 정보 띠 14px·한 줄·넘침 없음",stripTexts.All(t=>Mathf.Abs(t.fontSize-14)<.01f&&!t.isTextOverflowing&&t.textInfo.lineCount==1),string.Join(",",stripTexts.Select(t=>t.text+":"+t.fontSize)));
            var marie=GameObject.Find("Unit160/Name").GetComponent<TextMeshProUGUI>();marie.ForceMeshUpdate();
            A2Check("A3 마리 테레즈 넘침 없음",!marie.isTextOverflowing&&marie.textInfo.lineCount==1);
            A2Check("A3 회색 평판 틈 없음",GameObject.Find("Unit160/Art").GetComponent<RectTransform>().offsetMin.y==marie.rectTransform.offsetMax.y);
            A1Capture("a3_select_picking",new Rect(745,115,1110,840));
            A2Pick(82);yield return null;
            A2Check("잠금 미리보기·선택 차단",CharacterSelectionManager.Instance.Lineup.Count==3&&GameObject.Find("PreviewInfo").GetComponent<TextMeshProUGUI>().text.Contains("수르트와 함께한 첫 여정")&&GameObject.Find("Unit82/Art/Lock")!=null);
            A1Capture("a2_select_locked_preview",new Rect(65,180,690,780));
            GameObject.Find("Back").GetComponent<Button>().onClick.Invoke();yield return null;
            A2Check("초기화",CharacterSelectionManager.Instance.Lineup.Count==0&&!GameObject.Find("Primary").GetComponent<Button>().interactable);
            A2Pick(81);yield return null;
            GameObject.Find("Recommend").GetComponent<Button>().onClick.Invoke();yield return null;
            A2Check("추천 편성 기존 버튼 연결",CharacterSelectionManager.Instance.Lineup.Count==5&&CharacterSelectionManager.Instance.Lineup[0].UnitId==81);
            SaveSystem.AddStarterUnlock(82);SaveSystem.AddStarterUnlock(7);
            GameManager.Instance.uiManager.HideCharacterSelection();GameManager.Instance.uiManager.ShowCharacterSelection();yield return null;
            select=A2Select();order=(System.Collections.Generic.List<int>)typeof(CharacterSelectScreen).GetField("_order",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(select);
            A2Check("일반 편성 기본 미리보기·자동 선택 없음",GameObject.Find("PreviewName").GetComponent<TextMeshProUGUI>().text=="수르트"&&CharacterSelectionManager.Instance.Lineup.Count==0);
            A2Check("추가 해금 순서 저장·정렬",SaveSystem.LoadTrainedCharacters().unlockedStarterUnitIds.SequenceEqual(new[]{82,7})&&order.Skip(7).Take(2).SequenceEqual(new[]{82,7}),string.Join(",",order.Take(9)));
            SaveSystem.SeedEmptyDebugAccount();SaveSystem.DeleteSave();
            AchievementSystem.RecordRunEnded("a2-complete",new[]{81},true);
            // 완료 연출을 실제 메뉴 진입 순서로 확인한다.
            yield return A2Menu();yield return A1Wait(()=>A1Story()!=null,"A2 메뉴 완료 대화");
            StoryLine(A1Story(),2);yield return WaitUnscaled(.4f);
            A2Check("달성 대화 머리말·진행 표식",GameObject.Find("AchievementStoryCaption")!=null&&GameObject.Find("StoryProgress").GetComponent<TextMeshProUGUI>().text=="3 / 7");
            A1Capture("a2_himiko_line3",new Rect(185,55,1550,930));
            StoryLine(A1Story(),4);yield return WaitUnscaled(.4f);
            var standing=GameObject.Find("StoryLeftStanding").GetComponent<Image>().sprite;
            var originalStanding=Helpers.SpriteResource.LoadStanding("HIMIKO_STANDING");
            A2Check("비발화자 원화 비율 보존",Mathf.Abs(standing.rect.width/standing.rect.height-originalStanding.rect.width/originalStanding.rect.height)<.01f);
            A2Check("비발화자 명도",GameObject.Find("StoryLeftStanding")?.GetComponent<Image>().color.r==.5f);
            A1Capture("a2_freya_line5",new Rect(185,55,1550,930));
            A1Story().Skip();yield return WaitUnscaled(.4f);
            A2Check("해금 태그 한국어·원본 인용문",GameObject.Find("CharacterUnlock").GetComponentsInChildren<TextMeshProUGUI>().All(t=>!t.text.Contains("Nord")&&!t.text.Contains("Divine"))&&GameObject.Find("Quote").GetComponent<TextMeshProUGUI>().text.Contains("또 혼자 다 태우지 않게, 수르트 곁은 내가 받쳐 줄게."));
            var tagMethod=typeof(CharacterUnlockDialog).GetMethod("TagName",BindingFlags.Static|BindingFlags.NonPublic);
            var allTags=DataManager.LoadUnitDataList().units.SelectMany(u=>u.tags??new()).Distinct().ToArray();
            var tagLabels=allTags.Select(t=>(string)tagMethod.Invoke(null,new object[]{t})).ToArray();
            A2Check("전체 유닛 태그 한국어 사전",tagLabels.All(t=>t!="기타"&&!System.Text.RegularExpressions.Regex.IsMatch(t,"[A-Za-z]")),string.Join(",",allTags.Zip(tagLabels,(a,b)=>a+"="+b)));
            A1Capture("a2_unlock_dialog",new Rect(420,160,1080,760));
            GameObject.Find("CharacterUnlock").GetComponentsInChildren<Button>().First(b=>b.name=="Confirm").onClick.Invoke();yield return null;
            // 로비는 완료 콜백 뒤 조회 결과로 갱신한다.
            typeof(MainMenuUI).GetMethod("RefreshAchievements",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(FindFirstObjectByType<MainMenuUI>(),null);
            A2Check("완료 수·미확인 금색 점",GameObject.Find("AchievementSummary").GetComponent<TextMeshProUGUI>().text.Contains("달성 1 / 4 · 다음 해금 에레쉬키갈")&&GameObject.Find("NewAchievementDot")!=null);
            GameObject.Find("Achievements").GetComponent<Button>().onClick.Invoke();yield return WaitUnscaled(.3f);
            A2Check("조회 확인 처리·완료 상태",!AchievementSystem.GetAll().Single(e=>e.Definition.id=="A001").Unconfirmed&&GameObject.Find("NewAchievementDot")==null&&GameObject.Find("AchievementDone")!=null&&GameObject.Find("AchievementNewRun")==null);
            A1Capture("a2_achievements_done",new Rect(735,125,1120,845));
            GameObject.Find("AchievementsCanvas").GetComponentsInChildren<Button>().First(b=>b.name=="HeaderClose").onClick.Invoke();yield return null;
            A2Check("닫기 로비 복귀",GameObject.Find("AchievementDone")==null);
            GameObject.Find("NewRun").GetComponent<Button>().onClick.Invoke();yield return WaitForGameReady(12);yield return WaitUnscaled(.6f);
            A2Check("프레이아 첫 정렬·기본 미리보기·힌트",GameObject.Find("Unit82").transform.GetSiblingIndex()==0&&GameObject.Find("PreviewName").GetComponent<TextMeshProUGUI>().text=="프레이아"&&GameObject.Find("HimikoSelectionHint")!=null&&CharacterSelectionManager.Instance.Lineup.Count==0);
            A1Capture("a2_select_freya",new Rect(65,100,1790,900));
            GameObject.Find("Recommend").GetComponent<Button>().onClick.Invoke();yield return WaitUnscaled(.2f);
            A2Check("A3 새 동료 강조도 명시적 추천만 5명",CharacterSelectionManager.Instance.Lineup.Count==5&&CharacterSelectionManager.Instance.Lineup.All(e=>!CharacterSelectionManager.IsPendingUnlock(e.UnitId)));
            GameManager.Instance.uiManager.HideCharacterSelection();GameManager.Instance.uiManager.ShowCharacterSelection();yield return null;
            A2Check("강조 소비 후 힌트 없음",GameObject.Find("HimikoSelectionHint")==null&&GameObject.Find("NewUnlockBadge")==null);
            A2Check("사용자 저장 불변",keys.Select(k=>PlayerPrefs.GetString(k,"")).SequenceEqual(before)&&PlayerPrefs.GetInt("NTL_HasSave",0)==flag);
        }
    }
}
#endif
