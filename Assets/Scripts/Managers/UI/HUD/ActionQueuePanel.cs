using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Combat;
using Entities;
using Helpers;
using Managers.UI.Core;
using Managers.UI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Managers.Stage;

namespace Managers.UI.HUD
{
    /// <summary>
    /// 중앙 상단 가로 행동서열(Stage)과 카드 모드 서열. 발동 공지를 별도 배너로 겹치지 않고 같은 레일의 확장 슬롯으로 끼워 넣는다.
    /// 예약·행동치 변동·사망으로 순서가 바뀌면 슬롯의 정체성을 유지한 채 새 자리까지 보간한다.
    /// </summary>
    public sealed class ActionQueuePanel
    {
        private const int MaxSlots = 6;
        private const int MaxAnnouncements = 3;
        private const float PanelWidth = 118f;
        private const float HeaderHeight = 44f;
        private const float RowStep = 74f;
        private const float SlotSize = 62f;
        private const float ExpandedWidth = 440f;
        private const float ExpandedHeight = 68f;

        private readonly Image _panel;
        private readonly Image _rail;
        private readonly List<Slot> _slots = new();
        private readonly List<InsertedSlot> _announcements = new();
        private readonly Dictionary<Unit, AdjustmentCue> _adjustments = new();
        private readonly List<Unit> _expiredAdjustments = new();
        private bool _wasInBattle;
        private float _panelHeight;

        public ActionQueuePanel(Transform parent)
        {
            _panel = UIBuild.ChromePanel("ActionQueue", parent);
            _panelHeight = HeaderHeight + MaxSlots * RowStep + 18f;
            UIBuild.Pin(_panel.rectTransform, new Vector2(0f, 1f),
                new Vector2(PanelWidth, _panelHeight),
                new Vector2(UITheme.ScreenEdgeInset, -UITheme.BelowTopBar));
            _panel.raycastTarget = false;
            Color panelColor = _panel.color;
            panelColor.a = 0.82f;
            _panel.color = panelColor;

            TextMeshProUGUI caption = UIBuild.Label("Caption", _panel.transform, "행동 순서",
                16, UITheme.TextSecondary, TextAlignmentOptions.MidlineLeft);
            UIBuild.Pin(caption.rectTransform, new Vector2(0f, 1f),
                new Vector2(100f, 28f), new Vector2(14f, -9f));

            TextMeshProUGUI hint = UIBuild.Label("Hint", _panel.transform, "",
                UITheme.FontCaption, UITheme.TextMuted, TextAlignmentOptions.MidlineRight);
            UIBuild.Pin(hint.rectTransform, new Vector2(1f, 1f),
                new Vector2(158f, 30f), new Vector2(-18f, -18f));

            _rail = UIBuild.Solid("Rail", _panel.transform,
                new Color(UITheme.MetalSilver.r, UITheme.MetalSilver.g, UITheme.MetalSilver.b, 0.32f));
            UIBuild.Pin(_rail.rectTransform, new Vector2(0f, 1f),
                new Vector2(2f, MaxSlots * RowStep - 12f),
                new Vector2(48f, -HeaderHeight - 4f));
            _rail.raycastTarget = false;

            for (int i = 0; i < MaxSlots + 1; i++) _slots.Add(new Slot(_panel.transform));
            ActionAnnouncer.Announced += OnAnnounced;
            ActionScheduler.AnyActionStarted += OnActionStarted;
            ActionScheduler.AnyActionFinished += OnActionFinished;
            ActionScheduler.AnyActionOrderAdjusted += OnActionOrderAdjusted;
            _panel.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            ActionAnnouncer.Announced -= OnAnnounced;
            ActionScheduler.AnyActionStarted -= OnActionStarted;
            ActionScheduler.AnyActionFinished -= OnActionFinished;
            ActionScheduler.AnyActionOrderAdjusted -= OnActionOrderAdjusted;
            ClearAnnouncements();
        }

        public void Tick()
        {
            GameManager game = GameManager.Instance;
            bool inBattle = game != null && game.gameState == BaseEnums.GameState.RoundInProgress;
            if (_panel.gameObject.activeSelf != inBattle) _panel.gameObject.SetActive(inBattle);
            if (!inBattle)
            {
                if (_wasInBattle) ClearAnnouncements();

                _wasInBattle = false;
                return;
            }

            _wasInBattle = true;
            bool stage=VisualModeState.Current==VisualMode.Stage;
            UIShapes.StageGlassMode(_panel,stage);

            _rail.enabled=!stage;
            float scale=stage?StageBattleHud.UiScale(_panel.rectTransform):1f;
            _panel.rectTransform.localScale=Vector3.one*scale;
            if(stage)
            {
                UIBuild.Pin(_panel.rectTransform,new Vector2(.5f,1),new Vector2(600,96),new Vector2(0,-16*scale));
                _panel.rectTransform.pivot=new Vector2(.5f,1);
            }
            else UIBuild.Pin(_panel.rectTransform,new Vector2(0,1),new Vector2(PanelWidth,_panelHeight),new Vector2(UITheme.ScreenEdgeInset,-UITheme.BelowTopBar));
            if(stage)
            {
                _panel.sprite=UIShapes.RoundedRect(12,Color.white,new Color(1,1,1,.14f),1);
                _panel.color=StageBattleHud.Glass;
                _panel.transform.Find("Caption").gameObject.SetActive(false);_panel.transform.Find("Hint").gameObject.SetActive(false);
            }
            else {_panel.transform.Find("Caption").gameObject.SetActive(true);_panel.transform.Find("Hint").gameObject.SetActive(true);}
            TickAnnouncements();
            PruneAdjustmentCues();

            foreach (Slot slot in _slots) slot.BeginLayout();
            ActionScheduler scheduler = game.ActionScheduler;
            int orderCount = 0;
            if (scheduler != null)
            {
                IReadOnlyList<ActionScheduler.Reservation> order = scheduler.ForecastOrderCached(stage ? Mathf.Max(0, 7-_announcements.Count) : MaxSlots);
                _currentSummonExtra=stage&&_announcements.Count==0&&order.Count>0&&order[0].Unit.IsSummon?50f:0f;
                orderCount = order.Count;
                System.Array.Clear(_summonColumnOffsets,0,_summonColumnOffsets.Length);
                _summonColumnsExtra=0;
                for(int qi=0;qi<order.Count;qi++)
                {
                    _summonColumnOffsets[qi]=_summonColumnsExtra;
                    if(order[qi].Unit.IsSummon && !(qi==0 && _announcements.Count==0))_summonColumnsExtra+=43;
                }
                for (int i = 0; i < order.Count; i++)
                {
                    ActionScheduler.Reservation reservation = order[i];
                    Slot slot = null, inactive = null, unclaimed = null;
                    foreach(var candidate in _slots)
                    {
                        if(candidate.Claimed)continue;
                        unclaimed ??= candidate;
                        if(!candidate.Active)inactive ??= candidate;
                        if(candidate.Key==reservation.StableKey) { slot=candidate; break; }
                    }
                    slot ??= inactive ?? unclaimed;
                    AdjustmentCue cue = reservation.Unit != null &&
                                        _adjustments.TryGetValue(reservation.Unit, out AdjustmentCue value)
                        ? value
                        : default;
                    slot.Bind(reservation, i + _announcements.Count,
                        i == 0 && _announcements.Count == 0, cue, _announcements.Count);
                }
            }

            foreach (Slot slot in _slots)
            {
                if (!slot.Claimed) slot.Release();
                slot.Tick();
            }

            _panel.gameObject.SetActive(orderCount + _announcements.Count > 0);

            if (stage)
                _panel.rectTransform.sizeDelta = new Vector2(36 + _announcements.Count * 196 + orderCount * 61+_currentSummonExtra+_summonColumnsExtra,108);
            // 실제로 보이는 슬롯 수만큼만 유리판과 레일을 열어, 적은 서열에서 큰 빈 판이 남지 않게 한다.
            int visibleRows = Mathf.Max(1, orderCount + _announcements.Count);
            float targetHeight = HeaderHeight + visibleRows * RowStep + 18f;
            _panelHeight = Damp(_panelHeight, targetHeight, 13f);
            if (!stage) _panel.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, _panelHeight);
            _rail.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                Mathf.Max(30f, _panelHeight - HeaderHeight - 30f));
        }

        private void OnAnnounced(ActionAnnouncement announcement)
        {
            if (announcement.Unit == null) return;
            if (Horizontal && !announcement.FollowsAction) return;
            _announcements.Insert(0, new InsertedSlot(_panel.transform, announcement));
            while (_announcements.Count > MaxAnnouncements)
            {
                // 도중에 패시브 공지가 겹쳐도 실행 중인 행동의 슬롯을 밀어내지 않는다.
                int oldest = _announcements.FindLastIndex(row => !row.HoldingAction);
                if (oldest < 0) break;
                _announcements[oldest].Destroy();
                _announcements.RemoveAt(oldest);
            }
        }

        private void OnActionStarted(Unit unit, ActionScheduler.ActionKind kind, string label)
        {
            int id = GameManager.Instance.ActionScheduler.CurrentActionId;
            _announcements.FirstOrDefault(row => row.WaitingForAction && row.Unit == unit)?.BindAction(id);
        }

        private void OnActionFinished(Unit unit, ActionScheduler.ActionKind kind)
        {
            int id = GameManager.Instance.ActionScheduler.CurrentActionId;

            foreach (InsertedSlot row in _announcements)
                if (row.Unit == unit && row.ActionId == id) row.FinishAction();
        }

        private void OnActionOrderAdjusted(Unit unit, bool advanced)
        {
            if (unit == null) return;
            _adjustments[unit] = new AdjustmentCue(advanced, Time.unscaledTime + 0.92f);
        }

        private void PruneAdjustmentCues()
        {
            float now = Time.unscaledTime;
            _expiredAdjustments.Clear();
            foreach(var pair in _adjustments)
                if(pair.Key==null||pair.Value.Until<=now)_expiredAdjustments.Add(pair.Key);
            foreach(var unit in _expiredAdjustments)_adjustments.Remove(unit);
        }

        private void TickAnnouncements()
        {
            for (int i = _announcements.Count - 1; i >= 0; i--)
            {
                InsertedSlot row = _announcements[i];
                if (row.Tick(i)) continue;
                row.Destroy();
                _announcements.RemoveAt(i);
            }
        }

        private void ClearAnnouncements()
        {
            foreach (InsertedSlot row in _announcements) row.Destroy();
            _announcements.Clear();
            _adjustments.Clear();
            foreach (Slot slot in _slots) slot.Reset();
        }

        private static bool Horizontal => VisualModeState.Current == VisualMode.Stage;
        private static float _currentSummonExtra;
        private static readonly float[] _summonColumnOffsets=new float[8];
        private static float _summonColumnsExtra;
        private static float QueueX(int row, int expanded) => 18f + Mathf.Min(row, expanded) * 196f + Mathf.Max(0, row-expanded) * 61f+(row>expanded?_currentSummonExtra:0f)+_summonColumnOffsets[Mathf.Clamp(row-expanded,0,7)];
        private static float RowY(int index) => -HeaderHeight - 8f - index * RowStep;

        private static float Damp(float current, float target, float sharpness)
            => Mathf.Lerp(current, target, 1f - Mathf.Exp(-sharpness * Effects.Vfx.VfxTiming.ReadableDeltaTime));

        private static void FitOneLine(TextMeshProUGUI text, float minimum, float maximum)
        {
            text.enableAutoSizing = true;
            text.fontSizeMin = minimum;
            text.fontSizeMax = maximum;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
        }

        private readonly struct AdjustmentCue
        {
            public readonly bool Advanced;
            public readonly float Until;
            public bool Visible => Until > Time.unscaledTime;

            public AdjustmentCue(bool advanced, float until)
            {
                Advanced = advanced;
                Until = until;
            }
        }

        /// <summary>실행 중 사건은 초상 슬롯이 가로로 열리며 내용을 보여 주고, 닫힐 때 아래 서열이 올라온다.</summary>
        private sealed class InsertedSlot
        {
            private TextMeshProUGUI[] _detailTexts;
            private readonly StageUnitFocus _stageFocus;
            private const float OpenSeconds = 0.18f;
            private const float HoldSeconds = 2.8f;
            private const float CloseSeconds = 0.24f;

            private readonly Image _frame;
            private readonly CanvasGroup _group;
            private readonly CanvasGroup _details;
            public Unit Unit { get; }
            public int ActionId { get; private set; } = -1;
            private readonly bool _followsAction;
            private bool _finished;
            public bool HoldingAction => _followsAction && !_finished;
            public bool WaitingForAction => HoldingAction && ActionId < 0;
            public void BindAction(int id) => ActionId = id;
            public void FinishAction()
            {
                _finished = true;
                _age = Mathf.Max(_age, OpenSeconds + HoldSeconds);
            }

            private float _age;
            private float _y;

            public InsertedSlot(Transform parent, ActionAnnouncement announcement)
            {
                Unit = announcement.Unit;
                _followsAction = announcement.FollowsAction;
                Color team = announcement.IsEnemy ? new Color(.94f,.42f,.47f) : UITheme.Accent;
                Color fill = UITheme.SurfaceRaised;
                fill.a = 0.98f;
                _frame = UIBuild.Panel("InsertedAction", parent, fill,
                    UIShapes.Corner.Diagonal, 11, team, 1);
                RectTransform rect = _frame.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
                rect.sizeDelta = new Vector2(_followsAction ? ExpandedWidth : SlotSize, ExpandedHeight);
                rect.anchoredPosition = new Vector2(18f, RowY(0));
                _frame.raycastTarget = false;

                Image ring = UIBuild.Panel("PortraitRing", _frame.transform,
                    new Color(team.r, team.g, team.b, 0.18f), UIShapes.Corner.Diagonal, 9, team, 1);
                UIBuild.Pin(ring.rectTransform, new Vector2(0f, 0.5f),
                    new Vector2(56f, 56f), new Vector2(6f, 0f));

                var portraitGo = new GameObject("Portrait", typeof(RectTransform), typeof(Image));
                portraitGo.transform.SetParent(ring.transform, false);
                Image portrait = portraitGo.GetComponent<Image>();
                portrait.sprite = SpriteResource.LoadPortrait(announcement.Unit.PortraitPath);
                portrait.enabled = portrait.sprite != null;
                portrait.preserveAspect = true;
                portrait.raycastTarget = false;
                UIBuild.Stretch(portrait.rectTransform, 4f, 4f);

                var detailsGo = new GameObject("InsertedDetails", typeof(RectTransform), typeof(CanvasGroup));
                detailsGo.transform.SetParent(_frame.transform, false);
                UIBuild.Stretch(detailsGo.GetComponent<RectTransform>());
                _details = detailsGo.GetComponent<CanvasGroup>();
                _details.blocksRaycasts = false;
                _details.interactable = false;
                _details.alpha = _followsAction ? 1f : 0f;

                TextMeshProUGUI unit = UIBuild.Text("Unit", detailsGo.transform, announcement.UnitName,
                    UITheme.FontBody, UITheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
                UIBuild.Pin(unit.rectTransform, new Vector2(0f, 0.5f),
                    new Vector2(132f, 34f), new Vector2(72f, 14f));
                FitOneLine(unit, 18f, 22f);

                TextMeshProUGUI kind = UIBuild.Text("Kind", detailsGo.transform, announcement.KindLabel,
                    UITheme.FontCaption, team, TextAlignmentOptions.MidlineLeft);
                UIBuild.Pin(kind.rectTransform, new Vector2(0f, 0.5f),
                    new Vector2(132f, 24f), new Vector2(72f, -15f));
                FitOneLine(kind, 16f, 18f);

                TextMeshProUGUI action = UIBuild.Text("Action", detailsGo.transform, announcement.ActionName,
                    UITheme.FontTitle, UITheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
                UIBuild.Pin(action.rectTransform, new Vector2(0f, 0.5f),
                    new Vector2(198f, 52f), new Vector2(218f, -2f));
                action.fontSize = 22f;
                action.enableAutoSizing = false;
                action.textWrappingMode = TextWrappingModes.Normal;


                _group = UIBuild.Group(_frame.gameObject);
                _group.blocksRaycasts = false;
                _group.interactable = false;
                // 예약행동의 짧은 예고는 생성 프레임부터 읽힌다. 패시브 공지의 진입 모션은 유지한다.
                _group.alpha = _followsAction ? 1f : 0f;
                _stageFocus = StageUnitFocus.Attach(_frame, _group);
                _stageFocus.Bind(announcement.Unit);
                _age = _followsAction ? OpenSeconds : 0f;
                _y = RowY(0) + (_followsAction ? 0f : 18f);
            }

            public bool Tick(int index)
            {
                if(Time.timeScale>0) _age += Effects.Vfx.VfxTiming.ReadableDeltaTime * BattleHud.EffectSpeedMultiplier;
                // 실행 시간으로 수명을 정한다. 선제 개입이 끝나도 부모 행동은 자기 종료를 기다린다.
                if (WaitingForAction && _age > OpenSeconds &&
                    GameManager.Instance?.ActionScheduler?.PreviewUnit != Unit) FinishAction();
                if (HoldingAction) _age = Mathf.Min(_age, OpenSeconds + HoldSeconds * .5f);
                float age = _age;
                float total = OpenSeconds + HoldSeconds + CloseSeconds;
                if (age >= total) return false;

                _y = RowY(index);
                float open = age < OpenSeconds
                    ? Mathf.SmoothStep(0f, 1f, age / OpenSeconds)
                    : age < OpenSeconds + HoldSeconds
                        ? 1f
                        : 1f - Mathf.SmoothStep(0f, 1f, (age - OpenSeconds - HoldSeconds) / CloseSeconds);
                // 내용과 면을 같은 alpha로 열고 닫아, 전환 중에도 빈 확장 판이 남지 않게 한다.
                _frame.rectTransform.sizeDelta = new Vector2(Horizontal ? 186f : ExpandedWidth, Horizontal ? 80f : ExpandedHeight);
                _frame.rectTransform.anchoredPosition = Horizontal ? new Vector2(QueueX(index,index),-8f) : new Vector2(18f, _y);
                if (Horizontal)
                {
                    var portraitRing=_frame.transform.Find("PortraitRing").GetComponent<RectTransform>();
                    portraitRing.sizeDelta=new Vector2(62f,62f);
                    var image=portraitRing.GetComponent<Image>();image.sprite=UIShapes.GradientRect(62,62,10,Color.clear,Color.clear,rim:new Color(.953f,.851f,.561f),rimWidth:1.5f);image.color=Color.white;
                    _frame.sprite=UIShapes.RoundedRect(10,Color.clear);_frame.color=Color.white;
                    _detailTexts ??= _details.GetComponentsInChildren<TextMeshProUGUI>(true);
                    foreach (var text in _detailTexts)
                    {
                        text.color=text.name=="Kind"?new Color(.953f,.851f,.561f):Color.white;
                        text.enableAutoSizing=true;text.fontSizeMin=11;text.fontSizeMax=14;
                        text.rectTransform.anchorMin=text.rectTransform.anchorMax=text.rectTransform.pivot=new Vector2(0,1);
                        text.rectTransform.sizeDelta=new Vector2(98,20);
                        text.rectTransform.anchoredPosition=new Vector2(82,text.name=="Unit"?-3:text.name=="Kind"?-24:-44);
                    }
                }
                _group.alpha = Mathf.Clamp01(open * 1.25f);
                _details.alpha = 1f;
                return true;
            }

            public void Destroy()
            {
                if (_frame != null) Object.Destroy(_frame.gameObject);
            }

        }

        private sealed class Slot
        {
            private readonly StageUnitFocus _stageFocus;
            private readonly Image _frame;
            private readonly Image _ring;
            private readonly Image _portrait;
            private readonly TextMeshProUGUI _queueMark;
            private readonly TextMeshProUGUI _adjustmentMark;
            private readonly TextMeshProUGUI _summonCaption;
            private readonly TextMeshProUGUI _stageName;
            private readonly Image _teamBand;
            private readonly CanvasGroup _group;
            private string _portraitPath;
            private float _targetY, _targetX, _x;
            private float _y;
            private bool _summonChip;
            private string _stageNameFitText;
            private (bool,string,string)? _summonCaptionState;
            private float _stageNameMinimumWidth;

            public string Key { get; private set; }
            public bool Active => _frame.gameObject.activeSelf;
            public bool Claimed { get; private set; }

            public Slot(Transform parent)
            {
                _frame = UIBuild.Panel("OrderSlot", parent, UITheme.SurfaceRaised,
                    UIShapes.Corner.Diagonal, 9, UITheme.MetalSilver, 1);
                RectTransform rect = _frame.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
                rect.sizeDelta = new Vector2(SlotSize, SlotSize);
                rect.anchoredPosition = new Vector2(18f, RowY(MaxSlots));

                _ring = UIBuild.Panel("TeamRing", _frame.transform, Color.clear,
                    UIShapes.Corner.Diagonal, 8, UITheme.MetalSilver, 2);
                UIBuild.Stretch(_ring.rectTransform, 4f, 4f);

                var portraitGo = new GameObject("Portrait", typeof(RectTransform), typeof(Image));
                portraitGo.transform.SetParent(_ring.transform, false);
                _portrait = portraitGo.GetComponent<Image>();
                _portrait.preserveAspect = true;
                _portrait.raycastTarget = false;
                UIBuild.Stretch(_portrait.rectTransform, 4f, 4f);

                _queueMark = UIBuild.Text("QueueMark", _frame.transform, string.Empty,
                    UITheme.FontCaption, UITheme.TextPrimary, TextAlignmentOptions.Center);
                UIBuild.Pin(_queueMark.rectTransform, new Vector2(1f, 1f),
                    new Vector2(24f, 24f), new Vector2(5f, 5f));

                _adjustmentMark = UIBuild.Text("AdjustmentMark", _frame.transform, string.Empty,
                    UITheme.FontTitle, UITheme.Accent, TextAlignmentOptions.Center);
                UIBuild.Pin(_adjustmentMark.rectTransform, new Vector2(1f, 0.5f),
                    new Vector2(30f, 34f), new Vector2(14f, 0f));

                _summonCaption = UIBuild.Text("SummonOwnerChip", _frame.transform, "", 11,
                    UITheme.TextPrimary, TextAlignmentOptions.MidlineLeft);
                UIBuild.Pin(_summonCaption.rectTransform, new Vector2(0, .5f), new Vector2(38, 40), new Vector2(43, 0));
                _summonCaption.raycastTarget = false;
                _summonCaption.enableAutoSizing = true;
                _summonCaption.fontSizeMin = _summonCaption.fontSizeMax = 11;
                _summonCaption.textWrappingMode = TextWrappingModes.NoWrap;
                _summonCaption.overflowMode = TextOverflowModes.Overflow;

                _stageName=UIBuild.Text("StageOrderName",_frame.transform,"",11,Color.white,TextAlignmentOptions.Center);
                _stageName.gameObject.SetActive(false);
                _teamBand=UIBuild.Solid("StageTeamBand",_ring.transform,Color.white);_teamBand.gameObject.SetActive(false);
                _group = UIBuild.Group(_frame.gameObject);
                _group.blocksRaycasts = false;
                _frame.gameObject.SetActive(false);
                _stageFocus = StageUnitFocus.Attach(_frame, _group);
            }

            public void BeginLayout() => Claimed = false;

            public void Bind(ActionScheduler.Reservation reservation, int row, bool current, AdjustmentCue cue, int expanded)
            {
                Unit unit = reservation.Unit;
                _stageFocus.Bind(unit);
                if (unit == null)
                {
                    Release();
                    return;
                }

                bool newlyBound = Key != reservation.StableKey || !Active;
                Key = reservation.StableKey;
                Claimed = true;
                _targetY = Horizontal ? -8f : RowY(row);
                _targetX = Horizontal ? QueueX(row, expanded) : 18f;
                if (newlyBound)
                {
                    _y = _targetY - 20f; _x = _targetX;
                    _group.alpha = 0f;
                    _frame.gameObject.SetActive(true);
                }

                Color team = Horizontal ? (unit.IsEnemy ? new Color(224f/255,90f/255,104f/255) : new Color(40f/255,199f/255,174f/255)) : unit.IsEnemy ? new Color(.94f,.42f,.47f) : UITheme.Accent;
                Color border = current || reservation.IsQueued ? team : UITheme.MetalSilver;
                _frame.sprite = UIShapes.Surface(9, UITheme.SurfaceRaised, UIShapes.Corner.Diagonal,
                    border, current || reservation.IsQueued ? 1 : 0);
                _ring.sprite = UIShapes.Surface(8, Color.clear, UIShapes.Corner.Diagonal, team, 1);
                _frame.rectTransform.localScale = Vector3.one * (current ? (Horizontal ? 1.3f : 1.06f) : 1f);
                bool summonChip = VisualModeState.Current == VisualMode.Stage && unit.IsSummon;
                _summonChip = summonChip;
                _frame.rectTransform.sizeDelta = summonChip ? (current?new Vector2(96,62):new Vector2(80,48)) : new Vector2(SlotSize, SlotSize);
                _summonCaption.color=Horizontal?Color.white:UITheme.TextPrimary;
                string summonName = unit.UnitName == "날개의 수호령" ? "수호령" : unit.UnitName;
                var captionState=(summonChip,summonChip?unit.SummonOwner.UnitName:null,summonName);
                if(_summonCaptionState!=captionState)
                {
                    _summonCaptionState=captionState;
                    _summonCaption.text=summonChip?unit.SummonOwner.UnitName+"\n"+summonName:"";
                }
                if(summonChip)UIBuild.Pin(_summonCaption.rectTransform,new Vector2(0,.5f),new Vector2(36,40),new Vector2(current?70:54,0));
                if (summonChip)
                {
                    var ring = _ring.rectTransform;
                    ring.anchorMin = ring.anchorMax = ring.pivot = new Vector2(0, .5f);
                    ring.sizeDelta = current ? new Vector2(54,54) : new Vector2(36, 36); ring.anchoredPosition = new Vector2(4, 0);
                }
                else UIBuild.Stretch(_ring.rectTransform, 4, 4);
                _queueMark.text = reservation.IsQueued ? QueueMark(reservation.Kind) : string.Empty;
                _queueMark.color = Horizontal?new Color(.953f,.851f,.561f):team;
                _adjustmentMark.text = cue.Visible ? cue.Advanced ? "↑" : "↓" : string.Empty;
                _adjustmentMark.color = UITheme.Accent;
                if(Horizontal)
                {
                    _frame.sprite=UIShapes.RoundedRect(8,Color.clear);_frame.color=Color.white;
                    _frame.rectTransform.localScale=Vector3.one;
                    _frame.rectTransform.sizeDelta=summonChip?new Vector2(current?110:96,80):new Vector2(current?62:46,92);
                    var rr=_ring.rectTransform;
                    UIBuild.Pin(rr,new Vector2(0,1),new Vector2(current?62:46,current?62:46),new Vector2(0,-(current?0:16)));rr.pivot=new Vector2(0,1);
                    _ring.sprite=UIShapes.GradientRect(current?62:46,current?62:46,8,Color.clear,Color.clear,rim:current?new Color(.953f,.851f,.561f):new Color(1,1,1,.22f),rimWidth:current?1.5f:1);_ring.type=Image.Type.Simple;_ring.color=Color.white;
                    UIBuild.Stretch(_portrait.rectTransform,1.5f,1.5f);
                    _stageName.gameObject.SetActive(!summonChip);_stageName.text=unit.UnitName;
                    UIBuild.Pin(_stageName.rectTransform,new Vector2(0,0),new Vector2(current?60:46,24),new Vector2(0,4));_stageName.rectTransform.pivot=Vector2.zero;
                    if(!current)
                    {
                        if(_stageNameFitText!=unit.UnitName)
                        {
                            _stageNameFitText=unit.UnitName;
                            _stageName.enableAutoSizing=false;_stageName.fontSize=9;
                            _stageName.textWrappingMode=TextWrappingModes.NoWrap;
                            _stageNameMinimumWidth=_stageName.GetPreferredValues(unit.UnitName,float.PositiveInfinity,float.PositiveInfinity).x;
                        }
                        _stageName.enableAutoSizing=true;_stageName.fontSizeMin=9;_stageName.fontSizeMax=11;
                        _stageName.textWrappingMode=_stageNameMinimumWidth>46?TextWrappingModes.Normal:TextWrappingModes.NoWrap;
                        _stageName.alignment=_stageNameMinimumWidth>46?TextAlignmentOptions.Top:TextAlignmentOptions.Baseline;
                        _stageName.overflowMode=TextOverflowModes.Overflow;
                    }
                    else {_stageName.alignment=TextAlignmentOptions.Baseline;_stageName.enableAutoSizing=false;_stageName.fontSize=11;_stageName.textWrappingMode=TextWrappingModes.NoWrap;}
                    _teamBand.gameObject.SetActive(!current);_teamBand.color=team;
                    UIBuild.Pin(_teamBand.rectTransform,new Vector2(.5f,0),new Vector2(46,3),Vector2.zero);
                }
                else {_stageName.gameObject.SetActive(false);_teamBand.gameObject.SetActive(false);}
                LoadPortrait(unit);
            }

            public void Release()
            {
                Claimed = false;
                Key = null;
            }

            public void Tick()
            {
                if (!Active) return;
                if (!Claimed)
                {
                    _group.alpha = Damp(_group.alpha, 0f, 18f);
                    if (_group.alpha <= 0.03f) Reset();
                    return;
                }

                _y = Damp(_y, _targetY, 16f);
                _group.alpha = Damp(_group.alpha, 1f, 18f);
                _x = Damp(_x, _targetX, 16f);
                _frame.rectTransform.anchoredPosition = new Vector2(_x, _y);
            }

            public void Reset()
            {
                _stageFocus.Bind(null);
                _frame.gameObject.SetActive(false);
                Key = null;
                Claimed = false;
                _portraitPath = null;
            }

            private void LoadPortrait(Unit unit)
            {
                if (_portraitPath == unit.PortraitPath) return;
                _portraitPath = unit.PortraitPath;
                Sprite sprite = UIPortraitCrop.Face(SpriteResource.LoadPortrait(unit.PortraitPath));
                _portrait.sprite = sprite;
                _portrait.enabled = sprite != null;
            }

            private static string QueueMark(ActionScheduler.ActionKind kind) => kind switch
            {
                ActionScheduler.ActionKind.Ultimate => "궁",
                ActionScheduler.ActionKind.PriorityAdditional => "+",
                ActionScheduler.ActionKind.Additional => "+",
                ActionScheduler.ActionKind.Coordinated => "협",
                ActionScheduler.ActionKind.Special => "특",
                _ => string.Empty,
            };
        }
    }
}
