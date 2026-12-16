using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Command;
using Core;
using Entities;
using Helpers;
using Effects.Vfx;
using Managers.UI.Core;
using Managers.Stage;
using Managers.UI.Screens;
using Managers.UI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Managers.UI.HUD
{
    /// <summary>명령과 초월기 입력. 대상 표지는 유효 후보에만 생성하며 전투 판정은 스케줄러가 재확인한다.</summary>
    public sealed class CommandBattlePanel
    {
        // 명령 유무와 무관하게 같은 전장 프레임을 유지한다.
        public const float FieldBottomFraction = 225f / 1080f;
        private const float TargetGlyphFloorPx = 12f;
        public static float ReservedFieldBottom => GameManager.Instance?.gameState == BaseEnums.GameState.RoundInProgress ? FieldBottomFraction : 0f;
        private readonly RectTransform _root, _dock, _panel, _actions, _markerLayer;
        private readonly Vector3[] _corners = new Vector3[4];
        private readonly List<Rect> _obstacles = new();
        private readonly List<Rect> _commandObstacles = new();
        public bool LayoutClear { get; private set; }
        public string LayoutDiagnostics { get; private set; } = "";
        private readonly List<TextMeshProUGUI[]> _actionLabels = new();
        private readonly List<Image> _actionSurfaces = new();
        private readonly List<Image> _actionRims = new();
        private readonly List<Image[]> _actionChips = new();
        private readonly List<Color> _actionRimColors = new();
        private readonly Image _portraitFrame;
        private readonly TextMeshProUGUI _title, _resources, _targetSummary;
        private readonly Image _surface, _portrait, _element, _elementBadge, _elementGlass, _autoTrack;
        private readonly List<Image> _keycaps = new();
        private bool StageTheme => VisualModeState.Current == VisualMode.Stage;
        private Color PrimaryInk => StageTheme ? UITheme.TextOnDark : UITheme.TextPrimary;
        private Color SecondaryInk => StageTheme ? UITheme.TextOnDarkSecondary : UITheme.TextSecondary;
        private static Color BaseStageFill => new(20f/255,38f/255,64f/255);
        private Color BaseFill => StageTheme ? BaseStageFill : UITheme.Surface;
        private Sprite _stageFace, _stageReady, _cardFace, _cardReady;
        private void Skin(Image image, bool ready = false)
        {
            UIShapes.StageGlassMode(image, StageTheme);
            image.sprite = StageTheme ? ready ? _stageReady : _stageFace : ready ? _cardReady : _cardFace;
            image.color = Color.white;
        }
        private readonly Button _auto, _cancel;
        private readonly TextMeshProUGUI _cancelEsc;
        private readonly CanvasGroup _panelFade;
        private readonly Image _manaFill, _instantMark;
        private readonly List<Image> _costMarks = new();
        private readonly TextMeshProUGUI _manaValue;
        private readonly Button _instant;
        private readonly TextMeshProUGUI _instantName, _instantCost;
        private readonly RectTransform _separator;
        private const int PageSize = 6;
        private int _page;
        private Unit _pageOwner;
        private readonly Button _previous, _next;
        private int Pages => Mathf.Max(1, ((SelectionOwner?.CommandActions.Count ?? 0) + PageSize - 1) / PageSize);
        private void ChangePage(int delta)
        {
            if (!_inputEnabled || _selected != null || _ultimateOwner != null || Pages <= 1) return;
            _page = (_page + delta + Pages) % Pages;
            ClearFocus();
        }

        private readonly List<CommandGroup> _groups = new();
        private readonly Dictionary<string, Sprite> _busts = new();
        private static readonly Dictionary<int, float> PortraitCenters = new() { [101] = .47f };
        private const float PortraitCenter = .5f;
        private static Color MainColor => new(126f/255,240f/255,220f/255);
        private static Color InstantColor => new(243f/255,217f/255,143f/255);
        private sealed class CommandGroup
        {
            public string Kind;
            public readonly List<CommandActionData> Actions = new();
        }
        private readonly List<Button> _buttons = new(), _markers = new();
        private readonly List<Image> _targetRings = new(), _targetGlows = new(), _markerTails = new();
        private readonly List<SpriteRenderer> _stageTargetRims = new(), _stageTargetFills = new();
        private Unit _owner;
        private Unit _ultimateOwner;
        private Unit SelectionOwner => _ultimateOwner != null ? _ultimateOwner : _owner;
        private CommandActionData _selected;
        private List<Unit> _candidates = new();
        private int _targetIndex;
        private bool _inputEnabled;
        private bool _markerPlacementClear;
        private readonly List<string> _markerPlacementDiagnostics = new();
        private ActionScheduler Scheduler => GameManager.Instance?.ActionScheduler;

        public CommandBattlePanel(Transform parent)
        {
            _root = UIBuild.Container("CommandBattle", parent);
            UIBuild.Stretch(_root);
            _markerLayer = UIBuild.Container("CommandTargetLayer", _root);
            UIBuild.Stretch(_markerLayer);
            // 모든 Card/Stage 유닛의 독립 Canvas보다 앞. 루트 수명·입력 차단은 그대로 상속한다.
            var markerCanvas = _markerLayer.gameObject.AddComponent<Canvas>();
            markerCanvas.overrideSorting = true;
            markerCanvas.sortingLayerID = SortingLayer.NameToID("CombatHud");
            markerCanvas.sortingOrder = 31000;
            _markerLayer.gameObject.AddComponent<GraphicRaycaster>();
            var group = _root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = true;
            _dock = UIBuild.Container("CommandDock", _root);
            UIBuild.Stretch(_dock);
            _panel = UIBuild.Container("CommandPanel", _dock);
            _panelFade = _panel.gameObject.AddComponent<CanvasGroup>();
            _panelFade.alpha = 0;
            // 패널 크기는 유지하고 아래 10.8px, 전장과는 9px 여유를 둔다.
            UIBuild.Anchor(_panel, new Vector2(.18f, .01f), new Vector2(.82f, .20f));
            _stageFace = UIShapes.StageGlassRect(800,160,14,new Color(34f/255,60f/255,98f/255,.66f),new Color(20f/255,38f/255,64f/255,.74f),rim:new Color(1,1,1,.14f),rimWidth:1,reference:UIShapes.StageSky);
            _stageReady = UIShapes.StageGlassRect(800,160,14,new Color(34f/255,60f/255,98f/255,.66f),new Color(20f/255,38f/255,64f/255,.74f),rim:UITheme.Shield,rimWidth:2,reference:UIShapes.StageSky);
            _cardFace = UIShapes.RoundedRect(14, BaseStageFill, UITheme.Divider, 1);
            _cardReady = UIShapes.RoundedRect(14, BaseStageFill, UITheme.Shield, 2);
            var surface = _surface = UIBuild.Panel("CommandSurface", _panel, UITheme.Surface, cut: 14);
            surface.sprite = UIShapes.RoundedRect(14, UITheme.Surface);
            UIBuild.Stretch(surface.rectTransform);
            _title = UIBuild.Text("CommandTitle", _panel, "", 20, UITheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
            UIBuild.Anchor(_title.rectTransform, new Vector2(.065f,.80f), new Vector2(.29f, .99f));
            _title.fontStyle = FontStyles.Bold;
            _title.font = Resources.Load<TMP_FontAsset>("Font/Maplestory Bold SDF");
            _title.fontSharedMaterial = _title.font.material;
            _portraitFrame = UIBuild.Panel("CurrentPortraitFrame", _panel, Color.white, cut: 14);
            _portraitFrame.sprite = UIShapes.RoundedRect(14, new Color(.11f,.20f,.33f));
            _portraitFrame.type = Image.Type.Sliced;
            _portraitFrame.raycastTarget = false;
            var portraitMask = UIBuild.Panel("CurrentPortraitMask", _portraitFrame.transform, Color.white, cut: 14);
            UIBuild.Stretch(portraitMask.rectTransform);
            portraitMask.sprite = UIShapes.RoundedRect(14,Color.white);
            portraitMask.raycastTarget = false;
            portraitMask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            _portrait = UIBuild.Solid("CurrentPortrait", portraitMask.transform, Color.white);
            UIBuild.Stretch(_portrait.rectTransform);
            _portrait.preserveAspect = true; _portrait.raycastTarget = false;
            var shade = UIBuild.Solid("PortraitShade", portraitMask.transform, Color.white);
            shade.sprite = UIShapes.StageGlassRect(168,78,0,new Color(14f/255,26f/255,46f/255,0),new Color(14f/255,26f/255,46f/255,.94f));
            shade.raycastTarget = false;
            Place(shade.rectTransform,0,0,168,78);
            _title.transform.SetParent(portraitMask.transform,false);
            _manaFill = UIBuild.Bar("PortraitMana",portraitMask.transform,new Color(.55f,.78f,1),new Color(.025f,.055f,.11f,.7f));
            Place((RectTransform)_manaFill.transform.parent,12,10,78,5);
            _manaValue = UIBuild.Text("PortraitManaValue",portraitMask.transform,"",12,UITheme.TextOnDark,TextAlignmentOptions.MidlineRight);
            Place(_manaValue.rectTransform,94,5,62,15);
            _elementBadge = UIBuild.Solid("CurrentElementBadge", _panel, Color.white);
            _elementBadge.sprite = UIShapes.Disc(64,Color.white);
            _elementBadge.raycastTarget = false;
            _element = UIBuild.Solid("CurrentElement", _elementBadge.transform, Color.white);
            UIBuild.Pin(_element.rectTransform, new Vector2(.052f,.895f), new Vector2(18,18), Vector2.zero);
            _element.raycastTarget = false;
            _elementGlass = UIBuild.Solid("CurrentElementGlass", _elementBadge.transform, Color.white);
            _elementGlass.sprite = Entities.View.UnitCardView.CommandElementGlass;
            UIBuild.Stretch(_elementGlass.rectTransform);
            _elementGlass.raycastTarget = false;
            _resources = UIBuild.Text("CommandResources", _panel, "", 18, UITheme.TextSecondary, TextAlignmentOptions.MidlineLeft);
            _resources.fontStyle=FontStyles.Bold;GlassTextShadow(_resources);
            UIBuild.Anchor(_resources.rectTransform,new Vector2(.30f,.80f),new Vector2(.75f,.99f));
            _targetSummary = UIBuild.Text("CurrentTarget", _panel, "", 20, UITheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
            _targetSummary.fontStyle = FontStyles.Bold;
            _targetSummary.textWrappingMode = TextWrappingModes.NoWrap;
            _resources.overflowMode = TextOverflowModes.Ellipsis;
            _title.overflowMode = TextOverflowModes.Ellipsis;
            _previous = UIBuild.Button("PreviousPage", _panel, "‹", () => ChangePage(-1), false, 24);
            _next = UIBuild.Button("NextPage", _panel, "›", () => ChangePage(1), false, 24);
            _cancel = UIBuild.Button("CancelCommand", _panel, "취소 (Esc)", () => Cancel(), false, 18);
            UIBuild.Anchor(_cancel.image.rectTransform, new Vector2(.76f,.80f), new Vector2(.98f,.99f));
            var cancelText=_cancel.GetComponentInChildren<TextMeshProUGUI>();
            Place(cancelText.rectTransform,4,0,42,44);cancelText.text="취소";
            var escape=UIBuild.Solid("EscapeBadge",_cancel.transform,new Color(1,1,1,.15f));
            escape.sprite=UIShapes.RoundedRect(3,Color.white);escape.raycastTarget=false;Place(escape.rectTransform,49,9,39,26);
            _cancelEsc=CompactLabel("EscapeKey",escape.transform,18);UIBuild.Stretch(_cancelEsc.rectTransform);
            _cancelEsc.text="Esc";_cancelEsc.font=_title.font;_cancelEsc.fontSharedMaterial=_title.font.material;_cancelEsc.margin=Vector4.zero;_cancelEsc.alignment=TextAlignmentOptions.Center;
            _actions = UIBuild.Container("Actions", _panel);
            UIBuild.Anchor(_actions, new Vector2(.015f,.04f), new Vector2(.985f,.78f));
            _auto = UIBuild.Button("TopAutoBattle", parent, "자동", ToggleAuto, false, 10);
            _auto.GetComponent<UIButtonStyle>().CustomAppearance = true;
            _auto.transition = Selectable.Transition.None;
            var autoLabel = _auto.GetComponentInChildren<TextMeshProUGUI>();
            autoLabel.name="KeyCap";
            UIBuild.Pin(autoLabel.rectTransform,new Vector2(1,0),new Vector2(25,12),new Vector2(-5,3));
            autoLabel.alignment=TextAlignmentOptions.MidlineRight;
            _autoTrack = UIBuild.Solid("AutoCycle",_auto.transform,Color.white);
            _autoTrack.sprite = UILineIcons.Get(UIIcon.AutoBattle);
            UIBuild.Pin(_autoTrack.rectTransform,new Vector2(.5f,.5f),new Vector2(24,24),Vector2.zero);
            _autoTrack.raycastTarget = false;
            TooltipTrigger.Attach(_auto.gameObject,()=> (Scheduler?.UsesAutomaticCommands??CommandBattle.Automatic)?"자동 전투 켜짐":"자동 전투 꺼짐",
                ()=>new[]{UITooltip.Line.Note("클릭하여 자동 전투를 전환합니다.",UITheme.TextSecondary)},UITheme.Accent);
            _separator = UIBuild.Solid("GroupSeparator",_actions,new Color(1,1,1,.16f)).rectTransform;
            _separator.GetComponent<Image>().raycastTarget = false;
            _instant = UIBuild.Button("InstantUltimate",_actions,"",()=>SelectUltimate(SelectionOwner),false,13.5f);
            _instant.GetComponent<UIButtonStyle>().CustomAppearance = true;
            _instant.transition = Selectable.Transition.None;
            _instantName = CompactLabel("UltimateName",_instant.transform,13.5f);
            ButtonInkBacking(_instant.transform);
            Place(_instantName.rectTransform,8,17,88,24);
            var instantType=CompactLabel("ActionType",_instant.transform,9);
            instantType.gameObject.SetActive(false);
            var instantKind=UIBuild.Solid("InstantKind",_instant.transform,InstantColor);instantKind.sprite=UILineIcons.Get(UIIcon.Burst);instantKind.raycastTarget=false;Place(instantKind.rectTransform,98,30,9,9);
            Place(instantType.rectTransform,98,26,9,16);
            _instantMark=UIBuild.Solid("ManaCostIcon",_instant.transform,new Color(140f/255,200f/255,1));
            _instantMark.sprite=UILineIcons.Get(UIIcon.ManaDrop);_instantMark.raycastTarget=false;Place(_instantMark.rectTransform,8,7,10,10);
            _instantCost=CompactLabel("UltimateCost",_instant.transform,11);
            Place(_instantCost.rectTransform,21,1,85,20);
            TooltipTrigger.Attach(_instant.gameObject,()=>SelectionOwner?.CommandUltimate?.name??"초월기",()=>ActionTooltip(SelectionOwner,SelectionOwner?.CommandUltimate,true),InstantColor).CommandStyle=true;
            DisableNavigation(_instant);
            BindCommandTooltip(_instant);
            DisableNavigation(_auto); DisableNavigation(_cancel);
        }
        private static void DisableNavigation(Button button) => button.navigation = new Navigation { mode = Navigation.Mode.None };
        private static void ClearFocus() => EventSystem.current?.SetSelectedGameObject(null);

        public Button AutoButton => _auto;
        private void ToggleAuto()
        {
            ClearFocus();
            if (!_inputEnabled || CommandBattle.ForceAutomatic) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (DebugMode.SuiteRunning) return;
#endif
            if (SettingsManager.Instance == null) return;
            SettingsManager.Instance.AutoBattle = !SettingsManager.Instance.AutoBattle;
            SettingsManager.Instance.SaveSettings();
            Cancel();
        }
        public bool Cancel()
        {
            if (!_inputEnabled || _selected == null) return false;
            ClearFocus();
            ClearSelection();
            return true;
        }
        private void ClearSelection()
        {
            _selected = null; _ultimateOwner = null; _candidates.Clear();
            HideMarkers();
        }
        public void Tick(bool foregroundClear) => Tick(foregroundClear, Input.GetKeyDown);

        private void Tick(bool foregroundClear, System.Func<KeyCode, bool> keyDown)
        {
            bool battle = GameManager.Instance?.gameState == BaseEnums.GameState.RoundInProgress;
            _root.gameObject.SetActive(battle);
            _auto.gameObject.SetActive(battle);
            _inputEnabled = battle && foregroundClear && !BattleHud.IsPaused;
            if (!battle) { _selected = null; _owner = null; _ultimateOwner = null; HideMarkers(); return; }
            bool automatic = Scheduler?.UsesAutomaticCommands ?? CommandBattle.Automatic;
            var owner = Scheduler?.IsWaitingForCommand == true && !automatic ? Scheduler.CommandOwner : null;
            if (_owner != owner) { _owner = owner; if (_ultimateOwner == null) _selected = null; }
            if (_ultimateOwner != null && (!_ultimateOwner.IsOnField || !_ultimateOwner.CanCastUltimateCode() || automatic)) ClearSelection();
            _auto.GetComponentInChildren<TextMeshProUGUI>(true).text = "자동";
            _auto.interactable = _inputEnabled && !CommandBattle.ForceAutomatic;
            Skin(_surface); Skin(_cancel.image);
            _auto.image.sprite = UIShapes.StageGlassRect(52,52,10,automatic?new Color(.953f,.851f,.561f,.22f):new Color(1,1,1,.08f),automatic?new Color(.953f,.851f,.561f,.22f):new Color(1,1,1,.08f),rim:automatic?new Color(.953f,.851f,.561f,.9f):Color.clear,rimWidth:1.5f,reference:UIShapes.StageNavigation);
            _auto.image.color = Color.white;
            _cancel.GetComponent<UIButtonStyle>().CustomAppearance = true;
            _cancel.transition = Selectable.Transition.None;
            _cancel.GetComponentInChildren<TextMeshProUGUI>().color = PrimaryInk;
            _cancel.GetComponentInChildren<TextMeshProUGUI>().text = "취소";
            // 넓은 패널용 Stage 스프라이트 대신 기존 둥근 버튼 부품을 쓴다.
            _cancel.image.sprite = CancelFace;
            _cancel.image.type = Image.Type.Sliced;
            _auto.GetComponentInChildren<TextMeshProUGUI>(true).color = PrimaryInk;
            _auto.GetComponent<UIButtonStyle>().LightFeedback = StageTheme;
            _cancel.GetComponent<UIButtonStyle>().LightFeedback = StageTheme;
            _autoTrack.color = automatic ? new Color(.953f,.851f,.561f) : Color.white;
            _auto.GetComponentInChildren<TextMeshProUGUI>(true).color = automatic ? UITheme.Shield : Color.white;
            bool visible = SelectionOwner != null;
            _panelFade.alpha = Mathf.MoveTowards(_panelFade.alpha,visible?1:0,Time.unscaledDeltaTime/.12f);
            _panelFade.blocksRaycasts = _panelFade.interactable = visible && _inputEnabled;
            _panel.gameObject.SetActive(visible || _panelFade.alpha>0);
            if (!visible) { HideMarkers(); return; }
            RenderCommands(SelectionOwner);
            if (_selected != null)
            {
                _candidates = SelectionOwner.CommandCandidates(_selected);
                if (_candidates.Count == 0 || _ultimateOwner == null && !_owner.CanUseCommand(_selected, out _)) { Cancel(); return; }
                _targetIndex = Mathf.Clamp(_targetIndex, 0, _candidates.Count - 1);
                ShowMarkers();
            }
            else HideMarkers();
            if (!_inputEnabled) return;
            if (_ultimateOwner == null)
            {
                for (int i = 0; i < PageSize; ++i)
                    if (keyDown((KeyCode)((int)KeyCode.Alpha1 + i))) { Choose(i); return; }
                if (keyDown(KeyCode.PageUp)) ChangePage(-1);
                if (keyDown(KeyCode.PageDown)) ChangePage(1);
                if (keyDown(KeyCode.F) && _owner?.CommandData(31010) is { } surge && _owner.CanUseCommand(surge, out _))
                { Cancel(); Scheduler.SubmitCommand(surge, _owner); return; }
                if (keyDown(KeyCode.R) && CanSelectUltimate(_owner)) { SelectUltimate(_owner); return; }
            }
            if (_selected == null) return;
            int previousTarget=_targetIndex;
            if (keyDown(KeyCode.LeftArrow)) _targetIndex = (_targetIndex + _candidates.Count - 1) % _candidates.Count;
            if (keyDown(KeyCode.RightArrow)) _targetIndex = (_targetIndex + 1) % _candidates.Count;
            if(previousTarget!=_targetIndex) ShowMarkers();
            if (keyDown(KeyCode.Return) || keyDown(KeyCode.KeypadEnter)) Confirm();
        }

        // 좌표는 1920×1080 Canvas 기준. 판정과 별도로 표시만 배치한다.
        private static void Place(RectTransform rect,float x,float y,float width,float height)
        {
            rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.zero;
            rect.sizeDelta=new Vector2(width,height); rect.anchoredPosition=new Vector2(x,y);
        }
        private static TextMeshProUGUI CompactLabel(string name,Transform parent,float size)
        {
            var text=UIBuild.Text(name,parent,"",size,new Color(.94f,.97f,1),TextAlignmentOptions.MidlineLeft);
            text.textWrappingMode=TextWrappingModes.NoWrap; text.overflowMode=TextOverflowModes.Ellipsis;
            text.raycastTarget=false; text.fontStyle=FontStyles.Bold;
            text.enableAutoSizing=false;text.fontSize=text.fontSizeMin=text.fontSizeMax=size;
            GlassTextShadow(text);
            return text;
        }
        private static void GlassTextShadow(TextMeshProUGUI text)
        {
            // 월드 글자의 기존 TMP underlay 문법. 공유 폰트 재질은 바꾸지 않는다.
            var material=text.fontMaterial;
            material.EnableKeyword("UNDERLAY_ON");
            material.SetColor("_UnderlayColor",new Color(.025f,.055f,.09f,1));
            material.SetFloat("_UnderlayOffsetX",.22f);material.SetFloat("_UnderlayOffsetY",-.24f);
            material.SetFloat("_UnderlayDilate",.12f);material.SetFloat("_UnderlaySoftness",.05f);
            text.UpdateMeshPadding();
        }
        private static void ButtonInkBacking(Transform button)
        {
            var backing=UIBuild.Solid("ButtonInkBacking",button,Color.white);
            UIBuild.Stretch(backing.rectTransform);backing.raycastTarget=false;
            backing.sprite=UIShapes.StageGlassRect(112,44,8,new Color(.025f,.055f,.09f,.45f),new Color(.025f,.055f,.09f,.45f),reference:UIShapes.StagePanel);
            backing.transform.SetAsFirstSibling();
        }
        private void BindCommandTooltip(Button button)
        {
            var trigger = button.GetComponent<TooltipTrigger>();
            trigger.CommandAnchor = () => new Vector2(ScreenRect(button.image.rectTransform).center.x, ScreenRect(_panel).yMax + 8);
            trigger.CommandObstacles = _commandObstacles;
        }

        private void LayoutCommandPortrait(float scale)
        {
            _commandObstacles.Clear();
            var camera = Camera.main;
            var grid = GridManager.Instance;
            if (StageTheme && camera != null && grid != null)
            {
                AddHudRects(grid.heroList);
                AddHudRects(grid.enemyList);
            }
            // 명령 막대와 전장은 고정하고 발밑 상태 줄 아래에서 초상만 비율을 유지해 맞춘다.
            var panel = ScreenRect(_panel);
            float left = panel.xMin + 14 * scale, right = left + 168 * scale;
            float height = 210;
            foreach (var hud in _commandObstacles)
                if (hud.xMin < right + 8 && hud.xMax > left - 8)
                    height = Mathf.Min(height, (hud.yMin - 8 - panel.yMin) / scale - 10);
            Place(_portraitFrame.rectTransform, 14, 10, 168, Mathf.Max(78, height));
            _commandObstacles.Add(ScreenRect(_portraitFrame.rectTransform));
            AddChrome("TopStatusBar/Navigation");
            AddChrome("DamageMeter");

            void AddHudRects(List<Unit> units)
            {
                foreach (var unit in units)
                {
                    if (unit == null || !unit.IsOnField || unit.currentCell == null) continue;
                    var rect = unit.currentCell.Card.CommandMarkerHudScreenRect(camera);
                    if (rect.width > 0 && rect.height > 0) _commandObstacles.Add(rect);
                }
            }
            void AddChrome(string path)
            {
                if (_root.parent.Find(path) is RectTransform rect && rect.gameObject.activeInHierarchy)
                    _commandObstacles.Add(ScreenRect(rect));
            }
        }

        private Sprite Bust(Unit owner)
        {
            string key=owner.PortraitPath;
            if(_busts.TryGetValue(key,out var crop))return crop;
            var original=SpriteResource.LoadPortrait(key);
            if(original==null)return null;
            var r=original.rect; float center=PortraitCenters.GetValueOrDefault(owner.ID,PortraitCenter);
            // 시안: 원본을330px 정사각으로 놓고 x중심·위10px에서168×210만 취한다.
            float scale=r.width/330f;
            var frame=new Rect(r.x+Mathf.Clamp(center*r.width-84*scale,0,r.width-168*scale),r.y+r.height-220*scale,168*scale,210*scale);
            crop=Sprite.Create(original.texture,frame,new Vector2(.5f,.5f),original.pixelsPerUnit);
            crop.name=owner.ID+"_CommandBust"; _busts[key]=crop; return crop;
        }
        private string ShortReason(Unit owner,CommandActionData action,string reason) => reason switch {
            "자원 부족" => (action.cost==CommandCost.Stack?"스택 ":"마나 ")+owner.ManaCurr+"/"+action.amount,
            "주문 슬롯 부족" => "슬롯 부족",
            "충전 없음" => "사용함",
            "이번 차례 사용 불가" => "사용함",
            _ => reason };
        private static string CostIcons(Unit owner,CommandActionData a)
        {
            if(a==null)return "";
            if(a.code==32000) return "마나 "+(20*Codes.Command.ArcaneCommands.RecoverableSlots(owner));
            if(a.kind=="Normal" && a.code is >=31000 and <32000)
            {
                int left=Codes.Command.MartialCommands.Remaining(owner,a);
                if(left>=0) return "전투 "+left+"회";
            }
            return a.cost switch {
                CommandCost.SpellSlot when a.amount>0 => "<color=#F3ECFF>● "+a.amount+"</color>",
                CommandCost.Mana when a.amount>0 => "<color=#B6DFFF>"+a.amount+"</color>",
                CommandCost.Stack when a.amount>0 => "<color=#B6DFFF>◇ "+a.amount+"</color>",
                CommandCost.ShortRest or CommandCost.LongRest when a.charges>0 => "<color=#F3D98F>"+owner.CommandCharges(a)+"/"+a.charges+"</color>",
                _ => "" };
        }
        private IReadOnlyList<UITooltip.Line> ActionTooltip(Unit owner,CommandActionData a,bool ultimate=false)
        {
            if(owner==null||a==null)return new UITooltip.Line[0];
            string cost=Cost(owner,a);
            if(ultimate)cost=(owner.UltimateResourceType==BaseEnums.UltimateResourceType.Stack?"스택 ":"마나 ")+owner.UltimateManaRequired+" ("+owner.ManaCurr+" → "+Mathf.Max(0,owner.ManaCurr-owner.UltimateManaRequired)+")";
            else if(a.cost==CommandCost.SpellSlot)cost="주문 슬롯 "+a.amount+" ("+owner.SpellSlotsRemaining+" → "+Mathf.Max(0,owner.SpellSlotsRemaining-a.amount)+")";
            else if(a.cost is CommandCost.Mana or CommandCost.Stack)cost+=(" ("+owner.ManaCurr+" → "+Mathf.Max(0,owner.ManaCurr-a.amount)+")");
            else if(Unit.IsRestCommand(a))cost+=(" → "+Mathf.Max(0,owner.CommandCharges(a)-1));
            if (!ultimate && a.code == 32000) cost = "마나 " + (20 * Codes.Command.ArcaneCommands.RecoverableSlots(owner));
            if (!ultimate && a.code is >= 31000 and < 32000)
            {
                int left = Codes.Command.MartialCommands.Remaining(owner, a);
                int cooldown = Codes.Command.MartialCommands.Cooldown(owner, a);
                if (left >= 0) cost = "이번 전투 " + left + "회 남음";
                if (cooldown > 0) cost = "재사용 대기 " + cooldown + "턴";
            }
            string type = ultimate ? "즉시 · 초월기" : a.actionSurge ? "행동 폭증" : a.code switch
            {
                >= 31000 and <= 31002 => "공용", >= 31003 and < 32000 => "마셜",
                >= 32000 and < 33000 => "아케인", >= 33001 and < 34000 => "디바인", _ => "고유 행동"
            };
            if (!ultimate && (a.code is >= 31000 and < 32000 or 33011) && a.target == CommandTarget.EnemySingle)
                type += owner.IsRangedWeapon ? " · 원거리" : " · 근거리";
            string description = ArcaneCommands.Description(a, owner.ArcaneBranch, owner.ArcaneLevel);
            return new[]{new UITooltip.Line("종류",type,InstantColor),new UITooltip.Line("비용",cost,UITheme.TextOnDark),new UITooltip.Line("대상",Range(a),UITheme.TextOnDark),new UITooltip.Line("효과",description,UITheme.TextOnDark)};
        }
        private void RenderCommands(Unit current)
        {
            _groups.Clear();
            if (_pageOwner != current) { _pageOwner = current; _page = 0; }
            _page = Mathf.Clamp(_page,0,Pages-1);
            var main=new CommandGroup { Kind="main" };
            for (int i = _page * PageSize; i < Mathf.Min(current.CommandActions.Count, (_page+1)*PageSize); i++)
                main.Actions.Add(current.CommandActions[i]);
            _groups.Add(main);
            var instant=new CommandGroup { Kind="instant" };
            if(current.ActiveUltimateCode!=null)instant.Actions.Add(current.CommandUltimate);
            if(instant.Actions.Count>0)_groups.Add(instant);
            int columns=Mathf.Clamp(current.CommandActions.Count,1,PageSize);
            float mainWidth=columns*112+(columns-1)*5;
            float groupWidth=mainWidth+(instant.Actions.Count>0?13+112:0);
            int rows=Mathf.CeilToInt(main.Actions.Count/(float)columns);
            float height=91+Mathf.Max(0,rows-1)*49;
            float width=200+groupWidth+16+92+16;
            _panel.anchorMin=_panel.anchorMax=new Vector2(.5f,0);_panel.pivot=new Vector2(.5f,0);
            _panel.sizeDelta=new Vector2(width,height);_panel.anchoredPosition=new Vector2(0,12);
            float panelScale = Mathf.Max(.01f, ScreenRect(_panel).height / height);
            LayoutCommandPortrait(panelScale);
            Place(_title.rectTransform,12,24,144,22);_title.fontSize=18;_title.GetComponent<UIScaledText>().BaseSize=18;_title.text=current.UnitName;_title.color=UITheme.TextOnDark;
            _portrait.sprite=Bust(current);_portrait.enabled=_portrait.sprite!=null;
            _elementBadge.gameObject.SetActive(false);
            bool ready=current.UltimateResourceType!=BaseEnums.UltimateResourceType.Passive&&current.ActiveUltimateCode!=null&&current.ManaCurr>=current.UltimateManaRequired;
            _manaFill.fillAmount=current.ManaMax>0?Mathf.Clamp01((float)current.ManaCurr/current.ManaMax):0;
            _manaFill.color=ready?InstantColor:new Color(140f/255,200f/255,1);
            _manaValue.text=current.ManaCurr+"/"+current.ManaMax;
            Place(_actions,200,11+(rows-1)*49,groupWidth,44);_actions.gameObject.SetActive(true);
            _resources.text=current==Scheduler.CommandOwner&&Scheduler.IsWaitingForCommand
                ? $"행동 {Scheduler.CommandChoicesRemaining}/{Scheduler.CommandChoicesTotal}" : "◇";
            if (Pages > 1) _resources.text += $"     {_page+1} / {Pages} 쪽";
            _resources.color=new Color(210f/255,1,246f/255);
            bool paging = Pages > 1 && _selected == null && _ultimateOwner == null;
            _previous.gameObject.SetActive(paging); _next.gameObject.SetActive(paging);
            Place(_previous.image.rectTransform,width-108,12,43,44);
            Place(_next.image.rectTransform,width-59,12,43,44);
            if(current.SpellSlotsMax>0)_resources.text+="   <color=#F3ECFF>슬롯 "+new string('●',current.SpellSlotsRemaining)+new string('○',current.SpellSlotsMax-current.SpellSlotsRemaining)+"</color>";
            Place(_resources.rectTransform,200,height-30,groupWidth,20);_resources.GetComponent<UIScaledText>().BaseSize=12;_resources.GetComponent<UIScaledText>().Apply();_resources.enableAutoSizing=false;_resources.fontSize=_resources.fontSizeMin=_resources.fontSizeMax=12;
            _cancel.gameObject.SetActive(_selected!=null);
            // 작은 HUD에서도 화면 기준 하단 여백 12px(1080p)를 확보한다.
            float cancelInset = Mathf.Max(12, 12 * Screen.height / 1080f / panelScale);
            Place(_cancel.image.rectTransform,width-108,cancelInset,92,44);
            FitCancelLabel();
            _targetSummary.gameObject.SetActive(_selected!=null&&_candidates.Count>0);
            _separator.gameObject.SetActive(instant.Actions.Count>0);Place(_separator,mainWidth+6,4,1,36);
            _instant.gameObject.SetActive(instant.Actions.Count>0);Place(_instant.image.rectTransform,mainWidth+13,0,112,44);
            _instant.interactable=CanSelectUltimate(current);
            _instantName.color=Color.white;_instantName.text=current.CommandUltimate?.name??"초월기";FitActionName(_instantName);
            _instantCost.text=ready?(current.UltimateManaRequired>0?"<color=#B6DFFF>"+current.UltimateManaRequired+"</color>":""):
                current.UltimateResourceType==BaseEnums.UltimateResourceType.Passive?"상시형":current.ManaCurr+"/"+current.UltimateManaRequired;
            if(ready&&current.UltimateResourceType==BaseEnums.UltimateResourceType.Stack)_instantCost.text="<color=#B6DFFF>◇ "+current.UltimateManaRequired+"</color>";
            if(!_instant.interactable) _instantCost.text = current.UltimateResourceType==BaseEnums.UltimateResourceType.Passive?"상시형":Scheduler.HasUltimateReserved(current)?"예약 중":current.isControlled?"행동 불가":current.ActiveUltimateCode?.HasValidTarget()!=true?"대상 없음":!ready?current.ManaCurr+"/"+current.UltimateManaRequired:!_inputEnabled?"입력 차단":"준비 중";
            _instantMark.gameObject.SetActive(_instant.interactable&&current.UltimateResourceType==BaseEnums.UltimateResourceType.Mana&&current.UltimateManaRequired>0);
            Place(_instantCost.rectTransform,_instant.interactable?21:8,1,_instant.interactable?85:98,20);
            var ig=_instant.GetComponent<CanvasGroup>();if(ig==null)ig=_instant.gameObject.AddComponent<CanvasGroup>();ig.alpha=_instant.interactable?1:.5f;
            bool hot=_instant.interactable&&(_instant.GetComponent<UIButtonStyle>().IsHovered||_ultimateOwner==current);
            var instantRim=InstantColor;instantRim.a=_instant.interactable?1:.3f;
            Color instantTop=hot?new Color(1,1,1,.22f):_instant.interactable?new Color(.894f,.745f,.365f,.32f):new Color(1,1,1,.11f);
            Color instantBottom=hot?new Color(1,1,1,.09f):_instant.interactable?new Color(.894f,.745f,.365f,.12f):new Color(1,1,1,.04f);
            _instant.image.sprite=UIShapes.StageGlassRect(112,44,8,instantTop,instantBottom,rim:instantRim,rimWidth:_instant.interactable?1.5f:1,reference:UIShapes.StagePanel);
            _instant.image.color=Color.white;
            while(_buttons.Count<main.Actions.Count)
            {
                int at=_buttons.Count;var button=UIBuild.Button("Action"+at,_actions,"",()=>Choose(at),false,13.5f);_buttons.Add(button);
                // 빈 버튼은 기본 Label을 만들지 않으므로 아래 전용 줄만 생성한다.
                button.GetComponent<UIButtonStyle>().CustomAppearance=true;button.transition=Selectable.Transition.None;DisableNavigation(button);
                var labels=new[]{CompactLabel("Name",button.transform,13.5f),CompactLabel("Cost",button.transform,12),CompactLabel("Target",button.transform,12),CompactLabel("Description",button.transform,12),CompactLabel("UnavailableReason",button.transform,11)};
                _actionLabels.Add(labels);labels[2].gameObject.SetActive(false);labels[3].gameObject.SetActive(false);
                Place(labels[0].rectTransform,27,17,73,24);Place(labels[1].rectTransform,27,1,78,20);Place(labels[4].rectTransform,27,1,78,20);
                var surface=UIBuild.Solid("ActionStateSurface",button.transform,Color.white);UIBuild.Stretch(surface.rectTransform);surface.raycastTarget=false;surface.transform.SetAsFirstSibling();_actionSurfaces.Add(surface);
                ButtonInkBacking(button.transform);
                var rim=UIBuild.Solid("ActionStateRim",button.transform,Color.white);UIBuild.Stretch(rim.rectTransform);rim.raycastTarget=false;_actionRims.Add(rim);_actionRimColors.Add(MainColor);
                var compatibilityChips=new Image[2];
                for(int c=0;c<2;c++) {compatibilityChips[c]=UIBuild.Solid(c==0?"CostChip":"TargetChip",button.transform,Color.clear);compatibilityChips[c].raycastTarget=false;Place(compatibilityChips[c].rectTransform,0,0,0,0);}
                _actionChips.Add(compatibilityChips);
                var costMark=UIBuild.Solid("CostIcon",button.transform,Color.white);costMark.raycastTarget=false;Place(costMark.rectTransform,27,7,10,10);_costMarks.Add(costMark);
                var key=UIBuild.Solid("KeyCap",button.transform,Color.white);key.sprite=UIShapes.RoundedRect(3,Color.white);key.raycastTarget=false;Place(key.rectTransform,8,24,14,14);_keycaps.Add(key);
                var keyText=CompactLabel("Shortcut",key.transform,10);UIBuild.Stretch(keyText.rectTransform);keyText.font=_title.font;keyText.fontSharedMaterial=keyText.font.material;keyText.overflowMode=TextOverflowModes.Overflow;keyText.alignment=TextAlignmentOptions.Center;keyText.color=new Color(.07f,.13f,.2f);keyText.text=at<PageSize?(at+1).ToString():"";FitKeycap(key);
                var type=CompactLabel("ActionType",button.transform,9);type.text="◆";type.color=MainColor;Place(type.rectTransform,98,26,9,16);
                TooltipTrigger.Attach(button.gameObject,()=>VisibleAction(at)?.name??"행동",()=>ActionTooltip(SelectionOwner,VisibleAction(at)),InstantColor).CommandStyle=true;
                BindCommandTooltip(button);
            }
            for(int i=0;i<_buttons.Count;i++)
            {
                var b=_buttons[i];b.gameObject.SetActive(i<main.Actions.Count);if(i>=main.Actions.Count)continue;
                var action=main.Actions[i];bool available=current.CanUseCommand(action,out string reason);
                b.interactable=_inputEnabled&&available;
                // 각 쪽에서 1~6 단축키를 다시 사용한다.
                Place(b.image.rectTransform,(i%columns)*117,-(i/columns)*49,112,44);
                var labels=_actionLabels[i];labels[0].color=Color.white;labels[0].text=action.name;FitActionName(labels[0]);labels[1].text=CostIcons(current,action);
                string blocked=!available?ShortReason(current,action,reason):!_inputEnabled?(BattleHud.IsPaused?"일시정지 중":"입력 차단"):"";
                labels[4].text=blocked;labels[4].gameObject.SetActive(blocked.Length>0);labels[4].color=Color.white;
                labels[1].gameObject.SetActive(blocked.Length==0&&labels[1].text.Length>0);
                bool costIcon=action.amount>0&&action.cost==CommandCost.Mana||Unit.IsRestCommand(action)&&action.charges>0;
                _costMarks[i].gameObject.SetActive(costIcon&&blocked.Length==0);
                _costMarks[i].sprite=UILineIcons.Get(Unit.IsRestCommand(action)?UIIcon.Rest:UIIcon.ManaDrop);
                _costMarks[i].color=Unit.IsRestCommand(action)?InstantColor:new Color(140f/255,200f/255,1);
                Place(labels[1].rectTransform,costIcon?39:27,1,costIcon?66:78,20);
                ApplyActionPresentation(i,!b.interactable?"disabled":_selected==action?"targeting":"active");
            }
        }

        // 키보드 포커스(selected)와 실제 명령 대상 선택(targeting)을 분리한다.
        private void ApplyActionPresentation(int index, string state)
        {
            bool disabled=state=="disabled";
            var style=_buttons[index].GetComponent<UIButtonStyle>();
            bool hot=!disabled&&(style.IsHovered||state is "selected" or "targeting"||EventSystem.current?.currentSelectedGameObject==_buttons[index].gameObject);
            var tint=MainColor;tint.a=.3f;Color rim=hot?InstantColor:tint;
            _buttons[index].image.color=Color.clear;
            _actionSurfaces[index].sprite=UIShapes.StageGlassRect(112,44,8,new Color(1,1,1,hot?.22f:.11f),new Color(1,1,1,hot?.09f:.04f),reference:UIShapes.StagePanel);
            _actionSurfaces[index].color=Color.white;
            _actionRims[index].sprite=UIShapes.StageGlassRect(112,44,8,Color.clear,Color.clear,rim:rim,rimWidth:hot?1.5f:1);
            _actionRims[index].color=Color.white;_actionRimColors[index]=rim;
            _keycaps[index].color=hot?InstantColor:Color.white;
            var group=_buttons[index].GetComponent<CanvasGroup>();if(group==null)group=_buttons[index].gameObject.AddComponent<CanvasGroup>();group.alpha=disabled?.5f:1;
            style.LightFeedback=false;
        }

        private static void FitActionName(TextMeshProUGUI text)
        {
            var scaled=text.GetComponent<UIScaledText>();
            scaled.BaseSize=13.5f;scaled.MinimumBaseSize=11.5f;scaled.Apply();
            text.enableAutoSizing=false;text.fontSizeMax=13.5f;text.fontSizeMin=11.5f;
            text.fontSize=13.5f;
            while(text.fontSize>11.5f&&text.GetPreferredValues(text.text).x>text.rectTransform.rect.width)text.fontSize=Mathf.Max(11.5f,text.fontSize-.05f);
            text.overflowMode=TextOverflowModes.Ellipsis;
        }
        private void LayoutCompactTargetHeader()
        {
            UpdateTargetSummary();
            float resourceWidth=_resources.GetPreferredValues(_resources.text).x;
            Place(_resources.rectTransform,200,_panel.rect.height-30,resourceWidth,20);
            float left=200+resourceWidth+12;
            // 작은 HUD에서도 글리프 하한을 맞춘 한 줄이 TMP의 줄 높이 안에 들어가야 한다.
            float scale = ScreenRect(_panel).height / _panel.rect.height;
            float lineHeight = Mathf.Clamp(20 / Mathf.Max(.01f, scale), 20, 27);
            Place(_targetSummary.rectTransform,left,_panel.rect.height-30,_panel.rect.width-left-16,lineHeight);
            _targetSummary.alignment=TextAlignmentOptions.MidlineRight;
        }
        private static void FitKeycap(Image cap)
        {
            var text = cap.GetComponentInChildren<TextMeshProUGUI>();
            text.enableAutoSizing = false;
            text.ForceMeshUpdate();
            if(text.textInfo.characterCount!=1) return;
            var c=text.textInfo.characterInfo[0];
            if(c.textElement?.glyph==null) return;
            float inkHeight=c.textElement.glyph.metrics.height*c.scale;
            if(inkHeight>0) text.fontSize *= cap.rectTransform.rect.height*.575f/inkHeight;
            text.ForceMeshUpdate();
        }
        private static void BalanceChipLabel(TextMeshProUGUI text)
        {
            // 실제 글리프 경계의 좌우 여백을 맞춘다. 폰트 bearing을 선호 폭으로 오인하지 않는다.
            text.margin = new Vector4(8,0,8,0);
            text.rectTransform.ForceUpdateRectTransforms();
            text.ForceMeshUpdate();
            if (!HasChipInk(text)) return;
            var bounds=text.textBounds; var rect=text.rectTransform.rect;
            float shift=rect.center.x-bounds.center.x;
            text.margin += new Vector4(shift,0,-shift,0);
            text.ForceMeshUpdate();
        }
        private static bool HasChipInk(TextMeshProUGUI text) =>
            text.isActiveAndEnabled && !text.isTextTruncated && !text.isTextOverflowing &&
            text.textInfo.characterInfo.Take(text.textInfo.characterCount).Any(c=>c.isVisible) &&
            text.textBounds.size.x>0 && text.textBounds.size.y>0;
        private static float IntersectionArea(Rect a,Rect b) =>
            Mathf.Max(0,Mathf.Min(a.xMax,b.xMax)-Mathf.Max(a.xMin,b.xMin))*
            Mathf.Max(0,Mathf.Min(a.yMax,b.yMax)-Mathf.Max(a.yMin,b.yMin));
        private static float Contrast(Color a,Color b)
        {
            float L(Color c) => .2126f*Mathf.GammaToLinearSpace(c.r)+.7152f*Mathf.GammaToLinearSpace(c.g)+.0722f*Mathf.GammaToLinearSpace(c.b);
            float x=L(a),y=L(b); return (Mathf.Max(x,y)+.05f)/(Mathf.Min(x,y)+.05f);
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // 실제 자동 판정과 렌더 상태를 함께 검사한다. 상호작용은 기존 이벤트/Choose 경로를 쓴다.

        internal bool DebugCompactLayout(out string actual)
        {
            var details=new List<string>();float scale=ScreenRect(_panel).width/_panel.rect.width;var p=ScreenRect(_portraitFrame.rectTransform);
            bool pass=Mathf.Abs(p.width-168*scale)<.5f && p.height>=78*scale-.5f && p.height<=210*scale+.5f && Mathf.Abs(p.yMin-ScreenRect(_panel).yMin-10*scale)<.5f && _portrait.sprite!=null && _title.text==SelectionOwner.UnitName;
            for(int i=0;i<_buttons.Count;i++) {
                if(!_buttons[i].gameObject.activeInHierarchy)continue;
                var rect=ScreenRect(_buttons[i].image.rectTransform);var labels=_actionLabels[i];
                bool size=Vector2.Distance(rect.size,new Vector2(112,44)*scale)<.5f;
                bool zero=CostIcons(SelectionOwner,VisibleAction(i)).Length>0||!labels[1].gameObject.activeSelf;
                bool disabled=_buttons[i].interactable||_buttons[i].GetComponent<CanvasGroup>().alpha==.5f&&labels[4].gameObject.activeSelf&&labels[4].text.Length>0;
                bool key=_keycaps[i].GetComponentInChildren<TextMeshProUGUI>().text==(i+1).ToString();
                var texture=_actionRims[i].sprite.texture;var l=texture.GetPixel(0,texture.height/2);var r=texture.GetPixel(texture.width-1,texture.height/2);var t=texture.GetPixel(texture.width/2,texture.height-1);var b=texture.GetPixel(texture.width/2,0);
                bool rim=l==r&&t==b&&l==t;
                pass &= size&&zero&&disabled&&key&&rim;
                if(i>0)pass &= Mathf.Abs(rect.xMin-ScreenRect(_buttons[i-1].image.rectTransform).xMax-5*scale)<.5f;
                details.Add($"{i}: rect={rect}; zeroHidden={zero}; disabled={disabled}; key={key}; rim4Equal={rim}; reason={labels[4].text}");
            }
            if(_instant.gameObject.activeSelf)pass &= Mathf.Abs(ScreenRect(_instant.image.rectTransform).xMin-ScreenRect(_buttons[Mathf.Min(PageSize,SelectionOwner.CommandActions.Count)-1].image.rectTransform).xMax-13*scale)<.5f;
            pass &= _resources.text.Contains("슬롯")==(SelectionOwner.SpellSlotsMax>0);
            actual=$"portrait={p}; panel={ScreenRect(_panel)}; "+string.Join(" | ",details);return pass;
        }
        internal bool DebugFix1Layout(out string actual)
        {
            var buttonRects=_buttons.Where(b=>b.gameObject.activeInHierarchy).Select(b=>ScreenRect(b.image.rectTransform)).ToList();
            if(_instant.gameObject.activeInHierarchy)buttonRects.Add(ScreenRect(_instant.image.rectTransform));
            if(_cancel.gameObject.activeInHierarchy)buttonRects.Add(ScreenRect(_cancel.image.rectTransform));
            float overlap=0;for(int i=0;i<buttonRects.Count;i++)for(int j=i+1;j<buttonRects.Count;j++)overlap+=IntersectionArea(buttonRects[i],buttonRects[j]);
            bool pass=overlap==0&&Mathf.Abs(_panel.rect.height-91)<.5f;
            string header="inactive",cancel="inactive";
            if(DebugTargeting){pass &= TargetSummaryReadable(out header);pass &= DebugCancelReadability(out cancel);}
            actual=$"panel={ScreenRect(_panel)}; buttonIntersectionPx2={overlap}; header={header}; cancel={cancel}";return pass;
        }
        internal string DebugMeasureNames(Unit unit)
        {
            var labels=new[]{_actionLabels[0][0],_instantName};var rows=new List<string>();
            for(int kind=0;kind<2;kind++) {
                var source=labels[kind];var canvas=UIBuild.Canvas("Fix1NameMeasure",950);
                var text=UIBuild.Text("NameMeasure",canvas.transform,"",13.5f,Color.white);var go=text.gameObject;
                text.font=source.font;text.fontStyle=source.fontStyle;text.fontSharedMaterial=source.fontSharedMaterial;text.textWrappingMode=TextWrappingModes.NoWrap;
                Place(text.rectTransform,0,0,kind==0?73:88,24);
                var names=kind==0?unit.CommandActions.Select(a=>a.name):new[]{unit.CommandUltimate?.name};
                foreach(var name in names.Where(n=>!string.IsNullOrEmpty(n))) {
                    text.text=name;FitActionName(text);Canvas.ForceUpdateCanvases();text.ForceMeshUpdate(true,true);
                    rows.Add($"{unit.ID}|{unit.UnitName}|{(kind==0?"일반":"초월")}|{name}|font={text.fontSize:F2}|ellipsis={text.isTextTruncated}|unmeasured={text.textInfo.characterCount==0}|glyphs={text.textInfo.characterCount}|width={text.rectTransform.rect.width:F2}");
                }
                Object.Destroy(go);
            }
            return string.Join("\n",rows);
        }
        internal bool DebugPanelClear(Rect rect,out string actual)
        {
            float overlap=DebugCommandVisible?IntersectionArea(rect,ScreenRect(_actions)):0;
            float cancel=DebugCommandVisible&&_cancel.gameObject.activeInHierarchy?IntersectionArea(rect,ScreenRect(_cancel.image.rectTransform)):0;
            actual=$"visible={DebugCommandVisible}; rect={rect}; actionOverlapPx2={overlap:R}; cancelOverlapPx2={cancel:R}";
            return overlap==0&&cancel==0;
        }
        internal bool DebugCommandVisible => _panel.gameObject.activeInHierarchy&&_panelFade.alpha>0;
        internal void DebugTooltip(int index)
        {
            _buttons[index].GetComponent<TooltipTrigger>().OnPointerEnter(new PointerEventData(EventSystem.current));
        }
        internal bool DebugAutomaticRendered(bool expected, out string actual)
        {
            string label = _auto.GetComponentInChildren<TextMeshProUGUI>().text;
            bool gold = _autoTrack.color == new Color(.953f,.851f,.561f);
            actual = $"scheduler={Scheduler.UsesAutomaticCommands}; label={label}; gold={gold}; track={_autoTrack.color}";
            return Scheduler.UsesAutomaticCommands==expected && label=="자동" && gold==expected;
        }
        internal void DebugInteraction(string state)
        {
            var button = _buttons[0];
            if(state!="press")button.GetComponent<UIButtonStyle>().OnPointerUp(new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left});
            if(state=="press"){var e=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left};button.GetComponent<UIButtonStyle>().OnPointerEnter(e);button.GetComponent<UIButtonStyle>().OnPointerDown(e);}
            else if(state=="hover") button.GetComponent<UIButtonStyle>().OnPointerEnter(new PointerEventData(EventSystem.current));
            else if(state=="leave") button.GetComponent<UIButtonStyle>().OnPointerExit(new PointerEventData(EventSystem.current));
            else if(state=="selected") EventSystem.current?.SetSelectedGameObject(button.gameObject);
            else if(state=="targeting") Choose(0);
            else { button.GetComponent<UIButtonStyle>().OnPointerExit(new PointerEventData(EventSystem.current)); ClearFocus(); ClearSelection(); }
        }
        internal bool DebugRestPresentation(out string actual)
        {
            bool pass=true;int count=0;var details=new List<string>();
            for(int i=0;i<SelectionOwner.CommandActions.Count;i++) {
                var action=SelectionOwner.CommandActions[i];if(!Unit.IsRestCommand(action))continue;count++;
                var label=_actionLabels[i][1];label.ForceMeshUpdate();var lines=ActionTooltip(SelectionOwner,action);
                bool icon=_costMarks[i].gameObject.activeInHierarchy&&_costMarks[i].sprite==UILineIcons.Get(UIIcon.Rest);
                bool value=label.gameObject.activeInHierarchy&&FullTextVisible(label,CostIcons(SelectionOwner,action));
                bool content=lines.Any(l=>l.Label=="비용"&&l.Value==Cost(SelectionOwner,action)+" → "+Mathf.Max(0,SelectionOwner.CommandCharges(action)-1))&&lines.Any(l=>l.Label=="효과"&&l.Value==action.description);
                pass &= icon&&value&&content;
                details.Add($"{action.code}: icon={icon}; value={label.text}; expected={CostIcons(SelectionOwner,action)}; full={value}; charges={SelectionOwner.CommandCharges(action)}/{action.charges}; tooltip={content}");
            }
            actual=string.Join(" | ",details);return count>0&&pass;
        }
        internal bool DebugArtHierarchy(out string actual)
        {
            bool pass=DebugCompactLayout(out actual);var details=new List<string>{actual};
            for(int i=0;i<_buttons.Count;i++) {
                if(!_buttons[i].gameObject.activeInHierarchy)continue;
                var action=VisibleAction(i);var key=_keycaps[i].GetComponentInChildren<TextMeshProUGUI>();
                key.ForceMeshUpdate();
                var lines=ActionTooltip(SelectionOwner,action);
                bool content=lines.Any(l=>l.Label=="대상"&&l.Value==Range(action))&&lines.Any(l=>l.Label=="효과"&&l.Value==ArcaneCommands.Description(action,SelectionOwner.ArcaneBranch,SelectionOwner.ArcaneLevel));
                float keyRatio=TargetGlyphHeight(key)/ScreenRect(_keycaps[i].rectTransform).height;
                bool visible=key.text==(i+1).ToString()&&key.font==Resources.Load<TMP_FontAsset>("Font/Maplestory Bold SDF")&&keyRatio>=.55f&&keyRatio<=.60f;
                pass &= content&&visible;
                details.Add($"{i}: tooltipContent={content}; keyVisible={visible}; keyGlyphRatio={keyRatio:F4}");
            }
            if(DebugTargeting){pass &= DebugCancelReadability(out var cancel);details.Add(cancel);pass &= TargetSummaryReadable(out var target);details.Add(target);}
            actual=string.Join(" | ",details);return pass;
        }
        internal bool DebugInteractionVisual(string state, out string actual)
        {
            var style=_buttons[0].GetComponent<UIButtonStyle>();
            var expected=UIShapes.StageGlassRect(112,44,8,Color.clear,Color.clear,rim:InstantColor,rimWidth:1.5f);
            bool pass=_actionRimColors[0]==InstantColor&&_keycaps[0].color==InstantColor&&_actionRims[0].sprite==expected;
            if(state=="hover")pass &= style.IsHovered;
            if(state=="targeting")pass &= _selected==_owner.CommandActions[0]&&_targetSummary.gameObject.activeInHierarchy;
            actual=$"state={state}; hover={style.IsHovered}; goldRim={_actionRimColors[0]}; rim1.5={_actionRims[0].sprite==expected}; selected={_selected?.name}";return pass;
        }
        // Raycast 대상 여부와 무관하게 UI와 월드 Renderer를 각각의 렌더 경로로 검사한다.
        internal bool DebugMarkersUncovered(out string actual, Camera renderCamera = null)
        {
            var graphics=Object.FindObjectsByType<Graphic>();
            var renderers=Object.FindObjectsByType<Renderer>();
            // 직접 캡처에서는 RenderTexture로 렌더 중인 카메라도 같은 검사에 포함한다.
            var cameras=renderCamera!=null ? new[]{renderCamera} : Camera.allCameras.Where(c=>c.isActiveAndEnabled && c.targetTexture==null).ToArray();
            var details=new List<string>(); bool pass=_selected!=null && _candidates.Count>0 && _markerPlacementClear;
            int uiCount=0, worldCount=0;
            Canvas SortCanvas(Canvas c) {
                while(!c.isRootCanvas && !c.overrideSorting) c=c.transform.parent.GetComponentInParent<Canvas>();
                return c;
            }
            Camera ViewCamera(Canvas c) => c.rootCanvas.renderMode==RenderMode.ScreenSpaceOverlay ? null :
                c.rootCanvas.worldCamera!=null ? c.rootCanvas.worldCamera : Camera.main;
            bool UiVisible(Graphic g) {
                // TMP_Text는 Graphic을 상속하지만 월드 TextMeshPro에는 CanvasRenderer가 없다.
                // canvasRenderer 프로퍼티의 누락 컴포넌트 프록시를 역참조하지 않는다.
                return g!=null && g is not TextMeshPro && g.isActiveAndEnabled && g.canvas!=null && g.canvas.isActiveAndEnabled &&
                    g.TryGetComponent<CanvasRenderer>(out var renderer) && renderer!=null && !renderer.cull &&
                    renderer.GetInheritedAlpha()>0 && g.color.a>0;
            }
            Rect UiBounds(Graphic g) {
                var camera=ViewCamera(g.canvas);
                g.rectTransform.GetWorldCorners(_corners);
                Vector2 min=new(float.PositiveInfinity,float.PositiveInfinity), max=new(float.NegativeInfinity,float.NegativeInfinity);
                foreach(var c in _corners) { var point=RectTransformUtility.WorldToScreenPoint(camera,c); min=Vector2.Min(min,point); max=Vector2.Max(max,point); }
                return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
            }
            int Sort(int layer, int order, Canvas canvas) {
                int a=SortingLayer.GetLayerValueFromID(layer), b=SortingLayer.GetLayerValueFromID(canvas.sortingLayerID);
                return a!=b ? a.CompareTo(b) : order.CompareTo(canvas.sortingOrder);
            }
            bool UiAbove(Graphic a, Graphic b) {
                var ac=SortCanvas(a.canvas); var bc=SortCanvas(b.canvas);
                bool ao=ac.rootCanvas.renderMode==RenderMode.ScreenSpaceOverlay, bo=bc.rootCanvas.renderMode==RenderMode.ScreenSpaceOverlay;
                if(ao!=bo) return ao; // Overlay는 카메라의 월드 렌더가 끝난 뒤 그린다.
                var av=ViewCamera(ac); var bv=ViewCamera(bc);
                if(!ao && av!=bv && av!=null && bv!=null && av.depth!=bv.depth) return av.depth>bv.depth;
                int sort=Sort(ac.sortingLayerID,ac.sortingOrder,bc);
                if(sort!=0) return sort>0;
                if(ac==bc) return a.depth>b.depth;
                // 서로 다른 Canvas의 Graphic.depth는 직접 비교할 수 없다.
                return ac.renderOrder>=bc.renderOrder; // 동률은 가림 가능성으로 남긴다.
            }
            bool WorldVisible(Renderer r) {
                if(r==null || !r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy) return false;
                if(r is SpriteRenderer sprite && (sprite.sprite==null || sprite.color.a<=0)) return false;
                var text=r.GetComponent<TextMeshPro>();
                if(text!=null && (!text.isActiveAndEnabled || text.color.a<=0 || string.IsNullOrWhiteSpace(text.text))) return false;
                // sharedMaterials만 읽어 검사 때문에 머티리얼 인스턴스를 만들지 않는다.
                return r.sharedMaterials.Any(m=>m!=null &&
                    (!m.HasProperty("_Color") || m.GetColor("_Color").a>0) &&
                    (!m.HasProperty("_BaseColor") || m.GetColor("_BaseColor").a>0));
            }
            Rect WorldBounds(Renderer r, Camera camera) {
                Bounds bounds=r.bounds;
                Vector2 min=new(float.PositiveInfinity,float.PositiveInfinity), max=new(float.NegativeInfinity,float.NegativeInfinity);
                bool behind=false;
                for(int j=0;j<8;j++) {
                    Vector3 corner=bounds.center+Vector3.Scale(bounds.extents,new Vector3((j&1)==0?-1:1,(j&2)==0?-1:1,(j&4)==0?-1:1));
                    Vector3 point=camera.WorldToScreenPoint(corner);
                    behind |= point.z<camera.nearClipPlane;
                    min=Vector2.Min(min,point); max=Vector2.Max(max,point);
                }
                // near 평면을 가로지르는 bounds는 잘못 축소하지 않고 보수적으로 viewport 전체를 검사한다.
                return behind ? camera.pixelRect : Rect.MinMaxRect(min.x,min.y,max.x,max.y);
            }
            bool WorldAbove(Renderer r, Camera camera, Graphic face) {
                var canvas=SortCanvas(face.canvas);
                if(canvas.rootCanvas.renderMode==RenderMode.ScreenSpaceOverlay) return false;
                var view=ViewCamera(canvas);
                if(view!=null && camera!=view && camera.depth!=view.depth) return camera.depth>view.depth;
                int queue=face.materialForRendering.renderQueue;
                var materials=r.sharedMaterials.Where(m=>m!=null).ToArray();
                // 불투명 패스는 투명 UI보다 먼저 렌더한다. 투명 패스끼리는 layer/order가 우선이다.
                if(materials.All(m=>m.renderQueue<=2500) && queue>2500) return false;
                int layer=r.sortingLayerID, order=r.sortingOrder;
                var group=r.GetComponentInParent<UnityEngine.Rendering.SortingGroup>();
                if(group!=null && group.isActiveAndEnabled) { layer=group.sortingLayerID; order=group.sortingOrder; }
                int sort=Sort(layer,order,canvas);
                if(sort!=0) return sort>0;
                int worldQueue=materials.Max(m=>m.renderQueue);
                if(worldQueue!=queue) return worldQueue>queue;
                var mode=camera.transparencySortMode;
                float Distance(Vector3 p) => mode==TransparencySortMode.CustomAxis ? Vector3.Dot(p,camera.transparencySortAxis) :
                    mode==TransparencySortMode.Orthographic || (mode==TransparencySortMode.Default && camera.orthographic) ?
                    Vector3.Dot(p-camera.transform.position,camera.transform.forward) : (p-camera.transform.position).sqrMagnitude;
                // 동일 키/거리의 배치 순서는 보장되지 않으므로 가림 후보로 기록한다.
                return Distance(r.bounds.center)<=Distance(face.rectTransform.TransformPoint(face.rectTransform.rect.center));
            }
            var ui=graphics.Where(UiVisible).ToArray(); uiCount=ui.Length;
            var world=renderers.Where(WorldVisible).ToArray(); worldCount=world.Length;
            // UI인데 렌더러가 없는 결함을 조용히 제외하지 않는다. 월드 TMP만 Renderer 경로로 분리한다.
            var invalid=graphics.Where(g=>g!=null && g is not TextMeshPro && g.isActiveAndEnabled && g.canvas!=null &&
                !g.TryGetComponent<CanvasRenderer>(out _)).Select(g=>g.name).ToArray();
            pass &= invalid.Length==0;
            for(int i=0;i<_candidates.Count;i++) {
                if(i>=_markers.Count) { pass=false; details.Add($"{i}/{_candidates[i].UnitName}: marker missing"); continue; }
                var marker=_markers[i]; var face=marker.image;
                if(face==null || face.canvas==null) { pass=false; details.Add($"{i}: marker Graphic/Canvas missing"); continue; }
                Rect rect=UiBounds(face); var covering=new List<string>();
                float artOverlap=0,badgeOverlap=0;
                var placementBlocked=new List<(string name,Rect rect)>();
                foreach(var unit in GridManager.Instance.heroList.Concat(GridManager.Instance.enemyList)) {
                    if(unit==null || !unit.IsOnField) continue;
                    var view=unit.currentCell?.GetComponentInChildren<Entities.View.UnitCardView>(true);
                    if(view==null) { pass=false; details.Add($"{i}: avoidanceViewMissing={unit.UnitName}"); continue; }
                    foreach(var region in view.CommandMarkerAvoidanceRects(renderCamera!=null?renderCamera:Camera.main)) {
                        float overlap=IntersectionArea(rect,region.rect);
                        if(region.badge) badgeOverlap+=overlap; else artOverlap+=overlap;
                    }
                    placementBlocked.Add(($"{EntityId.ToULong(unit.GetEntityId())}/hudIncludingShadow",view.CommandMarkerHudScreenRect(renderCamera!=null?renderCamera:Camera.main)));
                }
                for(int j=0;j<_candidates.Count && j<_markers.Count;j++)
                    if(i!=j) placementBlocked.Add(($"marker{j}",UiBounds(_markers[j].image)));
                foreach(string name in new[]{"ActionQueue","PartyTreasury","DamageMeter","TopStatusBar"}) {
                    var chrome=_root.parent.Find(name) as RectTransform;
                    if(chrome!=null && chrome.gameObject.activeInHierarchy) placementBlocked.Add((name,ScreenRect(chrome)));
                }
                var ownerView=_candidates[i].currentCell?.GetComponentInChildren<Entities.View.UnitCardView>(true);
                var ownerRegions=ownerView?.CommandMarkerAvoidanceRects(renderCamera!=null?renderCamera:Camera.main);
                float markerGap=rect.height/8;
                var currentFailures=MarkerPlacementFailures(rect,
                    ownerRegions?.Count>0 ? ownerRegions.Max(r=>r.rect.yMax)+markerGap+rect.height/2 : float.PositiveInfinity,
                    ownerRegions?.Count>0 ? ownerView.CommandMarkerHudScreenRect(renderCamera!=null?renderCamera:Camera.main).yMin-markerGap-rect.height/2 : float.NegativeInfinity,
                    markerGap,placementBlocked);
                pass &= currentFailures.Count==0;
                details.Add($"{i}: currentPlacementFailures=[{string.Join(",",currentFailures)}]");
                pass &= artOverlap==0 && badgeOverlap==0;
                details.Add($"{i}: markerArtworkOverlapPx2={artOverlap:F3}; markerBadgeOverlapPx2={badgeOverlap:F3}");
                foreach(var g in ui) {
                    if(g.transform.IsChildOf(marker.transform) || !UiAbove(g,face) || !UiBounds(g).Overlaps(rect)) continue;
                    var canvas=SortCanvas(g.canvas);
                    covering.Add($"UI:{g.name}[{canvas.sortingLayerName}/{canvas.sortingOrder}/depth={g.depth}/renderOrder={canvas.renderOrder}]");
                }
                foreach(var r in world) {
                    if(r.transform.IsChildOf(marker.transform)) continue;
                    foreach(var camera in cameras) {
                        if((camera.cullingMask & (1<<r.gameObject.layer))==0 || !GeometryUtility.TestPlanesAABB(GeometryUtility.CalculateFrustumPlanes(camera),r.bounds)) continue;
                        Rect bounds=WorldBounds(r,camera);
                        if(!bounds.Overlaps(rect) || !bounds.Overlaps(camera.pixelRect) || !WorldAbove(r,camera,face)) continue;
                        covering.Add($"World:{r.name}[{r.GetType().Name}; {r.sortingLayerName}/{r.sortingOrder}; camera={camera.name}; rect={bounds}]");
                    }
                }
                bool shown=marker.gameObject.activeInHierarchy && UiVisible(face) && face.sprite!=null && rect.width>0 && rect.height>0 &&
                    rect.xMin>=0 && rect.yMin>=0 && rect.xMax<=Screen.width && rect.yMax<=Screen.height && covering.Count==0;
                pass &= shown;
                var faceCanvas=SortCanvas(face.canvas);
                details.Add($"{i}/{_candidates[i].UnitName}: rect={rect}; layer={faceCanvas.sortingLayerName}/{faceCanvas.sortingOrder}; mode={faceCanvas.rootCanvas.renderMode}; covering=[{string.Join(",",covering)}]; shown={shown}");
            }
            actual=$"visualMode={VisualModeState.Current}; screen={Screen.width}x{Screen.height}; candidates={_candidates.Count}; placementClear={_markerPlacementClear}; placement=[{string.Join(" | ",_markerPlacementDiagnostics)}]; activeMarkers={_markers.Count(b=>b.gameObject.activeInHierarchy)}; ui={uiCount}; world={worldCount}; invalidUI=[{string.Join(",",invalid)}]; "+string.Join(" | ",details);
            bool association=DebugMarkerAssociation(out string associationActual,renderCamera);
            actual+=" | association="+associationActual;
            return pass && association && _markers.Count(b=>b.gameObject.activeInHierarchy)==_candidates.Count;
        }
        internal bool DebugMarkerAssociation(out string actual, Camera renderCamera = null)
        {
            var camera=renderCamera!=null?renderCamera:Camera.main;
            bool pass=DebugTargeting && camera!=null && _candidates.Count>0;
            var details=new List<string>();
            bool headerReadable=TargetSummaryReadable(out string summaryActual);
            Vector2? firstOffset=null;
            for(int i=0;i<_markers.Count;i++) {
                bool active=i<_candidates.Count && _markers[i].gameObject.activeInHierarchy;
                bool expected=active && i==_targetIndex;
                var ring=_targetRings[i];
                bool visible=StageTheme ? _stageTargetRims[i]!=null && _stageTargetRims[i].gameObject.activeInHierarchy && _stageTargetRims[i].enabled : ring.enabled && ring.gameObject.activeInHierarchy && ring.color.a>0;
                pass &= visible==expected;
                if(!active) continue;
                var view=_candidates[i].currentCell?.GetComponentInChildren<Entities.View.UnitCardView>(true);
                if(view==null || camera==null) { pass=false; continue; }
                Rect hp=view.CommandMarkerHudScreenRect(camera),label=ScreenRect(_markers[i].image.rectTransform);
                Vector2 offset=label.center-new Vector2(hp.center.x,hp.yMin);
                Vector2 wanted=new(0,-label.height/2-label.height/8-.01f);
                float relativeError=firstOffset.HasValue ? Vector2.Distance(firstOffset.Value,offset) : 0;
                firstOffset??=offset;
                var tail=_markerTails[i]; var tailBounds=ScreenRect(tail.rectTransform);
                bool connected=tail.isActiveAndEnabled && !tail.raycastTarget &&
                    Mathf.Abs(tailBounds.center.x-hp.center.x)<=.25f &&
                    Mathf.Abs(tailBounds.yMax-hp.yMin)<=.25f && Mathf.Abs(tailBounds.yMin-label.yMax)<=.25f;
                Rect ringBounds=StageTheme && _stageTargetRims[i]!=null ? HighlightBounds(_stageTargetRims[i],camera) : ScreenRect(ring.rectTransform);
                bool bodyRing=!expected || DebugTargetHighlight(i,view,camera,out _);
                var text=_markers[i].GetComponentInChildren<TextMeshProUGUI>();
                text.ForceMeshUpdate();
                int visibleGlyphs=Enumerable.Range(0,text.textInfo.characterCount).Count(c=>text.textInfo.characterInfo[c].isVisible);
                bool markerReadable=TargetMarkerReadable(i,text);
                bool readable=markerReadable && headerReadable;
                if (StageTheme) pass &= text.color == (expected ? BaseStageFill : UITheme.TextOnAccent);
                if(NumberedTargets) pass &= label.width<=hp.width+.01f;
                pass &= Vector2.Distance(offset,wanted)<=.25f && relativeError<=.25f && connected && bodyRing && readable;
                details.Add($"{i}/{EntityId.ToULong(_candidates[i].GetEntityId())}: hp={hp}; label={label}; offset={offset}; expected={wanted}; relativeErrorPx={relativeError:F4}; tail={tailBounds}; connected={connected}; selected={expected}; ringVisible={visible}; ring={ringBounds}; bodyRing={bodyRing}; readable={readable}; markerReadable={markerReadable}; headerReadable={headerReadable}; markerText={text.text}; expectedText={TargetMarkerText(i)}; ink={TargetInkScreenBounds(text)}; visibleGlyphs={visibleGlyphs}; expectedGlyphs={VisibleTextCount(TargetMarkerText(i))}; lines={text.textInfo.lineCount}; fontSize={text.fontSize:F2}");
            }
            pass &= DebugTargetGlyphFloor(out string glyphActual);
            pass &= headerReadable;
            actual=$"selectedIndex={_targetIndex}; tolerancePx=0.25; "+string.Join(" | ",details)+" | glyphFloor="+glyphActual+
                " | "+summaryActual;
            return pass;
        }
        private static Rect HighlightBounds(SpriteRenderer sprite,Camera camera)
        {
            Vector2 a=camera.WorldToScreenPoint(sprite.bounds.min),b=camera.WorldToScreenPoint(sprite.bounds.max);
            return Rect.MinMaxRect(a.x,a.y,b.x,b.y);
        }
        private bool DebugTargetHighlight(int i,Entities.View.UnitCardView view,Camera camera,out string actual)
        {
            Rect hp=view.CommandMarkerHudScreenRect(camera);
            Rect bounds; float thickness,error; bool style,behind;
            if(StageTheme) {
                var rim=_stageTargetRims[i]; var fill=_stageTargetFills[i]; var source=view.StageProxy?.ActionRing;
                if(rim==null||fill==null||source==null) { actual="Stage 강조 누락"; return false; }
                bounds=HighlightBounds(rim,camera); thickness=bounds.height*.16f;
                Vector2 foot=camera.WorldToScreenPoint(source.transform.position);
                Vector2 center=new(foot.x,Mathf.Max(foot.y,hp.yMax+16));
                error=Vector2.Distance(bounds.center,center);
                style=rim.enabled && fill.enabled && rim.color.a>=.9f && rim.sprite==UIShapes.Disc(128,Color.white,.68f) && fill.sprite==UIShapes.Disc(128,Color.white) && fill.color.a>0 && new Color(rim.color.r,rim.color.g,rim.color.b)==new Color(UITheme.Shield.r,UITheme.Shield.g,UITheme.Shield.b);
                behind=rim.sortingLayerID==source.sortingLayerID && rim.sortingOrder<source.sortingOrder && source.sortingOrder<view.StageProxy.Lower.sortingOrder;
            } else {
                var rim=_targetRings[i]; var glow=_targetGlows[i]; bounds=ScreenRect(rim.rectTransform);
                var slot=view.CommandPortraitSlotScreenRect(camera); slot.yMin=Mathf.Max(slot.yMin,hp.yMax+6);
                error=Vector2.Distance(bounds.center,slot.center);
                thickness=4*ScreenRect(_markers[i].image.rectTransform).height/_markers[i].image.rectTransform.rect.height;
                style=rim.isActiveAndEnabled && glow.isActiveAndEnabled && !rim.raycastTarget && !glow.raycastTarget &&
                    rim.sprite==UIShapes.RoundedRect(8,Color.clear,Color.white,4) && rim.color==UITheme.Shield && rim.type==Image.Type.Sliced && glow.color.a>0 && bounds.width>0 && bounds.height>0 && Mathf.Abs(bounds.width-slot.width)<=.25f && Mathf.Abs(bounds.height-slot.height)<=.25f;
                behind=true;
            }
            float overlap=Mathf.Max(0,Mathf.Min(bounds.xMax,hp.xMax)-Mathf.Max(bounds.xMin,hp.xMin))*
                Mathf.Max(0,Mathf.Min(bounds.yMax,hp.yMax)-Mathf.Max(bounds.yMin,hp.yMin));
            float glowOverlap=0;
            if(!StageTheme) {
                Rect glow=ScreenRect(_targetGlows[i].rectTransform);
                glowOverlap=Mathf.Max(0,Mathf.Min(glow.xMax,hp.xMax)-Mathf.Max(glow.xMin,hp.xMin))*
                    Mathf.Max(0,Mathf.Min(glow.yMax,hp.yMax)-Mathf.Max(glow.yMin,hp.yMin));
            }
            float allHpOverlap=0;
            foreach(var unit in GridManager.Instance.heroList.Concat(GridManager.Instance.enemyList)) {
                if(unit==null || !unit.IsOnField) continue;
                var other=unit.currentCell?.GetComponentInChildren<Entities.View.UnitCardView>(true);
                if(other==null) continue;
                Rect otherHp=other.CommandMarkerHudScreenRect(camera);
                Rect footprint=StageTheme?bounds:ScreenRect(_targetGlows[i].rectTransform);
                allHpOverlap+=Mathf.Max(0,Mathf.Min(footprint.xMax,otherHp.xMax)-Mathf.Max(footprint.xMin,otherHp.xMin))*
                    Mathf.Max(0,Mathf.Min(footprint.yMax,otherHp.yMax)-Mathf.Max(footprint.yMin,otherHp.yMin));
            }
            bool pass=style && behind && error<=.25f && overlap==0 && glowOverlap==0 && allHpOverlap==0 && (!StageTheme||thickness>=4);
            actual=$"mode={VisualModeState.Current}; bounds={bounds}; hp={hp}; hpOverlapPx2={overlap:F4}; glowHpOverlapPx2={glowOverlap:F4}; allHpOverlapPx2={allHpOverlap:F4}; centerErrorPx={error:F4}; thicknessPx={thickness:F3}; style={style}; behindBody={behind}";
            return pass;
        }
        internal bool DebugTargetEmphasis(out string actual,Camera camera=null)
        {
            camera=camera!=null?camera:Camera.main;
            var view=DebugTargeting && _targetIndex<_candidates.Count ? _candidates[_targetIndex].currentCell?.GetComponentInChildren<Entities.View.UnitCardView>(true):null;
            if(view==null||camera==null) {actual="선택 대상 없음";return false;}
            return DebugTargetHighlight(_targetIndex,view,camera,out actual);
        }
        internal bool DebugTargetGlyphFloor(out string actual)
        {
            bool pass=DebugTargeting; var details=new List<string>();
            bool sameName=_candidates.Count>0 && _candidates.All(u=>u.UnitName==_candidates[0].UnitName);
            for(int i=0;i<_candidates.Count;i++) {
                var text=_markers[i].GetComponentInChildren<TextMeshProUGUI>(); text.ForceMeshUpdate();
                float pixels=TargetGlyphHeight(text);
                bool row=!NumberedTargets || text.textInfo.lineCount==1;
                // 실제 화면 px 하한과 TMP 포인트 하한은 각각 같은 단위끼리 검사한다.
                bool pixelFloor=pixels>=TargetGlyphFloorPx, pointFloor=text.fontSizeMin>=18;
                bool markerReadable=TargetMarkerReadable(i,text);
                var view=_candidates[i].currentCell?.GetComponentInChildren<Entities.View.UnitCardView>(true);
                bool widthFits=view!=null && (!NumberedTargets || ScreenRect(_markers[i].image.rectTransform).width<=view.CommandMarkerHudScreenRect(Camera.main).width+.01f);
                pass &= pixelFloor && pointFloor && row && !text.isTextOverflowing && markerReadable && widthFits;
                details.Add($"{i}: glyphHeightPx={pixels:F3}; requiredGlyphHeightPx={TargetGlyphFloorPx:F3}; pixelFloor={pixelFloor}; minFontPoints={text.fontSizeMin:F3}; requiredMinFontPoints=18; pointFloor={pointFloor}; markerReadable={markerReadable}; widthFits={widthFits}; lines={text.textInfo.lineCount}; sameName={sameName}; numbered={NumberedTargets}; arrowEnlarged={text.text.Contains("125%")}; overflow={text.isTextOverflowing}");
                if(i==_targetIndex) pass &= Enumerable.Range(0,text.textInfo.characterCount).Any(c=>
                    text.textInfo.characterInfo[c].character=='>' && text.textInfo.characterInfo[c].isVisible && text.textInfo.characterInfo[c].pointSize>=text.fontSize*1.24f);
            }
            actual=$"screen={Screen.width}x{Screen.height}; "+string.Join(" | ",details); return pass;
        }
        internal bool DebugCycleTargetAssociation(out string actual)
        {
            int original=_targetIndex;
            bool pass=_selected!=null && _candidates.Count>1;
            var details=new List<string>();
            try {
                for(int i=0;i<_candidates.Count;i++) {
                    int expected=(original+i+1)%_candidates.Count;
                    Tick(true,key=>key==KeyCode.RightArrow); Canvas.ForceUpdateCanvases();
                    pass &= _targetIndex==expected;
                    pass &= DebugMarkerAssociation(out string state);
                    details.Add(state);
                }
            }
            finally { _targetIndex=original; ShowMarkers(); Canvas.ForceUpdateCanvases(); }
            actual=string.Join(" / ",details);
            return pass;
        }
        internal bool DebugTargetDecorationHidden => _markers.All(b=>!b.gameObject.activeInHierarchy) &&
            _targetRings.All(r=>!r.enabled && !r.gameObject.activeInHierarchy) && _targetGlows.All(r=>!r.enabled) &&
            _stageTargetRims.All(r=>r==null||!r.enabled) && _stageTargetFills.All(r=>r==null||!r.enabled);
        internal bool DebugActionInput(bool expectedInput, out string actual)
        {
            bool pass = _inputEnabled == expectedInput && _owner != null;
            var details = new List<string>();
            for(int i=0;i<_buttons.Count;i++) {
                if(!_buttons[i].gameObject.activeInHierarchy) continue;
                bool available = _owner.CanUseCommand(_owner.CommandActions[i],out string unitReason);
                bool expected = expectedInput && available;
                bool interactable = _buttons[i].IsInteractable();
                var reason = _actionLabels[i][4];
                pass &= interactable == expected && (expected ? !reason.gameObject.activeSelf :
                    reason.gameObject.activeSelf && reason.text==(!available?ShortReason(_owner,_owner.CommandActions[i],unitReason):BattleHud.IsPaused?"일시정지 중":"입력 차단") && !reason.text.Contains("\n") && _buttons[i].GetComponent<CanvasGroup>().alpha==.5f);
                details.Add($"{i}: available={available}; interactable={interactable}; reason={reason.text}");
            }
            actual = $"input={_inputEnabled}; expectedInput={expectedInput}; paused={BattleHud.IsPaused}; " + string.Join(" | ",details);
            return pass && details.Count>0;
        }
        // 실제 Tick의 키 판독 경계만 대체한다. Choose/Confirm을 직접 호출하지 않는다.
        internal void DebugKeyDown(KeyCode key) => Tick(true, candidate => candidate == key);
        internal int DebugTargetIndex => _targetIndex;
        internal bool DebugTargeting => _selected != null && _markers.Any(b=>b.gameObject.activeInHierarchy);
        internal void DebugActionPresentation(string state)
        {
            for(int i=0;i<_buttons.Count;i++) if(_buttons[i].gameObject.activeInHierarchy) ApplyActionPresentation(i,state);
        }
        internal bool DebugActionContrast(out string actual)
        {
            var details=new List<string>();bool pass=true;int tested=0;
            var labels=_actionLabels.SelectMany(l=>l).Where(l=>l.gameObject.activeInHierarchy)
                .Concat(new[]{_resources,_targetSummary,_instantName,_instantCost}.Where(l=>l.gameObject.activeInHierarchy&&!string.IsNullOrWhiteSpace(l.text)))
                .Concat(UITooltip.DebugCommandLabels).ToArray();
            var camera=Camera.main;if(camera==null){actual="camera missing";return false;}
            // 실제 유리·버튼을 그대로 그린다. 밝은 하늘/바닥을 패널 뒤에만 넣어 최악 배경도 측정한다.
            var backdrop=UIBuild.Solid("ContrastBackdrop",_panel,Color.white);
            UIBuild.Stretch(backdrop.rectTransform);backdrop.transform.SetAsFirstSibling();backdrop.raycastTarget=false;
            _surface.transform.SetAsFirstSibling();backdrop.transform.SetSiblingIndex(_surface.transform.GetSiblingIndex());
            var overlays=Object.FindObjectsByType<Canvas>().Where(c=>c.enabled&&c.renderMode==RenderMode.ScreenSpaceOverlay).ToArray();
            var cameras=overlays.Select(c=>c.worldCamera).ToArray();var distances=overlays.Select(c=>c.planeDistance).ToArray();
            var prior=camera.targetTexture;var active=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(Screen.width,Screen.height,24,RenderTextureFormat.ARGB32);
            var pixels=new Texture2D(Screen.width,Screen.height,TextureFormat.RGB24,false);
            try {
              foreach(var background in new[]{"scene","brightSky","whiteFloor"}) {
                backdrop.enabled=background!="scene";backdrop.color=background=="brightSky"?UIShapes.StageSky:Color.white;
                foreach(var l in labels)l.enabled=false;
                camera.targetTexture=rt;
                for(int i=0;i<overlays.Length;i++){overlays[i].renderMode=RenderMode.ScreenSpaceCamera;overlays[i].worldCamera=camera;overlays[i].planeDistance=10;}
                Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=rt;
                pixels.ReadPixels(new Rect(0,0,Screen.width,Screen.height),0,0);pixels.Apply();
                foreach(var l in labels)l.enabled=true;
                Canvas.ForceUpdateCanvases();
                foreach(var label in labels) {
                    if(string.IsNullOrWhiteSpace(label.text)){pass=false;details.Add(label.name+": empty");continue;}
                    tested++;label.ForceMeshUpdate();float min=float.PositiveInfinity;int glyphs=0;Vector2 worst=Vector2.zero;
                    for(int c=0;c<label.textInfo.characterCount;c++) {
                        var ch=label.textInfo.characterInfo[c];if(!ch.isVisible)continue;glyphs++;
                        Vector2 pos=RectTransformUtility.WorldToScreenPoint(camera,label.transform.TransformPoint((ch.bottomLeft+ch.topRight)*.5f));
                        Color bg=pixels.GetPixel(Mathf.Clamp(Mathf.RoundToInt(pos.x),0,Screen.width-1),Mathf.Clamp(Mathf.RoundToInt(pos.y),0,Screen.height-1));
                        Color ink=ch.color;float alpha=ink.a*label.canvasRenderer.GetInheritedAlpha();
                        Color back=bg.linear,front=QualitySettings.activeColorSpace==ColorSpace.Linear?ink.linear:ink;
                        Color effective=Color.Lerp(QualitySettings.activeColorSpace==ColorSpace.Linear?back:bg,front,alpha);
                        if(QualitySettings.activeColorSpace!=ColorSpace.Linear)effective=effective.linear;
                        float lum(Color v)=>.2126f*v.r+.7152f*v.g+.0722f*v.b;
                        float x=lum(effective),y=lum(back);float ratio=(Mathf.Max(x,y)+.05f)/(Mathf.Min(x,y)+.05f);
                        if(ratio<min){min=ratio;worst=pos;}
                    }
                    bool visible=glyphs>0;bool complete=label.name is not ("UnavailableReason" or "Title" or "Body")||FullTextVisible(label,label.text);pass &= min>=3&&visible&&complete;
                    details.Add($"{background}/{label.transform.parent.name}/{label.name}: min={min:F3}:1; at=({worst.x:F1},{worst.y:F1}); glyphs={glyphs}; complete={complete}; inheritedAlpha={label.canvasRenderer.GetInheritedAlpha():F3}; text={label.text}");
                }
              }
            } finally {
                backdrop.enabled=false;Object.Destroy(backdrop.gameObject);
                foreach(var l in labels)l.enabled=true;
                camera.targetTexture=prior;RenderTexture.active=active;
                for(int i=0;i<overlays.Length;i++){overlays[i].renderMode=RenderMode.ScreenSpaceOverlay;overlays[i].worldCamera=cameras[i];overlays[i].planeDistance=distances[i];}
                Canvas.ForceUpdateCanvases();Object.Destroy(pixels);RenderTexture.ReleaseTemporary(rt);
            }
            actual=$"labels={tested}; actualRenderedBackground=True; "+string.Join(" | ",details);return tested>0&&pass;
        }

        internal bool DebugGlassAlpha(out string actual)
        {
            bool pass=true;var rows=new List<string>();
            foreach(var sprite in new[]{_stageFace,_stageReady}) {
                var css=UIShapes.StageGlassCssSprite(sprite);var t=css.texture;var r=css.rect;
                foreach(bool top in new[]{true,false}) {
                    int x=(int)(r.x+r.width/2),y=(int)(r.y+(top?r.height-16:16));
                    float a=t.GetPixel(x,y).a,limit=top?.66f:.74f;
                    // 상하 그라데이션의 해당 행 한계까지 비교한다(8bit 양자화만 허용).
                    float bound=Mathf.Lerp(.66f,.74f,1-(y-r.y+.5f)/r.height);
                    pass &= a<=bound+1f/255;
                    rows.Add($"{(sprite==_stageFace?"normal":"ready")}/{(top?"top":"bottom")}: alpha={a:F4}; rowLimit={bound:F4}; endpoint={limit:F2}");
                }
            }
            actual=string.Join(" | ",rows);return pass;
        }

#endif
        private CommandActionData VisibleAction(int index) => SelectionOwner != null && index >= 0 &&
            index < PageSize && _page*PageSize+index < SelectionOwner.CommandActions.Count
            ? SelectionOwner.CommandActions[_page*PageSize+index] : null;

        private void Choose(int index)
        {
            ClearFocus();
            if (!_inputEnabled || _owner == null || _ultimateOwner != null) return;
            var a = VisibleAction(index);
            if (!_owner.CanUseCommand(a, out _)) return;
            _selected = a; _targetIndex = 0; _candidates = _owner.CommandCandidates(a);
            if (_candidates.Count == 1 || a.target is CommandTarget.EnemyAll or CommandTarget.AllyAll or CommandTarget.Self or CommandTarget.Legacy) Confirm();
        }
        private void Confirm()
        {
            ClearFocus();
            if (!_inputEnabled || _selected == null || _candidates.Count == 0) return;
            var target = _candidates[Mathf.Clamp(_targetIndex,0,_candidates.Count-1)];
            bool done = _ultimateOwner != null ? Scheduler.RequestUltimate(_ultimateOwner, target) : Scheduler.SubmitCommand(_selected, target);
            if (done) { _selected = null; _ultimateOwner = null; HideMarkers(); }
        }
        public bool CanSelectUltimate(Unit unit) => _inputEnabled && unit != null && !unit.IsEnemy &&
            unit.IsOnField && unit.CanCastUltimateCode() && !unit.isControlled &&
            unit.ActiveUltimateCode?.HasValidTarget() == true && Scheduler?.HasUltimateReserved(unit) == false;

        public bool HandleFieldClick(Unit unit)
        {
            // 대상 선택은 아군 대상도 포함해 항상 초월기 열기보다 우선한다.
            if (_selected != null)
            {
                int index=_candidates.IndexOf(unit);
                if (_inputEnabled && index>=0) { _targetIndex=index; Confirm(); }
                return true;
            }
            if (!CanSelectUltimate(unit)) return false;
            SelectUltimate(unit);
            return true;
        }
        private void SelectUltimate(Unit unit)
        {
            ClearFocus();
            if (!_inputEnabled || !unit.CanCastUltimateCode() || unit.isControlled) return;
            var data = unit.CommandUltimate;
            if (data.target is not (CommandTarget.EnemySingle or CommandTarget.EnemyUpTo or CommandTarget.AllySingle))
            { Scheduler.RequestUltimate(unit); return; }
            _ultimateOwner = unit; _selected = data; _targetIndex = 0; _candidates = unit.CommandCandidates(data);
            if (_candidates.Count == 1) Confirm();
        }
        private void HideMarkers()
        {
            foreach (var b in _markers) b.gameObject.SetActive(false);
            foreach (var ring in _targetRings) ring.enabled = false;
            foreach (var glow in _targetGlows) glow.enabled = false;
            foreach (var rim in _stageTargetRims) if(rim!=null) rim.enabled=false;
            foreach (var fill in _stageTargetFills) if(fill!=null) fill.enabled=false;
        }
        private Rect ScreenRect(RectTransform rect)
        {
            rect.GetWorldCorners(_corners);
            var canvas=rect.GetComponentInParent<Canvas>()?.rootCanvas;
            var camera=canvas!=null && canvas.renderMode!=RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            Vector2 min=new(float.PositiveInfinity,float.PositiveInfinity),max=new(float.NegativeInfinity,float.NegativeInfinity);
            foreach(var corner in _corners) { var point=RectTransformUtility.WorldToScreenPoint(camera,corner); min=Vector2.Min(min,point); max=Vector2.Max(max,point); }
            return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
        }
        private static TextMeshProUGUI ActionLabel(string name, Transform parent, float bottom, float top, bool wrap = false)
        {
            var label = UIBuild.Text(name, parent, "", name=="Name" ? 24 : name is "Cost" or "Target" ? 16 : 18, UITheme.TextPrimary, TextAlignmentOptions.TopLeft, wrap);
            UIBuild.Anchor(label.rectTransform, new Vector2(.035f,bottom), new Vector2(.965f,top));
            // wrap 본문은 용어 링크가 raycastTarget을 다시 켠다. 호버를 유지하고 클릭은 행동 버튼에 전달한다.
            if (wrap) GameTermLinks.Attach(label, preferParentClick: true);
            label.overflowMode = TextOverflowModes.Ellipsis;
            if(name=="Description") label.maxVisibleLines = 2;
            var scaled = label.GetComponent<UIScaledText>();
            scaled.MinimumBaseSize = name=="Name" ? 22 : name is "Cost" or "Target" ? 16 : UITheme.FontBody;
            scaled.ScaleMinimumWithTextSetting = false;
            scaled.Apply();
            return label;
        }
        private Rect WorldRect(RectTransform rect, Camera camera)
        {
            rect.GetWorldCorners(_corners);
            Vector2 low = new(float.PositiveInfinity,float.PositiveInfinity), high = new(float.NegativeInfinity,float.NegativeInfinity);
            foreach (var corner in _corners) { Vector2 p = camera.WorldToScreenPoint(corner); low=Vector2.Min(low,p); high=Vector2.Max(high,p); }
            return Rect.MinMaxRect(low.x,low.y,high.x,high.y);
        }
        public void LateTick()
        {
            LayoutClear = false;
            if (!_root.gameObject.activeInHierarchy || Camera.main == null || GridManager.Instance == null) return;
            _dock.anchoredPosition = Vector2.zero;
            _obstacles.Clear();
            // 원화와 명령 막대, 발밑 정보판과 명령 초상의 교차를 별도로 검사한다.
            var commandArea = _panel.gameObject.activeInHierarchy && _panelFade.alpha>0 ? ScreenRect(_actions) : Rect.zero;
            int cards = 0, overlaps = 0, clipped = 0;
            float maxOverlap = 0;
            var pairs = new List<string>();
            var clippedRects = new List<string>();
            string Path(Transform t) => t.parent == null ? t.name : Path(t.parent) + "/" + t.name;
            float Area(Rect a, Rect b) => Mathf.Max(0, Mathf.Min(a.xMax,b.xMax)-Mathf.Max(a.xMin,b.xMin)) *
                Mathf.Max(0, Mathf.Min(a.yMax,b.yMax)-Mathf.Max(a.yMin,b.yMin));
            foreach (var unit in GridManager.Instance.heroList.Concat(GridManager.Instance.enemyList))
            {
                if (unit == null || !unit.IsOnField || unit.currentCell == null) continue;
                var view = unit.currentCell.GetComponentInChildren<Entities.View.UnitCardView>(true);
                if (view == null) continue;
                cards++;
                string unitName = $"{unit.UnitName}#{unit.ID}@({unit.currentCell.xPos},{unit.currentCell.yPos})";
                var bounds = new List<(string name, Rect rect)> {
                    ("HudScreenRect", view.HudScreenRect(Camera.main)),
                    ("ResourceBadgeScreenRect", view.ResourceBadgeScreenRect(Camera.main)),
                    ("PortraitFocusScreenRect", view.PortraitFocusScreenRect(Camera.main)) };
                foreach (var sprite in view.GetComponentsInChildren<SpriteRenderer>())
                {
                    if(!sprite.enabled || sprite.sprite==null) continue;
                    var b=sprite.bounds;
                    Vector2 low=Camera.main.WorldToScreenPoint(b.min), high=Camera.main.WorldToScreenPoint(b.max);
                    bounds.Add(("Sprite:" + Path(sprite.transform), Rect.MinMaxRect(low.x,low.y,high.x,high.y)));
                }
                // 실제 카드 Canvas RectTransform 전체를 검사한다. 체력판만으로 원화 겹침을 놓치지 않는다.
                foreach (var canvas in view.GetComponentsInChildren<Canvas>())
                    if (canvas.renderMode == RenderMode.WorldSpace && canvas.gameObject.activeInHierarchy)
                        bounds.Add(("Canvas:" + Path(canvas.transform), WorldRect((RectTransform)canvas.transform, Camera.main)));
                foreach (var entry in bounds.Where(b=>b.rect.width>0 && b.rect.height>0))
                {
                    var r = entry.rect;
                    _obstacles.Add(r);
                    float area = Area(r, commandArea);
                    if (StageTheme && entry.name == "HudScreenRect" && commandArea.width > 0)
                        area += Area(r, ScreenRect(_portraitFrame.rectTransform));
                    if(area>0) {
                        overlaps++; maxOverlap=Mathf.Max(maxOverlap,area);
                        pairs.Add($"{unitName}/{entry.name} <-> CommandReserved: {area:F2}px²; rect={r}");
                    }
                    if(r.xMin<0 || r.yMin<0 || r.xMax>Screen.width || r.yMax>Screen.height) {
                        clipped++; clippedRects.Add($"{unitName}/{entry.name}: {r}");
                    }
                }
            }
            int chromeOverlaps=0;
            foreach(string name in new[]{"ActionQueue","PartyTreasury","DamageMeter","TopStatusBar"})
            {
                var chrome=_root.parent.Find(name) as RectTransform;
                if(chrome==null || !chrome.gameObject.activeInHierarchy) continue;
                var obstacle=ScreenRect(chrome);
                foreach(var dock in new[]{_panel})
                    if(dock.gameObject.activeInHierarchy && ScreenRect(dock).Overlaps(obstacle)) {
                        chromeOverlaps++;
                        pairs.Add($"{Path(dock)} <-> {Path(chrome)}: {Area(ScreenRect(dock),obstacle):F2}px²");
                    }
            }
            int topHudOverlaps = 0;
            void CheckChromePair(RectTransform a, RectTransform b)
            {
                if(a==null || b==null || !a.gameObject.activeInHierarchy || !b.gameObject.activeInHierarchy) return;
                float area = Area(ScreenRect(a),ScreenRect(b));
                if(area<=0) return;
                topHudOverlaps++;
                pairs.Add($"{Path(a)} <-> {Path(b)}: {area:F2}px²");
            }
            var queue = _root.parent.Find("ActionQueue") as RectTransform;
            var topBar = _root.parent.Find("TopStatusBar");
            // Stage 헤더 전체 Rect의 빈 중앙 대신 실제 좌우 표면을 검사한다.
            CheckChromePair(queue, topBar?.Find("HeaderBand") as RectTransform);
            CheckChromePair(queue, topBar?.Find("Navigation") as RectTransform);
            CheckChromePair(queue, _root.parent.Find("FeatureEnemyBanner") as RectTransform);
            var debugBanner = GameObject.Find("DebugBanner")?.transform as RectTransform;
            CheckChromePair(debugBanner,queue);
            CheckChromePair(debugBanner,topBar?.Find("HeaderBand") as RectTransform);
            CheckChromePair(debugBanner,topBar?.Find("Navigation") as RectTransform);
            LayoutClear = cards>0 && overlaps==0 && clipped==0 && chromeOverlaps==0 && topHudOverlaps==0;
            LayoutDiagnostics = $"{Screen.width}x{Screen.height}; cards={cards}; rects={_obstacles.Count}; overlaps={overlaps}; maxOverlapPx2={maxOverlap:F2}; clipped={clipped}; chromeOverlaps={chromeOverlaps}; topHudOverlaps={topHudOverlaps}; reserved={commandArea}; overlapPairs=[{string.Join(" | ",pairs)}]; clippedRects=[{string.Join(" | ",clippedRects)}]";
        }
        private void ShowMarkers()
        {
            _markerPlacementClear = true;
            _markerPlacementDiagnostics.Clear();
            // Overlay에서 Camera로 전환하면 상속 Canvas의 정렬 layer가 재설정될 수 있다.
            // 실제 표시 모드가 정해진 뒤 명령 표지의 정렬을 다시 적용한다.
            var markerCanvas=_markerLayer.GetComponent<Canvas>();
            markerCanvas.overrideSorting=true;
            markerCanvas.sortingLayerID=SortingLayer.NameToID("CombatHud");
            markerCanvas.sortingOrder=31000;
            while (_markers.Count < _candidates.Count)
            {
                int at = _markers.Count;
                _markers.Add(UIBuild.Button("CommandTarget"+at, _markerLayer, " ", () => { _targetIndex = at; Confirm(); }, true, 17));
                DisableNavigation(_markers[at]);
                UIBuild.Stretch(_markers[at].GetComponentInChildren<TextMeshProUGUI>().rectTransform,6,1);
                var tail=UIBuild.Solid("HpConnector",_markers[at].transform,UITheme.Shield);
                tail.raycastTarget=false;
                _markerTails.Add(tail);
                // Card는 기존 ActingOutline의 둥근 테두리 문법을 재사용한다.
                var glow=UIBuild.Solid("SelectedTargetGlow",_markers[at].transform,new Color(1,.8f,.35f,.18f));
                glow.sprite=UIShapes.RoundedRect(8,Color.clear,Color.white,8);
                glow.type=Image.Type.Sliced; glow.raycastTarget=false; glow.enabled=false;
                _targetGlows.Add(glow);
                var ring=UIBuild.Solid("SelectedTargetFrame",_markers[at].transform,UITheme.Shield);
                ring.sprite=UIShapes.RoundedRect(8,Color.clear,Color.white,4);
                ring.type=Image.Type.Sliced; ring.raycastTarget=false; ring.enabled=false;
                _targetRings.Add(ring); _stageTargetRims.Add(null); _stageTargetFills.Add(null);
            }
            LayoutCompactTargetHeader();
            for (int i=0;i<_markers.Count;i++)
            {
                var b=_markers[i]; b.gameObject.SetActive(i<_candidates.Count);
                _targetRings[i].enabled=_targetGlows[i].enabled=false;
                if(_stageTargetRims[i]!=null) _stageTargetRims[i].enabled=false;
                if(_stageTargetFills[i]!=null) _stageTargetFills[i].enabled=false;
                if(i>=_candidates.Count)continue;
                var u=_candidates[i]; b.interactable=_inputEnabled;
                var label=b.GetComponentInChildren<TextMeshProUGUI>();
                // 발밑 타원이 원화 뒤에 가려져도 선택 대상은 이름표 전체로 구분한다.
                bool highlighted = StageTheme && i == _targetIndex;
                b.image.sprite = highlighted ? UIShapes.RoundedRect(9, InstantColor, BaseStageFill, 1) : UIArtDirection.ActionPlate(true);
                label.color = highlighted ? BaseStageFill : UITheme.TextOnAccent;
                label.text=TargetMarkerText(i);
                label.textWrappingMode=NumberedTargets ? TextWrappingModes.NoWrap : TextWrappingModes.Normal;
                label.alignment=TextAlignmentOptions.Midline;
                // 줄 상자의 여백 대신 실제 글리프가 작은 표지 안에 들어가는지 검사한다.
                UIBuild.Stretch(label.rectTransform,2,0);
                if(Camera.main == null) { _markerPlacementClear=false; _markerPlacementDiagnostics.Add($"{i}: cameraMissing=True"); continue; }
                var view=u.currentCell?.GetComponentInChildren<Entities.View.UnitCardView>(true);
                if(view==null) { _markerPlacementClear=false; _markerPlacementDiagnostics.Add($"{i}: viewMissing=True"); continue; }
                var rect=b.image.rectTransform;
                rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);
                rect.sizeDelta=new Vector2(60,33);
                // Canvas 축소와 무관하게 실제 번호 글리프 높이를12px 이상으로 맞춘다.
                FitTargetLabel(label,rect);
                var own=view.CommandMarkerAvoidanceRects(Camera.main);
                if(own.Count==0) { _markerPlacementClear=false; _markerPlacementDiagnostics.Add($"{i}: ownRegions=0"); continue; }
                // lossyScale은 Camera Canvas의 월드 배율이다. 픽셀 크기는 투영한 Rect로 읽는다.
                Rect measured=ScreenRect(rect);
                if(measured.width<=0 || measured.height<=0) { _markerPlacementClear=false; _markerPlacementDiagnostics.Add($"{i}: size={measured.size}"); continue; }
                float width=measured.width,height=measured.height,gap=height/8;
                var hp=view.CommandMarkerHudScreenRect(Camera.main);
                float x=hp.center.x;
                float top=own.Max(r=>r.rect.yMax),bottom=hp.yMin;
                var blocked=new List<(string name,Rect rect)>();
                foreach(var unit in GridManager.Instance.heroList.Concat(GridManager.Instance.enemyList)) {
                    if(unit==null || !unit.IsOnField) continue;
                    var other=unit.currentCell?.GetComponentInChildren<Entities.View.UnitCardView>(true);
                    if(other==null) continue;
                    blocked.AddRange(other.CommandMarkerAvoidanceRects(Camera.main).Select(r=>($"{EntityId.ToULong(unit.GetEntityId())}/{(r.badge?"badge":"artwork")}",r.rect)));
                    blocked.Add(($"{EntityId.ToULong(unit.GetEntityId())}/hudIncludingShadow",other.CommandMarkerHudScreenRect(Camera.main)));
                }
                if(_panel.gameObject.activeInHierarchy&&_panelFade.alpha>0) {blocked.Add(("commandPanel",ScreenRect(_panel)));blocked.Add(("commandPortrait",ScreenRect(_portraitFrame.rectTransform)));}
                for(int j=0;j<i;j++) blocked.Add(($"marker{j}",ScreenRect(_markers[j].image.rectTransform)));
                foreach(string name in new[]{"ActionQueue","PartyTreasury","DamageMeter","TopStatusBar"}) {
                    var chrome=_root.parent.Find(name) as RectTransform;
                    if(chrome!=null && chrome.gameObject.activeInHierarchy) blocked.Add((name,ScreenRect(chrome)));
                }
                // 모든 후보가 HP판 아래 중앙에 같은 크기·간격으로 붙는다. 좌우/다른 행 탐색 금지.
                float above=top+gap+height/2,below=bottom-gap-height/2;
                Vector2 point=new(x,below-.01f);
                var canvas=_markerLayer.GetComponentInParent<Canvas>().rootCanvas;
                bool projected=RectTransformUtility.ScreenPointToLocalPointInRectangle(_markerLayer,point,canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera,out var local);
                rect.anchoredPosition=local;
                var finalRect=ScreenRect(rect);
                var finalFailures=MarkerPlacementFailures(finalRect,above,below,gap,blocked);
                _markerPlacementClear &= projected && finalFailures.Count==0;
                _markerPlacementDiagnostics.Add($"{i}/{u.UnitName}: rule=hpBottomCenter; projected={projected}; hp={hp}; finalRect={finalRect}; widthPx={width:F3}; heightPx={height:F3}; gapPx={gap:F3}; finalFailures=[{string.Join(",",finalFailures)}]");
                var tail=_markerTails[i].rectTransform;
                UIBuild.Pin(tail,new Vector2(.5f,1),new Vector2(1.5f,3),Vector2.zero);
                tail.pivot=new Vector2(.5f,0);
                // 0.01px 재투영 여백까지 이어 HP판의 가시 그림자 아래에 닿는다.
                tail.sizeDelta=new Vector2(1.5f,(hp.yMin-finalRect.yMax)*rect.rect.height/height);
                var artwork=own.Where(r=>!r.badge).Select(r=>r.rect).ToList();
                if(artwork.Count==0) { _markerPlacementClear=false; _markerPlacementDiagnostics.Add($"{i}: artworkMissing=True"); continue; }
                var body=artwork.OrderBy(r=>r.yMin).First();
                ApplyTargetHighlight(i,view,rect,canvas,Camera.main);

            }
        }
        private bool NumberedTargets => _candidates.Count>0 && _candidates.All(u=>u.UnitName==_candidates[0].UnitName);
        private string TargetLabel(int index)
        {
            if(NumberedTargets) return (index+1).ToString();
            string name=_candidates[index].UnitName;
            int split=name.LastIndexOf(' ');
            return StageTheme && split>0 ? name.Substring(0,split)+"\n"+name.Substring(split+1) : name;
        }
        private string TargetMarkerText(int index) =>
            (index==_targetIndex ? "<size=125%>></size> " : "")+TargetLabel(index);
        private string CurrentTargetText => $"대상  {_candidates[_targetIndex].UnitName}  {_targetIndex+1}/{_candidates.Count}";
        private Sprite CancelFace => UIShapes.RoundedRect(8,StageTheme ? BaseStageFill : UITheme.Surface,_cancel.GetComponent<UIButtonStyle>().IsHovered?InstantColor:new Color(1,1,1,.30f),1);
        private void FitCancelLabel()
        {
            var text=_cancel.GetComponentInChildren<TextMeshProUGUI>();
            text.textWrappingMode=TextWrappingModes.NoWrap;
            // 작은 괄호·영문까지 실제 화면 px로 잰다. 숨은 버튼의 첫 진입도 측정한다.
            text.enableAutoSizing=false; text.fontSize=18;
            text.overflowMode=TextOverflowModes.Overflow;
            text.ForceMeshUpdate(true);
            float glyph=TargetGlyphHeight(text);
            var scaled=text.GetComponent<UIScaledText>();
            scaled.BaseSize=scaled.MinimumBaseSize=18*(glyph>0 && glyph<12.5f?12.5f/glyph:1);
            // Esc 배지를 제외한 42px 안에서 ‘취소’ 두 글자를 자동 맞춤한다.
            scaled.ScaleMinimumWithTextSetting=false; scaled.Apply();
            text.overflowMode=TextOverflowModes.Ellipsis;
        }
        internal bool DebugCancelReadability(out string actual)
        {
            var text=_cancel.GetComponentInChildren<TextMeshProUGUI>();
            text.ForceMeshUpdate();
            float glyph=TargetGlyphHeight(text);
            Rect box=ScreenRect(text.rectTransform),ink=TargetInkScreenBounds(text);
            _cancelEsc.ForceMeshUpdate();
            bool complete=FullTextVisible(text,"취소")&&FullTextVisible(_cancelEsc,"Esc");
            bool contained=ink.xMin>=box.xMin && ink.xMax<=box.xMax && ink.yMin>=box.yMin && ink.yMax<=box.yMax;
            bool rounded=_cancel.image.type==Image.Type.Sliced && _cancel.image.sprite==CancelFace;
            Rect panel=ScreenRect(_panel),button=ScreenRect(_cancel.image.rectTransform);
            float topGap=panel.yMax-button.yMax,rightGap=panel.xMax-button.xMax;
            float minBorderGap=Mathf.Min(Mathf.Min(topGap,rightGap),Mathf.Min(button.xMin-panel.xMin,button.yMin-panel.yMin));
            float requiredBorderGap=8f*Screen.height/720f;
            bool borderClear=minBorderGap>=requiredBorderGap;
            bool pass=_selected!=null && _candidates.Count>0 && _cancel.gameObject.activeInHierarchy && complete && contained &&
                glyph>=TargetGlyphFloorPx && text.fontSizeMin>=18 && text.textInfo.lineCount==1 &&
                !text.isTextOverflowing && !text.isTextTruncated && rounded && borderClear;
            actual=$"escape={_cancelEsc.text}; escapeBox={ScreenRect(_cancelEsc.rectTransform)}; escapeOverflow={_cancelEsc.isTextOverflowing}; escapeTruncated={_cancelEsc.isTextTruncated}; escapeGlyphs={_cancelEsc.textInfo.characterCount}; cancel={text.text}; glyphHeightPx={glyph:F3}; requiredGlyphHeightPx={TargetGlyphFloorPx:F3}; minFontPoints={text.fontSizeMin:F3}; lines={text.textInfo.lineCount}; complete={complete}; contained={contained}; rounded={rounded}; sprite={_cancel.image.sprite?.name}; box={box}; ink={ink}; overflow={text.isTextOverflowing}; truncated={text.isTextTruncated}; topGapPx={topGap:F3}; rightGapPx={rightGap:F3}; minBorderGapPx={minBorderGap:F3}; requiredBorderGapPx={requiredBorderGap:F3}; borderClear={borderClear}; panel={panel}; button={button}";
            return pass;
        }
        private void UpdateTargetSummary()
        {
            if(_candidates.Count==0) return;
            _targetSummary.text=CurrentTargetText;
            _targetSummary.color=UITheme.TextOnDark;
            _targetSummary.font=_title.font;_targetSummary.fontSharedMaterial=_title.font.material;
            _targetSummary.enableAutoSizing=false; _targetSummary.fontSize=14;
            _targetSummary.ForceMeshUpdate();
            float glyph=TargetGlyphHeight(_targetSummary);
            var scaled=_targetSummary.GetComponent<UIScaledText>();
            scaled.BaseSize=scaled.MinimumBaseSize=14*(glyph>0 && glyph<12.5f?12.5f/glyph:1);
            scaled.ScaleMinimumWithTextSetting=false; scaled.Apply();
            _targetSummary.ForceMeshUpdate();
        }
        private void FitTargetLabel(TextMeshProUGUI label,RectTransform rect)
        {
            string original=label.text;
            label.enableAutoSizing=false; label.fontSize=18;
            float glyph=float.PositiveInfinity;
            for(int i=0;i<_candidates.Count;i++) {
                label.text=TargetLabel(i); label.ForceMeshUpdate();
                float measured=TargetGlyphHeight(label); if(measured>0) glyph=Mathf.Min(glyph,measured);
            }
            float baseSize=18*(glyph>0 && glyph<12.5f?12.5f/glyph:1);
            var scaled=label.GetComponent<UIScaledText>();
            scaled.BaseSize=scaled.MinimumBaseSize=baseSize; scaled.ScaleMinimumWithTextSetting=false; scaled.Apply();
            // 잉크 중앙을 계산하는 동안 자동 맞춤으로 크기가 다시 변하지 않도록 고정한다.
            label.enableAutoSizing=false;
            label.fontSizeMax=label.fontSize=baseSize;
            // Card는 다음 행 배지까지의720p 세로 여백에 맞춘다. 모든 후보 HP판 폭 이내다.
            Rect measuredRect=ScreenRect(rect);
            float unitsPerPixel=rect.rect.width/Mathf.Max(.01f,measuredRect.width);
            float hpWidth=_candidates.Min(u=>u.currentCell.GetComponentInChildren<Entities.View.UnitCardView>(true).CommandMarkerHudScreenRect(Camera.main).width);
            if(NumberedTargets)
                rect.sizeDelta=new Vector2(Mathf.Min(40,hpWidth)*unitsPerPixel,(StageTheme?22:17.5f)*unitsPerPixel);
            else {
                // 서로 다른 이름은 기존 전체 이름·Stage 공백 줄 나눔을 유지한다. 말줄임은 허용하지 않는다.
                Vector2 preferred=Vector2.zero;
                for(int i=0;i<_candidates.Count;i++) preferred=Vector2.Max(preferred,label.GetPreferredValues("<size=125%>></size> "+TargetLabel(i)));
                rect.sizeDelta=new Vector2(preferred.x+8,preferred.y+2);
            }
            // TMP 줄 상자는 배경 밖의 빈 여백을 허용하되 실제 글리프는 아래 검사로 제한한다.
            label.rectTransform.offsetMin=new Vector2(2,-8*unitsPerPixel);
            label.rectTransform.offsetMax=new Vector2(-2,8*unitsPerPixel);
            label.text=original; label.ForceMeshUpdate();
            // SDF의 투명 패딩 대신 실제 잉크 경계로 가운데를 맞춘다.
            var ink=TargetInkScreenBounds(label);
            label.rectTransform.anchoredPosition+=(ScreenRect(rect).center-ink.center)*unitsPerPixel;
            label.ForceMeshUpdate();
        }
        private static Rect TargetInkScreenBounds(TextMeshProUGUI text)
        {
            Vector2 min=new(float.PositiveInfinity,float.PositiveInfinity),max=new(float.NegativeInfinity,float.NegativeInfinity);
            for(int c=0;c<text.textInfo.characterCount;c++) {
                var ch=text.textInfo.characterInfo[c]; if(!ch.isVisible) continue;
                var metric=ch.textElement.glyph.metrics;
                var bottom=new Vector3(ch.origin+metric.horizontalBearingX*ch.scale,ch.baseLine+(metric.horizontalBearingY-metric.height)*ch.scale,0);
                var top=bottom+new Vector3(metric.width*ch.scale,metric.height*ch.scale,0);
                foreach(var point in new[]{bottom,top}) {
                    Vector2 pixel=RectTransformUtility.WorldToScreenPoint(TextCamera(text.rectTransform),text.transform.TransformPoint(point));
                    min=Vector2.Min(min,pixel); max=Vector2.Max(max,pixel);
                }
            }
            return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
        }
        private bool TargetMarkerReadable(int i,TextMeshProUGUI text)
        {
            Rect box=ScreenRect(_markers[i].image.rectTransform);
            var ink=TargetInkScreenBounds(text);
            return FullTextVisible(text,TargetMarkerText(i)) &&
                ink.xMin>=box.xMin && ink.xMax<=box.xMax && ink.yMin>=box.yMin && ink.yMax<=box.yMax;
        }
        private static int VisibleTextCount(string text) => System.Text.RegularExpressions.Regex.Replace(text,"<[^>]+>","").Count(c=>!char.IsWhiteSpace(c));
        private static bool FullTextVisible(TextMeshProUGUI text,string expected) =>
            text.text==expected && !text.isTextOverflowing && !text.isTextTruncated &&
            Enumerable.Range(0,text.textInfo.characterCount).Count(c=>text.textInfo.characterInfo[c].isVisible)==VisibleTextCount(expected);
        private bool TargetSummaryReadable(out string actual)
        {
            _targetSummary.ForceMeshUpdate();
            float height=TargetGlyphHeight(_targetSummary);
            Rect box=ScreenRect(_targetSummary.rectTransform),ink=TargetInkScreenBounds(_targetSummary);
            bool complete=_candidates.Count>0 && FullTextVisible(_targetSummary,CurrentTargetText);
            bool contained=ink.xMin>=box.xMin && ink.xMax<=box.xMax && ink.yMin>=box.yMin && ink.yMax<=box.yMax;
            Rect panel=ScreenRect(_panel);
            bool panelContained=box.xMin>=panel.xMin && box.xMax<=panel.xMax && box.yMin>=panel.yMin && box.yMax<=panel.yMax;
            var blockers=new[]{_resources.rectTransform,_cancel.image.rectTransform,_actions};
            var overlaps=blockers.Select(r=>new { rect=r, box=ScreenRect(r), area=IntersectionArea(box,ScreenRect(r)) }).ToArray();
            bool layout=panelContained && overlaps.All(o=>o.area==0);
            bool pass=_targetSummary.gameObject.activeInHierarchy && complete && contained && layout && height>=TargetGlyphFloorPx && _targetSummary.textInfo.lineCount==1;
            actual=$"targetSummary={_targetSummary.text}; complete={complete}; contained={contained}; layoutClear={layout}; panelContained={panelContained}; panel={panel}; overlaps=[{string.Join(" | ",overlaps.Select(o=>$"{o.rect.name}: box={o.box}; overlapPx2={o.area:G9}"))}]; box={box}; ink={ink}; glyphHeightPx={height:F3}; requiredGlyphHeightPx={TargetGlyphFloorPx:F3}; overflow={_targetSummary.isTextOverflowing}; readable={pass}";
            return pass;
        }
        private float TargetGlyphHeight(TextMeshProUGUI text)
        {
            float result=float.PositiveInfinity;
            for(int c=0;c<text.textInfo.characterCount;c++) {
                var ch=text.textInfo.characterInfo[c];
                if(!ch.isVisible || ch.character=='>') continue;
                var a=RectTransformUtility.WorldToScreenPoint(TextCamera(text.rectTransform),text.transform.TransformPoint(new Vector3(ch.origin,ch.baseLine+(ch.textElement.glyph.metrics.horizontalBearingY-ch.textElement.glyph.metrics.height)*ch.scale,0)));
                var b=RectTransformUtility.WorldToScreenPoint(TextCamera(text.rectTransform),text.transform.TransformPoint(new Vector3(ch.origin,ch.baseLine+ch.textElement.glyph.metrics.horizontalBearingY*ch.scale,0)));
                result=Mathf.Min(result,Mathf.Abs(b.y-a.y));
            }
            return float.IsInfinity(result)?0:result;
        }
        private static Camera TextCamera(RectTransform rect)
        {
            var canvas=rect.GetComponentInParent<Canvas>().rootCanvas;
            return canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
        }
        private void ApplyTargetHighlight(int i,Entities.View.UnitCardView view,RectTransform marker,Canvas canvas,Camera camera)
        {
            if(i!=_targetIndex) return;
            if(StageTheme && view.StageProxy!=null) {
                var source=view.StageProxy.ActionRing;
                for(int layer=0;layer<2;layer++) {
                    var list=layer==0?_stageTargetRims:_stageTargetFills;
                    if(list[i]==null) list[i]=VfxSpace.NewSprite(view.transform,layer==0?"CommandTargetGroundRim":"CommandTargetGroundFill",
                        UIShapes.Disc(128,Color.white,layer==0?.68f:0),Color.clear,source.sortingLayerID,source.sortingOrder-1-layer);
                    var sprite=list[i]; sprite.transform.SetParent(view.transform,false);
                    sprite.sprite=UIShapes.Disc(128,Color.white,layer==0?.68f:0);
                    sprite.sortingLayerID=source.sortingLayerID; sprite.sortingOrder=source.sortingOrder-1-layer;
                    Vector3 foot=camera.WorldToScreenPoint(source.transform.position);
                    // 발밑 HP판은 접지점을 덮는다. X는 접지점에 고정하고 타원 하단은 HP판 바로 위에 둔다.
                    foot.y=Mathf.Max(foot.y,view.CommandMarkerHudScreenRect(camera).yMax+16);
                    // 행동 링의 접지 X를 재사용한다. 28px 단축에서 테두리4.48px, HP판 위2px 여백.
                    Vector3 low=camera.ScreenToWorldPoint(foot-new Vector3(60,14,0));
                    Vector3 high=camera.ScreenToWorldPoint(foot+new Vector3(60,14,0));
                    sprite.transform.position=camera.ScreenToWorldPoint(foot); sprite.transform.rotation=Quaternion.identity;
                    Vector3 parent=sprite.transform.parent.lossyScale,unit=sprite.sprite.bounds.size;
                    sprite.transform.localScale=new Vector3((high.x-low.x)/unit.x/parent.x,(high.y-low.y)/unit.y/parent.y,1);
                    var gold=UITheme.Shield; sprite.color=new Color(gold.r,gold.g,gold.b,layer==0?.95f:.12f); sprite.enabled=true;
                }
                return;
            }
            var frame=view.CommandPortraitSlotScreenRect(camera);
            // 초상 칸 외곽에만 그린다. HP판과 숫자 영역은 포함하지 않는다.
            frame.yMin=Mathf.Max(frame.yMin,view.CommandMarkerHudScreenRect(camera).yMax+6);
            for(int layer=0;layer<2;layer++) {
                var image=layer==0?_targetRings[i]:_targetGlows[i]; var rt=image.rectTransform;
                rt.anchorMin=rt.anchorMax=rt.pivot=new Vector2(.5f,.5f);
                float unitScale=marker.rect.height/ScreenRect(marker).height;
                Rect border=frame;
                if(layer==1) {border.xMin-=4; border.xMax+=4; border.yMin-=4; border.yMax+=4;}
                rt.sizeDelta=border.size*unitScale;
                if(RectTransformUtility.ScreenPointToLocalPointInRectangle(marker,frame.center,
                    canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera,out var local)) {
                    rt.anchoredPosition=local; image.enabled=true;
                } else _markerPlacementClear=false;
            }
        }
        private static List<string> MarkerPlacementFailures(Rect candidate,float above,float below,float gap,List<(string name,Rect rect)> blocked)
        {
            var failures=new List<string>();
            if(candidate.width<=0 || candidate.height<=0) failures.Add($"size={candidate.size}");
            if(candidate.xMin<gap) failures.Add($"screenLeft={candidate.xMin:F3}<{gap:F3}");
            if(candidate.xMax>Screen.width-gap) failures.Add($"screenRight={candidate.xMax:F3}>{Screen.width-gap:F3}");
            if(candidate.yMin<gap) failures.Add($"screenBottom={candidate.yMin:F3}<{gap:F3}");
            if(candidate.yMax>Screen.height-gap) failures.Add($"screenTop={candidate.yMax:F3}>{Screen.height-gap:F3}");
            if(candidate.center.y<above && candidate.center.y>below) failures.Add($"ownRowGapCenter={candidate.center.y:F3}; allowed>={above:F3} or <={below:F3}");
            foreach(var obstacle in blocked) {
                float area=IntersectionArea(candidate,obstacle.rect);
                if(area>0) failures.Add($"overlap/{obstacle.name}={area:F6}px2; obstacle={obstacle.rect}");
            }
            return failures;
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal void DebugRefreshMarkerPlacement() { if(DebugTargeting) ShowMarkers(); }
#endif
        public static string Cost(Unit owner,CommandActionData a) => a.cost switch {
            CommandCost.SpellSlot=>$"주문 슬롯 {a.amount} · 남음 {owner.SpellSlotsRemaining}/{owner.SpellSlotsMax}",
            CommandCost.Free=>"무료",CommandCost.Mana=>$"마나 {a.amount}",CommandCost.Stack=>$"스택 {a.amount}",
            CommandCost.ShortRest=>$"짧은 휴식 {owner.CommandCharges(a)}/{a.charges}",_=>$"긴 휴식 {owner.CommandCharges(a)}/{a.charges}" };
        private static string Range(CommandActionData a) => a.target switch {
            CommandTarget.EnemySingle when a.code == 32031 => "같은 열 최대 2명",
            CommandTarget.EnemySingle when ArcaneCommands.Column(a.code) => "지정한 적과 같은 열 전체",
            CommandTarget.EnemySingle when ArcaneCommands.Splash(a.code) => "적 전체 · 주 대상 지정",
            CommandTarget.EnemySingle when a.code == 32118 => "주 대상과 번개 부착·감전된 적",
            CommandTarget.EnemySingle when a.code == 32122 => "주 대상과 앞뒤로 마주한 적",
            CommandTarget.AllyAll when a.code == 32090 => "아군 전열",
            CommandTarget.EnemySingle=>"단일 적",CommandTarget.EnemyUpTo=>$"적 최대 {a.targetCount}명",CommandTarget.EnemyAll=>"적 전체",
            CommandTarget.Self=>"자신",CommandTarget.AllySingle=>a.excludeCaster?"다른 아군 1명":"아군 단일",CommandTarget.AllyAll=>"아군 전체",_=>"기존 대상 규칙" };
    }
}
