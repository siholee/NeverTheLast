using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Effects.Base;
using Helpers;
using Managers;
using UnityEngine;
using Random = Combat.CombatRandom;

namespace Entities
{
    /// <summary>
    /// 전장의 유닛 한 명 — 아군이든 적이든 같은 클래스다.
    ///
    /// 2026-09 전면 개편으로 다시 썼다. 바뀐 뼈대:
    ///   · 스탯은 여덟(<see cref="BaseEnums.StatType"/>). 기초값 + 성장치 × (레벨 − 1), 훈련 강화는 없다.
    ///   · 피해는 <b>공격자 레벨 기준</b> 경감 — 받는 피해 = 피해 × K / (K + 방어 스탯).
    ///     대부분의 피해는 방어력, 지속피해 · 원소 반응은 특수방어력, 고정 피해는 경감 없음.
    ///   · 궁극기 마나는 <b>행동과 피격</b>으로 찬다. 아군의 일반행동은 파티에 마나를 배분한다.
    ///   · 옛 캐릭터 전용 체계(내구 · 중량 · 시약 · 레벨 해금 패시브)는 걷어냈다.
    /// </summary>
    public partial class Unit : MonoBehaviour
    {
        /// <summary>모든 진영의 사망을 관찰하는 전역 이벤트. (쓰러진 쪽, 공격자)</summary>
        public static event Action<Unit, Unit> AnyUnitDied;
        /// <summary>해로운 상태가 실제로 적용되거나 지속시간이 갱신된 순간. (부여자, 대상, 상태)</summary>
        public static event Action<Unit, Unit, Status.UnitStatus> AnyNegativeStatusGranted;
        /// <summary>어느 유닛이든 실제 피해를 가한 순간.</summary>
        public static event Action<DamageResolvedContext> AnyDamageDealt;
        /// <summary>
        /// 어느 유닛이든 피해를 받기 <b>직전</b>(경감 · 보호막 처리 전). (피격자, 피해 정보)
        /// 보호막이 흡수하기 전 상태를 봐야 하는 효과(세이의 '빅뱅')가 듣는다.
        /// </summary>
        public static event Action<Unit, DamageContext> AnyDamageIncoming;
        /// <summary>원소 반응이 일어났음을 알린다. (반응을 일으킨 쪽, 대상, 반응 이름)</summary>
        public static event Action<Unit, Unit, string> AnyElementalReaction;
        public static event Action<ElementalReactionContext> AnyElementalReactionResolved;
        /// <summary>원소가 부착될 때 발행한다. (부여자, 대상, 부여 원소)</summary>
        public static event Action<Unit, Unit, BaseEnums.UnitElement> AnyCombatElementGranted;
        /// <summary>영구 중첩이 정수로 늘어난 순간. (보유자, 키, 이번에 늘어난 정수량)</summary>
        public static event Action<Unit, string, int> AnyPermanentStackGained;
        /// <summary>전투 치유가 들어간 순간. (대상, 치유자, 실제 회복량, 최대 체력을 넘겨 버려진 양)</summary>
        public static event Action<Unit, Unit, int, int> AnyHealed;
        /// <summary>보호막이 생긴 순간. (대상, 부여자, 실제 보호막량)</summary>
        public static event Action<Unit, Unit, int> AnyShieldGranted;
        /// <summary>보호막 조건 스탯을 생성·소진·외부 제거 직후 갱신한다.</summary>
        public static event Action<Unit> AnyShieldChanged;
        /// <summary>
        /// 상태가 새로 붙거나 떨어진 순간(보유자, 상태, 붙었는가). 지속시간 연장·갱신은 알리지 않는다.
        /// 바깥 호출(Add · Remove · TickTurn)이 끝난 뒤에 불리므로 받는 쪽이 같은 유닛의 상태를 고쳐도 안전하다.
        /// 라운드 종료의 일괄 정리(ClearAll)는 알리지 않는다 — 구독자도 같은 시점에 정리된다.
        /// </summary>
        public static event Action<Unit, Status.UnitStatus, bool> AnyStatusChanged;
        /// <summary>
        /// 궁극기가 <b>실제로</b> 시전된 순간(대상이 없어 자원을 지키고 취소한 경우는 오지 않는다).
        /// 상시형 궁극기의 라운드 시작 가동도 오지 않는다. "아군이 궁극기를 마치면"은 이것과
        /// <see cref="ActionScheduler.AnyActionFinished"/>(Ultimate)를 함께 봐야 시전 도중 사망을 가른다(아그니).
        /// </summary>
        public static event Action<Unit> AnyUltimateCast;
        public static event Action<Unit> AnyAttributesUpdated;
        /// <summary>실제로 소비한 마나. 지연형 초월기도 첫 효과 확정 직전에 한 번 발행한다.</summary>
        public static event Action<Unit, int> AnyUltimateManaSpent;

        /// <summary>
        /// 보상 코드 칸 수. 옛 장비 슬롯 7종(머리 · 목걸이 · 갑옷 · 반지 · 신발 · 주무기 · 보조)의 자리를 코드가 물려받았다
        /// (Detail_17 §2.1). 고유 특성 · 일반 · 초월기는 칸을 쓰지 않는다.
        /// </summary>
        public const int RewardCodeSlotCount = 7;

        // ── 궁극기 마나 ─────────────────────────────────────────────
        /// <summary>아군 시전자가 일반행동을 마쳤을 때 자신이 얻는 기본 마나.</summary>
        public const int ManaPerNormalAction = 12;
        public const int ManaPerSameElementAllyAction = 7;
        public const int ManaPerOtherAllyAction = 2;
        public const int EnemyManaPerNormalAction = 20;
        /// <summary>피해를 받을 때 얻는 마나. 지속피해는 세지 않는다.</summary>
        public const int ManaPerHitTaken = 5;
        /// <summary>적을 처치했을 때 얻는 마나.</summary>
        public const int ManaPerKill = 10;
        /// <summary>유닛 데이터가 최대 마나를 적지 않았을 때 쓰는 값.</summary>
        public const int DefaultManaMax = 100;

        /// <summary>원소 부착 기본 지속 <b>턴</b> 수. 부착된 유닛의 턴으로 센다.</summary>
        public const int CommonElementAuraDuration = 5;

        // 레벨업 EXP 곡선: Lv N → N+1 에 필요한 EXP = Base + PerLevel × (N − 1)
        public const int ExpBaseRequirement = 100;
        public const int ExpRequirementPerLevel = 28;

        public bool isActive;
        private bool _deathInProgress;
        internal bool IsDying => _deathInProgress;

        // ── 식별 ─────────────────────────────────────────────────
        [SerializeField] private int id;
        [SerializeField] private bool isEnemy;
        [SerializeField] private string unitName;
        [SerializeField] private string element;
        [SerializeField] private string vfxColor;
        [SerializeField] private string vfxClass;
        [SerializeField] private List<string> unitTags = new();
        [SerializeField] private List<string> archetypeTags = new();
        // 적 등급(normal / elite / boss). 아군은 비어 있다.
        [SerializeField] private string unitTier = "";
        [SerializeField] private int level = 1;
        [SerializeField] private int exp;
        [SerializeField] private int roundDamageDealt;
        [SerializeField] private int untargetableSourceCount;

        public int ID { get => id; protected set => id = value; }
        public bool IsEnemy { get => isEnemy; protected set => isEnemy = value; }
        public string UnitName { get => unitName; protected set => unitName = value; }
        public string Element { get => element; protected set => element = value; }
        public string VfxColorHex => vfxColor ?? "";
        public string VfxClass => vfxClass ?? "";
        public IReadOnlyList<string> UnitTags => unitTags;
        /// <summary>전투 성향 UI 태그(신속 · 지원 · 방어 등). 적은 비어 있다.</summary>
        public IReadOnlyList<string> ArchetypeTags => archetypeTags;
        /// <summary>데이터가 정한 선제 반격 기회의 기초 최대치. 보정이 생겨도 코드에 상한을 두지 않는다.</summary>
        public int CounterUsesBase { get; private set; }
        public bool HasArchetypeTag(string tag)
            => !string.IsNullOrWhiteSpace(tag) && archetypeTags.Any(value =>
                string.Equals(value, tag, StringComparison.OrdinalIgnoreCase));
        /// <summary>적 등급. 아군은 빈 문자열이다.</summary>
        public string UnitTier => unitTier ?? "";
        /// <summary>유닛 레벨. 적은 현재 스테이지가, 아군은 누적 EXP가 결정한다.</summary>
        public int Level { get => level; protected set => level = Mathf.Max(1, value); }
        public int Exp { get => exp; protected set => exp = value; }
        public bool IsLegionCommander => IsEnemy && ID == 13004;
        public bool IsUntargetable => untargetableSourceCount > 0 || IsLegionCommander;
        /// <summary>이번 라운드에 이 유닛이 실제로 가한 누적 피해.</summary>
        public int RoundDamageDealt { get => roundDamageDealt; private set => roundDamageDealt = value; }

        /// <summary>서 있는 칸. 대기석이면 yPos가 0 이하다.</summary>
        public Cell currentCell;
        public bool IsBench => currentCell != null && currentCell.yPos <= 0;

        /// <summary>
        /// <b>전장에 서 있는가.</b> 대상 지정 · 행동 순서 · 필드 판정이 모두 이 하나를 본다.
        /// 대상 지정 가능 여부(<see cref="IsUntargetable"/>)는 따로 본다.
        /// </summary>
        public bool IsOnField => isActive && (IsSummon
            ? SummonOwner != null && SummonOwner.IsOnField
            : currentCell != null && currentCell.yPos > 0 && currentCell.isOccupied);

        // ── 소환수 ───────────────────────────────────────────────
        // 소환수는 칸을 차지하지 않고 GridManager.summonList에만 있다(Detail_03 §4.7).
        // 그래서 아군 · 적 목록을 도는 전멸 판정 · 스냅샷 · 대상 지정이 소환수를 모른다.

        /// <summary>이 유닛을 부른 소환자. 소환수가 아니면 null.</summary>
        public Unit SummonOwner { get; private set; }
        private float _damageOutputMultiplier = 1f;
        private float _damageWithoutGateMultiplier = 1f;
        private float _roundGateDamageMultiplier = 1f;
        public bool IsSummon => SummonOwner != null;
        /// <summary>소환수의 정체(분신 등). 소환자 코드가 상한 · 넘침을 셀 때 쓴다.</summary>
        public string SummonKind { get; private set; } = "";
        public Sprite SummonPortraitOverride { get; private set; }
        /// <summary>스케줄러의 행동 순서에 끼는가. 소환자 코드가 지시할 때만 움직이는 소환수는 false.</summary>
        public bool TakesScheduledTurns { get; private set; } = true;

        // ── 스탯 ─────────────────────────────────────────────────
        [SerializeField] private UnitStats stats = new();
        public UnitStats Stats => stats;

        // 레벨과 상태 효과를 반영한 최종 스탯 캐시. AttributesUpdate가 채운다.
        private readonly float[] _finalStats = new float[UnitStats.StatCount];

        [SerializeField] private int hpCurr;
        [SerializeField] private int hpMax;
        [SerializeField] private int manaCurr;
        [SerializeField] private int manaMax = DefaultManaMax;
        [SerializeField] private int manaMaxBase = DefaultManaMax;
        [SerializeField] private BaseEnums.UltimateResourceType ultimateResourceType = BaseEnums.UltimateResourceType.Mana;
        [SerializeField] private string ultimateResourceName = "마나";
        [SerializeField] private int shieldMax;
        [SerializeField] private int shieldCurr;

        public int HpCurr { get => hpCurr; protected set => hpCurr = value; }
        public int HpMax { get => hpMax; protected set => hpMax = value; }
        public int LivesRemaining { get; private set; } = 1;
        public int ManaCurr { get => manaCurr; protected set => manaCurr = value; }
        public int ManaMax { get => manaMax; protected set => manaMax = value; }
        public int UltimateManaRequired => _commandUltimate?.preserveRemainingMana == true ? Mathf.Max(1, _commandUltimate.amount) : ManaMax;
        public BaseEnums.UltimateResourceType UltimateResourceType => ultimateResourceType;
        public string UltimateResourceName => ultimateResourceName;
        public int ShieldMax { get => shieldMax; protected set => shieldMax = value; }
        public int ShieldCurr { get => shieldCurr; protected set => shieldCurr = value; }

        /// <summary>레벨과 상태 효과를 반영한 최종 스탯.</summary>
        public float StatValue(BaseEnums.StatType stat)
        {
            float value = _finalStats[(int)stat];
            if (stat != BaseEnums.StatType.Attack) return value;
            float bonus = StatusController.SumActionAttackBonus(this);
            return value * Mathf.Max(0f, 1f + bonus);
        }

        /// <summary>레벨만 반영한 기초 스탯(효과 전). 캐릭터 시트의 "기초"에 쓴다.</summary>
        public float BaseStat(BaseEnums.StatType stat) => stats.LeveledBase(stat);

        public int AtkCurr => Mathf.RoundToInt(StatValue(BaseEnums.StatType.Attack));
        public int SpAtkCurr => Mathf.RoundToInt(StatValue(BaseEnums.StatType.SpecialAttack));
        public int DefCurr => Mathf.RoundToInt(StatValue(BaseEnums.StatType.Defense));
        public int SpDefCurr => Mathf.RoundToInt(StatValue(BaseEnums.StatType.SpecialDefense));
        public float SpeedCurr => Mathf.Max(1f, StatValue(BaseEnums.StatType.Speed));
        public float CritChanceCurr => Mathf.Clamp01(StatValue(BaseEnums.StatType.CritRate));
        /// <summary>치명타가 터졌을 때 곱하는 배율 = 1 + 치명타 피해.</summary>
        public float CritMultiplierCurr => 1f + Mathf.Max(0f, StatValue(BaseEnums.StatType.CritDamage));
        public float ManaEfficiencyCurr { get; private set; } = 1f;

        public bool isCasting; // 코드 시전 중
        public bool isControlled; // 행동 불가 상태
        /// <summary>남은 행동 불가 <b>턴</b> 수. 자기 턴이 올 때마다 1씩 줄고 그 턴의 행동을 건너뛴다.</summary>
        public int controlTurns;

        /// <summary>일반행동이 지금 노리고 있는 대상. 우선도가 같으면 이 대상을 계속 친다.</summary>
        public Unit currentNormalTarget;

        // 타겟팅 우선도 (-3 ~ 3, 높을수록 먼저 노려진다)
        [SerializeField] private int priority;
        public int CommandPriority => priority + StatusController.SumTargetPriorityModifier(this);
        public int Priority
        {
            get
            {
                // 양 진영 모두 중앙에 가까운 열(|x| == 1)이 전열이다. 전열에 선 것 자체가 우선도 +1이다.
                int frontline = currentCell != null && currentCell.yPos > 0 && Mathf.Abs(currentCell.xPos) == 1 ? 1 : 0;
                int modifier = StatusController.SumTargetPriorityModifier(this);
                modifier = frontline + modifier;
                return Mathf.Clamp(priority + modifier, -3, 3);
            }
            set => priority = Mathf.Clamp(value, -3, 3);
        }

        // ── 코드 · 상태 ─────────────────────────────────────────────
        protected readonly UnitStatusController StatusController = new();
        internal void RemoveBattleRuleStatus(string key) => StatusController.RemoveBattleRule(key);
        /// <summary>[0] = 고유 특성. 이후는 사건 · 보상으로 얻은 영구 패시브.</summary>
        protected List<PassiveCode> PassiveCodes = new();
        protected NormalCode NormalCode;
        protected SpecialCode SpecialCode;
        protected UltimateCode UltimateCode;
        [SerializeField] private List<int> grantedPassiveCodeIds = new();
        private List<int> rewardCodeSlots = Enumerable.Repeat(0, RewardCodeSlotCount).ToList();
        private List<int> storedRewardCodeIds = new();

        public NormalCode ActiveNormalCode => NormalCode;
        public SpecialCode ActiveSpecialCode => SpecialCode;
        public UltimateCode ActiveUltimateCode => UltimateCode;
        public bool HasSpecialAction => SpecialCode != null;
        /// <summary>상태 효과에 의해 이 유닛을 소환수로 간주하는가.</summary>
        public bool CountsAsSummon => ActiveEffectObjects().Any(effect => effect.CountsAsSummon(this));
        public IReadOnlyList<PassiveCode> ActivePassiveCodes => PassiveCodes;
        public IReadOnlyList<int> GrantedPassiveCodeIds => grantedPassiveCodeIds;
        /// <summary>현재 걸린 상태(버프/디버프) 목록. HUD가 읽는다.</summary>
        public IReadOnlyList<Status.UnitStatus> ActiveStatuses => StatusController.GetLive();

        // ── 원소 ─────────────────────────────────────────────────
        private readonly HashSet<BaseEnums.UnitElement> _combatElements = new();
        /// <summary>실제로 부착되지는 않았지만 <b>판정만</b> 받는 원소(유닛의 고유 원소 등).</summary>
        private readonly HashSet<BaseEnums.UnitElement> _judgementElements = new();
        private readonly Dictionary<BaseEnums.UnitElement, int> _temporaryElementDurations = new();

        // ── 고유 게이지(전투 자원) ─────────────────────────────────
        // 세이의 '창세의 결정'처럼 코드가 쓰는 이름 붙은 중첩. 카드가 궁극기 링 옆에 그린다.
        private readonly Dictionary<string, int> _combatResources = new();
        private readonly Dictionary<string, int> _combatResourceMaximums = new();
        // Dictionary의 열거 순서는 보장되지 않는다. "대표 자원 하나"를 뽑는 UI가 흔들리지 않게 순서를 따로 든다.
        private readonly List<string> _combatResourceOrder = new();
        public IReadOnlyList<string> CombatResourceIds => _combatResourceOrder;

        // ── 영구 중첩 ───────────────────────────────────────────
        // 런이 끝날 때까지 남는 유닛별 카운터(아누비스의 영혼 등, Detail_03 §3.1).
        // 라운드 종료 복원이 아군을 새로 세우므로 반드시 UnitSaveData를 거쳐 옮긴다.
        private readonly Dictionary<string, int> _permanentStacks = new();
        private readonly Dictionary<string, float> _permanentStackFractions = new();

        private int _baseNormalCodeId;
        private int _baseUltimateCodeId;

        // 이벤트
        private Dictionary<BaseEnums.UnitEventType, Delegate> _eventDict = new();

        /// <summary>
        /// 초상화 스프라이트를 가리키는 값. <b>해석에 성공하면 전체 경로, 실패하면 키 그대로</b>다.
        /// 어느 쪽이든 <see cref="SpriteResource.LoadPortrait(string)"/>에 그대로 넘길 수 있다.
        /// </summary>
        public string PortraitPath;

        private void Awake()
        {
            _eventDict = new Dictionary<BaseEnums.UnitEventType, Delegate>();
            InitializeStatusController();
        }

        private void InitializeStatusController()
        {
            stats.Initialize(this);
            StatusController.Initialize(this, AttributesUpdate, NotifyBeneficialEffectReceived, NotifyNegativeStatusGranted);
        }

        // ══════════════════════════════════════════════════════
        // 생성
        // ══════════════════════════════════════════════════════

        public virtual void Spawn(Cell cell, bool _isEnemy, int _id)
        {
            ActivateUnit();
            InitializeUnit(_isEnemy, _id);
            GameManager.Instance?.ActionScheduler?.Enrage.Apply(this);
            Invoke(BaseEnums.UnitEventType.OnSpawn, new EventContext(this));
        }

        public virtual void InitializeUnit(bool _isEnemy, int _id)
        {
            _deathInProgress = false;
            _eventDict = new Dictionary<BaseEnums.UnitEventType, Delegate>();
            InitializeStatusController();
            PassiveCodes = new List<PassiveCode>();
            grantedPassiveCodeIds = new List<int>();
            rewardCodeSlots = Enumerable.Repeat(0, RewardCodeSlotCount).ToList();
            storedRewardCodeIds = new List<int>();
            ResetRewardGrowth();
            unitTags = new List<string>();
            archetypeTags = new List<string>();
            unitTier = "";
            vfxColor = "";
            vfxClass = "";
            CounterUsesBase = 0;
            _combatElements.Clear();
            _judgementElements.Clear();
            _temporaryElementDurations.Clear();
            ClearToughness();
            LivesRemaining = 1;
            ResetBattleUltimateState();
            _combatResources.Clear();
            _combatResourceMaximums.Clear();
            _combatResourceOrder.Clear();
            _permanentStacks.Clear();
            _permanentStackFractions.Clear();
            untargetableSourceCount = 0;
            ID = _id;
            IsEnemy = _isEnemy;
            if (_id == 0) return;

            LoadData(_isEnemy, _id);
            AttributesUpdate();
            HpCurr = HpMax;
            currentCell?.InitializeHpBar();

            ManaCurr = ultimateResourceType == BaseEnums.UltimateResourceType.Passive ? ManaMax : 0;
            ShieldMax = 0;
            ShieldCurr = 0;
            RefreshView();
            AddListener<EventContext>(BaseEnums.UnitEventType.OnTakingDamage, DefaultTakeDamageEvent);
            AddListener<EventContext>(BaseEnums.UnitEventType.OnRoundStart, DefaultRoundStartEvent);
            AddListener<EventContext>(BaseEnums.UnitEventType.OnRoundEnd, DefaultRoundEndEvent);
            AddListener<EventContext>(BaseEnums.UnitEventType.OnNormalActionResolved, _ => { RecoverNormalActionMana(); Combat.ActionDot.OnNormalResolved(this); });
        }

        protected virtual void LoadData(bool _isEnemy, int _id)
        {
            CombatantData data;
            if (_isEnemy)
            {
                EnemyData enemyData = GameManager.Instance.dataManager.FetchEnemyDataList()?.enemies?
                    .FirstOrDefault(e => e.id == _id);
                if (enemyData == null)
                {
                    Debug.LogError($"Enemy data not found for ID: {_id}");
                    return;
                }
                data = enemyData;
                Level = GameManager.Instance?.RoundManager?.EnemyLevel ?? 1;
                unitTier = enemyData.tier ?? "";
                LivesRemaining = enemyData.LivesAt(Level);
            }
            else
            {
                UnitData unitData = GameManager.Instance.unitDataList.units.FirstOrDefault(e => e.id == _id);
                if (unitData == null)
                {
                    Debug.LogError($"Unit data not found for ID: {_id}");
                    return;
                }
                data = unitData;
                Level = 1;
                archetypeTags = unitData.archetypeTags != null ? new List<string>(unitData.archetypeTags) : new List<string>();
                CounterUsesBase = Mathf.Max(0, unitData.counterUsesBase);
            }

            LoadSprite(data.portrait);
            UnitName = data.name;
            Element = string.IsNullOrWhiteSpace(data.element) ? "None" : data.element;
            vfxColor = data.vfxColor ?? "";
            vfxClass = data.vfxClass ?? "";
            ResetCombatElements();
            unitTags = data.tags != null ? new List<string>(data.tags) : new List<string>();
            stats.Load(data);
            var heroData = data as UnitData;
            _damageOutputMultiplier = heroData?.damageOutputMultiplier ?? 1f;
            _damageWithoutGateMultiplier = heroData?.damageWithoutGateMultiplier ?? 1f;
            _roundGateDamageMultiplier = 1f;
            manaMaxBase = data.manaMax > 0 ? data.manaMax : DefaultManaMax;
            ultimateResourceType = Enum.TryParse(data.ultimateResourceType, true,
                out BaseEnums.UltimateResourceType parsedResourceType)
                ? parsedResourceType
                : BaseEnums.UltimateResourceType.Mana;
            ultimateResourceName = string.IsNullOrWhiteSpace(data.ultimateResourceName)
                ? (ultimateResourceType == BaseEnums.UltimateResourceType.Stack ? "중첩" :
                    ultimateResourceType == BaseEnums.UltimateResourceType.Passive ? "상시" : "마나")
                : data.ultimateResourceName.Trim();

            isCasting = false;
            isControlled = false;
            controlTurns = 0;
            currentNormalTarget = null;

            PassiveCode innate = CodeFactory.CreatePassiveCode(data.CodeId("passive"), new PassiveCodeContext { Caster = this });
            if (innate != null) PassiveCodes.Add(innate);
            _baseNormalCodeId = data.CodeId("normal");
            _baseUltimateCodeId = data.CodeId("ultimate");
            NormalCode = CodeFactory.CreateNormalCode(_baseNormalCodeId, new NormalCodeContext { Caster = this });
            InitializeCommands(heroData);
            SpecialCode = CodeFactory.CreateSpecialCode(data.CodeId("special"), new SpecialCodeContext { Caster = this });
            UltimateCode = CodeFactory.CreateUltimateCode(_baseUltimateCodeId, new UltimateCodeContext { Caster = this });
        }

        /// <summary>
        /// 소환수로 초기화한다. 유닛 데이터 표를 거치지 않는다 — 소환수는 선택 화면 · 자료실에 나오면 안 되므로
        /// 정의는 소환자 코드가 들고 있다(<see cref="Combat.SummonSpec"/>).
        /// </summary>
        public void InitializeAsSummon(Unit owner, Combat.SummonSpec spec)
        {
            InitializeUnit(owner.IsEnemy, 0);
            ID = spec.Id;
            SummonOwner = owner;
            SummonKind = spec.Kind ?? "";
            SummonPortraitOverride = spec.PortraitOverride;
            TakesScheduledTurns = spec.Speed > 0f;
            UnitName = spec.Name;
            Element = string.IsNullOrWhiteSpace(spec.Element) ? owner.Element : spec.Element;
            vfxColor = owner.VfxColorHex;
            vfxClass = owner.VfxClass;
            PortraitPath = spec.PortraitKey ?? "";
            Level = owner.Level;
            ResetCombatElements();

            // 스탯은 소환자를 물려받지 않는다. 행동치만 고정 속도로 갖고, 피해는 소환자 코드가 소환자 스탯으로 계산한다.
            stats.Load(new UnitData
            {
                hpBase = Mathf.Max(1f, spec.Hp),
                speedBase = Mathf.Max(1f, spec.Speed),
                critRateBase = 0f,
                critDamageBase = 0f,
            });
            manaMaxBase = DefaultManaMax;
            ultimateResourceType = BaseEnums.UltimateResourceType.Passive;
            ultimateResourceName = "상시";
            NormalCode = spec.NormalCodeId > 0
                ? CodeFactory.CreateNormalCode(spec.NormalCodeId, new NormalCodeContext { Caster = this })
                : null;
            SpecialCode = null;
            UltimateCode = null;

            AttributesUpdate();
            HpCurr = HpMax;
            ManaCurr = 0;
            // 기본 소환수는 적의 대상이 되지 않는다. 피해 · 대상 지정은 소환자 쪽에서 해결한다.
            if (!spec.Targetable) AddUntargetableSource();
            AddListener<EventContext>(BaseEnums.UnitEventType.OnTakingDamage, DefaultTakeDamageEvent);
            AddListener<EventContext>(BaseEnums.UnitEventType.OnRoundEnd, DefaultRoundEndEvent);
            AddListener<EventContext>(BaseEnums.UnitEventType.OnNormalActionResolved,
                _ => Combat.ActionDot.OnNormalResolved(this));
            isActive = true;
        }

        protected virtual void LoadSprite(string key)
        {
            Sprite portrait = SpriteResource.LoadPortrait(key, out string path);
            PortraitPath = path;
            currentCell?.SetPortrait(portrait);
        }

        // ══════════════════════════════════════════════════════
        // 스탯 계산
        // ══════════════════════════════════════════════════════

        protected IEnumerable<BaseEffect> ActiveEffectObjects() => StatusController.ActiveEffectObjects();

        /// <summary>지금 걸린 효과 객체들. 치명타 판정처럼 코드가 시전자 효과에 직접 물어야 할 때 쓴다.</summary>
        public IEnumerable<BaseEffect> CombatEffects() => ActiveEffectObjects();

        /// <summary>
        /// 최종 스탯을 다시 계산한다. 상태 · 레벨이 바뀔 때만 부른다.
        /// <b>체력 비율을 보존한다</b> — 최대 체력 배율이 붙으면 현재 체력도 같이 늘어난다.
        /// </summary>
        protected virtual void AttributesUpdate()
        {
            List<BaseEffect> effects = ActiveEffectObjects().ToList();
            List<PassiveCode> permanentSources = ActivePassiveCodesResolved().ToList();
            for (int i = 0; i < UnitStats.StatCount; i++)
            {
                var stat = (BaseEnums.StatType)i;
                _finalStats[i] = CalculateStat(stat, effects, permanentSources);
            }

            float healthRatio = HpMax > 0 ? (float)HpCurr / HpMax : 1f;
            bool hadHealth = HpCurr > 0;
            HpMax = Mathf.Max(1, Mathf.RoundToInt(_finalStats[(int)BaseEnums.StatType.MaxHp]));
            HpCurr = Mathf.RoundToInt(HpMax * healthRatio);
            if (hadHealth) HpCurr = Mathf.Max(1, HpCurr);
            ManaMax = _commandUltimate?.preserveRemainingMana == true ? UltimateManaRequired * 2 : Mathf.Max(1, manaMaxBase);

            float manaMultiplier = 1f;
            foreach (BaseEffect effect in effects) manaMultiplier *= effect.ManaRecoveryMultiplierModifier(this);
            ManaEfficiencyCurr = Mathf.Max(0f, manaMultiplier);
            RefreshView();
            AnyAttributesUpdated?.Invoke(this);
        }

        private float CalculateStat(BaseEnums.StatType stat, IEnumerable<BaseEffect> effects, IEnumerable<PassiveCode> permanentSources)
        {
            float baseValue = stats.LeveledBase(stat);
            float percent = 0f;
            float flat = NectarStatBonus(stat);
            if (HasClasses) ApplyClassStats(stat, ref percent, ref flat);
            foreach (BaseEffect effect in effects)
            {
            percent += effect.StatPercentModifier(this, stat);
            flat += effect.StatFlatModifier(this, stat);
            }
            // 보상 코드 · 영구 중첩의 스탯은 상태가 아니라 코드에서 온다 — 전투 밖에서도 보여야 하기 때문이다.
            foreach (PassiveCode source in permanentSources)
            {
            percent += source.PermanentStatPercentModifier(stat);
            flat += source.PermanentStatFlatModifier(stat);
            }

            return UnitStats.IsPercentScalable(stat)
            ? Mathf.Max(0f, baseValue * (1f + percent) + flat)
            : Mathf.Max(0f, baseValue + flat);
        }
        // 동종 공격력 오라의 자기·상호 재증폭을 제외할 때도 같은 스탯 공식을 사용한다.
        internal float StatValueExcludingEffects(BaseEnums.StatType stat, System.Func<BaseEffect, bool> exclude)
        {
            float value = CalculateStat(stat, ActiveEffectObjects().Where(e => !exclude(e)), ActivePassiveCodesResolved());
            return stat == BaseEnums.StatType.Attack ? value * Mathf.Max(0, 1+StatusController.SumActionAttackBonus(this)) : value;
        }

        /// <summary>파생 스탯 캐시를 즉시 갱신한다. 코드가 들고 있는 동적 수치가 바뀌었을 때 부른다.</summary>
        public void RefreshAttributes() => AttributesUpdate();

        /// <summary>전투 중 최대 체력 성장: 증가분을 현재 체력에 더하며 치유 이벤트를 만들지 않는다.</summary>
        public void RefreshAttributesWithMaxHpGain()
        {
            int previousHp = HpCurr, previousMax = HpMax;
            AttributesUpdate();
            HpCurr = Mathf.Clamp(previousHp + Mathf.Max(0, HpMax - previousMax), 1, HpMax);
            RefreshView();
        }

        // ══════════════════════════════════════════════════════
        // 레벨
        // ══════════════════════════════════════════════════════

        /// <summary>다음 레벨까지 필요한 EXP.</summary>
        public static int RequiredExpForLevel(int currentLevel)
            => ExpBaseRequirement + ExpRequirementPerLevel * Mathf.Max(0, currentLevel - 1);

        public int ExpToNextLevel => RequiredExpForLevel(Level);

        /// <summary>EXP를 지급하고 필요량을 넘으면 레벨을 올린다. 적은 스테이지가 레벨을 정하므로 받지 않는다.</summary>
        public int AddExp(int amount)
        {
            if (IsEnemy || amount <= 0) return 0;

            exp += amount;
            int gained = 0;
            while (exp >= ExpToNextLevel)
            {
                exp -= ExpToNextLevel;
                Level += 1;
                gained++;
            }

            if (gained > 0) ApplyLevelChange(Level - gained, "EXP");
            RefreshView();
            return gained;
        }

        /// <summary>EXP를 건너뛰고 레벨을 직접 올린다. 모아 둔 EXP는 그대로 둔다.</summary>
        public int GrantLevels(int levels)
        {
            if (IsEnemy || levels <= 0) return 0;
            int before = Level;
            Level += levels;
            ApplyLevelChange(before, "보상");
            return Level - before;
        }

        /// <summary>레벨이 바뀌었다. 늘어난 최대 체력만큼 현재 체력도 함께 올려 준다.</summary>
        private void ApplyLevelChange(int previousLevel, string reason)
        {
            int previousHpMax = HpMax;
            int previousHp = HpCurr;
            AttributesUpdate();
            HpCurr = Mathf.Clamp(previousHp + Mathf.Max(0, HpMax - previousHpMax), 1, HpMax);
            RefreshView();
            DevLog.Log($"[레벨업] {UnitName} Lv.{previousLevel} → Lv.{Level} ({reason})");
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>디버그 전용 — 레벨을 원하는 값으로 바로 맞춘다.</summary>
        public void DebugSetLevel(int targetLevel)
        {
            Core.DebugMode.BeginSession();
            int before = Level;
            Level = targetLevel;
            exp = 0;
            ApplyLevelChange(before, "디버그");
        }

        public void DebugResetCombatState()
        {
            StopAllCoroutines();
            NormalCode?.StopCode();
            SpecialCode?.StopCode();
            UltimateCode?.StopCode();
            Invoke(BaseEnums.UnitEventType.OnRoundEnd, new EventContext(this));
            foreach (PassiveCode code in PassiveCodes.ToList()) code?.StopCode();
            isCasting = false;
            isControlled = false;
            controlTurns = 0;
            currentNormalTarget = null;
        }

        public void DebugClearStatuses() => StatusController.ClearAll();
#endif

        public bool HasUnitTag(string tag)
            => !string.IsNullOrWhiteSpace(tag) && unitTags.Any(value => string.Equals(value, tag, StringComparison.OrdinalIgnoreCase));

        // ══════════════════════════════════════════════════════
        // 패시브
        // ══════════════════════════════════════════════════════

        /// <summary>
        /// 사건 · 보상으로 얻은 런 영구 패시브를 붙인다. 보상 코드는 활성/보관 규칙을 따르고 고유 특성은 받을 수 없다.
        /// 보상 코드는 칸 · 상위 대체 규칙을 지키는 <see cref="TryGrantRewardCode"/>를 쓴다 — 이 메서드는 복원 · 사건용이다.
        /// </summary>
        public bool GrantPermanentPassive(int codeId)
        {
            if (Codes.Base.RewardCodeCatalog.IsRewardCode(codeId)) return TryGrantRewardCode(codeId);
            if (codeId <= 0 || grantedPassiveCodeIds.Contains(codeId)) return false;
            PassiveCode code = CodeFactory.CreatePassiveCode(codeId, new PassiveCodeContext { Caster = this });
            if (code == null || code.IsUniquePassive) return false;
            PassiveCodes.Add(code);
            grantedPassiveCodeIds.Add(codeId);
            // 코드가 주는 영구 스탯(깡 · 퍼센트)을 바로 반영한다. 체력 비율은 보존된다.
            AttributesUpdate();
            return true;
        }

        public bool HasLearnedPassiveCode(int codeId) => PassiveCodes.Any(code => code != null && code.CatalogId == codeId);

        /// <summary>상위 코드에 대체되지 않아 실제로 발동하는 패시브. <see cref="CastPassiveCode"/>와 같은 규칙이다.</summary>
        public IEnumerable<PassiveCode> ActivePassiveCodesResolved()
            => PassiveCodes.Where(code => code != null &&
                                          !(code.SupersededByCodeId > 0 && HasLearnedPassiveCode(code.SupersededByCodeId)));

        // ── 보상 코드 칸 ──────────────────────────────────────────

        /// <summary>활성 7칸. 0은 빈 칸이며 빈 자리도 저장한다.</summary>
        public IReadOnlyList<int> RewardCodeSlots => rewardCodeSlots;
        public IReadOnlyList<int> RewardCodeIds => rewardCodeSlots.Where(id => id > 0).ToList();
        public IReadOnlyList<int> StoredRewardCodeIds => storedRewardCodeIds;
        public IEnumerable<int> OwnedRewardCodeIds => RewardCodeIds.Concat(storedRewardCodeIds);
        public int FreeRewardCodeSlots => rewardCodeSlots.Count(id => id == 0);

        public bool CanReceiveRewardCode(int codeId, out int replacesCodeId, out bool needsOverwrite, out string reason)
        {
            replacesCodeId = 0; needsOverwrite = false; reason = "";
            if (!Codes.Base.RewardCodeCatalog.IsRewardCode(codeId) ||
                !Codes.Passive.Reward.RewardCodeFactory.IsImplemented(codeId)) { reason = "보상 코드가 아님"; return false; }
            if (Codes.Base.RewardCodeCatalog.Find(codeId).requiresMana &&
                UltimateResourceType != BaseEnums.UltimateResourceType.Mana) { reason = "마나형 전용"; return false; }
            if (Codes.Base.RewardCodeCatalog.Find(codeId).requiresSpecialAction && !Combat.SpecialAction.CanUse(this))
            { reason = "특수행동 사용 불가"; return false; }
            if (OwnedRewardCodeIds.Contains(codeId)) { reason = "이미 보유"; return false; }
            if (OwnedRewardCodeIds.Any(id => Codes.Base.RewardCodeCatalog.IsUpperOf(id, codeId)))
            { reason = "상위 코드 보유"; return false; }
            replacesCodeId = RewardCodeIds.FirstOrDefault(id => Codes.Base.RewardCodeCatalog.IsUpperOf(codeId, id));
            return true;
        }

        /// <summary>빈 활성 칸 우선, 7칸이 찼으면 보관. 상위 획득으로 밀린 하위도 보관한다.</summary>
        public bool TryGrantRewardCode(int codeId, int overwriteCodeId = 0)
        {
            if (!CanReceiveRewardCode(codeId, out int lower, out _, out _)) return false;
            var slots = rewardCodeSlots.ToList(); var stored = storedRewardCodeIds.ToList();
            int at = lower > 0 ? slots.IndexOf(lower) : overwriteCodeId > 0 ? slots.IndexOf(overwriteCodeId) : slots.IndexOf(0);
            if (overwriteCodeId > 0 && lower == 0 && at < 0) return false;
            if (at < 0) stored.Add(codeId);
            else { if (slots[at] > 0) stored.Add(slots[at]); slots[at] = codeId; }
            return ApplyRewardCodeInventory(slots, stored);
        }

        /// <summary>인장은 활성/보관 어느 쪽이든 같은 위치의 코드 하나를 승급한다.</summary>
        public bool TryReplaceRewardCode(int oldCodeId, int newCodeId, string instanceId = null)
        {
            if (OwnedRewardCodeIds.Contains(newCodeId)) return false;
            var slots = rewardCodeSlots.ToList();
            var stored = storedRewardCodeIds.ToList();
            var si = RewardCodeSlotInstances.ToList();
            var bi = StoredRewardCodeInstances.ToList();
            bool Matches(Core.RewardCodeInstanceData item) => item != null && item.codeId == oldCodeId &&
                (instanceId == null || item.instanceId == instanceId);
            int activeAt = si.FindIndex(Matches);
            int storedAt = activeAt < 0 ? bi.FindIndex(Matches) : -1;
            if (activeAt < 0 && storedAt < 0) return false;
            var old = activeAt >= 0 ? si[activeAt] : bi[storedAt];
            var changed = old.Copy();
            changed.codeId = newCodeId;
            bool sameCapacitor = Codes.Base.RewardCodeCatalog.Find(oldCodeId)?.capacitorStat ==
                Codes.Base.RewardCodeCatalog.Find(newCodeId)?.capacitorStat;
            changed.charge = sameCapacitor ? Mathf.Min(changed.charge,
                Codes.Base.RewardCodeCatalog.Find(newCodeId)?.capacitorCap ?? 0) : 0;
            if (activeAt >= 0) { slots[activeAt] = newCodeId; si[activeAt] = changed; }
            else { stored[storedAt] = newCodeId; bi[storedAt] = changed; }
            return ApplyRewardCodeInventory(slots, stored, si, bi);
        }

        public bool RemoveRewardCode(int codeId)
        {
            // 동일 코드가 활성·보관에 각각 있어도 제거한 한 장의 저장치만 사라진다.
            var instance = ActiveRewardInstance(codeId) ?? StoredRewardCodeInstances.FirstOrDefault(x => x.codeId == codeId);
            return instance != null && RemoveRewardCodeInstance(instance.instanceId);
        }

        /// <summary>이동의 양쪽을 검사한 뒤에만 호출한다. 보관 코드는 패시브/스탯/보상 태그에 참여하지 않는다.</summary>
        internal static bool ValidRewardCodeInventory(IReadOnlyList<int> slots, IReadOnlyList<int> stored)
        {
            if (slots == null || stored == null || slots.Count != RewardCodeSlotCount || slots.Any(id => id < 0)) return false;
            var active = slots.Where(id => id > 0).ToList();
            if (active.Distinct().Count() != active.Count) return false;
            if (active.Any(id => active.Any(other => other != id && Codes.Base.RewardCodeCatalog.IsUpperOf(other, id)))) return false;
            return active.Concat(stored).All(id => Codes.Base.RewardCodeCatalog.IsRewardCode(id) &&
                Codes.Passive.Reward.RewardCodeFactory.IsImplemented(id));
        }

        internal bool ApplyRewardCodeInventory(IReadOnlyList<int> slots, IReadOnlyList<int> stored,
            IReadOnlyList<Core.RewardCodeInstanceData> slotState = null, IReadOnlyList<Core.RewardCodeInstanceData> storageState = null)
        {
            if (!ValidRewardCodeInventory(slots, stored)) return false;
            if(!BuildRewardInstances(slots,stored,slotState,storageState,out var nextSlots,out var nextStored)) return false;
            var newIds = slots.Where(id => id > 0).ToList();
            var additions = new List<PassiveCode>();
            foreach (int id in newIds.Where(id => !RewardCodeIds.Contains(id)))
            {
                PassiveCode code = CodeFactory.CreatePassiveCode(id, new PassiveCodeContext { Caster = this });
                if (code == null || code.IsUniquePassive) return false;
                additions.Add(code);
            }
            foreach (PassiveCode code in PassiveCodes.Where(code => code != null &&
                Codes.Base.RewardCodeCatalog.IsRewardCode(code.CatalogId) && !newIds.Contains(code.CatalogId)).ToList())
            { code.StopCode(); PassiveCodes.Remove(code); }
            PassiveCodes.AddRange(additions);
            grantedPassiveCodeIds.RemoveAll(Codes.Base.RewardCodeCatalog.IsRewardCode);
            grantedPassiveCodeIds.AddRange(newIds);
            rewardCodeSlots = slots.ToList(); storedRewardCodeIds = stored.ToList();
            _rewardSlotInstances=nextSlots; _rewardStorageInstances=nextStored;
            AttributesUpdate();
            return true;
        }

        // ── 영구 중첩 ────────────────────────────────────────────

        public int GetPermanentStacks(string key)
            => !string.IsNullOrWhiteSpace(key) && _permanentStacks.TryGetValue(key, out int value) ? value : 0;

        /// <summary>정수가 되기 전 소수 몫(0 ≤ x &lt; 1). 툴팁이 소수 첫째 자리까지 보여 준다.</summary>
        public float GetPermanentStackFraction(string key)
            => !string.IsNullOrWhiteSpace(key) && _permanentStackFractions.TryGetValue(key, out float value) ? value : 0f;

        public IEnumerable<string> PermanentStackKeys => _permanentStacks.Keys.Concat(_permanentStackFractions.Keys).Distinct();

        /// <summary>
        /// 영구 중첩을 올리는 <b>유일한 입구</b>. 소수도 받는다 — 소수 몫을 모았다가 1이 될 때마다 정수로 옮긴다.
        /// 보유 효과의 획득량 배율(성장 코드)을 여기서 한 번만 곱한다.
        /// </summary>
        /// <returns>이번에 늘어난 정수량.</returns>
        public int GainPermanentStacks(string key, float amount)
        {
            if (string.IsNullOrWhiteSpace(key) || amount <= 0f) return 0;

            // 효과가 아니라 코드에 묻는다. 상태는 라운드가 끝나면 걷히지만, 영구 중첩은 전투 밖(승리 정산)에서도 쌓인다.
            float multiplier = 1f;
            foreach (PassiveCode passive in ActivePassiveCodesResolved())
                multiplier *= Mathf.Max(0f, passive.PermanentStackGainMultiplier(key));
            float total = GetPermanentStackFraction(key) + amount * Mathf.Max(0f, multiplier);
            // 부동소수 오차로 0.25 × 4가 0.9999가 되어 한 칸을 놓치지 않게 아주 작은 여유를 둔다.
            int whole = Mathf.FloorToInt(total + 0.0001f);
            _permanentStackFractions[key] = Mathf.Max(0f, total - whole);
            if (whole <= 0) return 0;

            _permanentStacks[key] = GetPermanentStacks(key) + whole;
            AttributesUpdate();
            AnyPermanentStackGained?.Invoke(this, key, whole);
            return whole;
        }

        /// <summary>디버그 · 복원 전용 — 값을 그대로 맞춘다.</summary>
        public void SetPermanentStacks(string key, int stacks, float fraction = 0f)
        {
            if (string.IsNullOrWhiteSpace(key)) return;
            _permanentStacks[key] = Mathf.Max(0, stacks);
            _permanentStackFractions[key] = Mathf.Clamp(fraction, 0f, 0.9999f);
            AttributesUpdate();
        }

        public virtual void CastPassiveCode()
        {
            foreach (PassiveCode passiveCode in PassiveCodes)
            {
                if (passiveCode == null) continue;
                if (passiveCode.SupersededByCodeId > 0 && HasLearnedPassiveCode(passiveCode.SupersededByCodeId))
                {
                    DevLog.Log($"{UnitName}의 {BaseClasses.KoreanParticle.With(passiveCode.CodeName, "은", "는")} 강화 등급 코드에 대체되어 발동하지 않는다");
                    continue;
                }
                passiveCode.CastCode();
            }
            Invoke(BaseEnums.UnitEventType.OnPassiveActivates, new EventContext(this));
        }

        // ══════════════════════════════════════════════════════
        // 행동
        // ══════════════════════════════════════════════════════

        public virtual void CastNormalCode()
        {
            NormalCode.CastCode();
            Invoke(BaseEnums.UnitEventType.OnNormalActivates, new EventContext(this));
        }

        public virtual void CastUltimateCode()
        {
            // 예약과 실행 사이에 앞선 행동이 마지막 적을 지웠을 수 있다. 자원을 먼저 태우면 한 번을 통째로 잃는다.
            if (UltimateCode == null || !CanCastUltimateCode()) return;
            if (!UltimateCode.HasValidTarget())
            {
                DevLog.Log($"{UnitName}의 궁극기 {BaseClasses.KoreanParticle.With(UltimateCode.CodeName, "은", "는")} 대상이 없어 자원을 유지한 채 취소한다");
                return;
            }

            BeginUltimateCast(false);
        }

        /// <summary>초월기 자원과 발동 알림은 행동당 한 번. 지연형은 첫 탄 판정 직전에 호출한다.</summary>
        public void CommitUltimateActivation()
        {
            ConsumeUltimateActivationResource();
            NotifyUltimateActivation();
        }

        private void ConsumeUltimateActivationResource()
        {
            if (_ultimateCommitted) return;
            _ultimateCommitted = true;
            if (IsUltimateReplay) return;
            // 오디세이 충전은 방출 때 소비한다. 준비 중 격파되거나 부활하면 보존한 마나의 절반을 잃는다.
            if (ActiveNormalCode is Codes.Restored.RestoredEnemyNormal normal && normal.DefersChargeMana) return;
            int spentMana = ultimateResourceType == BaseEnums.UltimateResourceType.Mana ? (_commandUltimate?.preserveRemainingMana == true ? Mathf.Min(ManaCurr, UltimateManaRequired) : ManaCurr) : 0;
            if (ultimateResourceType != BaseEnums.UltimateResourceType.Passive) ManaCurr = _commandUltimate?.preserveRemainingMana == true ? Mathf.Max(0, ManaCurr - spentMana) : 0;
            RefreshView();
            if (spentMana > 0) AnyUltimateManaSpent?.Invoke(this, spentMana);
        }

        private void NotifyUltimateActivation()
        {
            if (_ultimateNotified) return;
            _ultimateNotified = true;
            if (!IsUltimateReplay && HasManaReward(Codes.Passive.Reward.UltimateManaRewardCode.Double))
            {
                _originalUltimateCount++;
                if (_originalUltimateCount % 3 == 0) _pendingUltimateCopies++;
            }
            if (!IsUltimateReplay && ActivePassiveCodesResolved().OfType<Codes.Passive.Reward.NewRewardCode>().Any(code => code.ProvidesEcho))
                _pendingUltimateEchoes++;
            Invoke(BaseEnums.UnitEventType.OnUltimateActivates, new EventContext(this));
            AnyUltimateCast?.Invoke(this);
        }

        public virtual void CastSpecialCode()
        {
            if (SpecialCode == null || !SpecialCode.HasValidTarget())
            {
                Combat.SpecialAction.NotifyResolved(this);
                return;
            }

            SpecialCode.CastCode();
        }

        public bool CanCastUltimateCode()
            => ultimateResourceType != BaseEnums.UltimateResourceType.Passive && ManaCurr >= UltimateManaRequired &&
               !(ActiveNormalCode is Codes.Restored.RestoredEnemyNormal normal && normal.DefersChargeMana && normal.Charged);

        /// <summary>일반행동을 막는 효과가 있는가. 스케줄러가 일반행동 예약 전에 본다.</summary>
        public bool IsNormalAttackBlocked => ActiveEffectObjects().Any(effect => effect.BlocksNormalAttack(this));

        /// <summary>마나를 회복한다. 효과의 회복 배율을 받는다.</summary>
        public virtual void RecoverMana(int amount)
            => RecoverMana(amount, includeActionBonus: true);

        /// <summary>행동 충전 보너스 없이 마나 효율만 적용하는 명시적 효과 회복.</summary>
        public void RecoverEffectMana(int amount) => RecoverMana(amount, includeActionBonus: false);

        private void RecoverMana(int amount, bool includeActionBonus)
        {
            if (IsResolvingScheduledNormalAction && ExecutingCommand?.cost == CommandCost.Mana) return;
            // 스택형 자원은 고유 특성의 명시적 AddUltimateResource만 받는다.
            // 공용 행동·피격·처치 마나가 섞이면 7중첩 계약이 일반행동 한 번에 끝나 버린다.
            if (ultimateResourceType != BaseEnums.UltimateResourceType.Mana || amount <= 0 || !isActive) return;
            float actionMultiplier = 1f;
            if (includeActionBonus)
                foreach (BaseEffect effect in ActiveEffectObjects()) actionMultiplier *= effect.ActionManaRecoveryMultiplier(this);
            AddUltimateResource(Mathf.Max(0, Mathf.RoundToInt(amount * ManaEfficiencyCurr * actionMultiplier)));
        }

        /// <summary>마나를 배율 없이 그대로 더한다(음수면 깎는다).</summary>
        public virtual void AddUltimateResource(int amount)
        {
            if (ultimateResourceType == BaseEnums.UltimateResourceType.Passive)
            {
                ManaCurr = ManaMax;
                RefreshView();
                return;
            }
            int before = ManaCurr;
            long total = (long)ManaCurr + amount;
            if (amount > 0 && ultimateResourceType == BaseEnums.UltimateResourceType.Mana && HasManaReward(Codes.Passive.Reward.UltimateManaRewardCode.Overflow))
                _storedUltimateMana = (int)System.Math.Min(ManaMax, (long)_storedUltimateMana + System.Math.Max(0L, total - ManaMax));
            ManaCurr = (int)System.Math.Clamp(total, 0L, (long)ManaMax);
            foreach (BaseEffect effect in ActiveEffectObjects().ToList()) effect.OnUltimateResourceChanged(this);
            if (before < UltimateManaRequired && ManaCurr >= UltimateManaRequired) AudioManager.PlayCue("common.ultimate.ready");
            RefreshView();
        }

        public void FillUltimateResource() => AddUltimateResource(Mathf.Max(0, ManaMax - ManaCurr));

        /// <summary>전투 밖의 긴 휴식이 궁극기 자원을 완전히 되돌린다.</summary>
        public void RestoreUltimateResourceOutsideCombat()
        {
            // 긴 휴식은 마나만 채운다. 조건을 달성해 쌓는 고유 중첩은 새로 주지 않는다.
            ManaCurr = ultimateResourceType == BaseEnums.UltimateResourceType.Passive ? ManaMax :
                ultimateResourceType == BaseEnums.UltimateResourceType.Mana ? ManaMax : 0;
            RefreshView();
        }

        /// <summary>마나를 비운다. 테마(라운드)가 바뀔 때 궁극기를 새로 모으게 한다.</summary>
        public void ClearUltimateResource() => AddUltimateResource(-ManaCurr);

        // ══════════════════════════════════════════════════════
        // 피해
        // ══════════════════════════════════════════════════════

        /// <summary>
        /// 피해를 받는다. <c>OnBeforeDamageTaken → OnTakingDamage(경감 · 보호막 · 체력) → OnAfterDamageTaken</c>.
        /// </summary>
        /// <summary>현재 이 유닛의 피격 반응 범위. 중첩 피해가 끝나면 이전 컨텍스트로 복원한다.</summary>
        public DamageContext ReceivingDamageContext { get; private set; }

        public virtual void TakeDamage(DamageContext context)
        {
            if (context == null) return;
            // 광역 공격은 같은 컨텍스트를 여러 대상에게 재사용하므로 대상마다 초기화한다.
            context.IsCancelled = false;
            context.ResolvedDamage = 0;
            context.SharedDamage = 0;
            context.HpDamage = 0;
            context.ToughnessBroken = false;
            context.LifeLost = false;
            context.IncomingDamageMultiplier = 1f;
            if (!isActive || _deathInProgress || IsUntargetable)
            {
                context.IsCancelled = true;
                return;
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // 디버그 무적. 지속피해 · 고정피해까지 한 곳에서 막으려면 입구에서 잘라야 한다.
            if (IsEnemy ? Core.DebugMode.EnemyInvincible : Core.DebugMode.AllyInvincible)
            {
                context.IsCancelled = true;
                return;
            }
#endif
            Codes.Command.CommandDotCritical.Resolve(this, context);
            DamageContext previous = ReceivingDamageContext;
            ReceivingDamageContext = context;
            try
            {
                AnyDamageIncoming?.Invoke(this, context);
                Invoke(BaseEnums.UnitEventType.OnBeforeDamageTaken, new EventContext(this, context.Attacker, context));
                Invoke(BaseEnums.UnitEventType.OnTakingDamage, new EventContext(this, null, context));
                Invoke(BaseEnums.UnitEventType.OnAfterDamageTaken, new EventContext(this, context.Attacker, context));
            }
            finally { ReceivingDamageContext = previous; }
        }

        protected void DefaultTakeDamageEvent(EventContext context)
        {
            DamageContext dmgCtx = context.DmgCtx;
            if (dmgCtx == null || dmgCtx.IsCancelled || !isActive)
            {
                RefreshView();
                return;
            }

            int damage = CalculateFinalDamage(dmgCtx);
            damage = Codes.Passive.EbisuSharedFortune.ShareDamage(this, dmgCtx, damage);
            int hpBefore = HpCurr;
            int shieldBefore = ShieldCurr;

            // 지속피해와 관통 공격은 보호막을 건너뛴다.
            bool bypassShield = dmgCtx.CodeType == BaseEnums.CodeType.Effect ||
                                dmgCtx.HasTag(DamageTag.ShieldPenetration);
            if (ShieldCurr > 0 && !bypassShield)
            {
                int absorbed = Mathf.Min(ShieldCurr, damage);
                RemoveShield(absorbed);
                damage -= absorbed;
            }
            // 치명상 방지의 치유 역시 실제 빈 체력만 회복한다. 초과 피해를 음수 체력/가짜 치유량으로 남기지 않는다.
            HpCurr = Mathf.Max(0, HpCurr - damage);
            int overflow = Mathf.Max(0, damage - Mathf.Max(0, hpBefore));

            if (HpCurr <= 0)
            {
                foreach (BaseEffect effect in ActiveEffectObjects().ToList())
                {
                    if (!effect.TryPreventDeath(this, dmgCtx.Attacker)) continue;
                    HpCurr = Mathf.Max(1, HpCurr);
                    break;
                }
            }

            // 오버킬의 음수 체력은 실제 감소량·흡혈·피해 집계에 더하지 않는다.
            int hpLost = Mathf.Max(0, Mathf.Max(0,hpBefore) - Mathf.Max(0,HpCurr));
            int shieldLost = Mathf.Max(0, shieldBefore - ShieldCurr);
            int damageDealt = hpLost + shieldLost;
            dmgCtx.ResolvedDamage = damageDealt;
            dmgCtx.HpDamage = hpLost;

            if (HpCurr <= 0 && LivesRemaining > 1)
            {
                LivesRemaining--;
                HpCurr = HpMax;
                dmgCtx.LifeLost = true;
            }
            ReduceToughness(dmgCtx);
            RefreshView();

            // 맞은 쪽의 반응(숫자 · 카드 흔들림)은 전부 여기 한 곳에서 난다.
            Effects.CombatFeedback.PlayDamage(this, dmgCtx, hpLost, shieldLost);

            // 맞는 것도 궁극기를 채운다. 지속피해는 행동이 아니고, 덧붙은 피해는 원래 한 방의 일부라 세지 않는다.
            if (damageDealt > 0 && dmgCtx.CodeType != BaseEnums.CodeType.Effect && !dmgCtx.HasTag(DamageTag.BonusDamage))
                RecoverMana(ManaPerHitTaken, includeActionBonus: false);

            if (dmgCtx.LifeLost)
            {
                // 같은 행동의 강인도 삭감 기록을 유지한 채 다음 목숨을 연다.
                if (ToughnessCurr == 0) ToughnessCurr = ToughnessMax;
                ActivePassiveCodes.OfType<Codes.Restored.OdysseyEnemyTrait>().FirstOrDefault()?.OnLifeLost(dmgCtx.ToughnessBroken);
                RefreshView();
            }

            if (dmgCtx.Attacker != null && damageDealt > 0)
            {
                dmgCtx.Attacker.RoundDamageDealt += damageDealt;
                dmgCtx.Attacker.LastResolvedDamage = damageDealt;
                dmgCtx.Attacker.LastResolvedTarget = this;
                var resolved = new DamageResolvedContext(dmgCtx.Attacker, this, dmgCtx, damageDealt);
                dmgCtx.Attacker.Invoke(BaseEnums.UnitEventType.OnDamageDealt, resolved);
                Codes.Command.MartialCommands.RecordHit(resolved);
                AnyDamageDealt?.Invoke(resolved);
            }

            if (dmgCtx.LifeLost) Combat.Toughness.Publish(this, dmgCtx.Attacker, dmgCtx.ToughnessBroken, dmgCtx);
            else if (HpCurr <= 0) Die(dmgCtx.Attacker);
            else if (isActive && dmgCtx.ToughnessBroken) Combat.Toughness.Publish(this, dmgCtx.Attacker, true, dmgCtx);
            if (dmgCtx.LifeLost || !isActive)
                Codes.Passive.ShakespeareLanguage.ResolveOverflow(this, dmgCtx, overflow);
        }

        /// <summary>
        /// 최종 피해량.
        ///   1) 공격자의 주는 피해 보정
        ///   2) 경감 — K / (K + 방어 스탯), K는 공격자 레벨의 기준값
        ///      방어 스탯은 피해의 성격이 고른다(<see cref="Combat.DamageMitigation"/>)
        ///   3) 피격자의 받는 피해 보정
        /// </summary>
        private int CalculateFinalDamage(DamageContext dmgCtx)
        {
            if (dmgCtx.IsSummonOverflow) return Mathf.Max(0, dmgCtx.Damage);
            if (dmgCtx.IsSharedDamage) return Mathf.Max(0, dmgCtx.Damage);
            float outgoing = Mathf.Max(0f, dmgCtx.OutgoingDamageMultiplier);
            float defenseMultiplier = Mathf.Max(0f, dmgCtx.DefenseStatMultiplier);

            if (dmgCtx.Attacker != null)
            {
                if (dmgCtx.CodeType == BaseEnums.CodeType.Ultimate && !dmgCtx.IsDamageOverTime &&
                    !dmgCtx.HasTag(DamageTag.BonusDamage) && !dmgCtx.HasTag(DamageTag.ElementalReaction))
                    outgoing *= dmgCtx.Attacker.UltimateReplayPower;
                outgoing *= Combat.Battlefield.OutgoingMultiplier(dmgCtx.Attacker);
                outgoing *= dmgCtx.Attacker.ClassDamageMultiplier(dmgCtx);
                outgoing *= dmgCtx.Attacker.HostileDamageMultiplier(this, dmgCtx);
                float damageBonus = Codes.Passive.Reward.TreasuryRewardCode.DamageBonus(dmgCtx);
                if (dmgCtx.HasTag(DamageTag.UltAttack))
                    damageBonus += dmgCtx.Attacker.ActiveEffectObjects().Sum(effect => effect.UltimateDamageBonus(dmgCtx.Attacker));
                outgoing *= 1f + Mathf.Max(0f, damageBonus);
                defenseMultiplier *= Codes.Passive.Reward.TreasuryRewardCode.DefenseMultiplier(dmgCtx);
                foreach (BaseEffect effect in dmgCtx.Attacker.ActiveEffectObjects())
                {
                    outgoing *= effect.OutgoingDamageModifier(dmgCtx.Attacker, this, dmgCtx);
                    defenseMultiplier *= effect.DefenseStatMultiplierModifier(dmgCtx.Attacker, this, dmgCtx);
                }
            }

            float receiving = dmgCtx.IncomingDamageMultiplier;
            if (MartialBranch == "가디언" && MartialLevel >= 7) receiving *= .7f;
            foreach (BaseEffect effect in ActiveEffectObjects())
            {
                receiving *= effect.ReceivingDamageModifier(this, dmgCtx);
                defenseMultiplier *= effect.OwnedDefenseStatMultiplierModifier(this, dmgCtx);
            }

            float mitigation = 1f;
            if (Combat.DamageMitigation.TryGetDefenseStat(dmgCtx, out BaseEnums.StatType defenseStat))
            {
                float defense = StatValue(defenseStat) * defenseMultiplier;
                int attackerLevel = dmgCtx.Attacker != null ? dmgCtx.Attacker.Level : Level;
                mitigation = UnitStats.MitigationMultiplier(defense, UnitStats.ArmorConstant(attackerLevel));
            }

            if (dmgCtx.IsDamageOverTime) outgoing *= Codes.Passive.TsukuyomiNight.DotMultiplier(dmgCtx.Attacker) * Codes.Passive.AtalantePoisonHunt.DotMultiplier(dmgCtx);
            outgoing *= Codes.Passive.Reward.SecretRewardRules.DamageMultiplier(dmgCtx.Attacker, this, dmgCtx);
            outgoing *= Codes.Passive.Reward.SingleAttackRewardCode.AuraMultiplier(dmgCtx.Attacker, this);
            float scaled = dmgCtx.Damage * outgoing * mitigation * receiving;
            if (scaled <= 0f) return 0;
            return Mathf.Max(1, Mathf.RoundToInt(scaled));
        }

        internal float HostileDamageMultiplier(Unit target, DamageContext context)
        {
            if (IsEnemy || !target.IsEnemy || context.IsSharedDamage) return 1f;
            Unit owner = this;
            while (owner.SummonOwner != null) owner = owner.SummonOwner;
            return owner._damageOutputMultiplier * owner._roundGateDamageMultiplier *
                   Codes.Passive.AstolfoTravelKit.AllyDamageMultiplier(owner, context);
        }

        /// <summary>
        /// 쓰러진다. 사망 이벤트 → 처치 보상 → 칸 비우기 순서다.
        /// 카드가 부서지는 연출은 칸이 비워지기 <b>전에</b> 떠 두어야 하므로 여기서 부른다.
        /// </summary>
        public virtual void Die(Unit attacker)
        {
            if (!isActive || _deathInProgress) return;
            bool legionGuard = IsEnemy && ID == Codes.Restored.CaesarLegion.GuardId;
            _deathInProgress = true;
            try
            {
                if (IsSummon) GetComponent<Entities.View.SummonCardView>()?.Depart();
                else Effects.Vfx.CardLifecycleFx.PlayDestroy(this);
                if (UltimateCode?.IsPersistent == true) UltimateCode.StopCode();
                Combat.ActionDot.RememberSource(this);
                Invoke(BaseEnums.UnitEventType.OnDeath, new EventContext(this, attacker));
                AnyUnitDied?.Invoke(this, attacker);
                Combat.Toughness.Publish(this, attacker, false, HpCurr <= 0 ? ReceivingDamageContext : null);
                // 소환수는 처치 보상(골드 · EXP · 드랍)을 주지 않는다. 사망 판정 자체는 위에서 이미 났다.
                if (isEnemy && !IsSummon) GameManager.Instance?.OnKillEnemy(this);
                ClearToughness();
            }
            finally
            {
                DeactivateUnit();
                _deathInProgress = false;
                if (IsSummon) GridManager.Instance?.ForgetSummon(this);
            }
            if (legionGuard) Codes.Restored.CaesarLegion.GuardDied();
        }

        // ══════════════════════════════════════════════════════
        // 치유 · 보호막
        // ══════════════════════════════════════════════════════

        /// <summary>체력을 회복한다. 받는 치유 · 주는 치유 배율을 탄다.</summary>
        public void Heal(int amount, Unit source = null, bool treasurySpent = false, bool ultimateCoefficient = false)
        {
            if (amount <= 0 || !isActive || _deathInProgress) return;

            float multiplier = GetOutgoingSupportMultiplier(source, false, treasurySpent);
            if (HasFeat("강인한 몸") && HpMax >= BaseStat(BaseEnums.StatType.MaxHp) * 1.2f - .001f) multiplier *= 1.15f;
            multiplier *= GameManager.Instance?.ActionScheduler?.Enrage.SustainMultiplier(this) ?? 1f;
            if (ultimateCoefficient) multiplier *= source?.UltimateReplayPower ?? 1f;
            foreach (BaseEffect effect in ActiveEffectObjects()) multiplier *= effect.HealingReceivedMultiplierModifier(this);
            int healing = Mathf.Max(0, Mathf.RoundToInt(amount * multiplier));
            int before = HpCurr;
            HpCurr = Mathf.Clamp(HpCurr + healing, 0, HpMax);
            int effective = HpCurr - before;
            if (effective > 0)
            {
                Effects.CombatFeedback.PlayHeal(this, effective);
                Effects.Vfx.StatusAffectedVfx.PlaySupport(this, source, "hit.support.heal");
            }
            RefreshView();
            // 넘친 양까지 알린다 — 과다치유(넘친 회복 → 보호막)와 응급치료(실제 회복 → 보호막)가 이 값을 쓴다.
            if (healing > 0) AnyHealed?.Invoke(this, source, effective, healing - effective);
        }

        /// <summary>
        /// 체력을 직접 맞춘다. 올리면 치유로, 내리면 소모로 본다.
        /// 옛 호출부와의 호환을 위해 남겨 둔다 — 새 코드는 <see cref="Heal"/>을 쓴다.
        /// </summary>
        public void ModifyHp(int newHp, Unit source = null)
        {
            if (newHp > HpCurr) Heal(newHp - HpCurr, source);
            else
            {
                HpCurr = Mathf.Clamp(newHp, 0, HpMax);
                RefreshView();
            }
        }

        /// <summary>전투 밖의 회복(휴식 · 보상). 전투용 배율을 적용하지 않아 약속한 수치를 정확히 회복한다.</summary>
        public int RestoreHpOutsideCombat(int amount)
        {
            if (amount <= 0 || HpCurr <= 0) return 0;
            int before = HpCurr;
            HpCurr = Mathf.Clamp(HpCurr + amount, 0, HpMax);
            int restored = HpCurr - before;
            if (restored > 0) Effects.CombatFeedback.PlayHeal(this, restored);
            RefreshView();
            return restored;
        }

        /// <summary>치명상 방지 훅에서만 사용한다. 체력을 정확히 복구하며 치유·온기 저축을 발행하지 않는다.</summary>
        public bool RestoreHpAfterPreventedDeath(float ratio)
        {
            if (!isActive || HpCurr > 0) return false;
            HpCurr = Mathf.Clamp(Mathf.RoundToInt(HpMax * Mathf.Clamp01(ratio)), 1, HpMax);
            RefreshView();
            return true;
        }

        public virtual void AddShield(int amount, Unit source = null, bool treasurySpent = false, bool ultimateCoefficient = false)
        {
            if (!isActive || _deathInProgress || HpCurr <= 0) return;
            amount = ScaleShield(amount, source, treasurySpent, ultimateCoefficient);
            if (amount <= 0) return;
            ShieldMax += amount;
            ShieldCurr += amount;
            AnyShieldChanged?.Invoke(this);
            AudioManager.PlayCue("common.shield");
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Core.VerifyEvents.Raise("shield");
#endif
            RefreshView();
            AnyShieldGranted?.Invoke(this, source, amount);
        }

        /// <summary>보호막을 이 값으로 덮어쓴다.</summary>
        public virtual void SetShield(int amount, Unit source = null)
        {
            if (amount > 0 && (!isActive || _deathInProgress || HpCurr <= 0)) return;
            amount = ScaleShield(amount, source);
            _timedShields.Clear();
            ShieldMax = amount;
            ShieldCurr = amount;
            AnyShieldChanged?.Invoke(this);
            if (amount > 0) AudioManager.PlayCue("common.shield");
            RefreshView();
            if (amount > 0) AnyShieldGranted?.Invoke(this, source, amount);
        }

        public virtual void RemoveShield(int amount)
        {
            ConsumeTimedShieldContributions(Mathf.Min(ShieldCurr, Mathf.Max(0, amount)));
            ShieldCurr = Mathf.Max(0, ShieldCurr - Mathf.Max(0, amount));
            if (ShieldCurr == 0) ShieldMax = 0;
            AnyShieldChanged?.Invoke(this);
            RefreshView();
        }

        private int ScaleShield(int amount, Unit source, bool treasurySpent = false, bool ultimateCoefficient = false)
        {
            float multiplier = GetOutgoingSupportMultiplier(source, true, treasurySpent);
            multiplier *= GameManager.Instance?.ActionScheduler?.Enrage.SustainMultiplier(this) ?? 1f;
            if (ultimateCoefficient) multiplier *= source?.UltimateReplayPower ?? 1f;
            foreach (BaseEffect effect in ActiveEffectObjects()) multiplier *= effect.ShieldReceivedMultiplierModifier(this);
            return Mathf.Max(0, Mathf.RoundToInt(amount * multiplier));
        }

        private float GetOutgoingSupportMultiplier(Unit source, bool shield, bool treasurySpent = false)
        {
            if (source == null) return 1f;
            float multiplier = 1f;
            if (source.HasFeat("격려") && source.SpeedCurr >= 108f) multiplier *= 1.1f;
            if (shield && source.HasFeat("철벽") && source.DefCurr >= source.BaseStat(BaseEnums.StatType.Defense) * 1.2f - .001f) multiplier *= 1.15f;
            foreach (BaseEffect effect in source.ActiveEffectObjects())
            {
                multiplier *= shield
                    ? effect.OutgoingShieldMultiplierModifier(source, this)
                    : effect.OutgoingHealingMultiplierModifier(source, this);
            }
            return Mathf.Max(0f, multiplier + Codes.Passive.Reward.TreasuryRewardCode.SupportBonus(source, treasurySpent));
        }

        // ══════════════════════════════════════════════════════
        // 제어
        // ══════════════════════════════════════════════════════

        public virtual void ControlStarts(ControlContext context)
        {
            isControlled = true;
            controlTurns = Mathf.Max(1, context.Duration);
            Invoke(BaseEnums.UnitEventType.OnControlStarts, new EventContext(this, context.Attacker));
        }

        public virtual void ControlEnds()
        {
            isControlled = false;
            controlTurns = 0;
            Invoke(BaseEnums.UnitEventType.OnControlEnds, new EventContext(this));
        }

        /// <summary>행동 불가를 건다. 이미 걸려 있으면 남은 턴과 새 턴 중 긴 쪽을 남긴다.</summary>
        public void ApplyControlAtLeast(Unit attacker, int turns)
        {
            if (turns <= 0) return;
            if (isControlled && controlTurns >= turns) return;
            ControlStarts(new ControlContext(attacker, turns));
        }

        /// <summary>이번 라운드에 제어에 걸린 횟수와 마지막으로 걸린 턴. 제어 분쇄 판정이 쓴다.</summary>
        public int ControlAppliedCount { get; internal set; }
        public int LastControlledTurn { get; internal set; } = -100000;

        internal bool ResistsNegativeStatus(Status.UnitStatus status)
        {
            if (status == null) return false;
            float chance = 0f;
            foreach (BaseEffect effect in ActiveEffectObjects())
            {
                chance += Mathf.Max(0f, effect.NegativeStatusResistanceChanceModifier(this, status));
                // 확정 저항을 이미 확보했으면 뒤의 일회용 저항까지 함께 소비하지 않는다.
                if (chance >= 1f) return true;
            }
            return chance > 0f && Random.value < Mathf.Clamp01(chance);
        }

        public void AddUntargetableSource()
        {
            untargetableSourceCount++;
            currentNormalTarget = null;
        }

        public void RemoveUntargetableSource() => untargetableSourceCount = Mathf.Max(0, untargetableSourceCount - 1);

        // ══════════════════════════════════════════════════════
        // 원소
        // ══════════════════════════════════════════════════════

        /// <summary>
        /// 전투 시작 시 원소 상태를 초기화한다.
        /// <b>유닛의 고유 원소는 부착이 아니라 판정 전용이다.</b> 원신처럼 캐릭터의 속성과
        /// 실제로 걸린 원소 부착은 별개의 축이다.
        /// </summary>
        public void ResetCombatElements()
        {
            _combatElements.Clear();
            _judgementElements.Clear();
            _temporaryElementDurations.Clear();
            if (Enum.TryParse(Element, true, out BaseEnums.UnitElement innate) && innate != BaseEnums.UnitElement.None)
                _judgementElements.Add(innate);
        }

        /// <summary>원소를 부착한다. 부착 직후 원소 반응을 검사한다.</summary>
        /// <param name="source">부착을 일으킨 유닛. 반응 피해가 이 유닛의 특수공격력에 비례한다.</param>
        /// <param name="suppressReaction">반응 판정을 건너뛴다. 효과 명중은 그대로 적용한다.</param>
        /// <param name="effectHitResolved">원본 대상의 확산 재부착처럼 이미 성공한 부착의 파생일 때만 켠다.</param>
        /// <returns>이번 부착이 실제 성공했는가. 실패하면 기존 부착과 기간을 보존한다.</returns>
        public bool GrantCombatElement(BaseEnums.UnitElement elementToGrant, int duration = CommonElementAuraDuration,
            Unit source = null, bool suppressReaction = false, bool effectHitResolved = false,
            float baseChance = Combat.DamageMitigation.DefaultEffectHitChance,
            Combat.EffectHitScaling hitScaling = Combat.EffectHitScaling.Contested)
        {
            if (elementToGrant == BaseEnums.UnitElement.None || !isActive || IsLegionCommander) return false;
            if (!effectHitResolved && !Combat.DamageMitigation.RollEffectHit(source, this, baseChance, hitScaling))
            {
                DevLog.Log($"[효과 저항] {UnitName} — {elementToGrant} 부착 실패");
                Effects.CombatFeedback.PlayEffectResisted(this);
                return false;
            }

            bool added = _combatElements.Add(elementToGrant);
            _temporaryElementDurations[elementToGrant] = Mathf.Max(1, duration > 0 ? duration : CommonElementAuraDuration);
            RefreshView();
            AnyCombatElementGranted?.Invoke(source, this, elementToGrant);
            Effects.StatusPopup.ShowElement(this, elementToGrant, !added);
            Effects.Vfx.ElementReactionFx.Attachment(this, elementToGrant);

            // added == false는 같은 원소가 이미 붙어 있었다는 뜻이다 — 같은 원소 반응의 재료가 된다.
            if (!suppressReaction) Effects.Negative.ElementalReaction.TryResolve(this, elementToGrant, source, !added);
            return true;
        }

        /// <summary>부착된 원소를 걷어낸다. 고유 원소는 부착이 아니므로 여기서 사라지지 않는다.</summary>
        public void RemoveCombatElement(BaseEnums.UnitElement elementToRemove)
        {
            if (!_combatElements.Remove(elementToRemove)) return;
            _temporaryElementDurations.Remove(elementToRemove);
            RefreshView();
        }

        internal static void NotifyElementalReaction(Unit source, Unit target, string reactionName,
            BaseEnums.UnitElement first = BaseEnums.UnitElement.None, BaseEnums.UnitElement second = BaseEnums.UnitElement.None)
        {
            AnyElementalReactionResolved?.Invoke(new ElementalReactionContext(source, target, first, second, reactionName));
            AnyElementalReaction?.Invoke(source, target, reactionName);
            Effects.Vfx.ElementReactionFx.Reaction(target, reactionName);
        }

        internal static void NotifyStatusChanged(Unit owner, Status.UnitStatus status, bool added)
            => AnyStatusChanged?.Invoke(owner, status, added);

        /// <summary>이 원소를 가진 것으로 <b>판정</b>되는가. 실제 부착과 고유 원소를 함께 본다.</summary>
        public bool HasCombatElement(BaseEnums.UnitElement elementToCheck)
            => _combatElements.Contains(elementToCheck) || _judgementElements.Contains(elementToCheck);

        /// <summary>실제로 <b>부착된</b> 원소인가. 원소 반응은 이쪽만 재료로 쓴다.</summary>
        public bool HasAttachedElement(BaseEnums.UnitElement elementToCheck) => _combatElements.Contains(elementToCheck);

        public int GetAttachedElementRemainingTurns(BaseEnums.UnitElement elementToCheck)
            => _temporaryElementDurations.TryGetValue(elementToCheck, out int remaining) ? remaining : 0;

        public bool HasAnyCombatElement => _combatElements.Count > 0;

        /// <summary>
        /// 가장 최근에 이 유닛이 해결한 피해와 그 대상.
        /// 원소 부착은 언제나 피해 <b>뒤</b>에 오므로, 증폭 반응이 "방금 그 공격"을 되짚는 데 쓴다.
        /// </summary>
        public int LastResolvedDamage { get; private set; }
        public Unit LastResolvedTarget { get; private set; }

        /// <summary>원소 반응 재발동 내부 쿨다운 — 반응 ID → 마지막으로 일어난 자기 턴.</summary>
        private readonly Dictionary<int, int> _reactionCooldowns = new();

        public bool IsReactionReady(int reactionId, int intervalTurns)
            => intervalTurns <= 0 || !_reactionCooldowns.TryGetValue(reactionId, out int last) || TurnCount - last >= intervalTurns;

        public void MarkReactionOccurred(int reactionId) => _reactionCooldowns[reactionId] = TurnCount;

        public IEnumerable<BaseEnums.UnitElement> AttachedElements => _combatElements;

        public string GetCombatElementDisplay() => _combatElements.Count == 0 ? "None" : string.Join(", ", _combatElements);

        private void TickTemporaryCombatElements()
        {
            if (_temporaryElementDurations.Count == 0) return;

            bool changed = false;
            foreach (BaseEnums.UnitElement elementType in _temporaryElementDurations.Keys.ToList())
            {
                int remaining = _temporaryElementDurations[elementType] - 1;
                if (remaining > 0)
                {
                    _temporaryElementDurations[elementType] = remaining;
                    continue;
                }
                _temporaryElementDurations.Remove(elementType);
                _combatElements.Remove(elementType);
                changed = true;
            }
            if (changed) RefreshView();
        }

        // ══════════════════════════════════════════════════════
        // 고유 게이지
        // ══════════════════════════════════════════════════════

        public void SetCombatResourceMaximum(string resourceId, int maximum, bool resetCurrent = false)
        {
            if (string.IsNullOrWhiteSpace(resourceId)) return;
            if (!_combatResourceMaximums.ContainsKey(resourceId)) _combatResourceOrder.Add(resourceId);
            _combatResourceMaximums[resourceId] = Mathf.Max(0, maximum);
            _combatResources[resourceId] = resetCurrent || !_combatResources.ContainsKey(resourceId)
                ? 0
                : Mathf.Min(_combatResources[resourceId], _combatResourceMaximums[resourceId]);
            RefreshView();
        }

        public int GetCombatResource(string resourceId)
            => !string.IsNullOrWhiteSpace(resourceId) && _combatResources.TryGetValue(resourceId, out int value) ? value : 0;

        public int GetCombatResourceMaximum(string resourceId)
            => !string.IsNullOrWhiteSpace(resourceId) && _combatResourceMaximums.TryGetValue(resourceId, out int value) ? value : 0;

        public int AddCombatResource(string resourceId, int amount)
        {
            if (string.IsNullOrWhiteSpace(resourceId) || amount == 0) return GetCombatResource(resourceId);
            int next = Mathf.Clamp(GetCombatResource(resourceId) + amount, 0, GetCombatResourceMaximum(resourceId));
            _combatResources[resourceId] = next;
            RefreshView();
            return next;
        }

        public bool TryConsumeCombatResource(string resourceId, int amount)
        {
            if (amount <= 0) return true;
            int current = GetCombatResource(resourceId);
            if (current < amount) return false;
            _combatResources[resourceId] = current - amount;
            RefreshView();
            return true;
        }

        // ══════════════════════════════════════════════════════
        // 턴 · 라운드
        // ══════════════════════════════════════════════════════

        /// <summary>
        /// 이 유닛이 이번 라운드에 행동한 횟수. <b>지속시간 · 주기 · 내부 쿨다운의 유일한 시간 축이다.</b>
        /// </summary>
        public int TurnCount { get; private set; }

        /// <summary>
        /// 자기 턴을 연다. <see cref="ActionScheduler"/>가 행동 직전에 한 번만 부른다.
        /// 상태 지속시간이 줄고 지속피해 · 재생 · 주기형 효과가 진행된다.
        /// </summary>
        public void BeginTurn()
        {
            TurnCount++;
            if (HasClasses)
            {
                ClassCommandIndex = 0;
                BeginClassTurn();
                Codes.Command.MartialCommands.BeginTurn(this);
            }
            if (ControlAppliedCount > 0 &&
                TurnCount - LastControlledTurn >= Effects.Negative.ControlStatuses.DiminishResetTurns)
            {
                ControlAppliedCount = 0;
            }

            if (isControlled && --controlTurns <= 0) ControlEnds();
            TickTemporaryCombatElements();
            StatusController.TickTurn();
            Combat.Battlefield.OnAnchorTurn(this);
            Invoke(BaseEnums.UnitEventType.OnTurnStart, new EventContext(this));
        }

        /// <summary>자기 턴의 행동이 모두 끝났을 때 스케줄러가 부른다.</summary>
        public void EndTurn()
        {
            if (HasClasses) Combat.ActionDot.CloseCommandTurn(this);
            Invoke(BaseEnums.UnitEventType.OnTurnEnd, new EventContext(this));
        }

        internal void PrepareRoundResources()
        {
            TurnCount = 0; ClearToughness(); ResetBattleUltimateState();
            ManaCurr = ultimateResourceType == BaseEnums.UltimateResourceType.Passive ? ManaMax : 0;
            _roundGateDamageMultiplier = 1f;
            if (_damageWithoutGateMultiplier != 1f && GridManager.Instance != null &&
                !GridManager.Instance.heroList.Any(ally => ally != null && ally.IsOnField && Combat.SpecialAction.CanOpen(ally)))
                _roundGateDamageMultiplier = _damageWithoutGateMultiplier;
            RefreshView();
        }

        protected void DefaultRoundStartEvent(EventContext context)
        {
            RoundDamageDealt = 0;
            TurnCount = 0;
            ControlAppliedCount = 0;
            LastControlledTurn = -100000;
            LastResolvedDamage = 0;
            LastResolvedTarget = null;
            _reactionCooldowns.Clear();
            ResetCombatElements();
            if (HasClasses)
            {
                Codes.Command.MartialCommands.Reset(this);
                Codes.Command.DivineCommands.BeginBattle(this);
            }
            CastPassiveCode();
            Combat.Toughness.Ensure(this);
            if (UltimateCode?.IsPersistent == true) UltimateCode.CastCode();
        }

        protected void DefaultRoundEndEvent(EventContext context)
        {
            if (HasClasses) Codes.Command.MartialCommands.Reset(this);
            // 상태는 라운드가 끝나면 모두 정리한다(OnRemove가 리스너를 해제한다).
            StatusController.ClearAll();
            SpecialCode?.StopCode();
            if (UltimateCode?.IsPersistent == true) UltimateCode.StopCode();
            foreach (PassiveCode code in PassiveCodes) code?.StopCode();
            ResetCombatElements();
            ClearToughness();
            _combatResources.Clear();
            _combatResourceMaximums.Clear();
            _combatResourceOrder.Clear();
            ShieldMax = 0;
            ShieldCurr = 0;
            isControlled = false;
            controlTurns = 0;
            AttributesUpdate();
        }

        /// <summary>폐기할 객체의 코루틴·상태·정적 구독을 파괴 전에 해제한다. 사망/처치 이벤트는 발생시키지 않는다.</summary>
        internal void ClearCombatStateForRemoval()
        {
            StopAllCoroutines();
            NormalCode?.StopCode();
            Invoke(BaseEnums.UnitEventType.OnRoundEnd, new EventContext(this));
            isCasting = false;
        }

        // ══════════════════════════════════════════════════════
        // 런 저장 · 복원
        // ══════════════════════════════════════════════════════

        public void RestoreRunState(Core.UnitSaveData saveData)
        {
            if (saveData == null) return;

            RestoreCommandCharges(saveData);
            Level = Mathf.Max(1, saveData.level);
            Exp = Mathf.Max(0, saveData.exp);

            // 보상 코드는 칸 순서 그대로 다시 붙인다. 칸 규칙은 이미 지켜진 상태로 저장됐으므로 검사 없이 복원한다.
            foreach (int codeId in saveData.grantedPassiveCodeIds ?? new List<int>()) GrantPermanentPassive(codeId);
            if (saveData.activeRewardCodeSlots?.Count == RewardCodeSlotCount)
                ApplyRewardCodeInventory(saveData.activeRewardCodeSlots, saveData.storedRewardCodeIds ?? new List<int>());
            else if (saveData.storedRewardCodeIds?.Count > 0)
                ApplyRewardCodeInventory(rewardCodeSlots, saveData.storedRewardCodeIds);
            RestoreRewardGrowth(saveData);
            _permanentStacks.Clear();
            _permanentStackFractions.Clear();
            foreach (Core.PermanentStackSaveData stack in saveData.permanentStacks ?? new List<Core.PermanentStackSaveData>())
            {
                if (stack == null || string.IsNullOrWhiteSpace(stack.key)) continue;
                _permanentStacks[stack.key] = Mathf.Max(0, stack.value);
                _permanentStackFractions[stack.key] = Mathf.Clamp(stack.fraction, 0f, 0.9999f);
            }

            AttributesUpdate();
            // 영구 체력(영혼 등)이 붙은 뒤의 최대 체력으로 자른다. 순서를 바꾸면 저장된 체력이 잘려 나간다.
            HpCurr = Mathf.Clamp(saveData.currentHP, 0, HpMax);
            ManaCurr = Mathf.Clamp(saveData.ultimateResource, 0, ManaMax);
            RefreshView();
        }

        /// <summary>
        /// 런 상태를 저장 칸에 적는다. 전투 시작 스냅샷 · 전투 종료 덮어쓰기 · 런 저장이 모두 이 한 곳을 쓴다 —
        /// 세 경로가 따로 적으면 하나를 빠뜨려 보상 코드나 영혼이 라운드마다 사라진다.
        /// </summary>
        public void WriteRunState(Core.UnitSaveData saveData)
        {
            if (saveData == null) return;
            WriteCommandCharges(saveData);
            saveData.level = Level;
            saveData.exp = Exp;
            saveData.grantedPassiveCodeIds = grantedPassiveCodeIds.ToList();
            saveData.activeRewardCodeSlots = rewardCodeSlots.ToList();
            saveData.storedRewardCodeIds = storedRewardCodeIds.ToList();
            WriteRewardGrowth(saveData);
            saveData.permanentStacks = PermanentStackKeys.Select(key => new Core.PermanentStackSaveData
            {
                key = key,
                value = GetPermanentStacks(key),
                fraction = GetPermanentStackFraction(key),
            }).ToList();
        }

        /// <summary>전투 밖에서 파생 스탯을 다시 돌린다. 체력 비율을 보존한다.</summary>
        public void RefreshDerivedAttributes() => AttributesUpdate();

        // ══════════════════════════════════════════════════════
        // 활성 · 표시
        // ══════════════════════════════════════════════════════

        public void ActivateUnit()
        {
            isActive = true;
            if (currentCell == null) return;
            currentCell.isOccupied = true;
            currentCell.SetOccupiedUnit(this);
        }

        public void DeactivateUnit()
        {
            GameManager.Instance?.ActionScheduler?.Enrage.Forget(this);
            isActive = false;
            untargetableSourceCount = 0;
            if (ID > 0) LastActiveId = ID;
            ID = 0;
            currentNormalTarget = null;
            if (currentCell == null) return;

            currentCell.isOccupied = false;
            currentCell.SetPortrait(null);
            currentCell.SetOccupiedUnit(null);
            currentCell.reservedTime = 2f;
        }

        /// <summary>마지막으로 전장에 서 있을 때의 유닛 ID. <see cref="DeactivateUnit"/>이 ID를 지우기 직전 값이다.</summary>
        public int LastActiveId { get; private set; }

        /// <summary>전투가 끝난 뒤 쓰러진 아군을 제자리에 다시 세운다.</summary>
        public bool ReviveAfterBattle(float hpRatio = 1f)
        {
            if (isActive || currentCell == null || LastActiveId <= 0) return false;

            ID = LastActiveId;
            ActivateUnit();
            LoadSprite(PortraitPath);
            HpCurr = Mathf.Clamp(Mathf.CeilToInt(HpMax * Mathf.Clamp01(hpRatio)), 1, HpMax);
            RefreshView();
            return true;
        }

        public void RefreshView() => currentCell?.UpdateUI();

        /// <summary>로그에 쓸 위치 표기.</summary>
        public string FieldPositionLabel() => currentCell != null ? $"({currentCell.xPos}, {currentCell.yPos})" : "";

        public void NotifyBeneficialEffectReceived(Unit grantor)
        {
            AudioManager.PlayCue("common.status.positive");
            Invoke(BaseEnums.UnitEventType.OnBeneficialEffectReceived, new EventContext(this, grantor));
            grantor?.Invoke(BaseEnums.UnitEventType.OnBeneficialEffectGranted, new EventContext(grantor, this));
        }

        // 상태를 남기지 않는 폭발·해제도 동일 성공 이벤트를 사용한다. 호출자는 성공/재진입을 책임진다.
        internal void NotifyDebuffApplied(Unit source, Status.UnitStatus signal) => NotifyNegativeStatusGranted(source, signal);

        public int RemoveAllBeneficialStatuses() => RemoveBeneficialStatuses(_ => true);
        public int RemoveBeneficialStatuses(System.Func<Status.UnitStatus, bool> predicate)
        {
            var removable = GetAllStatuses().Where(s => !s.IsBattleRule &&
                (s.IsBeneficial || s.Category == BaseEnums.StatusCategory.Positive) && predicate(s)).ToList();
            foreach (var status in removable) RemoveStatus(status);
            return removable.Count;
        }

        private void NotifyNegativeStatusGranted(Unit grantor, Status.UnitStatus status)
        {
            AudioManager.PlayCue("common.status.negative");
            AnyNegativeStatusGranted?.Invoke(grantor, this, status);
        }

        // ══════════════════════════════════════════════════════
        // 이벤트 리스너
        // ══════════════════════════════════════════════════════
        // 각 UnitEventType은 하나의 컨텍스트 타입(Action<T>)만 쓴다. 섞이면 오류 로그를 남기고 무시한다.

        public void AddListener<T>(BaseEnums.UnitEventType eventType, Action<T> action)
        {
            if (action == null) return;
            if (!_eventDict.TryGetValue(eventType, out Delegate existing) || existing == null)
            {
                _eventDict[eventType] = action;
                return;
            }

            if (existing is Action<T> typed) _eventDict[eventType] = typed + action;
            else Debug.LogError($"[Unit] 이벤트 {eventType}에 이미 {existing.GetType()} 리스너가 있어 {typeof(Action<T>)}를 추가할 수 없습니다.");
        }

        public void RemoveListener<T>(BaseEnums.UnitEventType eventType, Action<T> action)
        {
            if (action == null) return;
            if (_eventDict.TryGetValue(eventType, out Delegate existing) && existing is Action<T> typed)
                _eventDict[eventType] = typed - action;
        }

        public void Invoke<T>(BaseEnums.UnitEventType eventType, T context)
        {
            if (!_eventDict.TryGetValue(eventType, out Delegate value) || value == null) return;
            if (value is Action<T> typed) typed.Invoke(context);
            else Debug.LogError($"[Unit] 이벤트 {eventType} 발행 타입 {BaseClasses.KoreanParticle.With(typeof(T), "이", "가")} 등록된 리스너 타입 {BaseClasses.KoreanParticle.With(value.GetType(), "과", "와")} 다릅니다.");
        }

        // ══════════════════════════════════════════════════════
        // 상태 (UnitStatusController 위임)
        // ══════════════════════════════════════════════════════

        public void AddStatus(Status.UnitStatus status) => StatusController.Add(status);
        public bool TryAddStatus(Status.UnitStatus status)
        {
            StatusController.Add(status);
            return status != null && status.ApplicationSucceeded;
        }
        public void RemoveStatus(int statusId) => StatusController.Remove(statusId);

        public void RemoveStatus(Entities.Status.UnitStatus status) => StatusController.RemoveInstance(status);
        public bool HasStatus(int statusId) => StatusController.Has(statusId);
        public bool HasStatusKey(string key) => StatusController.HasKey(key);
        public void RemoveStatusByKey(string key) => StatusController.RemoveByKey(key);
        public Status.UnitStatus GetStatus(int statusId) => StatusController.Get(statusId);
        public List<Status.UnitStatus> GetAllStatuses(int statusId) => StatusController.GetAll(statusId);
        public List<Status.UnitStatus> GetAllStatuses() => StatusController.GetAll();
        public List<Status.UnitStatus> GetStatuses() => StatusController.GetLive();

        public bool HasNegativeStatus()
            => GetAllStatuses().Any(status => status != null && status.CountsAsDebuff);

        public bool HasDamageOverTimeStatus() => ActiveEffectObjects().Any(effect => effect.IsDamageOverTime);

        public void RemoveAllNegativeStatuses(Unit source = null)
            => RemoveNegativeStatuses(_ => true, true, source);

        /// <summary>공통 정화 경로로 해로운 상태를 지정 개수만 제거한다. 중립 표식은 보존한다.</summary>
        public int CleanseNegativeStatuses(int count, Unit source = null)
        {
            var chosen = GetAllStatuses().Where(s => s.CountsAsDebuff).Take(Mathf.Max(0, count)).ToHashSet();
            return RemoveNegativeStatuses(chosen.Contains, chosen.Any(s => s.IsControl), source);
        }

        /// <summary>제어 또는 비제어 디버프 전부를 정화한다. 제어 정화는 별도 행동불능 타이머도 해제한다.</summary>
        public int CleanseDebuffs(bool control, Unit source = null)
            => RemoveNegativeStatuses(status => status.IsControl == control, control, source);

        private int RemoveNegativeStatuses(Func<Status.UnitStatus, bool> predicate, bool clearControl, Unit source)
        {
            List<Status.UnitStatus> removed = GetAllStatuses()
                .Where(s => s.CountsAsDebuff && predicate(s)).ToList();
            foreach (Status.UnitStatus status in removed)
                StatusController.RemoveInstance(status);
            // 제어는 별도 타이머도 쓴다. 상태만 지우면 정화 뒤에도 행동 불가가 남는다.
            bool timerCleared = clearControl && isControlled && !GetAllStatuses().Any(status => status.IsControl);
            if (timerCleared) ControlEnds();
            if (removed.Count > 0 || timerCleared)
                Effects.Vfx.StatusAffectedVfx.PlaySupport(this, source, "hit.support.cleanse");
            return removed.Count + (timerCleared && removed.Count == 0 ? 1 : 0);
        }
    }
}
