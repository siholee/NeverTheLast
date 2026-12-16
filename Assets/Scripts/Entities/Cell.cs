using UnityEngine;
using Entities;
using Entities.View;
using Managers;
using Managers.Stage;

public class Cell : MonoBehaviour
{
    public int xPos;
    public int yPos;

    /// <summary>
    /// 정렬된 뒤 이 칸이 실제로 서 있는 세로 자리. 열 중앙이 0이고 아래로 갈수록 커진다.
    ///
    /// 빈 칸을 지우고 남은 유닛만 중앙에 모으므로 <see cref="yPos"/>와 화면상의 거리가 어긋난다.
    /// 사거리·근접 판정은 눈에 보이는 거리를 따라야 하므로 yPos 대신 이 값을 쓴다.
    /// </summary>
    public float DisplaySlot;

    /// <summary>지금 화면에 자리를 받은 칸인지. 전투 중 빈 칸은 false가 된다.</summary>
    public bool IsLaidOut = true;
    public float reservedTime;
    public bool isOccupied = false;
    public GameObject unit;
    public SpriteRenderer portraitRenderer;
    public GameObject uiObject;     
    
    // ── 예전 프리팹 바 (미사용) ─────────────────────────────────────
    // UnitCardView가 대신 그린다. 프리팹이 아직 참조하고 있어 필드는 남겨 두지만
    // 코드에서는 쓰지 않는다. 프리팹을 정리할 때 함께 지우면 된다.
    [Header("HP Bar Components - Sprite Mask (미사용)")]
    public SpriteRenderer hpBarBackground;  // HP 바 배경
    public SpriteRenderer hpBarFill;        // HP 바 채움 (SpriteMask로 제어됨)
    public SpriteMask hpBarMask;            // HP 바 마스크
    
    [Header("MP Bar Components - Sprite Mask (미사용)")]
    public SpriteRenderer mpBarBackground;  // MP 바 배경
    public SpriteRenderer mpBarFill;        // MP 바 채움 (SpriteMask로 제어됨)
    public SpriteMask mpBarMask;            // MP 바 마스크
    
    [Header("Shield Bar Components - Sprite Mask (미사용)")]
    public SpriteRenderer shieldBarBackground;  // 방어막 바 배경
    public SpriteRenderer shieldBarFill;        // 방어막 바 채움 (SpriteMask로 제어됨)
    public SpriteMask shieldBarMask;            // 방어막 바 마스크
    
    private Unit occupiedUnit;  // 점유 중인 유닛 참조
    
    // 클릭 · 드래그 · 호버 판정은 Managers.FieldPointerInput이 한 곳에서 한다.
    // 칸마다 OnMouse* 메시지를 받던 방식은 UI 위 판정이 한 프레임 늦어 버튼 클릭이 카드로 새어 들어왔다.

    /// <summary>칸 한 변(월드 단위). 칸 테두리 스프라이트의 크기다.</summary>
    public const float CellSize = 10.16f;

    /// <summary>카드 한 변. 칸보다 조금 작게 잡아야 격자 사이가 벌어져 보인다.</summary>
    public const float CardBaseSize = CellSize * UnitCardView.CardRatio;
    public static float CardSize => VisualModeState.Current == VisualMode.Stage
        ? StageFigure.BaseWorldHeight : CardBaseSize;

    /// <summary>
    /// 초상화가 차지할 한 변(월드 단위).
    ///
    /// 초상화는 SpriteRenderer라 잘라낼 수 없으므로 카드 <b>안쪽에 맞춰</b> 줄인다(contain).
    /// 초상화가 정사각이면 카드를 거의 꽉 채우고, 세로로 긴 그림은 좌우에 여백이 남는다.
    /// </summary>
    public const float PortraitFitSize = CardBaseSize * 1.03f;

    public const float StandingHeight = PortraitFitSize;
    public const float StandingWidth = PortraitFitSize;

    /// <summary>바닥 타일을 눕히는 비율. 1이면 정사각형 칸 그대로다.</summary>
    public const float GroundPadFlatten = 0.18f;

    /// <summary>같은 행 안에서 렌더링 순서를 나누는 간격.</summary>
    private const int DepthSortingStep = 10;

    /// <summary>
    /// 엘리트·보스 단독 편성에서 카드와 초상화를 키우는 배율.
    ///
    /// 한 칸에 하나씩 서는 판에서 보스가 잡졸과 같은 크기로 나오면 무게가 실리지 않는다.
    /// 옆 칸이 비어 있을 때만 켜지므로 커진 카드가 다른 유닛을 가리지 않는다.
    /// </summary>
    public const float FeatureCardScale = 1.5f;

    private SpriteRenderer _groundPad;
    private SpriteRenderer _dropPlate;
    private TMPro.TextMeshPro _dropLabel;
    public bool DropTargetFeedbackVisible => _dropTargetHovered&&_dropTargetValid&&_dropPlate!=null&&_dropPlate.enabled;
    private static Sprite _placementPad;
    private static Sprite _placementTargetPad;
    private static Sprite _benchPad;
    private Color _groundPadBase;
    private bool _groundPadRequestedVisible = true;
    private bool _dropTargetHovered;
    private bool _dropTargetValid;
    private SpriteRenderer _stageSlot;
    private static Sprite _stageSlotSolid, _stageSlotDashed, _stageSlotTarget, _stageSlotAvailable;
    private BoxCollider2D _stageCollider;
    private Vector2 _savedColliderSize, _savedColliderOffset;
    private bool _stageColliderSaved;

    /// <summary>
    /// 덱 구성 모드. 켜져 있으면 아군이 놓일 수 있는 빈 칸과 벤치가 앰버로 숨쉰다.
    /// 예전에는 [덱 구성]을 눌러도 하단 문구만 바뀌어, 어디에 무엇을 끌어다 놓는지 알 수 없다는 QA가 있었다.
    /// 끌고 있는 동안에도 같은 표시가 켜진다.
    /// </summary>
    public static bool PlacementModeActive;
    private UnitCardView _card;
    private float _featureScale = 1f;
    private float _layoutScale = 1f;

    /// <summary>실제로 화면에 그리는 카드 배율. 카메라가 가장 큰 카드 기준으로 여백을 잡을 때 읽는다.</summary>
    public float FeatureScale => _featureScale * _layoutScale;

    /// <summary>이 칸의 렌더링 순서 기준값. 칸 위에 얹는 카드가 이 값에서 출발한다.</summary>
    public int DepthOrder { get; private set; }

    /// <summary>이 칸이 쓰는 정렬 레이어.</summary>
    public int DepthLayerId { get; private set; }

    private void Awake()
    {
        SetUpPseudo3D();
    }

    /// <summary>
    /// 바닥 타일을 눕히고, 체력 바를 캐릭터 머리 위로 올린다.
    ///
    /// 정사영 카메라라 진짜 원근은 없다. 바닥은 납작하게, 캐릭터는 그 위에 세워
    /// 비스듬히 내려다보는 판처럼 보이게 만든다.
    /// </summary>
    private void SetUpPseudo3D()
    {
        BuildGroundPad();
        EnsureCard();

        // 체력 · 마나 · 방어막 바는 이제 카드(UnitCardView)가 들고 있다.
        // 프리팹에 남아 있는 옛 바 오브젝트는 카드와 겹쳐 보이므로 통째로 꺼 둔다.
        if (uiObject != null) uiObject.SetActive(false);
    }

    /// <summary>
    /// 이 칸의 카드·초상화 배율을 바꾼다. 1이면 보통 크기다.
    /// 편성이 확정된 뒤 <see cref="Managers.GridManager"/>가 한 번 부른다.
    /// </summary>
    public void SetFeatureScale(float scale)
    {
        float next = Mathf.Max(0.1f, scale);
        if (Mathf.Approximately(_featureScale, next)) return;

        _featureScale = next;
        ApplyCardScale();

        // 초상화는 카드와 별개의 렌더러라 같은 배율을 직접 다시 먹여야 한다.
        if (portraitRenderer != null) SetPortrait(portraitRenderer.sprite);
    }

    /// <summary>
    /// 현재 전투 인원수에 따른 화면 배율을 적용한다. 보스 강조 배율과 분리해 두어
    /// 편성이 바뀌어도 <see cref="FeatureCardScale"/>의 의미가 사라지지 않는다.
    /// </summary>
    public void SetLayoutScale(float scale)
    {
        float next = Mathf.Clamp(scale, 0.82f, 1.34f);
        if (Mathf.Approximately(_layoutScale, next)) return;

        _layoutScale = next;
        ApplyCardScale();

        // 초상화는 카드와 별개의 렌더러라 같은 배율을 직접 다시 먹여야 한다.
        if (portraitRenderer != null) SetPortrait(portraitRenderer.sprite);
    }

    private void ApplyCardScale()
    {
        EnsureCard();
        _card.Resize(CardBaseSize * FeatureScale);
    }

    private void EnsureCard()
    {
        if (_card != null) return;

        _card = UnitCardView.Attach(transform, CellSize);
        // 초상화는 칸의 자식이라 카드 루트를 흔들어도 따라오지 않는다. 직접 물려 준다.
        _card.BindPortrait(portraitRenderer);
    }

    /// <summary>
    /// 칸 테두리를 눕힌 바닥 타일로 바꾼다.
    ///
    /// 테두리 스프라이트는 <b>셀 루트</b>에 붙어 있어서 루트를 눌러 봐야 소용이 없다.
    /// 루트 스케일은 <see cref="Managers.GridManager"/>가 원근 배율로 덮어쓰고,
    /// 무엇보다 그 아래 캐릭터까지 같이 눌린다.
    /// 그래서 테두리를 전용 자식으로 옮기고 그 자식만 납작하게 만든다.
    /// </summary>
    private void BuildGroundPad()
    {
        if (_groundPad != null) return;

        SpriteRenderer rootFrame = GetComponent<SpriteRenderer>();
        if (rootFrame == null) return;

        var padObject = new GameObject("GroundPad");
        padObject.transform.SetParent(transform, false);
        padObject.transform.localPosition = Vector3.zero;
        padObject.transform.localScale = new Vector3(1f, GroundPadFlatten, 1f);

        _groundPad = padObject.AddComponent<SpriteRenderer>();
        if(_placementPad==null)
            _placementPad=Managers.UI.Theme.UIShapes.RoundedRect(18,
                new Color(1f,1f,1f,.06f),new Color(1f,1f,1f,.75f),2);
        if(_placementTargetPad==null)
            _placementTargetPad=Managers.UI.Theme.UIShapes.RoundedRect(18,
                new Color(63f/255f,120f/255f,194f/255f,.16f),new Color(63f/255f,120f/255f,194f/255f,.75f),3);
        _groundPad.sprite = _placementPad;
        _groundPad.drawMode=SpriteDrawMode.Sliced;
        _groundPad.size=Vector2.one*CellSize*.80f;
        // 끊긴 프리팹 괄호를 바닥의 둥근 레인 표식으로 바꾼다. 선택 칸만 청색 면을 쓴다.
        _groundPad.color = new Color(0.18f, 0.48f, 0.49f, 0.22f);
        _groundPadBase = _groundPad.color;
        _groundPad.sortingLayerID = rootFrame.sortingLayerID;
        _groundPad.sortingOrder = rootFrame.sortingOrder;

        var drop=new GameObject("DropDestination");drop.transform.SetParent(transform,false);
        drop.transform.localPosition=Vector3.down*(CardSize*.52f);
        _dropPlate=drop.AddComponent<SpriteRenderer>();
        _dropPlate.sprite=Managers.UI.Theme.UIShapes.RoundedRect(12,
            new Color(.22f,.36f,.58f,.88f),new Color(.77f,.87f,1f,.85f),1);
        _dropPlate.drawMode=SpriteDrawMode.Sliced;
        _dropPlate.size=new Vector2(CardSize*.68f,CardSize*.16f);
        _dropPlate.sortingLayerID=SortingLayer.NameToID("CombatHud");
        if(_dropPlate.sortingLayerID==0)_dropPlate.sortingLayerID=Effects.Vfx.VfxSpace.ResolveSortingLayer(rootFrame.sortingLayerID);
        _dropPlate.sortingOrder=Effects.Vfx.VfxSpace.FlyingCardSortingOrder+50;
        _dropPlate.enabled=false;
        var text=new GameObject("DropLabel",typeof(RectTransform),typeof(TMPro.TextMeshPro));
        text.transform.SetParent(drop.transform,false);
        _dropLabel=text.GetComponent<TMPro.TextMeshPro>();
        Managers.UI.Core.UIBuild.ApplyFont(_dropLabel);
        _dropLabel.fontSize=10f;
        _dropLabel.fontStyle=TMPro.FontStyles.Bold;
        _dropLabel.alignment=TMPro.TextAlignmentOptions.Midline;
        _dropLabel.color=Color.white;
        _dropLabel.textWrappingMode=TMPro.TextWrappingModes.NoWrap;
        _dropLabel.rectTransform.sizeDelta=new Vector2(CardSize*.68f,CardSize*.16f);
        _dropLabel.renderer.sortingLayerID=_dropPlate.sortingLayerID;
        _dropLabel.renderer.sortingOrder=_dropPlate.sortingOrder+1;
        text.SetActive(false);

        // 원본은 꺼 둔다. 둘 다 그리면 눕히지 않은 사각형이 그대로 남는다.
        rootFrame.enabled = false;
    }

    /// <summary>
    /// 앞줄이 뒷줄을 가리도록 렌더링 순서를 정한다.
    /// <paramref name="rowFromBack"/>이 클수록 화면 앞쪽(카메라에 가까움)이다.
    /// </summary>
    public void ApplyDepth(int rowFromBack)
    {
        int order = rowFromBack * DepthSortingStep;

        BuildGroundPad();
        EnsureCard();

        int layer = _groundPad != null ? _groundPad.sortingLayerID
            : portraitRenderer != null ? portraitRenderer.sortingLayerID : 0;

        // 칸 위에 얹히는 것들(소환수 카드)이 같은 기준을 읽을 수 있게 남겨 둔다.
        // 루트 SpriteRenderer는 바닥 타일로 옮긴 뒤 꺼 두므로 그쪽 값은 낡아 있다.
        DepthOrder = order;
        DepthLayerId = layer;

        if (_groundPad != null) _groundPad.sortingOrder = order;
        // 카드가 초상화까지 품고 한 줄(10칸) 안에서 순서를 나눈다.
        _card?.ApplyDepth(order, layer);
    }

    /// <summary>
    /// 칸에 초상화를 세운다. 배치는 카드가 한다 — 초상화는 카드 창 안에 꽉 차게(cover) 들어가고
    /// 마스크로 창 밖이 잘린다(<see cref="UnitCardView.LayOutPortrait"/>).
    /// </summary>
    public void SetPortrait(Sprite sprite)
    {
        if (portraitRenderer == null) return;
        portraitRenderer.sprite = sprite;
        EnsureCard();
        _card.LayOutPortrait();
    }

    /// <summary>카드 몸체의 월드 중심. 돌진 중이면 날아가 있는 자리다.</summary>
    public Vector3 CardCenter => _card != null
        ? _card.StageProxy != null ? _card.StageProxy.ChestWorld : _card.CenterWorld
        : transform.position;

    /// <summary>이 칸의 카드. 연출이 카드를 직접 움직일 때 쓴다.</summary>
    public UnitCardView Card
    {
        get
        {
            EnsureCard();
            return _card;
        }
    }

    /// <summary>위에서 떨어져 내려앉는 등장 연출을 건다.</summary>
    public void PlayEntry(float delay = 0f) => Card.PlayEntry(delay);
    /// <summary>
    /// 해당 스프라이트를 칸 안에 넣는 배율.
    /// 세로뿐 아니라 가로도 함께 제한해야 넓은 그림이 옆 칸을 침범하지 않는다.
    /// </summary>
    public static float PortraitScaleFor(Sprite sprite)
    {
        if (sprite == null) return 1f;

        float height = sprite.bounds.size.y;
        float width = sprite.bounds.size.x;
        if (height <= 0.0001f || width <= 0.0001f) return 1f;

        return Mathf.Min(StandingHeight / height, StandingWidth / width);
    }

    private void Update()
    {
        if (Managers.GameManager.Instance?.ActionScheduler?.IsWaitingForCommand != true)
            reservedTime = Mathf.Max(0, reservedTime - Time.deltaTime);

        // 카드가 살아 있는 동안 체력 · 방어막 · 행동 게이지를 계속 따라간다.
        if (occupiedUnit != null) UpdateUI();

        UpdatePlacementGlow();
    }

    /// <summary>
    /// 카드에서는 이름을 숨기고 호버 시 이름·원소·한 문장 소개를 보여 준다.
    /// </summary>
    public void ShowHoverTooltip()
    {
        Unit hovered = isOccupied && unit != null ? unit.GetComponent<Unit>() : null;
        if (hovered == null || !hovered.isActive)
        {
            Managers.UI.Core.UITooltip.Hide(this);
            return;
        }

        var lines = Managers.UI.Core.UnitInfoText.IdentityLines(hovered);
        Managers.UI.Core.UITooltip.Show(this, hovered.UnitName, lines, Managers.UI.Theme.UITheme.Accent);
    }

    public void HideHoverTooltip() => Managers.UI.Core.UITooltip.Hide(this);
    private void OnDisable() => Managers.UI.Core.UITooltip.Hide(this);
    
    /// <summary>
    /// 셀에 유닛 배치 시 호출
    /// </summary>
    /// <param name="unit">배치할 유닛</param>
    public void SetOccupiedUnit(Unit unit)
    {
        occupiedUnit = unit;
        isOccupied = unit != null;
        // 기본 준비 화면에서는 빈 칸 GameObject 자체를 꺼 둔다. 그 자리에 새 유닛이 오면
        // 카드·콜라이더·입력이 함께 돌아오도록 점유 설정이 직접 다시 켠다.
        if (unit != null && !gameObject.activeSelf) gameObject.SetActive(true);

        // 점유가 바뀌면 열 정렬이 달라진다(빈 칸은 자리를 차지하지 않는다).
        GridManager.Instance?.RequestFieldLayoutRefresh();
        
        if (unit != null)
        {
            ActivateUI();
        }
        else
        {
            DeactivateUI();
        }
    }
    
    /// <summary>
    /// 유닛이 들어오면 카드를 세운다.
    /// 대기석(yPos == 0)은 전투 HUD 없이 원화만 보여 준다. 이름은 호버로 확인한다.
    /// </summary>
    private void ActivateUI()
    {
        EnsureCard();
        _card.Bind(occupiedUnit, yPos > 0);

        // 카드가 칸을 덮으므로 바닥 타일은 감춘다. 빈 칸에서만 타일이 보인다.
        SetGroundPadVisible(false);
    }

    private void DeactivateUI()
    {
        EnsureCard();
        _card.Bind(null, false);
        SetGroundPadVisible(true);
    }

    /// <summary>
    /// 바닥 타일(배치 슬롯)을 보이거나 감춘다.
    /// 빈 칸을 아예 지우는 정렬을 <see cref="Managers.GridManager"/>가 이걸로 처리한다.
    /// </summary>
    private void UpdatePlacementGlow()
    {
        var drag = DragAndDropManager.Instance;
        UpdateStageSlot();
        bool bench = GridManager.Instance != null && GridManager.Instance.IsBenchCell(this);
        if (VisualModeState.Current == VisualMode.Stage && !bench)
        {
            if (_groundPad != null && _groundPad.enabled) _groundPad.enabled = false;
            if (_dropPlate != null && _dropPlate.enabled) _dropPlate.enabled = false;
            if (_dropLabel != null && _dropLabel.gameObject.activeSelf) _dropLabel.gameObject.SetActive(false);
            return;
        }
        if (_groundPad == null) return;
        bool showDrop=_dropTargetHovered;
        if(_dropPlate!=null)
        {
            // 점유 카드의 명판 아래에 둬서 이름·체력·게이지를 가리지 않는다.
            Vector3 position=Vector3.down*(CardSize*(isOccupied?.72f:bench?.52f:.28f));
            if (!_dropPlate.transform.localPosition.Equals(position)) _dropPlate.transform.localPosition=position;
            if (_dropPlate.enabled!=showDrop) _dropPlate.enabled=showDrop;
            Color color=_dropTargetValid?Color.white:new Color(1f,.74f,.72f);
            if (!_dropPlate.color.Equals(color)) _dropPlate.color=color;
        }
        if(_dropLabel!=null)
        {
            if (_dropLabel.gameObject.activeSelf!=showDrop) _dropLabel.gameObject.SetActive(showDrop);
            if(showDrop)
            {
                string text=!_dropTargetValid?"배치 불가":isOccupied?"교환":"배치";
                if (_dropLabel.text!=text) _dropLabel.text=text;
            }
        }

        bool dragging = DragAndDropManager.Instance != null && DragAndDropManager.Instance.IsDragging();
        bool allySlot = xPos < 0 || (GridManager.Instance != null && GridManager.Instance.IsBenchCell(this));
        // 점유 칸끼리 교환할 때도 목적지가 보여야 한다. 평소에는 숨겨 둔 바닥 각인을
        // 드래그 중에만 원화 뒤로 다시 켜서 카드 자체에 색 테두리를 두르지 않는다.
        bool benchSlot = GridManager.Instance != null && GridManager.Instance.IsBenchCell(this);
        _groundPad.transform.localScale = Vector3.one * 5f;
        _groundPad.transform.localPosition = Vector3.zero;
        _groundPad.drawMode = SpriteDrawMode.Sliced;
        _groundPad.size = Vector2.one * CellSize * .16f;
        bool showGround = (!dragging && _groundPadRequestedVisible) || (dragging && allySlot) || _dropTargetHovered;
        if (_groundPad.enabled != showGround) _groundPad.enabled = showGround;
        if (!_groundPad.enabled) return;

        if (_dropTargetHovered)
        {
            if (_groundPad.sprite!=_placementTargetPad) _groundPad.sprite=_placementTargetPad;
            Color target = _dropTargetValid?Color.white:Managers.UI.Theme.UITheme.Danger;
            target.a=1f;
            ApplyPixelPlacementPad(true);
            if (!_groundPad.color.Equals(target)) _groundPad.color = target;
            return;
        }
        if (_benchPad == null) _benchPad = Managers.UI.Theme.UIShapes.RoundedRect(18,
            new Color(.91f,.95f,1f,.18f),new Color(.18f,.29f,.45f,.95f),3);
        Sprite pad = dragging && drag.CanDropOn(this) ? _placementTargetPad : benchSlot ? _benchPad : _placementPad;
        if (_groundPad.sprite != pad) _groundPad.sprite = pad;
        if (dragging && drag.CanDropOn(this)) ApplyPixelPlacementPad(false);

        if ((PlacementModeActive || dragging) && allySlot)
        {
            float pulse = 0.35f + 0.25f * Mathf.Sin(Time.unscaledTime * 4f);
            Color glow = Color.Lerp(_groundPadBase, Managers.UI.Theme.UITheme.Accent, pulse);
            glow=Color.Lerp(new Color(.15f,.21f,.28f),Managers.UI.Theme.UITheme.Accent,.18f);
            glow.a=benchSlot ? 1f : Mathf.Lerp(.42f,.52f,pulse);
            _groundPad.color = dragging && drag.CanDropOn(this) ? Color.white : benchSlot ? Color.white : glow;
        }
        else if (_groundPad.color != _groundPadBase)
        {
            _groundPad.color = _groundPadBase;
        }
    }

    private static readonly System.Collections.Generic.Dictionary<int, Sprite> PixelPlacementPads = new();
    private void ApplyPixelPlacementPad(bool pointer)
    {
        var camera = Camera.main;
        if (camera == null) return;
        float px = camera.orthographicSize*2f/Screen.height;
        int size = Mathf.RoundToInt(CellSize*.8f*transform.lossyScale.x/px);
        int key = size*2+(pointer?1:0);
        if (!PixelPlacementPads.TryGetValue(key,out var sprite) || sprite == null)
        {
            float radius = 18f*5f*transform.lossyScale.x/(100f*px);
            var texture = new Texture2D(size,size,TextureFormat.RGBA32,false)
                { filterMode=FilterMode.Point, wrapMode=TextureWrapMode.Clamp, hideFlags=HideFlags.HideAndDontSave };
            for(int y=0;y<size;y++) for(int x=0;x<size;x++)
            {
                Vector2 d = new(Mathf.Abs(x+.5f-size*.5f)-size*.5f+radius,
                    Mathf.Abs(y+.5f-size*.5f)-size*.5f+radius);
                float distance = Vector2.Max(d,Vector2.zero).magnitude+Mathf.Min(Mathf.Max(d.x,d.y),0f)-radius;
                float coverage = Mathf.Clamp01(.5f-distance);
                float rim = Mathf.Clamp01(distance+(pointer?2f:1.5f)+.5f);
                float alpha = Mathf.Lerp(pointer?.26f:.16f,pointer?.95f:.75f,rim)*coverage;
                texture.SetPixel(x,y,new Color(63f/255f,120f/255f,194f/255f,alpha));
            }
            texture.Apply();
            sprite = Sprite.Create(texture,new Rect(0,0,size,size),new Vector2(.5f,.5f),100f);
            PixelPlacementPads[key]=sprite;
        }
        _groundPad.sprite=sprite;
        _groundPad.drawMode=SpriteDrawMode.Simple;
        _groundPad.transform.localScale=new Vector3(100f*px/transform.lossyScale.x,100f*px/transform.lossyScale.y,1f);
        Vector3 pixel=camera.WorldToScreenPoint(transform.position);
        pixel.x=Mathf.Round(pixel.x-size*.5f)+size*.5f;
        pixel.y=Mathf.Round(pixel.y-size*.5f)+size*.5f;
        _groundPad.transform.position=camera.ScreenToWorldPoint(pixel);
    }

    // 표시와 드롭 콜라이더를 같은 발 좌표에 둔다. Card의 원본 콜라이더는 모드 이탈 때 복원한다.
    private void UpdateStageSlot()
    {
        bool bench = GridManager.Instance != null && GridManager.Instance.IsBenchCell(this);
        bool stage = VisualModeState.Current == VisualMode.Stage && (yPos > 0 || bench);
        _stageCollider ??= GetComponent<BoxCollider2D>();
        if (stage && !bench && _stageCollider != null)
        {
            if (!_stageColliderSaved)
            {
                _savedColliderSize = _stageCollider.size; _savedColliderOffset = _stageCollider.offset;
                _stageColliderSaved = true;
            }
            float px = StageLayout.WorldHeight / 1080f / Mathf.Max(.001f, transform.lossyScale.y);
            Vector2 size = new Vector2(170f, 46f) * px;
            if (!_stageCollider.size.Equals(size)) _stageCollider.size = size;
            if (!_stageCollider.offset.Equals(Vector2.zero)) _stageCollider.offset = Vector2.zero;
        }
        else if (_stageColliderSaved && _stageCollider != null)
        {
            if (!_stageCollider.size.Equals(_savedColliderSize)) _stageCollider.size = _savedColliderSize;
            if (!_stageCollider.offset.Equals(_savedColliderOffset)) _stageCollider.offset = _savedColliderOffset;
            _stageColliderSaved = false;
        }
        bool show = false; // Stage 삽입 표식은 DragAndDropManager가 드래그 수명 동안만 그린다.
        if (!show) { if (_stageSlot != null && _stageSlot.enabled) _stageSlot.enabled = false; return; }
        if (_stageSlot == null)
        {
            var slot = new GameObject("StagePreparationSlot"); slot.transform.SetParent(transform, false);
            _stageSlot = slot.AddComponent<SpriteRenderer>();
        }
        if (_stageSlotSolid == null) _stageSlotSolid = StageSlotSprite(false, false);
        if (_stageSlotDashed == null) _stageSlotDashed = StageSlotSprite(true, false);
        if (_stageSlotTarget == null) _stageSlotTarget = StageSlotSprite(false, true);
        if (_stageSlotAvailable == null) _stageSlotAvailable = StageSlotSprite(false, false, true);
        bool available = DragAndDropManager.Instance?.CanDropOn(this) == true;
        Sprite sprite = _dropTargetHovered ? _stageSlotTarget : available ? _stageSlotAvailable : isOccupied ? _stageSlotSolid : _stageSlotDashed;
        if (_stageSlot.sprite != sprite) _stageSlot.sprite = sprite;
        Color color = _dropTargetHovered && !_dropTargetValid ? Managers.UI.Theme.UITheme.Danger : available && !_dropTargetHovered ? Color.white : Color.white;
        if (!_stageSlot.color.Equals(color)) _stageSlot.color = color;
        float unit = StageLayout.WorldHeight / 1080f / Mathf.Max(.001f, transform.lossyScale.y);
        Vector3 scale = new Vector3((bench ? 130f : 170f) * unit / _stageSlot.sprite.bounds.size.x,
            (bench ? 130f : 46f) * unit / _stageSlot.sprite.bounds.size.y, 1f);
        if (!_stageSlot.transform.localScale.Equals(scale)) _stageSlot.transform.localScale = scale;
        if (_stageSlot.sortingLayerID != DepthLayerId) _stageSlot.sortingLayerID = DepthLayerId;
        if (_stageSlot.sortingOrder != DepthOrder - 1) _stageSlot.sortingOrder = DepthOrder - 1;
        if (!_stageSlot.enabled) _stageSlot.enabled = true;
    }

    public static Sprite StageInsertionSprite => _stageSlotAvailable ??= StageSlotSprite(false, false, true);
    private static Sprite _stageInsertionClear, _stageInsertionHover, _stageSwap;
    public static Sprite StageInsertionMarkSprite(bool hovered,bool swap=false)
    {
        var cached=swap?_stageSwap:hovered?_stageInsertionHover:_stageInsertionClear;
        if(cached!=null)return cached;
        // 2배 텍셀로 2.5/3px 림과 6px 바깥 빛을 그린다. 채움은 sRGB 28% 진영색이다.
        const int w=180,h=60;
        var texture=new Texture2D(w,h,TextureFormat.RGBA32,false){hideFlags=HideFlags.HideAndDontSave};
        Color tint=hovered?new Color(243f/255,217f/255,143f/255):new Color(40f/255,199f/255,174f/255);
        Color fill=Managers.UI.Theme.UIShapes.StageGlass(new Color(tint.r,tint.g,tint.b,.28f));
        // 밝은 바닥 위 3:1을 위한 같은 색상 계열의 명도 보정. 채움과 빛은 원색을 유지한다.
        Color rim=new Color(tint.r*.55f,tint.g*.55f,tint.b*.55f,1);
        float rimWidth=swap?6f:hovered?6f/1.1f:5f;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)
        {
            Vector2 p=new((x-(w-1)*.5f)/76f,(y-(h-1)*.5f)/16f);
            float distance=(p.magnitude-1f)/Mathf.Max(.001f,new Vector2(p.x/76f,p.y/16f).magnitude);
            Color c;
            if(distance<=-rimWidth)c=fill;
            else if(distance<=0)c=rim;
            else {c=tint;c.a=.32f*Mathf.Pow(Mathf.Clamp01(1-distance/12f),2);}
            texture.SetPixel(x,y,c);
        }
        texture.Apply();cached=Sprite.Create(texture,new Rect(0,0,w,h),new Vector2(.5f,.5f),100);
        if(swap)_stageSwap=cached;else if(hovered)_stageInsertionHover=cached;else _stageInsertionClear=cached;
        return cached;
    }
    private static Sprite StageSlotSprite(bool dashed, bool target, bool available = false)
    {
        var texture = new Texture2D(340, 92, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < 92; y++) for (int x = 0; x < 340; x++)
        {
            Vector2 p = new((x - 169.5f) / 168f, (y - 45.5f) / 44f);
            float r = p.magnitude;
            Vector2 normal = new(p.x/168f,p.y/44f);
            float distance = (r-1f)/Mathf.Max(.001f,normal.magnitude)/2f;
            float edge = Mathf.Clamp01((target ? 2f : available ? 1.5f : 1f)+.5f+distance)*Mathf.Clamp01(.5f-distance);
            if (dashed && Mathf.Repeat(Mathf.Atan2(p.y, p.x) * 12f / Mathf.PI, 1f) > .58f) edge = 0f;
            texture.SetPixel(x, y, target || available ? new Color(63f/255f,120f/255f,194f/255f, Mathf.Max(r < 1f ? (target ? .26f : .16f) : 0f, edge * (target ? .95f : .75f))) : new Color(.24f,.49f,.72f,Mathf.Max(r < .98f ? .04f : 0f, edge*.65f)));
        }
        texture.Apply();
        return Sprite.Create(texture, new Rect(0, 0, 340, 92), new Vector2(.5f, .5f), 100f);
    }

    public void SetGroundPadVisible(bool visible)
    {
        BuildGroundPad();
        _groundPadRequestedVisible = visible;
        UpdatePlacementGlow();
    }

    /// <summary>
    /// 드래그 포인터가 이 칸을 가리키는 동안 드롭 성공/실패를 바닥 각인으로 알린다.
    /// 원화나 카드 HUD의 색은 건드리지 않아 전투 정보의 진영색과 섞이지 않는다.
    /// </summary>
    public void SetDropTargetFeedback(bool hovered, bool valid)
    {
        _dropTargetHovered = hovered;
        _dropTargetValid = valid;
        UpdatePlacementGlow();
    }

    /// <summary>체력 · 방어막 · 행동 게이지 · 궁극기 링 · 상태 점을 한 번에 갱신한다.</summary>
    public void UpdateUI()
    {
        if (occupiedUnit == null) return;

        EnsureCard();
        _card.Tick();
    }

    /// <summary>투사체 착탄·근접 타격 시점에 카드가 적 방향으로 짧게 전진한다.</summary>
    public void PlayAttackReaction(float strength = 1f)
    {
        EnsureCard();
        _card?.PlayAttackReaction(strength);
    }

    /// <summary>피해가 들어간 순간의 카드 반응. 물리면 떨림까지 함께 친다.</summary>
    public void PlayHitReaction(float strength, bool physical, bool crit)
    {
        EnsureCard();
        _card?.PlayHitReaction(strength, physical, crit);
    }

    // ── 예전 프리팹 바 진입점 ────────────────────────────────────────
    // 체력 · 마나 · 방어막 바는 UnitCardView로 옮겼다. Unit이 소환 직후 부르는
    // 자리라 이름은 남겨 두고, 카드 바인딩만 확인한다.

    public void InitializeHpBar()
    {
        if (occupiedUnit != null) ActivateUI();
    }

    public void InitializeMpBar()
    {
    }

    public void InitializeShieldBar()
    {
    }
}
