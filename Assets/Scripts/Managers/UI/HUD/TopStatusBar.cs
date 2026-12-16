using System;
using System.Collections.Generic;
using BaseClasses;
using Managers.UI.Core;
using Managers.UI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Managers.Stage;

namespace Managers.UI.HUD
{
    /// <summary>
    /// 화면 상단을 한 줄로 묶는 탐색/상태 헤더. 왼쪽부터 순서대로:
    /// [라운드 + 진행 게이지] · [재화/페이즈] · [진행 예고] · [배속] [일시정지] [파티] [메뉴]
    ///
    /// 진행 예고는 TFT의 라운드 트랙을 따른다. 이 게임은 적이 스테이지 시작 시 한 번에
    /// 소환되므로, "다음에 나올 적 개체"가 아니라 "앞으로 올 스테이지의 성격"을 칸으로 보여준다.
    /// </summary>
    public class TopStatusBar
    {
        private const int PreviewSlots = 10;
        private const float SlotSize = 31f;
        private const float SlotGap = 10f;
        private static readonly string[] NavigationNames={"SpeedButton","BattlePauseButton","DamageMeterButton","CodexButton","SettingsButton"};
        private static readonly float[] NavigationX={6,64,150,208,266};
        private readonly Button _autoBattle;
        private readonly List<TMP_Text> _layoutTexts = new();
        private readonly RectTransform _root;
        private readonly TextMeshProUGUI _roundLabel;
        private readonly TextMeshProUGUI _themeLabel;
        private readonly TextMeshProUGUI _timerLabel;
        private readonly Image _timerRing;
        private readonly Image _crestIcon;
        private readonly TextMeshProUGUI _speedLabel;
        private readonly List<Slot> _slots = new();

        private int _lastStage = -1;
        private (int,int)? _roundState;
        private (int,string)? _themeState;
        private int _remainingState = int.MinValue;

        public RectTransform ResourceRoot { get; private set; }
        private Image _pauseIcon;
        private bool _paused;
        private Button _meterButton;
        private bool _meterVisible=true;
        private bool _stageLayout;
        private readonly List<Action> _restoreStage = new();
        private readonly Image[] _progress = new Image[10];

        public TopStatusBar(Transform parent, Action onSpeed, Action onPause, Action onCodex, Action onSettings, Action onMeter, Button autoBattle)
        {
            _autoBattle = autoBattle;
            _root = UIBuild.Container("TopStatusBar", parent);
            _root.anchorMin = new Vector2(0,1); _root.anchorMax = Vector2.one;
            _root.pivot = new Vector2(.5f,1);
            _root.sizeDelta = new Vector2(-UITheme.ScreenEdgeInset*2,UITheme.TopBarHeight);
            _root.anchoredPosition = new Vector2(0,-UITheme.ScreenTopInset);
            var background = UIBuild.ChromePanel("HeaderBand",_root);
            UIBuild.Stretch(background.rectTransform);
            background.raycastTarget = false;
            background.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var row = _root.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(24,24,8,8); row.spacing = 24;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;

            RectTransform Block(string name,float width)
            {
                var b=UIBuild.Container(name,_root);
                var layout=b.gameObject.AddComponent<LayoutElement>();
                layout.minWidth=layout.preferredWidth=width; layout.preferredHeight=40;
                return b;
            }
            var roundBlock=Block("RoundBlock",270);
            _timerRing=UIBuild.RadialBar("Timer",roundBlock,UITheme.Accent,UITheme.Track,96,.82f);
            var ringTrack=(RectTransform)_timerRing.transform.parent;
            UIBuild.Pin(ringTrack,new Vector2(0,.5f),new Vector2(28,28),new Vector2(0,0));
            ringTrack.pivot=new Vector2(0,.5f);
            _crestIcon=UIBuild.Icon("CrestGlyph",ringTrack,UIIcon.Route,UITheme.TextPrimary);
            UIBuild.Stretch(_crestIcon.rectTransform,7,7);
            _timerLabel=UIBuild.Text("TimerText",ringTrack,"",14,UITheme.TextPrimary,TextAlignmentOptions.Center);
            UIBuild.Stretch(_timerLabel.rectTransform);
            TooltipTrigger.Attach(ringTrack.gameObject,()=>GameManager.Instance?.gameState==BaseEnums.GameState.RoundInProgress?"전투 진행":"출격 준비",
                ()=>new[]{UITooltip.Line.Note(GameManager.Instance?.gameState==BaseEnums.GameState.RoundInProgress?"턴 제한 없이 전투를 진행합니다.":"상점·휴식·배치를 마치면 직접 출격하세요.",UITheme.TextSecondary)},UITheme.Accent);
            _roundLabel=UIBuild.Text("RoundLabel",roundBlock,"1-1",22,UITheme.TextPrimary);
            UIBuild.Anchor(_roundLabel.rectTransform,Vector2.zero,new Vector2(.34f,1f));
            _roundLabel.rectTransform.offsetMin=new Vector2(42,0);
            _themeLabel=UIBuild.Text("ThemeLabel",roundBlock,"",18,UITheme.TextSecondary);
            UIBuild.Anchor(_themeLabel.rectTransform,new Vector2(.36f,0f),Vector2.one);
            _themeLabel.rectTransform.offsetMin=new Vector2(8,0);
            _themeLabel.overflowMode=TextOverflowModes.Ellipsis;


            ResourceRoot=Block("ResourceStrip",420);
            var space=Block("HeaderBreathingSpace",0);
            space.GetComponent<LayoutElement>().flexibleWidth=1;
            var preview=Block("StagePreview",290);
            var caption=UIBuild.Label("PreviewCaption",preview,"진행 예고",18,UITheme.TextSecondary);
            caption.text="예고";
            UIBuild.Pin(caption.rectTransform,new Vector2(0,.5f),new Vector2(40,40),Vector2.zero);
            caption.rectTransform.pivot=new Vector2(0,.5f);
            var previewRoot=UIBuild.Container("PreviewSlots",preview);
            UIBuild.Pin(previewRoot,new Vector2(0,.5f),new Vector2(246,31),new Vector2(48,0));
            previewRoot.pivot=new Vector2(0,.5f);
            for(int i=0;i<PreviewSlots;i++)_slots.Add(new Slot(previewRoot,i));

            var controls=Block("Navigation",302);
            Button Control(string name, UIIcon icon, float x, float width, Action action)
            {
                Button button=UIBuild.SymbolButton(name,controls,icon,action);
                button.image.sprite=UIShapes.RoundedRect(6,Color.clear);
                UIBuild.Pin(button.image.rectTransform,new Vector2(0,.5f),new Vector2(width,40),new Vector2(x,0));
                button.image.rectTransform.pivot=new Vector2(0,.5f);
                UIBuild.Pin(button.transform.Find("Icon").GetComponent<RectTransform>(),new Vector2(.5f,.5f),new Vector2(22,22),Vector2.zero);
                return button;
            }
            Button speed=Control("SpeedButton",UIIcon.FastForward,0,76,onSpeed);
            UIBuild.Pin(speed.transform.Find("Icon").GetComponent<RectTransform>(),new Vector2(0,.5f),new Vector2(22,22),new Vector2(17,0));
            _speedLabel=UIBuild.Text("SpeedLabel",speed.transform,"1×",20,UITheme.TextPrimary,TextAlignmentOptions.Midline);
            UIBuild.Pin(_speedLabel.rectTransform,new Vector2(1,.5f),new Vector2(36,40),new Vector2(-5,0));
            TooltipTrigger.Attach(speed.gameObject,()=>"전투 속도 · "+_speedLabel.text,
                ()=>new[]{UITooltip.Line.Note("클릭하여 1× → 2× → 3× → 4× → 5× 순으로 전환합니다.\n1×  기본 속도 (이전 버전 2×)\n2~4×  더 빠른 전투\n5×  가장 빠른 진행\n일시정지는 옆 버튼으로 조작합니다.",UITheme.TextSecondary)},UITheme.Accent);
            Button pause=Control("BattlePauseButton",UIIcon.Pause,80,44,onPause);
            _pauseIcon=pause.transform.Find("Icon").GetComponent<Image>();
            TooltipTrigger.Attach(pause.gameObject,()=>_paused?"전투 계속":"일시정지",
                ()=>new[]{UITooltip.Line.Note(_paused?"클릭하여 현재 배속으로 전투를 계속합니다.":"배속 설정을 유지한 채 전투를 멈춥니다.",UITheme.TextSecondary)},UITheme.Accent);
            Image divider=UIBuild.Divider("NavigationRule",controls);
            UIBuild.Pin(divider.rectTransform,new Vector2(0,.5f),new Vector2(1,22),new Vector2(140,0));
            divider.raycastTarget=false;
            Button party=Control("CodexButton",UIIcon.Party,154,64,onCodex);
            Button menu=Control("SettingsButton",UIIcon.HudMenu,230,64,onSettings);
            _meterButton=Control("DamageMeterButton",UIIcon.DamageMeter,302,52,onMeter);
            _meterButton.gameObject.SetActive(false);
            autoBattle.transform.SetParent(controls,false);
            UIBuild.Pin(autoBattle.GetComponent<RectTransform>(),new Vector2(0,.5f),new Vector2(82,62),new Vector2(-94,0));
            autoBattle.GetComponent<RectTransform>().pivot=new Vector2(0,.5f);
            var roundCaption=UIBuild.Text("StageRoundCaption",roundBlock,"라운드",11,new Color(.91f,.83f,.60f),TextAlignmentOptions.Center);
            roundCaption.gameObject.SetActive(false);
            var roundRule=UIBuild.Solid("StageRoundRule",roundBlock,new Color(.894f,.745f,.365f,.7f));roundRule.gameObject.SetActive(false);
            var navGlass=UIBuild.Solid("StageNavigationGlass",controls,Color.white);
            navGlass.transform.SetAsFirstSibling(); navGlass.gameObject.SetActive(false);
            foreach(var pair in new[]{(party,"TAB"),(menu,"ESC"),(_meterButton,"`")})
            { var key=UIBuild.Text("KeyCap",pair.Item1.transform,pair.Item2,8,Color.white,TextAlignmentOptions.MidlineRight);
              UIBuild.Pin(key.rectTransform,new Vector2(1,0),new Vector2(25,12),new Vector2(-3,3)); }
            TooltipTrigger.Attach(party.gameObject,()=>"파티 · TAB",()=>new[]{UITooltip.Line.Note("아군과 활성 코드, 보관함을 확인합니다.",UITheme.TextSecondary)},UITheme.Accent);
            TooltipTrigger.Attach(menu.gameObject,()=>"메뉴 · ESC",()=>new[]{UITooltip.Line.Note("자료실, 설정 및 저장 메뉴를 엽니다.",UITheme.TextSecondary)},UITheme.Accent);
            for (int i = 0; i < _progress.Length; i++)
            {
                _progress[i] = UIBuild.Solid("StageProgress" + i, roundBlock, Color.clear);
                UIBuild.Pin(_progress[i].rectTransform, new Vector2(0,.5f), new Vector2(18,4), new Vector2(264 + i * 23,0));
                _progress[i].rectTransform.pivot = new Vector2(0,.5f);
                _progress[i].raycastTarget = false;
                _progress[i].gameObject.SetActive(false);
            }
        }

        private void ApplyStageLayout(RoundManager round)
        {
            bool stage = VisualModeState.Current == VisualMode.Stage;
            UIShapes.StageGlassMode(_root.Find("HeaderBand").GetComponent<Image>(),stage);
            if (stage && !_stageLayout)
            {
                foreach (var rect in _root.GetComponentsInChildren<RectTransform>(true))
                {
                    Vector2 min=rect.anchorMin,max=rect.anchorMax,pivot=rect.pivot,size=rect.sizeDelta,pos=rect.anchoredPosition;
                    Vector3 originalScale=rect.localScale;
                    _restoreStage.Add(()=>{if(rect==null)return;rect.anchorMin=min;rect.anchorMax=max;rect.pivot=pivot;rect.sizeDelta=size;rect.anchoredPosition=pos;rect.localScale=originalScale;});
                }
                foreach(var text in _root.GetComponentsInChildren<TMP_Text>(true))
                {
                    float font=text.fontSize; Color color=text.color;bool auto=text.enableAutoSizing;bool enabled=text.enabled;
                    _restoreStage.Add(()=>{if(text==null)return;text.fontSize=font;text.color=color;text.enableAutoSizing=auto;text.enabled=enabled;});
                }
                foreach(var image in _root.GetComponentsInChildren<Image>(true))
                {
                    Sprite sprite=image.sprite; Color color=image.color; bool enabled=image.enabled;
                    _restoreStage.Add(()=>{if(image==null)return;if(image.name=="HeaderBand")image.sprite=sprite;image.color=color;image.enabled=enabled;});
                }
                _root.GetComponent<HorizontalLayoutGroup>().enabled=false;
            }
            if (!stage && _stageLayout)
            {
                foreach(var restore in _restoreStage) restore(); _restoreStage.Clear();
                _root.GetComponent<HorizontalLayoutGroup>().enabled=true;
            }
            if(_stageLayout!=stage)_lastStage=-1;
            _stageLayout=stage;
            _meterButton.gameObject.SetActive(stage);
            _root.Find("RoundBlock/StageRoundCaption").gameObject.SetActive(stage);
            _root.Find("RoundBlock/StageRoundRule").gameObject.SetActive(stage);
            _root.Find("Navigation/StageNavigationGlass").gameObject.SetActive(stage);
            _root.GetComponentsInChildren(true,_layoutTexts);
            foreach(var key in _layoutTexts)if(key.name=="KeyCap")key.gameObject.SetActive(stage);
            foreach(var pip in _progress) pip.gameObject.SetActive(false);
            ResourceRoot.gameObject.SetActive(!stage || GameManager.Instance?.gameState == BaseEnums.GameState.Preparation);
            _timerRing.transform.parent.gameObject.SetActive(!stage);
            if(!stage)return;
            float scale=StageBattleHud.UiScale(_root);
            float wide=Screen.width/(Screen.height/1080f)-48;
            bool prep=GameManager.Instance?.gameState==BaseEnums.GameState.Preparation;
            UIBuild.Pin(_root,new Vector2(.5f,1),new Vector2(wide,64),new Vector2(0,-18*scale));
            _root.localScale=Vector3.one*scale;
            var band=_root.Find("HeaderBand").GetComponent<Image>();
            UIBuild.Pin(band.rectTransform,new Vector2(0,1),new Vector2(prep?510:400,prep?64:74),Vector2.zero);
            band.sprite=UIShapes.StageGlassRect(prep?510:400,prep?64:74,12,new Color(34f/255,60f/255,98f/255,.66f),new Color(20f/255,38f/255,64f/255,.74f),rim:new Color(1,1,1,.14f),rimWidth:1,reference:UIShapes.StageSky);
            band.type=Image.Type.Simple; band.color=Color.white;
            void Block(string name,float x,float width,float y=0,bool right=false)
            {
                var rect=_root.Find(name).GetComponent<RectTransform>();
                UIBuild.Pin(rect,new Vector2(right?1:0,.5f),new Vector2(width,64),new Vector2(x,y));
                rect.pivot=new Vector2(right?1:0,.5f);
            }
            Block("RoundBlock",0,400);Block("ResourceStrip",400,110);
            Block("StagePreview",110,280,prep?-14:-18);
            bool showAuto=_autoBattle.gameObject.activeSelf;
            float navWidth=showAuto?382:324;
            Block("Navigation",0,navWidth,0,true);
            var gold=ResourceRoot.Find("Gold").GetComponent<TMP_Text>();gold.fontSize=22;gold.color=new Color(.953f,.851f,.561f);
            UIBuild.Pin(gold.rectTransform,new Vector2(0,.5f),new Vector2(70,30),new Vector2(32,0));gold.rectTransform.pivot=new Vector2(0,.5f);
            var coin=ResourceRoot.Find("GoldIcon").GetComponent<Image>();coin.color=new Color(.894f,.745f,.365f);
            UIBuild.Pin(coin.rectTransform,new Vector2(0,.5f),new Vector2(20,20),new Vector2(12,0));coin.rectTransform.pivot=new Vector2(0,.5f);
            ResourceRoot.Find("Div2").GetComponent<Image>().enabled=false;
            ResourceRoot.Find("Phase").GetComponent<TMP_Text>().enabled=false;
            _root.Find("HeaderBreathingSpace").GetComponent<RectTransform>().sizeDelta=Vector2.zero;
            _roundLabel.fontSize=32;_roundLabel.color=Color.white;
            UIBuild.Pin(_roundLabel.rectTransform,new Vector2(0,.5f),new Vector2(96,36),new Vector2(0,-9));
            _roundLabel.rectTransform.pivot=new Vector2(0,.5f);_roundLabel.alignment=TextAlignmentOptions.Center;
            UIBuild.Pin(_root.Find("RoundBlock/StageRoundRule").GetComponent<RectTransform>(),new Vector2(0,.5f),new Vector2(1,50),new Vector2(96,0));
            var cap=_root.Find("RoundBlock/StageRoundCaption").GetComponent<TMP_Text>();cap.gameObject.SetActive(true);
            UIBuild.Pin(cap.rectTransform,new Vector2(0,.5f),new Vector2(96,14),new Vector2(0,17));cap.rectTransform.pivot=new Vector2(0,.5f);
            _themeLabel.fontSize=18;_themeLabel.color=Color.white;_themeLabel.overflowMode=TextOverflowModes.Overflow;_themeLabel.textWrappingMode=TextWrappingModes.NoWrap;_themeLabel.enabled=true;
            UIBuild.Pin(_themeLabel.rectTransform,new Vector2(0,.5f),new Vector2(280,26),new Vector2(110,15));_themeLabel.rectTransform.pivot=new Vector2(0,.5f);
            var preview=_root.Find("StagePreview");
            var caption=preview.Find("PreviewCaption").GetComponent<TMP_Text>();caption.fontSize=11;caption.color=new Color(.91f,.83f,.60f);
            UIBuild.Pin(caption.rectTransform,new Vector2(0,.5f),new Vector2(32,24),Vector2.zero);caption.rectTransform.pivot=new Vector2(0,.5f);
            var previewSlots=preview.Find("PreviewSlots").GetComponent<RectTransform>();
            UIBuild.Pin(previewSlots,new Vector2(0,.5f),new Vector2(240,24),new Vector2(36,0));previewSlots.pivot=new Vector2(0,.5f);
            for(int i=0;i<_slots.Count;i++)_slots[i].ApplyStageLayout(i);
            var nav=_root.Find("Navigation");
            var glass=nav.Find("StageNavigationGlass").GetComponent<Image>();glass.gameObject.SetActive(true);
            UIBuild.Stretch(glass.rectTransform);
            glass.sprite=UIShapes.StageGlassRect(Mathf.RoundToInt(navWidth),64,14,new Color(34f/255,60f/255,98f/255,.66f),new Color(20f/255,38f/255,64f/255,.74f),rim:new Color(1,1,1,.14f),rimWidth:1,reference:UIShapes.StageSky);
            var names=NavigationNames;
            var xs=NavigationX;
            for(int i=0;i<names.Length;i++)
            {
                var button=nav.Find(names[i]).GetComponent<Button>();button.gameObject.SetActive(true);
                var rect=button.GetComponent<RectTransform>();
                UIBuild.Pin(rect,new Vector2(0,.5f),new Vector2(52,52),new Vector2(xs[i]+(showAuto?58:0),0));rect.pivot=new Vector2(0,.5f);
                bool active=i==2&&_meterVisible||i==0&&BattleHud.CurrentSpeedMultiplier!=1||i==1&&_paused;
                button.image.sprite=UIShapes.StageGlassRect(52,52,10,active?new Color(.953f,.851f,.561f,.22f):new Color(1,1,1,.08f),active?new Color(.953f,.851f,.561f,.22f):new Color(1,1,1,.08f),rim:active?new Color(.953f,.851f,.561f,.9f):Color.clear,rimWidth:1.5f,reference:UIShapes.StageNavigation);
                button.image.color=Color.white;
                var icon=button.transform.Find("Icon").GetComponent<Image>();icon.color=active?new Color(.953f,.851f,.561f):Color.white;
            }
            nav.Find("SpeedButton/Icon").GetComponent<Image>().enabled=false;
            UIBuild.Stretch(_speedLabel.rectTransform);_speedLabel.fontSize=20;_speedLabel.color=Color.white;
            var rule=nav.Find("NavigationRule").GetComponent<Image>();rule.enabled=true;
            UIBuild.Pin(rule.rectTransform,new Vector2(0,.5f),new Vector2(1,34),new Vector2(showAuto?191:133,0));rule.color=new Color(1,1,1,.2f);
            if(showAuto)
            {
                var autoRect=_autoBattle.GetComponent<RectTransform>();
                UIBuild.Pin(autoRect,new Vector2(0,.5f),new Vector2(52,52),new Vector2(6,0));autoRect.pivot=new Vector2(0,.5f);
            }
            foreach(var text in _layoutTexts)text.enableAutoSizing=false;
        }

        public void SetMeterVisible(bool visible) { _meterVisible=visible; }


        public void SetPaused(bool paused)
        {
            _pauseIcon.sprite=UILineIcons.Get(paused?UIIcon.Play:UIIcon.Pause);
            _paused=paused;
        }

        public void Tick()
        {
            GameManager game = GameManager.Instance;
            RoundManager round = game?.RoundManager;
            if (round == null) return;
            ApplyStageLayout(round);

            var roundState=(round.Round,round.StageInRound);
            if(_roundState!=roundState) { _roundState=roundState; _roundLabel.text=$"{round.Round}-{round.StageInRound}"; }
            var themeState=(round.Stage,round.CurrentThemeName);
            if(_themeState!=themeState) {
                _themeState=themeState;
                _themeLabel.text=string.IsNullOrEmpty(round.CurrentThemeName)?$"STAGE {round.Stage}":round.CurrentThemeName;
            }

            // 전투 제한은 없으며 비활성 타이머에는 진행 문양을 표시한다.
            _timerRing.fillAmount = game.PhaseProgressRatio;

            int remaining = game.PhaseRemainingSeconds;
            _crestIcon.enabled = remaining <= 0;
            if(_remainingState!=remaining) { _remainingState=remaining; _timerLabel.text=remaining>0?remaining.ToString():""; }

            // 헤더 크롬은 남은 시간과 관계없이 같은 군청색을 유지한다.
            _timerRing.color = UITheme.Accent;

            if (_lastStage != round.Stage)
            {
                _lastStage = round.Stage;
                RefreshPreview(round);
            }
        }

        private void RefreshPreview(RoundManager round)
        {
            bool stage=VisualModeState.Current==VisualMode.Stage;
            int start=stage?round.Stage-round.StageInRound+1:round.Stage;
            int count=stage?ProgressionLayout.SlotsInTheme(round.Round):round.GetUpcomingStageKinds(PreviewSlots).Count;
            for(int i=0;i<_slots.Count;i++)
            {
                _slots[i].SetVisible(i<count);
                if(i<count)_slots[i].Set(round.GetStageKind(start+i),start+i,start+i-round.Stage);
            }
        }

        public void SetSpeedLabel(float speed)
        {
            // 정수 배속이면 소수점을 떼서 "2×"처럼 짧게 보여준다.
            _speedLabel.text = Mathf.Approximately(speed, Mathf.Round(speed))
                ? $"{Mathf.RoundToInt(speed)}×"
                : $"{speed:0.#}×";
        }

        /// <summary>진행 예고의 한 칸.</summary>
        private sealed class Slot
        {
            private readonly Image _fill;
            private bool _isCurrent;
            private readonly Image _currentMark;
            private readonly Image _glyph;
            private string _kindName = "전투", _forecast = "", _detail = "";
            public void ApplyStageLayout(int index)
            {
                UIBuild.Pin(_fill.rectTransform,new Vector2(0,.5f),Vector2.one*(_isCurrent?24:20),new Vector2(index*24,0));
                _fill.rectTransform.pivot=new Vector2(0,.5f);
                UIBuild.Stretch(_glyph.rectTransform,4.5f,4.5f);
            }

            public Slot(Transform parent, int index)
            {
                _fill = UIBuild.Panel($"Slot{index}", parent, UITheme.BoardSlate,
                    UIShapes.Corner.All, 5, UITheme.Outline, 1);
                UIBuild.Pin(_fill.rectTransform, new Vector2(0f, 0.5f),
                    new Vector2(SlotSize, SlotSize), new Vector2(index * (SlotSize + SlotGap), 0f));
                _fill.rectTransform.pivot=new Vector2(0,.5f);
                _fill.raycastTarget = true;
                TooltipTrigger.Attach(_fill.gameObject, () => _forecast,
                    () => new[] { UITooltip.Line.Note(_detail, UITheme.TextSecondary) }, UITheme.Accent);

                _glyph = UIBuild.Icon("Glyph", _fill.transform, UIIcon.Battle, UITheme.TextPrimary);
                UIBuild.Stretch(_glyph.rectTransform, 6, 6);

                // 현재 스테이지는 색 면 대신 하늘색 노치 하나로만 표시한다.
                _currentMark = UIBuild.Solid("CurrentMark", _fill.transform, UITheme.Accent);
                UIBuild.Pin(_currentMark.rectTransform, new Vector2(0.5f, 0f),
                    new Vector2(SlotSize - 6f, 2f), new Vector2(0f, -4f));
                _currentMark.raycastTarget = false;
                _currentMark.enabled = false;
            }

            public void SetVisible(bool visible) => _fill.gameObject.SetActive(visible);

            public void Set(StageKind kind, int stage, int distance)
            {
                bool isCurrent=distance==0;_isCurrent=isCurrent;
                _kindName = kind switch { StageKind.Boss => "보스", StageKind.MidBoss => "중간 보스",
                    StageKind.Elite => "정예", StageKind.Event => "사건", StageKind.Rest => "무료 휴식", _ => "전투" };
                _forecast=$"{ProgressionLayout.Label(stage)} · {_kindName}";
                string meaning=kind switch { StageKind.Boss=>"구간의 보스와 전투합니다.", StageKind.MidBoss=>"중간 보스와 전투합니다.",
                    StageKind.Elite=>"강화된 적과 전투합니다.", StageKind.Event=>"사건과 선택지가 기다리고 있습니다.", StageKind.Rest=>"전투 없이 무료 긴 휴식 후 고정보스로 이동합니다.", _=>"적 편성과 자동 전투를 진행합니다." };
                _detail=(isCurrent?"현재 스테이지":"앞으로 "+distance+"단계 후")+"\n"+meaning;
                _glyph.sprite = UILineIcons.Get(kind switch { StageKind.Boss => UIIcon.Boss,
                    StageKind.MidBoss => UIIcon.Elite, StageKind.Elite => UIIcon.Elite,
                    StageKind.Event => UIIcon.Event, StageKind.Rest => UIIcon.Supply, _ => UIIcon.Battle });
                _glyph.color = isCurrent ? UITheme.TextPrimary : UITheme.TextSecondary;
                _fill.color = isCurrent ? Color.white : new Color(1f, 1f, 1f, 0.58f);
                _currentMark.enabled = isCurrent && VisualModeState.Current!=VisualMode.Stage;
                if(VisualModeState.Current==VisualMode.Stage)
                {
                    Color gold=new(.953f,.851f,.561f);
                    _fill.sprite=UIShapes.GradientRect(isCurrent?24:20,isCurrent?24:20,isCurrent?12:10,
                        isCurrent?new Color(gold.r,gold.g,gold.b,.24f):new Color(1,1,1,.08f),
                        isCurrent?new Color(gold.r,gold.g,gold.b,.24f):new Color(1,1,1,.08f),
                        rim:isCurrent?gold:new Color(1,1,1,.18f),rimWidth:isCurrent?1.5f:1);
                    _fill.type=Image.Type.Simple;_fill.color=distance<0?new Color(1,1,1,.38f):Color.white;
                    _fill.rectTransform.sizeDelta=Vector2.one*(isCurrent?24:20);
                    _glyph.color=kind==StageKind.Boss?gold:kind==StageKind.Elite?new Color(1,.7f,.74f):Color.white;
                }
            }


        }
    }
}
