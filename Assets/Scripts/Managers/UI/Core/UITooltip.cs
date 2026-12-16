using System;
using System.Collections.Generic;
using Managers.UI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Managers.UI.Core
{
    /// <summary>
    /// 마우스를 올린 위젯의 자세한 정보를 띄우는 공용 툴팁.
    ///
    /// 카드 안에 제원을 전부 적으면 <b>일러스트를 넣을 자리가 없다.</b> 카드에는 그림과
    /// 이름·등급만 남기고, 숫자와 조건은 이쪽으로 옮긴다.
    ///
    /// 화면 전체에 하나만 존재한다. 캔버스는 다른 UI보다 위(<see cref="SortingOrder"/>)에 두어
    /// 모달 위에서도 가려지지 않는다.
    /// </summary>
    public sealed class UITooltip : MonoBehaviour
    {
        /// <summary>어떤 화면보다도 위. 모달(100)·HUD보다 크게 잡는다.</summary>
        private const int SortingOrder = 900;

        private const float MaxWidth = 480f;
        private const float PadX = 14f;
        private const float PadY = 12f;
        private const float CursorGap = 18f;
        private const float PinDelaySeconds = 0.85f;
        private const float PinExitGraceSeconds = 0.35f;

        private static UITooltip _instance;

        private RectTransform _panel;

        /// <summary>패널 뒤 그림자. 패널이 커서를 따라 움직이므로 매번 같이 옮긴다.</summary>
        private RectTransform _shadow;
        private const float ShadowBlur = 20f;
        private const float ShadowMargin = ShadowBlur + 6f;
        private RectTransform _canvasRect;
        private GraphicRaycaster _raycaster;
        private TextMeshProUGUI _title;
        private TextMeshProUGUI _body;
        private RectTransform _tagRoot;
        private Image _pinProgress;
        private Image _rarityStrip;
        private object _owner;
        private bool _commandStyle;
        private RectTransform _commandArrow, _commandLeader;
        private Vector2? _fixedScreenPoint;
        private bool _canPin;
        private bool _pinned;
        private bool _pointerOverPanel;
        private float _pinStartedAt;
        private float _releaseRequestedAt = -1f;

        private RectTransform _nestedPanel;
        private TextMeshProUGUI _nestedTitle;
        private TextMeshProUGUI _nestedBody;
        private Image _nestedStrip;
        private object _nestedOwner;
        private Vector2 _nestedScreenPoint;

        /// <summary>툴팁 한 줄. 라벨이 비면 본문만 있는 설명 줄이 된다.</summary>
        public readonly struct Line
        {
            public readonly string Label;
            public readonly string Value;
            public readonly Color Color;

            public Line(string label, string value, Color color)
            {
                Label = label;
                Value = value;
                Color = color;
            }

            public static Line Note(string text, Color color) => new(null, text, color);
        }

        private static UITooltip Instance
        {
            get
            {
                if (_instance != null) return _instance;

                Canvas canvas = UIBuild.Canvas("TooltipCanvas", SortingOrder);
                // 툴팁은 커서를 따라다니기만 한다. 레이캐스트를 먹으면 그 아래 위젯의
                // PointerExit이 발생해 툴팁이 깜빡인다.
                var raycaster = canvas.GetComponent<GraphicRaycaster>();
                if (raycaster != null) raycaster.enabled = false;

                _instance = canvas.gameObject.AddComponent<UITooltip>();
                _instance.Build(canvas);
                return _instance;
            }
        }

        private void Build(Canvas canvas)
        {
            _canvasRect = (RectTransform)canvas.transform;
            _raycaster = canvas.GetComponent<GraphicRaycaster>();

            Image panel = UIBuild.Panel("Tooltip", canvas.transform, UITheme.SurfaceRaised,
                UIShapes.Corner.Diagonal, 8, UITheme.Outline, 1);
            _panel = panel.rectTransform;
            _panel.pivot = new Vector2(0f, 1f);
            // ScreenPointToLocalPointInRectangle이 돌려주는 좌표는 캔버스 중심 기준이다.
            // 패널 앵커가 좌하단이면 같은 값을 anchoredPosition에 넣는 순간 캔버스 반 폭/높이만큼
            // 다시 밀려, 화면 하단의 슬롯에서 띄운 툴팁이 좌하단 밖으로 잘렸다.
            _panel.anchorMin = new Vector2(0.5f, 0.5f);
            _panel.anchorMax = new Vector2(0.5f, 0.5f);

            Image shadow = UIBuild.Elevate(panel, (int)ShadowBlur, 0.16f, 6f);
            _shadow = shadow.rectTransform;
            _shadow.anchorMin = _shadow.anchorMax = new Vector2(0.5f, 0.5f);
            _shadow.pivot = new Vector2(0f, 1f);

            // 등급 띠는 둥근 모서리 안쪽에서 끝나야 모서리 곡선과 겹치지 않는다.
            _rarityStrip = UIBuild.Solid("Rarity", _panel, UITheme.Accent);
            _rarityStrip.rectTransform.anchorMin = new Vector2(0f, 1f);
            _rarityStrip.rectTransform.anchorMax = new Vector2(1f, 1f);
            _rarityStrip.rectTransform.pivot = new Vector2(0.5f, 1f);
            _rarityStrip.rectTransform.sizeDelta = new Vector2(-20f, 2f);
            _rarityStrip.rectTransform.anchoredPosition = new Vector2(0f, -1f);

            _title = UIBuild.Text("Title", _panel, "", UITheme.FontReadHeading, UITheme.TextPrimary,
                TextAlignmentOptions.TopLeft, wrap: true);
            _body = UIBuild.Text("Body", _panel, "", UITheme.FontReadSmall, UITheme.TextSecondary,
                TextAlignmentOptions.TopLeft, wrap: true);

            _tagRoot = UIBuild.Container("Tags", _panel);

            _pinProgress = UIBuild.RadialBar("PinProgress", _panel, UITheme.Accent, UITheme.Track,
                diameter: 20, innerRatio: 0.68f);
            RectTransform pin = (RectTransform)_pinProgress.transform.parent;
            pin.anchorMin = pin.anchorMax = new Vector2(1f, 1f);
            pin.pivot = new Vector2(1f, 1f);
            pin.sizeDelta = new Vector2(20f, 20f);
            pin.anchoredPosition = new Vector2(-8f, -8f);

            var pointer = _panel.gameObject.AddComponent<TooltipPanelPointer>();
            pointer.Owner = this;

            BuildNested(canvas.transform);

            _panel.gameObject.SetActive(false);
        }

        private void BuildNested(Transform parent)
        {
            Image panel = UIBuild.Panel("NestedTooltip", parent, UITheme.SurfaceRaised,
                UIShapes.Corner.Diagonal, 8, UITheme.Outline, 1);
            _nestedPanel = panel.rectTransform;
            _nestedPanel.anchorMin = _nestedPanel.anchorMax = new Vector2(0.5f, 0.5f);
            _nestedPanel.pivot = new Vector2(0f, 1f);
            panel.raycastTarget = false;

            _nestedStrip = UIBuild.Solid("Rarity", _nestedPanel, UITheme.Accent);
            _nestedStrip.rectTransform.anchorMin = new Vector2(0f, 1f);
            _nestedStrip.rectTransform.anchorMax = new Vector2(1f, 1f);
            _nestedStrip.rectTransform.pivot = new Vector2(0.5f, 1f);
            _nestedStrip.rectTransform.sizeDelta = new Vector2(-20f, 2f);
            _nestedStrip.rectTransform.anchoredPosition = new Vector2(0f, -1f);
            _nestedStrip.raycastTarget = false;

            _nestedTitle = UIBuild.Text("Title", _nestedPanel, "", UITheme.FontBody,
                UITheme.TextPrimary, TextAlignmentOptions.TopLeft, wrap: true);
            _nestedTitle.raycastTarget = false;
            _nestedBody = UIBuild.Text("Body", _nestedPanel, "", UITheme.FontCaption,
                UITheme.TextSecondary, TextAlignmentOptions.TopLeft, wrap: true);
            _nestedBody.raycastTarget = false;
            _nestedPanel.gameObject.SetActive(false);
        }

        /// <summary>툴팁을 띄운다. <paramref name="owner"/>는 누가 띄웠는지 구분하는 표식이다.</summary>
        public static void Show(object owner, string title, IReadOnlyList<Line> lines, Color accent)
            => Show(owner, title, lines, accent, null, null);

        /// <summary>캐릭터 툴팁처럼 상호작용 가능한 태그 칩을 함께 띄운다.</summary>
        public static void Show(object owner, string title, IReadOnlyList<Line> lines, Color accent,
            IReadOnlyList<UnitTagCatalog.Definition> tags)
            => Show(owner, title, lines, accent, null, tags);

        /// <summary>터치처럼 커서가 없는 입력에서는 지정한 화면 좌표에 고정해 띄운다.</summary>
        public static void ShowAt(object owner, string title, IReadOnlyList<Line> lines, Color accent,
            Vector2 screenPoint)
            => Show(owner, title, lines, accent, screenPoint, null);

        private static void Show(object owner, string title, IReadOnlyList<Line> lines, Color accent,
            Vector2? screenPoint, IReadOnlyList<UnitTagCatalog.Definition> tags)
        {
            if (UIDragSource.Current != null) return;
            UITooltip tip = Instance;
            tip._owner = owner;
            tip._commandStyle = owner is TooltipTrigger trigger && trigger.CommandStyle;
            tip._panel.GetComponent<Image>().sprite = tip._commandStyle
                ? UIShapes.RoundedRect(12,new Color(14f/255,26f/255,46f/255,.95f),new Color(243f/255,217f/255,143f/255,.55f),1)
                : UIShapes.Surface(8,UITheme.SurfaceRaised,UIShapes.Corner.Diagonal,UITheme.Outline,1);
            tip._rarityStrip.gameObject.SetActive(!tip._commandStyle);
            if(tip._commandArrow==null) {
                var arrow=UIBuild.Solid("CommandArrow",tip._panel,new Color(243f/255,217f/255,143f/255));
                var leader = UIBuild.Solid("CommandLeader", tip._panel, arrow.color);
                leader.raycastTarget = false;
                tip._commandLeader = leader.rectTransform;
                tip._commandLeader.anchorMin = tip._commandLeader.anchorMax = Vector2.zero;
                arrow.sprite=UIShapes.DownTriangle();arrow.raycastTarget=false;tip._commandArrow=arrow.rectTransform;
                tip._commandArrow.anchorMin=tip._commandArrow.anchorMax=Vector2.zero;tip._commandArrow.pivot=new Vector2(.5f,1);tip._commandArrow.sizeDelta=new Vector2(12,7);
            }
            tip._commandArrow.gameObject.SetActive(tip._commandStyle);
            tip._commandLeader.gameObject.SetActive(tip._commandStyle);
            tip._title.color = tip._commandStyle ? UITheme.TextOnDark : UITheme.TextPrimary;
            tip._body.color = tip._commandStyle ? UITheme.TextOnDarkSecondary : UITheme.TextSecondary;
            var titleScale=tip._title.GetComponent<UIScaledText>();titleScale.BaseSize=tip._commandStyle?17:UITheme.FontReadHeading;titleScale.Apply();
            var bodyScale=tip._body.GetComponent<UIScaledText>();bodyScale.BaseSize=tip._commandStyle?12.5f:UITheme.FontReadSmall;bodyScale.Apply();
            tip._fixedScreenPoint = screenPoint;
            tip._canPin = !tip._commandStyle && !screenPoint.HasValue;
            tip._pinned = false;
            tip._pointerOverPanel = false;
            tip._pinStartedAt = Time.unscaledTime;
            tip._releaseRequestedAt = -1f;
            if (tip._raycaster != null) tip._raycaster.enabled = false;
            tip._rarityStrip.color = accent;
            tip._title.text = title ?? "";
            GameTermLinks.Attach(tip._body,linkColor:tip._commandStyle?new Color(.76f,.72f,1):new Color(33f/255,54f/255,92f/255));
            tip._body.text = Compose(lines,tip._commandStyle);
            UnitTagCatalog.BuildChips(tip._tagRoot, tags, accent, nestedTooltip: true);
            tip._tagRoot.gameObject.SetActive(tags != null && tags.Count > 0);
            tip._pinProgress.fillAmount = 0f;
            tip._pinProgress.transform.parent.gameObject.SetActive(tip._canPin);
            tip.HideNestedInternal(null, force: true);
            tip._panel.gameObject.SetActive(true);
            tip._shadow.gameObject.SetActive(true);
            tip.Layout();
            tip.FollowCursor();
        }

        /// <summary>이 소유자의 툴팁이 지금 떠 있는가.</summary>
        public static bool IsShowing(object owner)
            => owner != null && _instance != null && _instance._owner == owner &&
               _instance._panel != null && _instance._panel.gameObject.activeSelf;

        /// <summary>
        /// 떠 있는 툴팁의 내용만 바꾼다. 현재 골드처럼 열려 있는 동안 바뀌는 값을 위해서다 —
        /// 위치 · 고정(핀) · 고정 좌표는 그대로 두고 크기만 다시 잰다. 다른 소유자의 툴팁이면 아무것도 하지 않는다.
        /// </summary>
        public static void Refresh(object owner, string title, IReadOnlyList<Line> lines, Color accent)
        {
            if (!IsShowing(owner)) return;
            UITooltip tip = _instance;
            tip._rarityStrip.color = accent;
            tip._title.text = title ?? "";
            tip._body.text = Compose(lines,tip._commandStyle);
            tip.Layout();
            if (!tip._pinned) tip.FollowCursor();
            else
            {
                tip._shadow.sizeDelta = tip._panel.sizeDelta + new Vector2(ShadowBlur * 2f, ShadowBlur * 2f);
                tip._shadow.anchoredPosition = tip._panel.anchoredPosition + new Vector2(-ShadowBlur, ShadowBlur - 6f);
            }
        }

        /// <summary>
        /// 누가 띄웠든 지금 떠 있는 툴팁을 닫는다. 누르면 뜨는 상세 카드가 열릴 때 부른다 —
        /// 커서가 아직 칸 위에 있어 호버 툴팁이 상세 카드를 덮어 버튼 글자를 가렸다.
        /// 커서가 칸을 나갔다 다시 들어오면 평소처럼 다시 뜬다.
        /// </summary>
        public static void HideAny()
        {
            if (_instance == null || _instance._owner == null) return;
            _instance.Close();
        }

        /// <summary>이 소유자가 띄운 툴팁만 닫는다. 다른 위젯이 이미 가져갔으면 두고 나간다.</summary>
        public static void Hide(object owner)
        {
            if (_instance == null || _instance._owner != owner) return;
            if (_instance._pinned)
            {
                _instance._releaseRequestedAt = Time.unscaledTime;
                return;
            }

            _instance.Close();
        }

        private void Close()
        {
            _owner = null;
            _fixedScreenPoint = null;
            _pinned = false;
            _pointerOverPanel = false;
            _releaseRequestedAt = -1f;
            if (_raycaster != null) _raycaster.enabled = false;
            if (_panel != null) _panel.gameObject.SetActive(false);
            if (_shadow != null) _shadow.gameObject.SetActive(false);
            HideNestedInternal(null, force: true);
        }

        private static string Compose(IReadOnlyList<Line> lines,bool commandStyle=false)
        {
            if (lines == null || lines.Count == 0) return "";

            var builder = new System.Text.StringBuilder();
            for (int i = 0; i < lines.Count; i++)
            {
                if (i > 0) builder.Append('\n');
                Line line = lines[i];
                string hex = ColorUtility.ToHtmlStringRGB(line.Color);

                if (string.IsNullOrEmpty(line.Label))
                {
                    builder.Append($"<color=#{hex}>{line.Value}</color>");
                    continue;
                }

                string muted = ColorUtility.ToHtmlStringRGB(commandStyle?UITheme.TextOnDarkSecondary:UITheme.TextMuted);
                builder.Append($"<color=#{muted}>{line.Label}</color>  <color=#{hex}>{line.Value}</color>");
            }
            return builder.ToString();
        }

        /// <summary>내용에 맞춰 패널 크기를 잡는다. 폭은 최대치를 넘지 않는다.</summary>
        private void Layout()
        {
            Rect safe = SafeCanvasRect();
            float maxWidth = Mathf.Min(_commandStyle ? 300f : MaxWidth, Mathf.Max(PadX * 2f + 1f, safe.width - ShadowMargin * 2f));
            float inner = maxWidth - PadX * 2f;
            float titleInner = Mathf.Max(1f, inner - 30f);

            _title.rectTransform.sizeDelta = new Vector2(titleInner, 0f);
            _body.rectTransform.sizeDelta = new Vector2(inner, 0f);

            Vector2 titleSize = _title.GetPreferredValues(_title.text, titleInner, 0f);
            Vector2 bodySize = _body.GetPreferredValues(_body.text, inner, 0f);
            bool hasBody = !string.IsNullOrEmpty(_body.text);
            bool hasTags = _tagRoot.gameObject.activeSelf;

            float tagWidth = hasTags ? Mathf.Min(inner, _tagRoot.childCount * 78f) : 0f;
            float width = Mathf.Min(inner, Mathf.Max(titleSize.x + 30f, Mathf.Max(bodySize.x, tagWidth))) + PadX * 2f;
            if (_commandStyle) width=maxWidth;
            float gap = hasBody ? 8f : 0f;
            float tagGap = hasTags ? 8f : 0f;
            float tagHeight = hasTags ? 30f : 0f;
            float height = titleSize.y + gap + (hasBody ? bodySize.y : 0f) + tagGap + tagHeight + PadY * 2f;

            _panel.sizeDelta = new Vector2(width, height);

            Place(_title.rectTransform, PadY, titleSize.y, width, 30f);
            Place(_body.rectTransform, PadY + titleSize.y + gap, bodySize.y, width);
            _body.gameObject.SetActive(hasBody);
            Place(_tagRoot, PadY + titleSize.y + gap + (hasBody ? bodySize.y : 0f) + tagGap,
                tagHeight, width);
        }

        private static void Place(RectTransform rect, float top, float height, float width, float rightInset = 0f)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = new Vector2(width - PadX * 2f - rightInset, height);
            rect.anchoredPosition = new Vector2(PadX, -top);
        }

        private void Update()
        {
            if (_panel != null && _panel.gameObject.activeSelf)
            {
                if (_canPin && !_pinned)
                {
                    float progress = Mathf.Clamp01((Time.unscaledTime - _pinStartedAt) / PinDelaySeconds);
                    _pinProgress.fillAmount = progress;
                    if (progress >= 1f) Pin();
                }

                if (!_pinned && !_fixedScreenPoint.HasValue) FollowCursor();

                if (_pinned && _releaseRequestedAt >= 0f && !_pointerOverPanel && _nestedOwner == null && GuideTermTooltip.Depth == 0 &&
                    Time.unscaledTime - _releaseRequestedAt >= PinExitGraceSeconds)
                {
                    Close();
                }
            }

            if (_nestedPanel != null && _nestedPanel.gameObject.activeSelf) FollowNested();
        }

        private void Pin()
        {
            _pinned = true;
            _releaseRequestedAt = -1f;
            _pinProgress.fillAmount = 1f;
            if (_raycaster != null) _raycaster.enabled = true;
        }

        internal void SetPanelHovered(bool hovered)
        {
            _pointerOverPanel = hovered;
            if (hovered) _releaseRequestedAt = -1f;
            else if (_pinned) _releaseRequestedAt = Time.unscaledTime;
        }

        internal static void ShowNested(object owner, string title, IReadOnlyList<Line> lines,
            Color accent, Vector2 screenPoint)
        {
            UITooltip tip = Instance;
            tip._nestedOwner = owner;
            if (tip._pinned) tip._releaseRequestedAt = -1f;
            tip._nestedScreenPoint = screenPoint;
            tip._nestedStrip.color = accent;
            tip._nestedTitle.text = title ?? "";
            tip._nestedBody.text = Compose(lines);
            tip._nestedPanel.gameObject.SetActive(true);
            tip._nestedPanel.SetAsLastSibling();
            tip.LayoutNested();
            tip.FollowNested();
        }

        internal static void HideNested(object owner)
        {
            if (_instance == null) return;
            _instance.HideNestedInternal(owner, force: false);
        }

        private void HideNestedInternal(object owner, bool force)
        {
            if (!force && _nestedOwner != owner) return;
            _nestedOwner = null;
            if (_nestedPanel != null) _nestedPanel.gameObject.SetActive(false);
            if (!force && _pinned && !_pointerOverPanel) _releaseRequestedAt = Time.unscaledTime;
        }

        private void LayoutNested()
        {
            Rect safe = SafeCanvasRect();
            float maxWidth = Mathf.Min(340f, Mathf.Max(PadX * 2f + 1f, safe.width - ShadowMargin * 2f));
            float inner = maxWidth - PadX * 2f;
            Vector2 titleSize = _nestedTitle.GetPreferredValues(_nestedTitle.text, inner, 0f);
            Vector2 bodySize = _nestedBody.GetPreferredValues(_nestedBody.text, inner, 0f);
            bool hasBody = !string.IsNullOrEmpty(_nestedBody.text);
            float width = Mathf.Min(inner, Mathf.Max(titleSize.x, bodySize.x)) + PadX * 2f;
            float gap = hasBody ? 7f : 0f;
            float height = titleSize.y + gap + (hasBody ? bodySize.y : 0f) + PadY * 2f;
            _nestedPanel.sizeDelta = new Vector2(width, height);
            Place(_nestedTitle.rectTransform, PadY, titleSize.y, width);
            Place(_nestedBody.rectTransform, PadY + titleSize.y + gap, bodySize.y, width);
            _nestedBody.gameObject.SetActive(hasBody);
        }

        private void FollowNested()
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    _canvasRect, _nestedScreenPoint, null, out Vector2 local)) return;

            Vector2 size = _nestedPanel.sizeDelta;
            Rect canvas = SafeCanvasRect();
            float x = local.x + CursorGap;
            float y = local.y - CursorGap;
            if (x + size.x > canvas.xMax) x = local.x - CursorGap - size.x;
            if (y - size.y < canvas.yMin) y = local.y + CursorGap + size.y;
            _nestedPanel.anchoredPosition = new Vector2(
                Mathf.Clamp(x, canvas.xMin, Mathf.Max(canvas.xMin, canvas.xMax - size.x)),
                Mathf.Clamp(y, Mathf.Min(canvas.yMax, canvas.yMin + size.y), canvas.yMax));
        }

        /// <summary>커서 오른쪽 아래에 붙이되, 화면 밖으로 나가면 반대편으로 접는다.</summary>
        private void FollowCursor()
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    _canvasRect, _fixedScreenPoint ?? CursorScreenPosition(), null, out Vector2 local))
            {
                return;
            }

            Vector2 size = _panel.sizeDelta;
            Rect canvas = SafeCanvasRect();
            if(_commandStyle && _owner is TooltipTrigger command && command.CommandAnchor!=null) {
                Vector2 point=command.CommandAnchor();
                var camera=_canvasRect.GetComponent<Canvas>().worldCamera;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect,point,camera,out var anchor);
                Vector2 bottom = CommandPosition(command.CommandObstacles, anchor, size, canvas, camera);
                _panel.anchoredPosition = bottom + Vector2.up * size.y;
                // 패널이 옆으로 비켜도 화살표는 원래 명령 버튼 중심에 남긴다.
                float arrowX = anchor.x - bottom.x;
                float joinX = Mathf.Clamp(arrowX, 12, size.x - 12);
                _commandArrow.anchoredPosition = new Vector2(arrowX, 0);
                _commandLeader.anchoredPosition = new Vector2((joinX + arrowX) * .5f, 0);
                _commandLeader.sizeDelta = new Vector2(Mathf.Abs(joinX - arrowX), 1.5f);
                _shadow.sizeDelta=size+new Vector2(ShadowBlur*2,ShadowBlur*2);
                _shadow.anchoredPosition=_panel.anchoredPosition+new Vector2(-ShadowBlur,ShadowBlur-6);
                return;
            }
            // 그림자까지 노치와 화면 밖으로 나가지 않게 패널 가용 영역을 안쪽으로 줄인다.
            canvas.xMin += ShadowMargin;
            canvas.xMax -= ShadowMargin;
            canvas.yMin += ShadowMargin;
            canvas.yMax -= ShadowMargin;
            float x = local.x + CursorGap;
            float y = local.y - CursorGap;

            if (x + size.x > canvas.xMax) x = local.x - CursorGap - size.x;
            if (y - size.y < canvas.yMin) y = local.y + CursorGap + size.y;

            _panel.anchoredPosition = new Vector2(
                Mathf.Clamp(x, canvas.xMin, Mathf.Max(canvas.xMin, canvas.xMax - size.x)),
                Mathf.Clamp(y, Mathf.Min(canvas.yMax, canvas.yMin + size.y), canvas.yMax));

            _shadow.sizeDelta = size + new Vector2(ShadowBlur * 2f, ShadowBlur * 2f);
            _shadow.anchoredPosition = _panel.anchoredPosition + new Vector2(-ShadowBlur, ShadowBlur - 6f);
        }

        private readonly List<Rect> _commandBlocks = new();

        // 발밑 판을 피해 위로 올라가기 전에 같은 높이에서 버튼에 가장 가까운 빈 곳을 찾는다.
        private Vector2 CommandPosition(IReadOnlyList<Rect> obstacles, Vector2 anchor, Vector2 size, Rect canvas, Camera camera)
        {
            _commandBlocks.Clear();
            if (obstacles != null)
                for (int i = 0; i < obstacles.Count; i++)
                {
                    Rect r = obstacles[i];
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, r.min, camera, out var lo);
                    RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, r.max, camera, out var hi);
                    _commandBlocks.Add(Rect.MinMaxRect(lo.x - 8, lo.y - 8, hi.x + 8, hi.y + 8));
                }
            _commandBlocks.Sort((a,b) => a.yMin.CompareTo(b.yMin));
            float minX = canvas.xMin + 8;
            float maxX = Mathf.Max(minX, canvas.xMax - size.x - 8);
            float center = anchor.x - size.x * .5f;
            Vector2 best = new(Mathf.Clamp(center, minX, maxX), float.PositiveInfinity);
            TryPosition(best.x);
            foreach (var block in _commandBlocks)
            {
                TryPosition(block.xMin - size.x);
                TryPosition(block.xMax);
            }
            best.y = Mathf.Min(best.y, canvas.yMax - size.y - 8);
            return best;

            void TryPosition(float x)
            {
                if (x < minX || x > maxX) return;
                float y = anchor.y;
                foreach (var block in _commandBlocks)
                {
                    if (block.yMin >= y + size.y) break;
                    if (x < block.xMax && x + size.x > block.xMin && y < block.yMax) y = block.yMax;
                }
                if (y < best.y || (y == best.y && Mathf.Abs(x - center) < Mathf.Abs(best.x - center)))
                    best = new Vector2(x, y);
            }
        }

        internal static TextMeshProUGUI[] DebugCommandLabels => _instance!=null&&_instance._commandStyle&&_instance._panel.gameObject.activeInHierarchy?new[]{_instance._title,_instance._body}:System.Array.Empty<TextMeshProUGUI>();
        internal static bool DebugCommandPosition(out string actual)
        {
            var tip=_instance;if(tip==null||!tip._panel.gameObject.activeInHierarchy||tip._owner is not TooltipTrigger trigger||trigger.CommandAnchor==null){actual="missing tooltip";return false;}
            tip.FollowCursor();
            Rect Bounds(RectTransform r){var corners=new Vector3[4];r.GetWorldCorners(corners);var canvas=r.GetComponentInParent<Canvas>().rootCanvas;Camera cam=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;Vector2 lo=new(float.PositiveInfinity,float.PositiveInfinity),hi=new(float.NegativeInfinity,float.NegativeInfinity);foreach(var c in corners){var p=RectTransformUtility.WorldToScreenPoint(cam,c);lo=Vector2.Min(lo,p);hi=Vector2.Max(hi,p);}return Rect.MinMaxRect(lo.x,lo.y,hi.x,hi.y);}
            var rect=Bounds(tip._panel);var anchor=trigger.CommandAnchor();var arrow=Bounds(tip._commandArrow);
            float overlap = 0;
            if (trigger.CommandObstacles != null)
                foreach (var q in trigger.CommandObstacles)
                    overlap += Mathf.Max(0, Mathf.Min(rect.xMax,q.xMax)-Mathf.Max(rect.xMin,q.xMin)) *
                               Mathf.Max(0, Mathf.Min(rect.yMax,q.yMax)-Mathf.Max(rect.yMin,q.yMin));
            float center=rect.center.x-anchor.x,arrowError=arrow.center.x-anchor.x,bottom=rect.yMin-anchor.y;
            actual=$"rect={rect}; anchor={anchor}; centerDeltaPx={center:F4}; arrowDeltaPx={arrowError:F4}; bottomDeltaPx={bottom:F4}; obstacleOverlapPx2={overlap:R}";
            return rect.xMin>=0&&rect.yMin>=0&&rect.xMax<=Screen.width&&rect.yMax<=Screen.height&&overlap==0&&Mathf.Abs(arrowError)<=.5f&&bottom>=-.5f;
        }
        private Rect SafeCanvasRect()
        {
            Rect safe = Screen.safeArea;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    _canvasRect, safe.min, null, out Vector2 min) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    _canvasRect, safe.max, null, out Vector2 max))
            {
                return _canvasRect.rect;
            }

            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private static Vector2 CursorScreenPosition()
        {
#if ENABLE_INPUT_SYSTEM
            UnityEngine.InputSystem.Mouse mouse = UnityEngine.InputSystem.Mouse.current;
            return mouse != null ? mouse.position.ReadValue() : Vector2.zero;
#else
            return Input.mousePosition;
#endif
        }
    }

    /// <summary>
    /// 위젯에 붙이는 호버 감지기. 내용은 지연 생성한다 —
    /// 목록의 모든 항목이 미리 문자열을 만들면 스크롤할 때마다 낭비가 크다.
    /// </summary>
    public sealed class TooltipTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
        IPointerDownHandler, IPointerUpHandler, IPointerMoveHandler
    {
        private static bool _suppressDropHover;
        private static Vector2 _dropPointer;
        private bool _waitingForMove;
        public static void SuppressAfterDrop(Vector2 pointer)
        { _suppressDropHover=true;_dropPointer=pointer;UITooltip.HideAny(); }
        public static bool IsDropHoverSuppressed(Vector2 pointer)
        {
            if(!_suppressDropHover)return false;
            if((pointer-_dropPointer).sqrMagnitude<64f)return true;
            _suppressDropHover=false;return false;
        }
        private const float TouchHoldSeconds = 0.55f;
        private const float TouchMoveTolerance = 18f;

        public bool CommandStyle { get; set; }
        public Func<Vector2> CommandAnchor { get; set; }
        internal IReadOnlyList<Rect> CommandObstacles { get; set; }
        private Func<string> _title;
        private Func<IReadOnlyList<UITooltip.Line>> _lines;
        private Color _accent = UITheme.Accent;
        private PointerEventData _touchEvent;
        private Vector2 _touchStart;
        private float _touchStartedAt;
        private bool _touchTooltipShown;

        /// <summary>호버하면 툴팁이 뜨도록 만든다. 이미 붙어 있으면 내용만 갈아 끼운다.</summary>
        public static TooltipTrigger Attach(GameObject target, Func<string> title,
            Func<IReadOnlyList<UITooltip.Line>> lines, Color accent)
        {
            if (target == null) return null;

            // 레이캐스트를 받는 그래픽이 있어야 포인터 이벤트가 들어온다.
            var graphic = target.GetComponent<Graphic>();
            if (graphic != null) graphic.raycastTarget = true;

            var trigger = target.GetComponent<TooltipTrigger>();
            if (trigger == null) trigger = target.AddComponent<TooltipTrigger>();

            trigger._title = title;
            trigger._lines = lines;
            trigger._accent = accent;
            return trigger;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (IsTouch(eventData)) return;
            if (_title == null) return;
            if(IsDropHoverSuppressed(eventData.position))
            {_waitingForMove=true;return;}
            _suppressDropHover=false;
            UITooltip.Show(this, _title(), _lines?.Invoke(), _accent);
        }

        /// <summary>이 위젯의 툴팁이 떠 있으면 내용을 다시 만든다. 떠 있지 않으면 문자열도 만들지 않는다.</summary>
        public void RefreshIfShown()
        {
            if (_title == null || !UITooltip.IsShowing(this)) return;
            UITooltip.Refresh(this, _title(), _lines?.Invoke(), _accent);
        }

        /// <summary>커서 없이 지정한 화면 좌표에 이 위젯의 툴팁을 띄운다(터치 길게 누르기와 같은 경로).</summary>
        public void ShowAt(Vector2 screenPoint)
        {
            if (_title == null) return;
            UITooltip.ShowAt(this, _title(), _lines?.Invoke(), _accent, screenPoint);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _waitingForMove=false;
            if (!IsTouch(eventData)) UITooltip.Hide(this);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!IsTouch(eventData) || _title == null) return;
            _touchEvent = eventData;
            _touchStart = eventData.position;
            _touchStartedAt = Time.unscaledTime;
            _touchTooltipShown = false;
        }

        public void OnPointerMove(PointerEventData eventData)
        {
            if(!IsTouch(eventData)&&_waitingForMove&&(eventData.position-_dropPointer).sqrMagnitude>=64f)
            {_waitingForMove=false;_suppressDropHover=false;if(_title!=null)UITooltip.Show(this,_title(),_lines?.Invoke(),_accent);}
            if (_touchEvent == null || eventData.pointerId != _touchEvent.pointerId) return;
            if ((eventData.position - _touchStart).sqrMagnitude > TouchMoveTolerance * TouchMoveTolerance)
                CancelTouch();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (_touchEvent == null || eventData.pointerId != _touchEvent.pointerId) return;
            if (_touchTooltipShown) eventData.eligibleForClick = false;
            CancelTouch();
        }

        private void Update()
        {
            if (_touchEvent == null || _touchTooltipShown ||
                Time.unscaledTime - _touchStartedAt < TouchHoldSeconds) return;

            // EventSystem이 같은 PointerEventData로 click 여부를 결정하므로 길게 누른 입력은
            // Button/EventTrigger의 본 동작으로 이어지지 않는다.
            _touchEvent.eligibleForClick = false;
            _touchTooltipShown = true;
            UITooltip.ShowAt(this, _title(), _lines?.Invoke(), _accent, _touchStart);
        }

        private void CancelTouch()
        {
            if (_touchTooltipShown) UITooltip.Hide(this);
            _touchEvent = null;
            _touchTooltipShown = false;
        }

        private static bool IsTouch(PointerEventData eventData) => UIPointerKind.IsTouch(eventData);

        private void OnDisable()
        {
            CancelTouch();
            UITooltip.Hide(this);
        }
    }

    /// <summary>고정된 상위 툴팁 안의 태그가 띄우는 두 번째 설명 카드.</summary>
    public sealed class NestedTooltipTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private string _title;
        private Func<IReadOnlyList<UITooltip.Line>> _lines;
        private Color _accent;

        public static NestedTooltipTrigger Attach(GameObject target, string title,
            Func<IReadOnlyList<UITooltip.Line>> lines, Color accent)
        {
            if (target == null) return null;
            var graphic = target.GetComponent<Graphic>();
            if (graphic != null) graphic.raycastTarget = true;
            var trigger = target.GetComponent<NestedTooltipTrigger>();
            if (trigger == null) trigger = target.AddComponent<NestedTooltipTrigger>();
            trigger._title = title;
            trigger._lines = lines;
            trigger._accent = accent;
            return trigger;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            UITooltip.ShowNested(this, _title, _lines?.Invoke(), _accent,
                eventData?.position ?? Vector2.zero);
        }

        public void OnPointerExit(PointerEventData eventData) => UITooltip.HideNested(this);
        private void OnDisable() => UITooltip.HideNested(this);
    }

    /// <summary>
    /// 프로그레스가 찬 뒤 툴팁 패널로 포인터가 건너왔는지 알려 준다.
    /// 평소에는 툴팁 캔버스의 레이캐스터가 꺼져 있어 원래 위젯의 호버를 방해하지 않는다.
    /// </summary>
    public sealed class TooltipPanelPointer : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public UITooltip Owner { get; set; }
        public void OnPointerEnter(PointerEventData eventData) => Owner?.SetPanelHovered(true);
        public void OnPointerExit(PointerEventData eventData) => Owner?.SetPanelHovered(false);
        private void OnDisable() => Owner?.SetPanelHovered(false);
    }
}
