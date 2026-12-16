#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Linq;
using BaseClasses;
using Core;
using Entities;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        // 보스 결과부터 실제 창 버튼과 다음 전투의 수동·자동 명령 경로까지 확인한다.
        private IEnumerator ScenarioClassGrowth(VerifyScenarioRequest config)
        {
            var game = GameManager.Instance;
            var run = RunManager.Instance;
            var scheduler = game.ActionScheduler;
            bool visibility = !Application.isBatchMode && config.trigger == "visibility";
            var original = run.CaptureDebugSnapshot();
            bool manual = scheduler.DebugManualCommandInput;
            bool enabled = game.enabled;
            bool forced = CommandBattle.ForceAutomatic;
            Unit Ally(int id) => AliveAllies().First(u => u.ID == id);
            void Click(string prefix)
            {
                var panel = GameObject.Find("ClassPanel");
                var choice = panel?.GetComponentsInChildren<Button>().FirstOrDefault(b =>
                    b.GetComponentInChildren<TextMeshProUGUI>()?.text.StartsWith(prefix, StringComparison.Ordinal) == true);
                if (choice == null || !choice.interactable) throw new InvalidOperationException("성장 선택 버튼 누락 " + prefix);
                choice.onClick.Invoke();
            }
            try
            {
                game.enabled = false;
                ClassGrowthScreen.TestManualSelection = true;
                // 같은 동료의 최종 주문 선택을 먼저 확인하고, 원래 1레벨로 복원한 뒤 보스 승급을 진행한다.
                var nicol = Ally(168);
                var initial = original.heroUnits.Single(u => u.unitId == nicol.ID);
                for (int level = 2; level <= 7; level++) ClassAdvance(nicol, "아케인", "아크메이지");
                bool confirmed = false;
                ClassGrowthScreen.Open(new[] { nicol }, 8, () => confirmed = true);
                Click("기술    ");
                yield return null;
                Canvas.ForceUpdateCanvases();
                var choices = GameObject.Find("ClassPanel").GetComponentsInChildren<TextMeshProUGUI>();
                ClassCheck("번개 5등급 두 주문을 같은 비용으로 비교", choices.Count(t =>
                    t.text.StartsWith("슬롯 5칸", StringComparison.Ordinal) && !t.isTextOverflowing) == 2, nicol.ClassSummary);
                if (!Application.isBatchMode)
                {
                    Capture("class_archmage_choices");
                    yield return WaitUnscaled(.25f);
                }
                if (visibility)
                {
                    Click("뇌전 도약");
                    Click("기술    ");
                    yield return WaitUnscaled(.2f);
                    var panelRoot = GameObject.Find("ClassPanel");
                    var selected = panelRoot.GetComponentsInChildren<Button>().Single(b =>
                        b.GetComponentInChildren<TextMeshProUGUI>()?.text == "뇌전 도약");
                    ClassCheck("기술 재진입 시 선택 표시", selected.image.sprite == Theme.UIArtDirection.ActionPlate(true) &&
                        panelRoot.GetComponentsInChildren<TextMeshProUGUI>().Any(t =>
                            t.text.Contains("현재 선택   뇌전 도약") && !t.isTextTruncated), "뇌전 도약");
                    yield return CaptureStill("growth_selected");
                }
                Click("뇌전 도약");
                Click("성장 확정");
                ClassCheck("5등급 대안만 습득", confirmed && nicol.ArcaneLevel == 8 &&
                    nicol.CommandData(32118) != null && nicol.CommandData(32056) == null, nicol.ClassSummary);
                nicol.RestoreRunState(initial);
                ClassCheck("최종 주문 시험 후 초기 편성 복원", AliveAllies().Count == 5 &&
                    nicol.HpCurr == initial.currentHP && nicol.ClassLevel == 1 && nicol.CommandData(32118) == null,
                    $"{nicol.ClassSummary}, HP={nicol.HpCurr}/{initial.currentHP}");
                for (int stage = 8; stage <= 16; stage += 8)
                {
                    game.DebugLoadStage(stage);
                    ResolveOdysseyRecruitForVerification();
                    yield return null;
                    game.StartRound();
                    ClassCheck("보스전 진입 " + stage, game.gameState == BaseEnums.GameState.RoundInProgress,
                        game.gameState.ToString());
                    game.DebugEndBattle(true);
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    int cap = stage / 8 + 1;
                    ClassCheck("보스 결과와 배정 대기 " + stage, GameObject.Find("ClassPanel") != null &&
                        run.ClassCap == cap && AliveAllies().All(u => u.ClassLevel == cap - 1), "한도 " + run.ClassCap);
                    Click("아탈란테");
                    if (stage == 16)
                    {
                        Click("전직"); Click("나이트");
                        Click("재주"); Click("다음"); Click("철벽");
                        yield return null;
                        Canvas.ForceUpdateCanvases();
                        if (!Application.isBatchMode)
                        {
                            // 오버레이를 카메라 캔버스로 변환하면 월드 HUD가 모달보다 앞에 그려진다.
                            Capture("class_growth");
                            yield return WaitUnscaled(.25f);
                        }
                        Click("니콜"); Click("전직"); Click("프리스트");
                        Click("기술    "); Click("다음");
                        yield return null;
                        Canvas.ForceUpdateCanvases();
                        var labels = GameObject.Find("ClassPanel").GetComponentsInChildren<TextMeshProUGUI>();
                        ClassCheck("새 프리스트 주문의 비용과 대상 안내", labels.Any(t =>
                            t.text.StartsWith("슬롯 2칸") && t.text.Contains("자신 외 아군") && !t.isTextOverflowing), "돌격 신호");
                        if (!Application.isBatchMode)
                        {
                            Capture("class_spell_choices");
                            yield return WaitUnscaled(.25f);
                        }
                        Click("돌격 신호");
                        ClassCheck("분기 변경 전 주문 미리보기", GameObject.Find("ClassPanel")
                            .GetComponentsInChildren<TextMeshProUGUI>().Any(t => t.text.StartsWith("기술    돌격 신호", StringComparison.Ordinal)) &&
                            Ally(168).CommandActions.All(a => a.code != 32095), "성장 확정 전");
                        Click("전직"); Click("배틀메이지");
                        Click("마리 테레즈"); Click("전직"); Click("워락");
                        Click("아탈란테"); Click("마셜   ");
                        ClassCheck("세 계열 미리보기 중 성장 보류", Ally(165).MartialBranch == null &&
                            Ally(168).ArcaneBranch == null && Ally(160).DivineBranch == null, "선택 확정 전");
                    }
                    Click("성장 확정");
                    ClassCheck("전체 적용과 중복 정산 방지 " + stage, !run.HasClassReward(game.RoundManager) &&
                        AliveAllies().All(u => u.ClassLevel == cap) && GameObject.Find("ClassPanel") == null,
                        string.Join(", ", AliveAllies().Select(u => u.UnitName + " " + u.ClassSummary)));
                    yield return null;
                }
                ClassCheck("직접 선택한 계열과 재주", Ally(165).MartialBranch == "나이트" && Ally(165).HasFeat("철벽"),
                    Ally(165).ClassSummary + " " + Ally(165).FeatSummary);
                ClassCheck("다른 동료 선택과 슬롯 한도 적용", Ally(168).ArcaneBranch == "배틀메이지" &&
                    Ally(168).SpellSlotsMax == 3 && Ally(168).CommandActions.All(a => a.code != 32095) &&
                    Ally(160).DivineBranch == "워락",
                    Ally(168).ClassSummary + " / " + Ally(160).ClassSummary);
                var late = GridManager.Instance.SpawnUnit(0, 0, false, 1, true);
                ClassCheck("늦은 합류", late != null && late.DivineLevel == 3 && late.DivineBranch == "팔라딘", late?.ClassSummary);
                game.DebugLoadStage(6);
                ResolveOdysseyRecruitForVerification();
                scheduler.DebugManualCommandInput = true;
                game.StartRound();
                var knight = Ally(165);
                yield return ClassOpenTurn(knight);
                var panel = FindAnyObjectByType<HUD.BattleHud>()?.CommandPanelForVerification;
                if (panel == null) throw new InvalidOperationException("전투 명령 패널 누락");
                panel.Tick(true);
                panel.DebugKeyDown(KeyCode.PageDown);
                if (!Application.isBatchMode) yield return WaitUnscaled(.5f);
                panel.Tick(true);
                Canvas.ForceUpdateCanvases();
                var buttons = GameObject.Find("CommandPanel").GetComponentsInChildren<Button>();
                bool secondPage = buttons.Any(b => b.GetComponentsInChildren<TextMeshProUGUI>().Any(t =>
                    t.text == knight.CommandActions[6].name));
                ClassCheck("두 번째 쪽에 배운 행동 표시", secondPage, knight.CommandActions[6].name);
                if (!Application.isBatchMode)
                {
                    Capture("class_commands");
                    yield return WaitUnscaled(.25f);
                }
                panel.DebugKeyDown(KeyCode.PageUp);
                panel.Tick(true);
                if (visibility) yield return VerifyCommandVisibility(panel);
                panel.DebugKeyDown(KeyCode.Alpha2);
                yield return CommandTickUntil(() => scheduler.ActionCount > 0 && !scheduler.IsPresenting, "첫 쪽 막기 단축키");
                scheduler.DebugManualCommandInput = false;
                CommandBattle.ForceAutomatic = true;
                int count = scheduler.ActionCount;
                yield return CommandTickUntil(() => scheduler.ActionCount >= count + 8 || AliveEnemies().Count == 0, "자동 전투 진행");
                ClassCheck("자동 전투 정체 없음", scheduler.ActionCount > count && !scheduler.IsWaitingForCommand,
                    $"행동 {count} → {scheduler.ActionCount}");
            }
            finally
            {
                ClassGrowthScreen.TestManualSelection = false;
                if (GameObject.Find("ClassGrowth") is { } canvas) Destroy(canvas);
                scheduler.DebugManualCommandInput = manual;
                CommandBattle.ForceAutomatic = forced;
                scheduler.EndRound();
                game.enabled = enabled;
                game.DebugResetBattle();
                run.RestoreDebugSnapshot(original);
                ResolveOdysseyRecruitForVerification();
            }
            if (visibility)
            {
                yield return VerifyCodeTitles(Ally(165));
                var wiki = game.uiManager.GuideForVerification;
                try
                {
                    foreach (string id in new[] { "start", "combat" })
                    {
                        game.uiManager.ShowGuide(id);
                        yield return WaitUnscaled(.4f);
                        ClassCheck("자료실 명령 안내 " + id, wiki.SelectedKey == "guide:" + id &&
                            new[] { "1~6", "Enter", "Esc", "자동" }.All(key => wiki.ArticleText.Contains(key)), wiki.SelectedKey);
                        yield return CaptureStill("guide_" + id);
                    }
                }
                finally { wiki.Hide(); }
            }
            OsFinish(enabled);
        }

        // class-growth + trigger=visibility. 실제 캔버스에서만 확대 조합을 검사한다.
        private IEnumerator VerifyCommandVisibility(HUD.CommandBattlePanel panel)
        {
            var settings = SettingsManager.Instance;
            int oldText = settings.TextScaleIndex, oldHud = settings.HudScaleIndex;
            try
            {
                for (int hud = 0; hud < SettingsManager.HudScaleSteps.Length; hud++)
                for (int text = 0; text < SettingsManager.TextScaleSteps.Length; text++)
                {
                    string tag = $"h{hud}_t{text}";
                    settings.HudScaleIndex = hud;
                    settings.TextScaleIndex = text;
                    yield return WaitUnscaled(.35f);
                    panel.Tick(true);
                    Canvas.ForceUpdateCanvases();
                    Rect portrait = RuiRect(GameObject.Find("CurrentPortraitFrame").transform);
                    var hits = AliveAllies().Where(u => u.IsOnField && u.currentCell != null &&
                        portrait.Overlaps(u.currentCell.Card.CommandMarkerHudScreenRect(Camera.main))).ToArray();
                    ClassCheck("명령 초상과 발밑 판 " + tag, hits.Length == 0,
                        portrait + " " + string.Join(",", hits.Select(u => u.UnitName)));
                    panel.DebugInteraction("hover");
                    panel.DebugTooltip(0);
                    yield return WaitUnscaled(.35f);
                    ClassCheck("명령 툴팁 " + tag, Managers.UI.Core.UITooltip.DebugCommandPosition(out var tip), tip);
                    yield return CaptureStill("hover_" + tag, true);
                    Managers.UI.Core.UITooltip.HideAny();
                    panel.DebugInteraction("leave");
                    panel.DebugKeyDown(KeyCode.Alpha1);
                    yield return WaitUnscaled(.25f);
                    bool layoutOk = panel.DebugFix1Layout(out var layout);
                    ClassCheck("취소와 대상 안내 " + tag, panel.DebugTargeting && layoutOk, layout);
                    ClassCheck("대상 이름표 " + tag, panel.DebugMarkerAssociation(out var markers), markers);
                    yield return CaptureStill("target_" + tag);
                    int initialIndex = panel.DebugTargetIndex;
                    panel.DebugKeyDown(KeyCode.RightArrow);
                    yield return WaitUnscaled(.15f);
                    ClassCheck("대상 이동 " + tag, panel.DebugMarkerAssociation(out var moved) && panel.DebugTargetIndex != initialIndex, moved);
                    if (text == 2) yield return CaptureStill("next_" + tag);
                    ClassCheck("선택 해제 " + tag, panel.Cancel(), "명령 대기 복귀");
                    yield return null;
                }
            }
            finally
            {
                Managers.UI.Core.UITooltip.HideAny();
                panel.DebugInteraction("leave");
                panel.Cancel();
                settings.TextScaleIndex = oldText;
                settings.HudScaleIndex = oldHud;
            }
        }

        private IEnumerator VerifyCodeTitles(Unit hero)
        {
            var settings = SettingsManager.Instance;
            int oldText = settings.TextScaleIndex;
            var codex = GameManager.Instance.uiManager.CodexForVerification;
            var state = new UnitSaveData { currentHP = hero.HpCurr, ultimateResource = hero.ManaCurr };
            hero.WriteRunState(state);
            try
            {
                foreach (int id in new[] {501,502,503,504,506,507,509,505,508}) hero.TryGrantRewardCode(id);
                for (int text = 0; text < SettingsManager.TextScaleSteps.Length; text++)
                {
                    settings.TextScaleIndex = text;
                    codex.Show(hero);
                    yield return WaitUnscaled(.4f);
                    var titles = KbCodexRoot().GetComponentsInChildren<TextMeshProUGUI>()
                        .Where(t => t.name == "DetailName" || t.name == "Name" &&
                            (t.transform.parent.name.StartsWith("RewardSlot") || t.transform.parent.name.StartsWith("StoredCode")))
                        .ToArray();
                    foreach (var label in titles) label.ForceMeshUpdate();
                    ClassCheck($"코드 이름 7+2+상세 t{text}", titles.Length == 10 &&
                        titles.All(t => !t.isTextTruncated && t.textInfo.characterCount > 0),
                        string.Join(" / ", titles.Select(t => $"{t.text}={t.textInfo.characterCount}")));
                    yield return CaptureStill("codes_t" + text);
                    codex.Hide();
                    yield return null;
                }
            }
            finally
            {
                codex.Hide();
                hero.RestoreRunState(state);
                settings.TextScaleIndex = oldText;
            }
        }
    }
}
#endif
