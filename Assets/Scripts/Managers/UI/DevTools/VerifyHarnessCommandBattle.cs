#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Linq;
using BaseClasses;
using Combat;
using Core;
using Effects.Buffs;
using Entities;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        // 단계4의 실제 3명 적중 검사도 같은 고정 표적을 쓴다. 테마 편성/게임 데이터와 독립한다.
        private IEnumerator CommandPrepareScene(VerifyScenarioRequest config, Action<bool> wasEnabled)
        {
            yield return YvPrepareScene(config, wasEnabled);
            int[] ids = config.vfxEnemyIds?.Length > 0 ? config.vfxEnemyIds : new[] { 11062, 11062, 11062 };
            if (ids.Length != 3) throw new InvalidOperationException("명령 검증 표적은 정확히 3체가 필요하다.");
            GridManager.Instance.ClearActiveEnemies();
            for (int i = 0; i < ids.Length; i++)
            {
                Unit enemy = GridManager.Instance.SpawnUnit(1, i + 1, true, ids[i], playEntry: false);
                if (enemy == null) throw new InvalidOperationException($"명령 검증 표적 생성 실패: {ids[i]}");
                YvBoostEnemy(enemy);
                enemy.ClearUltimateResource();
                enemy.CastPassiveCode();
            }
            yield return WaitUnscaled(.3f);
            if (!Application.isBatchMode && !config.vfxMechanicsOnly)
            {
                var scheduler = GameManager.Instance.ActionScheduler;
                bool manual = scheduler.DebugManualCommandInput, automatic = CommandBattle.ForceAutomatic;
                try
                {
                    scheduler.DebugManualCommandInput = true; CommandBattle.ForceAutomatic = false;
                    CommandBeginRound();
                    var owner = AliveAllies().First();
                    scheduler.AdvanceAction(owner, 1);
                    yield return CommandTickUntil(() => scheduler.IsWaitingForCommand && scheduler.CommandOwner == owner, "패널 입력 준비");
                    yield return null;
                    var hud = FindAnyObjectByType<HUD.BattleHud>();
                    hud?.CommandPanelForVerification?.Tick(true);
                    Canvas.ForceUpdateCanvases();
                    hud?.CommandPanelForVerification?.LateTick();
                    YvCheck("명령 패널 캡처 상태", "입력 대기·패널 표시", CommandObserved(scheduler.IsWaitingForCommand),
                        scheduler.IsWaitingForCommand && GameObject.Find("CommandPanel") != null);
                    CommandCapturePanel(_currentScenario + "_" + config.lineup);
                }
                finally
                { scheduler.EndRound(); scheduler.DebugManualCommandInput = manual; CommandBattle.ForceAutomatic = automatic; }
            }
        }

        // A1Capture와 같은 직접 렌더. Game 뷰 포커스와 EndOfFrame을 요구하지 않는다.
        private void CommandCapturePanel(string tag)
        {
            if (Application.isBatchMode) return;
            var camera = Camera.main;
            if (camera == null) throw new InvalidOperationException("명령 패널 캡처용 전투 카메라가 없다.");
            var overlays = FindObjectsByType<Canvas>(FindObjectsSortMode.None)
                .Where(c => c.enabled && c.renderMode == RenderMode.ScreenSpaceOverlay).ToArray();
            var cameras = overlays.Select(c => c.worldCamera).ToArray();
            var distances = overlays.Select(c => c.planeDistance).ToArray();
            var prior = camera.targetTexture; var active = RenderTexture.active;
            int width = Screen.width, height = Screen.height;
            var rt = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                if(!tag.StartsWith("v12_"))Managers.UI.Core.UITooltip.HideAny();
                camera.targetTexture = rt;
                for (int i = 0; i < overlays.Length; i++)
                { overlays[i].renderMode = RenderMode.ScreenSpaceCamera; overlays[i].worldCamera = camera; overlays[i].planeDistance = 10; }
                Canvas.ForceUpdateCanvases();
                // 바뀐 Canvas의 투영 크기와 정렬로 배치하고 같은 조건을 다시 검사한다.
                FindAnyObjectByType<HUD.BattleHud>()?.CommandPanelForVerification?.DebugRefreshMarkerPlacement();
                Canvas.ForceUpdateCanvases();
                // Overlay를 카메라 Canvas로 전환한 실제 촬영 정렬도 확인한다. 평상시 검사와 함께 유지한다.
                if(tag.EndsWith("_targeting")) {
                    var panel=FindAnyObjectByType<HUD.BattleHud>()?.CommandPanelForVerification;
                    string actual="대상 표지 패널 없음";
                    bool uncovered=panel!=null && panel.DebugMarkersUncovered(out actual,camera);
                    YvCheck("UI 캡처 대상 표지 가림", "모든 후보 표지 위의 UI Graphic / 월드 Renderer 0개, 표지-원화/속성 배지 교집합 각각 0px²",actual,uncovered);
                    string associationActual="대상 표지 패널 없음";
                    bool association=panel!=null && panel.DebugMarkerAssociation(out associationActual,camera);
                    string emphasisActual="대상 패널 없음",glyphActual="대상 패널 없음";
                    bool emphasis=panel!=null && panel.DebugTargetEmphasis(out emphasisActual,camera);
                    bool glyphFloor=panel!=null && panel.DebugTargetGlyphFloor(out glyphActual);
                    YvCheck("UI 캡처 선택 대상 강조", "Stage 발밑 중심 오차≤0.25px·두께≥4px·원화 뒤 / Card 금색 초상 칸 테두리·발광 / HP판 겹침0px²",emphasisActual,emphasis);
                    YvCheck("UI 캡처 이름표 글자 하한", "실제 표지 글리프 높이≥12px·TMP 최소18pt(별도 단위)·같은 이름은 번호 한 줄과 >125%",glyphActual,glyphFloor);
                    string cancelActual="대상 패널 없음";
                    bool cancelReadable=panel!=null && panel.DebugCancelReadability(out cancelActual);
                    YvCheck("UI 캡처 취소 버튼 가독", "취소 (Esc) 전체 한 줄·글리프≥12px·최소18pt·잘림 없음·기존 둥근 버튼·패널 테두리 최소 간격≥8px×화면높이/720",cancelActual,cancelReadable);
                    YvCheck("UI 캡처 대상 소속", "모든 이름표 HP판 아래 중앙·상대 위치 오차≤0.25px / 연결 꼬리 / 선택 본체만 링 / 번호 또는 이름 전부 표시·헤더 전체 대상명 넘침 없음",associationActual,association);
                }
                camera.Render(); RenderTexture.active = rt;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
                Capture(tag, keepTooltip:tag.StartsWith("v12_"), renderedPixels: pixels);
            }
            finally
            {
                camera.targetTexture = prior; RenderTexture.active = active;
                for (int i = 0; i < overlays.Length; i++)
                { overlays[i].renderMode = RenderMode.ScreenSpaceOverlay; overlays[i].worldCamera = cameras[i]; overlays[i].planeDistance = distances[i]; }
                Canvas.ForceUpdateCanvases();
                FindAnyObjectByType<HUD.BattleHud>()?.CommandPanelForVerification?.DebugRefreshMarkerPlacement();
                Canvas.ForceUpdateCanvases(); Destroy(pixels); RenderTexture.ReleaseTemporary(rt);
            }
        }

        // 수동 명령 검사는 자동 정책을 의도적으로 우회한다. 고유 특성은 검사 대상이므로 복구한다.
        private void CommandQuietWithTraits()
        {
            TmQuiet();
            foreach (var unit in AliveAllies()) unit.CastPassiveCode();
        }

        private string CommandObserved(bool pass, string actual = "")
        {
            if (pass) return string.IsNullOrEmpty(actual) ? "True" : actual;
            var s = GameManager.Instance.ActionScheduler;
            return actual + $" | waiting={s.IsWaitingForCommand} owner={s.CommandOwner?.ID} executing={s.ExecutingUnit?.ID} action={s.CurrentActionId} count={s.ActionCount} presenting={s.IsPresenting} auto={s.UsesAutomaticCommands} suite={DebugMode.SuiteRunning} forced={CommandBattle.ForceAutomatic} manual={s.DebugManualCommandInput} queuedPriority={s.DebugQueuedCount(ActionScheduler.ActionKind.PriorityAdditional)} | " +
                string.Join("; ", AliveAllies().Concat(AliveEnemies()).Select(u =>
                    $"id={u.ID} field={u.IsOnField} cast={u.isCasting} hp={u.HpCurr}/{u.HpMax} mana={u.ManaCurr}/{u.ManaMax} slots={u.SpellSlotsRemaining}/{u.SpellSlotsMax} shield={u.ShieldCurr} priority={u.Priority} atk={u.StatValue(BaseEnums.StatType.Attack)} baseAtk={u.Stats.LeveledBase(BaseEnums.StatType.Attack)} sp={u.SpAtkCurr} baseSp={u.Stats.LeveledBase(BaseEnums.StatType.SpecialAttack)} def={u.DefCurr} crystal={u.GetCombatResource(Codes.Command.CommandTrait.Crystals)} warmth={u.GetCombatResource(Codes.Command.CommandTrait.Warmth)} statuses=[" +
                    string.Join(",",u.GetAllStatuses().Select(st=>$"{st.Key}:{st.Duration}/{st.ElapsedTurns}")) + "]"));
        }

        // 특성을 유지한 검증 시계 재개에서 행동ID를 재사용하지 않는다.
        private void CommandBeginRound()
        {
            var s = GameManager.Instance.ActionScheduler;
            _cfActionIdSequence = Mathf.Max(_cfActionIdSequence, (int)CfActionIdField.GetValue(s));
            s.EndRound(); s.BeginRound();
            CfActionIdField.SetValue(s, _cfActionIdSequence);
        }

        private IEnumerator CommandTickUntil(Func<bool> done, string label)
        {
            float deadline = Time.realtimeSinceStartup + 20f;
            while (!done() && Time.realtimeSinceStartup < deadline)
            { GameManager.Instance.ActionScheduler.Tick(Time.deltaTime); yield return null; }
            YvCheck("명령 " + label, "제한 시간 내 완료", CommandObserved(done(), done().ToString()), done());
        }

        private IEnumerator ScenarioCommandBattle(VerifyScenarioRequest config)
        {
            _yvFailures.Clear(); bool wasEnabled = true;
            yield return CommandPrepareScene(config, v => wasEnabled = v);
            var game = GameManager.Instance; var scheduler = game.ActionScheduler;
            var surtr = AliveAllies().FirstOrDefault(u => u.ID == 81);
            var sabah = AliveAllies().FirstOrDefault(u => u.ID == 3);
            var legacy = AliveAllies().FirstOrDefault(u => u.ID != 81 && u.ID != 3);
            if (surtr == null || sabah == null || legacy == null || AliveEnemies().Count < 3)
            { FailCurrent("party5_command_battle 편성과 적 3체 이상이 필요하다."); yield break; }
            bool forced = CommandBattle.ForceAutomatic;
            bool savedManual = scheduler.DebugManualCommandInput;
            bool savedAuto = SettingsManager.Instance?.AutoBattle == true;
            var savedItems = game.inventoryManager.ItemIdsInHand.ToList();
            bool savedRestUsed = game.RestUsedThisPreparation;
            int savedRests = game.ShortRestCharges, savedPurchases = game.ShopPurchaseCount;
            var snapshot = new UnitSaveData { currentHP = surtr.HpCurr, ultimateResource = surtr.ManaCurr };
            surtr.WriteRunState(snapshot);
            void Check(string label, bool pass, string actual = "") => YvCheck("명령 " + label, "명령형 전투 계약", CommandObserved(pass, actual), pass);
            void Open(Unit unit)
            {
                scheduler.EndRound(); scheduler.BeginRound(); scheduler.AdvanceAction(unit, 1);
                scheduler.Tick(.01f);
            }
            IEnumerator Run(Unit unit, CommandActionData action)
            {
                Open(unit);
                Check(action.name + " 명령 제출", scheduler.SubmitCommand(action, unit.CommandCandidates(action).FirstOrDefault()));
                yield return CommandTickUntil(() => scheduler.ActionCount > 0 && !scheduler.IsPresenting, action.name + " 해결");
            }
            try
            {
                TmQuiet();
                Check("하네스 강제 자동", DebugMode.SuiteRunning && CommandBattle.Automatic && scheduler.UsesAutomaticCommands,
                    $"suite={DebugMode.SuiteRunning} automatic={CommandBattle.Automatic} schedulerAutomatic={scheduler.UsesAutomaticCommands} manual={scheduler.DebugManualCommandInput}");
                if (SettingsManager.Instance != null)
                {
                    SettingsManager.Instance.AutoBattle = !savedAuto;
                    Check("자동 설정 토글·하네스 자동 유지", SettingsManager.Instance.AutoBattle != savedAuto && CommandBattle.Automatic && scheduler.UsesAutomaticCommands);
                    SettingsManager.Instance.AutoBattle = savedAuto;
                }
                Check("기존 유닛 Free 하나", legacy.CommandActions.Count == 1 && legacy.CommandActions[0].cost == CommandCost.Free);
                Check("보관 특성 해제", !surtr.ActivePassiveCodes.Any(c => c.CatalogId == 281) && !sabah.ActivePassiveCodes.Any(c => c.CatalogId == 203));
                scheduler.DebugManualCommandInput = true;
                Open(surtr);
                Check("아군 본체 대기", scheduler.CommandOwner == surtr && scheduler.IsWaitingForCommand);
                Check("대기 차례 행동서열", scheduler.ForecastOrderCached(3).FirstOrDefault()?.Unit == surtr);
                float av = scheduler.CombatActionValueElapsed;
                int turns = scheduler.TurnsTaken;
                for(int i=0;i<120;i++) scheduler.Tick(1);
                Check("입력 대기 AV·턴 정지", scheduler.CombatActionValueElapsed == av && scheduler.TurnsTaken == turns && scheduler.ActionCount == 0);
                scheduler.Tick(0);
                Check("일시정지 대기 유지", scheduler.CommandOwner == surtr);

                surtr.FillUltimateResource();
                Check("대기 중 초월기 예약", scheduler.RequestUltimate(surtr));
                Check("초월기 중복 거부", !scheduler.RequestUltimate(surtr));
                yield return CommandTickUntil(() => scheduler.ActionCount == 1 && !scheduler.IsPresenting, "대기 중 초월기 종료");
                Check("초월기 0·원래 차례 대기", surtr.ManaCurr == 0 && scheduler.CommandOwner == surtr && scheduler.TurnsTaken == turns && scheduler.CombatActionValueElapsed == av);

                int priority = surtr.Priority;
                yield return Run(surtr, surtr.CommandData(30082));
                var wall = surtr.GetAllStatuses().FirstOrDefault(s => s.Key == "command.surtr.wall");
                Check("수르트 도발·경감 2턴", wall?.Duration == 2 && surtr.Priority == Mathf.Clamp(priority + surtr.CommandData(30082).priority, -3, 3) &&
                    wall.Effects.Sum(e => e.EffectObject.TargetPriorityAdditiveModifier(surtr)) == surtr.CommandData(30082).priority &&
                    wall.Effects.Any(e => e.EffectObject is ReceivingDamageMultiplierEffect),
                    $"duration={wall?.Duration} priority={surtr.Priority} before={priority} additive={wall?.Effects.Sum(e=>e.EffectObject.TargetPriorityAdditiveModifier(surtr))} expectedAdditive={surtr.CommandData(30082).priority} effects={string.Join(",", wall?.Effects.Select(e=>e.EffectObject.GetType().Name) ?? Enumerable.Empty<string>())}");
                wall?.OnOwnerTurn();
                Check("장벽 1턴 경계", wall?.ElapsedTurns == 1 && !wall.IsExpired());
                surtr.RemoveStatusByKey("command.surtr.wall");
                surtr.ModifyHp(surtr.HpMax / 2);
                int beforeHp = surtr.HpCurr;
                surtr.RecoverCommandCharges(true);
                yield return Run(surtr, surtr.CommandData(30083));
                Check("수르트 회복·충전 차감", surtr.HpCurr == beforeHp + Mathf.RoundToInt(surtr.HpMax * .25f) &&
                    surtr.CommandCharges(surtr.CommandData(30083)) == 0);
                Check("충전 부족 비활성", !surtr.CanUseCommand(surtr.CommandData(30083), out string chargeReason) && chargeReason == "충전 없음");
                var saved = new UnitSaveData { currentHP = surtr.HpCurr };
                surtr.WriteRunState(saved);
                var json = JsonUtility.ToJson(saved);
                surtr.RecoverCommandCharges(true);
                surtr.RestoreRunState(JsonUtility.FromJson<UnitSaveData>(json));
                Check("충전 런 JSON 복원", surtr.CommandCharges(surtr.CommandData(30083)) == 0);
                surtr.RecoverCommandCharges(false);
                Check("짧은 휴식 충전 복원", surtr.CommandCharges(surtr.CommandData(30083)) == 1);
                var restAction = surtr.CommandData(30083);
                restAction.cost = CommandCost.LongRest;
                try
                {
                    yield return Run(surtr, restAction);
                    surtr.RecoverCommandCharges(false);
                    Check("긴 휴식 기술은 짧은 휴식 불변", surtr.CommandCharges(restAction) == 0);
                    surtr.RecoverCommandCharges(true);
                    Check("긴 휴식 충전 복원", surtr.CommandCharges(restAction) == 1);
                }
                finally { restAction.cost = CommandCost.ShortRest; }
                surtr.RestoreRunState(new UnitSaveData { currentHP = surtr.HpMax });
                Check("기존 저장 누락 필드 가득", surtr.CommandCharges(restAction) == 1);
                yield return Run(surtr, restAction);
                surtr.PrepareRoundResources();
                Check("전투 경계 충전 유지·마나 0", surtr.CommandCharges(restAction) == 0 && surtr.ManaCurr == 0);
                scheduler.EndRound(); game.gameState = BaseEnums.GameState.Preparation;
                game.RestorePreparationState(false, 2, 0);
                Check("실제 짧은 휴식 처리", game.TryShortRest() && surtr.CommandCharges(restAction) == 1);
                game.gameState = BaseEnums.GameState.RoundInProgress; game.uiManager?.HidePreparationPhasePanel();
                yield return Run(surtr, restAction);
                restAction.cost = CommandCost.LongRest;
                try
                {
                    scheduler.EndRound(); game.gameState = BaseEnums.GameState.Preparation;
                    game.inventoryManager.AddItem(5003);
                    game.inventoryManager.AddItem(5003);
                    game.RestorePreparationState(false, 0, 0);
                    Check("실제 긴 휴식 처리", game.TryLongRest() && surtr.CommandCharges(restAction) == 1);
                }
                finally { restAction.cost = CommandCost.ShortRest; }
                game.gameState = BaseEnums.GameState.RoundInProgress; game.uiManager?.HidePreparationPhasePanel();

                sabah.ClearUltimateResource();
                Check("스택 부족 비활성", !sabah.CanUseCommand(sabah.CommandData(30004), out _));
                yield return Run(sabah, sabah.CommandData(30003));
                Check("검격1·실제 디버프 특성 최대1", sabah.ManaCurr is >= 1 and <= 2);
                var assassination = sabah.CommandData(30004);
                var selected = sabah.CommandCandidates(assassination).First();
                var targets = sabah.SelectedCommandTargets(assassination, selected);
                Check("암살 선택 대상 포함 최대3", targets.Count == 3 && targets[0] == selected && targets.Distinct().Count() == 3);
                sabah.ClearUltimateResource(); sabah.AddUltimateResource(1);
                yield return Run(sabah, assassination);
                Check("암살 스택 -1·디버프 특성 최대1", sabah.ManaCurr is >= 0 and <= 1);
                sabah.ClearUltimateResource();
                sabah.AddUltimateResource(3);
                Check("심판 전체 후보", sabah.CommandCandidates(sabah.CommandData(30005)).Count == CombatTargets.AliveEnemies(sabah).Count);
                yield return Run(sabah, sabah.CommandData(30005));
                Check("심판 스택 -3·디버프 특성 최대1", sabah.ManaCurr is >= 0 and <= 1);
                Open(surtr); sabah.FillUltimateResource();
                Check("차례 밖 스택 초월기", scheduler.RequestUltimate(sabah));
                yield return CommandTickUntil(() => scheduler.ActionCount == 1 && !scheduler.IsPresenting, "차례 밖 초월기");
                Check("아즈라엘 전부 소비·디버프 특성 최대1·수르트 대기", sabah.ManaCurr is >= 0 and <= 1 && scheduler.CommandOwner == surtr);

                var manaAction = surtr.CommandData(30081);
                var oldCost = manaAction.cost; int oldAmount = manaAction.amount;
                manaAction.cost = CommandCost.Mana; manaAction.amount = 20;
                try
                {
                    surtr.ClearUltimateResource();
                    Check("마나 부족 비활성", !surtr.CanUseCommand(manaAction, out _));
                    surtr.AddUltimateResource(30);
                    yield return Run(surtr, manaAction);
                    Check("마나 행동 차감·자기 충전 없음", surtr.ManaCurr == 10);
                }
                finally { manaAction.cost = oldCost; manaAction.amount = oldAmount; }
                yield return Run(legacy, legacy.CommandActions[0]);
                Check("단일 행동 호환 완료", scheduler.ActionCount == 1);
                scheduler.DebugManualCommandInput = false;
                CommandBattle.ForceAutomatic = true;
                Open(surtr);
                yield return CommandTickUntil(() => scheduler.ActionCount > 0, "자동 입력 진행");
                Check("자동 모드 입력 대기 없음", scheduler.CommandOwner == null);
            }
            finally
            {
                scheduler.EndRound();
                scheduler.DebugManualCommandInput = savedManual;
                CommandBattle.ForceAutomatic = forced;
                if (SettingsManager.Instance != null) SettingsManager.Instance.AutoBattle = savedAuto;
                foreach (Unit unit in AliveAllies().Concat(AliveEnemies())) { unit.StopAllCoroutines(); unit.isCasting = false; }
                surtr.RestoreRunState(snapshot);
                game.inventoryManager.ItemIdsInHand = savedItems;
                game.RestorePreparationState(savedRestUsed, savedRests, savedPurchases);
                game.enabled = wasEnabled;
                game.gameState = BaseEnums.GameState.Preparation;
            }
            OsFinish(wasEnabled);
        }


        private IEnumerator ScenarioFootHudV12(VerifyScenarioRequest config)
        {
            bool wasEnabled=true;yield return YvPrepareScene(config,value=>wasEnabled=value);
            var game=GameManager.Instance;var grid=GridManager.Instance;var scheduler=game.ActionScheduler;
            bool manual=scheduler.DebugManualCommandInput,forced=CommandBattle.ForceAutomatic;
            bool auto=SettingsManager.Instance?.AutoBattle??false;
            try
            {
                scheduler.EndRound();foreach(var u in grid.heroList.Concat(grid.enemyList).ToArray())grid.RetireUnit(u);yield return null;
                int[] ids={81,101,1,3,64};for(int i=0;i<ids.Length;i++)grid.SpawnUnit(i<4?-1:-2,i<4?i+1:2,false,ids[i],playEntry:false);
                for(int i=1;i<=4;i++)grid.SpawnUnit(1,i,true,11062,playEntry:false);
                game.gameState=BaseEnums.GameState.Preparation;grid.RefreshFieldLayout();yield return WaitUnscaled(.6f);
                var panel=FindAnyObjectByType<HUD.BattleHud>().CommandPanelForVerification;
                var oct=grid.heroList.First(u=>u.ID==101);var sei=grid.heroList.First(u=>u.ID==1);
                scheduler.DebugManualCommandInput=true;CommandBattle.ForceAutomatic=false;
                if(SettingsManager.Instance!=null)SettingsManager.Instance.AutoBattle=false;
                oct.AddUltimateResource(oct.UltimateManaRequired);game.gameState=BaseEnums.GameState.RoundInProgress;
                CommandBeginRound();scheduler.AdvanceAction(oct,1);yield return CommandTickUntil(()=>scheduler.CommandOwner==oct,"v12 옥타비아 명령");
                yield return WaitUnscaled(.4f);panel.Tick(true);Canvas.ForceUpdateCanvases();panel.LateTick();
                bool geometry=panel.DebugCompactLayout(out string actual);RecordMechanic("v12_compact_octavia","168×210·112×44·간격5/13·4변 같은 색·0비용 숨김·불가50%·실제 키",actual,geometry);
                bool glass=panel.DebugGlassAlpha(out var glassActual);RecordMechanic("fix2_glass_alpha","normal/ready 패널 바탕 v11 .66/.74 이하",glassActual,glass);
                panel.DebugInteraction("hover");panel.Tick(true);panel.DebugTooltip(0);yield return WaitUnscaled(.15f);CommandCapturePanel("v12_01_octavia_hover");
                bool popupContrast=panel.DebugActionContrast(out var popupActual);RecordMechanic("fix1_tooltip_readability","정보창으로 옮긴 대상/효과 포함 모든 실제 글리프·완전 표시·합성대비≥3:1",popupActual,popupContrast);
                bool tip=Managers.UI.Core.UITooltip.DebugCommandPosition(out var tipActual);RecordMechanic("fix1_tooltip","300폭·버튼 중심/화살표 오차≤0.5px·패널/초상 위8·우상단/집계 교차0",tipActual,tip);
                Managers.UI.Core.UITooltip.HideAny();panel.DebugInteraction("leave");
                panel.DebugKeyDown(KeyCode.Alpha1);yield return WaitUnscaled(.2f);CommandCapturePanel("v12_06_targeting");
                bool fixedLayout=panel.DebugFix1Layout(out var fixActual);RecordMechanic("fix1_target_layout","91높이·행동/초월/취소 교집합0·머리20·취소18pt/12px 유지",fixActual,fixedLayout);
                bool targetContrast=panel.DebugActionContrast(out var targetActual);RecordMechanic("fix2_target_contrast","머리 줄·슬롯·대상 안내·버튼 실제 렌더/밝은 하늘/흰 바닥 대비≥3:1",targetActual,targetContrast);
                RecordMechanic("v12_target_visible","대상 선택 중 행동 창 유지",panel.DebugCommandVisible.ToString(),panel.DebugCommandVisible);
                double fadeStart=Time.realtimeSinceStartupAsDouble;int fadeFrame=Time.frameCount;
                panel.DebugKeyDown(KeyCode.Return);scheduler.Tick(.01f);
                while(panel.DebugCommandVisible&&Time.realtimeSinceStartupAsDouble-fadeStart<2){yield return null;panel.Tick(true);}
                double fadeElapsed=Time.realtimeSinceStartupAsDouble-fadeStart;
                RecordMechanic("fix1_fade_wall","확정→alpha0 벽시계≤0.15s",$"seconds={fadeElapsed:R}; frames={Time.frameCount-fadeFrame}; hidden={!panel.DebugCommandVisible}",!panel.DebugCommandVisible&&fadeElapsed<=.15);
                CommandCapturePanel("v12_07_executing_hidden");
                RecordMechanic("v12_execution_hidden","실행 진입 후0.15초 이내 행동 창 숨김",panel.DebugCommandVisible.ToString(),!panel.DebugCommandVisible);
                CommandBeginRound();scheduler.AdvanceAction(sei,1);yield return CommandTickUntil(()=>scheduler.CommandOwner==sei,"v12 세이 명령");
                sei.ClearUltimateResource();yield return WaitUnscaled(.3f);panel.Tick(true);Canvas.ForceUpdateCanvases();panel.LateTick();CommandCapturePanel("v12_02_unavailable_no_slots");
                geometry=panel.DebugCompactLayout(out actual);RecordMechanic("v12_compact_sei","슬롯 없는 캐릭터·불가 사유·50%",actual,geometry);
                bool blockedContrast=panel.DebugActionContrast(out var blockedActual);RecordMechanic("fix2_blocked_contrast","불가50%·초월 사유 실제 렌더/밝은 하늘/흰 바닥 대비≥3:1",blockedActual,blockedContrast);
                RecordMechanic("v12_next_command_visible","다음 아군 명령 때 재표시",panel.DebugCommandVisible.ToString(),panel.DebugCommandVisible);
                sei.FillUltimateResource();yield return WaitUnscaled(.2f);panel.Tick(true);CommandCapturePanel("v12_03_ultimate_ready");
                bool readyContrast=panel.DebugActionContrast(out var readyActual);RecordMechanic("fix2_ready_contrast","초월 준비 실제 렌더/밝은 하늘/흰 바닥 대비≥3:1",readyActual,readyContrast);
                var enemy=AliveEnemies().First();CommandBeginRound();scheduler.AdvanceAction(enemy,1);scheduler.Tick(.01f);yield return WaitUnscaled(.3f);panel.Tick(true);CommandCapturePanel("v12_08_enemy_hidden");
                RecordMechanic("v12_enemy_hidden","적 차례 행동 창 숨김",panel.DebugCommandVisible.ToString(),!panel.DebugCommandVisible);
                CommandBeginRound();scheduler.AdvanceAction(oct,1);yield return CommandTickUntil(()=>scheduler.CommandOwner==oct,"v12 재표시");yield return WaitUnscaled(.3f);panel.Tick(true);CommandCapturePanel("v12_09_front_portrait");
                bool oldManual=scheduler.DebugManualCommandInput;
                scheduler.DebugManualCommandInput=false;panel.Tick(true);yield return WaitUnscaled(.2f);panel.Tick(true);CommandCapturePanel("v12_auto_hidden");
                RecordMechanic("v12_auto_hidden","자동 전투에서는 실행/적 차례 패널 숨김",panel.DebugCommandVisible.ToString(),!panel.DebugCommandVisible);scheduler.DebugManualCommandInput=oldManual;
                CommandBeginRound();scheduler.AdvanceAction(oct,1);scheduler.DebugManualCommandInput=true;
                yield return CommandTickUntil(()=>scheduler.CommandOwner==oct,"긴 이름");yield return WaitUnscaled(.2f);panel.Tick(true);
                panel.DebugTooltip(2);CommandCapturePanel("v12_long_name_octavia");Managers.UI.Core.UITooltip.HideAny();
                scheduler.EndRound();game.gameState=BaseEnums.GameState.Preparation;
                foreach(var u in grid.heroList.Concat(grid.enemyList).ToArray())grid.RetireUnit(u);yield return null;
                var nameRows=new System.Collections.Generic.List<string>();
                foreach(var data in DataManager.LoadUnitDataList().units) {
                    var u=grid.SpawnUnit(-1,1,false,data.id,playEntry:false);nameRows.Add(panel.DebugMeasureNames(u));grid.RetireUnit(u);
                }
                RecordMechanic("fix1_name_inventory","현행45명 일반/초월 이름 전체 실측·13.5→11.5 후 말줄임",string.Join("\n",nameRows),nameRows.Count==45&&nameRows.All(r=>!r.Contains("unmeasured=True")));
            }
            finally {scheduler.EndRound();scheduler.DebugManualCommandInput=manual;CommandBattle.ForceAutomatic=forced;if(SettingsManager.Instance!=null)SettingsManager.Instance.AutoBattle=auto;game.enabled=wasEnabled;}
        }
        private IEnumerator ScenarioCommandBattleUi(VerifyScenarioRequest config)
        {
            if (config.vfxVariant == "foot_v12")
            { yield return ScenarioFootHudV12(config); yield break; }
            if (config.vfxVariant == "foot_v11")
            { yield return ScenarioFootHudV11(config); yield break; }
            if (config.vfxVariant == "foot_scale")
            { yield return ScenarioFootHudScale(config); yield break; }
            if (config.vfxVariant?.StartsWith("ui_layout_") == true)
            { yield return CommandUiLayoutCapture(config); yield break; }
            _yvFailures.Clear(); bool wasEnabled = true;
            yield return YvPrepareScene(config, value => wasEnabled = value);
            var game = GameManager.Instance; var scheduler = game.ActionScheduler;
            bool manual = scheduler.DebugManualCommandInput;
            try
            {
                var surtr = AliveAllies().FirstOrDefault(u => u.ID == 81);
                if (surtr == null) { FailCurrent("party5_command_battle 편성이 필요하다."); yield break; }
                scheduler.DebugManualCommandInput = true;
                scheduler.BeginRound(); scheduler.AdvanceAction(surtr, 1); scheduler.Tick(.01f);
                yield return WaitUnscaled(.5f);
                Canvas.ForceUpdateCanvases();
                var hud = UnityEngine.Object.FindAnyObjectByType<HUD.BattleHud>();
                hud?.CommandPanelForVerification?.LateTick();
                YvCheck("명령 HUD 영역", "카드·체력·원형 HUD와 명령 영역 비중첩", hud?.CommandPanelForVerification?.LayoutDiagnostics ?? "HUD 없음",
                    hud?.CommandPanelForVerification?.LayoutClear == true);
                var root = GameObject.Find("CommandPanel");
                var labels = root != null ? root.GetComponentsInChildren<TMPro.TextMeshProUGUI>().Select(t => t.text).ToArray() : Array.Empty<string>();
                bool restPresentation=hud.CommandPanelForVerification.DebugRestPresentation(out string restActual);
                YvCheck("명령 HUD 수르트 3행동", "검·장벽·잿불·실제 휴식 아이콘/남은·최대/정보창 비용·효과 일치", string.Join(" / ", labels)+" | "+restActual,
                    labels.Any(t => t.Contains("무스펠의 검")) && labels.Any(t => t.Contains("화염의 장벽")) && labels.Any(t => t.Contains("잿불")) && restPresentation);
                CommandCapturePanel("command_battle_ui");
            }
            finally
            {
                scheduler.EndRound(); scheduler.DebugManualCommandInput = manual;
                game.gameState = BaseEnums.GameState.Preparation; game.enabled = wasEnabled;
            }
            OsFinish(wasEnabled);
        }

        // 기존 Editor 해상도 선택기를 재사용한다. 새 창·포커스·EndOfFrame 없이 실제 Screen 크기를 확인한다.
        private static void CommandUiSelectResolution(int width, int height)
        {
#if UNITY_EDITOR
            var editor = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("Tools.Editor.VerifyHarnessEditor")).FirstOrDefault(t => t != null);
            var selector = editor?.GetNestedType("GameViewResolution", System.Reflection.BindingFlags.NonPublic)
                ?.GetMethod("TrySelect", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (selector == null) throw new InvalidOperationException("기존 Game 뷰 해상도 선택기를 찾지 못했다.");
            object[] args = { width, height, null };
            selector.Invoke(null, args);
            if (args[2] is string warning && !string.IsNullOrEmpty(warning)) throw new InvalidOperationException(warning);
#else
            Screen.SetResolution(width, height, FullScreenMode.Windowed);
#endif
        }

        private static bool CommandUiPointerClick(GameObject expected, out string actual, RectTransform clickArea = null)
        {
            var events = EventSystem.current;
            if (events == null) { actual="EventSystem 없음"; return false; }
            if (expected == null) { actual="대상 버튼 없음 (EventSystem="+events.name+")"; return false; }
            if (events.currentInputModule == null || !events.currentInputModule.isActiveAndEnabled)
            { actual="활성 입력 모듈 없음"; return false; }
            var rect = clickArea != null ? clickArea : (RectTransform)expected.transform;
            var canvas = expected.GetComponentInParent<Canvas>().rootCanvas;
            var pointer = new PointerEventData(events) {
                position=RectTransformUtility.WorldToScreenPoint(canvas.renderMode==RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera,rect.TransformPoint(rect.rect.center)),
                button=PointerEventData.InputButton.Left, pointerId=-1, eligibleForClick=true, clickCount=1,
                clickTime=Time.unscaledTime, useDragThreshold=true
            };
            pointer.pressPosition=pointer.position;
            var hits=new System.Collections.Generic.List<RaycastResult>();
            events.RaycastAll(pointer,hits);
            var hit=hits.FirstOrDefault().gameObject;
            var button=hit!=null ? hit.GetComponentInParent<UnityEngine.UI.Button>() : null;
            actual=$"hit={hit?.name}; button={button?.name}; interactable={button?.IsInteractable()}; module={events.currentInputModule.GetType().Name}; mode={canvas.renderMode}; root={canvas.name}; rect={rect.rect}; point={pointer.position}; graphic={expected.GetComponent<UnityEngine.UI.Image>()?.isActiveAndEnabled}; depth={expected.GetComponent<UnityEngine.UI.Image>()?.depth}; raycastTarget={expected.GetComponent<UnityEngine.UI.Image>()?.raycastTarget}; cull={expected.GetComponent<CanvasRenderer>()?.cull}; raycasters={string.Join(",",UnityEngine.Object.FindObjectsByType<UnityEngine.UI.GraphicRaycaster>().Select(r=>r.name+":"+r.isActiveAndEnabled))}";
            if(button==null || button.gameObject!=expected || !button.IsInteractable()) return false;
            // 설명 영역 검사에서는 부모 버튼으로 우회하여 성공시키지 않는다.
            if(clickArea!=null && hit!=clickArea.gameObject) { actual+="; 설명 본문 미적중"; return false; }
            pointer.pointerCurrentRaycast=pointer.pointerPressRaycast=hits[0];
            ExecuteEvents.ExecuteHierarchy(hit,pointer,ExecuteEvents.pointerEnterHandler);
            var selected=ExecuteEvents.GetEventHandler<ISelectHandler>(hit);
            if(selected!=events.currentSelectedGameObject) events.SetSelectedGameObject(null,pointer);
            var pressed=ExecuteEvents.ExecuteHierarchy(hit,pointer,ExecuteEvents.pointerDownHandler);
            var clicked=ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit);
            pointer.pointerPress=pressed!=null ? pressed : clicked;
            pointer.rawPointerPress=hit;
            pointer.pointerClick=clicked;
            // 실제 입력 모듈처럼 release 시 다시 raycast하고 누를 때 저장한 수신자에 up/click을 보낸다.
            hits.Clear(); events.RaycastAll(pointer,hits);
            var released=hits.FirstOrDefault().gameObject;
            ExecuteEvents.Execute(pointer.pointerPress,pointer,ExecuteEvents.pointerUpHandler);
            bool same=pointer.pointerClick==ExecuteEvents.GetEventHandler<IPointerClickHandler>(released) && pointer.eligibleForClick;
            actual+=$"; down={pointer.pointerPress?.name}; click={clicked?.name}; release={released?.name}; same={same}";
            if(same) ExecuteEvents.Execute(pointer.pointerClick,pointer,ExecuteEvents.pointerClickHandler);
            pointer.eligibleForClick=false; pointer.pointerPress=null; pointer.rawPointerPress=null; pointer.pointerClick=null;
            ExecuteEvents.ExecuteHierarchy(hit,pointer,ExecuteEvents.pointerExitHandler);
            return same && clicked!=null;
        }

        [Serializable] private sealed class CleanResource { public string name; public int value, maximum; }
        [Serializable] private sealed class CleanStatus { public string name, key, category; public int stacks; public bool beneficial; }
        [Serializable] private sealed class CleanUnit
        {
            public int id; public string name, faction, cell;
            public Vector2 foot, crown; public Rect sdBounds;
            public int hp, maxHp, mana, maxMana, ultimateRequired; public bool ultimateReady;
            public CleanResource[] resources; public CleanStatus[] statuses; public string[] attachedElements;
        }
        [Serializable] private sealed class CleanScene
        {
            public string verification = "Codex 자체 확인", coordinateOrigin = "top-left";
            public int width = 1920, height = 1080, frame, sdPixels, sdChangedPixels, sdMaxChannelDelta, restoredChangedPixels;
            public float orthographicSize, ReservedFieldBottom; public Vector3 cameraPosition;
            public string[] hiddenLayers; public bool restored; public CleanUnit[] units;
        }

        // yield 없이 같은 프레임을 세 번 렌더한다. 세 번째 렌더는 SD alpha 영역 측정용이다.
        private void CommandCaptureCleanField()
        {
            if (Screen.width != 1920 || Screen.height != 1080) throw new InvalidOperationException("clean 캡처 해상도 불일치");
            var camera = Camera.main;
            var canvases = FindObjectsByType<Canvas>(FindObjectsSortMode.None);
            var enabled = canvases.Select(c => c.enabled).ToArray();
            var modes = canvases.Select(c => c.renderMode).ToArray();
            var cameras = canvases.Select(c => c.worldCamera).ToArray();
            var distances = canvases.Select(c => c.planeDistance).ToArray();
            var renderers = FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            var rendererEnabled = renderers.Select(r => r.enabled).ToArray();
            var rigs = FindObjectsByType<Entities.View.SdFrameRig>(FindObjectsSortMode.None).Where(r => r.Ready).ToArray();
            var sd = new System.Collections.Generic.HashSet<Renderer>(rigs.Select(r => r.Renderer));
            var prior = camera.targetTexture; var active = RenderTexture.active;
            var clear = camera.clearFlags; var background = camera.backgroundColor;
            var rt = RenderTexture.GetTemporary(1920,1080,24,RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(1920,1080,TextureFormat.RGBA32,false);
            var directory = System.IO.Path.GetFullPath("Logs/FootHudScale20261203/clean");
            System.IO.Directory.CreateDirectory(directory);
            Vector2 Point(Vector3 world) { var p = camera.WorldToScreenPoint(world); return new Vector2(p.x,1080-p.y); }
            Rect BoundsRect(Bounds bounds)
            {
                var points = (from x in new[]{bounds.min.x,bounds.max.x} from y in new[]{bounds.min.y,bounds.max.y}
                              from z in new[]{bounds.min.z,bounds.max.z} select Point(new Vector3(x,y,z))).ToArray();
                return Rect.MinMaxRect(points.Min(p=>p.x),points.Min(p=>p.y),points.Max(p=>p.x),points.Max(p=>p.y));
            }
            var units = GridManager.Instance.heroList.Concat(GridManager.Instance.enemyList).Concat(GridManager.Instance.summonList)
                .Where(u=>u!=null).Distinct().ToArray();
            var record = new CleanScene {
                frame=Time.frameCount, orthographicSize=camera.orthographicSize, cameraPosition=camera.transform.position,
                ReservedFieldBottom=HUD.CommandBattlePanel.ReservedFieldBottom,
                hiddenLayers=new[]{"모든 화면/월드 Canvas (발밑 판·머리 원소 배지·대상 표지 포함)","모든 TMP Renderer (피해/상태 숫자·디버그 문구)"},
                units=units.Select(u=> {
                    var rig=rigs.FirstOrDefault(r=>r.BoundUnit==u);
                    return new CleanUnit { id=u.ID,name=u.UnitName,faction=u.IsEnemy?"enemy":"ally",cell=u.currentCell?.name,
                        foot=u.currentCell!=null?Point(u.currentCell.transform.position):default,
                        crown=rig!=null?Point(rig.CrownWorld):Point(u.transform.position),sdBounds=rig!=null?BoundsRect(rig.Renderer.bounds):default,
                        hp=u.HpCurr,maxHp=u.HpMax,mana=u.ManaCurr,maxMana=u.ManaMax,ultimateRequired=u.UltimateManaRequired,ultimateReady=u.CanCastUltimateCode(),
                        resources=u.CombatResourceIds.Select(id=>new CleanResource{name=id,value=u.GetCombatResource(id),maximum=u.GetCombatResourceMaximum(id)}).ToArray(),
                        statuses=u.GetAllStatuses().GroupBy(s=>s.Key).Select(g=>new CleanStatus{name=g.First().StatusName,key=g.Key,category=g.First().Category.ToString(),beneficial=g.First().IsBeneficial,
                            stacks=g.First().DisplayStackCount>=0?g.First().DisplayStackCount:g.Count()}).ToArray(),
                        attachedElements=u.AttachedElements.Select(e=>e.ToString()).ToArray() };
                }).ToArray()
            };
            Color32[] Render(string filename = null)
            {
                camera.Render(); RenderTexture.active=rt;
                pixels.ReadPixels(new Rect(0,0,1920,1080),0,0);pixels.Apply();
                if(filename!=null) System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory,filename),pixels.EncodeToPNG());
                return pixels.GetPixels32();
            }
            void RestoreVisibility()
            {
                for(int i=0;i<canvases.Length;i++) canvases[i].enabled=enabled[i];
                for(int i=0;i<renderers.Length;i++) renderers[i].enabled=rendererEnabled[i];
            }
            try
            {
                camera.targetTexture=rt;
                for(int i=0;i<canvases.Length;i++) if(modes[i]==RenderMode.ScreenSpaceOverlay) {
                    canvases[i].renderMode=RenderMode.ScreenSpaceCamera;canvases[i].worldCamera=camera;canvases[i].planeDistance=10;
                }
                Canvas.ForceUpdateCanvases();
                var normal=Render("normal.png");
                foreach(var canvas in canvases) canvas.enabled=false;
                foreach(var renderer in renderers) if(renderer.GetComponent<TMPro.TMP_Text>()!=null) renderer.enabled=false;
                var clean=Render("clean_field.png");
                foreach(var renderer in renderers) renderer.enabled=sd.Contains(renderer) && renderer.enabled;
                camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;
                var mask=Render();
                for(int i=0;i<mask.Length;i++) if(mask[i].a>0) {
                    record.sdPixels++;
                    int delta=Math.Max(Math.Abs(normal[i].r-clean[i].r),Math.Max(Math.Abs(normal[i].g-clean[i].g),Math.Abs(normal[i].b-clean[i].b)));
                    if(delta>0) record.sdChangedPixels++;
                    record.sdMaxChannelDelta=Math.Max(record.sdMaxChannelDelta,delta);
                }
                camera.clearFlags=clear;camera.backgroundColor=background;RestoreVisibility();Canvas.ForceUpdateCanvases();
                var restored=Render();
                for(int i=0;i<normal.Length;i++) if(!normal[i].Equals(restored[i])) record.restoredChangedPixels++;
            }
            finally
            {
                RestoreVisibility();camera.clearFlags=clear;camera.backgroundColor=background;
                camera.targetTexture=prior;RenderTexture.active=active;
                for(int i=0;i<canvases.Length;i++) { canvases[i].renderMode=modes[i];canvases[i].worldCamera=cameras[i];canvases[i].planeDistance=distances[i]; }
                Canvas.ForceUpdateCanvases();Destroy(pixels);RenderTexture.ReleaseTemporary(rt);
            }
            record.restored=canvases.Select((c,i)=>c.enabled==enabled[i] && c.renderMode==modes[i] && c.worldCamera==cameras[i] && c.planeDistance==distances[i]).All(v=>v)
                && renderers.Select((r,i)=>r.enabled==rendererEnabled[i]).All(v=>v) && camera.targetTexture==prior && RenderTexture.active==active;
            System.IO.File.WriteAllText(System.IO.Path.Combine(directory,"clean_units.json"),JsonUtility.ToJson(record,true));
            YvCheck("clean 동일 프레임·복원", "1920x1080 / 표시 상태 복원·복원 화면 픽셀차0", $"frame={record.frame}; restored={record.restored}; restoredPixels={record.restoredChangedPixels}; sdPixels={record.sdPixels}; sdChanged={record.sdChangedPixels}",record.restored && record.restoredChangedPixels==0 && record.sdPixels>0);
        }

        private IEnumerator CommandUiLayoutCapture(VerifyScenarioRequest config)
        {
            _yvFailures.Clear(); bool wasEnabled = true;
            yield return YvPrepareScene(config, value => wasEnabled = value);
            var game = GameManager.Instance; var scheduler = game.ActionScheduler; var grid = GridManager.Instance;
            bool manual = scheduler.DebugManualCommandInput, forced = CommandBattle.ForceAutomatic;
            bool auto = SettingsManager.Instance?.AutoBattle ?? false;
            int originalWidth = Screen.width, originalHeight = Screen.height;
            string size = config.vfxVariant.Substring("ui_layout_".Length).Split('_')[0];
            bool cleanCapture = config.vfxVariant.EndsWith("_clean");
            bool artStates = config.vfxVariant.EndsWith("_art1") || cleanCapture;
            var dimensions = size.Split('x');
            int width = int.Parse(dimensions[0]), height = int.Parse(dimensions[1]);
            try
            {
                scheduler.EndRound();
                foreach (var unit in grid.heroList.Concat(grid.enemyList).Where(u=>u!=null).ToArray()) grid.RetireUnit(unit);
                yield return null;
                int[] ids = {81,101,1,3,64};
                for (int i=0;i<ids.Length;i++)
                {
                    var unit = grid.SpawnUnit(i<4 ? -1 : -2, i<4 ? i+1 : 2, false, ids[i], playEntry:false);
                    if(unit==null) throw new InvalidOperationException("UI 검증 아군 생성 실패: " + ids[i]);
                }
                for(int row=1;row<=4;row++)
                    if(grid.SpawnUnit(1,row,true,11062,playEntry:false)==null) throw new InvalidOperationException("UI 검증 적 생성 실패");
                CommandUiSelectResolution(width,height);
                float deadline = Time.realtimeSinceStartup+5;
                while((Screen.width!=width || Screen.height!=height) && Time.realtimeSinceStartup<deadline) yield return null;
                YvCheck("UI Layout 해상도",size,Screen.width+"x"+Screen.height,Screen.width==width && Screen.height==height);
                if(Screen.width!=width || Screen.height!=height) yield break;
                grid.RequestFieldLayoutRefresh();
                yield return WaitUnscaled(1f);
                YvCheck("UI 양 진영4행", "아군5·적4 / 양쪽 ys1~4",
                    string.Join("; ",grid.heroList.Concat(grid.enemyList).Where(u=>u!=null).Select(u=>$"{u.ID}@{u.currentCell?.xPos},{u.currentCell?.yPos}")),
                    grid.heroList.Count(u=>u!=null && u.IsOnField)==5 && grid.enemyList.Count(u=>u!=null && u.IsOnField)==4 &&
                    Enumerable.Range(1,4).All(row=>grid.heroList.Any(u=>u?.currentCell?.yPos==row) && grid.enemyList.Any(u=>u?.currentCell?.yPos==row)));
                var surtr = grid.heroList.First(u=>u.ID==81);
                var octavia = grid.heroList.First(u=>u.ID==101);
                octavia.AddUltimateResource(octavia.UltimateManaRequired);
                var sei = grid.heroList.First(u=>u.ID==1); sei.CastPassiveCode(); sei.FillUltimateResource();
                sei.AddCombatResource(Codes.Command.CommandTrait.Crystals,sei.GetCombatResourceMaximum(Codes.Command.CommandTrait.Crystals));
                scheduler.DebugManualCommandInput=true; CommandBattle.ForceAutomatic=false;
                if(SettingsManager.Instance!=null) SettingsManager.Instance.AutoBattle=false;
                CommandBeginRound(); scheduler.AdvanceAction(surtr,1);
                yield return CommandTickUntil(()=>scheduler.CommandOwner==surtr,"UI 명령 대기");
                var hud = FindAnyObjectByType<HUD.BattleHud>();
                foreach(string state in new[]{"waiting","idle","automatic"})
                {
                    if(state!="waiting") scheduler.EndRound();
                    if(state=="automatic") { scheduler.DebugManualCommandInput=false; CommandBattle.ForceAutomatic=true; }
                    var queueBefore = GameObject.Find("ActionQueue");
                    string alphaBefore = queueBefore != null ? string.Join(",", queueBefore.GetComponentsInChildren<CanvasGroup>()
                        .Where(g=>g.name=="OrderSlot").Select(g=>g.alpha.ToString("F3"))) : "panel hidden";
                    // BeginRound/EndRound 직후의 첫 프레임(alpha 0)을 촬영하지 않는다.
                    // 스케줄러 Tick 없이 실제 HUD Update와 표시 보간만 기다린다.
                    yield return WaitUnscaled(.4f);
                    if(state=="waiting" && hud?.CommandPanelForVerification is {} livePanel) {
                        bool enabled = livePanel.DebugActionInput(true,out string inputActual);
                        YvCheck("UI 명령 대기 입력", "실제 HUD Update 후 사용 가능 행동 interactable=True·input=True",inputActual,enabled);
                    }
                    hud?.CommandPanelForVerification?.Tick(true);
                    Canvas.ForceUpdateCanvases();
                    hud?.CommandPanelForVerification?.LateTick();
                    var queue = GameObject.Find("ActionQueue");
                    int expectedSlots = scheduler.ForecastOrderCached(config.visualMode == "Stage" ? 7 : 6).Count;
                    var slots = queue != null ? queue.GetComponentsInChildren<CanvasGroup>()
                        .Where(g=>g.name=="OrderSlot").ToArray() : Array.Empty<CanvasGroup>();
                    int visibleSlots = slots.Count(g=>g.alpha>=.95f && g.GetComponentsInChildren<UnityEngine.UI.Image>()
                        .Any(image=>image.name=="Portrait" && image.enabled && image.sprite!=null));
                    YvCheck("UI 행동 순서 "+state,"예측 순서만큼 초상 표시 / 빈 예측은 패널 숨김",
                        $"forecast={expectedSlots}; visible={visibleSlots}; panel={queue!=null}; beforeAlpha=[{alphaBefore}]; alpha=[{string.Join(",",slots.Select(g=>g.alpha.ToString("F3")))}]",
                        expectedSlots>0 ? visibleSlots==expectedSlots : queue==null);
                    YvCheck("UI LayoutClear "+state,"카드 Rect·HUD 화면 내 / 명령 영역 교집합 0px²",hud?.CommandPanelForVerification?.LayoutDiagnostics ?? "HUD 없음",
                        hud?.CommandPanelForVerification?.LayoutClear==true);
                    YvCheck("UI 행동 패널 "+state,state=="waiting"?"표시":"숨김",GameObject.Find("CommandPanel")!=null?"표시":"숨김",
                        (GameObject.Find("CommandPanel")!=null)==(state=="waiting"));
                    if(hud?.CommandPanelForVerification is {} autoPanel) {
                        bool rendered = autoPanel.DebugAutomaticRendered(state=="automatic",out string autoActual);
                        YvCheck("UI 자동 상태 "+state,"실제 스케줄러·라벨·스위치 위치 일치",autoActual,rendered);
                    }
                    var octView=octavia.currentCell.Card;
                    var seiView=sei.currentCell.Card;
                    string ultimateText=$"옥타비아 {octavia.ManaCurr}/{octavia.ManaMax} · 필요 {octavia.UltimateManaRequired}; 결정 "+sei.GetCombatResource(Codes.Command.CommandTrait.Crystals);
                    var threshold=octView.GetComponentsInChildren<UnityEngine.UI.Image>(true).FirstOrDefault(i=>i.name=="UltimateManaThreshold");
                    var resource=seiView.GetComponentsInChildren<TMPro.TextMeshPro>(true).First(t=>t.name=="ResourceValue");
                    YvCheck("UI 자원 표시 "+state,"판의 옥타비아 부분 필요량 눈금·세이 결정",ultimateText+"; resource="+resource.text,
                        threshold!=null && threshold.gameObject.activeInHierarchy && Mathf.Abs(threshold.rectTransform.anchoredPosition.x-(148f*octavia.UltimateManaRequired/octavia.ManaMax-1))<.5f &&
                        resource.enabled && resource.text.Contains(sei.GetCombatResource(Codes.Command.CommandTrait.Crystals).ToString()));
                    if(state=="waiting" && hud?.CommandPanelForVerification is {} commandPanel) {
                        bool hierarchy=commandPanel.DebugArtHierarchy(out string hierarchyActual);
                        YvCheck("UI 명령 정보 위계", "초상168×210·패널91/140·버튼112×44·간격5/13·키캡14와실제Bold잉크55~60%·대상/효과정보창·취소별도칸",hierarchyActual,hierarchy);
                        // 실제 상태 + 같은 렌더 경로의 상태별 색·alpha·가시 글리프를 검사한다.
                        bool contrast = commandPanel.DebugActionContrast(out string observed);
                        YvCheck("UI 명령 실제 대비", "모든 표시 줄 ≥3:1 / 가시 글리프 / 판정 사유 기록", observed, contrast);
                        commandPanel.Tick(false);
                        Canvas.ForceUpdateCanvases();
                        bool blockedInput=commandPanel.DebugActionInput(false,out string blockedActual);
                        contrast=commandPanel.DebugActionContrast(out observed);
                        var reasons=GameObject.Find("CommandPanel").GetComponentsInChildren<TMPro.TextMeshProUGUI>()
                            .Where(t=>t.name=="UnavailableReason").ToArray();
                        YvCheck("UI 명령 입력 차단 사유", "모든 행동에 한 줄 사용 불가 사유 / 대비 ≥3:1",blockedActual+" | "+observed,
                            blockedInput && contrast && reasons.Length==surtr.CommandActions.Count && reasons.All(t=>!string.IsNullOrWhiteSpace(t.text) && !t.text.Contains("\n")));
                        foreach(string buttonState in new[]{"active","disabled","selected","targeting"}) {
                            // 차단 검사의 상태를 다음 표시 검사로 흘려 보내지 않는다.
                            commandPanel.Tick(buttonState!="disabled");
                            commandPanel.DebugActionPresentation(buttonState);
                            Canvas.ForceUpdateCanvases();
                            contrast=commandPanel.DebugActionContrast(out observed);
                            YvCheck("UI 명령 대비 "+buttonState,"배경·hover·press 합성 대비 ≥3:1 / 가시 글리프",observed,contrast);
                        }
                        commandPanel.Tick(true);
                        Canvas.ForceUpdateCanvases();
                    }
                    CommandCapturePanel("ui_layout_"+size+"_"+config.visualMode+"_"+state);
                    if(state=="waiting" && artStates && hud?.CommandPanelForVerification is {} interactionPanel) {
                        foreach(string interaction in new[]{"hover","selected","targeting"}) {
                            interactionPanel.DebugInteraction(interaction);
                            if(interaction=="targeting") {
                                // 대기 시간을 주기 전 실제 전환 프레임의 레이아웃과 글리프도 검사한다.
                                interactionPanel.Tick(true); Canvas.ForceUpdateCanvases();
                                bool transitionContrast=interactionPanel.DebugActionContrast(out string transitionActual);
                                bool transitionHierarchy=interactionPanel.DebugArtHierarchy(out string transitionHierarchyActual);
                                YvCheck("UI 대상 선택 전환 프레임 칩", "대비≥3:1·가시 글리프 / 칩 여백차≤1·정렬 유지",
                                    transitionActual+" | "+transitionHierarchyActual,transitionContrast && transitionHierarchy);
                            }
                            yield return WaitUnscaled(.4f);
                            interactionPanel.Tick(true);
                            Canvas.ForceUpdateCanvases(); interactionPanel.LateTick();
                            bool contrast=interactionPanel.DebugActionContrast(out string observed);
                            YvCheck("UI 상호작용 대비 "+interaction,"모든 표시 줄 ≥3:1 / 가시 글리프",observed,contrast);
                            YvCheck("UI LayoutClear "+interaction,"화면 내 / 명령 영역 교집합 0px²",interactionPanel.LayoutDiagnostics,interactionPanel.LayoutClear);
                            var action = GameObject.Find("CommandPanel/Actions/Action0");
                            var feedback = action?.transform.Find("InteractionFeedback")?.GetComponent<UnityEngine.UI.Image>();
                            bool shown = interaction=="targeting" ? interactionPanel.DebugTargeting :
                                interaction=="selected" ? UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject==action : feedback!=null && feedback.color.a>=(interaction=="press"?.159f:.07f);
                            YvCheck("UI 상호작용 상태 "+interaction,"실제 hover / EventSystem 선택 / 대상 표지",$"shown={shown}; feedback={feedback?.color}; targeting={interactionPanel.DebugTargeting}",shown);
                            bool visual=interactionPanel.DebugInteractionVisual(interaction,out string visualActual);
                            YvCheck("UI 상호작용 색 구별 "+interaction,"hover/selected/targeting 흰그라데이션·전체금1.5px·금키캡",visualActual,visual);
                            bool hierarchy=interactionPanel.DebugArtHierarchy(out string hierarchyActual);
                            YvCheck("UI 상호작용 정보 위계 "+interaction,"초상168×210·버튼112×44·키캡14와실제Bold잉크55~60%·머리20대상안내·92×44취소/Esc·정보창대상/효과",hierarchyActual,hierarchy);
                            if(interaction=="targeting") {
                                bool cancelReadable=interactionPanel.DebugCancelReadability(out string cancelActual);
                                YvCheck("UI 취소 버튼 가독", "취소 (Esc) 전체 한 줄·글리프≥12px·최소18pt·잘림 없음·기존 둥근 버튼·패널 테두리 최소 간격≥8px×화면높이/720",cancelActual,cancelReadable);
                                bool uncovered=interactionPanel.DebugMarkersUncovered(out string markerActual);
                                YvCheck("UI 모든 대상 표지 가림", "모든 후보 표지 사각형 위의 다른 UI Graphic / 월드 Renderer 0개, 표지가 유닛 원화 중심부·속성 배지와 겹치지 않음(각 0px²)",markerActual,uncovered);
                                bool emphasis=interactionPanel.DebugTargetEmphasis(out string emphasisActual);
                                YvCheck("UI 선택 대상 강조", "Stage 발밑 중심 오차≤0.25px·두께≥4px·원화 뒤 / Card 금색 초상 칸 테두리·발광 / HP판 겹침0px²",emphasisActual,emphasis);
                                bool glyphFloor=interactionPanel.DebugTargetGlyphFloor(out string glyphActual);
                                YvCheck("UI 이름표 글자 하한", "실제 표지 글리프 높이≥12px·TMP 최소18pt(별도 단위)·같은 이름은 번호 한 줄과 >125%",glyphActual,glyphFloor);
                                bool association=interactionPanel.DebugMarkerAssociation(out string associationActual);
                                YvCheck("UI 대상 이름표 일관 배치", "HP판 아래 중앙·상대 위치 오차≤0.25px / 연결 꼬리 / 선택 본체만 링",associationActual,association);
                                bool follows=interactionPanel.DebugCycleTargetAssociation(out string followsActual);
                                YvCheck("UI 선택 대상 본체 강조 전환", "모든 후보로 선택 전환 시 해당 본체만 링 / 기존 선택 복원",followsActual,follows);
                                interactionPanel.DebugInteraction("hover");
                                yield return WaitUnscaled(.2f);
                                interactionPanel.Tick(true); Canvas.ForceUpdateCanvases();
                                bool persistent=interactionPanel.DebugInteractionVisual("targeting",out string persistentActual);
                                YvCheck("UI 대상 선택 강조 유지", "targeting 중 hover에도 금 테두리·금 키캡 유지",persistentActual,persistent);
                                interactionPanel.DebugInteraction("leave"); interactionPanel.Tick(true); Canvas.ForceUpdateCanvases();
                            }
                            if (cleanCapture && interaction == "selected") CommandCaptureCleanField();
                            CommandCapturePanel("ui_layout_"+size+"_"+config.visualMode+"_"+interaction);
                            interactionPanel.DebugInteraction("clear"); interactionPanel.Tick(true);
                            if(interaction=="targeting") {
                                Canvas.ForceUpdateCanvases();
                                bool restoredContrast=interactionPanel.DebugActionContrast(out string restoredActual);
                                bool restoredHierarchy=interactionPanel.DebugArtHierarchy(out string restoredHierarchyActual);
                                YvCheck("UI 대상 선택 해제 프레임 칩", "대비≥3:1·가시 글리프 / 칩 여백차≤1·정렬 복원",
                                    restoredActual+" | "+restoredHierarchyActual,restoredContrast && restoredHierarchy);
                            }
                            YvCheck("UI 대상 장식 해제 "+interaction,"선택 해제 후 이름표·꼬리·선택 링 숨김",interactionPanel.DebugTargetDecorationHidden.ToString(),interactionPanel.DebugTargetDecorationHidden);
                        }
                    }
                    if(state=="waiting" && artStates && hud?.CommandPanelForVerification is {} pressedPanel) {
                        pressedPanel.DebugInteraction("press");yield return WaitUnscaled(.4f);pressedPanel.Tick(true);Canvas.ForceUpdateCanvases();
                        bool pressContrast=pressedPanel.DebugActionContrast(out string pressActual);
                        var pressedFeedback=GameObject.Find("CommandPanel/Actions/Action0/InteractionFeedback")?.GetComponent<UnityEngine.UI.Image>();
                        YvCheck("UI 실제 누름 대비", "실제 누름 피드백alpha0.16·모든 가시 라벨대비≥3:1",pressActual+"; feedback="+pressedFeedback?.color,pressContrast&&pressedFeedback!=null&&pressedFeedback.color.a>=.159f);
                        pressedPanel.DebugInteraction("clear");pressedPanel.Tick(true);Canvas.ForceUpdateCanvases();
                    }
                    if(state=="waiting" && hud?.CommandPanelForVerification is {} clickPanel) {
                        // 캡처 뒤 실제 Raycast와 Button 포인터 이벤트로 명령/대상을 누른다.
                        // 스케줄러 Tick 전 대기 해제는 SubmitCommand의 큐 등록 성공을 뜻한다.
                        clickPanel.Tick(true); Canvas.ForceUpdateCanvases();
                        var actionButton=GameObject.Find("CommandPanel/Actions/Action0");
                        var description=actionButton?.GetComponent<RectTransform>();
                        string actionHit="Action0 없음";
                        bool actionClicked=description!=null && CommandUiPointerClick(actionButton,out actionHit,description);
                        clickPanel.Tick(true); Canvas.ForceUpdateCanvases();
                        // 새 Canvas의 표지는 실제 다음 렌더 프레임 뒤 두 번째 포인터 클릭으로 검사한다.
                        yield return null;clickPanel.Tick(true);Canvas.ForceUpdateCanvases();
                        bool targeting=clickPanel.DebugTargeting;
                        bool targetClicked=CommandUiPointerClick(GameObject.Find("CommandTarget0"),out string targetHit);
                        bool submitted=!scheduler.IsWaitingForCommand && scheduler.CommandOwner==null;
                        YvCheck("UI 포인터 명령 제출", "행동·대상 Raycast 적중 후 명령 큐 등록 / 대기 해제",
                            $"action={actionClicked}({actionHit}); targeting={targeting}; target={targetClicked}({targetHit}); submitted={submitted}",
                            actionClicked && targeting && targetClicked && submitted);
                        // 각 키는 새 명령 대기에서 검사한다. 자가 대상 행동2/3은 기존 규칙대로 즉시 제출된다.
                        foreach(var key in new[]{KeyCode.Alpha1,KeyCode.Alpha2,KeyCode.Alpha3}) {
                            scheduler.EndRound(); clickPanel.Tick(true);
                            CommandBeginRound(); scheduler.AdvanceAction(surtr,1);
                            yield return CommandTickUntil(()=>scheduler.IsWaitingForCommand && scheduler.CommandOwner==surtr,"UI 키보드 명령 대기 "+key);
                            clickPanel.Tick(true);
                            bool ready=scheduler.IsWaitingForCommand && scheduler.CommandOwner==surtr &&
                                surtr.CanUseCommand(surtr.CommandActions[(int)key-(int)KeyCode.Alpha1],out _);
                            clickPanel.DebugKeyDown(key); clickPanel.Tick(true);
                            bool selected=key==KeyCode.Alpha1 ? clickPanel.DebugTargeting : !scheduler.IsWaitingForCommand;
                            if(key==KeyCode.Alpha1) clickPanel.DebugKeyDown(KeyCode.Return);
                            bool keySubmitted=!scheduler.IsWaitingForCommand && scheduler.CommandOwner==null;
                            YvCheck("UI 키보드 명령 제출 "+key,"Tick 키 판독 → 행동 선택 / 단일 적 Enter 제출 · 자신 즉시 제출",
                                $"key={key}; ready={ready}; selected={selected}; submitted={keySubmitted}",ready && selected && keySubmitted);
                        }
                    }
                }
            }
            finally
            {
                scheduler.EndRound(); scheduler.DebugManualCommandInput=manual; CommandBattle.ForceAutomatic=forced;
                if(SettingsManager.Instance!=null) SettingsManager.Instance.AutoBattle=auto;
                CommandUiSelectResolution(originalWidth,originalHeight);
                game.gameState=BaseEnums.GameState.Preparation; game.enabled=wasEnabled;
            }
            if(_yvFailures.Count>0) FailCurrent(string.Join(" / ",_yvFailures));
            _yvFailures.Clear(); OsFinish(wasEnabled);
        }
    }
}
#endif
