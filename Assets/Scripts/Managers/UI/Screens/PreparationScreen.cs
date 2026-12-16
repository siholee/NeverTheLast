using System;
using System.Collections.Generic;
using Core;
using Entities;
using Managers.UI.Core;
using Managers.Stage;
using Managers.UI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Managers.UI.Screens
{
    /// <summary>
    /// 준비 페이즈 하단 독. 추가 전투와 장비는 없다.
    /// 플레이어는 상점 · 휴식 · 공용 보급 · 덱 구성만 정리한 뒤 출격한다.
    /// </summary>
    public sealed class PreparationScreen
    {
        public const float PanelHeight = 72f;
        public const float PanelBottom = 18f;

        private GameObject _root;
        private GameObject _shadow;
        private CanvasGroup _visibility;
        private Image _stateChip;
        private TextMeshProUGUI _stateLabel;
        private Image _infoBand;
        private TextMeshProUGUI _info;
        private TextMeshProUGUI _resources;
        private TextMeshProUGUI _benchLabel;

        private Button _rest;
        private Button _shop;
        private Button _inventory;
        private Button _deck;
        private Button _start;
        private TextMeshProUGUI _startTitle;
        private TextMeshProUGUI _startMeta;
        private TextMeshProUGUI _startArrow;

        private bool _restUsed;
        private string _message;
        private float _nextRefreshAt;

        public bool IsVisible => _root != null && _root.activeSelf;

        public void Show(bool restUsed, string message = null)
        {
            EnsureBuilt();
            Refresh(restUsed, message);
            _root.SetActive(true);
            _shadow.SetActive(true);
        }

        public void Hide()
        {
            if (_root != null) _root.SetActive(false);
            if (_shadow != null) _shadow.SetActive(false);
            if (_infoBand != null) _infoBand.gameObject.SetActive(false);
        }

        private void EnsureBuilt()
        {
            if (_root != null) return;
            Canvas canvas = UIBuild.Canvas("PreparationCanvas", 40);
            _visibility = canvas.gameObject.AddComponent<CanvasGroup>();
            _benchLabel = UIBuild.Text("BenchLabel", canvas.transform, "", 19f, UITheme.TextPrimary);
            _benchLabel.fontStyle = FontStyles.Bold;
            UIBuild.Pin(_benchLabel.rectTransform, new Vector2(.5f,0f), new Vector2(740f,28f), new Vector2(0f,330f));
            Image panel = UIBuild.ChromePanel("PreparationPanel", UIBuild.SafeArea(canvas));
            _root = panel.gameObject;
            UIBuild.Anchor(panel.rectTransform, new Vector2(.14f, 0f), new Vector2(.86f, 0f));
            panel.rectTransform.offsetMin = new Vector2(UITheme.ScreenEdgeInset, PanelBottom);
            panel.rectTransform.offsetMax = new Vector2(-UITheme.ScreenEdgeInset, PanelBottom + PanelHeight);
            _shadow = UIBuild.Elevate(panel, 20, 0.14f, 6).gameObject;

            UIArtDirection.Header(panel.transform, 4f);
            _stateChip = UIBuild.Panel("StateChip", panel.transform, UITheme.AccentFaint, cut: 4);
            UIBuild.Anchor(_stateChip.rectTransform, new Vector2(.025f,.71f), new Vector2(.28f,.97f));
            _stateLabel = UIBuild.Text("State", _stateChip.transform, "", 18, UITheme.TextPrimary,
                TextAlignmentOptions.Center);
            UIBuild.Stretch(_stateLabel.rectTransform, 8, 2);

            _infoBand = UIBuild.Panel("InfoBand", panel.transform, Color.clear, cut: 4);
            UIBuild.Anchor(_infoBand.rectTransform, new Vector2(.30f,.71f), new Vector2(.64f,.97f));
            _infoBand.raycastTarget = false;
            _info = UIBuild.Text("Info", _infoBand.transform, "", 17, UITheme.TextSecondary,
                TextAlignmentOptions.MidlineLeft);
            UIBuild.Anchor(_info.rectTransform, Vector2.zero, new Vector2(0.40f, 1f), 8, 1);
            _resources = UIBuild.Text("Resources", _infoBand.transform, "", 18, UITheme.TextPrimary,
                TextAlignmentOptions.MidlineRight);
            UIBuild.Anchor(_resources.rectTransform, new Vector2(.02f, 0f), Vector2.one, 8, 1);

            _rest = MakeCommand(panel.transform, "△", "휴식", 0.015f, 0.155f,
                () => GameManager.Instance?.OpenRestFromPreparation());
            _shop = MakeCommand(panel.transform, "◉", "상점", 0.165f, 0.305f,
                () => GameManager.Instance?.OpenShopFromPreparation());
            _inventory = MakeCommand(panel.transform, "▱", "공용 보급", 0.315f, 0.475f,
                () => GameManager.Instance?.OpenInventoryFromPreparation());
            _deck = MakeCommand(panel.transform, "◇", "배치 변경", 0.485f, 0.645f,
                () => GameManager.Instance?.OpenDeckSetupFromPreparation());

            _start = UIBuild.Button("Start", panel.transform, "", StartRequested, primary: true);
            UIBuild.Anchor(_start.image.rectTransform, new Vector2(.67f,.11f), new Vector2(.98f,.89f));
            _startTitle = UIBuild.Text("StartTitle", _start.transform, "전투 시작", 24, UITheme.TextOnAccent);
            _startTitle.fontStyle = FontStyles.Bold;
            UIBuild.Anchor(_startTitle.rectTransform, new Vector2(0.07f, 0f), new Vector2(0.8f, 1f));
            _stateChip.gameObject.SetActive(false);
            _infoBand.gameObject.SetActive(false);
            _startMeta = UIBuild.Text("StartMeta", _start.transform, "", 16, UITheme.TextOnAccent);
            _startMeta.gameObject.SetActive(false);
            _startArrow = UIBuild.Text("StartArrow", _start.transform, "→", 34, UITheme.TextOnAccent,
                TextAlignmentOptions.Center);
            UIBuild.Anchor(_startArrow.rectTransform, new Vector2(0.81f, 0.12f), new Vector2(0.98f, 0.88f));

            _root.SetActive(false);
            _shadow.SetActive(false);
        }

        private static Button MakeCommand(Transform parent, string glyph, string name,
            float left, float right, Action action)
        {
            Button button = UIBuild.Button($"Prep_{name}", parent, "", action, fontSize: 22);
            UIIcon kind = name switch { "휴식" => UIIcon.Rest, "상점" => UIIcon.Shop,
                "공용 보급" => UIIcon.Supply, _ => UIIcon.Party };
            Image icon = UIBuild.Icon("CommandIcon", button.transform, kind, UITheme.Accent);
            // 기호 상자의 세로 중심을 버튼 중심(.5)에 맞춘다. 이름은 실제 글자 경계로 가운데를 잡는다(Midline).
            UIBuild.Anchor(icon.rectTransform, new Vector2(.05f,.26f), new Vector2(.19f,.74f));
            TextMeshProUGUI heading = UIBuild.Text("Heading", button.transform, name, 21, UITheme.TextPrimary, TextAlignmentOptions.Midline);
            UIBuild.Anchor(heading.rectTransform, new Vector2(.25f,0f), new Vector2(.96f,1f));
            TextMeshProUGUI detail = UIBuild.Text("Description", button.transform, "", 16, UITheme.TextSecondary, TextAlignmentOptions.Center);
            UIBuild.Anchor(detail.rectTransform, new Vector2(.25f,.04f), new Vector2(.96f,.39f));
            detail.gameObject.SetActive(false);
            button.image.sprite=UIShapes.RoundedRect(22,Color.clear);
            TooltipTrigger.Attach(button.gameObject,()=>heading.text,()=>new System.Collections.Generic.List<UITooltip.Line> {
                UITooltip.Line.Note(detail.text,UITheme.TextSecondary),
                UITooltip.Line.Note($"식량 {GameManager.Instance?.inventoryManager?.FoodUnits ?? 0} · 긴 휴식 비용 {GameManager.Instance?.CurrentLongRestFoodCost ?? GameManager.LongRestFoodCost}",UITheme.TextSecondary) },UITheme.Accent);
            UIBuild.Anchor(button.image.rectTransform, new Vector2(.012f + left, .11f), new Vector2(.012f + right,.89f));
            return button;
        }

        private static void StartRequested()
        {
            Cell.PlacementModeActive = false;
            GameManager.Instance?.StartRound();
        }

        public void Tick()
        {
            if (!IsVisible) return;
            bool foreground = ModalScreen.HasVisibleScreen || GameManager.Instance?.uiManager?.IsOverlayOpen == true;
            _visibility.alpha = foreground ? 0f : 1f;
            _visibility.blocksRaycasts = !foreground;
            if (Time.unscaledTime < _nextRefreshAt) return;
            _nextRefreshAt = Time.unscaledTime + 0.25f;
            Refresh(_restUsed, _message);
        }

        public bool TryExitDeckMode()
        {
            if (!IsVisible || !Cell.PlacementModeActive) return false;
            GameManager.Instance?.OpenDeckSetupFromPreparation();
            return true;
        }

        private void Refresh(bool restUsed, string message)
        {
            _benchLabel.gameObject.SetActive(Cell.PlacementModeActive);
            int benchCount = GridManager.Instance?.heroList.FindAll(u => u != null && u.isActive && u.IsBench).Count ?? 0;
            _benchLabel.text = $"대기석 {benchCount}/5";
            bool stageBench = VisualModeState.Current == VisualMode.Stage;
            _benchLabel.enableAutoSizing=!stageBench;
            _benchLabel.fontSize=stageBench?16f:19f;
            var panelRect = (RectTransform)_root.transform;
            if (stageBench)
            {
                UIBuild.Pin(panelRect, new Vector2(.5f,0f), new Vector2(980f,PanelHeight), new Vector2(0f,PanelBottom));
                panelRect.pivot = new Vector2(.5f,0f);
            }
            else
            {
                UIBuild.Anchor(panelRect, new Vector2(.14f,0f),new Vector2(.86f,0f));
                panelRect.offsetMin=new Vector2(UITheme.ScreenEdgeInset,PanelBottom);
                panelRect.offsetMax=new Vector2(-UITheme.ScreenEdgeInset,PanelBottom+PanelHeight);
            }
            foreach(var button in new[]{_rest,_shop,_inventory,_deck})
            {
                if(stageBench)UIBuild.Pin(button.transform.Find("CommandIcon").GetComponent<RectTransform>(),new Vector2(0f,.5f),new Vector2(button==_rest?28f:button==_deck?26f:24f,button==_rest?28f:button==_deck?26f:24f),new Vector2(3f,button==_deck?1.625f:0f));
                else UIBuild.Anchor(button.transform.Find("CommandIcon").GetComponent<RectTransform>(),new Vector2(.05f,.26f),new Vector2(.19f,.74f));
                UIBuild.Anchor(button.transform.Find("Heading").GetComponent<RectTransform>(),new Vector2(stageBench?.16f:.25f,0f),new Vector2(stageBench?.98f:.96f,1f));
            }
            var commands=new[]{_rest,_shop,_inventory,_deck};
            if(stageBench)
            {
                for(int i=0;i<commands.Length;i++)
                    UIBuild.Pin(commands[i].image.rectTransform,new Vector2(0f,.5f),new Vector2(new[]{180f,142f,142f,154f}[i],PanelHeight*.78f),new Vector2(new[]{12f,198f,346f,494f}[i],0));
                UIBuild.Pin(_start.image.rectTransform,new Vector2(0f,.5f),new Vector2(308f,PanelHeight*.78f),new Vector2(660f,0));
            }
            else
            {
                for(int i=0;i<commands.Length;i++)UIBuild.Anchor(commands[i].image.rectTransform,new Vector2(.012f+new[]{.015f,.165f,.315f,.485f}[i],.11f),new Vector2(.012f+new[]{.155f,.305f,.475f,.645f}[i],.89f));
                UIBuild.Anchor(_start.image.rectTransform,new Vector2(.67f,.11f),new Vector2(.98f,.89f));
            }
            UIBuild.Pin(_benchLabel.rectTransform, stageBench ? new Vector2(0f,1f) : new Vector2(.5f,0f),
                  new Vector2(stageBench ? 80f : 700f,28f), stageBench ? new Vector2(8f,-120f) : new Vector2(24f,330f));
            _benchLabel.rectTransform.pivot = new Vector2(stageBench ? 0f : .5f,.5f);
            _restUsed = restUsed;
            _message = message;
            GameManager game = GameManager.Instance;
            bool deckMode = Cell.PlacementModeActive;

            bool freeRest = game?.IsFreeLongRestPreparation == true;
            string state = restUsed ? "휴식 완료" : freeRest ? "고정보스 전 휴식" : "출격 준비";
            Color stateColor = restUsed ? UITheme.TextSecondary : UITheme.TextPrimary;
            _stateLabel.text = state;
            _stateLabel.color = stateColor;
            // 상태는 누를 수 없는 정보다. 테두리 칩은 아래 명령 버튼과 같은 상자로 읽혀 눌러 보게 만들었으므로
            // 면·선을 걷고 패널 제목처럼 굵은 글자만 남긴다.
            _stateChip.sprite = UIShapes.Surface(6, Color.clear, UIShapes.Corner.Diagonal);
            _stateChip.raycastTarget = false;
            _stateLabel.fontStyle = FontStyles.Bold;
            _stateLabel.alignment = TextAlignmentOptions.MidlineLeft;

            string info = !string.IsNullOrWhiteSpace(message) ? message : "PREPARATION";
            if (deckMode)
            {
                info = "<b>배치 변경</b> — 빛나는 칸으로 아군을 끌어 배치를 바꾸세요. 끝나면 [완료] 또는 ESC.";
            }

            _info.text = info;
            _info.color = deckMode ? UITheme.TextPrimary : UITheme.TextSecondary;
            _infoBand.sprite = UIShapes.Surface(6,
                deckMode ? UITheme.AccentFaint : Color.clear,
                UIShapes.Corner.Diagonal, deckMode ? UITheme.MetalBrass : default, deckMode ? 1 : 0);

            _resources.text = $"식량 {game?.inventoryManager?.FoodUnits ?? 0}/{GameManager.LongRestFoodCost}   ·   짧은 휴식 {game?.ShortRestCharges ?? 0}/{GameManager.MaxShortRestCharges}";
            _resources.gameObject.SetActive(false);
            _infoBand.gameObject.SetActive(deckMode);
            _info.gameObject.SetActive(deckMode);
            _info.text = "아군을 골라 빛나는 칸으로 옮긴다 · ESC 완료";
            _info.color = UITheme.TextPrimary;
            _info.alpha = 1f;
            _info.fontStyle = FontStyles.Bold;
            _infoBand.sprite = UIShapes.RoundedRect(6, new Color(.86f,.92f,1f,.98f));
            if(stageBench)
            {
                // 준비 배치 안내는 최하단 발밑 판을 덮지 않도록 대기석 오른쪽 빈 공간에 둔다.
                _infoBand.transform.SetParent(_benchLabel.transform.parent,false);
                UIBuild.Anchor(_infoBand.rectTransform,new Vector2(0f,1f),Vector2.one);
                _infoBand.rectTransform.offsetMin=new Vector2(880f,-160f);
                _infoBand.rectTransform.offsetMax=new Vector2(-300f,-124f);
            }
            else
            {
                _infoBand.transform.SetParent(_root.transform,false);
                UIBuild.Anchor(_infoBand.rectTransform,new Vector2(0f,1f),Vector2.one);
                _infoBand.rectTransform.offsetMin=new Vector2(0f,4f);_infoBand.rectTransform.offsetMax=new Vector2(0f,40f);
            }
            UIBuild.Anchor(_info.rectTransform, Vector2.zero, Vector2.one, 8, 1);

            SetButton(_rest, "△", freeRest ? "무료 긴 휴식" : "휴식", game?.CanRest == true,
                restUsed ? "이번 준비에서 사용함" : freeRest ? "소모품 없이 부활·완전 회복" : "짧은 휴식 · 긴 휴식");

            int shopLeft = game?.ShopPurchasesLeft ?? 0;
            SetButton(_shop, "◉", $"상점 · {shopLeft}", game?.CanOpenShop == true,
                shopLeft > 0 ? $"구매 {shopLeft}회 남음" : "구매 횟수 소진");
            SetButton(_inventory, "▱", $"보급 · {game?.inventoryManager?.ItemIdsInHand?.Count ?? 0}", game != null, $"공용 · {game?.inventoryManager?.ItemIdsInHand?.Count ?? 0}개");
            SetButton(_deck, "◇", deckMode ? "완료" : "배치 변경", true,
                deckMode ? "모드 끄기" : "배치 바꾸기");
            // 평소에는 다른 명령과 같이 면 없이, 덱 구성 중에만 공통 선택 표지(옅은 군청 면 + 아래 막대)로 켜져 있음을 보인다.
            // 예전에는 평소에도 회색 면이 깔려 이 칸만 눌려 있는 것처럼 보였다(1920 준비 화면).
            UIArtDirection.SelectRow(_deck.image, deckMode, true, 22);

            RoundManager round = game?.RoundManager;
            string stage = round != null ? $"{round.Round}-{round.StageInRound}" : "";
            _start.interactable = true;
            _startTitle.text = freeRest ? "고정보스로 이동" : "전투 시작";
            _startMeta.text = freeRest ? $"STAGE {stage} · 전투 없음" : round?.IsCurrentBossStage == true ? $"STAGE {stage} · BOSS" : $"STAGE {stage}";
        }

        private static void SetButton(Button button, string glyph, string name, bool enabled, string sub)
        {
            if (button == null) return;
            button.interactable = enabled;
            TextMeshProUGUI label = button.transform.Find("Heading")?.GetComponent<TextMeshProUGUI>();
            TextMeshProUGUI detail = button.transform.Find("Description")?.GetComponent<TextMeshProUGUI>();
            if (label != null) { label.text = name; label.color = UITheme.TextPrimary; }
            if (detail != null) detail.text = sub;
        }
    }
}
