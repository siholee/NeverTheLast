#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Combat;
using Core;
using Entities;
using Managers.UI.Core;
using Managers.UI.Theme;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private static Vector2 RewardGlyphPoint(TMPro.TextMeshProUGUI text, string word)
        {
            text.ForceMeshUpdate();
            int index=text.GetParsedText().IndexOf(word,StringComparison.Ordinal);
            if(index<0)throw new InvalidOperationException("검증 글자 없음: "+word);
            var glyph=text.textInfo.characterInfo[index];
            return RectTransformUtility.WorldToScreenPoint(null,text.transform.TransformPoint((glyph.bottomLeft+glyph.topRight)*.5f));
        }

        private IEnumerator RewardActualClick(Mouse mouse,Vector2 point)
        {
            InputSystem.QueueStateEvent(mouse,new MouseState{position=point});yield return null;
            InputSystem.QueueStateEvent(mouse,new MouseState{position=point}.WithButton(MouseButton.Left));yield return null;yield return null;
            InputSystem.QueueStateEvent(mouse,new MouseState{position=point});yield return null;yield return null;
        }

        private IEnumerator ScenarioRelease053Ui(VerifyScenarioRequest config)
        {
            _ruiFailures.Clear();yield return PrepareStage(config,6,false,true,true);
            var game=GameManager.Instance;var ui=game.uiManager;
            Mouse prior=Mouse.current;bool enabled=prior!=null&&prior.enabled;
            var mouse=InputSystem.AddDevice<Mouse>("RewardTextClickVerification");
            try
            {
                if(enabled)InputSystem.DisableDevice(prior);
                var capacitor=RewardManager.BuildCodeReward(RewardCodeCatalog.Find(642));
                var other=RewardManager.BuildCodeReward(RewardCodeCatalog.Find(723));
                var samples=new List<RewardDef>{capacitor,other,RewardManager.BuildCodeReward(RewardCodeCatalog.Find(702))};
                ui.ShowRewardPanel(samples);yield return WaitUnscaled(.8f);
                var root=GameObject.Find("RewardScreen");var card=RuiFind(root,"Reward0");var second=RuiFind(root,"Reward1");
                int forwarded=0;Action clicked=()=>forwarded++;card.GetComponent<UIPointerEvents>().Clicked+=clicked;
                int gold=game.inventoryManager.Gold;int owned=RewardCodeFlow.Party().Sum(u=>u.OwnedRewardCodeIds.Count());
                foreach(var part in new[]{("Name","중급"),("Name","축전기"),("TierLabel","T2"),("Meta","보상 코드"),("Summary","활성"),("Summary","소환수"),("TagLabel",UnitTagCatalog.Resolve(RewardCodeCatalog.TagsOf(642)).First().Name),("UpperLabel","고급 단련")})
                {
                    GuideTermTooltip.CloseAll();
                    yield return RewardActualClick(mouse,RectTransformUtility.WorldToScreenPoint(null,second.Find("ArtTile").position));
                    bool switched=RuiFind(second.gameObject,"Selected").gameObject.activeSelf;
                    var label=RuiFind(card.gameObject,part.Item1).GetComponent<TMPro.TextMeshProUGUI>();
                    int before=forwarded;
                    yield return RewardActualClick(mouse,RewardGlyphPoint(label,part.Item2));
                    bool selected=RuiFind(card.gameObject,"Selected").gameObject.activeSelf&&RuiFind(root,"ConfirmReward").GetComponent<Button>().interactable;
                    RuiCheck("보상 실제 글자 클릭 "+part.Item1+"/"+part.Item2,"다른 카드→축전기 선택·카드 클릭1회",$"{switched}/{selected}/{forwarded-before}",switched&&selected&&forwarded-before==1);
                }
                card.GetComponent<UIPointerEvents>().Clicked-=clicked;
                RuiCheck("글자 선택은 획득과 분리","골드·코드 불변",game.inventoryManager.Gold.ToString(),game.inventoryManager.Gold==gold&&RewardCodeFlow.Party().Sum(u=>u.OwnedRewardCodeIds.Count())==owned);
                GuideTermTooltip.CloseAll();
                var meta=RuiFind(card.gameObject,"Meta").GetComponent<TMPro.TextMeshProUGUI>();
                InputSystem.QueueStateEvent(mouse,new MouseState{position=GuideLinkPoint(meta,"term:rewardcodes")});yield return WaitUnscaled(.8f);
                RuiCheck("수정 후 용어 호버 유지","보상 코드 툴팁",GuideTermTooltip.CurrentId,GuideTermTooltip.CurrentId=="rewardcodes");
                yield return CaptureStill("release053_reward_text_selected_tooltip");GuideTermTooltip.CloseAll();
                var longReward=RewardManager.BuildCodeReward(RewardCodeCatalog.Find(642));longReward.description=string.Join("\n",Enumerable.Repeat(capacitor.description,10));
                ui.ShowRewardPanel(new List<RewardDef>{longReward,other,samples[2]});yield return WaitUnscaled(.8f);
                root=GameObject.Find("RewardScreen");card=RuiFind(root,"Reward0");second=RuiFind(root,"Reward1");
                yield return RewardActualClick(mouse,RectTransformUtility.WorldToScreenPoint(null,second.Find("ArtTile").position));
                var scroll=card.GetComponentsInChildren<ScrollRect>().First();var from=RectTransformUtility.WorldToScreenPoint(null,scroll.viewport.TransformPoint(scroll.viewport.rect.center));
                float scrollBefore=scroll.verticalNormalizedPosition;
                InputSystem.QueueStateEvent(mouse,new MouseState{position=from}.WithButton(MouseButton.Left));yield return null;yield return null;
                for(int i=1;i<=10;i++){InputSystem.QueueStateEvent(mouse,new MouseState{position=from+Vector2.up*(i*12)}.WithButton(MouseButton.Left));yield return null;}
                InputSystem.QueueStateEvent(mouse,new MouseState{position=from+Vector2.up*120});yield return null;yield return null;
                RuiCheck("긴 보상 본문 드래그","스크롤 이동·선택 오작동 없음",scroll.verticalNormalizedPosition.ToString("F3"),scroll.verticalNormalizedPosition<scrollBefore-.01f&&RuiFind(second.gameObject,"Selected").gameObject.activeSelf);
                ui.HideRewardPanel();yield return WaitUnscaled(.2f);
                Managers.UI.HUD.BattleHud.TrySetSpeedMultiplier(1);
                var speed=GameObject.Find("SpeedButton");
                foreach(float expected in new[]{2f,3f,4f,5f,1f})
                {
                    yield return RewardActualClick(mouse,RectTransformUtility.WorldToScreenPoint(null,((RectTransform)speed.transform).TransformPoint(((RectTransform)speed.transform).rect.center)));
                    RuiCheck("배속 버튼 실제 클릭 "+expected,"표시·실제시간 "+expected,Managers.UI.HUD.BattleHud.CurrentSpeedMultiplier+"/"+Time.timeScale,Mathf.Approximately(Managers.UI.HUD.BattleHud.CurrentSpeedMultiplier,expected)&&Mathf.Approximately(Time.timeScale,expected));
                }
                Managers.UI.HUD.BattleHud.TrySetSpeedMultiplier(5);
                yield return RewardActualClick(mouse,RectTransformUtility.WorldToScreenPoint(null,((RectTransform)GameObject.Find("BattlePauseButton").transform).TransformPoint(((RectTransform)GameObject.Find("BattlePauseButton").transform).rect.center)));
                RuiCheck("5배속 별도 정지","표시5·시간0",Time.timeScale.ToString(),Managers.UI.HUD.BattleHud.IsPaused&&Managers.UI.HUD.BattleHud.CurrentSpeedMultiplier==5&&Time.timeScale==0);
                game.uiManager.HandleEscape();yield return null;game.uiManager.HandleEscape();yield return null;
                RuiCheck("5배속 메뉴 닫기 정지 보존","시간0",Time.timeScale.ToString(),Time.timeScale==0);
                yield return RewardActualClick(mouse,RectTransformUtility.WorldToScreenPoint(null,((RectTransform)GameObject.Find("BattlePauseButton").transform).TransformPoint(((RectTransform)GameObject.Find("BattlePauseButton").transform).rect.center)));
                RuiCheck("5배속 재개","시간5",Time.timeScale.ToString(),!Managers.UI.HUD.BattleHud.IsPaused&&Mathf.Approximately(Time.timeScale,5));
                yield return CaptureStill("release053_speed5");
                Managers.UI.HUD.BattleHud.TrySetSpeedMultiplier(1);
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);if(prior!=null&&prior.added){if(enabled)InputSystem.EnableDevice(prior);prior.MakeCurrent();}
                GuideTermTooltip.CloseAll();ui.HideRewardPanel();
            }
            RuiFinish();
        }

        private static RewardCodeInventory.Drag CodeDrag(Unit unit, bool stored, int index)
            => new() { Owner = unit, Stored = stored, Index = index,
                CodeId = stored ? unit.StoredRewardCodeIds[index] : unit.RewardCodeSlots[index] };

        private IEnumerator ActualCodeDrag(Transform source, Transform destination, string capture)
        {
            UIDragSource handle = source?.GetComponent<UIDragSource>();
            if (handle == null || destination == null) { RuiCheck("실제 드래그 경로", "손잡이/대상 있음", "없음", false); yield break; }
            // 자동 보관 직후에는 목록이 아래로 내려가 있다. 화면 밖 카드의 좌표를 눌러 다른 활성 칸을 집지 않는다.
            ScrollRect sourceScroll = source.GetComponentInParent<ScrollRect>();
            if (sourceScroll != null)
            {
                sourceScroll.verticalNormalizedPosition = 1f;
                Canvas.ForceUpdateCanvases();
                yield return null;
            }
            Canvas.ForceUpdateCanvases();
            Vector2 from = RectTransformUtility.WorldToScreenPoint(null, ((RectTransform)source).TransformPoint(((RectTransform)source).rect.center));
            Vector2 to = RectTransformUtility.WorldToScreenPoint(null, ((RectTransform)destination).TransformPoint(((RectTransform)destination).rect.center));
            Mouse prior = Mouse.current;
            Mouse mouse = InputSystem.AddDevice<Mouse>("CodeDragVerification");
            bool priorEnabled=prior!=null&&prior.enabled;
            float priorDelta=Time.captureDeltaTime;
            bool priorDeferred=_deferCaptureEncoding;
            Time.captureDeltaTime=1f/60f;_deferCaptureEncoding=true;
            try
            {
                if(priorEnabled)InputSystem.DisableDevice(prior);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = from }.WithButton(MouseButton.Left));
                yield return null; yield return null;
                // 실제 입력 모듈이 OnPointerDown을 전달해야 한다. 손잡이를 직접 깨우면 수신 결함이 가려진다.
                for(int step=1;step<=18;step++)
                {
                    Vector2 position=Vector2.Lerp(from,to,step/18f);
                    InputSystem.QueueStateEvent(mouse,new MouseState {position=position}.WithButton(MouseButton.Left));
                    yield return EndOfFrame;Capture(capture+"_live_move");
                }
                for(int hold=0;hold<8;hold++){yield return EndOfFrame;Capture(capture+"_live_hover");}
                RuiCheck("실제 드래그 유령", "요청한 출발 카드의 Payload", UIDragSource.Current?.GetType().Name ?? "없음", ReferenceEquals(UIDragSource.Current, handle.Payload));
                yield return CaptureStill(capture);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = to });
                yield return null; yield return null;
                for(int settle=0;settle<25;settle++){yield return EndOfFrame;Capture(capture+"_live_drop");}
                RuiCheck("드래그 종료", "Payload 정리", UIDragSource.Current == null ? "정리" : "남음", UIDragSource.Current == null);
            }
            finally
            {
                FlushDeferredCaptures();_deferCaptureEncoding=priorDeferred;Time.captureDeltaTime=priorDelta;
                InputSystem.RemoveDevice(mouse);
                if(prior!=null&&prior.added){if(priorEnabled)InputSystem.EnableDevice(prior);prior.MakeCurrent();}
            }
        }

        private IEnumerator RuiRevealInput(List<RewardDef> samples,int replay)
        {
            Mouse prior=Mouse.current;var mouse=InputSystem.AddDevice<Mouse>("RevealInputVerification");
            bool priorEnabled=prior!=null&&prior.enabled;
            float oldDelta=Time.captureDeltaTime;Time.captureDeltaTime=0f;_deferCaptureEncoding=true;
            try
            {
                if(priorEnabled)InputSystem.DisableDevice(prior);
                // 리빌의 첫 Update 뒤부터 잰다. 직전 카드 생성/글꼴 처리 시간을 표시 시간으로 세지 않는다.
                yield return null;
                float start=Time.realtimeSinceStartup;
                foreach(float at in new[]{.10f,.30f,.45f})
                {
                    while(Time.realtimeSinceStartup<start+at){yield return EndOfFrame;Capture("overhaul_rebind"+replay+"_reveal_live");}
                    var root=GameObject.Find("RewardScreen");int index=at<.40f?0:2;
                    var card=(RectTransform)RuiFind(root,"Reward"+index);
                    Vector2 point=RectTransformUtility.WorldToScreenPoint(null,card.TransformPoint(card.rect.center));
                    InputSystem.QueueStateEvent(mouse,new MouseState{position=point}.WithButton(MouseButton.Left));
                    yield return EndOfFrame;Capture("overhaul_rebind"+replay+"_click_down_"+at);
                    InputSystem.QueueStateEvent(mouse,new MouseState{position=point});
                    yield return EndOfFrame;yield return EndOfFrame;
                    bool selected=RuiFind(root,"ConfirmReward").GetComponent<Button>().interactable;
                    RuiCheck("리빌 실제 클릭 "+replay+"/"+at,at<.2f?"보이지 않는 카드 선택 차단":"표시된 카드 선택 허용",selected.ToString(),selected==(at>=.2f));
                    Capture("overhaul_rebind"+replay+"_click_up_"+at);
                }
                while(Time.realtimeSinceStartup<start+.62f){yield return EndOfFrame;Capture("overhaul_rebind"+replay+"_reveal_live");}
            }
            finally{FlushDeferredCaptures();Time.captureDeltaTime=oldDelta;InputSystem.RemoveDevice(mouse);if(prior!=null&&prior.added){if(priorEnabled)InputSystem.EnableDevice(prior);prior.MakeCurrent();}}
        }

        private IEnumerator ScenarioUIOverhaul(VerifyScenarioRequest config)
        {
            _ruiFailures.Clear();
            yield return PrepareStage(config, 6, false, true, true);
            var game = GameManager.Instance; var ui = game.uiManager;
            yield return WaitUnscaled(.3f);
            CheckPartyHudReadability();
            RuiCheck("상단 식량 표시 제외","준비 상태만 표시",RuiText(GameObject.Find("TopStatusBar")?.transform,"Phase"),RuiText(GameObject.Find("TopStatusBar")?.transform,"Phase")=="준비");
            var priorMouse=Mouse.current;var previewMouse=InputSystem.AddDevice<Mouse>("StageForecastVerification");
            try
            {
                int distance=Mathf.Min(4,RoundManager.EncountersPerTheme-game.RoundManager.StageInRound);
                int future=game.RoundManager.Stage+distance;
                string expectedStage=$"{(future-1)/RoundManager.EncountersPerTheme+1}-{(future-1)%RoundManager.EncountersPerTheme+1}";
                var preview=RuiFind(GameObject.Find("TopStatusBar"),"Slot"+distance);
                Vector2 point=RectTransformUtility.WorldToScreenPoint(null,((RectTransform)preview).TransformPoint(((RectTransform)preview).rect.center));
                InputSystem.QueueStateEvent(previewMouse,new MouseState{position=point});
                yield return WaitUnscaled(.3f);
                string forecast=RuiText(GameObject.Find("TooltipCanvas")?.transform,"Title");
                string body=RuiText(GameObject.Find("TooltipCanvas")?.transform,"Body");
                RuiCheck("미래 스테이지 실제 호버",expectedStage+" · "+distance+"단계 후",forecast+" / "+body,forecast?.Contains(expectedStage)==true&&body?.Contains(distance+"단계 후")==true);
                yield return CaptureStill("overhaul_forecast_tooltip");
            }
            finally { InputSystem.RemoveDevice(previewMouse);if(priorMouse!=null&&priorMouse.added)priorMouse.MakeCurrent();UITooltip.HideAny(); }

            List<Unit> party = RewardCodeFlow.Party();
            Unit a = party.First(); Unit b = party[1]; Unit c = party[2];
            var original = party.ToDictionary(u => u, u =>
            {
                var state = new UnitSaveData { currentHP = u.HpCurr, ultimateResource = u.ManaCurr };
                u.WriteRunState(state); return state;
            });
            int originalGold = game.inventoryManager.Gold;
            foreach (Unit unit in party) unit.ApplyRewardCodeInventory(Enumerable.Repeat(0, 7).ToList(), new List<int>());
            int[] initial = { 501, 502, 503, 504, 506, 507, 509 };
            foreach (int id in initial) a.TryGrantRewardCode(id);
            RuiCheck("활성 상한", "활성 7 · 보관 0", $"{a.RewardCodeIds.Count}/{a.StoredRewardCodeIds.Count}", a.RewardCodeIds.Count == 7 && a.StoredRewardCodeIds.Count == 0);
            float special = a.StatValue(BaseEnums.StatType.SpecialAttack);
            bool grant = a.TryGrantRewardCode(505);
            RuiCheck("8번째 코드 보관", "505 보관 · 활성 7 · 특공 불변", $"{grant}, {string.Join(",", a.StoredRewardCodeIds)}", grant && a.StoredRewardCodeIds.Contains(505) && a.RewardCodeIds.Count == 7 && Mathf.Approximately(special, a.StatValue(BaseEnums.StatType.SpecialAttack)));
            RuiCheck("보관 패시브 미등록", "505 패시브 없음", "패시브 조회", !a.ActivePassiveCodes.Any(p => p.CatalogId == 505));
            RuiCheck("중복 보상 차단", "같은 보유 코드 재획득 거절", "505 재획득", !a.TryGrantRewardCode(505));
            foreach (int id in new[] { 508, 510, 511, 512, 617, 618, 619, 620, 621, 622, 623, 624 }) a.TryGrantRewardCode(id);
            RuiCheck("추가 보관", "보관 13 · 활성 7", $"{a.StoredRewardCodeIds.Count}/{a.RewardCodeIds.Count}", a.StoredRewardCodeIds.Count == 13 && a.RewardCodeIds.Count == 7);
            ui.CodexForVerification.Show(a);
            yield return WaitUnscaled(0.45f);
            RuiClick(RuiFind(KbCodexRoot(), "Tab빌드"));
            yield return WaitUnscaled(0.2f);
            RuiCheck("새 내비게이션", "남색 제목 띠 있음", "NavigationInk", RuiFind(KbCodexRoot(), "NavigationInk") != null);
            RuiReadable("파티 빌드", KbCodexRoot());
            yield return CaptureStill("overhaul_party_active_storage");
            float hpRatio = a.HpCurr / (float)a.HpMax;
            yield return ActualCodeDrag(RuiFind(KbCodexRoot(), "RewardSlot0"), RuiFind(KbCodexRoot(), "CodeStorage"), "overhaul_drag_to_storage");
            RuiCheck("활성 해제 실드롭", "0번 빈 칸 · 501 보관", string.Join(",", a.RewardCodeSlots), a.RewardCodeSlots[0] == 0 && a.StoredRewardCodeIds.Contains(501));
            RuiCheck("체력 비율 보존", "편집 전후 비율 동일", $"{hpRatio:0.000}/{a.HpCurr / (float)a.HpMax:0.000}", Mathf.Abs(hpRatio - a.HpCurr / (float)a.HpMax) < 0.005f);
            yield return ActualCodeDrag(RuiFind(KbCodexRoot(), "StoredCode0"), RuiFind(KbCodexRoot(), "RewardSlot0"), "overhaul_drag_activate");
            RuiCheck("보관 활성화 실드롭", "0번 505 · 특공+10%", string.Join(",", a.RewardCodeSlots), a.RewardCodeSlots[0] == 505 && !a.StoredRewardCodeIds.Contains(505) && Mathf.Approximately(a.StatValue(BaseEnums.StatType.SpecialAttack), special + a.BaseStat(BaseEnums.StatType.SpecialAttack) * 0.10f));
            yield return ActualCodeDrag(RuiFind(KbCodexRoot(), "RewardSlot1"), RuiFind(KbCodexRoot(), "RewardSlot2"), "overhaul_drag_swap");
            RuiCheck("점유 칸 교환 실드롭", "1번503 · 2번502", string.Join(",", a.RewardCodeSlots), a.RewardCodeSlots[1] == 503 && a.RewardCodeSlots[2] == 502);
            RewardCodeInventory.TryMove(CodeDrag(a, false, 1), a, false, 2);
            // 점유 칸 교환은 밀려난 코드를 정확히 출발 위치에 돌린다.
            b.TryGrantRewardCode(701);
            bool cross = RewardCodeInventory.TryMove(CodeDrag(a, false, 0), b, false, 0);
            RuiCheck("아군 간 활성 교환", "a0=701 · b0=505", $"{a.RewardCodeSlots[0]}/{b.RewardCodeSlots[0]}", cross && a.RewardCodeSlots[0] == 701 && b.RewardCodeSlots[0] == 505);
            b.TryGrantRewardCode(502);
            var beforeA = a.RewardCodeSlots.ToList(); var beforeB = b.RewardCodeSlots.ToList();
            bool blocked = RewardCodeInventory.TryMove(CodeDrag(a, false, 1), b, false, 0);
            RuiCheck("중복 활성 교환 원자성", "양쪽 불변", "502 중복 드롭", !blocked && beforeA.SequenceEqual(a.RewardCodeSlots) && beforeB.SequenceEqual(b.RewardCodeSlots));
            c.TryGrantRewardCode(629); c.TryGrantRewardCode(726);
            RuiCheck("상위 획득 시 하위 보관", "활성 726 · 보관 629", $"{string.Join(",", c.RewardCodeIds)}/{string.Join(",", c.StoredRewardCodeIds)}", c.RewardCodeIds.Contains(726) && c.StoredRewardCodeIds.Contains(629));
            RuiCheck("상하위 동시 활성 차단", "하위 활성 거절", "629 → 빈 칸", !RewardCodeInventory.TryMove(CodeDrag(c, true, 0), c, false, 1));
            RuiCheck("보관 코드 승급", "508 → 608, 활성 변화 없음", "인장 대체", a.TryReplaceRewardCode(508, 608) && a.StoredRewardCodeIds.Contains(608) && !a.RewardCodeIds.Contains(608));
            var stale = CodeDrag(a, true, 0);
            a.RemoveRewardCode(stale.CodeId);
            RuiCheck("오래된 드래그 차단", "바뀐 출발 코드 이동 거절", "출발 위치 검사", !RewardCodeInventory.TryMove(stale, b, true));
            game.gameState = BaseEnums.GameState.RoundInProgress;
            RuiCheck("전투 중 편집 차단", "모든 이동 거절", "준비 밖", !RewardCodeInventory.CanMove(CodeDrag(a, false, 0), b, true));
            game.gameState = BaseEnums.GameState.Preparation;
            // 빈 자리와 보관 순서는 실제 JSON 직렬화/복원 경로를 탄다.
            RewardCodeInventory.TryMove(CodeDrag(a, false, 3), a, true);
            var saved = new UnitSaveData { currentHP = a.HpCurr, ultimateResource = a.ManaCurr }; a.WriteRunState(saved);
            var parsed = JsonUtility.FromJson<UnitSaveData>(JsonUtility.ToJson(saved));
            a.ApplyRewardCodeInventory(Enumerable.Repeat(0, 7).ToList(), new List<int>()); a.RestoreRunState(parsed);
            RuiCheck("활성/보관 JSON 왕복", "빈3번 포함 순서 보존", "v13 유닛 스냅샷", a.RewardCodeSlots.SequenceEqual(saved.activeRewardCodeSlots) && a.StoredRewardCodeIds.SequenceEqual(saved.storedRewardCodeIds) && a.RewardCodeSlots[3] == 0);
            var legacy = new RunSaveData { version = 12, heroUnits = new List<UnitSaveData> { new() { grantedPassiveCodeIds = initial.ToList() } } };
            SaveSystem.SaveRun(legacy); RunSaveData migrated = SaveSystem.LoadRun();
            RuiCheck("v12 저장 이관", "v14 · 활성7 그대로 · 보관0", $"v{migrated?.version}", migrated?.version == RunSaveData.CurrentVersion && migrated.heroUnits[0].activeRewardCodeSlots.SequenceEqual(initial) && migrated.heroUnits[0].storedRewardCodeIds.Count == 0);
            // 파티 초상화 드롭도 실제 레이캐스트 경로로 검증한다.
            ui.CodexForVerification.Show(a); yield return WaitUnscaled(0.3f);
            int transferId = a.StoredRewardCodeIds[0]; int targetCount = b.StoredRewardCodeIds.Count;
            yield return ActualCodeDrag(RuiFind(KbCodexRoot(), "StoredCode0"), RuiFind(KbCodexRoot(), $"Member_{b.UnitName}"), "overhaul_drag_to_ally");
            RuiCheck("아군 보관함 실드롭", "b 보관 +1 · 내 코드 이동", $"코드 {transferId}", b.StoredRewardCodeIds.Count == targetCount + 1 && b.StoredRewardCodeIds.Last() == transferId && !a.StoredRewardCodeIds.Contains(transferId));
            ScrollRect storage = RuiFind(KbCodexRoot(), "StorageScroll")?.GetComponent<ScrollRect>();
            if (storage != null) storage.verticalNormalizedPosition = 0f;
            yield return WaitUnscaled(0.2f); yield return CaptureStill("overhaul_code_storage_bottom");
            RuiCheck("보관 스크롤", "목록 높이 > 뷰포트", "전체 보관 코드 접근", storage != null && storage.content.rect.height > storage.viewport.rect.height);
            // 상점의 일곱 칸 가득 찬 대상에게 사면 폐기 선택 없이 보관된다.
            if (a.RewardCodeSlots[3] == 0)
            {
                int index = a.StoredRewardCodeIds.ToList().IndexOf(504);
                if (index >= 0) RewardCodeInventory.TryMove(CodeDrag(a, true, index), a, false, 3);
            }
            ui.CodexForVerification.Hide();
            game.inventoryManager.RestoreGold(20000); game.RestorePreparationState(false, 2, 0);
            ui.ShowShopPanel(); yield return WaitUnscaled(0.35f);
            RuiReadable("상점", GameObject.Find("ShopScreen")); yield return CaptureStill("overhaul_shop_codes");
            var shopRoot = GameObject.Find("ShopScreen"); int gold = game.inventoryManager.Gold;
            foreach(string tab in new[]{"Consumable","Supply","Sell","Code"})
            {
                RuiClick(RuiFind(shopRoot,"Tab"+tab));yield return WaitUnscaled(.1f);
                var panel=RuiFind(shopRoot,"Panel") as RectTransform;
                RuiCheck("상점 "+tab+" 전체 공간","너비1800 · 높이990 이상",panel?.rect.ToString(),panel!=null&&panel.rect.width>=1800&&panel.rect.height>=990);
                RuiReadable("상점 "+tab,shopRoot);
                yield return CaptureStill("overhaul_shop_"+tab.ToLowerInvariant());
            }

            var shop = ui.ShopForVerification;
            var codeStock = (List<RewardDef>)shop.GetType().GetField("_codes", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(shop);
            int codeIndex = codeStock.FindIndex(good => good.codeId == 703);
            if (codeIndex < 0) throw new InvalidOperationException("상점 구매 검사 실패 — 703이 코드 탭 재고에 없음");
            string purchaseBlock = (string)shop.GetType().GetMethod("BuyBlockReason", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                .Invoke(null, new object[] { codeStock[codeIndex] });
            if (purchaseBlock != null) throw new InvalidOperationException("상점 구매 검사 실패 — 703 구매 불가: " + purchaseBlock);
            if (!a.CanReceiveRewardCode(703, out _, out _, out string receiveBlock))
                throw new InvalidOperationException("상점 구매 검사 실패 — 대상이 703을 받을 수 없음: " + receiveBlock);
            string codeGoodName = $"CodeGood_{codeIndex}";
            while (RuiFind(shopRoot, codeGoodName) == null)
            {
                if (!RuiClick(RuiFind(shopRoot, "CodePageNext")))
                    throw new InvalidOperationException("상점 구매 검사 실패 — 703 표시 위치에 접근 불가: " + codeGoodName);
                yield return WaitUnscaled(0.2f);
            }
            RuiClick(RuiFind(shopRoot, codeGoodName)); yield return WaitUnscaled(0.2f);
            // 새 카드가 보이고 입력 차단이 풀린 뒤 호버를 검사한다(.12초 지연 + .18초 등장).
            RuiClick(RuiBack(shopRoot)); yield return WaitUnscaled(0.35f);
            RuiCheck("상점 취소 무과금", "골드 그대로", $"{gold}/{game.inventoryManager.Gold}", gold == game.inventoryManager.Gold);
            Transform buy = RuiFind(RuiFind(shopRoot, codeGoodName)?.gameObject, "StateBand");
            RuiCheck("상점 구매 조작", "실제 Button 존재", buy?.GetComponent<Button>() != null ? "Button" : "없음", buy?.GetComponent<Button>() != null);
            if (buy != null)
            {
                var pointer = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left };
                ExecuteEvents.Execute(buy.gameObject, pointer, ExecuteEvents.pointerEnterHandler);
                yield return WaitUnscaled(.18f);
                var feedback=buy.Find("InteractionFeedback")?.GetComponent<Image>();
                RuiCheck("구매 호버 군청 채도", "청색광 · 파랑이 빨강의 두 배 이상",feedback?.color.ToString(),feedback!=null&&feedback.color.b>feedback.color.r*2f);
                yield return CaptureStill("overhaul_shop_hover");
                ExecuteEvents.Execute(buy.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                yield return WaitUnscaled(.12f); yield return CaptureStill("overhaul_shop_pressed");
                ExecuteEvents.Execute(buy.gameObject, pointer, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(buy.gameObject, pointer, ExecuteEvents.pointerExitHandler);
                EventSystem.current?.SetSelectedGameObject(null);
                RuiCheck("누름 예고 무과금", "포인터 클릭 전 골드 그대로", $"{gold}/{game.inventoryManager.Gold}", gold == game.inventoryManager.Gold);
            }
            RuiClick(buy); yield return WaitUnscaled(0.2f);
            yield return CaptureStill("overhaul_shop_recipient");
            RuiClick(RuiTargetCard(shopRoot, a)); yield return WaitUnscaled(0.3f);
            RuiCheck("가득 찬 대상 상점 구매", "703 보관 · 활성7 · 1800G 결제", $"활성{a.RewardCodeIds.Count} 보관{a.StoredRewardCodeIds.Count} G{game.inventoryManager.Gold}", a.StoredRewardCodeIds.Contains(703) && a.RewardCodeIds.Count == 7 && game.inventoryManager.Gold == gold - 1800 && game.ShopPurchasesLeft == 1);
            RuiClick(RuiFind(shopRoot, "TabConsumable")); yield return WaitUnscaled(0.2f);
            RuiCheck("상점 전 상품", "11종", $"{RuiAll(shopRoot, n => n.StartsWith("Good_", StringComparison.Ordinal)).Count}", RuiAll(shopRoot, n => n.StartsWith("Good_", StringComparison.Ordinal)).Count == 11);
            yield return CaptureStill("overhaul_shop_recovery");
            ui.HideShopPanel(); ui.CodexForVerification.Show(a); yield return WaitUnscaled(0.2f);
            yield return CaptureStill("overhaul_party_after_purchase");
            RuiClick(RuiFind(KbCodexRoot(), "Tab코드")); yield return WaitUnscaled(0.2f); yield return CaptureStill("overhaul_code_reference");
            ui.CodexForVerification.Hide();
            ui.ShowInventoryPanel(); yield return WaitUnscaled(0.2f); yield return CaptureStill("overhaul_supply"); ui.HideInventoryPanel();
            ui.ShowRestPanel(); yield return WaitUnscaled(0.2f);
            var host=RuiFind(GameObject.Find("RestScreen"),"HimikoStanding")?.GetComponent<Image>();
            RuiCheck("휴식 히미코", "원화 있음 · 비율 유지",host?.sprite?.name,host!=null&&host.sprite!=null&&host.type==Image.Type.Simple&&host.preserveAspect);
            RuiReadable("휴식",GameObject.Find("RestScreen")); yield return CaptureStill("overhaul_rest");
            ui.HideRestPanel();
            ui.ShowCharacterSelection(); yield return WaitUnscaled(0.3f); yield return CaptureStill("overhaul_character_select"); ui.HideCharacterSelection();
            var tonicReward = (RewardDef)typeof(RewardManager).GetMethod("BuildItemReward", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                .Invoke(null, new object[] { game.inventoryManager.Find(5101) });
            ui.ShowRewardPanel(new List<RewardDef> { tonicReward, RewardManager.BuildCodeReward(RewardCodeCatalog.Find(723)), RewardManager.BuildCodeReward(RewardCodeCatalog.Find(618)) });
            yield return WaitUnscaled(1.5f); yield return CaptureStill("overhaul_tonic_reward_fallback");
            ui.ShowRewardPanel(new List<RewardDef> { RewardManager.BuildCodeReward(RewardCodeCatalog.Find(808)), RewardManager.BuildCodeReward(RewardCodeCatalog.Find(723)), RewardManager.BuildCodeReward(RewardCodeCatalog.Find(618)) });
            yield return WaitUnscaled(1.5f); RuiReadable("보상 세 장", GameObject.Find("RewardScreen")); yield return CaptureStill("overhaul_rewards");
            var samples=new List<RewardDef> { RewardManager.BuildCodeReward(RewardCodeCatalog.Find(808)), RewardManager.BuildCodeReward(RewardCodeCatalog.Find(723)), RewardManager.BuildCodeReward(RewardCodeCatalog.Find(618)) };
            // 실제 보상 코드 설명과 메타의 용어 링크를 TMP 문자 좌표에서 호버한다.
            var glossaryReward=RewardManager.BuildCodeReward(RewardCodeCatalog.Find(702));
            ui.ShowRewardPanel(new List<RewardDef>{glossaryReward,samples[1],samples[2]});yield return WaitUnscaled(.2f);
            var glossaryRoot=GameObject.Find("RewardScreen");
            var summary=RuiFind(RuiFind(glossaryRoot,"Reward0")?.gameObject,"Summary")?.GetComponent<TMPro.TextMeshProUGUI>();
            var meta=RuiFind(RuiFind(glossaryRoot,"Reward0")?.gameObject,"Meta")?.GetComponent<TMPro.TextMeshProUGUI>();
            var termPrior=Mouse.current;var termMouse=InputSystem.AddDevice<Mouse>("RewardTermVerification");
            try
            {
                Vector2 termPoint=GuideLinkPoint(summary,"term:control");
                RuiCheck("보상 본문 실제 용어 문자 히트","term:control",summary.GetComponent<GameTermLinks>().LinkAt(termPoint),summary.GetComponent<GameTermLinks>().LinkAt(termPoint)=="term:control");
                InputSystem.QueueStateEvent(termMouse,new MouseState{position=termPoint});yield return WaitUnscaled(.85f);
                RuiCheck("보상 본문 실제 호버 사전","제어 1층",GuideTermTooltip.CurrentId,GuideTermTooltip.Depth==1&&GuideTermTooltip.CurrentId=="control");
                yield return CaptureStill("overhaul_reward_term_hover");GuideTermTooltip.CloseAll();
                Vector2 metaPoint=GuideLinkPoint(meta,"term:rewardcodes");
                InputSystem.QueueStateEvent(termMouse,new MouseState{position=metaPoint});yield return WaitUnscaled(.85f);
                RuiCheck("보상 코드 메타 실제 호버 사전","보상 코드 1층",GuideTermTooltip.CurrentId,GuideTermTooltip.Depth==1&&GuideTermTooltip.CurrentId=="rewardcodes");
                yield return CaptureStill("overhaul_reward_meta_hover");
            }
            finally {InputSystem.RemoveDevice(termMouse);if(termPrior!=null&&termPrior.added)termPrior.MakeCurrent();GuideTermTooltip.CloseAll();}
            for(int replay=0;replay<3;replay++)
            {
                ui.ShowRewardPanel(samples);
                yield return RuiRevealInput(samples,replay);
            }
            ui.ShowRewardPanel(samples.Concat(samples).ToList());
            _deferCaptureEncoding=true;
            float sixUntil=Time.realtimeSinceStartup+.62f;
            while(Time.realtimeSinceStartup<sixUntil){yield return EndOfFrame;Capture("overhaul_six_reveal_live");}
            FlushDeferredCaptures();
            var rewardRoot=GameObject.Find("RewardScreen");
            var choices=rewardRoot.GetComponentsInChildren<RectTransform>().Where(r=>r.name.StartsWith("Reward")&&r.name.Length==7&&char.IsDigit(r.name[6])).OrderBy(r=>r.position.x).ToList();
            RuiCheck("보상 여섯 장 가로 비교", "모두 같은 행 · 높이600 이상 · 서로 겹치지 않음", choices.Count.ToString(),choices.Count==6&&choices.All(r=>r.rect.height>=600&&Mathf.Abs(r.position.y-choices[0].position.y)<1)&&choices.Zip(choices.Skip(1),(l,r)=>l.position.x+l.rect.width*.5f<r.position.x-r.rect.width*.5f).All(v=>v));
            int selectedGold=game.inventoryManager.Gold;
            RuiClick(RuiFind(rewardRoot,"Reward0")); yield return WaitUnscaled(.1f);
            RuiCheck("보상 선택 후 확정 대기", "획득 흐름 안 열림 · 골드 유지 · 확정 가능",selectedGold.ToString(),RuiFind(rewardRoot,"RewardFooter").gameObject.activeInHierarchy&&game.inventoryManager.Gold==selectedGold&&RuiFind(rewardRoot,"ConfirmReward").GetComponent<Button>().interactable);
            RuiReadable("보상 여섯 장",rewardRoot);
            yield return CaptureStill("overhaul_rewards_six_selected");
            RuiClick(RuiFind(rewardRoot,"ConfirmReward"));yield return WaitUnscaled(.15f);
            RuiCheck("보상 확정 후 대상 지정","대상 흐름 열림 · 아직 획득 전",game.inventoryManager.Gold.ToString(),RuiFind(rewardRoot,"RewardFooter")==null&&game.inventoryManager.Gold==selectedGold);
            yield return CaptureStill("overhaul_reward_target");
            RuiClick(RuiBack(rewardRoot));yield return WaitUnscaled(.1f);
            RuiCheck("보상 대상 취소 복원","원래 선택 보존 · 확정 가능",RuiText(rewardRoot.transform,"SelectionHint"),RuiFind(rewardRoot,"RewardFooter").gameObject.activeInHierarchy&&RuiFind(rewardRoot,"ConfirmReward").GetComponent<Button>().interactable);
            int ticketBefore=game.inventoryManager.rerollTicketCount;
            game.inventoryManager.rerollTicketCount=2;
            ui.ShowRewardPanel(samples);yield return WaitUnscaled(.1f);
            RuiCheck("리롤 티켓 보유 활성", "2장 · 실제 버튼 활성",RuiText(rewardRoot.transform,"Label"),RuiFind(rewardRoot,"Reroll").GetComponent<Button>().interactable);
            yield return CaptureStill("overhaul_rewards_reroll_enabled");
            game.inventoryManager.rerollTicketCount=1;
            // 이전 화면의 열려 있던 툴팁은 선택지를 바꾸면서 즉시 정리해야 한다.
            object staleTip=new object();
            UITooltip.ShowAt(staleTip,"이전 보상",new[]{UITooltip.Line.Note("이전 선택지 설명",UITheme.TextSecondary)},UITheme.Accent,new Vector2(300,500));
            RuiCheck("교체 전 툴팁 재현", "이전 툴팁 표시","툴팁 소유자",UITooltip.IsShowing(staleTip));
            ui.ShowRewardPanel(samples);
            RuiCheck("선택지 교체 툴팁 정리", "이전 툴팁 닫힘","툴팁 소유자",!UITooltip.IsShowing(staleTip));
            RuiClick(RuiFind(rewardRoot,"Reward0"));
            RuiClick(RuiFind(rewardRoot,"Reroll"));yield return WaitUnscaled(.1f);
            RuiCheck("리롤 비용과 선택 초기화","티켓0 · 획득 없음 · 확정 비활성",game.inventoryManager.rerollTicketCount.ToString(),game.inventoryManager.rerollTicketCount==0&&game.inventoryManager.Gold==selectedGold&&!RuiFind(rewardRoot,"ConfirmReward").GetComponent<Button>().interactable);
            game.inventoryManager.rerollTicketCount=ticketBefore;
            var healReward=game.dataManager.FetchRewardDataList().rewards.First(r=>r.id=="healing_domain_t1");
            a.ModifyHp(Mathf.Max(1,a.HpMax/2));int beforeHeal=a.HpCurr;
            ui.ShowRewardPanel(new List<RewardDef>{samples[0],healReward,samples[2]});
            yield return WaitUnscaled(.1f);RuiClick(RuiFind(rewardRoot,"Reward1"));
            RuiClick(RuiFind(rewardRoot,"ConfirmReward"));yield return WaitUnscaled(.1f);
            RuiCheck("회복 보상 확정 후 대상 지정", "대상 흐름 · HP 유지",a.HpCurr.ToString(),RuiFind(rewardRoot,"RewardFooter")==null&&RuiTargetCard(rewardRoot,a)!=null&&a.HpCurr==beforeHeal);
            yield return CaptureStill("overhaul_healing_target");
            RuiClick(RuiBack(rewardRoot));yield return WaitUnscaled(.1f);
            RuiCheck("회복 대상 취소 선택 보존", "회복 선택 유지 · HP 유지",RuiText(rewardRoot.transform,"SelectionHint"),RuiFind(rewardRoot,"ConfirmReward").GetComponent<Button>().interactable&&RuiFind(RuiFind(rewardRoot,"Reward1").gameObject,"Selected")!=null&&RuiText(RuiFind(rewardRoot,"ConfirmReward"),"Label")=="받기"&&a.HpCurr==beforeHeal);
            yield return CaptureStill("overhaul_healing_back");
            var longReward=RewardManager.BuildCodeReward(RewardCodeCatalog.Find(618));
            longReward.description=string.Join("\n",Enumerable.Repeat("효과가 길어도 끝까지 읽을 수 있어야 합니다.",30))+"\n설명 마지막 확인";
            ui.ShowRewardPanel(new List<RewardDef>{samples[0],longReward,samples[2]});yield return WaitUnscaled(.1f);
            var longScroll=RuiFind(rewardRoot,"Reward1").GetComponentsInChildren<ScrollRect>().First();
            RuiCheck("보상 긴 설명 내부 스크롤","본문 끝까지 읽기 · 세 선택 동시 유지",longScroll.content.rect.height.ToString(),longScroll.content.rect.height>longScroll.viewport.rect.height&&RuiText(longScroll.content,"Summary").Contains("설명 마지막 확인"));
            longScroll.verticalNormalizedPosition=0;yield return WaitUnscaled(.1f);
            yield return CaptureStill("overhaul_reward_long_bottom");ui.HideRewardPanel();
            yield return CaptureStill("overhaul_preparation");
            ui.HandleEscape(); yield return WaitUnscaled(0.2f);
            yield return CaptureStill("overhaul_pause_menu");
            RuiClick(RuiFind(GameObject.Find("PauseMenuCanvas"), "Exit"));
            yield return WaitUnscaled(.15f);
            RuiCheck("나가기 확인 표시", "취소 가능 · 씬 유지", GameObject.Find("ConfirmDialog")?.name, GameObject.Find("ConfirmDialog") != null);
            yield return CaptureStill("overhaul_exit_confirmation");
            RuiClick(RuiFind(GameObject.Find("ConfirmCanvas"), "Cancel"));
            yield return WaitUnscaled(.15f);
            RuiCheck("나가기 취소 유지", "Game · 메뉴 유지", SceneManager.GetActiveScene().name, SceneManager.GetActiveScene().name == "Game" && ui.IsPauseMenuOpen);
            RuiClick(RuiFind(GameObject.Find("PauseMenuCanvas"), "Wiki"));
            yield return WaitUnscaled(0.2f);
            var wikiRoot=GameObject.Find("WikiScreen");
            RuiCheck("자료실 선택 막대 제거","활성 SelectionBar 없음","선택 표시",!wikiRoot.GetComponentsInChildren<Transform>().Any(t=>t.name=="SelectionBar"));
            var home=RuiFind(wikiRoot,"GuideHomeCards") as RectTransform;
            var content=home?.parent as RectTransform;
            RuiCheck("자료실 첫 화면 수직 중앙","상하 여백 동일",home?.anchoredPosition.y.ToString(),home!=null&&Mathf.Abs(-home.anchoredPosition.y-(content.rect.height-home.rect.height)*.5f)<1);
            var wikiSubs=wikiRoot.GetComponentsInChildren<TMPro.TextMeshProUGUI>().Where(t=>t.name=="Sub"&&t.transform.parent.name.StartsWith("Row_")).ToList();
            foreach(var sub in wikiSubs)sub.ForceMeshUpdate();
            RuiCheck("자료실 목록 부제 표시", "부제 높이/문자 가시성 확보",string.Join("/",wikiSubs.Select(t=>$"{t.rectTransform.rect.height:F1}:{t.textInfo.characterCount}")),wikiSubs.Count>0&&wikiSubs.All(t=>t.rectTransform.rect.height>=28&&t.textInfo.characterInfo.Any(c=>c.isVisible)));
            yield return CaptureStill("overhaul_wiki");
            ui.HandleEscape(); ui.HandleEscape();

            foreach (Unit unit in party) unit.RestoreRunState(original[unit]);
            game.inventoryManager.RestoreGold(originalGold); game.RestorePreparationState(false, 2, 0);
            RuiFinish();
        }

        private IEnumerator ScenarioRewardRedesignInventory(VerifyScenarioRequest config)
        {
            _ruiFailures.Clear();yield return PrepareStage(config,6,false,true,true);
            var game=GameManager.Instance;var ui=game.uiManager;var inventory=game.inventoryManager;var party=RewardCodeFlow.Party();
            var originals=party.ToDictionary(u=>u,u=>{var s=new UnitSaveData {currentHP=u.HpCurr,ultimateResource=u.ManaCurr};u.WriteRunState(s);return s;});
            var items=new List<int>(inventory.ItemIdsInHand);var state=game.gameState;
            try
            {
                game.gameState=BaseEnums.GameState.Preparation;
                foreach(var unit in party)unit.ApplyRewardCodeInventory(Enumerable.Repeat(0,7).ToList(),new List<int>());
                party[0].TryGrantRewardCode(502);inventory.ItemIdsInHand=new List<int>{5201};
                ui.ShowInventoryPanel();yield return WaitUnscaled(.3f);
                var root=GameObject.Find("InventoryScreen");RuiClick(RuiFind(root,"Item_5201"));yield return WaitUnscaled(.3f);
                RuiCheck("보급 전용 스타일 보존","기존 TargetPicker·확정 단계 없음",RuiTargetNames(root).Count.ToString(),RuiFind(root,"TargetPicker")!=null&&RuiFind(root,"RewardReceive")==null&&RuiFind(root,"ConfirmTarget")==null);
                yield return CaptureStill("redesign_inventory_seal_target");RuiClick(RuiBack(root));yield return WaitUnscaled(.2f);
                RuiCheck("보급 코드 도구 취소","인장1·502 불변",inventory.CountItem(5201).ToString(),inventory.CountItem(5201)==1&&party[0].RewardCodeIds.Contains(502));
                RuiClick(RuiFind(root,"Item_5201"));yield return WaitUnscaled(.2f);RuiClick(RuiTargetCard(root,party[0]));yield return WaitUnscaled(.3f);
                RuiCheck("보급 코드 선택 판","CodeChoicePicker·502 선택지",RuiText(root.transform,"Title"),RuiFind(root,"CodeChoicePicker")!=null&&RuiOption(root,RuiName(502))!=null);
                yield return CaptureStill("redesign_inventory_seal_codes");RuiClick(RuiOption(root,RuiName(502)));yield return WaitUnscaled(.3f);
                RuiCheck("보급 실제 승급","인장0·502→602·수신 화면 미개입",RuiCodes(party[0]),inventory.CountItem(5201)==0&&!party[0].RewardCodeIds.Contains(502)&&party[0].RewardCodeIds.Contains(602)&&RuiFind(root,"RewardReceive")==null);
                yield return CaptureStill("redesign_inventory_seal_done");
            }
            finally {ui.HideInventoryPanel();foreach(var unit in party)unit.RestoreRunState(originals[unit]);inventory.ItemIdsInHand=items;game.gameState=state;}
            RuiFinish();
        }

        private IEnumerator ScenarioRewardRedesign(VerifyScenarioRequest config)
        {
            _ruiFailures.Clear();yield return PrepareStage(config,6,false,true,true);
            var game=GameManager.Instance;var ui=game.uiManager;var party=RewardCodeFlow.Party();
            var originals=party.ToDictionary(u=>u,u=>{var s=new UnitSaveData { currentHP=u.HpCurr, ultimateResource=u.ManaCurr };u.WriteRunState(s);return s;});
            int originalGold=game.inventoryManager.Gold,gold=20000,tickets=game.inventoryManager.rerollTicketCount;
            var state=game.gameState;
            try
            {
                game.rewardManager.ResetRewardSelection();game.gameState=BaseEnums.GameState.RewardSelection;
                game.inventoryManager.RestoreGold(gold);
                foreach(var unit in party)unit.ApplyRewardCodeInventory(Enumerable.Repeat(0,7).ToList(),new List<int>());
                foreach(int id in new[]{501,502,503,504,505,506,507})party[0].TryGrantRewardCode(id);
                party[1].TryGrantRewardCode(629);
                var samples=new List<RewardDef>{RewardManager.BuildCodeReward(RewardCodeCatalog.Find(808)),RewardManager.BuildCodeReward(RewardCodeCatalog.Find(723)),RewardManager.BuildCodeReward(RewardCodeCatalog.Find(618))};
                game.inventoryManager.rerollTicketCount=0;ui.ShowRewardPanel(samples);yield return WaitUnscaled(.8f);
                var root=GameObject.Find("RewardScreen");
                var background=root.GetComponent<Managers.UI.Screens.RewardBackdrop>();
                RuiCheck("흐림 배경 스냅샷","저해상도 RT 존재",background?.Snapshot == null ? "없음" : background.Snapshot.width+"x"+background.Snapshot.height,
                    background!=null&&background.Snapshot!=null&&background.Snapshot.IsCreated()&&background.Snapshot.width<=Screen.width/4);
                int backgroundSerial=background.CaptureSerial;
                RuiCheck("보상 미선택","확정 비활성·문구·0장",RuiText(RuiFind(root,"ConfirmReward"),"Label"),!RuiFind(root,"ConfirmReward").GetComponent<Button>().interactable&&RuiText(RuiFind(root,"ConfirmReward"),"Label")=="카드를 고르세요"&&!RuiFind(root,"Reroll").GetComponent<Button>().interactable);
                                Color disabledInk=RuiFind(root,"Reroll").GetComponentInChildren<TMPro.TextMeshProUGUI>().color;
                RuiCheck("리롤 비활성 글자","흰색 알파 .55",disabledInk.ToString(),Mathf.Abs(disabledInk.a-.55f)<.001f);
                yield return CaptureStill("redesign_unselected_tickets0");
                // 진단용 RT 원본: 스크림·틴트 없이 흐림 자체의 형태 제거를 확인한다.
                if (background.Snapshot != null)
                {
                    var active = RenderTexture.active;
                    var diagnostic = new Texture2D(background.Snapshot.width, background.Snapshot.height, TextureFormat.RGBA32, false, true);
                    try
                    {
                        RenderTexture.active = background.Snapshot;
                        diagnostic.ReadPixels(new Rect(0,0,diagnostic.width,diagnostic.height),0,0);
                        var pixels = diagnostic.GetPixels();
                        if (QualitySettings.activeColorSpace == ColorSpace.Linear)
                            for (int i=0;i<pixels.Length;i++) pixels[i]=pixels[i].gamma;
                        diagnostic.SetPixels(pixels); diagnostic.Apply();
                        string directory = string.IsNullOrWhiteSpace(_request.captureDirectory)
                            ? System.IO.Path.Combine(_requestDirectory,"out",SafeName(_currentScenario))
                            : System.IO.Path.GetFullPath(_request.captureDirectory);
                        System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory,"diagnostic_blur_rt_no_scrim.png"),diagnostic.EncodeToPNG());
                    }
                    finally { RenderTexture.active=active; Destroy(diagnostic); }
                }
                game.inventoryManager.rerollTicketCount=2;ui.ShowRewardPanel(samples);yield return WaitUnscaled(.8f);
                RuiCheck("리롤 2장 표시","배지2·리롤 활성",RuiText(root.transform,"TicketCount"),RuiText(root.transform,"TicketCount")=="2"&&RuiFind(root,"Reroll").GetComponent<Button>().interactable);
                                Color enabledInk=RuiFind(root,"Reroll").GetComponentInChildren<TMPro.TextMeshProUGUI>().color;
                Color deckInk=RuiFind(root,"ViewDeck").GetComponentInChildren<TMPro.TextMeshProUGUI>().color;
                RuiCheck("리롤 활성 글자 복원","덱과 같은 흰색",enabledInk.ToString(),enabledInk==Color.white&&enabledInk==deckInk&&enabledInk.a>disabledInk.a);
                var meta=RuiFind(RuiFind(root,"Reward0").gameObject,"Meta").GetComponent<TMPro.TextMeshProUGUI>();
                RuiCheck("보상 메타 링크","링크 유지·밑줄 없음",meta.text,meta.text.Contains("<link=")&&!meta.text.Contains("<u>"));
                yield return CaptureStill("redesign_unselected_tickets2");
                for(int i=0;i<3;i++) { RuiClick(RuiFind(root,"Reward"+i));yield return WaitUnscaled(.25f);yield return CaptureStill("redesign_selected_t"+samples[i].tier); }
                RuiClick(RuiFind(root,"ViewDeck"));yield return WaitUnscaled(.25f);
                RuiCheck("덱 보기 파티 창","Codex 열림",ui.CodexForVerification.IsOpen.ToString(),ui.CodexForVerification.IsOpen);
                yield return CaptureStill("redesign_deck_open");ui.ToggleCodex();yield return WaitUnscaled(.25f);
                RuiCheck("덱 닫기 선택 보존","Reward2 선택·확정 활성",RuiText(RuiFind(root,"ConfirmReward"),"Label"),RuiFind(RuiFind(root,"Reward2").gameObject,"Selected")!=null&&RuiFind(root,"ConfirmReward").GetComponent<Button>().interactable);
                yield return CaptureStill("redesign_deck_return");
                                ui.ShowRewardPanel(samples.Concat(samples).ToList());yield return WaitUnscaled(.8f);
                RuiCheck("여섯 장 처음 표시","1–3 / 6·좌 비활성·우 활성",RuiText(root.transform,"RewardPosition"),RuiText(root.transform,"RewardPosition")=="1–3 / 6"&&!RuiFind(root,"PreviousRewards").GetComponent<Button>().interactable&&RuiFind(root,"NextRewards").GetComponent<Button>().interactable);
                yield return CaptureStill("redesign_six_first");
                RuiClick(RuiFind(root,"NextRewards"));yield return WaitUnscaled(.25f);
                RuiCheck("여섯 장 우측 버튼","4–6 / 6",RuiText(root.transform,"RewardPosition"),RuiText(root.transform,"RewardPosition")=="4–6 / 6");
                RuiClick(RuiFind(root,"PreviousRewards"));yield return WaitUnscaled(.25f);
                RuiClick(RuiFind(root,"Reward0"));
                var priorKeyboard=Keyboard.current;bool priorEnabled=priorKeyboard!=null&&priorKeyboard.enabled;
                var keyboard=InputSystem.AddDevice<Keyboard>("RewardNavigationVerification");
                try
                {
                    if(priorEnabled)InputSystem.DisableDevice(priorKeyboard);
                    for(int i=0;i<5;i++)
                    {
                        InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.RightArrow));yield return null;yield return null;
                        InputSystem.QueueStateEvent(keyboard,new KeyboardState());yield return null;yield return null;
                    }
                                        var last=RuiFind(root,"Reward5");var viewport=RuiFind(root,"RewardCards");
                    RuiCheck("여섯 장 끝 표시","4–6 / 6·우 비활성",RuiText(root.transform,"RewardPosition"),RuiText(root.transform,"RewardPosition")=="4–6 / 6"&&!RuiFind(root,"NextRewards").GetComponent<Button>().interactable);
                    RuiCheck("보상 여섯 장 키보드 탐색","6번째 선택·뷰포트 안",RuiText(last,"Name"),RuiFind(last.gameObject,"Selected")!=null&&RuiInside(RuiRect(viewport),RuiRect(last)));
                    yield return CaptureStill("redesign_six_keyboard_last");
                }
                finally { InputSystem.RemoveDevice(keyboard);if(priorKeyboard!=null&&priorKeyboard.added){if(priorEnabled)InputSystem.EnableDevice(priorKeyboard);priorKeyboard.MakeCurrent();} }
                var longReward=RewardManager.BuildCodeReward(RewardCodeCatalog.Find(618));
                longReward.description=string.Join("\n",Enumerable.Repeat("효과가 길어도 끝까지 읽을 수 있어야 합니다.",30))+"\n설명 마지막 확인";
                ui.ShowRewardPanel(new List<RewardDef>{samples[0],longReward,samples[2]});yield return WaitUnscaled(.8f);
                var scroll=RuiFind(root,"Reward1").GetComponentsInChildren<ScrollRect>().First();scroll.verticalNormalizedPosition=0;
                yield return WaitUnscaled(.2f);yield return CaptureStill("redesign_long_bottom_settled");
                var upper=RewardManager.BuildCodeReward(RewardCodeCatalog.Find(726));
                samples=new List<RewardDef>{upper,samples[0],samples[1]};ui.ShowRewardPanel(samples);yield return WaitUnscaled(.8f);
                RuiClick(RuiFind(root,"Reward0"));RuiClick(RuiFind(root,"ConfirmReward"));yield return WaitUnscaled(.3f);
                int owned=party.Sum(u=>u.OwnedRewardCodeIds.Count());
                foreach(var target in new[]{party[2],party[0],party[1]})
                {
                    RuiClick(RuiTargetCard(root,target));yield return WaitUnscaled(.25f);
                    RuiCheck("수신 선택은 미리보기 "+target.UnitName,"미지급·골드 불변·확정 활성",RuiText(RuiTargetCard(root,target),"Preview"),owned==party.Sum(u=>u.OwnedRewardCodeIds.Count())&&game.inventoryManager.Gold==gold&&RuiFind(root,"ConfirmTarget").GetComponent<Button>().interactable);
                    yield return CaptureStill(target==party[0]?"redesign_receive_storage7":target==party[1]?"redesign_receive_lower_replace":"redesign_receive_empty");
                }
                RuiCheck("수신 배경 재사용","화면 안에서 재촬영 없음",background.CaptureSerial.ToString(),background.CaptureSerial==backgroundSerial);
                // UI 추가 구매 fixture: 지급 경로는 실제 버튼을 통과하고, 전투로 획득하는 구매 자격만 고정한다.
                typeof(RewardManager).GetField("_royalSelection",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(game.rewardManager,true);
                RuiClick(RuiFind(root,"ConfirmTarget"));yield return WaitUnscaled(.3f);
                RuiCheck("장착 확정 하위 보관","726 활성·629 보관·무료",string.Join(",",party[1].RewardCodeIds),party[1].RewardCodeIds.Contains(726)&&party[1].StoredRewardCodeIds.Contains(629)&&game.inventoryManager.Gold==gold);
                RuiClick(RuiFind(root,"Reward1"));yield return WaitUnscaled(.25f);yield return CaptureStill("redesign_royal_purchase");
                RuiCheck("왕실 거래 정보","확정 가격·버튼 위 보유골드",RuiText(root.transform,"SelectionHint"),RuiText(RuiFind(root,"ConfirmReward"),"Label").Contains("추가 구매")&&RuiText(root.transform,"SelectionHint").Contains("보유"));
                game.rewardManager.ResetRewardSelection();ui.HideRewardPanel();
                yield return null;
                RuiCheck("닫은 뒤 흐림 RT 해제","소유 RT 0",Resources.FindObjectsOfTypeAll<RenderTexture>().Count(t=>t.name=="RewardBackdropSnapshot").ToString(),
                    background.Snapshot==null&&!Resources.FindObjectsOfTypeAll<RenderTexture>().Any(t=>t.name=="RewardBackdropSnapshot"));
                ui.ShowRewardPanel(samples);yield return null;
                RuiCheck("다시 열 때 새 스냅샷","촬영 번호 증가·RT 존재",background.CaptureSerial.ToString(),background.CaptureSerial==backgroundSerial+1&&background.Snapshot!=null);
                ui.HideRewardPanel();yield return null;
                Managers.UI.Screens.RewardBackdrop.ForceShaderUnavailable=true;
                ui.ShowRewardPanel(samples);yield return WaitUnscaled(.8f);
                RuiCheck("흐림 셰이더 대체 경로","RT 없음·불투명 그라데이션",RuiFind(root,"Backdrop").GetComponent<Image>().color.ToString(),
                    background.Snapshot==null&&!RuiFind(root,"BlurredBattlefield").GetComponent<RawImage>().enabled&&RuiFind(root,"Backdrop").GetComponent<Image>().sprite!=null);
                yield return CaptureStill("redesign_blur_shader_fallback");
                ui.HideRewardPanel();yield return null;
                // 같은 Play·같은 데이터로 3차 불투명 배경과 흐림 배경을 번갈아 측정한다.
                // 캡처 인코딩·객체 목록 조사는 프레임 측정 구간 밖에서만 수행한다.
                for(int run=0;run<3;run++)for(int mode=0;mode<2;mode++)
                {
                    Managers.UI.Screens.RewardBackdrop.ForceShaderUnavailable=mode==0;
                    var opening=System.Diagnostics.Stopwatch.StartNew();
                    ui.ShowRewardPanel(samples);
                    double showMs=opening.Elapsed.TotalMilliseconds;
                    double captureMs=background.CaptureMilliseconds;
                    yield return null;
                    float openingFrameMs=Time.unscaledDeltaTime*1000f;
                    yield return WaitUnscaled(.2f);
                    var frameMs=new List<float>(120);
                    for(int frame=0;frame<120;frame++){yield return null;frameMs.Add(Time.unscaledDeltaTime*1000f);}
                    frameMs.Sort();
                    RuiCheck("배경 프레임 계측 "+run+"/"+(mode==0?"r3":"r4"),"Editor 동일 조건 120프레임",
                        $"showMs={showMs:F3}; captureCpuMs={captureMs:F3}; openingFrameMs={openingFrameMs:F3}; meanMs={frameMs.Average():F3}; medianMs={frameMs[60]:F3}; p95Ms={frameMs[113]:F3}; focused={Application.isFocused}",
                        frameMs.Count==120&&frameMs.All(v=>!float.IsNaN(v)&&v>0));
                    ui.HideRewardPanel();yield return null;
                }
                RuiCheck("반복 개폐 소유 텍스처 해제","소유 RT/Material 0",
                    Resources.FindObjectsOfTypeAll<RenderTexture>().Count(t=>t.name=="RewardBackdropSnapshot").ToString(),
                    !Resources.FindObjectsOfTypeAll<RenderTexture>().Any(t=>t.name=="RewardBackdropSnapshot")&&!Resources.FindObjectsOfTypeAll<Material>().Any(t=>t.name=="RewardBackdropBlur"||t.name=="RewardBackdropScrim"));
            }
            finally
            {
                Managers.UI.Screens.RewardBackdrop.ForceShaderUnavailable=false;
                ui.HideRewardPanel();game.rewardManager.ResetRewardSelection();
                foreach(var unit in party)unit.RestoreRunState(originals[unit]);
                game.inventoryManager.RestoreGold(originalGold);game.inventoryManager.rerollTicketCount=tickets;game.gameState=state;
            }
            RuiFinish();
        }

        private IEnumerator ScenarioUIOverhaulMenu(VerifyScenarioRequest config)
        {
            GameManager.Instance?.DebugResetBattle();
            GameManager.LoadMainMenuScene();
            yield return WaitUnscaled(0.7f);
            RuiCheck("메뉴 저장 차단", "전장 없는 메뉴에서 저장 불가", "CanSaveNow", RunManager.Instance?.CanSaveNow != true);
            RunManager.Instance?.SaveCurrentRun();
            RuiFinish();
            Image lobbyArt = GameObject.Find("LobbyCharacter")?.GetComponent<Image>();
            RuiCheck("로비 원화 표시 방식", "Simple / 비율 유지", lobbyArt?.type.ToString(),
                lobbyArt != null && lobbyArt.type == Image.Type.Simple && lobbyArt.preserveAspect);
            Vector3 artScale = lobbyArt != null ? lobbyArt.transform.lossyScale : Vector3.zero;
            RuiCheck("로비 원화 축 배율", "가로/세로 동일", artScale.ToString(),
                lobbyArt != null && Mathf.Approximately(artScale.x, artScale.y));
            Canvas.ForceUpdateCanvases();
            var lobby = GameObject.Find("MainMenuBrightCanvas");
            bool overflowing = lobby.GetComponentsInChildren<TMPro.TextMeshProUGUI>()
                .Any(t => t.isTextOverflowing);
            RuiCheck("로비 텍스트 수용", "넘치는 제목/설명 없음", string.Join(" | ",lobby.GetComponentsInChildren<TMPro.TextMeshProUGUI>().Where(t=>t.isTextOverflowing).Select(t=>t.name+":"+t.text+"/"+t.rectTransform.rect.size)), !overflowing);
            yield return CaptureStill("overhaul_main_menu");
            Managers.UI.SettingsUI settings = FindAnyObjectByType<Managers.UI.SettingsUI>();
            settings?.Open(); yield return WaitUnscaled(0.3f); yield return CaptureStill("overhaul_settings"); settings?.Close();
            float menuScale=Time.timeScale;
            RuiClick(GameObject.Find("MainMenuBrightCanvas")?.GetComponentsInChildren<Button>().FirstOrDefault(b=>b.name=="Wiki")?.transform);
            yield return WaitUnscaled(.2f);
            RuiCheck("로비 자료실 직접 진입", "자료실 활성 / 시간0", GameObject.Find("WikiScreen")?.activeInHierarchy.ToString(), GameObject.Find("WikiScreen")!=null && Time.timeScale==0f);
            yield return CaptureStill("overhaul_main_menu_guide");
            bool closed=Managers.UI.Screens.ModalScreen.TryEscapeTop();
            yield return WaitUnscaled(.1f);
            RuiCheck("로비 자료실 닫기 복원", "닫기 / 이전 시간", Time.timeScale.ToString(), closed && Mathf.Approximately(Time.timeScale,menuScale));
            // 사용자 저장은 DebugMode의 메모리 저장소로 격리된다. 빈 여정 로비도 실제 씬으로 검수한다.
            if (DebugMode.SessionActive)
            {
                RunSaveData saved = SaveSystem.HasSave() ? SaveSystem.LoadRun() : null;
                SaveSystem.DeleteSave();
                GameManager.LoadMainMenuScene();
                yield return WaitUnscaled(.7f);
                var buttons = GameObject.Find("MainMenuBrightCanvas").GetComponentsInChildren<Button>();
                Button resume = buttons.FirstOrDefault(b => b.name == "Continue");
                Button start = buttons.FirstOrDefault(b => b.name == "NewRun");
                RuiCheck("빈 로비 이어하기", "비활성", resume?.interactable.ToString(), resume != null && !resume.interactable);
                RuiCheck("빈 로비 새 여정", "주 행동 활성", start?.interactable.ToString(), start != null && start.interactable);
                yield return CaptureStill("overhaul_main_menu_empty");
                RuiClick(start?.transform);
                yield return WaitUnscaled(.8f);
                RuiCheck("로비 새 여정 실제 진입", "Game / 편성", SceneManager.GetActiveScene().name,
                    SceneManager.GetActiveScene().name == "Game" && GameObject.Find("CharacterSelectCanvas") != null);
                // 로스터 최초 생성 비용은 실시간 대기 안에 들어간다. 존재만으로 alpha0 창을 승인하지 않는다.
                yield return null; yield return null;
                float visibleDeadline = Time.realtimeSinceStartup + 3f;
                CanvasGroup selectGroup = GameObject.Find("CharacterSelectCanvas")?.GetComponentInChildren<CanvasGroup>();
                while (selectGroup != null && selectGroup.alpha < .99f && Time.realtimeSinceStartup < visibleDeadline) yield return null;
                RuiCheck("첫 편성 화면 실제 표시", "alpha0.99 이상", selectGroup?.alpha.ToString("F2"), selectGroup != null && selectGroup.alpha >= .99f);
                yield return CaptureStill("root_first_character_selection");
                // 실제 새 여정은 편성 대기로 끝난다. 다음 시나리오가 이전 파티 캐시를 재사용하면
                // 편성을 확인하지 않은 빈 런에서 전투하여 결과 검사가 잘못 실패한다.
                _activeLineup = null;
                if (saved != null) SaveSystem.SaveRun(saved);
            }
            RuiFinish();
        }
    }
}
#endif
