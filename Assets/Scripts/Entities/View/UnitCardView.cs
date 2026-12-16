using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BaseClasses;
using Effects;
using Effects.Vfx;
using Entities.Status;
using Managers;
using Managers.Stage;
using Managers.UI.Core;
using Managers.UI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Entities.View
{
    /// <summary>
    /// 전장(과 대기석)의 유닛 한 명을 <b>자유롭게 선 원화 + 가벼운 전투 HUD</b>로 그린다.
    ///
    /// 한 장에 담기는 것:
    ///   · 자유 실루엣 — 카드 프레임 없이 원화와 접지 그림자만 무대 위에 선다
    ///   · 원화 — 칸 안에 들어가는 크기로 가운데 선다(마스크로 자르지 않는다)
    ///   · 전투 HUD(월드 캔버스) — 중성 금속 에너지 오브와 원화 위 한 장의 하단 리퀴드 글라스
    ///
    /// 2026-09 개편 때 하스스톤식 판 · 보석 카드로 바꿨다가 이 디자인으로 되돌렸다(사용자 판단 — 원래 쪽이 낫다).
    /// 대신 <b>움직임은 카드 자체가 한다</b>는 개편은 그대로다.
    ///   · 근접 공격 — 카드가 들려 대상에게 날아가 부딪히고 돌아온다(<see cref="Charge"/>)
    ///   · 원거리 — 카드가 살짝 물러났다 앞으로 튀며 정중앙에서 투사체를 낸다(<see cref="PlayThrow"/>)
    ///   · 피격 — 하얗게 번쩍이며 밀리고, 부딪힌 공격이면 떤다
    ///   · 등장 — 세로 광선 안에서 원화가 복원되고 얇은 파동이 닫힌다(<see cref="PlayEntry"/>)
    ///   · 파괴 — <see cref="CardLifecycleFx"/>가 원화를 떠서 깨뜨린다
    ///
    /// 움직임은 세 층이다. 루트가 <b>월드 이동</b>(돌진), 몸체가 <b>들림 · 기울기 · 찌그러짐</b>,
    /// 그 위에 피격 반응(밀림 · 떨림)이 얹힌다. 그림자는 루트에 남아 들린 높이를 말해 준다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed partial class UnitCardView : MonoBehaviour
    {
        internal static readonly List<UnitCardView> ActiveCards = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetActiveCards()
        {
            ActiveCards.Clear();
            ClearGeneratedPortraits();
        }

        private static void ClearGeneratedPortraits()
        {
            foreach (var sprite in FadedPortraits.Values) GeneratedSpriteLifetime.Destroy(sprite);
            FadedPortraits.Clear();
            PortraitSources.Clear();
            PortraitContactRows.Clear();
            foreach (var sprite in StagePortraits.Values) GeneratedSpriteLifetime.Destroy(sprite);
            StagePortraits.Clear();
            foreach (var sprite in StageRings.Values) GeneratedSpriteLifetime.Destroy(sprite);
            StageRings.Clear();
            GeneratedSpriteLifetime.Destroy(_stageGlowSprite);
            _stageGlowSprite = null;
            BadgeAlpha.Clear();
        }
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterPortraitLifetime() => GeneratedSpriteLifetime.Register(ClearGeneratedPortraits);
#endif

        /// <summary>칸 한 변 대비 카드 한 변의 비율.</summary>
        public const float CardRatio = 0.96f;

        /// <summary>캔버스 안의 작업 단위. 카드 한 변이 100이 되도록 잡는다.</summary>
        private const float CanvasWidth = 100f;
        private const float CanvasHeight = 134f;

        // HUD 캔버스 좌표(좌상단 기준). 상태가 있을 때만 셋째 행까지 열고, 평소에는 이름·HP·행동선에 맞춰 접는다.
        private const float RingSize = 42f;
        private const float RingEdge = 1.05f;
        // main과 동일하게 카드 우상단에 걸친다. 카드 위로 따로 띄우지 않는다.
        private const float RingOverhang = 2f;
        private const float GlassLeft = 2.5f;
        private const float GlassTop = 65f;
        private const float GlassWidth = 95f;
        private const float GlassHeight = 37f;
        private const float GlassEmptyHeight = 23f;
        private const float GlassCenterY = GlassTop + GlassHeight * 0.5f;
        private const float HpTop = GlassTop + 14f;
        private const float HpHeight = 2.4f;
        private const float ActionTop = GlassTop + 17f;
        private const float ActionHeight = 0.7f;
        private const float DotTop = GlassTop + 24f;
        private const float DotSize = 7.5f;
        private const float DotGap = 14.5f;
        private const int MaxDots = 6;
        private const float DotIconRatio = 0.78f;
        private const float DotCountSize = 7.5f;
        private const int MaxElementBadges = 3;
        private const int CompactStatusIconCount = 3;

        /// <summary>원화가 칸 안에서 차지하는 한 변(카드 한 변 대비). 옛 <c>Cell.PortraitFitSize</c>다.</summary>
        private const float PortraitFit = 1.03f;

        private static readonly Color RingWell = new(0.26f, 0.29f, 0.34f, 0.96f);
        private static readonly Color RingIdle = new(0.78f, 0.81f, 0.86f, 0.96f);
        private static readonly Color DotBacking = new(0.075f, 0.12f, 0.18f, 0.65f);
        private static readonly Color MarkIdle = new(0.973f, 0.984f, 1f, 0.94f);
        private static readonly Color MarkShadow = new(0.075f, 0.125f, 0.20f, 0.94f);
        private static readonly Color GroundShadow = new(0.255f, 0.36f, 0.45f, 0.43f);
        private const float InactiveAlpha = 0.38f;

        /// <summary>스프라이트 위 원형 게이지가 카메라 영역 밖으로 잘리지 않도록 확보한다.</summary>
        public static float HudAbove(float cardSize) => cardSize * RingOverhang / CanvasWidth;

        /// <summary>카드 아래로 붙는 HUD(체력 · 행동 · 상태 아이콘)의 높이. 카메라가 이만큼 아래를 비운다.</summary>
        public static float HudBelow(float cardSize) => cardSize * Mathf.Max(0f, GlassTop + GlassHeight - CanvasWidth) / CanvasWidth;

        // WorldSpace Canvas는 정보판보다 아래까지 이어진다. 전체 Rect 검사와 프레이밍이 같은 경계를 쓴다.
        public static float CanvasBelow(float cardSize) => cardSize * (CanvasHeight / CanvasWidth - 1f);

        // ── 반응 시간 ───────────────────────────────────────────────
        private const float FlashTime = 0.14f;
        private const float PunchTime = 0.18f;
        private const float PunchAmount = 0.025f;
        private const float RecoilDistance = 0.075f;     // 카드 한 변 대비
        private const float ShakeTime = 0.22f;
        private const float ShakeDistance = 0.022f;
        private const float ShakeFrequency = 11f;
        private const float LungeTime = 0.26f;
        private const float LungeDistance = 0.10f;
        private const float VfxKickTime = 0.16f;
        private const float VfxKickDistance = 0.040f;
        private const float AirborneLiftHeight = 0.13f;

        // ── 구성 요소 ───────────────────────────────────────────────
        private Unit _unit;
        private bool _combatHud;
        private float _cardSize;
        private int _baseOrder;
        private int _layerId;
        private int _sortBoost;

        private Transform _body;
        private StageFigure _stageFigure;
        private bool _stagePortraitHidden, _cardPortraitEnabled;
        private bool _stageUltimate;
        public StageFigure StageProxy => VisualModeState.Current == VisualMode.Stage && _stageFigure != null &&
            _stageFigure.gameObject.activeSelf ? _stageFigure : null;
        private bool IsStage => VisualModeState.Current == VisualMode.Stage && (_unit == null || !_unit.IsBench);
        private float StageMotion(float normalPx, float ultimatePx) => (_stageUltimate ? ultimatePx : normalPx) *
            StageLayout.WorldHeight / StageLayout.HeightPx / Mathf.Max(.001f, transform.lossyScale.x);
        private bool _pointerHovered, _pointerPressed;
        private bool _dragPicked;
        private float _pointerScale=1f;
        public void SetPointerFeedback(bool hovered,bool pressed)
        {
            if (DragAndDropManager.Instance?.IsDragging() == true && DragAndDropManager.Instance.DraggedUnit != _unit) hovered = pressed = false;
            _pointerHovered=hovered; _pointerPressed=pressed;
            StageUnitFocus.Set(this, _unit, hovered);
        }
        private SpriteRenderer _shadow;
        private SpriteRenderer _auraGlow;
        private SpriteRenderer _portrait;
        private TextMeshPro _nameLabel;
        private TextMeshPro _hpLabel;
        private TextMeshPro _resourceBadgeText;
        private TextMeshPro _strongShotText;
        private SpriteRenderer _suryaResourcePlate;
        private Image _actingOutline;

        private Canvas _orbCanvas;
        private CanvasGroup _orbGroup;
        private Canvas _canvas;
        private CanvasGroup _group;
        private RectTransform _bottomHudRoot;
        private RectTransform _ultRoot;
        private Image _ultRearFill;
        private Image _ultFill;
        private Image _ultFillLight;
        private Image _ultFillShade;
        private Image _ultRearWave;
        private Image _ultWave;
        private Image _ultOutline;
        private Image _ultMarkShadow;
        private Image _ultMark;
        private Image _ultGlass;
        private Image _ultReadyGlow;
        private Image _ultReadyRing;
        private Image _resourceBadge;
        private Image _resourceBadgeDigit;
        private Image[] _treasureBeads = new Image[8];
        private GameObject _bottomGlass;
        private GameObject _bottomGlassShadow;
        private Image _glassTint;
        private Image _actionGateRim;
        private float _actionGatePulseAge = -1f;
        private Color _actionGateAccent;
        public float ActionGatePulseStrength { get; private set; }
        private Image _toughnessTrack;
        private Image _toughnessFill;
        private Image _hpTrack;
        private Image _hpFill;
        private Image _hpDamageTrail;
        private float _observedHpRatio = -1f;
        private int _observedHpMax = -1;
        private float _hpTrailRatio, _hpTrailHold, _hpTrailSpeed;
        private Image _shieldFill;
        private Image _actionTrack;
        private Image _actionFill;
        private Image[] _dots = new Image[MaxDots];
        private Image[] _dotBacks = new Image[MaxDots];
        private Image[] _dotRims = new Image[MaxDots];
        private Image[] _dotArrows = new Image[MaxDots];
        private Image[] _dotCountBacks = new Image[MaxDots];
        private TextMeshPro _benchNewLabel;
        private SpriteRenderer _benchNamePlate;
        private SpriteRenderer _benchNewPlate;
        private Image[] _dotCounts = new Image[MaxDots];
        private Image[] _elementBadges = new Image[MaxElementBadges];
        private List<UnitStatus> _dotStatuses = new();
        private List<int> _dotStackCounts = new();
        private RectTransform _supportHudPulseTarget;
        private Image _supportHudPulseImage;
        private Color _supportHudPulseBaseColor;
        private float _supportHudPulseAge = -1f;
        private const float SupportHudPulseDuration = 0.34f;
        private float _resourcePulseAge = -1f;
        private float _resourcePulseStrength;

        public void PulseResourceBadge(float strength = 1f)
        {
            _resourcePulseAge = 0f;
            _resourcePulseStrength = Mathf.Clamp01(strength);
            ApplyBattleInformationLayout();
            ApplyAlpha();
        }

        private string _ringElementName;
        private Color _ringColor = UITheme.Mana;
        private float _ultFillAmount;
        private bool _ultReady;
        private bool _compactHud;
        private bool _statusRowVisible;
        private bool _glassHeightInitialized;
        private bool _hudLodInitialized;
        private int _visibleDotSlots = MaxDots;
        private float _hudPixelScale = 1f;

        private static Sprite _orbGlassSprite;
        private static Sprite _geoGlyphSprite;
        private static Sprite _voidGlyphSprite;
        private static Sprite _neutralGlyphSprite;
        private static readonly Dictionary<Sprite, Sprite> FadedPortraits = new();
        private static readonly Dictionary<Sprite, Sprite> PortraitSources = new();
        private static readonly Dictionary<Sprite, Vector3[]> PortraitContactRows = new();

        // 패널이 시작되는 높이부터 실제 밑변까지 지우고, 하단에서 긴 직선으로 잘린 원화만
        // 좌우 모서리도 함께 녹인다. 짧은 발·꼬리 끝은 절단선으로 오인하지 않는다.
        private const float PortraitFadeFraction = 0.30f;
        private const float PortraitClearFraction = 0.025f;
        private const float PortraitSideFadeFraction = 0.07f;
        private const float PortraitSideRunFraction = 0.028f;
        private const byte PortraitOpaqueThreshold = 16;
        private const byte PortraitBleedThreshold = 224;
        private const int PortraitBleedRadius = 3;
        // 원화는 화면에서 원본보다 2~4배 작게 보인다. 런타임 사본에도 밉 체인을 만들어
        // 축소 시 한 밉의 bilinear 표본만 반복하는 점선 계단 대신 연속 커버리지를 적분한다.
        private const float PortraitMipBias = -0.25f;
        private const byte PortraitDiagnosticLowAlphaThreshold = 48;
        private const int PortraitDiagnosticCoreRadius = 3;

        // ── 움직임 상태 ─────────────────────────────────────────────
        private float _flash;
        private float _punch;
        private float _recoil;
        private float _hitSquash;
        private float _shake;
        private float _shakeStrength;
        private float _shakeSeed;
        private Color _vfxLightColor = Color.white;
        private float _vfxLightPeak;
        private float _vfxLightAge;
        private float _vfxLightDuration;
        private float _lunge;
        private Vector3 _lungeDirection = Vector3.right;
        private float _rangedDrawAge=-1f,_rangedDrawRelease,_rangedDrawStrength,_rangedDrawStartedAt;
        private Vector3 _rangedDrawDirection=Vector3.right;
        private float _vfxKick;
        private float _vfxKickStrength;
        private Vector3 _vfxKickDirection = Vector3.right;
        private float _airborneLift;
        private int _facing = 1;
        private int _lastHp = -1;
        private int? _formattedHp;
        private (bool visible, bool surya, int unitId, int current, int max, int souls, float soulFraction, bool stage)? _formattedResourceBadge;

        /// <summary>돌진 등으로 카드가 떠나 있는 거리(월드).</summary>
        private Vector3 _motionOffset;
        /// <summary>들린 정도 0~1. 크기 · 높이 · 그림자 · 정렬이 함께 움직인다.</summary>
        private float _lift;
        private float _tilt;
        private Vector2 _squash = Vector2.one;
        private float _alpha = 1f;
        private float _entryDelay = -1f;
        private float _entryAge = -1f;
        private float _landingAge = -1f;
        private bool _entryFxStarted;

        private const float EntryDropTime = 0.38f;
        private const float LandingTime = 0.18f;

        private void OnEnable()
        {
            if (!ActiveCards.Contains(this)) ActiveCards.Add(this);
            VisualModeState.Changed += OnVisualModeChanged;
            ActionScheduler.AnyActionStarted += OnStageActionStarted;
            ActionScheduler.AnyActionFinished += OnStageActionFinished;
            Unit.AnyUltimateCast += OnStageUltimate;
            Unit.AnyDamageIncoming += OnContactDamageIncoming;
            // Play 중 스크립트 재컴파일 뒤에는 런타임 생성 계층은 복원되지만, 새 배열 필드의
            // 원소는 복원되지 않을 수 있다. 완성된 캔버스처럼 보이는 반쪽 HUD를 여기서 바로 수선한다.
            if (_body != null && !HudIsComplete()) RebuildHud();
            if (_body != null) OnVisualModeChanged(VisualModeState.Current);
        }

        private void OnDisable()
        {
            ActiveCards.Remove(this);
            EndContactMotion(_contactTicket);
            UltimateCutIn.Stop(_unit);
            StageUnitFocus.Set(this, _unit, false);
            VisualModeState.Changed -= OnVisualModeChanged;
            ActionScheduler.AnyActionStarted -= OnStageActionStarted;
            ActionScheduler.AnyActionFinished -= OnStageActionFinished;
            Unit.AnyUltimateCast -= OnStageUltimate;
            Unit.AnyDamageIncoming -= OnContactDamageIncoming;
            if (_stageFigure != null) _stageFigure.SetVisible(false);
        }

        private void OnStageActionStarted(Unit unit, ActionScheduler.ActionKind kind, string label)
        {
            if (unit != _unit) return;
            _stageUltimate = kind == ActionScheduler.ActionKind.Ultimate;
        }
        private void OnStageActionFinished(Unit unit, ActionScheduler.ActionKind kind)
        {
            if (unit != _unit) return;
            EndContactMotion(_contactTicket);
            _stageUltimate = false;
            if (kind == ActionScheduler.ActionKind.Ultimate) UltimateCutIn.Stop(unit);
        }
        private void OnStageUltimate(Unit unit) { if (unit == _unit) _stageUltimate = true; }
        private void OnContactDamageIncoming(Unit target, DamageContext context)
        {
            if (IsContactMotion && context.Attacker == _unit && context.HasTag(DamageTag.ContactAttack) &&
                !context.HasTag(DamageTag.PassiveAttack) && !context.HasTag(DamageTag.BonusDamage))
                ResolveContactArrival();
        }

        private void OnVisualModeChanged(VisualMode mode)
        {
            EndContactMotion(_contactTicket);
            if (mode != VisualMode.Stage) UltimateCutIn.Stop(_unit);
            if (_body == null || !HudIsComplete()) return;
            _formattedResourceBadge = null;
            StageUnitFocus.Clear();
            RestoreStageHud();
            if (_stageFigure != null) _stageFigure.SetVisible(false);
            LayOut(_cardSize);
            LayOutPortrait();
            ApplyHudVisibility();
            Tick();
            if (_stageFigure != null) _shadow.enabled = _unit != null && !IsStage;
            ApplyTransforms();
        }

        /// <summary>돌진처럼 카드가 스스로 움직이는 중인가. 이 동안에는 들린 상태를 반응이 건드리지 않는다.</summary>
        public bool IsPerformingMotion { get; private set; }

        private int _contactTicket;
        private int _shadowContactTicket;
        private bool _contactWasCasting;
        private bool _contactArrived;
        private bool _contactReadyForImpact;
        private Vector3 _contactHome, _contactDestination;
        public bool IsContactMotion { get; private set; }
        public bool CanApproachContact => IsStage && _unit != null && _unit.currentCell != null &&
            !_unit.IsSummon && _unit.isActive && _unit.IsOnField && !_unit.isControlled &&
            StageProxy != null && isActiveAndEnabled;
        public Vector3 ContactOffset => _motionOffset;
        public int ContactArrivalFrame { get; private set; } = -1;
        public const float ContactApproachSeconds = .24f, ContactReturnSeconds = .26f;

        /// <summary>발 높이를 맞추고 얼굴 실루엣 폭과 손의 도달 거리를 비운다. 배치 좌표는 바꾸지 않는다.</summary>
        public Vector3 ContactDestination(IReadOnlyList<Unit> targets, bool area)
        {
            var views = targets.Select(CardMotion.ViewOf).Where(view => view != null).ToList();
            if (views.Count == 0) return transform.position;
            float side = _unit.IsEnemy ? 1f : -1f;
            var first = views[0];
            Vector3 feet = first.StageProxy != null ? first.StageProxy.transform.position : first.transform.position;
            float targetWidth = first.ContactHalfWidth;
            if (area)
            {
                feet.x = side < 0f ? views.Min(view => view.transform.position.x) : views.Max(view => view.transform.position.x);
                feet.y = views.Average(view => view.StageProxy != null ? view.StageProxy.transform.position.y : view.transform.position.y);
                targetWidth = views.Max(view => view.ContactHalfWidth);
            }
            float reach = StageProxy != null ? Mathf.Abs(StageProxy.HandWorld.x - StageProxy.transform.position.x) : 0f;
            float spacing = targetWidth + Mathf.Max(ContactHalfWidth, reach) + StageFigure.BaseWorldHeight * .06f;
            feet.x += side * spacing;
            feet.z = transform.position.z;
            return feet;
        }

        private float ContactHalfWidth
        {
            get
            {
                var figure = StageProxy;
                if (figure == null) return _cardSize * .3f;
                // SD 원본의 투명 캔버스 폭 대신 보정된 얼굴 실루엣과 몸통 폭을 사용한다.
                return Mathf.Max(figure.VisibleHeadWorldBounds.extents.x,
                    Mathf.Min(figure.LowerWorldBounds.extents.x, figure.BodyWorldHeight * .30f));
            }
        }

        public int BeginContactMotion()
        {
            IsContactMotion = IsPerformingMotion = true;
            _contactWasCasting = _unit.isCasting;
            _contactArrived = false;
            _contactReadyForImpact = false;
            ContactArrivalFrame = -1;
            _contactHome = transform.position - _motionOffset;
            SetSortBoost(VfxSpace.FlyingCardSortingOrder);
            StageProxy?.Frames?.BeginContact();
            return ++_contactTicket;
        }

        public IEnumerator ApproachContact(Func<Vector3> destination, int ticket)
        {
            Vector3 from = _motionOffset;
            Vector3 ApproachOffset()
            {
                _contactDestination = destination();
                Vector3 offset = _contactDestination - _contactHome;
                // 기존 피격 정점까지 WINDUP을 유지한다. 마지막 2px는 실제 임팩트 프레임에 마친다.
                float step = 2f * StageLayout.WorldHeight / StageLayout.HeightPx;
                return offset - Vector3.ClampMagnitude(offset, step);
            }
            for (float age = 0f; age < ContactApproachSeconds && ContactOwns(ticket); age += Time.deltaTime)
            {
                _motionOffset = Vector3.Lerp(from, ApproachOffset(), EaseInOutQuad(age / ContactApproachSeconds));
                ApplyTransforms();
                yield return null;
            }
            if (!ContactOwns(ticket)) yield break;
            _motionOffset = ApproachOffset();
            _contactReadyForImpact = true;
            ApplyTransforms();
        }

        /// <summary>피해 판정의 기존 진입 프레임에 마지막 접근과 STRIKE를 함께 확정한다.</summary>
        public void ResolveContactArrival()
        {
            if (!IsContactMotion || !_contactReadyForImpact || _contactArrived) return;
            _contactArrived = true;
            ContactArrivalFrame = Time.frameCount;
            _motionOffset = _contactDestination - _contactHome;
            ApplyTransforms();
            StageProxy?.Frames?.ContactImpact();
        }

        public IEnumerator ReturnContact(int ticket)
        {
            Vector3 from = _motionOffset;
            bool released = false;
            for (float age = 0f; age < ContactReturnSeconds && ContactOwns(ticket); age += Time.deltaTime)
            {
                if (!released && age >= ContactReturnSeconds * .4f) { released = true; StageProxy?.Frames?.ContactReturn(); }
                _motionOffset = Vector3.Lerp(from, Vector3.zero, EaseInOutQuad(age / ContactReturnSeconds));
                ApplyTransforms();
                yield return null;
            }
        }

        private bool ContactOwns(int ticket) => this != null && IsContactMotion && _contactTicket == ticket;

        public void EndContactMotion(int ticket)
        {
            if (!ContactOwns(ticket)) return;
            IsContactMotion = IsPerformingMotion = false;
            ++_contactTicket;
            _motionOffset = Vector3.zero;
            _lift = _tilt = 0f;
            _alpha = 1f;
            _squash = Vector2.one;
            SetSortBoost(0);
            _stageFigure?.Frames?.EndContact();
            ApplyTransforms();
        }

        /// <summary>카드 몸체의 월드 중심. 투사체의 출발점과 착탄점이다.</summary>
        public Vector3 CenterWorld => StageProxy != null ? StageProxy.ChestWorld : _body != null ? _body.position : transform.position;

        /// <summary>하네스가 카드와 전투 로그를 같은 유닛 ID로 묶을 때 쓴다.</summary>
        public Unit BoundUnit => _unit;

        /// <summary>
        /// 피격 중심 검수용 얼굴~상체 화면 박스. 전신 원화의 하단 28%는 발·패널 접점이므로 제외한다.
        /// Unity 화면 좌표라 원점은 좌하단이며, PNG 분석기는 높이에서 y를 빼서 사용한다.
        /// </summary>
        /// <summary>자세·피격 모션이 바뀌어도 실제 원화 상단 72% 중심에 피격 앵커를 놓는다.</summary>
        public Vector3 PortraitFocusWorldPoint => StageProxy != null ? StageProxy.ChestWorld : _portrait != null
            ? _portrait.bounds.center + Vector3.up * (_portrait.bounds.size.y * 0.14f)
            : transform.position;

        /// <summary>다중 타격의 분산을 살리되 충돌점은 실제 원화 상체 안에 둔다.</summary>
        public Vector3 ClampPortraitHitPoint(Vector3 point)
        {
            if (StageProxy != null)
            {
                Bounds lower = StageProxy.LowerWorldBounds;
                point.x = Mathf.Clamp(point.x, lower.min.x, lower.max.x);
                point.y = Mathf.Clamp(point.y, lower.min.y, lower.max.y);
                return point;
            }
            if (_portrait == null) return point;
            Bounds bounds = _portrait.bounds;
            float inset = Mathf.Min(bounds.size.x, bounds.size.y) * .04f;
            point.x = Mathf.Clamp(point.x, bounds.min.x + inset, bounds.max.x - inset);
            point.y = Mathf.Clamp(point.y, Mathf.Lerp(bounds.min.y, bounds.max.y, .28f) + inset, bounds.max.y - inset);
            return point;
        }

        /// <summary>하단 몸통 띠의 실제 불투명 연속 구간에 접점을 붙인다. 무기·깃털의 바깥 bounds는 피한다.</summary>
        internal Vector3 SnapPortraitContactPoint(Vector3 desired, float hudTop)
        {
            if (StageProxy != null) return ClampPortraitHitPoint(desired);
            if(_portrait==null||_portrait.sprite==null||!PortraitContactRows.TryGetValue(_portrait.sprite,out var rows))
                return ClampPortraitHitPoint(desired);
            var pose=_portrait.transform;
            Vector3 local=pose.InverseTransformPoint(desired),best=desired;
            float score=float.PositiveInfinity;
            float top=Mathf.Lerp(hudTop,_portrait.bounds.max.y,.38f);
            foreach(Vector3 row in rows)
            {
                // x/z는 해당 행에서 가장 넓은 불투명 덩어리의 양 끝이다.
                float left=_portrait.flipX?-row.z:row.x,right=_portrait.flipX?-row.x:row.z;
                float inset=(right-left)*.12f;
                var candidate=pose.TransformPoint(new Vector3(Mathf.Clamp(local.x,left+inset,right-inset),row.y,0f));
                if(candidate.y<hudTop+.025f*Cell.CardSize||candidate.y>top)continue;
                float distance=(candidate-desired).sqrMagnitude;
                if(distance>=score)continue;
                score=distance;best=candidate;
            }
            best.z=0f;return best;
        }

        internal bool TryAuthoredPortraitContact(out Vector3 point)
        {
            point=default;
            if (IsStage) return false;
            var profile=VfxDefinitionCatalog.PortraitContact(_portrait?.sprite?.name);
            if(profile==null)return false;
            point=PortraitUvToWorld(profile.anchorX,profile.anchorY);point.z=0f;
            return true;
        }

        internal Bounds VisiblePortraitBounds()
        {
            if (StageProxy != null) return StageProxy.LowerWorldBounds;
            if(_portrait==null||_portrait.sprite==null)return new Bounds(transform.position,Vector3.zero);
            if(!PortraitContactRows.TryGetValue(_portrait.sprite,out var rows)||rows.Length==0)return _portrait.bounds;
            Bounds bounds=default;bool found=false;
            float floor=VfxSpace.PortraitHudTop(_unit);
            foreach(Vector3 row in rows)
            {
                float left=_portrait.flipX?-row.z:row.x,right=_portrait.flipX?-row.x:row.z;
                Vector3 a=_portrait.transform.TransformPoint(new Vector3(left,row.y,0f));
                Vector3 b=_portrait.transform.TransformPoint(new Vector3(right,row.y,0f));
                if(Mathf.Max(a.y,b.y)<floor)continue;
                if(!found){bounds=new Bounds(a,Vector3.zero);found=true;}
                bounds.Encapsulate(a);bounds.Encapsulate(b);
            }
            return found?bounds:_portrait.bounds;
        }

        internal Vector4 PortraitFaceWorldRect()
        {
            if (StageProxy != null)
            {
                Bounds head = StageProxy.VisibleHeadWorldBounds;
                return new Vector4(head.min.x, head.min.y, head.max.x, head.max.y);
            }
            var p=VfxDefinitionCatalog.PortraitContact(_portrait?.sprite?.name);
            if(p==null||p.faceMaxX<=p.faceMinX||p.faceMaxY<=p.faceMinY)return Vector4.zero;
            Vector3 a=PortraitUvToWorld(p.faceMinX,p.faceMinY),b=PortraitUvToWorld(p.faceMaxX,p.faceMaxY);
            return new Vector4(Mathf.Min(a.x,b.x),Mathf.Min(a.y,b.y),Mathf.Max(a.x,b.x),Mathf.Max(a.y,b.y));
        }

        private Vector3 PortraitUvToWorld(float x,float y)
        {
            Sprite sprite=_portrait.sprite;
            Vector3 local=new((Mathf.Clamp01(x)*sprite.rect.width-sprite.pivot.x)/sprite.pixelsPerUnit,
                (Mathf.Clamp01(y)*sprite.rect.height-sprite.pivot.y)/sprite.pixelsPerUnit,0f);
            if(_portrait.flipX)local.x=-local.x;if(_portrait.flipY)local.y=-local.y;
            return _portrait.transform.TransformPoint(local);
        }

        /// <summary>명령 대상 표지가 피해야 하는 원화 전체와 실제 원소 HUD. 정렬 순서와 무관하다.</summary>
        public List<(Rect rect, bool badge)> CommandMarkerAvoidanceRects(Camera camera)
        {
            var regions=new List<(Rect rect,bool badge)>();
            if(camera==null) return regions;
            if(StageProxy!=null) {
                regions.Add((StageBoundsScreenRect(StageProxy.HeadWorldBounds,camera),false));
                regions.Add((StageBoundsScreenRect(StageProxy.Lower.bounds,camera),false));
            }
            else if(_portrait!=null && _portrait.enabled) regions.Add((StageBoundsScreenRect(VisiblePortraitBounds(),camera),false));
            void Badge(RectTransform rect) {
                var points=new Vector3[4]; rect.GetWorldCorners(points);
                Vector2 min=new(float.PositiveInfinity,float.PositiveInfinity),max=new(float.NegativeInfinity,float.NegativeInfinity);
                foreach(var p in points) { Vector2 q=camera.WorldToScreenPoint(p); min=Vector2.Min(min,q); max=Vector2.Max(max,q); }
                regions.Add((Rect.MinMaxRect(min.x,min.y,max.x,max.y),true));
            }
            if(StageProxy==null && _ultRoot!=null && _ultRoot.gameObject.activeInHierarchy) Badge(_ultRoot);
            if(_ultMark!=null && _ultMark.isActiveAndEnabled) Badge(_ultMark.rectTransform);
            foreach(var badge in _elementBadges) if(badge!=null && badge.isActiveAndEnabled) Badge(badge.rectTransform);
            return regions;
        }
        // 명령 표지는 HP판의 가시 그림자까지 피한다. 기존 HUD의 그리기와 배치는 유지한다.
        public Rect CommandMarkerHudScreenRect(Camera camera)
        {
            Rect hud=HudScreenRect(camera);
            if(camera==null || StageProxy!=null || _bottomGlassShadow==null || !_bottomGlassShadow.activeInHierarchy) return hud;
            var points=new Vector3[4];
            ((RectTransform)_bottomGlassShadow.transform).GetWorldCorners(points);
            foreach(var point in points) {
                Vector2 p=camera.WorldToScreenPoint(point);
                hud=Rect.MinMaxRect(Mathf.Min(hud.xMin,p.x),Mathf.Min(hud.yMin,p.y),Mathf.Max(hud.xMax,p.x),Mathf.Max(hud.yMax,p.y));
            }
            return hud;
        }

        // 명령 헤더도 전장 카드의 원소 글리프·유리 원화 자산을 공유한다.
        public static Sprite CommandElementGlass => HudSprite("energy_orb_glass_bright", UIShapes.Disc(96, Color.white, .76f));
        public static Sprite CommandElementGlyph(Unit unit) => UltimateGlyph(unit,ElementPalette.Parse(unit?.Element));
        public Rect CommandPortraitSlotScreenRect(Camera camera)
        {
            // 카드 초상 칸의 고정 사각형. 원화 alpha 경계를 테두리로 오인하지 않는다.
            Vector3 a=camera.WorldToScreenPoint(_body.TransformPoint(new Vector3(-_cardSize/2,-_cardSize/2,0)));
            Vector3 b=camera.WorldToScreenPoint(_body.TransformPoint(new Vector3(_cardSize/2,_cardSize/2,0)));
            return Rect.MinMaxRect(a.x,a.y,b.x,b.y);
        }
        public Rect PortraitFocusScreenRect(Camera camera)
        {
            if (StageProxy != null) return StageBoundsScreenRect(StageProxy.HeadWorldBounds, camera);
            if (camera == null || _portrait == null || !_portrait.enabled) return default;
            Bounds bounds = _portrait.bounds;
            float focusBottom = Mathf.Lerp(bounds.min.y, bounds.max.y, 0.28f);
            Vector3 bottomLeft = camera.WorldToScreenPoint(new Vector3(bounds.min.x, focusBottom, bounds.center.z));
            Vector3 topRight = camera.WorldToScreenPoint(new Vector3(bounds.max.x, bounds.max.y, bounds.center.z));
            return Rect.MinMaxRect(Mathf.Min(bottomLeft.x, topRight.x), Mathf.Min(bottomLeft.y, topRight.y),
                Mathf.Max(bottomLeft.x, topRight.x), Mathf.Max(bottomLeft.y, topRight.y));
        }

        /// <summary>상태 알림이 피해야 하는 이름·체력 판의 실제 화면 영역.</summary>
        public Rect HudScreenRect(Camera camera)
        {
            if (StageProxy != null) return StageHudHitRect(camera);
            if (camera == null || _glassTint == null || !_glassTint.gameObject.activeInHierarchy || _unit == null) return default;
            var corners = new Vector3[4];
            _glassTint.rectTransform.GetWorldCorners(corners);
            Vector2 min = new(float.PositiveInfinity, float.PositiveInfinity), max = new(float.NegativeInfinity, float.NegativeInfinity);
            foreach (Vector3 corner in corners)
            {
                Vector2 point = camera.WorldToScreenPoint(corner);
                min = Vector2.Min(min, point); max = Vector2.Max(max, point);
            }
            return Rect.MinMaxRect(min.x - 4, min.y - 4, max.x + 4, max.y + 4);
        }

        /// <summary>전투 숫자·알림이 피해야 하는 원소/초월 원형 HUD의 실제 영역.</summary>
        public Rect ResourceBadgeScreenRect(Camera camera)
        {
            if (StageProxy != null)
            {
                if (camera == null || _resourceBadgeText == null || !_resourceBadgeText.enabled ||
                    !_resourceBadgeText.gameObject.activeInHierarchy) return default;
                var points = new Vector3[4]; _resourceBadgeText.rectTransform.GetWorldCorners(points);
                Vector2 low = camera.WorldToScreenPoint(points[0]), high = camera.WorldToScreenPoint(points[2]);
                return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
            }
            if(camera==null||_unit==null||_ultRoot==null||!_ultRoot.gameObject.activeInHierarchy)return default;
            var corners=new Vector3[4];_ultRoot.GetWorldCorners(corners);
            Vector2 min=new(float.PositiveInfinity,float.PositiveInfinity),max=new(float.NegativeInfinity,float.NegativeInfinity);
            foreach(Vector3 corner in corners)
            {
                Vector2 point=camera.WorldToScreenPoint(corner);
                min=Vector2.Min(min,point);max=Vector2.Max(max,point);
            }
            return Rect.MinMaxRect(min.x-6f,min.y-6f,max.x+6f,max.y+6f);
        }

        private static Rect StageBoundsScreenRect(Bounds bounds, Camera camera)
        {
            if (camera == null) return default;
            Vector2 low = camera.WorldToScreenPoint(bounds.min), high = camera.WorldToScreenPoint(bounds.max);
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }

        /// <summary>칸에 카드 뷰를 붙인다(이미 있으면 그대로 쓴다).</summary>
        public static UnitCardView Attach(Transform cell, float cellSize)
        {
            UnitCardView view = cell.GetComponentInChildren<UnitCardView>(true);
            if (view == null)
            {
                var go = new GameObject("UnitCard");
                go.transform.SetParent(cell, false);
                go.transform.localPosition = Vector3.zero;
                view = go.AddComponent<UnitCardView>();
            }

            view.Build(cellSize * CardRatio);
            return view;
        }

        // ══════════════════════════════════════════════════════
        // 조립
        // ══════════════════════════════════════════════════════

        private void Build(float cardSize)
        {
            if (_body != null && _canvas != null)
            {
                if (!HudIsComplete()) RebuildHud();
                Resize(cardSize);
                return;
            }

            _cardSize = cardSize;

            // 발밑 그림자 — 바닥(루트)에 남아 들린 높이를 말한다.
            _shadow = VfxSpace.NewSprite(transform, "Shadow", VfxSpace.SoftDot, GroundShadow, 0, 0);
            _body = new GameObject("Body").transform;
            _body.SetParent(transform, false);

            // 상태 오라도 카드 크기의 면을 만들지 않는다. 검증된 원형 텍스처를 발밑에 눕혀 짧은 표식으로만 쓴다.
            _auraGlow = VfxSpace.NewSprite(_body, "AuraGlow", VfxSpace.SoftDot, Color.clear, 0, 0);

            _nameLabel = NewLabel("Name", FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
            _nameLabel.color = new Color(0.973f, 0.984f, 1f, 1f);
            _nameLabel.outlineColor = new Color(0.075f, 0.125f, 0.20f, 0.96f);
            _nameLabel.outlineWidth = 0.16f;
            _nameLabel.overflowMode = TextOverflowModes.Truncate;

            // 월드 캔버스의 TextMeshProUGUI는 이 카드에서 렌더되지 않아 체력 수도 월드 TMP로 둔다.
            // 어두운 유리판 위에서 한눈에 읽히도록 밝은 숫자에 짙은 외곽을 둔다.
            _hpLabel = NewLabel("HpValue", FontStyles.Bold, TextAlignmentOptions.MidlineRight);
            _hpLabel.color = new Color(0.96f, 0.99f, 1f, 1f);
            _hpLabel.outlineColor = new Color(0.075f, 0.125f, 0.20f, 0.98f);
            _hpLabel.outlineWidth = 0.16f;
            _hpLabel.overflowMode = TextOverflowModes.Truncate;

            EnsureResourceLabels();

            BuildHud();
            LayOut(cardSize);
            Show(false);
        }

        private void EnsureResourceLabels()
        {
            if (_resourceBadgeText == null)
            {
                _formattedResourceBadge = null;
                _resourceBadgeText = NewLabel("ResourceValue", FontStyles.Bold, TextAlignmentOptions.Center);
                _resourceBadgeText.color = Color.white;
                _resourceBadgeText.outlineColor = new Color(0.075f, 0.125f, 0.20f, 0.98f);
                _resourceBadgeText.outlineWidth = 0.18f;
                _resourceBadgeText.enabled = false;
            }
            if (_strongShotText == null)
            {
                _strongShotText = NewLabel("StrongShot", FontStyles.Bold, TextAlignmentOptions.Center);
                _strongShotText.text = "강탄";
                _strongShotText.color = new Color(1f, 0.85f, 0.57f);
                _strongShotText.outlineColor = new Color(0.075f, 0.125f, 0.20f, 0.98f);
                _strongShotText.outlineWidth = 0.18f;
                _strongShotText.enabled = false;
            }
            if (_suryaResourcePlate == null)
            {
                _suryaResourcePlate = VfxSpace.NewSprite(_body, "SuryaResourcePlate",
                    UIShapes.RoundedRect(6, Color.white, new Color(0.75f, 0.86f, 0.93f, 0.7f), 1),
                    new Color(0.12f, 0.19f, 0.25f, 0.88f), 0, 0);
                _suryaResourcePlate.enabled = false;
            }
        }

        private TextMeshPro NewLabel(string name, FontStyles style, TextAlignmentOptions alignment)
        {
            // 캔버스 밖의 월드 TextMeshPro다. 코드로 붙인 월드 캔버스 위에서는 TextMeshProUGUI가
            // 그려지지 않았다 — MeshRenderer로 그리면 정렬도 카드 렌더러와 같은 축에서 다룬다.
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshPro));
            go.transform.SetParent(_body, false);
            var label = go.GetComponent<TextMeshPro>();
            UIBuild.ApplyFont(label);
            label.color = Color.white;
            label.alignment = alignment;
            label.fontStyle = style;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Overflow;
            label.raycastTarget = false;
            label.enableAutoSizing = false;
            return label;
        }

        private void BuildHud()
        {
            _formattedResourceBadge = null;
            var orbCanvasObject = new GameObject("OrbHud", typeof(RectTransform), typeof(Canvas));
            orbCanvasObject.transform.SetParent(_body, false);
            _orbCanvas = orbCanvasObject.GetComponent<Canvas>();
            _orbCanvas.renderMode = RenderMode.WorldSpace;
            _orbCanvas.additionalShaderChannels =
                AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.Normal |
                AdditionalCanvasShaderChannels.Tangent;
            var orbCanvasRect = (RectTransform)orbCanvasObject.transform;
            orbCanvasRect.pivot = new Vector2(0.5f, 1f);
            orbCanvasRect.sizeDelta = new Vector2(CanvasWidth, CanvasHeight);
            _orbGroup = UIBuild.Group(orbCanvasObject);
            _orbGroup.blocksRaycasts = false;

            var canvasObject = new GameObject("Hud", typeof(RectTransform), typeof(Canvas));
            canvasObject.transform.SetParent(_body, false);
            _canvas = canvasObject.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.WorldSpace;
            // TextMeshPro SDF가 쓰는 UV2 · 법선 채널을 코드로 붙인 캔버스는 버린다. 켜 둔다.
            _canvas.additionalShaderChannels =
                AdditionalCanvasShaderChannels.TexCoord1 | AdditionalCanvasShaderChannels.Normal |
                AdditionalCanvasShaderChannels.Tangent;
            var canvasRect = (RectTransform)canvasObject.transform;
            canvasRect.pivot = new Vector2(0.5f, 1f);
            canvasRect.sizeDelta = new Vector2(CanvasWidth, CanvasHeight);
            _group = UIBuild.Group(canvasObject);
            _group.blocksRaycasts = false;
            Transform root = canvasObject.transform;

            // 하단 정보판만 카드 슬롯 폭에 맞춰 줄일 수 있게 별도 묶음으로 둔다. 오브와 원소 표식은
            // 원화 크기를 따라가되, 이름·HP·상태는 큰 카드끼리 붙어도 이 묶음 밖으로 번지지 않는다.
            _bottomHudRoot = UIBuild.Container("BottomHud", root);
            _bottomHudRoot.anchorMin = new Vector2(0f, 1f);
            _bottomHudRoot.anchorMax = new Vector2(0f, 1f);
            _bottomHudRoot.pivot = new Vector2(0f, 1f);
            _bottomHudRoot.sizeDelta = new Vector2(CanvasWidth, CanvasHeight);
            _bottomHudRoot.anchoredPosition = Vector2.zero;

            // 지금 행동 중인 유닛은 정보판을 하나 더 만들지 않고 같은 글라스의 바깥 림만 밝힌다.
            _actingOutline = NewImage(_bottomHudRoot, "ActingOutline", Color.white);
            _actingOutline.sprite = UIShapes.RoundedRect(8, Color.clear, new Color(0.82f, 0.66f, 0.35f, 0.78f), 2);
            _actingOutline.type = Image.Type.Sliced;
            Place(_actingOutline.rectTransform, GlassLeft - 0.8f, GlassTop - 0.8f, GlassWidth + 1.6f, GlassHeight + 1.6f);
            _actingOutline.enabled = false;

            // ── 부착 원소 표식(좌상단) ──
            for (int i = 0; i < MaxElementBadges; i++)
            {
                Image badge = NewImage(root, $"Element{i}", Color.white);
                badge.sprite = UIShapes.Disc(64, Color.white);
                Place(badge.rectTransform, 3f + i * 9f, 3f, 8f, 8f);
                badge.enabled = false;
                _elementBadges[i] = badge;
            }

            // ── 궁극기 게이지(main의 카드 우상단 앵커·돌출량·크기) ──
            // 원화 뒤로 놓아 왼쪽 가장자리가 머리/머리카락에 살짝 가려지게 한다.
            _ultRoot = UIBuild.Container("UltGauge", orbCanvasObject.transform);
            _ultRoot.anchorMin = new Vector2(1f, 1f);
            _ultRoot.anchorMax = new Vector2(1f, 1f);
            _ultRoot.pivot = new Vector2(1f, 1f);
            _ultRoot.sizeDelta = new Vector2(RingSize, RingSize);
            _ultRoot.anchoredPosition = new Vector2(RingOverhang, RingOverhang);
            _ultReadyGlow = NewImage(_ultRoot, "ReadyGlow", Color.clear);
            _ultReadyGlow.sprite = UIShapes.Disc(96, Color.white);
            // 바깥으로 번진 원판의 아래쪽 호만 금색 막대처럼 보였으므로 준비광도 오브 안에서 끝낸다.
            UIBuild.Stretch(_ultReadyGlow.rectTransform, 0.55f, 0.55f);

            Image well = NewImage(_ultRoot, "Well", RingWell);
            well.sprite = UIShapes.Disc(96, Color.white);
            UIBuild.Stretch(well.rectTransform, RingEdge, RingEdge);

            RectTransform liquidMask = UIBuild.Container("LiquidMask", _ultRoot);
            // 스타레일처럼 회색 원 안이 아래에서 위로 찬다. 얇은 외곽과 내부 채움 사이에
            // 큰 빈 고리를 두지 않아 작은 카드에서도 수위를 곧바로 읽을 수 있다.
            const float liquidInset = RingEdge + 0.45f;
            UIBuild.Stretch(liquidMask, liquidInset, liquidInset);
            Image maskGraphic = NewImage(liquidMask, "Mask", Color.white);
            maskGraphic.sprite = UIShapes.Disc(96, Color.white);
            var mask = maskGraphic.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;

            // 뒤쪽 액체는 실제 수위보다 아주 조금 늦거나 앞서며 좌우로 흔들린다. 앞층과 수면이
            // 겹쳐질 때 한 장짜리 세로 채움이 아니라 오브 안쪽에 깊이가 있는 것처럼 읽힌다.
            _ultRearFill = NewImage(liquidMask, "LiquidRear", UITheme.Mana);
            _ultRearFill.type = Image.Type.Filled;
            _ultRearFill.fillMethod = Image.FillMethod.Vertical;
            _ultRearFill.fillOrigin = (int)Image.OriginVertical.Bottom;
            UIBuild.Stretch(_ultRearFill.rectTransform, -0.7f, -0.2f);

            _ultRearWave = NewImage(liquidMask, "LiquidRearSurface", new Color(1f, 1f, 1f, 0.36f));
            _ultRearWave.sprite = UIShapes.Disc(64, Color.white);
            _ultRearWave.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            _ultRearWave.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            _ultRearWave.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _ultRearWave.rectTransform.sizeDelta = new Vector2(RingSize - liquidInset * 2f + 0.4f, 2.2f);

            _ultFill = NewImage(liquidMask, "LiquidFront", UITheme.Mana);
            _ultFill.type = Image.Type.Filled;
            _ultFill.sprite = UIShapes.Disc(96, Color.white);
            _ultFill.fillMethod = Image.FillMethod.Vertical;
            _ultFill.fillOrigin = (int)Image.OriginVertical.Bottom;
            UIBuild.Stretch(_ultFill.rectTransform);

            _ultFillShade = NewImage(liquidMask, "LiquidDepth", Color.white);
            _ultFillShade.sprite = UIShapes.VerticalGradient(64,
                new Color(0.03f, 0.08f, 0.12f, 0.01f), new Color(0.02f, 0.06f, 0.10f, 0.30f));
            _ultFillShade.type = Image.Type.Filled;
            _ultFillShade.fillMethod = Image.FillMethod.Vertical;
            _ultFillShade.fillOrigin = (int)Image.OriginVertical.Bottom;
            UIBuild.Stretch(_ultFillShade.rectTransform);

            _ultFillLight = NewImage(liquidMask, "LiquidGradient", Color.white);
            _ultFillLight.sprite = UIShapes.VerticalGradient(64,
                new Color(1f, 1f, 1f, 0.72f), new Color(1f, 1f, 1f, 0.05f));
            _ultFillLight.type = Image.Type.Filled;
            _ultFillLight.fillMethod = Image.FillMethod.Vertical;
            _ultFillLight.fillOrigin = (int)Image.OriginVertical.Bottom;
            UIBuild.Stretch(_ultFillLight.rectTransform);

            _ultWave = NewImage(liquidMask, "LiquidSurface", new Color(1f, 1f, 1f, 0.82f));
            _ultWave.sprite = UIShapes.Disc(64, Color.white);
            _ultWave.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            _ultWave.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            _ultWave.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _ultWave.rectTransform.sizeDelta = new Vector2(RingSize - liquidInset * 2f, 1.7f);

            // 밝은 액체 위에서도 흰 글리프가 사라지지 않도록 같은 실루엣을 한 겹 크게 깐다.
            // 외곽선 셰이더 대신 스프라이트 사본을 써 생성 글리프의 가장자리를 그대로 보존한다.
            _ultMarkShadow = NewImage(_ultRoot, "MarkOutline", MarkShadow);
            _ultMarkShadow.sprite = StatusIcons.Get(StatusGlyph.Focus);
            _ultMarkShadow.preserveAspect = true;
            UIBuild.Stretch(_ultMarkShadow.rectTransform, RingEdge * 3.15f, RingEdge * 3.15f);
            _ultMarkShadow.rectTransform.anchoredPosition = new Vector2(0.18f, -0.22f);

            _ultMark = NewImage(_ultRoot, "Mark", Color.white);
            _ultMark.sprite = StatusIcons.Get(StatusGlyph.Focus);
            _ultMark.preserveAspect = true;
            UIBuild.Stretch(_ultMark.rectTransform, RingEdge * 3.5f, RingEdge * 3.5f);

            _ultGlass = NewImage(_ultRoot, "Glass", new Color(1f, 1f, 1f, 0.82f));
            _ultGlass.sprite = HudSprite("energy_orb_glass_bright", UIShapes.Disc(96, Color.white, 0.76f));
            _ultGlass.preserveAspect = true;
            UIBuild.Stretch(_ultGlass.rectTransform, -0.2f, -0.2f);

            _ultOutline = NewImage(_ultRoot, "Outline", RingIdle);
            _ultOutline.sprite = UIShapes.Disc(96, Color.white, 0.93f);
            UIBuild.Stretch(_ultOutline.rectTransform);

            _ultReadyRing = NewImage(_ultRoot, "ReadyRing", Color.clear);
            _ultReadyRing.sprite = UIShapes.Disc(96, Color.white, 0.88f);
            _ultReadyRing.preserveAspect = true;
            UIBuild.Stretch(_ultReadyRing.rectTransform, 0.85f, 0.85f);

            // 고유 자원은 별도 원 배지를 달지 않고 오브 윗링에 작은 숫자 각인으로 붙인다.
            _resourceBadge = NewImage(_ultRoot, "ResourceBadge", new Color(0.075f, 0.125f, 0.20f, 0.82f));
            _resourceBadge.sprite = UIShapes.RoundedRect(5, Color.white,
                new Color(0.91f, 0.97f, 1f, 0.74f), 1);
            _resourceBadge.type = Image.Type.Sliced;
            _resourceBadge.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            _resourceBadge.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            _resourceBadge.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _resourceBadge.rectTransform.sizeDelta = new Vector2(9.2f, 7.2f);
            _resourceBadge.rectTransform.anchoredPosition = new Vector2(0f, -2.1f);
            _resourceBadgeDigit = NewImage(_resourceBadge.transform, "Value", Color.white);
            _resourceBadgeDigit.preserveAspect = true;
            UIBuild.Stretch(_resourceBadgeDigit.rectTransform, 2.6f, 1.45f);
            _resourceBadge.enabled = false;
            _resourceBadgeDigit.enabled = false;

            // 보물은 마나로 저장되는 기존 자원이다. 표시만 8칸 구슬로 바꾸고 0에서도 빈 칸을 남긴다.
            for (int i = 0; i < _treasureBeads.Length; i++)
            {
                Image bead = NewImage(_ultRoot, $"TreasureBead{i}", Color.clear);
                bead.sprite = UIShapes.Disc(32, Color.white, 0.82f);
                bead.rectTransform.anchorMin = bead.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                float angle = (-90f + i * 45f) * Mathf.Deg2Rad;
                bead.rectTransform.anchoredPosition = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * 14.2f;
                bead.rectTransform.sizeDelta = new Vector2(3.8f, 3.8f);
                bead.enabled = false;
                _treasureBeads[i] = bead;
            }

            // ── 캐릭터 HUD: 체력 숫자 → 얇은 체력선 → 상태 아이콘 ──
            // 스타레일의 정보 계층을 원화 하단에 적용한다. 밝은 테두리·광택을 덜어내고
            // 작은 군청 받침 하나로 원화와 수치의 대비만 확보한다.
            Image glassDrop = NewImage(_bottomHudRoot, "BottomGlassShadow", new Color(0.075f, 0.125f, 0.20f, 0.20f));
            glassDrop.sprite = UIShapes.SoftShadow(4, 6, 0.10f);
            glassDrop.type = Image.Type.Sliced;
            Place(glassDrop.rectTransform, GlassLeft, GlassTop + 0.8f, GlassWidth, GlassEmptyHeight);
            _bottomGlassShadow = glassDrop.gameObject;

            Image glassBase = NewImage(_bottomHudRoot, "BottomGlass", Color.white);
            glassBase.sprite = UIShapes.RoundedRect(4, Color.clear);
            glassBase.type = Image.Type.Sliced;
            Place(glassBase.rectTransform, GlassLeft, GlassTop, GlassWidth, GlassEmptyHeight);
            _bottomGlass = glassBase.gameObject;

            // 밝은 전장에서도 양 진영을 같은 대비로 묶는다. 흰 원화와 백색 결정 모두에서
            // 읽혀야 하므로 아군/적 색 분기 대신 안 2의 공통 스모크 면을 쓴다.
            _glassTint = NewImage(glassBase.transform, "Tint", new Color(0.09f, 0.13f, 0.19f, 0.76f));
            _glassTint.sprite = UIShapes.RoundedRect(2, Color.white);
            _glassTint.type = Image.Type.Sliced;
            UIBuild.Stretch(_glassTint.rectTransform);

            Image glassShade = NewImage(glassBase.transform, "InnerShade", Color.white);
            glassShade.sprite = UIShapes.VerticalGradient(32,
                new Color(0.48f, 0.72f, 0.82f, 0.01f), new Color(0.075f, 0.125f, 0.20f, 0.10f));
            UIBuild.Stretch(glassShade.rectTransform, 0.8f, 0.8f);
            glassShade.enabled = false;

            Image specular = NewImage(glassBase.transform, "UpperSpecular", new Color(1f, 1f, 1f, 0.28f));
            specular.sprite = UIShapes.RoundedRect(2, Color.white);
            specular.type = Image.Type.Sliced;
            Place(specular.rectTransform, 13f, 1.15f, GlassWidth - 26f, 0.45f);
            specular.enabled = false;

            Image glassRim = NewImage(glassBase.transform, "BrightRim", Color.white);
            glassRim.sprite = UIShapes.RoundedRect(4, Color.clear, new Color(0.97f, 0.985f, 1f, 0.72f), 1);
            glassRim.type = Image.Type.Sliced;
            UIBuild.Stretch(glassRim.rectTransform);
            glassRim.enabled = false;

            // 특수행동 개방은 지속 버프가 아니다. 실제 상태 아이콘 대신 정보판에 한 번만 빛을 잇는다.
            _actionGateRim = NewImage(glassBase.transform, "ActionGatePulse", Color.clear);
            _actionGateRim.sprite = UIShapes.RoundedRect(4, Color.clear, Color.white, 2);
            _actionGateRim.type = Image.Type.Sliced;
            _actionGateRim.raycastTarget = false;
            // 기존 흰 외곽선 위를 재채색하면 오히려 어두워진다. 안쪽 여백에 별도 빛을 남긴다.
            UIBuild.Stretch(_actionGateRim.rectTransform, 1.25f, 1.25f);

            // 체력 + 보호막. 보호막은 스타레일처럼 체력 트랙 윗면에 얇은 백색 막으로 겹친다.
            _hpTrack = NewImage(glassBase.transform, "HpTrack", Color.white);
            _hpTrack.sprite = UIShapes.RoundedRect(1, new Color(0.71f, 0.75f, 0.80f, 0.38f));
            _hpTrack.type = Image.Type.Sliced;
            Place(_hpTrack.rectTransform, 6f, HpTop - GlassTop, GlassWidth - 12f, HpHeight);
            _hpDamageTrail = NewImage(_hpTrack.transform, "HpDamageTrail", new Color(1f, .82f, .53f, .96f));
            _hpDamageTrail.raycastTarget = false;
            _hpFill = NewImage(_hpTrack.transform, "HpFill", UITheme.Hp);
            _shieldFill = NewImage(_hpTrack.transform, "ShieldFill", new Color(0.87f, 0.94f, 1f, 0.98f));
            Image sheen = UIBuild.Solid("Sheen", _hpTrack.transform, new Color(1f, 1f, 1f, 0.22f));
            sheen.raycastTarget = false;
            sheen.rectTransform.anchorMin = new Vector2(0f, 0.55f);
            sheen.rectTransform.anchorMax = Vector2.one;
            sheen.rectTransform.offsetMin = Vector2.zero;
            sheen.rectTransform.offsetMax = Vector2.zero;

            // ── 행동 게이지 ──
            _actionTrack = UIBuild.Solid("ActionTrack", glassBase.transform, new Color(0.01f, 0.04f, 0.05f, 0.52f));
            Place(_actionTrack.rectTransform, 6f, ActionTop - GlassTop, GlassWidth - 12f, ActionHeight);
            _actionFill = NewImage(_actionTrack.transform, "ActionFill", new Color(0.77f, 0.84f, 0.89f, 0.94f));

            _toughnessTrack = UIBuild.Solid("ToughnessTrack", glassBase.transform, new Color(.55f, .63f, .72f, .35f));
            Place(_toughnessTrack.rectTransform, 6f, ActionTop - GlassTop + 3f, GlassWidth - 12f, 1.5f);
            _toughnessFill = NewImage(_toughnessTrack.transform, "ToughnessFill", new Color(.91f, .95f, 1f, .98f));
            _toughnessTrack.gameObject.SetActive(false);

            // ── 상태 아이콘 ──
            for (int i = 0; i < MaxDots; i++)
            {
                Image back = NewImage(glassBase.transform, $"StatusBack{i}", DotBacking);
                back.sprite = StatusIcons.Frame(null, false);
                Place(back.rectTransform, 7f + i * DotGap, DotTop - GlassTop, DotSize, DotSize);
                back.enabled = false;
                _dotBacks[i] = back;

                Image rim = NewImage(back.transform, $"StatusRim{i}", new Color(0.90f, 0.98f, 1f, 0.42f));
                rim.sprite = StatusIcons.Frame(null, true);
                UIBuild.Stretch(rim.rectTransform, -0.15f, -0.15f);
                rim.enabled = false;
                _dotRims[i] = rim;

                Image dot = NewImage(back.transform, $"Status{i}", new Color(0.97f, 0.985f, 1f, 1f));
                dot.preserveAspect = true;
                float inset = DotSize * (1f - DotIconRatio) * 0.5f;
                UIBuild.Stretch(dot.rectTransform, inset, inset);
                dot.enabled = false;
                _dots[i] = dot;

                Image arrow = NewImage(back.transform, $"StatusArrow{i}", Color.white);
                arrow.preserveAspect = true;
                arrow.rectTransform.anchorMin = new Vector2(1f, 1f);
                arrow.rectTransform.anchorMax = new Vector2(1f, 1f);
                arrow.rectTransform.pivot = new Vector2(1f, 1f);
                arrow.rectTransform.sizeDelta = new Vector2(DotSize * 0.43f, DotSize * 0.43f);
                arrow.rectTransform.anchoredPosition = new Vector2(DotSize * .18f, DotSize * .18f);
                arrow.enabled = false;
                _dotArrows[i] = arrow;

                Image countBack = NewImage(back.transform, $"StatusCountBack{i}", Color.white);
                countBack.sprite = UIShapes.RoundedRect(3, new Color(.075f,.125f,.20f,.96f), new Color(.75f,.85f,.98f), 1);
                countBack.type = Image.Type.Sliced;
                countBack.rectTransform.anchorMin = new Vector2(1f, 0f);
                countBack.rectTransform.anchorMax = new Vector2(1f, 0f);
                countBack.rectTransform.pivot = new Vector2(1f, 0f);
                countBack.rectTransform.sizeDelta = new Vector2(DotCountSize, DotCountSize);
                countBack.rectTransform.anchoredPosition = new Vector2(3f, -3f);
                countBack.enabled = false;
                _dotCountBacks[i] = countBack;

                Image count = NewImage(countBack.transform, $"StatusCount{i}", Color.white);
                count.preserveAspect = true;
                UIBuild.Stretch(count.rectTransform, 1.25f, 1.25f);
                count.enabled = false;
                _dotCounts[i] = count;
            }
            ApplyGlassHeight(false);
            ApplyHudLod(false, true);

        }

        /// <summary>
        /// 코드로 만든 HUD의 필수 참조가 모두 살아 있는지 확인한다.
        /// <para>
        /// Unity 도메인 리로드는 기존 GameObject와 일부 컴포넌트 참조를 복원하지만, 리로드 사이에
        /// 새로 생긴 배열 칸까지 채워 주지는 않는다. 그래서 <c>_canvas != null</c>만으로 조립 완료를
        /// 판단하면 비어 있는 원소 표식·상태 아이콘 배열을 매 프레임 역참조하게 된다.
        /// </para>
        /// </summary>
        private bool HudIsComplete()
        {
            return _orbCanvas != null && _orbGroup != null && _canvas != null && _group != null &&
                   _bottomHudRoot != null && _actingOutline != null &&
                   _ultRoot != null && _ultRearFill != null && _ultFill != null && _ultFillLight != null &&
                   _ultFillShade != null && _ultRearWave != null && _ultWave != null && _ultOutline != null &&
                   _ultMarkShadow != null && _ultMark != null && _ultGlass != null && _ultReadyGlow != null &&
                   _ultReadyRing != null && _resourceBadge != null && _resourceBadgeDigit != null &&
                   _resourceBadgeText != null && _strongShotText != null && _suryaResourcePlate != null &&
                    _bottomGlass != null && _bottomGlassShadow != null &&
                   _glassTint != null && _hpTrack != null && _hpFill != null && _hpDamageTrail != null && _shieldFill != null &&
                   _actionTrack != null && _actionFill != null &&
                   AllAlive(_dots, MaxDots) && AllAlive(_dotBacks, MaxDots) &&
                   AllAlive(_dotRims, MaxDots) && AllAlive(_dotArrows, MaxDots) &&
                   AllAlive(_dotCountBacks, MaxDots) && AllAlive(_dotCounts, MaxDots) &&
                   AllAlive(_elementBadges, MaxElementBadges);
        }

        private static bool AllAlive(Image[] images, int expectedLength)
        {
            if (images == null || images.Length != expectedLength) return false;
            for (int i = 0; i < images.Length; i++)
            {
                if (images[i] == null) return false;
            }
            return true;
        }

        private bool EnsureHudReady()
        {
            if (HudIsComplete()) return true;
            if (_body == null) return false;
            RebuildHud();
            return HudIsComplete();
        }

        /// <summary>몸체·원화·모션은 보존하고 불완전한 런타임 HUD 구획만 새로 조립한다.</summary>
        private void RebuildHud()
        {
            if (_body == null) return;

            bool compact = _compactHud;
            float pixelScale = _hudPixelScale;
            if (_canvas != null)
            {
                // Destroy는 프레임 끝에 실행되므로 낡은 캔버스가 한 프레임 겹치지 않게 먼저 숨긴다.
                _canvas.gameObject.SetActive(false);
                Destroy(_canvas.gameObject);
            }
            if (_orbCanvas != null)
            {
                _orbCanvas.gameObject.SetActive(false);
                Destroy(_orbCanvas.gameObject);
            }

            ResetHudReferences();
            EnsureResourceLabels();
            BuildHud();
            _hudPixelScale = pixelScale > 0f ? pixelScale : 1f;
            ApplyHudLod(compact, true);
            if (_cardSize > 0f) LayOut(_cardSize);
            ApplySorting();
            ApplyHudVisibility();
        }

        private void ResetHudReferences()
        {
            _orbCanvas = null;
            _orbGroup = null;
            _canvas = null;
            _group = null;
            _bottomHudRoot = null;
            _actingOutline = null;
            _ultRoot = null;
            _ultRearFill = null;
            _ultFill = null;
            _ultFillLight = null;
            _ultFillShade = null;
            _ultRearWave = null;
            _ultWave = null;
            _ultOutline = null;
            _ultMarkShadow = null;
            _ultMark = null;
            _ultGlass = null;
            _ultReadyGlow = null;
            _ultReadyRing = null;
            _resourceBadge = null;
            _resourceBadgeDigit = null;
            _treasureBeads = new Image[8];
            _bottomGlass = null;
            _bottomGlassShadow = null;
            _glassTint = null;
            _actionGateRim = null;
            _hpTrack = null;
            _hpFill = null;
            _hpDamageTrail = null;
            _shieldFill = null;
            _actionTrack = null;
            _actionFill = null;
            _toughnessTrack = null;
            _toughnessFill = null;
            _glassHeightInitialized = false;
            _dots = new Image[MaxDots];
            _dotBacks = new Image[MaxDots];
            _dotRims = new Image[MaxDots];
            _dotArrows = new Image[MaxDots];
            _dotCountBacks = new Image[MaxDots];
            _dotCounts = new Image[MaxDots];
            _elementBadges = new Image[MaxElementBadges];
            _dotStatuses ??= new List<UnitStatus>();
            _dotStackCounts ??= new List<int>();
        }

        /// <summary>칸 크기가 바뀌었을 때(보스 단독 배치 등) 카드 치수를 다시 잡는다.</summary>
        public void Resize(float cardSize)
        {
            if (_body == null || Mathf.Approximately(_cardSize, cardSize)) return;
            _cardSize = cardSize;
            LayOut(cardSize);
            if (_portrait != null) LayOutPortrait();
        }

        private void LayOut(float s)
        {
            _auraGlow.transform.localPosition = new Vector3(0f, -s * 0.405f, 0f);
            _auraGlow.transform.localScale = new Vector3(s * 1.12f, s * 0.2f, 1f);
            _shadow.transform.localPosition = new Vector3(0f, -s * 0.43f, 0f);

            // 이름과 HP를 같은 첫 행에 놓는다. 이름 폭은 48%를 넘기지 않아 5자리 HP와 충돌하지 않는다.
            LayOutNameLabel(s, _compactHud);
            LayOutHpLabel(s, _compactHud);
            LayOutResourceBadgeText(s);
            ApplyBottomHudScale(s);

            var canvasRect = (RectTransform)_canvas.transform;
            canvasRect.localScale = Vector3.one * (s / CanvasWidth);
            canvasRect.localPosition = new Vector3(0f, s * 0.5f, -0.01f);
            var orbCanvasRect = (RectTransform)_orbCanvas.transform;
            orbCanvasRect.localScale = Vector3.one * (s / CanvasWidth);
            AlignPortraitGauge();
        }

        private void LayOutNameLabel(float s, bool compact)
        {
            float hud = BottomHudSize(s);
            float scale = compact ? _hudPixelScale : 1f;
            float y = s * (0.5f - GlassCenterY / CanvasWidth) + hud * (GlassCenterY - (GlassTop + 9f)) / CanvasWidth;
            PlaceLabel(_nameLabel, new Vector2(0f, y), new Vector2(hud*.83f, hud*.14f*scale), hud*.88f*scale);
            _nameLabel.alignment = TextAlignmentOptions.MidlineLeft;
            _nameLabel.enableAutoSizing = true;
            _nameLabel.fontSizeMin = hud*.70f*scale;
            _nameLabel.fontSizeMax = hud*.88f*scale;
            _nameLabel.outlineWidth = 0f;
            _nameLabel.enabled = false;
        }

        private void LayOutHpLabel(float s, bool compact)
        {
            float hud = BottomHudSize(s);
            float scale = compact ? _hudPixelScale : 1f;
            float y = s * (0.5f - GlassCenterY / CanvasWidth) + hud * (GlassCenterY - (GlassTop + 9.5f)) / CanvasWidth;
            PlaceLabel(_hpLabel, new Vector2(hud*.225f,y), new Vector2(hud*.38f,hud*.14f*scale),hud*.76f*scale);
            _hpLabel.enableAutoSizing = true;
            _hpLabel.fontSizeMin = hud*.60f*scale;
            _hpLabel.fontSizeMax = hud*.76f*scale;
            _hpLabel.outlineWidth = 0f;
        }

        private static void PlaceLabel(TextMeshPro label, Vector2 position, Vector2 size, float fontSize)
        {
            var rect = (RectTransform)label.transform;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.localPosition = new Vector3(position.x, position.y, 0f);
            label.fontSize = fontSize;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [Serializable]
        public sealed class ResourceHudDiagnostic
        {
            public int unitId, ammo, maximum, strong;
            public string badgeResourceId;
            public int badgeValue, badgeMaximum;
            public bool combatHud, bodyActive, ammoEnabled, strongEnabled, ammoMeshVisible, strongMeshVisible;
            public string unitName, nameText, ammoText, strongText, font, nameFont, strongFont, sorting;
            public int ammoCharacters, strongCharacters, nameCharacters;
            public float ammoFontSize, strongFontSize, ammoScreenHeight, strongScreenHeight;
        }

        /// <summary>게임 자원과 실제 월드 TMP 메시를 함께 기록하는 검수 전용 관측. 상태를 덮어쓰지 않는다.</summary>
        public ResourceHudDiagnostic VerificationResourceHud(bool forceMesh = false)
        {
            if (forceMesh)
            {
                _nameLabel.ForceMeshUpdate();
                _resourceBadgeText.ForceMeshUpdate();
                _strongShotText.ForceMeshUpdate();
            }
            float Height(TextMeshPro text)
            {
                Bounds bounds = text.GetComponent<MeshRenderer>().bounds;
                Camera camera = Camera.main;
                return camera == null ? 0f : Mathf.Abs(camera.WorldToScreenPoint(bounds.max).y - camera.WorldToScreenPoint(bounds.min).y);
            }
            bool Visible(TextMeshPro text) => text.enabled && text.gameObject.activeInHierarchy &&
                text.textInfo.characterCount > 0 && Height(text) >= 5f;
            return new ResourceHudDiagnostic
            {
                unitId = _unit.ID, unitName = _unit.UnitName, nameText = _nameLabel.text, nameFont = _nameLabel.font?.name, nameCharacters = _nameLabel.textInfo.characterCount,
                badgeResourceId = BadgeResourceId(_unit),
                badgeValue = _unit.ID == 65 ? _unit.ManaCurr : _unit.GetCombatResource(BadgeResourceId(_unit)),
                badgeMaximum = _unit.ID == 65 ? 8 : _unit.GetCombatResourceMaximum(BadgeResourceId(_unit)),
                ammo = _unit.GetCombatResource(Codes.Passive.SuryaBeforeSunset.BulletResourceId),
                maximum = _unit.GetCombatResourceMaximum(Codes.Passive.SuryaBeforeSunset.BulletResourceId),
                strong = _unit.GetCombatResource(Codes.Passive.SuryaBeforeSunset.EmpoweredResourceId),
                combatHud = _combatHud, bodyActive = _body.gameObject.activeInHierarchy,
                ammoEnabled = _resourceBadgeText.enabled, strongEnabled = _strongShotText.enabled,
                ammoMeshVisible = Visible(_resourceBadgeText), strongMeshVisible = Visible(_strongShotText),
                ammoText = _resourceBadgeText.text, strongText = _strongShotText.text,
                ammoCharacters = _resourceBadgeText.textInfo.characterCount, strongCharacters = _strongShotText.textInfo.characterCount,
                ammoFontSize = _resourceBadgeText.fontSize, strongFontSize = _strongShotText.fontSize,
                ammoScreenHeight = Height(_resourceBadgeText), strongScreenHeight = Height(_strongShotText),
                font = _resourceBadgeText.font?.name, strongFont = _strongShotText.font?.name,
                sorting = _resourceBadgeText.GetComponent<MeshRenderer>().sortingLayerName + ":" + _resourceBadgeText.GetComponent<MeshRenderer>().sortingOrder,
            };
        }

        /// <summary>같은 실제 자원의 기존 위치와 수정 위치를 비교하는 검수 전용. 일반 렌더는 수정 위치를 따른다.</summary>
        public void VerificationLegacyResourcePlacement(bool legacy)
        {
            LayOutResourceBadgeText(_cardSize);
            if (!legacy) return;
            float s = _cardSize;
            PlaceLabel(_resourceBadgeText, new Vector2(s * 0.25f, s * 0.439f), new Vector2(s * 0.30f, s * 0.075f), s * 0.43f);
            PlaceLabel(_strongShotText, new Vector2(s * 0.34f, s * 0.35f), new Vector2(s * 0.22f, s * 0.07f), s * 0.20f);
            _suryaResourcePlate.enabled = false;
        }
#endif

        private void LayOutResourceBadgeText(float s)
        {
            if (_resourceBadgeText == null) return;
            float hud=BottomHudSize(s), scale=_compactHud ? _hudPixelScale : 1f;
            float y=s*(.5f-GlassCenterY/CanvasWidth)+hud*(GlassCenterY-(GlassTop+9.5f))/CanvasWidth;
            PlaceLabel(_resourceBadgeText,new Vector2(-hud*.225f,y),new Vector2(hud*.38f,hud*.14f*scale),hud*.75f*scale);
            _resourceBadgeText.alignment=TextAlignmentOptions.MidlineLeft;
            _resourceBadgeText.enableAutoSizing=true;
            _resourceBadgeText.fontSizeMin=hud*.60f*scale;
            _resourceBadgeText.fontSizeMax=hud*.75f*scale;
            _resourceBadgeText.outlineWidth=0f;
        }

        private static float BottomHudSize(float cardSize)
            => Mathf.Min(cardSize, global::Cell.CellSize * 0.98f);

        private void ApplyBottomHudScale(float cardSize)
        {
            if (_bottomHudRoot == null || cardSize <= 0f) return;
            float scale = BottomHudSize(cardSize) / cardSize;
            _bottomHudRoot.localScale = Vector3.one * scale;
            // 축소 중심을 패널 정중앙에 고정해 큰 카드에서도 정보판이 슬롯 가운데에 남는다.
            _bottomHudRoot.anchoredPosition = new Vector2(
                (1f - scale) * CanvasWidth * 0.5f,
                -(1f - scale) * GlassCenterY);
        }

        /// <summary>앞줄이 뒷줄을 가리도록 정렬 순서를 맞춘다. 한 줄에 10칸을 쓴다.</summary>
        public void ApplyDepth(int order, int sortingLayerId)
        {
            _baseOrder = order;
            _layerId = sortingLayerId;
            ApplySorting();
        }

        private void ApplySorting()
        {
            if (_body == null) return;
            int o = _baseOrder + _sortBoost;
            if (IsStage && _stageHudActive)
            {
                ApplyStageHudSorting(o);
                return;
            }

            SetOrder(_shadow, o);
            SetOrder(_auraGlow, o);
            SetOrder(_portrait, o + 3);
            _stageFigure?.ApplyDepth(o, _layerId);

            // 큰 초월기 원은 원화 뒤, 체력·상태 정보는 앞에 놓는다.
            int hudLayer = SortingLayer.NameToID("CombatHud");
            if (hudLayer == 0) hudLayer = _layerId;
            _orbCanvas.sortingLayerID = _layerId;
            _orbCanvas.sortingOrder = o + 2;
            // 날아드는 원화는 정지한 정보판보다 앞이다. 복귀 시 원래 원화 레이어로 되돌린다.
            if (_portrait != null && _sortBoost > 0) _portrait.sortingLayerID = hudLayer;
            _canvas.sortingLayerID = hudLayer;
            _canvas.sortingOrder = o + 6;
            var nameRenderer = _nameLabel.GetComponent<MeshRenderer>();
            nameRenderer.sortingLayerID = hudLayer;
            nameRenderer.sortingOrder = o + 7;
            var hpRenderer = _hpLabel.GetComponent<MeshRenderer>();
            hpRenderer.sortingLayerID = hudLayer;
            hpRenderer.sortingOrder = o + 8;
            var resourceRenderer = _resourceBadgeText.GetComponent<MeshRenderer>();
            resourceRenderer.sortingLayerID = hudLayer;
            resourceRenderer.sortingOrder = o + 9;
            if (_strongShotText != null) { SetOrder(_strongShotText.GetComponent<MeshRenderer>(), o + 10); _strongShotText.GetComponent<MeshRenderer>().sortingLayerID = hudLayer; }
            SetOrder(_suryaResourcePlate, o + 8);
        }

        private void SetOrder(Renderer renderer, int order)
        {
            if (renderer == null) return;
            renderer.sortingLayerID = _layerId;
            renderer.sortingOrder = order;
        }

        // ══════════════════════════════════════════════════════
        // 초상화
        // ══════════════════════════════════════════════════════

        /// <summary>
        /// 칸의 초상화 렌더러를 카드 몸체 아래로 옮겨 받는다. 몸체가 날아가면 원화도 함께 간다.
        /// </summary>
        public void BindPortrait(SpriteRenderer portrait)
        {
            _portrait = portrait;
            if (_portrait == null) return;
            _portrait.transform.SetParent(_body, false);
            _portrait.maskInteraction = SpriteMaskInteraction.None;
            ApplyPortraitBottomFade();
            ApplySorting();
            LayOutPortrait();
        }

        /// <summary>
        /// 원화를 카드 한 변(× <see cref="PortraitFit"/>) 안에 <b>통째로 넣어</b> 가운데 세운다.
        /// 세로뿐 아니라 가로도 제한해야 넓은 그림이 옆 칸을 침범하지 않는다.
        /// </summary>
        public void LayOutPortrait()
        {
            if (_portrait == null) return;
            if (IsStage)
            {
                if (!_stagePortraitHidden) _cardPortraitEnabled = _portrait.enabled;
                _stagePortraitHidden = true;
                _portrait.enabled = false;
                Sprite stageSource = _portrait.sprite;
                if (stageSource != null)
                {
                    if (PortraitSources.TryGetValue(stageSource, out Sprite original) && original != null) stageSource = original;
                    // 카드 렌더러는 흉상이다. SD는 같은 캐릭터의 전신 스탠딩 원본을 사용한다.
                    stageSource = Helpers.SpriteResource.LoadStanding(stageSource.name.Replace("_PORTRAIT", "_STANDING")) ?? stageSource;
                    if (_stageFigure == null)
                    {
                        var figure = new GameObject("StageFigure");
                        figure.transform.SetParent(_body, false);
                        _stageFigure = figure.AddComponent<StageFigure>();
                    }
                    _stageFigure.Configure(stageSource, _unit, transform);
                    _stageFigure.ApplyDepth(_baseOrder + _sortBoost, _layerId);
                    ConfigureStageHud();
                }
                return;
            }
            _stageFigure?.SetVisible(false);
            if (_stagePortraitHidden) _portrait.enabled = _cardPortraitEnabled;
            _stagePortraitHidden = false;
            ApplyPortraitBottomFade();
            Sprite sprite = _portrait.sprite;
            if (sprite == null)
            {
                _portrait.transform.localScale = Vector3.one;
                _portrait.transform.localPosition = Vector3.zero;
                return;
            }

            Vector3 size = sprite.bounds.size;
            Vector3 center = sprite.bounds.center;
            if (PortraitSources.TryGetValue(sprite, out Sprite source) && source != null)
            {
                Rect content = source.textureRect;
                size = new Vector3(content.width / source.pixelsPerUnit,
                    content.height / source.pixelsPerUnit, 0f);
                center = new Vector3(
                    (content.center.x - source.rect.xMin - source.pivot.x) / source.pixelsPerUnit,
                    (content.center.y - source.rect.yMin - source.pivot.y) / source.pixelsPerUnit,
                    0f);
            }
            if (size.x <= 0.0001f || size.y <= 0.0001f) return;
            // 심연의 공포의 넓은 결정·촉수만 카드 폭과 자기 원형 HUD 안쪽으로 피팅한다.
            bool abyssHorror = _unit?.ID == 12071;
            float fit = abyssHorror
                ? Mathf.Min(_cardSize * .85f, BottomHudSize(_cardSize) * GlassWidth / CanvasWidth * .99f)
                : _cardSize * PortraitFit;
            float scale = Mathf.Min(fit / size.x, fit / size.y);
            center *= scale;
            _portrait.transform.localScale = new Vector3(scale, scale, 1f);
            // 머리 장식이 큰 원화는 몸통이 HP판 아래에 묻히지 않도록 등록된 여백만큼 세운다.
            // 원화 자체·크기·카드/HUD·전투 좌표는 그대로이며, 반복 레이아웃에도 누적하지 않는다.
            float lift=Mathf.Clamp(VfxDefinitionCatalog.PortraitContact(sprite.name)?.presentationLiftInCards??0f,0f,.25f);
            float portraitY = -center.y + lift * _cardSize;
            if (abyssHorror)
            {
                float panelTop = _cardSize * (.5f - GlassCenterY / CanvasWidth) +
                    BottomHudSize(_cardSize) * (GlassCenterY - GlassTop) / CanvasWidth;
                portraitY = panelTop - .13f * _cardSize - center.y + size.y * scale * .5f;
            }
            _portrait.transform.localPosition = new Vector3(-center.x - (abyssHorror ? .008f * _cardSize : 0f), portraitY, 0f);
            AlignPortraitGauge();
        }

        internal float CardNoticeTopScreenY(Camera camera)
        {
            var corners = new Vector3[4];
            _ultRoot.GetWorldCorners(corners);
            return camera.WorldToScreenPoint(corners[2]).y;
        }

        private void AlignPortraitGauge()
        {
            if(_orbCanvas==null)return;
            float lift=Mathf.Clamp(VfxDefinitionCatalog.PortraitContact(_portrait?.sprite?.name)?.presentationLiftInCards??0f,0f,.25f);
            ((RectTransform)_orbCanvas.transform).localPosition=new Vector3(0f,_cardSize*(.5f+lift),-.005f);
        }

        /// <summary>
        /// 원본 텍스처는 읽기 금지로 임포트되어 있다. GPU 임시 표면을 거쳐 현재 스프라이트 영역만
        /// 한 번 읽고, 흰 매트가 밴 반투명 RGB와 잘린 밑변·모서리를 정리한 사본을 캐시한다.
        /// 이후 배치 이동이나 크기 변경은 같은 사본을 쓴다.
        /// </summary>
        private void ApplyPortraitBottomFade()
        {
            if (_portrait == null || _portrait.sprite == null) return;

            _portrait.sprite = PortraitWithBottomFade(_portrait.sprite);
        }

        internal static Sprite PortraitWithBottomFade(Sprite portrait)
        {
            if (portrait == null) return null;
            Sprite source = PortraitSources.TryGetValue(portrait, out Sprite original) ? original : portrait;
            if (FadedPortraits.TryGetValue(source, out Sprite cached) && cached != null)
            {
                return cached;
            }

            Sprite faded = CreateBottomFadedSprite(source);
            if (faded == null || faded == source) return source;
            FadedPortraits[source] = faded;
            PortraitSources[faded] = source;
            return faded;
        }

        private static Sprite CreateBottomFadedSprite(Sprite source)
        {
            if (source == null || source.texture == null || source.packed) return source;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            long startedAt = System.Diagnostics.Stopwatch.GetTimestamp();
#endif

            Rect spriteRect = source.rect;
            Rect contentRect = source.textureRect;
            int width = Mathf.RoundToInt(spriteRect.width);
            int height = Mathf.RoundToInt(spriteRect.height);
            if (width <= 1 || height <= 1) return source;

            RenderTexture previous = RenderTexture.active;
            RenderTexture temporary = RenderTexture.GetTemporary(
                source.texture.width, source.texture.height, 0, RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Default);
            Texture2D copy = null;
            try
            {
                Graphics.Blit(source.texture, temporary);
                RenderTexture.active = temporary;
                copy = new Texture2D(width, height, TextureFormat.RGBA32, true)
                {
                    filterMode = FilterMode.Trilinear,
                    mipMapBias = PortraitMipBias,
                    wrapMode = TextureWrapMode.Clamp,
                    name = $"{source.name}_HudFade",
                    hideFlags = HideFlags.HideAndDontSave,
                };
                // textureRect는 Tight 메시의 불투명 경계라 그 자체를 FullRect로 만들면 네 변의 픽셀이
                // Clamp되어 사각선이 된다. 원본 rect의 투명 여백까지 읽고 배치는 contentRect 기준으로 맞춘다.
                copy.ReadPixels(spriteRect, 0, 0, false);

                Color32[] pixels = copy.GetPixels32();
                ClearTransparentCompressionNoise(pixels);
                FindOpaqueBounds(pixels, width, height,
                    out int opaqueMinX, out int opaqueMinY, out int opaqueMaxX, out int opaqueMaxY);
                DetectHardEdgeCuts(pixels, width, height,
                    opaqueMinX, opaqueMinY, opaqueMaxX, opaqueMaxY,
                    out bool fadeLeft, out bool fadeRight, out bool fadeBottom);
                BleedOpaqueColorsIntoFringe(pixels, width, height);
                SoftenPortraitAlphaEdge(pixels, width, height);

                float contentBottom = contentRect.yMin - spriteRect.yMin;
                float clearPixels = contentRect.height * PortraitClearFraction;
                float fadePixels = Mathf.Max(1f, contentRect.height * PortraitFadeFraction - clearPixels);
                float sideFadePixels = Mathf.Max(1f,
                    (opaqueMaxX - opaqueMinX + 1) * PortraitSideFadeFraction);
                float bottomFadePixels = Mathf.Max(1f,
                    (opaqueMaxY - opaqueMinY + 1) * PortraitSideFadeFraction);
                for (int y = 0; y < height; y++)
                {
                    float rawFadeProgress = (y - contentBottom - clearPixels) / fadePixels;
                    float fadeProgress = Mathf.Clamp01(rawFadeProgress);
                    float alpha = Mathf.SmoothStep(0f, 1f, fadeProgress);
                    int row = y * width;
                    for (int x = 0; x < width; x++)
                    {
                        int index = row + x;
                        Color32 pixel = pixels[index];
                        float edgeAlpha = 1f;
                        if (fadeLeft)
                            edgeAlpha = Mathf.Min(edgeAlpha, Mathf.SmoothStep(0f, 1f,
                                (x - opaqueMinX) / sideFadePixels));
                        if (fadeRight)
                            edgeAlpha = Mathf.Min(edgeAlpha, Mathf.SmoothStep(0f, 1f,
                                (opaqueMaxX - x) / sideFadePixels));
                        if (fadeBottom)
                            edgeAlpha = Mathf.Min(edgeAlpha, Mathf.SmoothStep(0f, 1f,
                                (y - opaqueMinY) / bottomFadePixels));

                        pixel.a = (byte)Mathf.RoundToInt(pixel.a * alpha * edgeAlpha);
                        pixels[index] = pixel;
                    }
                }
                copy.SetPixels32(pixels);
                copy.Apply(true, true);

                Vector2 pivot = new(
                    source.pivot.x / Mathf.Max(1f, source.rect.width),
                    source.pivot.y / Mathf.Max(1f, source.rect.height));
                Sprite faded = Sprite.Create(copy, new Rect(0f, 0f, width, height), pivot,
                    source.pixelsPerUnit, 0, SpriteMeshType.FullRect, source.border);
                faded.name = $"{source.name}_HudFade";
                faded.hideFlags = HideFlags.HideAndDontSave;
                PortraitContactRows[faded]=BuildPortraitContactRows(pixels,width,height,source.pivot,source.pixelsPerUnit);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                double elapsedMs = (System.Diagnostics.Stopwatch.GetTimestamp() - startedAt)
                    * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                Debug.Log($"[UnitCardView] 원화 가장자리 사본 생성: {source.name}, " +
                    $"{elapsedMs:0.00} ms, 좌/우/하단 페이드=" +
                    $"{(fadeLeft ? "적용" : "생략")}/{(fadeRight ? "적용" : "생략")}/" +
                    $"{(fadeBottom ? "적용" : "생략")}");
#endif
                return faded;
            }
            catch (Exception exception)
            {
                if (copy != null) Destroy(copy);
                Debug.LogWarning($"[UnitCardView] 원화 하단 페이드 사본 생성 실패: {source.name} ({exception.Message})");
                return source;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(temporary);
            }
        }

        private static Vector3[] BuildPortraitContactRows(Color32[] pixels,int width,int height,Vector2 pivot,float ppu)
        {
            var rows=new List<Vector3>(64);
            for(int sample=0;sample<64;sample++)
            {
                int y=Mathf.Min(height-1,Mathf.FloorToInt((sample+.5f)*height/64f));
                int start=-1,bestStart=0,bestLength=0;
                for(int x=0;x<=width;x++)
                {
                    bool opaque=x<width&&pixels[y*width+x].a>=128;
                    if(opaque&&start<0)start=x;
                    if(opaque||start<0)continue;
                    if(x-start>bestLength){bestStart=start;bestLength=x-start;}
                    start=-1;
                }
                if(bestLength<Mathf.Max(3,width/40))continue;
                rows.Add(new Vector3((bestStart+.5f-pivot.x)/ppu,(y+.5f-pivot.y)/ppu,
                    (bestStart+bestLength-.5f-pivot.x)/ppu));
            }
            return rows.ToArray();
        }

        private static void FindOpaqueBounds(Color32[] pixels, int width, int height,
            out int minX, out int minY, out int maxX, out int maxY)
        {
            minX = width;
            minY = height;
            maxX = -1;
            maxY = -1;
            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                for (int x = 0; x < width; x++)
                {
                    if (pixels[row + x].a <= PortraitOpaqueThreshold) continue;
                    minX = Mathf.Min(minX, x);
                    minY = Mathf.Min(minY, y);
                    maxX = Mathf.Max(maxX, x);
                    maxY = Mathf.Max(maxY, y);
                }
            }

            if (maxX >= minX && maxY >= minY) return;
            minX = minY = 0;
            maxX = Mathf.Max(0, width - 1);
            maxY = Mathf.Max(0, height - 1);
        }

        /// <summary>
        /// 임포트 압축 뒤 투명 면에 생긴 1~16/255 알파는 원화 전체 사각형과 점선을 만든다.
        /// 원본의 실질적인 커버리지가 아닌 값만 먼저 0으로 정리하고 외곽 안티앨리어싱은 아래에서 다시 만든다.
        /// </summary>
        private static void ClearTransparentCompressionNoise(Color32[] pixels)
        {
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a > PortraitOpaqueThreshold) continue;
                Color32 pixel = pixels[i];
                pixel.a = 0;
                pixels[i] = pixel;
            }
        }

        private static void DetectHardEdgeCuts(Color32[] pixels, int width, int height,
            int minX, int minY, int maxX, int maxY,
            out bool left, out bool right, out bool bottom)
        {
            int contentHeight = maxY - minY + 1;
            int contentWidth = maxX - minX + 1;
            int requiredVerticalRun = Mathf.Max(24,
                Mathf.CeilToInt(contentHeight * PortraitSideRunFraction));
            int requiredHorizontalRun = Mathf.Max(24,
                Mathf.CeilToInt(contentWidth * PortraitSideRunFraction));

            // 하단 모서리에만 한정하면 날개·창·옷자락의 위쪽 절단면은 그대로 남는다.
            // 어느 높이에서든 연속 접촉 길이만 보되, 짧은 발·꼬리는 기존 최소 길이로 보전한다.
            left = LongestVerticalEdgeRun(pixels, width, height, minX, 1) >= requiredVerticalRun;
            right = LongestVerticalEdgeRun(pixels, width, height, maxX, -1) >= requiredVerticalRun;
            bottom = LongestHorizontalEdgeRun(pixels, width, height, minY, 1) >= requiredHorizontalRun;
        }

        private static int LongestVerticalEdgeRun(Color32[] pixels, int width, int height,
            int edgeX, int direction)
        {
            const int edgeBand = 5;
            int longest = 0;
            int current = 0;
            for (int y = 0; y < height; y++)
            {
                bool touches = false;
                for (int offset = 0; offset < edgeBand; offset++)
                {
                    int x = edgeX + offset * direction;
                    if (x < 0 || x >= width) continue;
                    if (pixels[y * width + x].a <= PortraitOpaqueThreshold) continue;
                    touches = true;
                    break;
                }

                current = touches ? current + 1 : 0;
                longest = Mathf.Max(longest, current);
            }

            return longest;
        }

        private static int LongestHorizontalEdgeRun(Color32[] pixels, int width, int height,
            int edgeY, int direction)
        {
            const int edgeBand = 5;
            int longest = 0;
            int current = 0;
            for (int x = 0; x < width; x++)
            {
                bool touches = false;
                for (int offset = 0; offset < edgeBand; offset++)
                {
                    int y = edgeY + offset * direction;
                    if (y < 0 || y >= height) continue;
                    if (pixels[y * width + x].a <= PortraitOpaqueThreshold) continue;
                    touches = true;
                    break;
                }

                current = touches ? current + 1 : 0;
                longest = Mathf.Max(longest, current);
            }

            return longest;
        }

        /// <summary>
        /// 흰 배경에서 뽑힌 원화의 반투명 RGB를 가장 가까운 안쪽 불투명색으로 바꾼다.
        /// 불투명 코어와 알파 커버리지는 그대로 두고 RGB만 안쪽 색으로 바꿔 흰 선을 줄인다.
        /// </summary>
        private static void BleedOpaqueColorsIntoFringe(Color32[] pixels, int width, int height)
        {
            Color32[] source = (Color32[])pixels.Clone();
            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                for (int x = 0; x < width; x++)
                {
                    int index = row + x;
                    Color32 fringe = source[index];
                    if (fringe.a == 0) continue;

                    if (fringe.a < PortraitBleedThreshold)
                    {
                        int bestDistance = int.MaxValue;
                        int bestAlpha = -1;
                        Color32 best = fringe;
                        int minProbeY = Mathf.Max(0, y - PortraitBleedRadius);
                        int maxProbeY = Mathf.Min(height - 1, y + PortraitBleedRadius);
                        int minProbeX = Mathf.Max(0, x - PortraitBleedRadius);
                        int maxProbeX = Mathf.Min(width - 1, x + PortraitBleedRadius);
                        for (int probeY = minProbeY; probeY <= maxProbeY; probeY++)
                        {
                            int probeRow = probeY * width;
                            for (int probeX = minProbeX; probeX <= maxProbeX; probeX++)
                            {
                                Color32 candidate = source[probeRow + probeX];
                                if (candidate.a < PortraitBleedThreshold) continue;
                                int distance = Mathf.Abs(probeX - x) + Mathf.Abs(probeY - y);
                                if (distance > bestDistance ||
                                    (distance == bestDistance && candidate.a <= bestAlpha)) continue;
                                bestDistance = distance;
                                bestAlpha = candidate.a;
                                best = candidate;
                            }
                        }

                        if (bestAlpha >= 0)
                        {
                            fringe.r = best.r;
                            fringe.g = best.g;
                            fringe.b = best.b;
                        }
                    }
                    pixels[index] = fringe;
                }
            }
        }

        /// <summary>원본 경계를 반 픽셀만 부드럽게 해 밉 단계에서도 얇은 선이 끊기지 않게 한다.</summary>
        private static void SoftenPortraitAlphaEdge(Color32[] pixels, int width, int height)
        {
            const float softness = 0.42f;
            Color32[] source = (Color32[])pixels.Clone();
            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                for (int x = 0; x < width; x++)
                {
                    int index = row + x;
                    Color32 pixel = source[index];
                    if (pixel.a == 0) continue;

                    byte neighborMin = pixel.a;
                    for (int oy = -1; oy <= 1; oy++)
                    {
                        int py = y + oy;
                        if (py < 0 || py >= height) continue;
                        int probeRow = py * width;
                        for (int ox = -1; ox <= 1; ox++)
                        {
                            int px = x + ox;
                            if ((ox == 0 && oy == 0) || px < 0 || px >= width) continue;
                            neighborMin = Math.Min(neighborMin, source[probeRow + px].a);
                        }
                    }

                    if (neighborMin >= pixel.a) continue;
                    Color32 softened = pixels[index];
                    softened.a = (byte)Mathf.RoundToInt(Mathf.Lerp(pixel.a, neighborMin, softness));
                    pixels[index] = softened;
                }
            }
        }


        /// <summary>초상화 배율이 바뀌었을 때 — 예전 호출부 호환용.</summary>
        public void RefreshPortraitBase() => LayOutPortrait();

        public Sprite PortraitSprite => _portrait != null ? _portrait.sprite : null;
        internal SpriteRenderer PortraitRenderer => StageProxy != null ? StageProxy.Lower : _portrait;
        internal Transform Body => _body;
        internal float CardSize => _cardSize;
        internal int LayerId => _layerId;

        /// <summary>
        /// 사망 직후 칸이 비워져도 원화와 두 HUD 캔버스를 같은 박자로 지울 수 있도록 몸체 전체를 뜬다.
        /// 직전 <see cref="Tick"/>이 체력 0 카드를 낮춘 알파만 되돌리고, 실제 뷰의 생명주기에는 손대지 않는다.
        /// </summary>
        internal GameObject CreateDeathSnapshot(out SpriteRenderer portrait, bool actualDeath = false)
        {
            portrait=null;
            if (_body == null || !_body.gameObject.activeInHierarchy) return null;
            if (StageProxy != null)
            {
                // 실제 퇴장 사본을 뜨기 직전이다. 강인도 격파는 이 경로로 오지 않는다.
                if (actualDeath) StageProxy.Frames?.ObserveDeath();
                var stage = new GameObject($"DeathSnapshot_{_unit?.UnitName}");
                portrait = StageProxy.CopySlices(stage.transform, "Stage", Color.white, LayerId,
                    VfxSpace.OverlaySortingOrder - 280)[0];
                return stage;
            }

            GameObject snapshot = Instantiate(_body.gameObject);
            snapshot.name = $"DeathSnapshot_{(_unit != null ? _unit.UnitName : name)}";
            Transform snapshotTransform = snapshot.transform;
            snapshotTransform.position = _body.position;
            snapshotTransform.rotation = _body.rotation;
            snapshotTransform.localScale = _body.lossyScale;

            foreach (CanvasGroup group in snapshot.GetComponentsInChildren<CanvasGroup>(true))
                group.alpha = Mathf.Clamp01(group.alpha / InactiveAlpha);

            SpriteRenderer[] originals=_body.GetComponentsInChildren<SpriteRenderer>(true);
            SpriteRenderer[] copies=snapshot.GetComponentsInChildren<SpriteRenderer>(true);
            int portraitIndex=Array.IndexOf(originals,_portrait);
            if(portraitIndex>=0&&portraitIndex<copies.Length)portrait=copies[portraitIndex];
            foreach (SpriteRenderer renderer in copies)
            {
                // 현행 프리팹의 이름은 Sprite다. 이름 대신 실제 원화 렌더러의 복제본을 추적한다.
                if (!ReferenceEquals(renderer,portrait)) continue;
                Color color = renderer.color;
                color.a = Mathf.Clamp01(color.a / InactiveAlpha);
                renderer.color = color;
            }

            foreach (TMP_Text label in snapshot.GetComponentsInChildren<TMP_Text>(true))
            {
                if (label is TextMeshProUGUI) continue;
                Color color = label.color;
                color.a = Mathf.Clamp01(color.a / InactiveAlpha);
                label.color = color;
            }

            return snapshot;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>하네스가 카드 하위 렌더러를 하나씩 격리할 때만 쓰는 개발 전용 스위치.</summary>
        public void SetVerificationHiddenLayers(IEnumerable<string> layerNames)
        {
            var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (layerNames != null)
            {
                foreach (string layer in layerNames)
                    if (!string.IsNullOrWhiteSpace(layer)) hidden.Add(layer.Trim());
            }

            bool IsHidden(params string[] aliases)
            {
                foreach (string alias in aliases)
                    if (hidden.Contains(alias)) return true;
                return false;
            }

            ApplyHudVisibility();
            if (_portrait != null)
                _portrait.gameObject.SetActive(!IsHidden("portrait", "portrait_copy", "art", "art_copy"));
            if (_shadow != null) _shadow.enabled = !IsHidden("shadow", "ground_shadow");
            if (_auraGlow != null) _auraGlow.enabled = !IsHidden("aura", "foot_marker");
            if (_orbCanvas != null) _orbCanvas.gameObject.SetActive(!IsStage && !IsHidden("orb"));
            bool panelHidden = IsHidden("panel", "bottom_panel");
            if (_bottomGlass != null) _bottomGlass.SetActive(_combatHud && !panelHidden);
            if (_bottomGlassShadow != null) _bottomGlassShadow.SetActive(_combatHud && !panelHidden);
        }

        /// <summary>임포트 원본과 화면에 그리는 런타임 사본을 PNG·알파 통계로 함께 남긴다.</summary>
        public void DumpVerificationPortraitCopies(string directory, string label)
        {
            if (_portrait?.sprite == null || string.IsNullOrWhiteSpace(directory)) return;
            Directory.CreateDirectory(directory);

            Sprite runtime = _portrait.sprite;
            Sprite source = PortraitSources.TryGetValue(runtime, out Sprite original) && original != null
                ? original
                : runtime;
            string stem = SafeDiagnosticName(label);
            DumpVerificationSprite(source, directory, stem + "_source");
            if (runtime != source)
                DumpVerificationSprite(runtime, directory, stem + "_runtime");

            Camera camera = Camera.main;
            if (camera == null) return;
            Bounds bounds = _portrait.bounds;
            Vector3 min = camera.WorldToScreenPoint(bounds.min);
            Vector3 max = camera.WorldToScreenPoint(bounds.max);
            float screenWidth = Mathf.Abs(max.x - min.x);
            float screenHeight = Mathf.Abs(max.y - min.y);
            var display = new PortraitDisplayReport
            {
                sourceSprite = source.name,
                sourceWidth = Mathf.RoundToInt(source.rect.width),
                sourceHeight = Mathf.RoundToInt(source.rect.height),
                runtimeWidth = runtime.texture.width,
                runtimeHeight = runtime.texture.height,
                runtimeMipCount = runtime.texture.mipmapCount,
                screenWidth = screenWidth,
                screenHeight = screenHeight,
                sourcePixelsPerScreenPixelX = source.rect.width / Mathf.Max(1f, screenWidth),
                sourcePixelsPerScreenPixelY = source.rect.height / Mathf.Max(1f, screenHeight),
                filterMode = runtime.texture.filterMode.ToString(),
                mipMapBias = runtime.texture.mipMapBias,
            };
            File.WriteAllText(Path.Combine(directory, stem + "_display.json"),
                JsonUtility.ToJson(display, true));
        }

        [Serializable]
        private sealed class PortraitAlphaReport
        {
            public string sprite;
            public int width;
            public int height;
            public int alphaMin;
            public int alphaMax;
            public int transparent;
            public int low1To16;
            public int low17To32;
            public int low33To48;
            public int partial;
            public int opaque;
            public int isolatedLowAlpha;
            public int lowMinX = -1;
            public int lowMinY = -1;
            public int lowMaxX = -1;
            public int lowMaxY = -1;
        }

        [Serializable]
        private sealed class PortraitDisplayReport
        {
            public string sourceSprite;
            public int sourceWidth;
            public int sourceHeight;
            public int runtimeWidth;
            public int runtimeHeight;
            public int runtimeMipCount;
            public float screenWidth;
            public float screenHeight;
            public float sourcePixelsPerScreenPixelX;
            public float sourcePixelsPerScreenPixelY;
            public string filterMode;
            public float mipMapBias;
        }

        private static void DumpVerificationSprite(Sprite sprite, string directory, string stem)
        {
            Texture2D texture = ReadSpritePixels(sprite);
            if (texture == null) return;
            try
            {
                File.WriteAllBytes(Path.Combine(directory, stem + ".png"), texture.EncodeToPNG());
                PortraitAlphaReport report = BuildAlphaReport(sprite.name, texture.GetPixels32(),
                    texture.width, texture.height);
                File.WriteAllText(Path.Combine(directory, stem + "_alpha.json"),
                    JsonUtility.ToJson(report, true));
            }
            finally
            {
                Destroy(texture);
            }
        }

        private static Texture2D ReadSpritePixels(Sprite sprite)
        {
            if (sprite == null || sprite.texture == null || sprite.packed) return null;
            int width = Mathf.RoundToInt(sprite.rect.width);
            int height = Mathf.RoundToInt(sprite.rect.height);
            if (width <= 0 || height <= 0) return null;

            RenderTexture previous = RenderTexture.active;
            RenderTexture temporary = RenderTexture.GetTemporary(sprite.texture.width, sprite.texture.height, 0,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default);
            try
            {
                Graphics.Blit(sprite.texture, temporary);
                RenderTexture.active = temporary;
                var copy = new Texture2D(width, height, TextureFormat.RGBA32, false);
                copy.ReadPixels(sprite.rect, 0, 0, false);
                copy.Apply(false, false);
                return copy;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(temporary);
            }
        }

        private static PortraitAlphaReport BuildAlphaReport(string spriteName, Color32[] pixels,
            int width, int height)
        {
            var report = new PortraitAlphaReport
            {
                sprite = spriteName,
                width = width,
                height = height,
                alphaMin = 255,
                alphaMax = 0,
            };

            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                for (int x = 0; x < width; x++)
                {
                    byte alpha = pixels[row + x].a;
                    report.alphaMin = Mathf.Min(report.alphaMin, alpha);
                    report.alphaMax = Mathf.Max(report.alphaMax, alpha);
                    if (alpha == 0) report.transparent++;
                    else if (alpha <= 16) report.low1To16++;
                    else if (alpha <= 32) report.low17To32++;
                    else if (alpha <= PortraitDiagnosticLowAlphaThreshold) report.low33To48++;
                    else if (alpha < 255) report.partial++;
                    else report.opaque++;

                    if (alpha == 0 || alpha > PortraitDiagnosticLowAlphaThreshold) continue;
                    if (report.lowMinX < 0)
                    {
                        report.lowMinX = report.lowMaxX = x;
                        report.lowMinY = report.lowMaxY = y;
                    }
                    else
                    {
                        report.lowMinX = Mathf.Min(report.lowMinX, x);
                        report.lowMinY = Mathf.Min(report.lowMinY, y);
                        report.lowMaxX = Mathf.Max(report.lowMaxX, x);
                        report.lowMaxY = Mathf.Max(report.lowMaxY, y);
                    }

                    bool nearCore = false;
                    for (int py = Mathf.Max(0, y - PortraitDiagnosticCoreRadius);
                         py <= Mathf.Min(height - 1, y + PortraitDiagnosticCoreRadius) && !nearCore; py++)
                    {
                        int probeRow = py * width;
                        for (int px = Mathf.Max(0, x - PortraitDiagnosticCoreRadius);
                             px <= Mathf.Min(width - 1, x + PortraitDiagnosticCoreRadius); px++)
                        {
                            if (pixels[probeRow + px].a <= PortraitDiagnosticLowAlphaThreshold) continue;
                            nearCore = true;
                            break;
                        }
                    }
                    if (!nearCore) report.isolatedLowAlpha++;
                }
            }
            return report;
        }

        private static string SafeDiagnosticName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "portrait";
            foreach (char invalid in Path.GetInvalidFileNameChars()) value = value.Replace(invalid, '_');
            return value.Replace(' ', '_');
        }
#endif

        // ══════════════════════════════════════════════════════
        // 연결
        // ══════════════════════════════════════════════════════

        public void Bind(Unit unit, bool combatHud)
        {
            _formattedResourceBadge = null;
            if (!EnsureHudReady()) return;
            if (_stageHudActive && !ReferenceEquals(_unit, unit)) StageBattleHud.Current?.Freeze(_unit, _canvas);
            RestoreStageHud();
            ResetMotion();
            _unit = unit;
            _combatHud = combatHud;
            if (IsStage) LayOut(_cardSize);
            LayOutResourceBadgeText(_cardSize);

            Show(unit != null);
            if (unit == null) return;

            _facing = unit.IsEnemy ? -1 : 1;
            _lastHp = unit.HpCurr;

            _nameLabel.color = new Color(.973f,.984f,1f,1f);
            LayOutNameLabel(_cardSize,_compactHud);
            _nameLabel.text = unit.UnitName;
            _ringElementName = null;
            RefreshUltimateRingColor();

            ApplyHudVisibility();

            LayOutPortrait();
            Tick();
        }

        private void ApplyHudVisibility()
        {
            if (!HudIsComplete()) return;
            bool visible = _unit != null && _combatHud;

            // 대기석 카드는 전투 정보를 들지 않는다. 원화와 이름만 남는다.
            _actionTrack.gameObject.SetActive(visible);
            _ultRoot.gameObject.SetActive(visible);
            _bottomGlass.SetActive(visible);
            _bottomGlassShadow.SetActive(visible && !IsStage);
            _glassTint.enabled = !IsStage;
            _hpLabel.gameObject.SetActive(visible);
            _glassTint.color = new Color(0.149f, 0.22f, 0.29f, 0.72f);
            if (!visible)
            {
                foreach (Image dot in _dots) dot.enabled = false;
                foreach (Image back in _dotBacks) back.enabled = false;
                foreach (Image rim in _dotRims) rim.enabled = false;
                foreach (Image arrow in _dotArrows) arrow.enabled = false;
                foreach (Image countBack in _dotCountBacks) countBack.enabled = false;
                foreach (Image count in _dotCounts) count.enabled = false;
                foreach (Image badge in _elementBadges) badge.enabled = false;
            }
        }

        private void Show(bool visible)
        {
            if (_body == null) return;
            _body.gameObject.SetActive(visible);
            _shadow.enabled = visible;
            if (_stageFigure != null) _stageFigure.SetVisible(visible && IsStage);
        }

        // ══════════════════════════════════════════════════════
        // HUD 갱신
        // ══════════════════════════════════════════════════════

        /// <summary>값이 바뀐 HUD를 다시 그린다. 움직임은 여기서 진행하지 않는다(프레임당 여러 번 불릴 수 있다).</summary>
        public void Tick()
        {
            if (!EnsureHudReady()) return;
            if (_unit == null) return;

            // 체력이 줄었으면 맞은 것이다. 출처를 모르는 피해도 여기서 잡힌다.
            if (_lastHp >= 0 && _unit.HpCurr < _lastHp && _flash <= 0f) PlayHitReaction(0.5f, false, false);
            _lastHp = _unit.HpCurr;

            RefreshElementBadges();
            RefreshResourceBadge();
            if (!_combatHud) return;

            // 보호막은 별도 생명처럼 체력 오른쪽을 늘리지 않고, 최대 체력 대비 양을 윗면에 겹쳐 보여 준다.
            float hpRatio = _unit.HpMax > 0 ? Mathf.Clamp01(_unit.HpCurr / (float)_unit.HpMax) : 0f;
            float shieldRatio = _unit.HpMax > 0 ? Mathf.Clamp01(_unit.ShieldCurr / (float)_unit.HpMax) : 0f;
            if (_observedHpRatio < 0f || _observedHpMax != _unit.HpMax || hpRatio > _observedHpRatio)
            {
                _hpTrailRatio = hpRatio;
                _hpTrailHold = 0f;
            }
            else if (hpRatio < _observedHpRatio)
            {
                _hpTrailRatio = Mathf.Max(_hpTrailRatio, _observedHpRatio);
                _hpTrailHold = .075f;
                _hpTrailSpeed = Mathf.Max(.001f, (_hpTrailRatio - hpRatio) / .22f);
            }
            _observedHpRatio = hpRatio;
            _observedHpMax = _unit.HpMax;
            SetSpan(_hpFill.rectTransform, 0f, hpRatio);
            DrawHpDamageTrail();
            SetSpan(_shieldFill.rectTransform, 0f, shieldRatio);
            _shieldFill.rectTransform.offsetMin = new Vector2(0f, HpHeight * 0.58f);
            _hpFill.enabled = hpRatio > 0f;
            _shieldFill.enabled = shieldRatio > 0f;
            _hpFill.color = _unit.IsEnemy
                ? new Color(0.878f, 0.353f, 0.408f, 1f)
                : new Color(0.29f, 0.86f, 0.94f, 1f);
            if (_formattedHp != _unit.HpCurr)
            {
                _formattedHp = _unit.HpCurr;
                _hpLabel.text = $"{Mathf.Max(0, _unit.HpCurr):N0}";
            }
            _hpLabel.transform.localScale = Vector3.one;

            RefreshUltimateRingColor();
            string passiveResource = null;
            if (_unit.UltimateResourceType == BaseEnums.UltimateResourceType.Passive)
            {
                var resourceIds = _unit.CombatResourceIds;
                for (int i = 0; i < resourceIds.Count; i++)
                {
                    string id = resourceIds[i];
                    if (_unit.GetCombatResourceMaximum(id) <= 0) continue;
                    passiveResource = id;
                    break;
                }
            }
            float fill = passiveResource != null
                ? Mathf.Clamp01(_unit.GetCombatResource(passiveResource) / (float)_unit.GetCombatResourceMaximum(passiveResource))
                : _unit.ManaMax > 0 ? Mathf.Clamp01(_unit.ManaCurr / (float)_unit.ManaMax) : 0f;
            _ultFillAmount = fill;
            _ultRearFill.fillAmount = fill;
            _ultFill.fillAmount = fill;
            _ultFillLight.fillAmount = fill;
            _ultFillShade.fillAmount = fill;
            RefreshUltimateReady(_unit.CanCastUltimateCode());
            RefreshManaThreshold();

            ActionScheduler scheduler = GameManager.Instance?.ActionScheduler;
            SetSpan(_actionFill.rectTransform, 0f, scheduler?.ActionProgress(_unit) ?? 0f);

            if (_toughnessTrack != null)
            {
                _toughnessTrack.gameObject.SetActive(_unit.IsEnemy && _unit.ToughnessMax > 0);
                SetSpan(_toughnessFill.rectTransform, 0f, _unit.ToughnessMax > 0 ? (float)_unit.ToughnessCurr / _unit.ToughnessMax : 0f);
            }
            RefreshStatusDots();
            if (IsStage) UpdateStageHud();
        }

        /// <summary>
        /// 지원 연출이 끝난 순간 실제 상태 아이콘 또는 보호막 게이지를 한 번 튕긴다.
        /// 월드 이펙트만으로 의미를 추측하게 두지 않고, 변화가 생긴 HUD와 시선을 직접 연결한다.
        /// </summary>
        public void PulseSupportHud(bool shield, bool health, Color accent)
        {
            if (!_combatHud) return;
            Tick();

            _supportHudPulseTarget = null;
            _supportHudPulseImage = null;
            if (shield && _shieldFill != null && _shieldFill.enabled)
            {
                _supportHudPulseTarget = _shieldFill.rectTransform;
                _supportHudPulseImage = _shieldFill;
            }
            else if (health && _hpFill != null && _hpFill.enabled)
            {
                _supportHudPulseTarget = _hpFill.rectTransform;
                _supportHudPulseImage = _hpFill;
            }
            else
            {
                for (int i = 0; i < _dotBacks.Length; i++)
                {
                    if (_dotBacks[i] == null || !_dotBacks[i].enabled) continue;
                    _supportHudPulseTarget = _dotBacks[i].rectTransform;
                    _supportHudPulseImage = _dotRims[i];
                    break;
                }
            }

            if (_supportHudPulseTarget == null && _hpTrack != null)
            {
                _supportHudPulseTarget = _hpTrack.rectTransform;
                _supportHudPulseImage = _hpTrack;
            }

            if (_supportHudPulseTarget == null) return;
            _supportHudPulseBaseColor = _supportHudPulseImage != null
                ? _supportHudPulseImage.color
                : Color.white;
            _supportHudPulseAge = 0f;
            _supportHudPulseTarget.localScale = Vector3.one;
            if (_supportHudPulseImage != null)
            {
                accent.a = 1f;
                _supportHudPulseImage.color = Color.Lerp(_supportHudPulseBaseColor, accent, 0.72f);
            }
        }

        public void PulseActionGateHud(Color accent)
        {
            if (!_combatHud || _actionGateRim == null) return;
            _actionGateAccent = Color.Lerp(new Color(.72f, .80f, .91f), accent, .80f);
            _actionGatePulseAge = 0f;
        }

        private void RefreshElementBadges()
        {
            int i = 0;
            if (_unit.HasAnyCombatElement)
            {
                foreach (BaseEnums.UnitElement element in _unit.AttachedElements)
                {
                    if (i >= MaxElementBadges) break;
                    _elementBadges[i].sprite = UltimateGlyph(null, element);
                    _elementBadges[i].color = new Color(0.95f, 0.94f, 0.91f, 0.88f);
                    _elementBadges[i].enabled = true;
                    i++;
                }
            }
            for (; i < MaxElementBadges; i++) _elementBadges[i].enabled = false;
        }

        /// <summary>
        /// 유닛이 카드 HUD용으로 명시한 고유 자원의 현재 수를 오브 왼쪽 위 배지에 적는다.
        /// 작은 카드에서 일곱 개 마름모는 채움 수를 세기 어려워 한 자리 숫자가 더 빨리 읽힌다.
        /// </summary>
        private void RefreshResourceBadge()
        {
            bool treasure = _combatHud && _unit != null && !_unit.IsEnemy && _unit.ID == 65;
            int treasureCount = treasure ? Mathf.Clamp(_unit.ManaCurr, 0, 8) : 0;
            for (int i = 0; i < _treasureBeads.Length; i++)
            {
                Image bead = _treasureBeads[i];
                if (bead == null) continue;
                bead.enabled = treasure;
                bead.color = i < treasureCount ? new Color(1f, 0.80f, 0.28f, 1f)
                    : new Color(0.24f, 0.32f, 0.40f, 0.94f);
            }
            string resource = BadgeResourceId(_unit);
            int max = treasure ? 8 : _combatHud && resource != null ? _unit.GetCombatResourceMaximum(resource) : 0;
            int current = treasure ? treasureCount : max > 0 ? _unit.GetCombatResource(resource) : 0;
            bool visible = treasure || max > 0 && (_unit.ID is 2 or 7 or 67 or 82 or 121 || current > 0 || IsStage);
            bool surya = _unit?.ID == 67;
            _resourceBadge.enabled = visible && !surya;
            if (_suryaResourcePlate != null) _suryaResourcePlate.enabled = visible && surya;
            _resourceBadgeDigit.enabled = false;
            _resourceBadgeText.enabled = visible;
            if (_strongShotText != null)
                _strongShotText.enabled = _combatHud && _unit != null && _unit.ID == 67 && _unit.isActive &&
                    _unit.GetCombatResource(Codes.Passive.SuryaBeforeSunset.EmpoweredResourceId) > 0;
            int souls = visible && _unit.ID == 121 ? _unit.GetPermanentStacks(Codes.Passive.AnubisSoulHarvest.SoulKey) : 0;
            float soulFraction = visible && _unit.ID == 121 ? _unit.GetPermanentStackFraction(Codes.Passive.AnubisSoulHarvest.SoulKey) : 0f;
            var badgeState = (visible, surya, _unit?.ID ?? 0, current, max, souls, soulFraction, IsStage);
            bool textChanged = _formattedResourceBadge != badgeState;
            _formattedResourceBadge = badgeState;
            if (!visible) return;

            if (textChanged)
            {
                _resourceBadgeText.text = surya ? IsStage ? current.ToString() : $"탄 {current}/{max}" : _unit.ID == 82 ? $"{Mathf.RoundToInt(current / (float)Mathf.Max(1,max)*100)}%"
                    : _unit.ID == 121 ? $"영혼 {souls+soulFraction:0.0}" : current.ToString();
                _resourceBadge.rectTransform.sizeDelta = new Vector2(Mathf.Max(9.2f, 5.4f + _resourceBadgeText.text.Length * 3.8f), 7.2f);
            }
            float complete = current >= max ? 1f : 0f;
            _resourceBadge.color = Color.Lerp(
                new Color(0.70f, 0.82f, 0.90f, 0.88f),
                new Color(0.96f, 0.88f, 0.62f, 0.96f), complete);
        }

        /// <summary>
        /// 자원 생성 순서가 바뀌어도 배지가 엉뚱한 값을 고르지 않도록 유닛별 표시 자원을 여기서 명시한다.
        /// 명시하지 않은 유닛은 배지를 숨긴다.
        /// </summary>
        private static string BadgeResourceId(Unit unit)
        {
            if (unit == null || unit.IsEnemy) return null;
            return unit.ID switch
            {
                1 => Codes.Passive.SeiBigBang.ResourceId,
                2 => Codes.Ultimate.ShiFinalBell.ResourceId,
                7 => Codes.Passive.JeanIronSanction.ResourceId,
                67 => Codes.Passive.SuryaBeforeSunset.BulletResourceId,
                82 => Codes.Ultimate.FreyaBrisingamen.Resource,
                121 => Codes.Passive.AnubisSoulHarvest.ResourceId,
                _ => null,
            };
        }

        private void RefreshUltimateRingColor()
        {
            string elementName = _unit != null ? _unit.Element : null;
            if (elementName == _ringElementName) return;
            _ringElementName = elementName;

            BaseEnums.UnitElement element = ElementPalette.Parse(elementName);
            // 수위와 완충 외곽은 캐릭터 고유 원소색이다. 부착된 원소와 구분한다.
            BaseEnums.UnitElement displayElement = element == BaseEnums.UnitElement.None && _unit?.HasUnitTag("Void") == true
                ? BaseEnums.UnitElement.Void : element;
            _ringColor = ElementPalette.PastelColorFor(displayElement);
            _ultOutline.color = RingIdle;
            _ultFill.color = _ringColor;
            Color rearLiquid = Color.Lerp(_ringColor, new Color(0.025f, 0.055f, 0.085f, 1f), 0.34f);
            rearLiquid.a = 0.96f;
            _ultRearFill.color = rearLiquid;
            Color liquidLight = Color.white;
            liquidLight.a = 0.12f;
            _ultFillLight.color = liquidLight;
            Sprite glyph = UltimateGlyph(_unit, element);
            _ultMark.sprite = glyph;
            _ultMarkShadow.sprite = glyph;
            _ultMarkShadow.color = MarkShadow;
            _ultMark.color = MarkIdle;
        }

        /// <summary>완충은 밝은 외곽과 낮은 호흡광으로 구분한다. 점멸하지 않는다.</summary>
        private void RefreshUltimateReady(bool ready)
        {
            _ultReady = ready;
            _ultFill.enabled = true;
            if (_unit?.ActiveStatuses.Any(StatusIcons.OdysseyCharge) == true)
            {
                _ultFill.enabled = _ultRearFill.enabled = _ultFillLight.enabled = false;
                _ultFillShade.enabled = _ultGlass.enabled = _ultRearWave.enabled = _ultWave.enabled = false;
                _ultOutline.color = StatusIcons.ChargeWarning;
                _ultReadyRing.color = StatusIcons.ChargeWarning;
                return;
            }
            if (!ready)
            {
                _ultMark.color = MarkIdle;
                _ultMarkShadow.color = MarkShadow;
                _ultOutline.color = RingIdle;
                _ultReadyGlow.color = Color.clear;
                _ultReadyRing.color = Color.clear;
                return;
            }

            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2.4f);
            _ultMark.color = new Color(1f, 1f, 1f, 0.92f + pulse * 0.08f);
            _ultMarkShadow.color = new Color(MarkShadow.r, MarkShadow.g, MarkShadow.b, 0.94f);
            _ultOutline.color = Color.Lerp(_ringColor, Color.white, .28f);
            _ultReadyGlow.color = new Color(_ringColor.r, _ringColor.g, _ringColor.b, 0.05f + pulse * 0.05f);
            _ultReadyRing.color = Color.clear;
        }

        /// <summary>
        /// 상태 아이콘. <b>같은 그림으로 보이는 것은 한 칸에 모으고 수를 적는다.</b>
        /// 순서는 행동 불가 → 해로움 → 이로움. 칸이 모자라면 마지막 칸에 셰브론을 둔다.
        /// </summary>
        private void RefreshStatusDots()
        {
            _dotStatuses.Clear();
            _dotStackCounts.Clear();

            IReadOnlyList<UnitStatus> statuses = _unit.ActiveStatuses;
            if (statuses != null)
            {
                for (int i = 0; i < statuses.Count; i++)
                {
                    UnitStatus status = statuses[i];
                    if (status == null) continue;
                    int odysseyCount = StatusIcons.DisplayCount(status);
                    if (odysseyCount == 0) continue;
                    int stackCount = odysseyCount >= 0 ? odysseyCount : Mathf.Max(1, Codes.Passive.Reward.NewRewardCode.TachyonCount(status));
                    int slot = IndexOfLook(status);
                    if (slot >= 0)
                    {
                        _dotStackCounts[slot] += stackCount;
                        continue;
                    }
                    _dotStatuses.Add(status);
                    _dotStackCounts.Add(stackCount);
                }
            }

            SortDotsByUrgency();
            ApplyGlassHeight(_dotStatuses.Count > 0);

            int slots = IsStage ? _stageStatusSlots : Mathf.Clamp(_visibleDotSlots, 1, MaxDots);
            int iconCapacity = IsStage ? slots : _compactHud ? Mathf.Min(CompactStatusIconCount, slots - 1) : slots;
            bool overflow = _dotStatuses.Count > iconCapacity;
            int iconSlots = overflow && (IsStage || !_compactHud)
                ? slots - 1
                : Mathf.Min(_dotStatuses.Count, iconCapacity);
            int overflowSlot = iconSlots;
            for (int i = 0; i < _dots.Length; i++)
            {
                bool isOverflow = overflow && i == overflowSlot;
                bool has = i < slots && (i < iconSlots || isOverflow);
                _dotBacks[i].enabled = has;
                _dotRims[i].enabled = has;
                _dots[i].enabled = has;
                _dotArrows[i].enabled = false;
                bool showCount = has && !isOverflow && (_dotStackCounts[i] > 1 ||
                    StatusIcons.DisplayCount(_dotStatuses[i]) > 0);
                _dotCountBacks[i].enabled = showCount;
                _dotCounts[i].enabled = showCount;
                if (!has) continue;

                _dotBacks[i].color = _compactHud
                    ? new Color(0.075f, 0.125f, 0.20f, 0.22f)
                    : DotBacking;
                _dotRims[i].color = _compactHud
                    ? new Color(0.97f, 0.985f, 1f, 0.62f)
                    : new Color(0.90f, 0.98f, 1f, 0.42f);

                if (isOverflow)
                {
                    _dotBacks[i].sprite = StatusIcons.Frame(null, false);
                    _dotRims[i].sprite = StatusIcons.Frame(null, true);
                    _dots[i].sprite = StatusIcons.Overflow;
                    _dots[i].color = Color.white;
                    _dots[i].rectTransform.localRotation = Quaternion.identity;
                    continue;
                }

                UnitStatus status = _dotStatuses[i];
                StatusArrow arrow = StatusIcons.Resolve(status).Arrow;
                // 스타레일 HUD처럼 상태는 작은 사각 슬롯으로 구분한다. 의미/원소는
                // 내부 글리프의 형태와 색으로 읽고 받침의 모양은 일관되게 유지한다.
                _dotBacks[i].sprite = UIShapes.RoundedRect(1, Color.white);
                _dotBacks[i].type = Image.Type.Sliced;
                _dotRims[i].sprite = UIShapes.RoundedRect(1, Color.clear, Color.white, 1);
                _dotRims[i].type = Image.Type.Sliced;
                _dots[i].sprite = StatusIcons.For(_dotStatuses[i]);
                _dots[i].color = StatusIcons.Tint(status);
                _dots[i].rectTransform.localRotation = Quaternion.identity;
                _dotArrows[i].sprite = StatusIcons.Arrow(arrow);
                _dotArrows[i].enabled = _dotArrows[i].sprite != null;
                if (!_dotCounts[i].enabled) continue;
                _dotCounts[i].sprite = status.IsBattleRule ? StatusIcons.PixelStackDigit(_dotStackCounts[i], true) : StatusIcons.DisplayCount(status) >= 0 ||
                    Codes.Passive.Reward.NewRewardCode.TachyonCount(status) > 0
                    ? UIShapes.Digit(_dotStackCounts[i], Color.white)
                    : StatusIcons.StackDigit(Mathf.Min(9, _dotStackCounts[i]));
                _dotCounts[i].color = Color.white;
            }
        }

        /// <summary>
        /// 상태가 없을 때 빈 셋째 행을 접는다. 패널 상단과 정보 좌표는 고정해 상태가 생기거나
        /// 사라져도 이름·HP가 흔들리지 않고, 바깥 림과 그림자만 실제 내용 높이를 따른다.
        /// </summary>
        private void ApplyGlassHeight(bool showStatusRow)
        {
            if (_stageHudActive) return;
            if (_bottomGlass == null || _bottomGlassShadow == null || _actingOutline == null) return;
            if (_glassHeightInitialized && _statusRowVisible == showStatusRow) return;

            _glassHeightInitialized = true;
            _statusRowVisible = showStatusRow;
            float height = showStatusRow ? GlassHeight : GlassEmptyHeight;
            Place(_actingOutline.rectTransform, GlassLeft - 0.65f, GlassTop - 0.65f,
                GlassWidth + 1.3f, height + 1.3f);
            Place((RectTransform)_bottomGlassShadow.transform, GlassLeft, GlassTop + 0.8f,
                GlassWidth, height);
            Place((RectTransform)_bottomGlass.transform, GlassLeft, GlassTop, GlassWidth, height);
        }

        private int IndexOfLook(UnitStatus status)
        {
            (StatusGlyph glyph, StatusArrow arrow) = StatusIcons.Resolve(status);
            StatusFrameKind frame = StatusIcons.FrameKind(status);
            for (int i = 0; i < _dotStatuses.Count; i++)
            {
                UnitStatus other = _dotStatuses[i];
                if (string.Equals(other.Key, status.Key, StringComparison.Ordinal)) return i;
                // 격랑·머리 수에 다른 상태의 개수를 합산하지 않는다.
                if (StatusIcons.DisplayCount(status) >= 0 ||
                    StatusIcons.DisplayCount(other) >= 0) continue;
                (StatusGlyph otherGlyph, StatusArrow otherArrow) = StatusIcons.Resolve(other);
                if (Codes.Passive.Reward.NewRewardCode.TachyonCount(status) > 0 ||
                    Codes.Passive.Reward.NewRewardCode.TachyonCount(other) > 0) continue;
                if (otherGlyph == glyph && otherArrow == arrow && StatusIcons.FrameKind(other) == frame) return i;
            }
            return -1;
        }

        private void SortDotsByUrgency()
        {
            for (int i = 1; i < _dotStatuses.Count; i++)
            {
                UnitStatus status = _dotStatuses[i];
                int count = _dotStackCounts[i];
                int rank = StatusIcons.SortPriority(status);
                int j = i - 1;
                while (j >= 0 && (StatusIcons.SortPriority(_dotStatuses[j]) > rank ||
                    (StatusIcons.SortPriority(_dotStatuses[j]) == rank && string.CompareOrdinal(_dotStatuses[j].Key, status.Key) > 0)))
                {
                    _dotStatuses[j + 1] = _dotStatuses[j];
                    _dotStackCounts[j + 1] = _dotStackCounts[j];
                    j--;
                }
                _dotStatuses[j + 1] = status;
                _dotStackCounts[j + 1] = count;
            }
        }

        // ══════════════════════════════════════════════════════
        // 반응 (피격 · 발사)
        // ══════════════════════════════════════════════════════

        /// <summary>
        /// 맞는 순간의 반응. 하얗게 번쩍이며 뒤로 밀리고, <b>부딪힌 공격이면 떤다</b>.
        /// </summary>
        /// <param name="strength">0~1 남짓. 1이 한 방에 가깝다.</param>
        /// <param name="physical">카드가 직접 부딪힌 공격인가.</param>
        public void PlayHitReaction(float strength, bool physical, bool crit)
        {
            if (_unit?.ReceivingDamageContext?.ResolvedDamage > 0) StageProxy?.Frames?.ObserveDamage();
            float scaled = Mathf.Clamp(strength, 0.2f, 1.4f);
            // 전용 착탄광과 겹쳐도 카드 원화가 사라지지 않도록 최종 면광을 0.25 아래로 제한한다.
            _flash = Mathf.Max(_flash, crit ? 0.67f : 0.62f);
            _punch = Mathf.Max(_punch, Mathf.Min(1f, 0.6f + 0.3f * scaled));
            _recoil = Mathf.Max(_recoil, Mathf.Min(1f, scaled));
            if (physical || crit)
            {
                _shake = 1f;
                _shakeStrength = Mathf.Min(1.3f, scaled * (crit ? 1.3f : 1f));
                _shakeSeed = PresentationRandom.value * 10f;
                _hitSquash = Mathf.Max(_hitSquash, Mathf.Min(1.25f, scaled * (physical ? 1.05f : 0.72f)));
            }
            if (_unit != null) _lastHp = _unit.HpCurr;
        }

        /// <summary>
        /// 큰 스킬이 주변 원화에도 같은 색의 짧은 반사광을 남긴다. 흰 부분을 더 밝힐 수는 없고
        /// RGB만 약하게 기울이므로 얼굴과 의상이 과노출되지 않는다.
        /// </summary>
        public void PulseVfxLight(Color color, float strength, float duration)
        {
            if (strength <= 0f || duration <= 0f) return;
            _vfxLightColor = color;
            _vfxLightPeak = Mathf.Clamp(strength, 0f, 0.28f);
            _vfxLightAge = 0f;
            _vfxLightDuration = Mathf.Max(0.08f, duration);
        }

        /// <summary>발사 반동 — 예전 호출부 호환용. 적 쪽으로 짧게 튄다.</summary>
        public void PlayAttackReaction(float strength = 1f) => PlayThrow(new Vector3(_facing, 0f, 0f), strength);

        /// <summary>
        /// 던지는 동작. 카드가 <paramref name="direction"/>으로 짧게 튀었다 돌아온다.
        /// 원거리 공격은 카드가 날아가지 않는다 — 대신 이 반동이 "쐈다"를 말한다.
        /// </summary>
        public void PlayThrow(Vector3 direction, float strength = 1f)
        {
            direction.z = 0f;
            _lungeDirection = direction.sqrMagnitude > 0.0001f ? direction.normalized : new Vector3(_facing, 0f, 0f);
            _lunge = Mathf.Clamp01(strength);
            _punch = Mathf.Max(_punch, 0.5f * Mathf.Clamp01(strength));
        }

        /// <summary>시전자 몸체만 당겼다 놓는다. 행동 대기·칸·판정 콜백은 소유하지 않는다.</summary>
        public void PlayRangedWindup(Vector3 direction,float releaseAfter,float strength=1f)
        {
            direction.z=0f;
            _rangedDrawDirection=direction.sqrMagnitude>.0001f?direction.normalized:Vector3.right;
            _rangedDrawAge=0f;_rangedDrawRelease=Mathf.Clamp(releaseAfter,.08f,.22f);
            _rangedDrawStartedAt=Time.time;
            _rangedDrawStrength=Mathf.Clamp01(strength);
        }

        /// <summary>
        /// 발톱 끝처럼 방향이 보이는 VFX가 지나갈 때만 쓰는 짧은 밀림이다.
        /// 전투 위치는 바꾸지 않고 몸체 계층만 이동했다 되돌려 판정과 배치를 건드리지 않는다.
        /// </summary>
        public void PlayVfxKick(Vector3 direction, float strength = 0.55f)
        {
            direction.z = 0f;
            _vfxKickDirection = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.right;
            _vfxKick = 1f;
            _vfxKickStrength = Mathf.Max(_vfxKickStrength, Mathf.Clamp01(strength));
            _hitSquash = Mathf.Max(_hitSquash, 0.62f * Mathf.Clamp01(strength));
        }

        /// <summary>
        /// 패시브가 끼어들기 전에 원 공격 카드가 대상 쪽으로 절반만 나갔다 멈추는 프리뷰다.
        /// 실제 공격 모션은 개입 뒤 처음부터 다시 시작하므로 위치·행동치에는 손대지 않는다.
        /// </summary>
        public IEnumerator InterruptionWindup(Vector3 direction)
        {
            direction.z = 0f;
            direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : new Vector3(_facing, 0f, 0f);
            float tiltSign = direction.x >= 0f ? -1f : 1f;
            Vector3 half = direction * _cardSize * 0.09f;
            IsPerformingMotion = true;
            SetSortBoost(VfxSpace.FlyingCardSortingOrder);

            const float enter = 0.12f;
            for (float age = 0f; age < enter; age += Time.deltaTime)
            {
                float t = EaseOutCubic(age / enter);
                _motionOffset = Vector3.Lerp(Vector3.zero, half, t);
                _tilt = Mathf.Lerp(0f, -tiltSign * 3.5f, t);
                _squash = Vector2.Lerp(Vector2.one, new Vector2(1.025f, 0.982f), t);
                yield return null;
            }
            _motionOffset = half;
            yield return new WaitForSeconds(0.10f);

            const float rewind = 0.08f;
            for (float age = 0f; age < rewind; age += Time.deltaTime)
            {
                float t = EaseInOutQuad(age / rewind);
                _motionOffset = Vector3.Lerp(half, Vector3.zero, t);
                _tilt = Mathf.Lerp(-tiltSign * 3.5f, 0f, t);
                _squash = Vector2.Lerp(new Vector2(1.025f, 0.982f), Vector2.one, t);
                yield return null;
            }
            _motionOffset = Vector3.zero;
            _tilt = 0f;
            _squash = Vector2.one;
            SetSortBoost(0);
            IsPerformingMotion = false;
        }

        /// <summary>
        /// 지상형 적의 할퀴기 준비 동작. 대상까지 돌진하지 않고 뒤로 물러났다가 카드 폭의 일부만 전진해
        /// <paramref name="onAdvanced"/>를 부른 뒤, 연출이 그려지는 동안 버티고 제자리로 돌아온다.
        /// </summary>
        public IEnumerator GroundRakeAdvance(Vector3 direction, float holdTime, Action onAdvanced)
        {
            direction.z = 0f;
            direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : new Vector3(_facing, 0f, 0f);
            float tiltSign = direction.x >= 0f ? -1f : 1f;
            Vector3 windup = -direction * (IsStage ? StageMotion(12f, 20f) : _cardSize * 0.10f);
            Vector3 advanced = direction * (IsStage ? StageMotion(36f, 48f) : _cardSize * 0.18f);

            IsPerformingMotion = true;
            SetSortBoost(VfxSpace.FlyingCardSortingOrder);

            const float windupTime = 0.11f;
            for (float t = 0f; t < windupTime; t += Time.deltaTime)
            {
                float k = EaseOutCubic(t / windupTime);
                _motionOffset = Vector3.Lerp(Vector3.zero, windup, k);
                _tilt = tiltSign * 5f * k;
                _squash = Vector2.Lerp(Vector2.one, new Vector2(0.96f, 1.035f), k);
                yield return null;
            }

            const float advanceTime = 0.13f;
            for (float t = 0f; t < advanceTime; t += Time.deltaTime)
            {
                float k = EaseInOutQuad(t / advanceTime);
                _motionOffset = Vector3.Lerp(windup, advanced, k);
                _tilt = Mathf.Lerp(tiltSign * 5f, -tiltSign * 4f, k);
                _squash = Vector2.Lerp(new Vector2(0.96f, 1.035f), new Vector2(1.045f, 0.97f), k);
                yield return null;
            }

            _motionOffset = advanced;
            _tilt = -tiltSign * 4f;
            _squash = new Vector2(1.045f, 0.97f);
            onAdvanced?.Invoke();
            yield return new WaitForSeconds(Mathf.Max(0f, holdTime));

            const float returnTime = 0.18f;
            Vector3 from = _motionOffset;
            float fromTilt = _tilt;
            Vector2 fromSquash = _squash;
            for (float t = 0f; t < returnTime; t += Time.deltaTime)
            {
                float k = EaseInOutQuad(t / returnTime);
                _motionOffset = Vector3.Lerp(from, Vector3.zero, k);
                _tilt = Mathf.Lerp(fromTilt, 0f, k);
                _squash = Vector2.Lerp(fromSquash, Vector2.one, k);
                yield return null;
            }

            _motionOffset = Vector3.zero;
            _tilt = 0f;
            _squash = Vector2.one;
            SetSortBoost(0);
            IsPerformingMotion = false;
        }

        /// <summary>
        /// 시전 동작 — 카드가 잠깐 들렸다 내려앉는다. 궁극기 · 버프처럼 대상에게 날아가지 않는 행동이 쓴다.
        /// </summary>
        public IEnumerator Channel(float riseTime = 0.18f, float holdTime = 0.2f, float settleTime = 0.24f)
        {
            IsPerformingMotion = true;
            SetSortBoost(VfxSpace.FlyingCardSortingOrder);
            for (float t = 0f; t < riseTime; t += Time.deltaTime)
            {
                _lift = EaseOutCubic(t / riseTime);
                yield return null;
            }
            _lift = 1f;
            yield return new WaitForSeconds(holdTime);
            for (float t = 0f; t < settleTime; t += Time.deltaTime)
            {
                _lift = 1f - EaseInOutQuad(t / settleTime);
                yield return null;
            }
            _lift = 0f;
            SetSortBoost(0);
            IsPerformingMotion = false;
        }

        // ══════════════════════════════════════════════════════
        // 돌진 (하스스톤 하수인 공격)
        // ══════════════════════════════════════════════════════

        private const float ChargeLiftTime = 0.10f;
        private const float ChargeWindupTime = 0.075f;
        private const float ChargeDashTime = 0.13f;
        private const float ChargeHoldTime = 0.075f;
        private const float ChargeReturnTime = 0.24f;

        /// <summary>
        /// 카드가 들려 대상 카드에게 날아가 부딪히고 돌아온다.
        /// 부딪히는 그 프레임에 <paramref name="onImpact"/>가 불린다 — 피해는 거기서 넣는다.
        ///
        /// 하스스톤의 박자를 따랐다: 들기(짧게) → 살짝 뒤로 → <b>가속하며</b> 돌진 → 쿵 → 느리게 복귀.
        /// 돌진 중에는 다른 카드 위로 올라와야 겹침이 읽힌다.
        /// </summary>
        public IEnumerator Charge(Func<Vector3> targetCenter, Action<Vector3, Vector3> onImpact)
        {
            if (IsStage)
            {
                IEnumerator Impact()
                {
                    Vector3 point = targetCenter();
                    ResolveContactArrival();
                    onImpact?.Invoke(point, (point - CenterWorld).normalized);
                    StageProxy?.Frames?.ContactImpact();
                    yield return new WaitForSeconds(ChargeHoldTime);
                }
                Vector3 Destination()
                {
                    Vector3 point = targetCenter();
                    point.x += (_unit.IsEnemy ? 1f : -1f) * (ContactHalfWidth * 2f + StageFigure.BaseWorldHeight * .06f);
                    point.y -= StageFigure.BaseWorldHeight * .4f;
                    return point;
                }
                yield return CardMotion.ContactSequenceAt(_unit, Destination, Impact());
                yield break;
            }
            IsPerformingMotion = true;
            SetSortBoost(VfxSpace.FlyingCardSortingOrder);

            Vector3 home = transform.parent != null ? transform.parent.position : transform.position;
            Vector3 Direction()
            {
                Vector3 d = targetCenter() - home;
                d.z = 0f;
                return d.sqrMagnitude > 0.0001f ? d.normalized : new Vector3(_facing, 0f, 0f);
            }

            // 1) 들기
            for (float t = 0f; t < ChargeLiftTime; t += Time.deltaTime)
            {
                _lift = EaseOutCubic(t / ChargeLiftTime);
                yield return null;
            }
            _lift = 1f;

            // 2) 살짝 뒤로 빼며 기운다
            Vector3 direction = Direction();
            float tiltSign = direction.x >= 0f ? -1f : 1f;
            Vector3 windup = -direction * (IsStage ? StageMotion(12f, 20f) : _cardSize * 0.13f);
            for (float t = 0f; t < ChargeWindupTime; t += Time.deltaTime)
            {
                float k = EaseOutCubic(t / ChargeWindupTime);
                _motionOffset = windup * k;
                _tilt = tiltSign * 3.5f * k;
                yield return null;
            }

            // 3) 가속 돌진 — 대상 카드 가장자리에서 멈춘다(겹쳐 들어가면 부딪힌 게 아니라 통과로 보인다).
            Vector3 start = _motionOffset;
            for (float t = 0f; t < ChargeDashTime; t += Time.deltaTime)
            {
                float k = t / ChargeDashTime;
                // 급가속하되 마지막 프레임의 위치 점프를 줄인다. 판정 시각은 그대로다.
                k = k * k * (2f - k);
                direction = Direction();
                Vector3 contact = targetCenter() - direction * _cardSize * 0.92f - home;
                if (IsStage) contact = direction * StageMotion(36f, 48f) * transform.lossyScale.x;
                contact.z = 0f;
                _motionOffset = Vector3.LerpUnclamped(start, contact, k);
                _tilt = Mathf.Lerp(tiltSign * 3.5f, -tiltSign * 5.5f, k);
                _squash = new Vector2(1f + 0.025f * k, 1f - 0.018f * k);
                yield return null;
            }
            direction = Direction();
            Vector3 impactPoint = targetCenter() - direction * _cardSize * 0.46f;
            _motionOffset = impactPoint - home - direction * _cardSize * 0.46f;
            if (IsStage) _motionOffset = direction * StageMotion(36f, 48f) * transform.lossyScale.x;
            _motionOffset.z = 0f;

            // 4) 쿵 — 부딪히는 프레임에 피해와 충돌 연출이 함께 나간다.
            _squash = new Vector2(0.97f, 1.03f);
            _punch = 1f;
            onImpact?.Invoke(impactPoint, direction);
            Vector3 impactOffset = _motionOffset;
            Vector3 bounce = impactOffset - direction * _cardSize * 0.10f;
            for (float t = 0f; t < ChargeHoldTime; t += Time.deltaTime)
            {
                float k = EaseOutCubic(t / ChargeHoldTime);
                _motionOffset = Vector3.Lerp(impactOffset, bounce, k);
                _squash = Vector2.Lerp(new Vector2(0.97f, 1.03f), Vector2.one, k);
                yield return null;
            }

            // 5) 복귀
            Vector3 from = _motionOffset;
            float fromTilt = _tilt;
            for (float t = 0f; t < ChargeReturnTime; t += Time.deltaTime)
            {
                float k = EaseInOutQuad(t / ChargeReturnTime);
                _motionOffset = Vector3.Lerp(from, Vector3.zero, k);
                _tilt = Mathf.Lerp(fromTilt, 0f, k);
                _lift = 1f - k;
                _squash = Vector2.one;
                yield return null;
            }

            _motionOffset = Vector3.zero;
            _tilt = 0f;
            _lift = 0f;
            _squash = Vector2.one;
            SetSortBoost(0);
            IsPerformingMotion = false;
        }

        /// <summary>
        /// 사바흐가 아래로 녹아 그림자 상태로 대상 앞까지 이동한 뒤 다시 솟는다.
        /// 실제 이동은 카드 루트가 맡아 HUD·원화·정렬이 서로 어긋나지 않게 한다.
        /// </summary>
        public IEnumerator ShadowApproach(Func<Vector3> targetCenter)
        {
            if (IsStage)
            {
                _shadowContactTicket = BeginContactMotion();
                _contactArrived = true; // 그림자 프리셋은 자신의 고유 경로로 접점을 확정한다.
            }
            IsPerformingMotion = true;
            SetSortBoost(VfxSpace.FlyingCardSortingOrder);
            Vector3 home = transform.parent != null ? transform.parent.position : transform.position;

            const float meltTime = 0.16f;
            for (float age = 0f; age < meltTime; age += Time.deltaTime)
            {
                if (IsStage && !ContactOwns(_shadowContactTicket)) yield break;
                float t = EaseInOutQuad(age / meltTime);
                _alpha = 1f - t;
                _squash = new Vector2(1f + t * 0.10f, 1f - t * 0.66f);
                _lift = -0.20f * t;
                yield return null;
            }

            Vector3 from = _motionOffset;
            const float travelTime = 0.24f;
            for (float age = 0f; age < travelTime; age += Time.deltaTime)
            {
                if (IsStage && !ContactOwns(_shadowContactTicket)) yield break;
                float t = Mathf.SmoothStep(0f, 1f, age / travelTime);
                Vector3 direction = targetCenter() - home;
                direction.z = 0f;
                direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.right * _facing;
                Vector3 destination = targetCenter() - direction * _cardSize * 0.54f - home;
                destination.z = 0f;
                _motionOffset = Vector3.Lerp(from, destination, t);
                _alpha = 0f;
                yield return null;
            }

            const float reformTime = 0.14f;
            for (float age = 0f; age < reformTime; age += Time.deltaTime)
            {
                if (IsStage && !ContactOwns(_shadowContactTicket)) yield break;
                float t = EaseOutCubic(age / reformTime);
                _alpha = t;
                _squash = new Vector2(1f - t * 0.04f, Mathf.Lerp(0.32f, 1f, t));
                _lift = Mathf.Lerp(-0.14f, 0.18f, t);
                yield return null;
            }
            _alpha = 1f;
            _squash = Vector2.one;
            _lift = 0.18f;
            if (IsStage) ContactArrivalFrame = Time.frameCount;
        }

        /// <summary>대상 앞에서 다시 녹아 원래 칸으로 미끄러진 뒤 복원한다.</summary>
        public IEnumerator ShadowReturn()
        {
            if (IsStage && !ContactOwns(_shadowContactTicket)) yield break;
            const float meltTime = 0.11f;
            for (float age = 0f; age < meltTime; age += Time.deltaTime)
            {
                if (IsStage && !ContactOwns(_shadowContactTicket)) yield break;
                float t = EaseInOutQuad(age / meltTime);
                _alpha = 1f - t;
                _squash = new Vector2(1f + t * 0.08f, 1f - t * 0.62f);
                _lift = Mathf.Lerp(0.18f, -0.18f, t);
                yield return null;
            }

            Vector3 from = _motionOffset;
            const float travelTime = 0.20f;
            for (float age = 0f; age < travelTime; age += Time.deltaTime)
            {
                if (IsStage && !ContactOwns(_shadowContactTicket)) yield break;
                _motionOffset = Vector3.Lerp(from, Vector3.zero,
                    Mathf.SmoothStep(0f, 1f, age / travelTime));
                _alpha = 0f;
                yield return null;
            }

            const float reformTime = 0.15f;
            for (float age = 0f; age < reformTime; age += Time.deltaTime)
            {
                if (IsStage && !ContactOwns(_shadowContactTicket)) yield break;
                float t = EaseOutCubic(age / reformTime);
                _alpha = t;
                _squash = new Vector2(1f - t * 0.03f, Mathf.Lerp(0.34f, 1f, t));
                _lift = Mathf.Lerp(-0.12f, 0f, t);
                yield return null;
            }

            _motionOffset = Vector3.zero;
            _alpha = 1f;
            _tilt = 0f;
            _lift = 0f;
            _squash = Vector2.one;
            if (IsStage) EndContactMotion(_shadowContactTicket);
            SetSortBoost(0);
            IsPerformingMotion = false;
        }

        /// <summary>초월기에서 자리를 옮기지 않고 그림자로만 가라앉아 사라진다.</summary>
        public IEnumerator ShadowVanish()
        {
            IsPerformingMotion = true;
            SetSortBoost(VfxSpace.FlyingCardSortingOrder);
            const float duration = 0.20f;
            for (float age = 0f; age < duration; age += Time.deltaTime)
            {
                float t = EaseInOutQuad(age / duration);
                _alpha = 1f - t;
                _squash = new Vector2(1f + t * 0.12f, 1f - t * 0.70f);
                _lift = -0.20f * t;
                yield return null;
            }
            _alpha = 0f;
        }

        /// <summary>초월기가 끝난 뒤 원래 칸에서 그림자 위로 다시 조립된다.</summary>
        public IEnumerator ShadowReappear()
        {
            const float duration = 0.22f;
            _motionOffset = Vector3.zero;
            for (float age = 0f; age < duration; age += Time.deltaTime)
            {
                float t = EaseOutCubic(age / duration);
                _alpha = t;
                _squash = new Vector2(1f - t * 0.04f, Mathf.Lerp(0.28f, 1f, t));
                _lift = Mathf.Lerp(-0.16f, 0f, t);
                yield return null;
            }
            _alpha = 1f;
            _lift = 0f;
            _squash = Vector2.one;
            SetSortBoost(0);
            IsPerformingMotion = false;
        }

        // ══════════════════════════════════════════════════════
        // 등장
        // ══════════════════════════════════════════════════════

        /// <summary>
        /// 발밑 Hovl 원소 Flash와 엣지 스윕이 열린 뒤, 카드가 가속해 내려앉는다.
        /// 여러 장이 한꺼번에 서면 <paramref name="delay"/>를 조금씩 벌려 차례로 나타낸다.
        /// </summary>
        public void PlayEntry(float delay = 0f)
        {
            _entryDelay = Mathf.Max(0f, delay);
            _entryAge = 0f;
            _landingAge = -1f;
            _entryFxStarted = false;
            _alpha = 0f;
            SetSortBoost(VfxSpace.FlyingCardSortingOrder);
            ApplyTransforms();
        }

        private void AdvanceEntry(float dt)
        {
            if (_entryAge < 0f) return;

            if (_entryDelay > 0f)
            {
                _entryDelay -= dt;
                _alpha = 0f;
                return;
            }

            if (!_entryFxStarted)
            {
                _entryFxStarted = true;
                OnEntryStarted();
            }

            _entryAge += dt;
            // 8배속에서도 인장이 열린 뒤 카드가 내려앉는 핵심 자세를 세 프레임 이상 남긴다.
            float t = Mathf.Clamp01(_entryAge / VfxTiming.AtLeastFrames(EntryDropTime, 3));
            float reveal = EaseOutCubic(Mathf.Clamp01(t / 0.36f));
            _alpha = reveal;
            // 부드럽게 내려앉되 마지막 짧은 구간에서 착지 프레임에 무게를 모은다.
            _lift = (1f - Mathf.Pow(t, 2.2f)) * 0.88f;
            _squash = new Vector2(Mathf.Lerp(0.975f, 1f, reveal), Mathf.Lerp(1.025f, 1f, reveal));
            if (t < 1f) return;

            _entryAge = -1f;
            _landingAge = 0f;
            _lift = 0f;
            _alpha = 1f;
            SetSortBoost(0);
            OnLanded();
        }

        /// <summary>등장 시작 — 공용 모듈이 Hovl 발사광과 단일 엣지 스윕을 그린다.</summary>
        private void OnEntryStarted()
            => EntryFx.Begin(_unit, transform.position, _cardSize, _layerId, _baseOrder);

        /// <summary>복원이 끝나는 순간 — Hovl 착탄광과 바닥 먼지가 착지 프레임에 겹친다.</summary>
        private void OnLanded()
            => EntryFx.Land(_unit, CenterWorld, _cardSize, _layerId, _baseOrder);

        // ══════════════════════════════════════════════════════
        // 매 프레임 움직임
        // ══════════════════════════════════════════════════════

        private void LateUpdate()
        {
            if (IsContactMotion && (_unit == null || !_unit.isActive || !_unit.IsOnField || _unit.isControlled ||
                (_contactWasCasting && !_unit.isCasting) || !IsStage ||
                GameManager.Instance?.gameState != BaseEnums.GameState.RoundInProgress))
                EndContactMotion(_contactTicket);
            if (_body == null || !_body.gameObject.activeSelf)
            {
                if (IsStage && _stageHudStale) UpdateStageHud(force: true);
                return;
            }
            float dt = Time.deltaTime;
            bool picked = DragAndDropManager.Instance?.IsDragging() == true && DragAndDropManager.Instance.DraggedUnit == _unit;
            if (_dragPicked != picked)
            {
                _dragPicked = picked;
                ApplySorting();
            }
            float desired=_pointerPressed?.985f:_pointerHovered?1.008f:1f;
            _pointerScale=Mathf.Lerp(_pointerScale,desired,1f-Mathf.Exp(-Time.unscaledDeltaTime*(_pointerPressed?38f:22f)));
            AdvanceEntry(dt);
            AdvanceReaction(dt);
            ApplyTransforms();
            ApplyAuras();
            UpdateHudLod();
            AnimateHud();
            AdvanceSupportHudPulse(VfxTiming.ReadableDeltaTime);
            AdvanceHpDamageTrail(VfxTiming.ReadableDeltaTime);
            AdvanceActionGatePulse(VfxTiming.ReadableDeltaTime);
            ApplyBattleInformationLayout();
            ApplyAlpha();
            if (_resourcePulseAge >= 0f)
            {
                _resourcePulseAge += Time.deltaTime;
                float t = Mathf.Clamp01(_resourcePulseAge / .34f);
                float pulse = 1f + .35f * _resourcePulseStrength * Mathf.Sin(t * Mathf.PI);
                _resourceBadge.rectTransform.localScale = Vector3.one * pulse;
                // 글자 줄은 캡슐의 왼쪽 여백을 공유한다. 큰 배지 배율을 그대로 주면 긴 영혼 표기가 넘친다.
                _resourceBadgeText.transform.localScale = Vector3.one * (1f+.07f*_resourcePulseStrength*Mathf.Sin(t*Mathf.PI));
                if (t >= 1f) _resourcePulseAge = -1f;
            }
            if (IsStage) UpdateStageHud(force: true);
            else SnapCardCountPixels();
            SnapOdysseyLifePixels();
        }

        private void SnapOdysseyLifePixels()
        {
            var camera=Camera.main;
            if(camera==null) return;
            for(int i=0;i<_dotStatuses.Count && i<MaxDots;i++)
            {
                if(_dotStatuses[i].Key != Codes.Restored.OdysseyEnemyTrait.LivesKey) continue;
                var rect=_dots[i].rectTransform;
                float unit=camera.orthographicSize*2f/Screen.height;
                rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);
                rect.sizeDelta=new Vector2(14f*unit/rect.lossyScale.x,14f*unit/rect.lossyScale.y);
                rect.anchoredPosition=Vector2.zero;
                Vector3 pixel=camera.WorldToScreenPoint(rect.position);
                pixel.x=Mathf.Round(pixel.x); pixel.y=Mathf.Round(pixel.y);
                rect.position=camera.ScreenToWorldPoint(pixel);
            }
        }

        private void SnapCardCountPixels()
        {
            var camera = Camera.main;
            if (camera == null) return;
            for(int i=0;i<MaxDots;i++)
            {
                var image = _dotCounts[i];
                if(image == null || !image.enabled || _dotStackCounts[i] < 0) continue;
                image.sprite = StatusIcons.PixelStackDigit(_dotStackCounts[i], i < _dotStatuses.Count && _dotStatuses[i].IsBattleRule);
                var rect = image.rectTransform;
                float unit = camera.orthographicSize*2f/Screen.height;
                rect.anchorMin=rect.anchorMax=new Vector2(.5f,.5f);
                rect.pivot=new Vector2(.5f,.5f);
                rect.sizeDelta=new Vector2(image.sprite.rect.width*unit/rect.lossyScale.x,7f*unit/rect.lossyScale.y);
                rect.anchoredPosition=Vector2.zero;
                Vector3 pixel=camera.WorldToScreenPoint(rect.position);
                pixel.x=Mathf.Round(pixel.x-image.sprite.rect.width*.5f)+image.sprite.rect.width*.5f;
                pixel.y=Mathf.Round(pixel.y-3.5f)+3.5f;
                rect.position=camera.ScreenToWorldPoint(pixel);
            }
        }

        /// <summary>기존 적의 원화·하단 정보판 구조를 모든 진영에서 공통으로 사용한다.</summary>
        private void ApplyBattleInformationLayout()
        {
            if (_unit != null && _unit.IsBench && _nameLabel != null)
            {
                _nameLabel.enabled = Cell.PlacementModeActive;
                _nameLabel.text = _unit.UnitName;
                if (_benchNewLabel == null)
                {
                    _benchNewLabel = NewLabel("BenchNew", FontStyles.Bold, TextAlignmentOptions.Center);
                    _benchNewLabel.text = "NEW";
                    _benchNewLabel.color = new Color(.30f,.12f,.02f);
                    _benchNewLabel.outlineColor = Color.white;
                    _benchNewLabel.outlineWidth = 0f;
                    _benchNamePlate = VfxSpace.NewSprite(_body, "BenchNamePlate", UIShapes.RoundedRect(18,Color.white), new Color(.92f,.96f,1f,.93f),0,0);
                    _benchNewPlate = VfxSpace.NewSprite(_body, "BenchNewPlate", UIShapes.RoundedRect(18,Color.white), new Color(1f,.89f,.65f,.97f),0,0);
                    _benchNamePlate.drawMode = _benchNewPlate.drawMode = SpriteDrawMode.Sliced;
                }
                _benchNewLabel.enabled = Cell.PlacementModeActive && GameManager.Instance.IsNewRecruit(_unit);
                PlaceLabel(_benchNewLabel, new Vector2(-_cardSize * .28f, _cardSize * .52f), new Vector2(_cardSize * .6f,_cardSize * .24f),_cardSize * 1.3f);
                var badgeRenderer = _benchNewLabel.GetComponent<MeshRenderer>();
                badgeRenderer.sortingLayerID = _nameLabel.renderer.sortingLayerID;
                badgeRenderer.sortingOrder = _nameLabel.renderer.sortingOrder + 1;
                _benchNamePlate.enabled = Cell.PlacementModeActive;
                _benchNewPlate.enabled = _benchNewLabel.enabled;
                _benchNamePlate.transform.localPosition = new Vector3(0f,-_cardSize*.60f,0f);
                _benchNewPlate.transform.localPosition = new Vector3(-_cardSize*.28f,_cardSize*.52f,0f);
                _benchNamePlate.size = new Vector2(_cardSize*.94f,_cardSize*.25f);
                _benchNewPlate.size = new Vector2(_cardSize*.48f,_cardSize*.23f);
                _benchNamePlate.sortingLayerID = _benchNewPlate.sortingLayerID = badgeRenderer.sortingLayerID;
                _benchNamePlate.sortingOrder = _benchNewPlate.sortingOrder = _nameLabel.renderer.sortingOrder - 1;
                PlaceLabel(_nameLabel, new Vector2(0f, -_cardSize * .60f), new Vector2(_cardSize * 1.5f, _cardSize * .26f), _cardSize * 1.65f);
                _nameLabel.enableAutoSizing = false;
                _nameLabel.color = new Color(.10f,.16f,.25f,1f);
                _nameLabel.alignment = TextAlignmentOptions.Center;
                _nameLabel.outlineColor = new Color(1f,1f,1f,.9f);
                _nameLabel.outlineWidth = 0f;
                bool benchVisible = Cell.PlacementModeActive;
                _bottomGlass.SetActive(benchVisible);
                _hpLabel.gameObject.SetActive(benchVisible);
                _hpLabel.enabled = benchVisible;
                _hpLabel.text = $"{Mathf.Max(0,_unit.HpCurr):N0}";
                _hpFill.enabled = _unit.HpCurr > 0;
                SetSpan(_hpFill.rectTransform,0f,_unit.HpMax > 0 ? Mathf.Clamp01((float)_unit.HpCurr/_unit.HpMax) : 0f);
                _actionTrack.gameObject.SetActive(false);
                _ultRoot.gameObject.SetActive(benchVisible);
                _orbGroup.alpha = 1f;
                RefreshUltimateRingColor();
                _ultRearFill.enabled = _ultFillLight.enabled = _ultFillShade.enabled = false;
                _ultGlass.enabled = _ultRearWave.enabled = _ultWave.enabled = false;
                _ultReadyGlow.color = _ultReadyRing.color = Color.clear;
                _ultFill.fillAmount = 0f;
                _ultOutline.color = RingIdle;
                return;
            }
            if (_benchNewLabel != null) _benchNewLabel.enabled = false;
            if (_benchNamePlate != null) _benchNamePlate.enabled = false;
            if (_benchNewPlate != null) _benchNewPlate.enabled = false;
            if (_nameLabel != null) _nameLabel.enabled = false;
            if (_unit == null || !_combatHud) return;
            if (_orbGroup != null) _orbGroup.alpha = _alpha;
            if (_group != null) _group.alpha = _alpha;
            if (_nameLabel != null) _nameLabel.enabled = false;
            if (_hpLabel != null) _hpLabel.enabled = true;
            // 고유 자원의 표시·문구는 RefreshResourceBadge 한 곳에서 정한다.
            // 일반 마나 충전량은 원형 게이지만 사용하며 매 프레임 글자로 덮어쓰지 않는다.
        }

        private void AdvanceHpDamageTrail(float dt)
        {
            if (_hpDamageTrail == null || _observedHpRatio < 0f) return;
            if (Time.timeScale > 0f && _combatHud)
            {
                float step = Mathf.Max(0f, dt);
                float held = Mathf.Min(_hpTrailHold, step);
                _hpTrailHold -= held;
                _hpTrailRatio = Mathf.MoveTowards(_hpTrailRatio, _observedHpRatio, _hpTrailSpeed * (step - held));
            }
            DrawHpDamageTrail();
        }

        private void DrawHpDamageTrail()
        {
            if (_hpDamageTrail == null) return;
            SetSpan(_hpDamageTrail.rectTransform, 0f, Mathf.Max(_observedHpRatio, _hpTrailRatio));
            _hpDamageTrail.enabled = _combatHud && _hpTrailRatio > _observedHpRatio + .0001f;
        }

        private void AdvanceSupportHudPulse(float dt)
        {
            if (_supportHudPulseAge < 0f || _supportHudPulseTarget == null) return;
            if (Time.timeScale > 0f) _supportHudPulseAge += Mathf.Max(0f, dt);
            float t = Mathf.Clamp01(_supportHudPulseAge / SupportHudPulseDuration);
            // 게이지 가로 폭은 유지한다. 폭까지 늘리면 카드 양옆으로 HP 선이 튀어나온다.
            float wave = Mathf.Sin(t * Mathf.PI);
            // Stage 상태 줄의18px 규격과 알약 크기는 유지하고 획득 색 강조만 쓴다.
            bool stageChip=IsStage&&Array.IndexOf(_dotRims,_supportHudPulseImage)>=0;
            _supportHudPulseTarget.localScale = stageChip?Vector3.one:new Vector3(1f,1f+.18f*wave,1f);
            if (_supportHudPulseImage != null)
                _supportHudPulseImage.color = Color.Lerp(Color.Lerp(_supportHudPulseBaseColor,Color.white,.24f),_supportHudPulseBaseColor,t);
            if (t < 1f) return;
            _supportHudPulseTarget.localScale = Vector3.one;
            if (_supportHudPulseImage != null) _supportHudPulseImage.color = _supportHudPulseBaseColor;
            _supportHudPulseAge = -1f;
            _supportHudPulseTarget = null;
            _supportHudPulseImage = null;
        }

        private void AdvanceActionGatePulse(float dt)
        {
            ActionGatePulseStrength = 0f;
            if (_actionGateRim == null) return;
            if (_actionGatePulseAge >= 0f && _combatHud && _unit != null && _unit.isActive)
            {
                if (Time.timeScale > 0f) _actionGatePulseAge += Mathf.Max(0f, dt);
                float t = Mathf.Clamp01(_actionGatePulseAge / .58f);
                ActionGatePulseStrength = Mathf.Sin(t * Mathf.PI);
                if (t >= 1f) _actionGatePulseAge = -1f;
            }
            else _actionGatePulseAge = -1f;
            _actionGateRim.color = new Color(_actionGateAccent.r, _actionGateAccent.g,
                _actionGateAccent.b, .86f * ActionGatePulseStrength);
        }

        /// <summary>
        /// 카메라가 여러 카드를 담느라 멀어지면 화면 픽셀 기준으로 한 단계 큰 HUD를 쓴다.
        /// 진입/이탈 문턱을 다르게 둬 카메라 보간 중 레이아웃이 깜빡이지 않게 한다.
        /// </summary>
        private void UpdateHudLod()
        {
            if (IsStage) return;
            if (!_combatHud || Time.frameCount % 10 != 0) return;
            Camera camera = Camera.main;
            if (camera == null) return;

            Vector3 half = _body.right * (_cardSize * 0.5f);
            float screenWidth = Vector2.Distance(
                camera.WorldToScreenPoint(CenterWorld - half),
                camera.WorldToScreenPoint(CenterWorld + half));
            bool compact = _compactHud ? screenWidth < 300f : screenWidth < 260f;
            float pixelScale = compact ? Mathf.Clamp(260f / Mathf.Max(1f, screenWidth), 1f, 1.14f) : 1f;
            bool scaleChanged = Mathf.Abs(pixelScale - _hudPixelScale) >= 0.025f;
            _hudPixelScale = pixelScale;
            ApplyHudLod(compact, scaleChanged);
        }

        private void ApplyHudLod(bool compact, bool force = false)
        {
            if (_stageHudActive) return;
            if (!force && _hudLodInitialized && _compactHud == compact) return;
            _hudLodInitialized = true;
            _compactHud = compact;
            _visibleDotSlots = compact ? CompactStatusIconCount + 1 : MaxDots;

            float size = compact ? 8.6f * _hudPixelScale : 10f;
            float gap = compact ? size + 6f * _hudPixelScale : DotGap;
            float top = DotTop;
            // 상태 숫자 배지는 확대된 카드에서도 화면 13px를 유지한다.
            float pixelsPerUnit = Camera.main != null ? Screen.height / (2f * Camera.main.orthographicSize) * _dotBacks[0].transform.lossyScale.x : 2f;
            float countSize = 13f / Mathf.Max(.001f, pixelsPerUnit);
            float iconRatio = compact ? 0.74f : DotIconRatio;
            for (int i = 0; i < MaxDots; i++)
            {
                Place(_dotBacks[i].rectTransform, 6f + i * gap, top - GlassTop, size, size);
                float inset = size * (1f - iconRatio) * 0.5f;
                UIBuild.Stretch(_dots[i].rectTransform, inset, inset);
                _dotArrows[i].rectTransform.sizeDelta = new Vector2(size * 0.43f, size * 0.43f);
                _dotArrows[i].rectTransform.anchoredPosition = new Vector2(size * .18f, size * .18f);
                _dotCountBacks[i].rectTransform.sizeDelta = new Vector2(countSize, countSize);
                UIBuild.Stretch(_dotCounts[i].rectTransform, countSize * (2.5f / 13f), countSize * (2.5f / 13f));
                _dotCountBacks[i].rectTransform.anchoredPosition = new Vector2(countSize * .65f, -2f);
            }

            if (_cardSize > 0f)
            {
                LayOutNameLabel(_cardSize, compact);
                LayOutHpLabel(_cardSize, compact);
                LayOutResourceBadgeText(_cardSize);
            }
            if (_unit != null && _combatHud) RefreshStatusDots();
        }

        /// <summary>
        /// 정적인 수위로 충전 비율을 표시하고 장식 파동이나 회전을 겹치지 않는다.
        /// </summary>
        private void AnimateHud()
        {
            if (_stageHudActive) return;
            if (!_combatHud || _ultRoot == null || !_ultRoot.gameObject.activeInHierarchy) return;

            // 원형 자체의 스프라이트만 채운다. 월드 HUD의 직사각 그라데이션은 일부
            // 렌더 순서에서 마스크 밖으로 비쳐 원 뒤에 사각 얼룩을 만들 수 있다.
            _ultRearFill.enabled = _ultFillLight.enabled = _ultFillShade.enabled = false;
            _ultGlass.enabled = false;
            _ultRearWave.enabled = _ultWave.enabled = false;
            RefreshUltimateReady(_ultReady);
            return;
        }

        private void AdvanceReaction(float dt)
        {
            if (dt <= 0f) return;

            float airborneTarget = _unit != null && _unit.HasStatusKey(Effects.Negative.ControlStatuses.AirborneKey)
                ? AirborneLiftHeight : 0f;
            _airborneLift = Mathf.MoveTowards(_airborneLift, airborneTarget, dt * 0.8f);

            _flash = Mathf.Max(0f, _flash - dt / FlashTime);
            _punch = Mathf.Max(0f, _punch - dt / PunchTime);
            _recoil = Mathf.Max(0f, _recoil - dt / PunchTime);
            _hitSquash = Mathf.Max(0f, _hitSquash - dt / (PunchTime * 0.8f));
            _shake = Mathf.Max(0f, _shake - dt / ShakeTime);
            _lunge = Mathf.Max(0f, _lunge - dt / LungeTime);
            if(_rangedDrawAge>=0f)
            {
                // 시작 전의 긴 프레임 시간을 새 모션에 더하면 당김을 통째로 건너뛴다.
                _rangedDrawAge=Mathf.Max(0f,Time.time-_rangedDrawStartedAt);
                if(_rangedDrawAge>=_rangedDrawRelease+.16f||_unit==null||!_unit.isActive)_rangedDrawAge=-1f;
            }
            _vfxKick = Mathf.Max(0f, _vfxKick - dt / VfxKickTime);
            if (_vfxKick <= 0f) _vfxKickStrength = 0f;
            if (_vfxLightDuration > 0f)
            {
                _vfxLightAge += dt;
                if (_vfxLightAge >= _vfxLightDuration)
                {
                    _vfxLightAge = 0f;
                    _vfxLightDuration = 0f;
                    _vfxLightPeak = 0f;
                }
            }

            if (_landingAge >= 0f)
            {
                _landingAge += dt;
                float k = Mathf.Clamp01(_landingAge / LandingTime);
                // 찌그러졌다가 한 번 튕겨 돌아온다.
                float spring = Mathf.Exp(-7f * k) * Mathf.Cos(k * Mathf.PI * 2f);
                _squash = new Vector2(1f + 0.018f * spring, 1f - 0.018f * spring);
                if (k >= 1f)
                {
                    _landingAge = -1f;
                    _squash = Vector2.one;
                }
            }
        }

        private void ApplyTransforms()
        {
            if (_body == null) return;
            float s = IsStage ? StageFigure.BaseWorldHeight : _cardSize;

            // 루트 — 돌진 등 월드 이동. 칸의 배율을 되돌려 월드 거리 그대로 움직인다.
            transform.localPosition = transform.parent != null
                ? transform.parent.InverseTransformVector(_motionOffset)
                : _motionOffset;

            // 몸체 — 들림 · 기울기 · 찌그러짐 · 피격 반응
            float lift = Mathf.Max(0f, _lift);
            float scale = (1f + 0.035f * Mathf.Min(1f, lift) + PunchAmount * _punch) * (1f + 0.12f * Mathf.Max(0f, lift - 1f));
            Vector3 offset = new(0f, s * (0.09f * lift + _airborneLift), 0f);
            offset += new Vector3(-_facing * (IsStage ? StageMotion(12f, 20f) : RecoilDistance * s) * _recoil, 0f, 0f);
            float lungeShape = Mathf.Sin(Mathf.PI * (1f - _lunge));
            offset += _lungeDirection * (IsStage ? StageMotion(36f, 48f) : LungeDistance * s) * lungeShape * (_lunge > 0f ? 1f : 0f);
            float kickShape = Mathf.Sin(Mathf.PI * (1f - _vfxKick));
            offset += _vfxKickDirection * VfxKickDistance * s * kickShape * _vfxKickStrength;
            float draw=0f,release=0f;
            if(_rangedDrawAge>=0f)
            {
                if(_rangedDrawAge<_rangedDrawRelease)draw=Mathf.Sin(_rangedDrawAge/_rangedDrawRelease*Mathf.PI*.5f);
                else
                {
                    float releaseAge=_rangedDrawAge-_rangedDrawRelease;
                    // 놓는 순간에도 최대 당김에서 이어져야 발사점이 한 프레임 뒤에 남지 않는다.
                    draw=1f-Mathf.SmoothStep(0f,1f,Mathf.Clamp01(releaseAge/.055f));
                    release=Mathf.Sin(Mathf.Clamp01(releaseAge/.16f)*Mathf.PI);
                }
                // 위쪽 적을 겨눠도 수평 당김이 사라지지 않게 몸체의 뒤로 당김을 따로 보존한다.
                offset+=new Vector3(Mathf.Sign(_rangedDrawDirection.x)*_rangedDrawStrength*
                    (IsStage ? -StageMotion(12f,20f)*draw+StageMotion(36f,48f)*release : s*(-.18f*draw+.075f*release)),
                    s*_rangedDrawStrength*(.015f*draw+.01f*release),0f);
            }
            if (_shake > 0f)
            {
                float elapsed = (1f - _shake) * ShakeTime;
                float amplitude = ShakeDistance * s * _shakeStrength * _shake * _shake;
                offset.x += Mathf.Sin((elapsed + _shakeSeed) * ShakeFrequency * Mathf.PI * 2f) * amplitude;
                offset.y += Mathf.Sin((elapsed + _shakeSeed) * ShakeFrequency * 0.72f * Mathf.PI * 2f + 1.3f) * amplitude * 0.55f;
            }

            _body.localPosition = offset;
            float drawTilt=Mathf.Sign(_rangedDrawDirection.x)*_rangedDrawStrength*(5f*draw-2f*release);
            _body.localRotation = Quaternion.Euler(0f, 0f, _tilt+drawTilt);
            float hitWidth = 1f - 0.025f * _hitSquash;
            float hitHeight = 1f + 0.020f * _hitSquash;
            _body.localScale = new Vector3(scale * _pointerScale * _squash.x * hitWidth*(1f-.025f*draw), scale * _pointerScale * _squash.y * hitHeight*(1f+.02f*draw), 1f);

            // 돌진의 기울기는 원화의 물성만 말한다. 정보판까지 돌아가면 이름·HP를 읽기 어려우므로
            // 몸체 회전을 같은 양만큼 상쇄하고, 이동·들림·스케일 반동은 그대로 따라간다.
            Quaternion hudCounterRotation = Quaternion.Euler(0f, 0f, -_tilt-drawTilt);
            if (_orbCanvas != null) _orbCanvas.transform.localRotation = hudCounterRotation;
            if (_canvas != null) _canvas.transform.localRotation = hudCounterRotation;
            if (_nameLabel != null) _nameLabel.transform.localRotation = hudCounterRotation;
            if (_hpLabel != null) _hpLabel.transform.localRotation = hudCounterRotation;

            // 그림자 — 바닥에 남아 높이를 말한다. 들릴수록 넓고 옅어진다.
            float spread = 1f + 0.35f * Mathf.Min(2f, lift);
            _shadow.transform.localScale = new Vector3(s * 0.94f * spread, s * 0.15f * spread, 1f);
            _shadow.color = new Color(GroundShadow.r, GroundShadow.g, GroundShadow.b,
                GroundShadow.a * _alpha / spread);

            // 별도 사각 면을 만들지 않고 원화 자체만 잠깐 따뜻하게 변조한다.
            // 스프라이트 알파를 그대로 쓰므로 어두운 배경에서도 피격 피드백이 실루엣 밖으로 새지 않는다.
            if (_portrait != null)
            {
                float warmth = 0.18f * _flash * _flash;
                Color portraitColor = _portrait.color;
                portraitColor.r = 1f;
                portraitColor.g = 1f - warmth * 0.28f;
                portraitColor.b = 1f - warmth;
                if (_vfxLightDuration > 0f && _vfxLightPeak > 0f)
                {
                    float phase = Mathf.Clamp01(_vfxLightAge / _vfxLightDuration);
                    float light = Mathf.Sin(phase * Mathf.PI) * _vfxLightPeak;
                    Color reflected = new(1f,
                        Mathf.Lerp(0.96f, 1f, _vfxLightColor.g),
                        Mathf.Lerp(0.88f, 1f, _vfxLightColor.b), 1f);
                    portraitColor = Color.Lerp(portraitColor, reflected, light);
                }
                // 배율만으로 읽기 어려운 누름을 원화 안의 명도 변화로 보강한다. 테두리는 만들지 않는다.
                float pointerInk = _pointerPressed ? .86f : 1f;
                portraitColor.r *= pointerInk; portraitColor.g *= pointerInk; portraitColor.b *= pointerInk;
                _portrait.color = portraitColor;
            }

            ApplyAlpha();
            if (StageProxy != null)
            {
                _shadow.enabled = false;
                _auraGlow.enabled = false;
                bool acting = ReferenceEquals(GameManager.Instance?.ActionScheduler?.ActingUnit, _unit) || _unit?.isCasting == true;
                Color stageColor = _portrait != null ? _portrait.color : Color.white;
                _stageFigure.ApplyAppearance(stageColor, lift, acting,
                    ElementPalette.ColorFor(_unit?.Element), StageUnitFocus.IsFocused(_unit));
            }
            else if (!IsStage) _auraGlow.enabled = true;
        }

        private float _appliedAlpha = -1f;

        private void ApplyAlpha()
        {
            float alive = _unit == null || (_unit.isActive && _unit.HpCurr > 0) ? 1f : InactiveAlpha;
            float a = _alpha * alive * (_dragPicked ? .30f : 1f);
            // 배치 명판은 매 프레임 갱신되므로 부속 알파도 함께 적용한다.
            _appliedAlpha = a;

            SetAlpha(_portrait, a);
            _orbGroup.alpha = a;
            _group.alpha = a;
            Color nameColor = _nameLabel.color;
            nameColor.a = a;
            _nameLabel.color = nameColor;
            Color hpColor = _hpLabel.color;
            hpColor.a = a;
            _hpLabel.color = hpColor;
            SetAlpha(_benchNamePlate, a * .93f);
            SetAlpha(_benchNewPlate, a * .97f);
            if (_benchNewLabel != null) { var c = _benchNewLabel.color; c.a = a; _benchNewLabel.color = c; }
        }

        private static void SetAlpha(SpriteRenderer renderer, float alpha)
        {
            if (renderer == null) return;
            Color c = renderer.color;
            c.a = alpha;
            renderer.color = c;
        }

        /// <summary>
        /// 행동 중 표시(하단 글라스 바깥 림)와 상태 오라.
        /// </summary>
        private void ApplyAuras()
        {
            if (_unit == null || !_combatHud)
            {
                _actingOutline.enabled = false;
                _auraGlow.color = Color.clear;
                return;
            }

            ActionScheduler scheduler = GameManager.Instance?.ActionScheduler;
            bool acting = scheduler != null && ReferenceEquals(scheduler.ActingUnit, _unit);
            _actingOutline.enabled = acting && !IsStage;

            Color glow = Color.clear;
            foreach (UnitStatus status in _unit.ActiveStatuses)
            {
                if (status?.Effects == null) continue;
                foreach (UnitStatus.EffectInstance instance in status.Effects)
                {
                    if (instance?.EffectObject is not ICardAura aura) continue;
                    if (aura.AuraStyle == CardAuraStyle.Glow && glow.a <= 0f) glow = aura.AuraColor;
                }
            }

            float auraPulse = 0.7f + 0.3f * Mathf.Sin(Time.time * 3.2f);
            _auraGlow.color = glow.a > 0f ? new Color(glow.r, glow.g, glow.b, glow.a * auraPulse * _alpha) : Color.clear;
        }

        private void SetSortBoost(int boost)
        {
            if (_sortBoost == boost) return;
            _sortBoost = boost;
            ApplySorting();
        }

        private void ResetMotion()
        {
            EndContactMotion(_contactTicket);
            _actionGatePulseAge = -1f;
            ActionGatePulseStrength = 0f;
            if (_actionGateRim != null) _actionGateRim.color = Color.clear;
            _flash = _punch = _recoil = _shake = _lunge = 0f;
            _stageUltimate = false;
            _rangedDrawAge=-1f;
            _pointerHovered=_pointerPressed=false; _pointerScale=1f;
            _hitSquash = 0f;
            _vfxLightPeak = 0f;
            _vfxLightAge = 0f;
            _vfxLightDuration = 0f;
            _airborneLift = 0f;
            _motionOffset = Vector3.zero;
            _lift = 0f;
            _tilt = 0f;
            _squash = Vector2.one;
            _alpha = 1f;
            _appliedAlpha = -1f;
            _entryAge = -1f;
            _entryDelay = -1f;
            _landingAge = -1f;
            _entryFxStarted = false;
            _lastHp = -1;
            _observedHpRatio = -1f;
            _observedHpMax = -1;
            _hpTrailRatio = _hpTrailHold = _hpTrailSpeed = 0f;
            if (_hpDamageTrail != null) _hpDamageTrail.enabled = false;
            IsPerformingMotion = false;
            SetSortBoost(0);
            ApplyTransforms();
        }

        private static float EaseOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            float u = 1f - t;
            return 1f - u * u * u;
        }

        private static float EaseInOutQuad(float t)
        {
            t = Mathf.Clamp01(t);
            return t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) * 0.5f;
        }

        // ── 조립 헬퍼 ────────────────────────────────────────────────

        /// <summary>
        /// 임포트 설정에 기대지 않고 생성 PNG를 런타임 스프라이트로 읽는다.
        /// </summary>
        private static Sprite HudSprite(string name, Sprite fallback)
        {
            ref Sprite cache = ref _orbGlassSprite;
            if (name == "element_geo_glyph") cache = ref _geoGlyphSprite;
            else if (name == "element_void_glyph") cache = ref _voidGlyphSprite;
            else if (name == "element_neutral_glyph") cache = ref _neutralGlyphSprite;

            if (cache != null) return cache;
            Texture2D texture = Resources.Load<Texture2D>("UI/CardHud/" + name);
            if (texture == null) return fallback;

            cache = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, Vector4.zero, false);
            cache.name = "CardHud_" + name;
            cache.hideFlags = HideFlags.HideAndDontSave;
            return cache;
        }

        /// <summary>캐릭터 고유 원소의 모던 선형 글리프. 원소 부착 표식과 같은 도형을 쓴다.</summary>
        private static Sprite UltimateGlyph(Unit unit, BaseEnums.UnitElement element)
        {
            if (element == BaseEnums.UnitElement.None && unit?.HasUnitTag("Void") == true)
                return ModernCombatIcons.Element(BaseEnums.UnitElement.Void);

            return ModernCombatIcons.Element(element);
        }

        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, -y);
        }

        private static Image NewImage(Transform parent, string name, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.sprite = UIShapes.Solid(Color.white);
            image.color = color;
            image.raycastTarget = false;
            RectTransform rect = image.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return image;
        }

        /// <summary>트랙 안에서 [from, to] 구간만 차지하게 만든다. 보호막을 체력 오른쪽에서 시작시키려고 앵커를 쓴다.</summary>
        private static void SetSpan(RectTransform rect, float from, float to)
        {
            from = Mathf.Clamp01(from);
            to = Mathf.Clamp01(Mathf.Max(from, to));
            rect.anchorMin = new Vector2(from, 0f);
            rect.anchorMax = new Vector2(to, 1f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
