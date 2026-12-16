using System.Collections.Generic;
using System.Linq;
using System.Text;
using BaseClasses;
using Codes.Base;
using Core;
using Helpers;
using Managers.UI.Core;
using Managers.UI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Managers.UI.Screens
{
    /// <summary>
    /// 런 시작 시 출전 캐릭터를 고르는 화면. 원화 미리보기와 동료 카드 격자를 사용한다.
    ///   · 후보를 초상화 타일 격자로 늘어놓는다
    ///   · 커서를 올린 캐릭터의 큰 스탠딩과 요약을 좌측에 띄운다
    ///
    /// 로스터 타일은 정사각형 초상화를, 좌측 쇼케이스는 세로 스탠딩을 우선 사용한다.
    ///
    /// 모드에 따라 단계가 다르다.
    ///   육성 모드 — 1단계 메인 1명 → [다음] → 2단계 서포터 4명 → [시작]
    ///   무한 모드 — 메인 단계 없이 서포터 5명을 바로 고른다
    ///
    /// 좌측 미리보기는 두 모드를 오간다(버튼 · Q · 패드 Y).
    ///   요약 — 큰 초상화 + 전투 성향 태그 · 한 줄 소개 · 원소와 스탯
    ///   기술 — 고유 패시브 · 일반행동 · (특수행동) · 궁극기 설명과 해금 패시브 목록
    /// 한 번 켜면 다른 캐릭터로 커서를 옮겨도 유지된다. 여러 캐릭터의 기술을 견줘 보는 용도다.
    ///
    /// 마우스 없이도 고를 수 있다(<see cref="UINavInput"/>). 커서는 격자와 아래 버튼 줄을 오가며,
    /// 격자 맨 아랫줄에서 아래로 내리면 버튼 줄로 넘어간다. 결정은 Space · Enter · 패드 A,
    /// 메인 다시 고르기는 Backspace · 패드 B, 패드 Start는 [다음]/[여정 시작]이다.
    /// </summary>
    public class CharacterSelectScreen : ModalScreen
    {
        private const int Columns = 7;
        private const int MaxParty = 5;

        /// <summary>타일 사이 간격(픽셀).</summary>
        private const float TileGap = 12f;

        protected override string CanvasName => "CharacterSelectCanvas";
        protected override int SortingOrder => 80;
        protected override string Title => "출전 캐릭터 선택";
        protected override Vector2 AnchorMin => new(0.05f, 0.06f);
        protected override Vector2 AnchorMax => new(0.95f, 0.94f);

        private RectTransform _grid;
        private ScrollRect _rosterScroll;
        private SquareGridSizer _sizer;
        private Image _preview;
        private TextMeshProUGUI _previewName;
        private TextMeshProUGUI _previewInfo;
        private RectTransform _tagStrip;
        private TextMeshProUGUI _summary;
        private TextMeshProUGUI _phaseLabel;
        private TextMeshProUGUI _stepLabel;
        private Button _primaryButton;
        private Button _backButton;
        private Button _recommendButton;
        private Image _backShadow, _recommendShadow;
        private Button _detailButton;
        private Button _previousCardButton;
        private Button _nextCardButton;
        private TextMeshProUGUI _cardLabel;

        private RectTransform _previewSlot;
        private Image _previewGlow;
        private GameObject _detailView;
        private RectTransform _detailContent;
        private TextMeshProUGUI _detailText;
        private ScrollRect _detailScroll;
        private float _detailWidth;
        private float _detailScale;
        private bool _detailMode;

        /// <summary>키보드·패드 커서. 한 장을 격자 타일이나 버튼 위로 옮겨 다닌다.</summary>
        private Image _cursor;
        private bool _cursorOnButtons;
        private int _buttonIndex;
        private readonly UINavInput _nav = new();

        /// <summary>격자에 그린 순서. 방향키 이동은 이 순서의 인덱스로 계산한다.</summary>
        private readonly List<int> _order = new();

        /// <summary>
        /// 편성 대표(첫 자리)에게 추천하는 동료(우선순위 순). 30_synergies.yaml의 고점 조합에서
        /// 지금 고를 수 있는 사람을 먼저 담고, 모자라면 대체 조합으로 채운다.
        /// </summary>
        private readonly List<int> _recommended = new();
        private string _recommendReason = "";
        private string _recommendArchetype = "";

        private readonly Dictionary<int, Image> _tiles = new();
        private readonly Dictionary<int, Image> _tileArts = new();
        private readonly Dictionary<int, int> _cardIndexByUnit = new();
        private int _hovered;

        // ── 조립 ─────────────────────────────────────────────────────

        protected override void Build()
        {
            // 좌 40%: 선택 후보를 한 명씩 크게 보여 주는 캐릭터 쇼케이스.
            Image previewPane = UIBuild.Solid("PreviewPane", Body, Color.clear);
            UIBuild.Anchor(previewPane.rectTransform, Vector2.zero, new Vector2(0.39f, 1f));
            previewPane.rectTransform.offsetMin = new Vector2(4f, 108f);
            previewPane.rectTransform.offsetMax = new Vector2(-4f, -4f);


            TextMeshProUGUI showcaseEyebrow = UIBuild.Text("ShowcaseEyebrow", previewPane.transform,
                "캐릭터 정보", 20f, UITheme.Accent, TextAlignmentOptions.Left);
            UIBuild.Anchor(showcaseEyebrow.rectTransform, new Vector2(0f, 1f), Vector2.one);
            showcaseEyebrow.rectTransform.offsetMin = new Vector2(24f, -40f);
            showcaseEyebrow.rectTransform.offsetMax = new Vector2(-24f, -16f);
            // 왼쪽이 고른 동료의 쇼케이스라는 것은 원화가 말한다. 작은 머리말은 되풀이일 뿐이라 숨긴다.
            showcaseEyebrow.gameObject.SetActive(false);

            // 설명과 버튼은 고정된 하단 구역에 두고 원화가 남은 높이를 쓴다.
            RectTransform previewSlot = UIBuild.Container("PreviewSlot", previewPane.transform);
            UIBuild.Stretch(previewSlot);
            previewSlot.offsetMin = new Vector2(24f, 290f);
            previewSlot.offsetMax = new Vector2(-24f, -12f);
            _previewSlot = previewSlot;

            // 원화 뒤 원소 빛 — 파티 창과 같은 문법. 흰 종이에 그림이 떠 보이지 않게 하고, 원소를 한눈에 알린다.
            _previewGlow = UIBuild.Solid("PreviewGlow", previewSlot, Color.white);
            _previewGlow.type = Image.Type.Simple;
            _previewGlow.raycastTarget = false;
            UIBuild.Anchor(_previewGlow.rectTransform, new Vector2(0.02f, 0.06f), new Vector2(0.98f, 1.02f));
            _preview = UIBuild.Solid("PreviewArt", previewSlot, Color.white);
            _preview.type = Image.Type.Simple;
            UIBuild.Stretch(_preview.rectTransform);
            _preview.preserveAspect = true;
            _preview.enabled = false;

            _previewName = UIBuild.Text("PreviewName", previewPane.transform, "",
                26f, UITheme.TextPrimary, TextAlignmentOptions.Center);
            AnchorFooter(_previewName.rectTransform, 234f, 278f);
            _previewName.alignment = TextAlignmentOptions.Left;

            _tagStrip = UIBuild.Container("ArchetypeTags", previewPane.transform);
            AnchorFooter(_tagStrip, 190f, 226f);

            // 소개와 기본 정보만 보여 준다. 편성 추천은 오른쪽 서포터 영역에서만 다룬다.
            _previewInfo = UIBuild.Text("PreviewInfo", previewPane.transform, "",
                UITheme.FontReadSmall, UITheme.TextSecondary, TextAlignmentOptions.TopLeft, wrap: true);
            _previewInfo.richText = true;
            AnchorFooter(_previewInfo.rectTransform, 78f, 182f);

            _previousCardButton = UIBuild.Button("PreviousCard", previewPane.transform, "‹", () => CycleCard(-1));
            UIBuild.Anchor(_previousCardButton.image.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f));
            _previousCardButton.image.rectTransform.offsetMin = new Vector2(24f, 70f);
            _previousCardButton.image.rectTransform.offsetMax = new Vector2(70f, 104f);

            _cardLabel = UIBuild.Text("SelectedCard", previewPane.transform, "", UITheme.FontMicro,
                UITheme.TextSecondary, TextAlignmentOptions.Center, wrap: true);
            AnchorFooter(_cardLabel.rectTransform, 70f, 104f);
            _cardLabel.rectTransform.offsetMin = new Vector2(76f, 70f);
            _cardLabel.rectTransform.offsetMax = new Vector2(-76f, 104f);

            _nextCardButton = UIBuild.Button("NextCard", previewPane.transform, "›", () => CycleCard(1));
            UIBuild.Anchor(_nextCardButton.image.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f));
            _nextCardButton.image.rectTransform.offsetMin = new Vector2(-70f, 70f);
            _nextCardButton.image.rectTransform.offsetMax = new Vector2(-24f, 104f);

            // 기술 상세. 코드 설명 네 덩어리는 요약 칸에 들어가지 않으므로 초상화 자리까지 쓰고 굴린다.
            _detailContent = UIBuild.ScrollArea("Detail", previewPane.transform, out ScrollRect detailScroll);
            _detailView = detailScroll.gameObject;
            _detailScroll = detailScroll;
            UIBuild.Stretch(detailScroll.viewport);
            detailScroll.viewport.offsetMin = new Vector2(24f, 84f);
            detailScroll.viewport.offsetMax = new Vector2(-24f, -106f);
            _detailText = UIBuild.Text("DetailText", _detailContent, "", UITheme.FontReadSmall, UITheme.TextPrimary,
                TextAlignmentOptions.TopLeft, wrap: true);
            _detailText.richText = true;
            _detailText.rectTransform.anchorMin = new Vector2(0f, 1f);
            _detailText.rectTransform.anchorMax = new Vector2(1f, 1f);
            _detailText.rectTransform.pivot = new Vector2(0.5f, 1f);
            _detailText.rectTransform.anchoredPosition = new Vector2(-8f, -8f);
            _detailView.SetActive(false);

            // 빈 문자열로 만들면 UIBuild.Button이 라벨 자체를 만들지 않아 이후 갱신할 글자가 없다.
            _detailButton = UIBuild.Button("DetailToggle", previewPane.transform, "기술 보기  [Q]", ToggleDetail);
            AnchorFooter(_detailButton.image.rectTransform, 18f, 66f);

            CompanionUI.Workspace(Body);
            UIArtDirection.HeaderClose("HeaderClose",Body.parent,GameManager.LoadMainMenuScene,18);
            CompanionUI.At(previewPane.rectTransform,56,28,652,710);
            CompanionUI.At(_previewSlot,0,0,652,470);
            _previewGlow.enabled=false;
            _tagStrip.gameObject.SetActive(false);

            Image rosterPane = CompanionUI.Panel("RosterPane",Body,CompanionUI.Hex("#E4EAF3"),752,28,1076,728);
            _stepLabel = UIBuild.Text("Step",Body,"",1,Color.clear);_stepLabel.gameObject.SetActive(false);
            _phaseLabel = UIBuild.Text("Phase",Body,"",1,Color.clear);_phaseLabel.gameObject.SetActive(false);
            _summary = UIBuild.Text("Summary",Body,"",1,Color.clear);_summary.gameObject.SetActive(false);
            _grid=UIBuild.ScrollArea("RosterScroll",rosterPane.transform,out _rosterScroll);
            UIBuild.Stretch(_rosterScroll.viewport,18,18);
            var layout=_grid.gameObject.AddComponent<GridLayoutGroup>();
            layout.constraint=GridLayoutGroup.Constraint.FixedColumnCount;layout.constraintCount=Columns;
            layout.spacing=new Vector2(TileGap,TileGap);layout.childAlignment=TextAnchor.UpperLeft;
            _sizer=_grid.gameObject.AddComponent<SquareGridSizer>();
            _sizer.MaxColumns=Columns;_sizer.Gap=TileGap;_sizer.ScrollContent=true;_sizer.CaptionHeight=62;
            ScreenKit.ScrollFade(_rosterScroll,CompanionUI.Hex("#E4EAF3"));

            _backButton=UIBuild.Button("Back",Body,"초기화",ClearParty,false,22);
            _recommendButton=UIBuild.Button("Recommend",Body,"추천 편성",ApplyRecommendation,false,22);
            _primaryButton=UIBuild.Button("Primary",Body,"여정 시작",OnPrimary,true,24);
            CompanionUI.At(_backButton.image.rectTransform,988,788,250,84);
            CompanionUI.At(_recommendButton.image.rectTransform,1258,788,250,84);
            CompanionUI.At(_primaryButton.image.rectTransform,1528,788,300,84);
            foreach(var button in new[]{_backButton,_recommendButton,_primaryButton})
            {
                button.image.sprite=UIShapes.RoundedRect(14,button==_primaryButton?CompanionUI.Navy:Color.white);
                button.GetComponentInChildren<TextMeshProUGUI>().fontSize=button==_primaryButton?24:22;
            }
            foreach(var button in new[]{_backButton,_recommendButton})
            {
                button.image.sprite=UIShapes.RoundedRect(14,Color.white,new Color(29/255f,42/255f,78/255f,.16f),1);
                var text=button.GetComponentInChildren<TextMeshProUGUI>();text.color=CompanionUI.Navy;text.fontStyle=FontStyles.Bold;
                var style=button.GetComponent<UIButtonStyle>();
                style.DisabledSurfaceOverride=UIShapes.RoundedRect(14,CompanionUI.Hex("#E6E9EF"));
                style.DisabledInkOverride=CompanionUI.Hex("#596374");
                UIButtonStyle.Attach(button);
                var shadow=UIBuild.Solid(button.name+"Shadow",Body,Color.white);
                shadow.sprite=UIShapes.RoundedRect(14,CompanionUI.Hex("#CBD3E0"));shadow.raycastTarget=false;
                var r=button.image.rectTransform;CompanionUI.At(shadow.rectTransform,r.anchoredPosition.x,-r.anchoredPosition.y+4,r.sizeDelta.x,r.sizeDelta.y);
                shadow.transform.SetSiblingIndex(button.transform.GetSiblingIndex());
                if(button==_backButton)_backShadow=shadow;else _recommendShadow=shadow;
            }
            var hint=CompanionUI.Panel("HimikoSelectionHint",Body,new Color(.035f,.065f,.115f,.99f),56,796,652,84,CompanionUI.Gold,2);
            var himiko=GameManager.Instance?.unitDataList?.units?.FirstOrDefault(u=>u.id==66);
            var face=UIBuild.Solid("HimikoFaceMask",hint.transform,Color.white);
            face.sprite=UIShapes.Disc(64,Color.white);CompanionUI.At(face.rectTransform,18,16,52,52);
            face.gameObject.AddComponent<Mask>().showMaskGraphic=false;
            var portrait=UIBuild.Solid("HimikoFace",face.transform,Color.white);
            portrait.sprite=UIPortraitCrop.Face(SpriteResource.LoadPortrait("HIMIKO_PORTRAIT"));portrait.type=Image.Type.Simple;
            UIBuild.Stretch(portrait.rectTransform);
            CompanionUI.Text("HimikoHint",hint.transform,"<color=#F3D98F><b>히미코</b></color>  수르트 곁에 프레이아 님을 한번 같이 세워 봐.",17,84,10,550,64,Color.white);
            hint.gameObject.SetActive(_newUnlockIds.Contains(82));

            _cursor = UIBuild.Solid("NavCursor", Body, Color.white);
            _cursor.sprite = UIShapes.Surface(8, new Color(1f, 1f, 1f, 0f), UIShapes.Corner.Diagonal,
                UITheme.Accent, 1);
            _cursor.type = Image.Type.Sliced;
            _cursor.raycastTarget = false;
            _cursor.gameObject.SetActive(false);
        }

        private static void AnchorFooter(RectTransform rect, float bottom, float top)
        {
            UIBuild.Anchor(rect, Vector2.zero, new Vector2(1f, 0f));
            rect.offsetMin = new Vector2(24f, bottom);
            rect.offsetMax = new Vector2(-24f, top);
        }

        private readonly HashSet<int> _newUnlockIds = new();

        public override void Show()
        {
            EnsureCharacterSelectionManager();
            CharacterSelectionManager.Instance?.ClearLineup();

            // 게임 모드는 무한 모드 하나다. 메인 · 서포터 단계 없이 해금한 캐릭터를 1~5명 고른다.
            _newUnlockIds.Clear();
            foreach (int id in AchievementSystem.ConsumeSelectionHighlights()) _newUnlockIds.Add(id);
            _hovered = _newUnlockIds.FirstOrDefault(id=>!IsLavoisierLocked(id));
            _recommended.Clear();
            _cardIndexByUnit.Clear();
            _cursorOnButtons = false;

            base.Show();
            _nav.Reset();
            RebuildGrid();
            int preselect=GameStartIntent.ConsumeSelectionUnit();
            if(preselect>0) { CharacterSelectionManager.Instance.AddHero(preselect);BuildRecommendation(preselect); }
            RefreshVisuals();
        }

        // ── 단계 흐름 ────────────────────────────────────────────────

        private void OnPrimary()
        {
            CharacterSelectionManager manager = CharacterSelectionManager.Instance;
            if (manager == null || manager.Lineup.Count == 0) return;
            manager.ConfirmSelection();
        }

        private void ClearParty()
        {
            CharacterSelectionManager manager = CharacterSelectionManager.Instance;
            if (manager == null || manager.Lineup.Count == 0) return;

            manager.ClearLineup();
            _recommended.Clear();
            _cursorOnButtons = false;
            RebuildGrid();
            RefreshVisuals();
        }

        // ── 격자 ─────────────────────────────────────────────────────

        private void RebuildGrid()
        {
            // 커서가 타일의 자식이면 타일과 함께 지워진다. 지우기 전에 빼 둔다.
            _cursor.transform.SetParent(Body, false);
            _cursor.gameObject.SetActive(false);

            foreach(var old in _grid.Cast<Transform>().ToArray()) {old.gameObject.SetActive(false);old.SetParent(null,false);Object.Destroy(old.gameObject);}
            _tiles.Clear();
            _tileArts.Clear();
            _order.Clear();

            List<UnitData> units = Candidates();
            _sizer.BreakAfter=units.Count(u=>!IsLavoisierLocked(u.id));
            bool divider=false;int slot=0;
            foreach(UnitData unit in units)
            {
                bool locked=IsLavoisierLocked(unit.id);
                if(locked&&!divider)
                {
                    while(slot%Columns!=0){UIBuild.Container("RosterSpacer",_grid);slot++;}
                    var line=CompanionUI.Text("LockedDivider",_grid,"잠긴 동료",15,0,0,1000,30,CompanionUI.Hex("#4A5468"),true);
                    line.gameObject.AddComponent<LayoutElement>().ignoreLayout=true;
                    CompanionUI.Panel("LockedRule",line.transform,CompanionUI.Hex("#BAC4D3"),245,18,775,1);
                    divider=true;
                }
                Image tile=UIBuild.Solid($"Unit{unit.id}",_grid,Color.white);
                var art=CompanionUI.Portrait("Art",tile.transform,unit,5,5,138,150,locked);
                UIBuild.Anchor(art.rectTransform,new Vector2(0,0),Vector2.one);
                art.rectTransform.offsetMin=new Vector2(5,40);art.rectTransform.offsetMax=new Vector2(-5,-5);
                _tileArts[unit.id]=art;
                var label=UIBuild.Text("Name",tile.transform,unit.name,17,locked?CompanionUI.Hex("#5B6577"):UITheme.TextPrimary,TextAlignmentOptions.Center);
                label.raycastTarget=false;
                UIBuild.Anchor(label.rectTransform,Vector2.zero,new Vector2(1,0));label.rectTransform.offsetMin=new Vector2(3,0);label.rectTransform.offsetMax=new Vector2(-3,40);
                if(locked)CompanionUI.Lock(art.transform,49,55);
                else
                {
                    var band=UIBuild.Solid("InformationBand",art.transform,Color.white);
                    band.color=Color.clear;band.raycastTarget=false;
                    UIBuild.Anchor(band.rectTransform,Vector2.zero,new Vector2(1,0));band.rectTransform.pivot=new Vector2(.5f,0);band.rectTransform.sizeDelta=new Vector2(0,64);
                    var shade=new Color(.024f,.04f,.08f,.86f);
                    var fade=UIBuild.Solid("Fade",band.transform,Color.white);fade.sprite=UIShapes.VerticalGradient(64,Color.clear,shade);fade.type=Image.Type.Simple;fade.raycastTarget=false;
                    UIBuild.Anchor(fade.rectTransform,new Vector2(0,1),Vector2.one);fade.rectTransform.pivot=new Vector2(.5f,1);fade.rectTransform.sizeDelta=new Vector2(0,36);
                    var floor=UIBuild.Solid("TextGround",band.transform,shade);floor.raycastTarget=false;
                    UIBuild.Anchor(floor.rectTransform,Vector2.zero,new Vector2(1,0));floor.rectTransform.pivot=new Vector2(.5f,0);floor.rectTransform.sizeDelta=new Vector2(0,28);
                    var chipInk=CompanionUI.ElementInk(unit.element);chipInk=new Color(chipInk.r*.78f,chipInk.g*.78f,chipInk.b*.78f,1);
                    var chip=CompanionUI.Panel("ElementChip",band.transform,chipInk,3,38,32,24);
                    var e=CompanionUI.Text("Element",chip.transform,CompanionUI.Element(unit.element),14,0,0,32,24,Color.white,true);e.alignment=TextAlignmentOptions.Center;
                    var role=CompanionUI.Text("RoleRow",band.transform,CompanionUI.Role(unit.id)+" · "+CompanionUI.Row(unit.id),14,39,38,92,24,Color.white);
                    UIBuild.Anchor(role.rectTransform,new Vector2(0,1),Vector2.one);
                    role.rectTransform.offsetMin=new Vector2(39,-62);role.rectTransform.offsetMax=new Vector2(-3,-38);
                    foreach(var t in new[]{e,role}){var scaled=t.GetComponent<UIScaledText>();scaled.MinimumBaseSize=14;scaled.Apply();t.textWrappingMode=TextWrappingModes.NoWrap;}
                }
                var fresh=CompanionUI.Panel("NewUnlockBadge",art.transform,CompanionUI.Gold,6,6,64,24);
                CompanionUI.Text("NewUnlockLabel",fresh.transform,"새 동료",12,4,0,60,24,UITheme.TextPrimary,true);
                fresh.gameObject.SetActive(_newUnlockIds.Contains(unit.id));
                var rec=CompanionUI.Panel("RecommendBadge",art.transform,Color.white,6,6,64,24,CompanionUI.Teal,2);
                CompanionUI.Text("RecommendLabel",rec.transform,"★추천",12,5,0,58,24,CompanionUI.Hex("#137A68"),true);
                rec.gameObject.SetActive(false);
                var order=CompanionUI.Panel("OrderBadge",art.transform,CompanionUI.Teal,0,6,30,30);
                order.rectTransform.anchorMin=order.rectTransform.anchorMax=new Vector2(1,1);order.rectTransform.anchoredPosition=new Vector2(-36,-6);
                var n=CompanionUI.Text("Order",order.transform,"",17,0,0,30,30,Color.white,true);n.alignment=TextAlignmentOptions.Center;
                order.gameObject.SetActive(false);
                int captured=unit.id;UIBuild.OnClick(tile.gameObject,()=>OnTileClicked(captured));AddHoverPreview(tile.gameObject,captured);
                _tiles[unit.id]=tile;_order.Add(unit.id);slot++;
                if(_hovered==0&&!locked)_hovered=unit.id;
            }

            _sizer.Count = slot;
            _sizer.Apply();
            _rosterScroll.verticalNormalizedPosition = 1f;
        }

        private void OnTileClicked(int unitId)
        {
            CharacterSelectionManager manager = CharacterSelectionManager.Instance;
            if (manager == null) return;

            _hovered = unitId;

            if (IsLavoisierLocked(unitId))
            {
                RefreshPreview();
                return;
            }

            int leadBefore = manager.LeadUnitId;
            bool alreadyPicked = manager.Lineup.Any(entry => entry.UnitId == unitId);
            if (alreadyPicked) manager.RemoveHero(unitId);
            else manager.AddHero(unitId);

            // 대표가 바뀌면 추천도 그 사람을 기준으로 다시 짠다.
            if (manager.LeadUnitId != leadBefore)
            {
                BuildRecommendation(manager.LeadUnitId);
                RebuildGrid();
            }

            RefreshVisuals();
        }

        /// <summary>커서가 타일 위에 올라가면 좌측 큰 초상화를 갈아 끼운다.</summary>
        private void AddHoverPreview(GameObject target, int unitId)
        {
            // EventTrigger를 붙이면 타일이 휠까지 먹어, 커서가 초상화 위에 있을 때 명단이 굴러가지 않았다.
            UIPointerEvents.On(target).Entered += () =>
            {
                _hovered = unitId;
                _cursorOnButtons = false;
                RefreshPreview();
                PlaceCursor();
            };
        }

        // ── 갱신 ─────────────────────────────────────────────────────

        private void RefreshVisuals()
        {
            CharacterSelectionManager manager = CharacterSelectionManager.Instance;
            if (manager == null) return;

            int picked = manager.Lineup.Count;

            SetTitle("출전 캐릭터 선택");
            foreach(var pair in _tiles)
            {
                int index=manager.Lineup.ToList().FindIndex(entry=>entry.UnitId==pair.Key);
                bool locked=IsLavoisierLocked(pair.Key),fresh=_newUnlockIds.Contains(pair.Key);
                pair.Value.sprite=UIShapes.RoundedRect(12,locked?CompanionUI.Hex("#D9DFE8"):Color.white,
                    fresh?CompanionUI.Gold:index>=0?CompanionUI.Teal:CompanionUI.Hex("#D2D8E3"),fresh||index>=0?3:1);
                var art=_tileArts[pair.Key];
                var badge=art.transform.Find("OrderBadge");badge.gameObject.SetActive(index>=0);
                badge.GetComponentInChildren<TextMeshProUGUI>().text=(index+1).ToString();
                art.transform.Find("RecommendBadge").gameObject.SetActive(picked>0&&!locked&&!fresh&&index<0&&_recommended.Contains(pair.Key));
            }
            _sizer.Apply();
            var separator=_grid.Find("LockedDivider") as RectTransform;
            if(separator!=null)
            {
                int open=Candidates().Count(u=>!IsLavoisierLocked(u.id));
                float rowHeight=_grid.GetComponent<GridLayoutGroup>().cellSize.y+TileGap;
                CompanionUI.At(separator,0,Mathf.CeilToInt(open/(float)Columns)*rowHeight,1000,36);
            }
            SetButton(_primaryButton,"여정 시작",picked>0);
            _primaryButton.image.sprite=UIShapes.RoundedRect(14,picked>0?CompanionUI.Navy:CompanionUI.Hex("#C9D0DB"));
            SetButtonVisible(_backButton,true);SetButtonVisible(_recommendButton,true);
            SetButton(_backButton,"초기화",picked>0,false);
            SetButton(_recommendButton,"추천 편성",picked==0?Candidates().Any(u=>CharacterSelectionManager.IsUnlocked(u)):_recommended.Count>0&&!IsRecommendationApplied(manager),false);
            _backShadow.gameObject.SetActive(_backButton.interactable);_recommendShadow.gameObject.SetActive(_recommendButton.interactable);
            Body.Find("HimikoSelectionHint").gameObject.SetActive(_newUnlockIds.Contains(82));

            RefreshPreview();
            PlaceCursor();
        }

        private void RefreshPreview()
        {
            ApplyPreviewMode();

            UnitData unit = Candidates().FirstOrDefault(candidate => candidate.id == _hovered);
            if (unit == null)
            {
                _preview.enabled = false;
                if (_previewGlow != null) _previewGlow.enabled = false;
                _previewName.text = "";
                _previewInfo.text = "";
                UIBuild.Clear(_tagStrip);
                _detailText.text = "";
                RefreshCardSelector(null);
                return;
            }

            if (_detailMode)
            {
                _previewName.text = unit.name;
                RefreshCardSelector(unit);
                ShowDetail(unit);
                return;
            }

            // 큰 쇼케이스는 세로 스탠딩을 우선하고, 없는 캐릭터만 초상화로 대체한다.
            Sprite portrait = SpriteResource.LoadStanding(unit.standing);
            if (portrait == null) portrait = LoadPortrait(unit.portrait);
            _preview.enabled = portrait != null;
            if (portrait != null) _preview.sprite = portrait;

            _previewName.text = unit.name;
            Color element = Effects.Vfx.ElementPalette.PastelColorFor(Effects.Vfx.ElementPalette.Parse(unit.element));
            _previewGlow.sprite = UIShapes.Glow(128, new Color(element.r, element.g, element.b, 0.30f));
            _previewGlow.enabled = portrait != null;
            _previewGlow.enabled = false;
            // 스탯 한 줄: Lv.1 공격 · 방어 · 속도. 롤처럼 기초값만 보여 주고 자세한 성장은 자료실에 맡긴다.
            string statText = $"공격 {unit.atkBase:0} · 방어 {unit.defBase:0} · 체력 {unit.hpBase:0} · 속도 {unit.speedBase:0}";
            var lines = new List<string>();
            if (!string.IsNullOrWhiteSpace(unit.tagline) && !IsLavoisierLocked(unit.id))
            {
                int end = unit.tagline.IndexOf(". ", System.StringComparison.Ordinal);
                string summary = end >= 0 ? unit.tagline.Substring(0, end + 1) : unit.tagline;
                lines.Add(Colored(summary, UITheme.TextPrimary));
            }
            lines.Add(statText);

            if (IsLavoisierLocked(unit.id))
                lines.Add(Colored(RoleText(unit), UITheme.TextMuted));
            _previewInfo.text = string.Join("\n\n", lines);
            CompanionUI.At(_previewInfo.rectTransform,0,538,652,132);
            CompanionUI.At(_detailButton.image.rectTransform,0,680,652,48);
            RefreshCardSelector(unit);
        }

        // 육성 카드 선택은 훈련 · 서포트 카드와 함께 사라졌다. 넘기기 버튼은 늘 꺼 둔다.
        private void CycleCard(int direction) { }

        private void RefreshCardSelector(UnitData unit)
        {
            _cardLabel.gameObject.SetActive(false);
            _previousCardButton.gameObject.SetActive(false);
            _nextCardButton.gameObject.SetActive(false);
        }
        // ── 기술 상세 ────────────────────────────────────────────────

        private void ToggleDetail()
        {
            _detailMode = !_detailMode;
            RefreshPreview();
        }

        /// <summary>요약은 초상화 + 짧은 글, 기술은 이름을 위로 올리고 나머지 자리를 설명에 준다.</summary>
        private void ApplyPreviewMode()
        {
            _previewSlot.gameObject.SetActive(!_detailMode);
            _previewInfo.gameObject.SetActive(!_detailMode);
            _tagStrip.gameObject.SetActive(false);
            _cardLabel.gameObject.SetActive(false);
            _previousCardButton.gameObject.SetActive(false);
            _nextCardButton.gameObject.SetActive(false);
            _detailView.SetActive(_detailMode);

            if (_detailMode)
            {
                UIBuild.Anchor(_previewName.rectTransform, new Vector2(0f, 1f), Vector2.one);
                _previewName.rectTransform.offsetMin = new Vector2(24f, -94f);
                _previewName.rectTransform.offsetMax = new Vector2(-24f, -48f);
            }
            else CompanionUI.At(_previewName.rectTransform,0,482,652,44);

            TextMeshProUGUI label = _detailButton.GetComponentInChildren<TextMeshProUGUI>();
            if (label != null) label.text = _detailMode ? "요약 보기  [Q]" : "기술 보기  [Q]";
        }

        /// <summary>
        /// 고유 패시브 · 일반행동 · 특수행동 · 궁극기를 설명과 함께. 해금 패시브는 이름과 레벨만 —
        /// 전부 풀어 쓰면 칸이 넘치고, 자세한 설명은 자료실에 있다.
        /// </summary>
        private void ShowDetail(UnitData unit)
        {
            var sb = new StringBuilder();

            if (IsLavoisierLocked(unit.id))
            {
                sb.Append(CodeText.Paint(RoleText(unit), UITheme.TextMuted));
            }
            else
            {
                if (!string.IsNullOrWhiteSpace(unit.tagline))
                    sb.Append($"<size={UITheme.FontCaption}>{CodeText.Paint(CodeText.Plain(unit.tagline), UITheme.TextSecondary)}</size>\n\n");

                if (unit.codes != null)
                {
                    if (unit.codes.TryGetValue("passive", out int passive))
                        CodeText.AppendBlock(sb, CodeCatalog.Slot.Passive, passive, "특성");
                    if (unit.codes.TryGetValue("normal", out int normal))
                        CodeText.AppendBlock(sb, CodeCatalog.Slot.Normal, normal, "일반행동");
                    if (unit.codes.TryGetValue("special", out int special))
                        CodeText.AppendBlock(sb, CodeCatalog.Slot.Special, special, "특수행동");
                    if (unit.codes.TryGetValue("ultimate", out int ultimate))
                        CodeText.AppendBlock(sb, CodeCatalog.Slot.Ultimate, ultimate, "궁극기");
                }

            }

            string text = sb.ToString();
            _detailText.text = text;

            // 처음 여는 프레임엔 캔버스 크기가 덜 잡혀 폭이 틀리게 읽힌다. 틀리면 줄 수를 적게 재 끝이 잘린다.
            Canvas.ForceUpdateCanvases();
            ResizeDetail();
            _detailScroll.StopMovement();
            _detailContent.anchoredPosition = Vector2.zero;
        }

        private void ResizeDetail()
        {
            _detailWidth = _detailContent.rect.width;
            _detailScale = UITheme.TextScale;
            float width = Mathf.Max(1f, _detailWidth - 16f);
            // 스크롤 본문은 글자를 축소하지 않고 전체 높이를 확보한다.
            _detailText.enableAutoSizing = false;
            _detailText.fontSize = UITheme.FontReadSmall * _detailScale;
            float height = Mathf.Ceil(_detailText.GetPreferredValues(_detailText.text, width, 0f).y);
            _detailText.rectTransform.sizeDelta = new Vector2(-16f, height);
            _detailContent.sizeDelta = new Vector2(0f, height + 40f);
        }

        // ── 키보드 · 패드 ────────────────────────────────────────────

        /// <summary>UIManager가 매 프레임 부른다. 이 화면은 MonoBehaviour가 아니다.</summary>
        public void Tick()
        {
            if (!IsVisible) return;
            if (_detailMode && (Mathf.Abs(_detailWidth - _detailContent.rect.width) > 0.5f ||
                                !Mathf.Approximately(_detailScale, UITheme.TextScale)))
                ResizeDetail();

            // 메뉴·캐릭터 창이 위에 떠 있으면 그쪽 입력이다. 뒤에서 커서가 움직이면 안 된다.
            if (GameManager.Instance?.uiManager?.IsOverlayOpen == true) return;

            // 마우스로 버튼을 누르면 EventSystem이 그 버튼을 '선택'해 두고, 이후 Space·Enter·패드 A를
            // 그 버튼의 클릭으로 보낸다. 여기서도 결정을 처리하므로 두 번 눌리게 된다. 선택을 늘 비운다.
            EventSystem events = EventSystem.current;
            if (events != null && events.currentSelectedGameObject != null &&
                events.currentSelectedGameObject.transform.IsChildOf(Body))
            {
                events.SetSelectedGameObject(null);
            }

            _nav.Poll();
            if (!_nav.Any) return;

            if (_nav.Info)
            {
                ToggleDetail();
            }

            if (_nav.Cancel)
            {
                ClearParty();
                return;
            }

            if (_nav.Start)
            {
                if (_primaryButton.interactable) OnPrimary();
                return;
            }

            if (_nav.Move != Vector2Int.zero)
            {
                if (_cursorOnButtons) MoveOnButtons(_nav.Move);
                else MoveOnGrid(_nav.Move);
                RefreshPreview();
                PlaceCursor();
            }

            if (_nav.Submit)
            {
                if (_cursorOnButtons)
                {
                    List<Button> buttons = NavButtons();
                    if (_buttonIndex < buttons.Count && buttons[_buttonIndex].interactable)
                        buttons[_buttonIndex].onClick.Invoke();
                }
                else if (_hovered != 0)
                {
                    OnTileClicked(_hovered);
                }
            }
        }

        /// <summary>
        /// 격자 안의 이동. 좌우는 줄을 넘어 이어지고, 맨 아랫줄에서 더 내리면 버튼 줄로 간다.
        /// 아랫줄이 덜 찬 격자에서 그 위 칸이 내려갈 자리가 없으면 마지막 타일로 붙는다.
        /// </summary>
        private void MoveOnGrid(Vector2Int move)
        {
            if (_order.Count == 0)
            {
                _cursorOnButtons = true;
                return;
            }

            int columns = Mathf.Clamp(_order.Count, 1, Columns);
            int index = Mathf.Max(0, _order.IndexOf(_hovered));
            int rows = Mathf.CeilToInt(_order.Count / (float)columns);

            if (move.x != 0)
            {
                index = Mathf.Clamp(index + move.x, 0, _order.Count - 1);
            }
            else if (move.y > 0)
            {
                if (index - columns >= 0) index -= columns;
            }
            else if (move.y < 0)
            {
                if (index / columns >= rows - 1)
                {
                    _cursorOnButtons = true;
                    _buttonIndex = DefaultButtonIndex();
                    return;
                }

                index = Mathf.Min(index + columns, _order.Count - 1);
            }

            _hovered = _order[index];
            EnsureHoveredVisible(index, columns, rows);
        }

        /// <summary>패드/키보드로 화면 밖 행에 도달하면 해당 행이 보이도록 목록도 함께 움직인다.</summary>
        private void EnsureHoveredVisible(int index, int columns, int rows)
        {
            if (_rosterScroll == null || rows <= 1) return;
            int row = index / Mathf.Max(1, columns);
            _rosterScroll.verticalNormalizedPosition = 1f - row / (float)(rows - 1);
        }

        private void MoveOnButtons(Vector2Int move)
        {
            List<Button> buttons = NavButtons();
            if (move.y > 0 || buttons.Count == 0)
            {
                _cursorOnButtons = false;
                return;
            }

            if (move.x != 0) _buttonIndex = Mathf.Clamp(_buttonIndex + move.x, 0, buttons.Count - 1);
        }

        /// <summary>지금 보이는 버튼, 화면 왼쪽부터. 기술 보기 버튼도 같은 줄이다.</summary>
        private List<Button> NavButtons() =>
            new[] { _detailButton, _backButton, _recommendButton, _primaryButton }
                .Where(button => button != null && button.gameObject.activeSelf)
                .ToList();

        /// <summary>버튼 줄에 내려오면 [다음]/[여정 시작]에 먼저 선다. 가장 자주 누를 버튼이다.</summary>
        private int DefaultButtonIndex() => Mathf.Max(0, NavButtons().IndexOf(_primaryButton));

        /// <summary>커서 테두리를 지금 가리키는 타일이나 버튼 위로 옮긴다.</summary>
        private void PlaceCursor()
        {
            if (_cursor == null) return;

            RectTransform target = null;
            if (_cursorOnButtons)
            {
                List<Button> buttons = NavButtons();
                if (buttons.Count == 0) _cursorOnButtons = false;
                else target = buttons[Mathf.Clamp(_buttonIndex, 0, buttons.Count - 1)].image.rectTransform;
            }

            if (!_cursorOnButtons && _tiles.TryGetValue(_hovered, out Image tile))
            {
                target = tile.rectTransform;
            }

            if (target == null)
            {
                _cursor.gameObject.SetActive(false);
                return;
            }

            _cursor.transform.SetParent(target, false);
            UIBuild.Stretch(_cursor.rectTransform, -4f, -4f);
            _cursor.transform.SetAsLastSibling();
            _cursor.gameObject.SetActive(true);
        }

        private static string RoleText(UnitData unit)
            => CharacterSelectionManager.UnlockConditionText(unit);

        private static void SetButton(Button button, string label, bool interactable, bool onAccent = true)
        {
            if (button == null) return;
            button.interactable = interactable;
            var text = button.GetComponentInChildren<TextMeshProUGUI>();
            if (text != null)
            {
                text.text = label;
                text.color = !interactable ? UITheme.TextMuted
                    : onAccent ? UITheme.TextOnAccent : CompanionUI.Navy;
                if(!onAccent&&!interactable)text.color=CompanionUI.Hex("#596374");
            }
        }

        // ── 추천 조합 ────────────────────────────────────────────────

        /// <summary>
        /// 대표의 추천 동료 넷을 정한다. 고점 조합(전 캐릭터 해금 가정)에서 지금 격자에 오른 사람을
        /// 먼저 담고, 빈자리는 최초 로스터만 쓰는 대체 조합으로 채운다. 해금이 덜 된 계정에서도
        /// 네 자리가 비지 않게 하려는 것이다.
        /// </summary>
        private void BuildRecommendation(int leadUnitId, bool fillWithoutEntry = false)
        {
            _recommended.Clear();
            _recommendReason = "";
            _recommendArchetype = "";
            if (leadUnitId <= 0) return;

            SynergyRecommendationData entry = SynergyCatalog.RecommendationFor(leadUnitId);
            if(entry==null&&!fillWithoutEntry)return;

            var available = new HashSet<int>(Candidates()
                .Where(unit => !IsLavoisierLocked(unit.id) && unit.id != leadUnitId)
                .Select(unit => unit.id));

            IEnumerable<int> Pick(SynergyLineupData lineup) =>
                lineup?.members?.Where(available.Contains) ?? Enumerable.Empty<int>();

            foreach (int id in Pick(entry?.best).Concat(Pick(entry?.basic)))
            {
                if (_recommended.Count >= MaxParty - 1) break;
                if (!_recommended.Contains(id)) _recommended.Add(id);
            }

            // 잠금 때문에 지정 조합이 비면 같은 역할 데이터로 빈 자리를 채운다.
            // 지정 후보 우선순위는 유지하고, 회복·방호·지원·딜러 순으로 열린 동료를 보충한다.
            int RolePriority(int id)=>CompanionUI.Role(id) switch {"치유"=>0,"방호"=>1,"지원"=>2,_=>3};
            foreach(int id in available.Where(id=>!_recommended.Contains(id)).OrderBy(RolePriority).ThenBy(SortOrder))
            {
                if(_recommended.Count>=MaxParty-1)break;
                _recommended.Add(id);
            }

            // 고점 조합이 통째로 들어갔으면 그 이유를, 아니면 대체 조합의 이유를 보여 준다.
            bool bestComplete = entry?.best?.members != null && entry.best.members.All(available.Contains);
            SynergyLineupData shown = bestComplete ? entry.best : entry?.basic ?? entry?.best;
            if (GameManager.Instance?.unitDataList?.units?.Any(unit =>
                unit != null && !unit.enabled && shown?.members?.Contains(unit.id) == true) == true) return;
            _recommendReason = shown?.reason?.Trim() ?? "";
            _recommendArchetype = string.IsNullOrWhiteSpace(shown?.archetype)
                ? ""
                : SynergyCatalog.ArchetypeName(shown.archetype);
        }

        /// <summary>대표 뒤 네 자리를 추천 동료로 통째로 다시 채운다. 대표는 그대로 둔다.</summary>
        private void ApplyRecommendation()
        {
            CharacterSelectionManager manager = CharacterSelectionManager.Instance;
            if (manager == null) return;

            if(manager.Lineup.Count==0)
            {
                var seed=Candidates().FirstOrDefault(CharacterSelectionManager.IsUnlocked);
                if(seed==null)return;
                manager.AddHero(seed.id);BuildRecommendation(seed.id,true);RebuildGrid();
            }

            int lead = manager.LeadUnitId;
            foreach (int id in Companions(manager)) manager.RemoveHero(id);
            if (lead <= 0) return;
            foreach (int id in _recommended) manager.AddHero(id);
            RefreshVisuals();
        }

        private static List<int> Companions(CharacterSelectionManager manager) =>
            manager.Lineup.Skip(1).Select(entry => entry.UnitId).ToList();

        private bool IsRecommendationApplied(CharacterSelectionManager manager)
        {
            if (manager == null || _recommended.Count == 0) return false;
            List<int> companions = Companions(manager);
            return companions.Count == _recommended.Count && _recommended.All(companions.Contains);
        }

        private string RecommendationSummary()
        {
            if (_recommended.Count == 0) return "";
            string names = string.Join(" · ", _recommended.Select(UnitName));
            string archetype = string.IsNullOrWhiteSpace(_recommendArchetype) ? "" : $" ({_recommendArchetype})";
            string reason = string.IsNullOrWhiteSpace(_recommendReason) ? "" : $" — {FirstSentence(_recommendReason)}";
            return names + archetype + reason;
        }

        /// <summary>추천 이유는 여러 문장이라 요약 칸에는 첫 문장만 싣는다.</summary>
        private static string FirstSentence(string text)
        {
            string flat = text.Replace("\r", "").Replace("\n", " ").Trim();
            int end = flat.IndexOf(". ", System.StringComparison.Ordinal);
            return end > 0 ? flat.Substring(0, end + 1) : flat;
        }

        private static string Colored(string text, Color color) =>
            $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{text}</color>";

        private static string ElementName(string element) => element switch
        {
            "Pyro" => "불",
            "Hydro" => "물",
            "Anemo" => "바람",
            "Electro" => "번개",
            "Dendro" => "풀",
            "Cryo" => "얼음",
            "Geo" => "바위",
            _ => string.IsNullOrWhiteSpace(element) ? "무속성" : element,
        };

        private static void SetButtonVisible(Button button, bool visible)
        {
            if (button != null) button.gameObject.SetActive(visible);
        }

        // ── 후보 ─────────────────────────────────────────────────────

        private List<UnitData> Candidates()
        {
            // 예전에는 id < 100만 띄웠다. 유닛 ID가 진영별 20칸 블록으로 넓어진 뒤로는
            // 로마(100~)·이집트(120~)·메히코(140~)·갈리아(160~)가 통째로 빠져, 후반 ID 블록의 스타터를 고를 수 없었다.
            List<UnitData> units = GameManager.Instance?.unitDataList?.units ?? new List<UnitData>();

            // 해금한 캐릭터와, 해금 조건이 적힌 미해금 캐릭터(회색 타일)를 함께 띄운다.
            return units
                .Where(unit => CharacterSelectionManager.IsUnlocked(unit) || CharacterSelectionManager.IsPendingUnlock(unit))
                .OrderBy(unit => _newUnlockIds.Contains(unit.id)?0:CharacterSelectionManager.IsUnlocked(unit)?1:2)
                .ThenBy(unit => SortOrder(unit.id))
                .ThenBy(unit=>unit.id)
                .ToList();
        }

        private static int SortOrder(int id)
        {
            int start=System.Array.IndexOf(new[]{81,101,4,3,1,64,160},id);
            if(start>=0)return start;
            int unlocked=SaveSystem.LoadTrainedCharacters().unlockedStarterUnitIds.IndexOf(id);
            return unlocked>=0?7+unlocked:1000+id;
        }

        private static Sprite LoadPortrait(string spriteName)
            => SpriteResource.LoadPortrait(spriteName);

        /// <summary>해금 조건이 남아 있는 유닛인가. 판정은 CharacterSelectionManager가 갖는다.</summary>
        private static bool IsLavoisierLocked(int id) => CharacterSelectionManager.IsPendingUnlock(id);

        private static string UnitName(int unitId)
        {
            return GameManager.Instance?.unitDataList?.units?
                .FirstOrDefault(unit => unit.id == unitId)?.name ?? unitId.ToString();
        }

        private static void EnsureCharacterSelectionManager()
        {
            if (CharacterSelectionManager.Instance != null) return;
            new GameObject("CharacterSelectionManager").AddComponent<CharacterSelectionManager>();
        }
    }

    /// <summary>
    /// <see cref="GridLayoutGroup"/>의 칸을 정사각형으로 유지한다.
    ///
    /// 격자 영역의 실제 픽셀 크기는 캔버스 스케일이 확정된 뒤에야 알 수 있고 창 크기에 따라 또 바뀐다.
    /// 한 번만 재면 첫 프레임에 어긋나므로, 영역 크기가 바뀔 때마다 다시 계산한다.
    /// 스크롤 목록은 가로폭을 채우고, 고정 영역은 가로·세로에 맞춰 1:1을 지킨다.
    /// </summary>
    internal sealed class SquareGridSizer : UIBehaviour
    {
        public int MaxColumns = 6;
        public float Gap = 10f;
        public bool ScrollContent;
        public float CaptionHeight;

        /// <summary>
        /// 이번에 배치할 타일 수. 격자를 다시 그리는 쪽이 직접 알려 준다.
        ///
        /// <c>transform.childCount</c>를 세면 안 된다. <see cref="UIBuild.Clear"/>의 Destroy는
        /// 프레임 끝에 처리되므로, 다시 그린 직후에는 <b>지워질 예정인 이전 타일까지 함께 세어져</b>
        /// 열·행 수가 부풀고 칸이 실제보다 작게 잡힌다.
        /// </summary>
        public int Count;
        public int BreakAfter=-1;

        private GridLayoutGroup _layout;
        private RectTransform _rect;
        private float _appliedWidth = -1f;
        private float _appliedViewportHeight = -1f;
        private int _appliedCount = -1;

        protected override void OnEnable()
        {
            base.OnEnable();
            Apply();
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            Apply();
        }

        private void LateUpdate()
        {
            if (_rect == null) _rect = GetComponent<RectTransform>();
            if (_rect == null) return;

            float width = _rect.rect.width;
            float viewportHeight = _rect.parent is RectTransform viewport
                ? viewport.rect.height
                : _rect.rect.height;

            // ScrollRect의 앵커 높이는 화면을 만든 프레임의 끝에서 확정된다. Content 자체는
            // 위쪽 고정 높이라 부모만 변할 때 OnRectTransformDimensionsChange가 오지 않을 수 있다.
            if (_appliedCount != Count ||
                Mathf.Abs(_appliedWidth - width) > 0.5f ||
                Mathf.Abs(_appliedViewportHeight - viewportHeight) > 0.5f)
            {
                Apply();
            }
        }

        public void Apply()
        {
            if (_layout == null) _layout = GetComponent<GridLayoutGroup>();
            if (_rect == null) _rect = GetComponent<RectTransform>();
            if (_layout == null || _rect == null) return;

            int count = Count;
            if (count <= 0) return;

            // 스크롤 목록은 사람이 적어도 열 수를 줄이지 않는다 — 한 명뿐일 때 타일 하나가 목록 전체를
            // 덮어 아래 버튼까지 가렸다. 고정 영역만 인원에 맞춰 칸을 키운다.
            int columns = ScrollContent
                ? Mathf.Max(1, MaxColumns)
                : Mathf.Clamp(count, 1, Mathf.Max(1, MaxColumns));
            int rows = Mathf.Max(1, Mathf.CeilToInt(count / (float)columns));

            float width = _rect.rect.width;
            float height = _rect.rect.height;
            if (width <= 1f || (!ScrollContent && height <= 1f)) return;

            float viewportHeight = _rect.parent is RectTransform viewport
                ? viewport.rect.height
                : height;

            float widthSide = (width - _layout.padding.horizontal - Gap * (columns - 1)) / columns;
            float side;
            if (ScrollContent)
            {
                // 스크롤 목록은 가로폭을 모두 쓴다. 행 수 때문에 초상화를 축소하지 않는다.
                side = Mathf.Max(1f, widthSide);
            }
            else
            {
                side = Mathf.Max(1f, Mathf.Min(widthSide,
                    (height - _layout.padding.vertical - Gap * (rows - 1)) / rows));
            }

            if (ScrollContent)
            {
                float contentHeight = rows * (side + CaptionHeight) + Gap * (rows - 1) + _layout.padding.vertical + (BreakAfter>=0?48:0);
                if (!Mathf.Approximately(_rect.sizeDelta.y, contentHeight))
                    _rect.sizeDelta = new Vector2(_rect.sizeDelta.x, contentHeight);
            }

            _layout.constraintCount = columns;
            _layout.spacing = new Vector2(Gap, Gap);
            if (!Mathf.Approximately(_layout.cellSize.x, side) || !Mathf.Approximately(_layout.cellSize.y, side + CaptionHeight))
            {
                _layout.cellSize = new Vector2(side, side + CaptionHeight);
            }


            if(BreakAfter>=0)
            {
                _layout.enabled=false;
                int i=0;int breakRow=Mathf.CeilToInt(BreakAfter/(float)columns);
                foreach(Transform child in _rect)
                {
                    if(child.GetComponent<LayoutElement>()?.ignoreLayout==true||!child.gameObject.activeSelf)continue;
                    int row=i/columns;
                    CompanionUI.At((RectTransform)child,(i%columns)*(side+Gap),row*(side+CaptionHeight+Gap)+(row>=breakRow?48:0),side,side+CaptionHeight);
                    i++;
                }
            }

            _appliedWidth = width;
            _appliedViewportHeight = viewportHeight;
            _appliedCount = Count;
        }
    }
}
