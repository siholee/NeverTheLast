using System;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Core;
using Entities;
using Managers.UI.Screens;
using UnityEngine;
using UnityEngine.SceneManagement;
using static BaseClasses.BaseEnums;

namespace Managers
{
    public partial class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }
        private RoundManager _roundManager;

        /// <summary>전투 행동을 중앙에서 예약·직렬 실행하는 스케줄러.</summary>
        public ActionScheduler ActionScheduler { get; } = new();
        public GridManager gridManager;
        public UIManager uiManager;
        public SfxManager sfxManager;
        public InventoryManager inventoryManager;
        public DragAndDropManager dragAndDropManager;
        public RunManager runManager;
        public RewardManager rewardManager;
        public RoundManager RoundManager => _roundManager;
        public bool RestUsedThisPreparation => restUsedThisPreparation;
        public int ShortRestCharges { get; private set; } = MaxShortRestCharges;

        public static void LoadMainMenuScene()
        {
            CleanupRunContext();
            SceneManager.LoadScene(SceneNames.MainMenu);
        }

        public static void LoadBattleScene()
        {
            if (Instance != null)
            {
                CleanupRunContext();
            }

            SceneManager.LoadScene(SceneNames.Game);
        }

        public GameState gameState;
        public int KillCount;

        // 준비 단계 타이머 관련
        public float preparationTime = 30f; // 준비 시간 (초)
        private float currentPreparationTime;
        private bool isPreparationTimerActive = false;

        // 전투에는 행동 수·기준 라운드에 따른 강제 종료가 없다.
        private bool isBattleActive = false;
        /// <summary>
        /// 현재 단계 타이머의 남은 비율(1 = 방금 시작, 0 = 시간 종료).
        /// HUD의 원형 프로그레스가 읽는다. 타이머가 돌지 않는 단계에서는 1을 반환한다.
        /// </summary>
        public float PhaseProgressRatio
        {
            get
            {
                if (isPreparationTimerActive && preparationTime > 0f)
                {
                    return Mathf.Clamp01(currentPreparationTime / preparationTime);
                }

                return 1f;
            }
        }

        /// <summary>
        /// HUD 게이지 옆에 띄울 숫자.
        /// 준비 단계의 남은 초다. 전투에는 제한 시간이 없어 0이다.
        /// </summary>
        public int PhaseRemainingSeconds
        {
            get
            {
                if (isPreparationTimerActive) return Mathf.Max(0, Mathf.CeilToInt(currentPreparationTime));
                return 0;
            }
        }

        private float eventStageEnteredAt;
        private StageEventData currentStageEvent;
        private StageEventChoiceData pendingEventChoice;

        /// <summary>
        /// 자리가 없어 <b>떠나보낼 사람을 고르는 중</b>인 영입 선택지. 고르거나 포기하면 비워진다.
        /// </summary>
        private StageEventChoiceData pendingRecruitChoice;
        private int eventDialogueIndex;
        private bool eventBattleInProgress;
        public bool IsEventBattleInProgress => eventBattleInProgress;

        // 사건(이벤트) 시스템: 페이즈 사이 어디서든 사건을 끼워 넣기 위한 스케줄러와,
        // 현재 사건이 끝난 뒤 이어서 실행할 연속 동작(continuation).
        private readonly EventScheduler _eventScheduler = new EventScheduler();
        private Action _eventResumeAction;
        public EventScheduler EventScheduler => _eventScheduler;


        // 아군 필드 상태 저장 (라운드 복원용)
        private List<UnitSaveData> allyFieldSnapshot;
        private bool restUsedThisPreparation;

        // 게임 데이터 관련
        public DataManager dataManager;
        public UnitDataList unitDataList;
        public ItemDataList itemDataList;
        public ResourceTokenDataList resourceTokenDataList;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                KillCount = 0;
                
                // 런타임에만 DontDestroyOnLoad 적용
                if (Application.isPlaying)
                {
                    DontDestroyOnLoad(gameObject);
                }

                EnsurePersistentManagers();
            }
            else
            {
                Destroy(gameObject);
            }
        }

        public void NextGameState(bool isGameOver)
        {
            if (isGameOver)
            {
                gameState = GameState.GameOver;
            }
            else
            {
                switch (gameState)
                {
                    case GameState.CharacterSelection:
                        gameState = GameState.Preparation;
                        StartPreparationTimer();
                        break;
                    case GameState.Preparation:
                        StartRound();
                        break;
                    case GameState.RoundInProgress:
                        gameState = GameState.RoundEnd;
                        isPreparationTimerActive = false;
                        isBattleActive = false;
                        break;
                    case GameState.RoundEnd:
                        gameState = GameState.Preparation;
                        StartPreparationTimer();
                        break;
                    case GameState.RewardSelection:
                        gameState = GameState.Preparation;
                        StartPreparationTimer();
                        break;
                    case GameState.EventStage:
                        CompleteEventStage();
                        break;
                    case GameState.RunComplete:
                        _eventScheduler.Clear();
                        SaveSystem.DeleteSave();
                        LoadMainMenuScene();
                        break;
                    case GameState.GameOver:
                        _eventScheduler.Clear();
                        SaveSystem.DeleteSave();
                        break;
                    default:
                        throw new ArgumentOutOfRangeException();
                }
            }
        }

        private void StartPreparationTimer()
        {
            currentPreparationTime = preparationTime;
            isPreparationTimerActive = false;
            uiManager?.ShowPreparationPhasePanel(restUsedThisPreparation, TakePreparationNote());
        }

        public void StartRound()
        {
            if (runManager == null || !runManager.RunActive || gameState != GameState.Preparation) return;
            if (_roundManager?.IsCurrentRestStage == true)
            {
                if (gameState == GameState.Preparation) runManager?.AdvanceToNextStage();
                return;
            }
            if (_roundManager != null && _roundManager.TryGetScheduledEvent(out StageEventData scheduledEvent))
            {
                EnterStageSlotEvent(scheduledEvent);
                return;
            }

            // 전투 시작 직전(before battle)은 사건 발생 지점이다.
            // 예약된 사건이 있으면 먼저 처리하고, 끝나면 실제 전투를 시작한다.
            RunEventCheckpoint(StartBattle);
        }

        private void StartBattle()
        {
            if (runManager == null || !runManager.RunActive || gameState is GameState.GameOver or GameState.RunComplete) return;
            int participants = GridManager.Instance?.ActiveAllyFieldCount ?? 0;
            if (participants < 1 || participants > CharacterSelectionManager.MaxSelection)
            {
                Debug.LogWarning("[전투] 출전 유닛은 1~5명이어야 합니다. 배치를 확인해 주세요.");
                return;
            }
            AudioManager.PlayCue("ui.battle.start");
            _newRecruitIds.Clear();
            gameState = GameState.RoundInProgress;
            Cell.PlacementModeActive = false;
            isPreparationTimerActive = false;
            uiManager?.HidePreparationPhasePanel();

            // 드랍은 이번 전투에서 쓰러뜨린 적만 센다.
            ResetBattleAccounting();
            CaptureBattleStart();

            // 아군 필드 상태 저장 (라운드 종료 후 복원용)
            SaveAllyFieldState();
            runManager?.SaveCurrentRun();

            isBattleActive = true;

            Debug.LogWarning("[GameManager] 🔥 라운드 시작 - GridManager.OnRoundStart() 호출");
            GridManager.Instance.OnRoundStart();
            // 써 둔 비약은 패시브가 걸린 뒤에 얹는다(사전준비 같은 시작 마나와 겹쳐도 큰 쪽이 남게).
            ApplyPendingTonic();

            // 유닛이 모두 배치·활성화된 뒤에 행동치를 초기화해야 한다.
            ActionScheduler.BeginRound();
        }

        // ── 경험치 지급량 ──────────────────────────────────────────
        // 아군 레벨이 스테이지 진행과 대략 보조를 맞추도록 스테이지 비례로 준다.
        // 적 레벨 = 스테이지이므로, 이 곡선이 아군/적 격차를 결정한다.
        //
        // 전투(처치 · 클리어) EXP는 필드의 파티 전원이 받는다. 훈련이 없어진 지금 성장의 유일한 원천이다.
        public const int ExpPerKillBase = 4;
        public const int ExpPerKillPerStage = 1;
        public const int ExpPerStageClearBase = 25;
        public const int ExpPerStageClearPerStage = 9;

        // ── 골드 수급 ──────────────────────────────────────────────
        // 소모품 가격이 스테이지에 비례하므로(RewardManager.ShopPrice) 수입도 스테이지에 비례한다.
        // 적 4기 기준 한 전투에 125 × 스테이지 + 50이 들어온다.
        public const int GoldPerKillPerStage = Combat.CombatKillEconomy.GoldPerKillPerStage;
        public const int GoldPerClearBase = 50;
        public const int GoldPerClearPerStage = 25;

        // 전투 중 획득한 EXP는 즉시 주지 않고 모아 둔다.
        // 라운드 종료 시 아군 필드를 전투 시작 시점 스냅샷으로 되돌리므로,
        // 복원이 끝난 뒤에 지급해야 성장이 사라지지 않는다.
        private int pendingPartyExp;

        /// <summary>
        /// 활성 아군 전원에게 EXP를 지급한다.
        /// </summary>
        public void GrantExpToParty(int amount)
        {
            if (GridManager.Instance == null) return;
            GrantExpTo(GridManager.Instance.heroList, amount);
        }

        /// <summary>
        /// 지정한 아군에게만 EXP를 지급한다. 보상 코드의 EXP 보너스(자신 — 배움의 열정, 파티 — 영웅담)를 여기서 한 번만 곱한다.
        /// </summary>
        private static void GrantExpTo(IEnumerable<Unit> heroes, int amount)
        {
            if (amount <= 0 || heroes == null) return;

            List<Unit> recipients = heroes.Distinct().Where(hero => hero != null && !hero.IsEnemy && hero.isActive).ToList();
            float partyBonus = PartyAuraBonus(code => code.PartyExpAuraBonus());
            foreach (Unit hero in recipients)
            {
                float selfBonus = hero.ActivePassiveCodesResolved().Sum(code => code.SelfExpBonus());
                hero.AddExp(Mathf.RoundToInt(amount * (1f + selfBonus + partyBonus)));
            }
        }

        /// <summary>
        /// 필드 아군(쓰러진 아군 포함, 벤치 제외)이 가진 "파티에서 중첩되지 않는" 보너스 중 가장 큰 값.
        /// 황금의 손 · 영웅담처럼 여러 명이 들어도 한 번만 세는 경제 코드가 쓴다.
        /// </summary>
        private static float PartyAuraBonus(Func<Codes.Base.PassiveCode, float> pick)
        {
            GridManager grid = GridManager.Instance;
            if (grid == null) return 0f;
            float best = 0f;
            foreach (Unit hero in grid.heroList)
            {
                if (hero == null || hero.IsEnemy || hero.currentCell == null || grid.IsBenchCell(hero.currentCell)) continue;
                foreach (Codes.Base.PassiveCode code in hero.ActivePassiveCodesResolved())
                    best = Mathf.Max(best, pick(code));
            }
            return best;
        }

        // ── 전투 골드 정산 ───────────────────────────────────────────
        // 처치 골드는 처치 순간 바로 주고, 보상 코드 · 쿠베라의 골드 보너스는 승리 때 (처치 + 승리 보수) 합계에 한 번 얹는다.
        // 전투 중 아군 유닛은 라운드 종료 복원으로 새로 세워지므로, 전투 동안 쌓인 보너스는 유닛이 아니라 여기에 둔다.
        private int _battleKillGold;
        private float _battleGoldBonus;

        /// <summary>이번 전투 승리 골드에 비율을 더한다(쿠베라 골드 러쉬 · 이자). 상한은 부르는 쪽이 지킨다.</summary>
        public void AddBattleGoldBonus(float ratio)
        {
            if (ratio > 0f) _battleGoldBonus += ratio;
        }

        public float BattleGoldBonus => _battleGoldBonus;

        private int CurrentStageForExp => Mathf.Max(1, _roundManager?.Stage ?? 1);

        /// <summary>이번 전투에서 처치한 적의 데이터 ID. 중복을 지우지 않는다 — 같은 적을 둘 잡아도 드랍표는 한 벌이다.</summary>
        private readonly List<int> _battleKilledEnemyIds = new();

        public IReadOnlyList<int> BattleKilledEnemyIds => _battleKilledEnemyIds;

        public void OnKillEnemy(Unit killed = null)
        {
            KillCount++;
            if (killed != null && killed.IsEnemy) _battleKilledEnemyIds.Add(killed.ID);
            int gold = Combat.CombatKillEconomy.GoldForStage(_roundManager?.Stage ?? 1);
            inventoryManager?.AddGold(gold);
            _battleKillGold += gold;
            pendingPartyExp += ExpPerKillBase + ExpPerKillPerStage * CurrentStageForExp;
            
            // 3의 배수 킬마다 토큰 보상 지급
            if (KillCount % 3 == 0)
            {
                for (int i = 0; i < 5; i++)
                {
                    int randomTokenId = UnityEngine.Random.Range(1, 9); // 1-8 사이의 무작위 tokenId
                    inventoryManager.AddToken(randomTokenId, 1);
                }
                Debug.Log($"킬 {KillCount}번째 달성! 무작위 토큰 5개를 지급했습니다.");
            }
        }

        private void Start()
        {
            gameState = GameState.Preparation;
            allyFieldSnapshot = new List<UnitSaveData>();
            sfxManager = GetComponent<SfxManager>();

            dataManager = GetComponent<DataManager>();
            unitDataList = dataManager.FetchUnitDataList();
            itemDataList = dataManager.FetchItemDataList();
            resourceTokenDataList = dataManager.FetchTokenDataList();

            gridManager.gameManager = this;
            gridManager.InitializeComponent();
            inventoryManager = GetComponent<InventoryManager>();
            inventoryManager.Initialize();

            _roundManager = new RoundManager(dataManager);
            StartFromIntent();
        }

        private void Update()
        {
            if (_roundManager != null && _roundManager.IsRoundInProgress)
            {
                _roundManager.UpdateRound();
            }

            // 전투 중에는 스케줄러가 행동 순서를 굴린다.
            // 유닛은 스스로 공격하지 않고 여기서 호출된 시점에만 행동한다.
            if (gameState == GameState.RoundInProgress)
            {
                ActionScheduler.Tick(Time.deltaTime);
            }

            // 준비 단계 타이머 처리
            if (gameState == GameState.Preparation && isPreparationTimerActive)
            {
                currentPreparationTime -= Time.deltaTime;
                
                // UI 업데이트 (음수가 되지 않도록 보정)
                int displayTime = Mathf.Max(0, Mathf.CeilToInt(currentPreparationTime));
                if (uiManager != null)
                {
                    uiManager.UpdateGameStatus(gameState, displayTime);
                }
                
                // 시간이 다 되면 자동 시작
                if (currentPreparationTime <= 0)
                {
                    StartRound();
                }
            }
            else if (gameState == GameState.RoundInProgress && isBattleActive)
            {
                // 남은 적 수 계산 (필드의 적 + 스폰 대기 중인 적)
                int remainingEnemies = GetRemainingEnemyCount();

                // 아군 전멸 체크
                if (Time.timeScale > 0 && !ActionScheduler.IsPresenting && AreAllAlliesDefeated())
                {
                    EndRoundByAllyDefeat();
                    return;
                }

                if (uiManager != null)
                {
                    uiManager.UpdateGameStatusWithEnemyCount(gameState, 0, remainingEnemies);
                }
            }
            else if (uiManager != null)
            {
                // 다른 상태일 때는 기본 상태만 표시
                if (gameState == GameState.RoundInProgress)
                {
                    // 라운드 진행 중이지만 타이머가 비활성화된 경우 (적 수만 표시)
                    int remainingEnemies = GetRemainingEnemyCount();
                    uiManager.UpdateGameStatusWithEnemyCount(gameState, 0, remainingEnemies);
                }
                else
                {
                    uiManager.UpdateGameStatus(gameState, 0);
                }
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (Core.DebugMode.SessionActive) Managers.UI.DevTools.DebugOverlay.EnsureBanner();
            if (!Core.DebugMode.SuiteRunning) HandleDebugInput();
#endif
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>보상/사건/시전 중에도 다음 시나리오를 같은 출발 상태에서 시작한다.</summary>
        public void DebugResetBattle()
        {
            Combat.PartyTreasury.Clear();
            rewardManager?.ResetRewardSelection();
            Core.DebugMode.BeginSession();
            bool restoreField = gameState == GameState.RoundInProgress && allyFieldSnapshot?.Count > 0;
            gameState = GameState.Preparation;
            StopAllCoroutines();
            _roundManager?.StopRound();
            ActionScheduler.EndRound();
            isPreparationTimerActive = isBattleActive = false;
            pendingPartyExp = 0;
            eventBattleInProgress = false;
            currentStageEvent = null;
            pendingEventChoice = null;
            pendingRecruitChoice = null;
            _eventResumeAction = null;
            _eventScheduler.Clear();
            restUsedThisPreparation = false;
            ShopPurchaseCount = 0;
            uiManager?.HidePreparationPhasePanel();
            uiManager?.HideRewardPanel();
            uiManager?.HideShopPanel();
            uiManager?.HideCharacterSelection();
            uiManager?.HideEventStagePanel();
            uiManager?.HideBattleResult();
            _battleResultSerial++;   // 대기 중이던 결과 창을 무른다
            if (gridManager != null)
            {
                foreach (Unit unit in gridManager.heroList.Concat(gridManager.enemyList).Where(u => u != null).ToList())
                    unit.DebugResetCombatState();
                gridManager.OnRoundEnd();
                if (restoreField) RestoreAllyFieldState();
                gridManager.ClearActiveEnemies();
            }
            allyFieldSnapshot?.Clear();
        }

        public void DebugLoadStage(int stage)
        {
            if (_roundManager == null) return;
            DebugResetBattle();
            _roundManager.InitializeStage(Mathf.Max(1, stage));
            _roundManager.LoadRound(Mathf.Max(1, stage));
            EnterNextStageAfterLoad();
        }

        public void DebugEndBattle(bool victory)
        {
            Core.DebugMode.BeginSession();
            if (gameState != GameState.RoundInProgress)
            {
                Debug.Log("[디버그] 승패 처리는 전투 중에만 가능합니다.");
                return;
            }
            // Die()를 반복하면 사망 분열/소환이 새 적을 만들 수 있다. 라운드 종료 경로로 처리한다.
            if (victory) EndRoundByEnemyDefeat();
            else EndRoundByAllyDefeat();
        }

        /// <summary>
        /// 디버그 입력. 에디터와 개발 빌드에만 들어간다.
        ///
        /// F1: 디버그 패널 열기/닫기 (조작은 전부 패널에 있다)
        /// F2: 적 전멸 — 지금 전투를 즉시 이긴다
        /// F3: 아군 무적 토글
        /// F4: 배속 순환 1 → 4 → 8배
        /// F9: 현재 테마의 사건을 즉시 실행(사건 연출 확인용)
        /// </summary>
        private void HandleDebugInput()
        {
            if (UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.F1))
            {
                UI.DevTools.DebugOverlay.Toggle();
                return;
            }
            if (UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.F2))
            {
                DebugEndBattle(true);
                return;
            }
            if (UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.F3))
            {
                UI.DevTools.DebugOverlay.ToggleAllyInvincible();
                return;
            }
            if (UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.F4))
            {
                UI.HUD.BattleHud.CycleSpeedFromInput();
                return;
            }

            if (!UnityEngine.Input.GetKeyDown(UnityEngine.KeyCode.F9)) return;
            if (gameState == GameState.EventStage) return;
            Core.DebugMode.BeginSession();

            StageEventData sample = _roundManager?.GetDebugSampleEvent() ?? BuildFallbackEvent();
            GameState previousState = gameState;
            Debug.Log($"[디버그] 사건 미리보기 실행: {sample?.title}");

            // 사건이 끝나면 원래 상태로 되돌린다(스테이지 진행에는 영향을 주지 않는다).
            // {deity} 치환은 EnterEvent 내부(PrepareRandomEventVariant)에서 처리된다.
            EnterEvent(sample, () =>
            {
                gameState = previousState;
                if (previousState == GameState.Preparation)
                {
                    uiManager?.ShowPreparationPhasePanel(restUsedThisPreparation);
                }
            });
        }
#endif

        private void OnDestroy()
        {
            ActionScheduler.Enrage.End();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void BeginRunAfterCharacterSelection()
        {
            if (_roundManager == null)
            {
                _roundManager = new RoundManager(dataManager);
                _roundManager.InitializeStage(1);
            }

            _roundManager.LoadRound(1);
            EnterNextStageAfterLoad();
            runManager?.SaveCurrentRun();
        }

        public void EnterPreparationAfterReward()
        {
            gameState = GameState.Preparation;
            restUsedThisPreparation = false;
            ShopPurchaseCount = 0;
            Cell.PlacementModeActive = false;
            if (!TryEnterThemeStory()) StartPreparationTimer();
        }

        private readonly HashSet<int> _newRecruitIds = new();
        private int _newRecruitStage = -1;
        public bool IsNewRecruit(Unit unit) => unit != null && _newRecruitStage == RoundManager.Stage &&
            gameState == GameState.Preparation && _newRecruitIds.Contains(unit.ID);
        private void MarkNewRecruit(int id)
        {
            if (_newRecruitStage != RoundManager.Stage) _newRecruitIds.Clear();
            _newRecruitStage = RoundManager.Stage;
            _newRecruitIds.Add(id);
        }

        public const string OdysseyRecruitEventId = "odyssey_orpheus_join";

        public void EnterNextStageAfterLoad()
        {
            if (_roundManager != null && _roundManager.TryGetScheduledEvent(out StageEventData scheduledEvent))
            {
                EnterStageSlotEvent(scheduledEvent);
            }
            else
            {
                EnterPreparationAfterReward();
            }
        }

        /// <summary>
        /// 테마 고정 슬롯(내용 슬롯 5) 사건 진입. 스테이지 자체가 사건으로 대체되며,
        /// 사건 종료 후에는 다음 스테이지로 진행한다.
        /// </summary>
        private void EnterStageSlotEvent(StageEventData stageEvent)
        {
            EnterEvent(stageEvent ?? BuildFallbackEvent(), () => runManager?.AdvanceToNextStage());
        }

        /// <summary>
        /// 페이즈 사이 어디서든 호출할 수 있는 일반 사건 진입점.
        /// </summary>
        /// <param name="stageEvent">표시할 사건 데이터.</param>
        /// <param name="onComplete">사건이 끝난 뒤 이어서 실행할 연속 동작. null이면 기본 진행.</param>
        public void EnterEvent(StageEventData stageEvent, Action onComplete)
        {
            if (stageEvent == null)
            {
                onComplete?.Invoke();
                return;
            }

            _eventResumeAction = onComplete;
            gameState = GameState.EventStage;
            isPreparationTimerActive = false;
            isBattleActive = false;
            eventStageEnteredAt = Time.unscaledTime;
            currentStageEvent = PrepareRandomEventVariant(stageEvent);
            pendingEventChoice = null;
            eventDialogueIndex = 0;
            uiManager?.ShowEventStagePanel(currentStageEvent, eventDialogueIndex);
        }

        private static StageEventData PrepareRandomEventVariant(StageEventData source)
        {
            if (source?.randomSpeakers == null || source.randomSpeakers.Count == 0) return source;
            string speaker = source.randomSpeakers[UnityEngine.Random.Range(0, source.randomSpeakers.Count)];
            return new StageEventData
            {
                id = source.id,
                themeId = source.themeId,
                stageInRound = source.stageInRound,
                tier = source.tier,
                requiresBossDefeatId = source.requiresBossDefeatId,
                triggerBossId = source.triggerBossId,
                triggerThemeId = source.triggerThemeId,
                triggerStageInRound = source.triggerStageInRound,
                requiresRunEventIds = source.requiresRunEventIds,
                allowUnlockedRecruit = source.allowUnlockedRecruit,
                requiresUnitInParty = source.requiresUnitInParty,
                title = source.title?.Replace("{deity}", speaker),
                oncePerRun = source.oncePerRun,
                blockedUnitIds = source.blockedUnitIds,
                randomSpeakers = source.randomSpeakers,
                choices = source.choices,
                // 대사 필드 복사/치환은 DTO의 CloneWithReplacement가 담당한다
                // (필드 추가 시 복사 누락으로 연출이 사라지는 것을 막기 위함).
                dialogue = source.dialogue?.Select(line => line.CloneWithReplacement("{deity}", speaker)).ToList(),
            };
        }

        /// <summary>
        /// 런타임에 사건을 예약한다. 다음 페이즈 체크포인트에서 발생한다.
        /// </summary>
        public void RequestEvent(StageEventData stageEvent)
        {
            _eventScheduler.Enqueue(stageEvent);
        }

        /// <summary>
        /// 페이즈 전환 지점에서 호출한다. 예약된 사건이 있으면 먼저 발생시키고,
        /// 사건 종료 후 <paramref name="continuation"/>을 이어서 실행한다.
        /// 사건을 삽입해 흐름을 가로챘으면 true, 없으면 false(=호출부가 continuation을 직접 진행).
        /// </summary>
        public bool TryRunEventCheckpoint(Action continuation)
        {
            StageEventData queued = _eventScheduler.TryDequeue();
            if (queued == null) return false;

            EnterEvent(queued, continuation);
            return true;
        }

        /// <summary>
        /// 페이즈 전환 지점에서 호출한다. 예약된 사건이 있으면 발생시키고 종료 후
        /// <paramref name="continuation"/>을 잇는다. 없으면 즉시 <paramref name="continuation"/>을 실행한다.
        /// 사건이 발생할 수 있는 세 지점(육성 종료 후, 전투 시작 전, 전투 승리 후 보상 전)에서 사용한다.
        /// </summary>
        public void RunEventCheckpoint(Action continuation)
        {
            if (!TryRunEventCheckpoint(continuation))
            {
                continuation?.Invoke();
            }
        }

        public void AdvanceEventDialogue()
        {
            if (gameState != GameState.EventStage || currentStageEvent == null) return;
            int dialogueCount = currentStageEvent.dialogue?.Count ?? 0;
            eventDialogueIndex = Mathf.Min(eventDialogueIndex + 1, dialogueCount);

            // 선택지가 없는 사건(인트로 등)은 대사가 끝나면 바로 종료한다.
            bool hasChoices = (currentStageEvent.choices?.Count ?? 0) > 0;
            if (eventDialogueIndex >= dialogueCount && !hasChoices)
            {
                CompleteEventStage();
                return;
            }

            uiManager?.ShowEventStagePanel(currentStageEvent, eventDialogueIndex);
        }

        /// <summary>
        /// 남은 대사를 한 번에 건너뛴다.
        /// 선택지가 있는 사건은 선택지 화면으로, 없는 사건(인트로 등)은 바로 종료로 간다.
        /// </summary>
        public void SkipEventDialogue()
        {
            if (gameState != GameState.EventStage || currentStageEvent == null) return;
            eventDialogueIndex = currentStageEvent.dialogue?.Count ?? 0;

            bool hasChoices = (currentStageEvent.choices?.Count ?? 0) > 0;
            if (!hasChoices)
            {
                CompleteEventStage();
                return;
            }

            uiManager?.ShowEventStagePanel(currentStageEvent, eventDialogueIndex);
        }

        public void SelectEventChoice(string choiceId)
        {
            if (gameState != GameState.EventStage || currentStageEvent?.choices == null) return;
            StageEventChoiceData choice = currentStageEvent.choices.FirstOrDefault(entry => entry.id == choiceId);
            if (choice == null) return;
            if (choice.grantUnitId > 0 && !CanRecruitUnit(choice.grantUnitId))
            {
                uiManager?.ShowEventMessage("현재 영입할 수 없는 동료입니다.");
                return;
            }

            if (string.Equals(choice.action, "pay_gold", StringComparison.OrdinalIgnoreCase))
            {
                int cost = Mathf.Max(0, choice.goldCostPerStage * (_roundManager?.Stage ?? 1));
                if (inventoryManager == null || !inventoryManager.TrySpendGold(cost))
                {
                    uiManager?.ShowEventMessage(string.IsNullOrWhiteSpace(choice.failureText)
                        ? $"골드가 부족합니다. 필요 골드: {cost}"
                        : choice.failureText.Replace("{cost}", cost.ToString()));
                    return;
                }
                uiManager?.ShowEventResolution(string.IsNullOrWhiteSpace(choice.successText)
                    ? $"공물로 {cost} 골드를 바쳤다."
                    : choice.successText.Replace("{cost}", cost.ToString()));
                ApplyEventChoiceRewards(choice);
                runManager?.SaveCurrentRun();
                return;
            }

            if (choice.battleEnemyId > 0)
            {
                MarkCurrentEventTriggered();
                BeginEventBattle(choice);
                return;
            }

            // 사건이 예약된 뒤 편성이 바뀌거나 구버전 저장을 불러와도 같은 유닛은 다시 합류할 수 없다.
            if (choice.grantUnitId > 0 && (IsUnitInParty(choice.grantUnitId) ||
                choice.grantToBench && GridManager.Instance.heroList.Any(hero => hero != null && !hero.IsEnemy &&
                    hero.LastActiveId == choice.grantUnitId && hero.currentCell?.unit == hero.gameObject)))
            {
                MarkCurrentEventTriggered();
                runManager?.SaveCurrentRun();
                string recruitName = unitDataList.units.Find(u => u.id == choice.grantUnitId)?.name ?? "동료";
                uiManager?.ShowEventResolution($"{BaseClasses.KoreanParticle.With(recruitName, "은", "는")} 이미 일행에 있다.");
                return;
            }

            // 자리가 없는 채로 합류시키면 영입이 조용히 실패한다. 먼저 자리를 묻는다.
            if (choice.grantUnitId > 0 && !HasRoomForRecruit(choice))
            {
                BeginRecruitRosterPrompt(choice);
                return;
            }

            ApplyEventChoiceRewards(choice);
            runManager?.SaveCurrentRun();
            uiManager?.ShowEventResolution(choice.successText ?? "사건이 끝났다.");
        }

        // ── 영입 자리 비우기 ─────────────────────────────────────────

        /// <summary>이 유닛을 지금 받을 수 있는가. 이미 일행이면 자리를 묻지 않는다.</summary>
        private static bool HasRoomForRecruit(StageEventChoiceData choice)
        {
            GridManager grid = GridManager.Instance;
            if (grid == null) return false;
            if (grid.heroList.Any(hero => hero != null && hero.isActive && !hero.IsEnemy && hero.ID == choice.grantUnitId))
            {
                return true;
            }
            return grid.HasAvailableAllySlot() && (!choice.grantToBench || grid.HasAvailableBenchSlot());
        }

        /// <summary>자리가 없다고 알리고, 떠나보낼 사람을 고르거나 합류를 포기하게 한다.</summary>
        private void BeginRecruitRosterPrompt(StageEventChoiceData choice)
        {
            List<Unit> leavable = GetDismissableUnits(choice.grantToBench);
            if (leavable.Count == 0)
            {
                MarkCurrentEventTriggered();
                // 메인 혼자 자리를 다 채우는 편성은 없지만, 그래도 막다른 길을 만들지 않는다.
                uiManager?.ShowEventResolution(string.IsNullOrWhiteSpace(choice.failureText)
                    ? "자리를 비울 수 없었다. 합류는 없던 일이 되었다."
                    : choice.failureText);
                return;
            }

            pendingRecruitChoice = choice;
            uiManager?.ShowEventRosterPrompt(
                string.IsNullOrWhiteSpace(choice.rosterFullText)
                    ? "자리가 꽉 찼다. 새로 맞이하려면 누군가가 떠나야 할 것 같다."
                    : choice.rosterFullText,
                leavable, choice.recruitDeclineText);
        }

        /// <summary>
        /// 떠나보낼 수 있는 아군. 메인 캐릭터가 없어졌으므로(무한 모드 단일화) 필드의 아군 누구나 된다.
        /// </summary>
        private static List<Unit> GetDismissableUnits(bool benchOnly = false)
        {
            GridManager grid = GridManager.Instance;
            if (grid == null) return new List<Unit>();

            return grid.heroList
                .Where(hero => hero != null && hero.isActive && !hero.IsEnemy &&
                    (!benchOnly || grid.IsBenchCell(hero.currentCell)))
                .ToList();
        }

        /// <summary>한 명을 떠나보내고 기다리던 합류를 마무리한다. 사건 화면이 부른다.</summary>
        public void DismissUnitForRecruit(int unitId)
        {
            if (gameState != GameState.EventStage) return;
            StageEventChoiceData choice = pendingRecruitChoice;
            if (choice == null) return;

            Unit leaving = GetDismissableUnits(choice.grantToBench).FirstOrDefault(hero => hero.ID == unitId);
            if (leaving == null) return;

            string leavingName = leaving.UnitName;
            Cell vacated = leaving.currentCell;
            GridManager.Instance.RetireUnit(leaving);
            GridManager.Instance.PruneUnitLists();

            // 비운 칸의 예약을 즉시 푼다.
            //
            // <see cref="Unit.DeactivateUnit"/>가 죽은 자리를 2초간 잠그는 것은
            // <b>전투 중에 그 자리로 곧바로 다시 소환되는 것</b>을 막기 위해서다.
            // 여기는 사건 중이라 그 이유가 없고, 풀지 않으면 같은 프레임에 이어지는 영입이
            // 방금 비운 칸을 못 보고 조용히 실패한다.
            if (vacated != null) vacated.reservedTime = 0f;

            pendingRecruitChoice = null;
            ApplyEventChoiceRewards(choice);
            runManager?.SaveCurrentRun();
            if (ThemeStoryActive) { FinishThemeRecruit(true); return; }
            string joined = choice.successText ?? "새로운 동료가 합류했다.";
            uiManager?.ShowEventResolution($"{BaseClasses.KoreanParticle.With(leavingName, "은", "는")} 일행과 헤어졌다.\n{joined}");
        }

        /// <summary>자리를 비우지 않고 합류를 포기한다. 사건 화면이 부른다.</summary>
        public void CancelRecruitForRoster()
        {
            if (gameState != GameState.EventStage) return;
            StageEventChoiceData choice = pendingRecruitChoice;
            if (choice == null) return;

            pendingRecruitChoice = null;
            if (ThemeStoryActive) { FinishThemeRecruit(false); return; }
            MarkCurrentEventTriggered();
            runManager?.SaveCurrentRun();
            uiManager?.ShowEventResolution(string.IsNullOrWhiteSpace(choice.failureText)
                ? "자리를 비우지 않기로 했다. 합류는 없던 일이 되었다."
                : choice.failureText);
        }

        private void BeginEventBattle(StageEventChoiceData choice)
        {
            pendingEventChoice = choice;
            eventBattleInProgress = true;
            uiManager?.HideEventStagePanel();
            SaveAllyFieldState();
            if (_roundManager == null || !_roundManager.StartEventBattle(choice.battleEnemyId))
            {
                eventBattleInProgress = false;
                uiManager?.ShowEventResolution("전투를 시작할 수 없습니다.");
                return;
            }

            // 사건 전투도 결과 화면과 딜 그래프를 쓴다. 시작 시점 값을 여기서도 잡아야 지난 전투 값이 남지 않는다.
            ResetBattleAccounting();
            CaptureBattleStart();
            _newRecruitIds.Clear();
            gameState = GameState.RoundInProgress;
            isBattleActive = true;
            GridManager.Instance.OnRoundStart();
            ApplyPendingTonic();
            ActionScheduler.BeginRound();
        }

        /// <summary>일반·사건 전투 모두 직전 전투의 처치·추가 골드·재보 집계를 이어받지 않는다.</summary>
        private void ResetBattleAccounting()
        {
            runManager?.BeginAchievementBattle(eventBattleInProgress ? currentStageEvent?.id : null);
            _battleKilledEnemyIds.Clear();
            _battleKillGold = 0;
            _battleGoldBonus = 0f;
            Combat.PartyTreasury.BeginBattle();
        }

        public void CompleteEventStage()
        {
            if (gameState != GameState.EventStage) return;
            uiManager?.HideEventStagePanel();

            // 사건을 비우기 전에 해금을 먼저 찍는다.
            // 어느 선택지로 끝났든 — 합류·거절·자리 부족·전투 패배 — 이 한 지점을 지나므로
            // 여기서 한 번만 다룬다.
            GrantRecruitUnlock(currentStageEvent);

            currentStageEvent = null;
            pendingEventChoice = null;
            pendingRecruitChoice = null;
            eventDialogueIndex = 0;

            // 사건 진입 시 지정한 연속 동작으로 흐름을 이어간다.
            // 지정되지 않았다면(구형 호출 경로) 기본적으로 다음 스테이지로 진행한다.
            Action resume = _eventResumeAction;
            _eventResumeAction = null;
            if (resume != null)
            {
                resume.Invoke();
            }
            else
            {
                runManager?.AdvanceToNextStage();
            }
        }

        private StageEventData BuildFallbackEvent()
        {
            string theme = _roundManager?.CurrentThemeName ?? "낯선";
            return new StageEventData
            {
                id = "fallback_event",
                themeId = _roundManager?.CurrentThemeId ?? 0,
                stageInRound = _roundManager?.ContentSlotInRound ?? 5,
                title = $"{theme}의 갈림길",
                dialogue = new List<StageEventDialogueData>
                {
                    new StageEventDialogueData { speaker = "여행자", text = "잠시 숨을 고르며 다음 길을 살핀다." },
                },
                choices = new List<StageEventChoiceData>
                {
                    new StageEventChoiceData { id = "continue", text = "길을 계속 간다.", action = "continue", successText = "일행은 다시 여정을 시작했다." },
                },
            };
        }

        public const int MaxShortRestCharges = 2;

        /// <summary>휴식의 향로로 늘릴 수 있는 짧은 휴식 상한(Detail_17 §6). 긴 휴식은 여전히 2로 되돌린다.</summary>
        public const int MaxShortRestChargesWithIncense = 3;

        /// <summary>짧은 휴식 횟수를 더한다. 상한에 이미 닿았으면 false.</summary>
        public bool TryGrantShortRestCharges(int amount)
        {
            if (amount <= 0 || ShortRestCharges >= MaxShortRestChargesWithIncense) return false;
            ShortRestCharges = Mathf.Min(MaxShortRestChargesWithIncense, ShortRestCharges + amount);
            return true;
        }
        public const int LongRestFoodCost = 40;
        public const float ShortRestHealRatio = 0.50f;

        public bool CanRest => gameState == GameState.Preparation && !restUsedThisPreparation;
        public bool IsFreeLongRestPreparation => _roundManager?.IsCurrentRestStage == true;
        public int CurrentLongRestFoodCost => IsFreeLongRestPreparation ? 0 : LongRestFoodCost;

        public void OpenRestFromPreparation()
        {
            if (!CanRest) return;
            uiManager?.ShowRestPanel();
        }

        /// <summary>짧은 휴식 — 긴 휴식 사이 두 번. 살아 있는 파티원의 최대 체력 50%를 회복한다.</summary>
        public bool TryShortRest()
        {
            if (!CanRest || IsFreeLongRestPreparation || ShortRestCharges <= 0) return false;

            HealActiveHeroesByRatio(ShortRestHealRatio);
            foreach (Unit hero in GridManager.Instance.heroList) hero?.RecoverCommandCharges(false);
            ShortRestCharges--;
            CompleteRest($"짧은 휴식 완료: 파티 체력 {Mathf.RoundToInt(ShortRestHealRatio * 100f)}% 회복 · 짧은 충전·주문 슬롯 회복");
            return true;
        }

        /// <summary>
        /// 긴 휴식 — 식량 40을 쓰고 전원을 부활 · 완전 회복하며 마나와 짧은 휴식 횟수를 되돌린다.
        /// </summary>
        public bool TryLongRest()
        {
            int cost = CurrentLongRestFoodCost;
            if (!CanRest || inventoryManager == null || cost > 0 && !inventoryManager.TryConsumeFood(cost)) return false;

            foreach (Unit hero in GridManager.Instance.heroList)
            {
                if (hero == null || hero.IsEnemy) continue;
                if (!hero.isActive) hero.ReviveAfterBattle(1f);
                if (hero.isActive) hero.RestoreHpOutsideCombat(hero.HpMax);
                hero.RestoreUltimateResourceOutsideCombat();
                hero.RecoverCommandCharges(true);
            }

            ShortRestCharges = MaxShortRestCharges;
            CompleteRest(cost == 0 ? "무료 긴 휴식 완료: 파티 부활·완전 회복 · 모든 충전·주문 슬롯 회복 · 소모품 사용 없음" : $"긴 휴식 완료: 식량 {cost} 소모 · 파티 완전 회복 · 모든 충전·주문 슬롯 회복");
            return true;
        }

        private void CompleteRest(string note)
        {
            restUsedThisPreparation = true;
            uiManager?.HideRestPanel();
            runManager?.SaveCurrentRun();
            uiManager?.ShowPreparationPhasePanel(restUsedThisPreparation, note);
        }

        /// <summary>준비 화면이 다음에 뜰 때 안내 줄에 얹을 문장. 한 번 읽으면 비운다.</summary>
        private string _pendingPreparationNote;

        /// <summary>테마 회복은 식량·휴식 횟수·생명력을 쓰지 않으며 전투 치유 이벤트를 발행하지 않는다.</summary>
        public void RecoverPartyForThemeTransition()
        {
            if (runManager == null || !runManager.RunActive || gameState == GameState.GameOver) return;
            foreach (Unit hero in GridManager.Instance.heroList)
            {
                if (hero == null || hero.IsEnemy || hero.IsSummon) continue;
                if (!hero.isActive) hero.ReviveAfterBattle(1f);
                if (!hero.isActive) continue;
                hero.RestoreHpOutsideCombat(hero.HpMax);
                hero.ClearUltimateResource();
            }
            _pendingPreparationNote = "새 테마 진입: 아군 전원 부활·체력 완전 회복 · 초월 자원 초기화";
        }

        private string TakePreparationNote()
        {
            string note = _pendingPreparationNote;
            _pendingPreparationNote = null;
            return note;
        }

        public void OpenDeckSetupFromPreparation()
        {
            if (gameState != GameState.Preparation) return;

            // 배치 모드를 켜 놓일 자리를 빛낸다. 다시 누르면 끈다.
            Cell.PlacementModeActive = !Cell.PlacementModeActive;
            uiManager?.ShowPreparationPhasePanel(
                restUsedThisPreparation,
                Cell.PlacementModeActive
                    ? "덱 구성: 빛나는 칸이 놓을 수 있는 자리입니다. 카드를 끌어 옮기고(다른 카드 위에 놓으면 자리를 바꿉니다), 짧게 누르면 캐릭터 창이 열립니다."
                    : "덱 구성을 닫았습니다. 준비 중에는 언제든 카드를 끌어 배치를 바꿀 수 있습니다.");
        }

        // ── 상점 ─────────────────────────────────────────────────────

        /// <summary>
        /// 준비 페이즈 한 번에 살 수 있는 횟수.
        ///
        /// 가격만으로는 후반을 막지 못한다 — 누적 골드가 스테이지 제곱으로 불어나므로
        /// 횟수를 묶지 않으면 스테이지마다 파티를 완전 회복시킬 수 있고, 그러면 체력 소모가
        /// 런의 압박에서 빠진다. 상점은 휴식과 독립된 준비 메뉴지만 구매 횟수는 제한한다.
        /// </summary>
        public const int MaxShopPurchases = 2;

        /// <summary>이번 준비 페이즈에 이미 산 횟수.</summary>
        public int ShopPurchaseCount { get; private set; }

        public int ShopPurchasesLeft => Mathf.Max(0, MaxShopPurchases - ShopPurchaseCount);

        /// <summary>보스전 준비에서도 연다. 보스 앞에서 회복약을 사는 것이 상점의 쓸모다.</summary>
        public bool CanOpenShop => gameState == GameState.Preparation;

        public void OpenShopFromPreparation()
        {
            if (!CanOpenShop) return;
            uiManager?.ShowShopPanel();
        }

        internal int ShopRecruitPrice(UnitData unit)
            => (int)Math.Min(int.MaxValue, (long)unit.shopRecruitPrice * Mathf.Max(1, RoundManager.Stage));

        internal string ShopRecruitBlockReason(UnitData unit)
        {
            GridManager grid = GridManager.Instance;
            if (!CanOpenShop) return "준비 중에만 영입";
            if (unit?.enabled != true || unit.shopRecruitPrice <= 0 || grid == null || inventoryManager == null)
                return "영입할 수 없음";
            if (grid.heroList.Any(hero => hero != null && !hero.IsEnemy && !hero.IsSummon &&
                hero.currentCell != null && (hero.ID > 0 ? hero.ID : hero.LastActiveId) == unit.id))
                return "이미 일행에 있음";
            if (!grid.HasAvailableAllySlot()) return "빈 자리 없음";
            if (ShopPurchasesLeft <= 0) return "구매 한도";
            if (inventoryManager.Gold < ShopRecruitPrice(unit)) return "골드 부족";
            return null;
        }

        internal bool TryRecruitFromShop(UnitData unit, out string reason)
        {
            reason = ShopRecruitBlockReason(unit);
            if (reason != null) return false;

            int price = ShopRecruitPrice(unit);
            if (!inventoryManager.TrySpendGold(price))
            {
                reason = "골드 부족";
                return false;
            }
            if (!RecruitSupportUnit(unit.id))
            {
                inventoryManager.AddGold(price);
                reason = "합류할 수 없음";
                return false;
            }

            GridManager.Instance.RequestFieldLayoutRefresh();
            NotifyShopPurchase();
            return true;
        }

        /// <summary>상점에서 한 번 샀다. 횟수는 준비 페이즈가 바뀔 때 0으로 돌아간다.</summary>
        public void NotifyShopPurchase()
        {
            ShopPurchaseCount = Mathf.Min(MaxShopPurchases, ShopPurchaseCount + 1);
            runManager?.SaveCurrentRun();
        }

        // ── 소모품: 전투 비약 · 코드 도구 (Detail_17 §6) ─────────────

        /// <summary>넥타르는 준비 중 선택 아군에게 즉시 사용한다. 영구 스탯만 올리고 부활시키지 않는다.</summary>
        public bool TryUseNectar(int itemId,Unit unit,out string reason)
        {
            reason="";
            if(gameState!=GameState.Preparation){reason="준비 중에만 사용";return false;}
            var item=inventoryManager?.Find(itemId);
            if(item?.IsNectar!=true || item.nectarFlatStats==null || item.nectarFlatStats.Count==0){reason="넥타르가 아님";return false;}
            if(unit==null || !Combat.AttackForms.PartyUnits().Contains(unit)){reason="받을 아군 없음";return false;}
            if(!item.nectarFlatStats.All(pair=>System.Enum.TryParse(pair.Key,true,out BaseClasses.BaseEnums.StatType stat) && (int)stat>=0 &&
                (int)stat<UnitStats.StatCount && pair.Value>0 && !float.IsNaN(pair.Value)&&!float.IsInfinity(pair.Value)))
            {reason="능력치 데이터 오류";return false;}
            if(!inventoryManager.RemoveItem(itemId)){reason="보유 수량 없음";return false;}
            unit.ApplyNectar(item);
            runManager?.SaveCurrentRun();return true;
        }

        public int PendingTonicItemId { get; private set; }

        public void RestorePendingTonic(int itemId) => PendingTonicItemId = Mathf.Max(0, itemId);

        /// <summary>비약을 쓴다. 준비 페이즈에서만, 이미 써 둔 비약이 없을 때만 된다. 아이템은 이 순간 소모된다.</summary>
        public bool TryUseTonic(int itemId, out string reason)
        {
            reason = "";
            ItemData item = inventoryManager?.Find(itemId);
            if (gameState != GameState.Preparation) { reason = "준비 중에만 쓸 수 있습니다"; return false; }
            if (item == null || !item.IsTonic) { reason = "비약이 아닙니다"; return false; }
            if (PendingTonicItemId > 0) { reason = "이번 전투에 이미 비약을 썼습니다"; return false; }
            if (!inventoryManager.RemoveItem(itemId)) { reason = "아이템이 없습니다"; return false; }
            PendingTonicItemId = itemId;
            runManager?.SaveCurrentRun();
            Debug.Log($"[비약] {item.name} — 다음 전투에 적용");
            return true;
        }

        private void ApplyPendingTonic()
        {
            if (PendingTonicItemId <= 0) return;
            ItemData item = inventoryManager?.Find(PendingTonicItemId);
            PendingTonicItemId = 0;
            if (item == null) return;
            foreach (Unit hero in GridManager.Instance.heroList.Where(hero => hero != null && hero.isActive && hero.IsOnField))
                Effects.Buffs.TonicEffect.Apply(hero, item);
            if (Codes.Passive.AstolfoTravelKit.TryPreserveBattleConsumable())
            {
                inventoryManager.AddItem(item.id);
                Debug.Log($"[비약] 아스톨포 — {item.name} 보존");
            }
            Debug.Log($"[비약] {item.name} 적용");
        }

        /// <summary>승급의 인장 — 같은 칸에서 한 단계 위 코드로 바꾸고 인장을 소모한다.</summary>
        public bool UseSeal(int itemId, Unit unit, int fromCodeId, int toCodeId, string instanceId = null)
        {
            ItemData item = inventoryManager?.Find(itemId);
            if (item == null || !item.IsSeal || unit == null || gameState != GameState.Preparation) return false;
            if (Codes.Base.RewardCodeCatalog.TierOf(toCodeId) > item.sealMaxTier) return false;
            bool validTarget = fromCodeId == 512
                ? Codes.Base.RewardCodeCatalog.HarmonySealChoices.Contains(toCodeId)
                : Codes.Base.RewardCodeCatalog.SealTargetOf(fromCodeId) == toCodeId;
            if (!validTarget) return false;
            if (inventoryManager.CountItem(itemId) <= 0 || !unit.TryReplaceRewardCode(fromCodeId, toCodeId, instanceId)) return false;
            inventoryManager.RemoveItem(itemId);
            runManager?.SaveCurrentRun();
            return true;
        }

        /// <summary>구형 호출 호환. 코드는 무료로 아군 보관함에 이동하고 두루마리는 소모하지 않는다.</summary>
        public bool UseTransferScroll(int itemId, Unit giver, int codeId, Unit receiver)
        {
            if (giver == null || receiver == null || giver == receiver) return false;
            int index = giver.RewardCodeSlots.ToList().IndexOf(codeId);
            bool stored = index < 0;
            if (stored) index = giver.StoredRewardCodeIds.ToList().IndexOf(codeId);
            if (index < 0) return false;
            return Combat.RewardCodeInventory.TryMove(new Combat.RewardCodeInventory.Drag
                { Owner = giver, Stored = stored, Index = index, CodeId = codeId }, receiver, true);
        }

        public void OpenInventoryFromPreparation()
        {
            if (gameState != GameState.Preparation) return;
            uiManager?.ShowInventoryPanel();
        }

        public void RestorePreparationState(bool restUsed, int shortRestCharges, int shopPurchaseCount = 0)
        {
            restUsedThisPreparation = restUsed;
            ShortRestCharges = Mathf.Clamp(shortRestCharges, 0, MaxShortRestChargesWithIncense);
            ShopPurchaseCount = Mathf.Clamp(shopPurchaseCount, 0, MaxShopPurchases);
            if (gameState == GameState.Preparation)
            {
                uiManager?.ShowPreparationPhasePanel(restUsedThisPreparation);
            }
        }

        /// <summary>출전 중인 아군의 최대 체력 대비 비율만큼 회복한다. 쓰러진 유닛은 일어나지 않는다.</summary>
        private void HealActiveHeroesByRatio(float ratio)
        {
            foreach (Unit hero in GridManager.Instance.heroList)
            {
                if (hero != null && hero.isActive && !hero.IsEnemy)
                {
                    hero.RestoreHpOutsideCombat(Mathf.CeilToInt(hero.HpMax * Mathf.Clamp01(ratio)));
                }
            }
        }

        private int GetRemainingEnemyCount()
        {
            int fieldEnemies = 0;

            // 필드에 있는 적 수 계산 (벤치에 있는 적은 제외)
            foreach (Unit enemy in GridManager.Instance.enemyList)
            {
                if (enemy != null && enemy.isActive)
                {
                    // 벤치에 있는 유닛은 제외 (적이 벤치에 있을 가능성은 낮지만 안전을 위해)
                    if (GridManager.Instance.IsBenchCell(enemy.currentCell))
                    {
                        continue;
                    }
                    fieldEnemies++;
                }
            }

            return fieldEnemies;
        }

        private bool AreAllAlliesDefeated()
        {
            // 필드에 있는 아군 수 계산 (벤치 제외)
            foreach (Unit ally in GridManager.Instance.heroList)
            {
                if (ally != null && ally.isActive)
                {
                    // 벤치에 있는 유닛은 제외, 필드에 있는 아군만 체크
                    if (!GridManager.Instance.IsBenchCell(ally.currentCell))
                    {
                        return false; // 필드에 살아있는 아군이 있으면 false
                    }
                }
            }
            return true; // 필드에 살아있는 아군이 없으면 true
        }

        public void EndRoundByEnemyDefeat()
        {
            if (AreAllAlliesDefeated()) { EndRoundByAllyDefeat(); return; }
            // 적 전멸로 인한 라운드 승리.
            isBattleActive = false;
            Debug.Log("모든 적을 처치했습니다! 라운드 승리!");
            _battleEndReason = "적 전멸";
            _battleEnemiesLeft = 0;
            EndRound(true);
        }

        private void EndRoundByAllyDefeat()
        {
            // 아군 전멸로 인한 라운드 종료 (패배 처리)
            isBattleActive = false;
            
            int remainingEnemies = GetRemainingEnemyCount();
            _battleEndReason = "아군 전멸";
            _battleEnemiesLeft = remainingEnemies;
            Debug.Log($"아군 전멸 — 런 종료. 남은 적 {remainingEnemies}기.");
            
            // 라운드 종료 처리
            EndRound(false);
        }

        private void EndRound(bool victory)
        {
            runManager?.FlushAchievementBattle();
            AudioManager.PlayCue(victory ? "ui.battle.victory" : "ui.battle.defeat");
            _roundManager?.StopRound();
            gameState = GameState.RoundEnd;
            Combat.DamageMeter.End();
            Combat.CombatLog.End(victory, _battleEndReason ?? (victory ? "적 전멸" : "패배"));
            // 쓰러진 아군은 필드 복원이 되살리기 전에 세어야 한다.
            BattleResultData result = BeginBattleResult(victory);
            // 궁극기 자원만 전투 종료 정리보다 먼저 회수한다. 상태이상·방어막·고유 전투 자원은
            // 기존 OnRoundEnd 정리를 그대로 거쳐 다음 전투로 넘어가지 않는다.
            CaptureAllyBattleState();
            // 마지막 카드가 부서지는 동안 카메라가 아군 쪽으로 다시 잡히지 않게 붙든다.
            GridManager.Instance?.HoldCamera(BattleResultDelay);
            GridManager.Instance?.OnRoundEnd();
            CaptureCleanedAllyHealth();
            
            // 아군 필드 상태 복원 (게임 오버가 아닌 경우에만)
            if (victory)
            {
                RestoreAllyFieldState();
            }
            GridManager.Instance?.ClearActiveEnemies();

            if (!victory)
            {
                pendingPartyExp = 0;
                gameState = GameState.GameOver;
                if (runManager != null) runManager.EndFailedRun();
                else SaveSystem.DeleteSave();
                FinishBattleResult(result);
                result.GameOver = true;
                result.NextStep = "메인 메뉴";
                // 예전에는 여기서 아무 화면 없이 멈췄다. 결과 화면이 런 종료를 알리고 메인 메뉴로 보낸다.
                PresentBattleResult(result, LoadMainMenuScene);
                return;
            }

            // 필드 복원이 끝난 뒤에 EXP를 지급한다(복원 전에 주면 스냅샷에 덮여 사라진다).
            int earnedExp = pendingPartyExp;
            pendingPartyExp = 0;
            if (victory)
            {
                earnedExp += ExpPerStageClearBase + ExpPerStageClearPerStage * CurrentStageForExp;
                earnedExp += ColosseumClearCompensationKills * (ExpPerKillBase + ExpPerKillPerStage * CurrentStageForExp);
            }
            // 승리 정산 코드(축적의 서 · 목욕재계 · 죽은 자의 소생)는 복원된 유닛 위에서 일한다.
            SettleBattleCodes(victory);
            GrantExpToParty(earnedExp);
            result.ExpGained = Mathf.Max(0, earnedExp);

            if (victory)
            {
                GrantClearGold();
                QueueBossClearEvents();
                // 사건 안의 임시 전투는 그 슬롯을 이긴 것이 아니다.
                if (!eventBattleInProgress) QueueSlotClearEvents();
            }

            FinishBattleResult(result);

            if (eventBattleInProgress)
            {
                PresentBattleResult(result, () => ResolveEventBattle(victory));
                return;
            }

            if (victory)
            {
                // 전투 승리 직후·보상 표시 직전(after battle, before reward)은 사건 발생 지점이다.
                // 예약된 사건이 있으면 먼저 처리하고, 끝나면 보상 화면을 연다.
                bool grow = runManager != null && runManager.HasClassReward(_roundManager);
                result.NextStep = grow ? "클래스 성장" : "보상 선택";
                PresentBattleResult(result, () =>
                {
                    void Rewards() => RunEventCheckpoint(ShowRewardSelection);
                    if (grow) runManager.AwardClassLevel(_roundManager, Rewards);
                    else Rewards();
                });
            }
        }

        // ── 전투 결과 정산 ───────────────────────────────────────────
        // 결과 화면(BattleResultScreen)에 넘길 값을 전투 시작과 끝에서 모은다.
        // 전투 중 골드는 처치마다 바로 들어오므로 시작 시점과의 차로 잰다.

        private int _battleStartGold;
        private int _battleStartKills;
        private string _battleEndReason;
        private int _battleEnemiesLeft;
        private readonly List<Unit> _battleParty = new();

        private void CaptureBattleStart()
        {
            _battleStartGold = inventoryManager != null ? inventoryManager.Gold : 0;
            _battleStartKills = KillCount;
            _battleEndReason = null;
            _battleEnemiesLeft = 0;

            _battleParty.Clear();
            if (GridManager.Instance == null) return;
            foreach (Unit hero in GridManager.Instance.heroList)
            {
                if (hero == null || !hero.isActive || hero.IsEnemy) continue;
                if (hero.currentCell == null || GridManager.Instance.IsBenchCell(hero.currentCell)) continue;
                _battleParty.Add(hero);
            }
            Combat.DamageMeter.Begin(_battleParty);
            Combat.CombatLog.Begin(_battleParty);
        }

        /// <summary>전투가 끝난 직후 — 필드 복원 전에 — 판정과 쓰러진 아군을 적는다.</summary>
        private BattleResultData BeginBattleResult(bool victory)
        {
            var result = new BattleResultData
            {
                Victory = victory,
                Reason = _battleEndReason ?? (victory ? "적 전멸" : "패배"),
                EnemiesLeft = _battleEnemiesLeft,
                StageLabel = _roundManager != null ? $"{_roundManager.Round}-{_roundManager.StageInRound}" : "",
                ThemeName = _roundManager?.CurrentThemeName,
            };

            // 쓰러지면 DeactivateUnit이 isActive를 끈다. 이름은 전투 시작 때 잡아 둔 참조에서 읽는다.
            foreach (Unit hero in _battleParty)
            {
                if (hero == null) continue;
                bool fallen = !hero.isActive || hero.HpCurr <= 0;
                result.Party.Add(new BattleResultData.Member(hero.UnitName, hero.PortraitPath, fallen));
            }

            // 딜 그래프. 전투 중 우측 그래프와 같은 값을 많이 넣은 순서로 옮긴다.
            foreach (Combat.DamageMeter.Entry entry in Combat.DamageMeter.Sorted())
            {
                bool fallen = entry.Unit == null || !entry.Unit.isActive || entry.Unit.HpCurr <= 0;
                result.Damage.Add(new BattleResultData.DamageLine(entry.Name, entry.Portrait, entry.Damage, fallen));
            }

            return result;
        }

        /// <summary>보수 지급이 끝난 뒤의 값(골드 · 처치 · 토큰)을 채운다.</summary>
        private void FinishBattleResult(BattleResultData result)
        {
            result.GoldGained = Mathf.Max(0, (inventoryManager != null ? inventoryManager.Gold : 0) - _battleStartGold);
            result.Kills = Mathf.Max(0, KillCount - _battleStartKills);
            // 처치 3의 배수마다 무작위 토큰 5개(OnKillEnemy).
            result.TokensGained = Mathf.Max(0, KillCount / 3 - _battleStartKills / 3) * 5;
        }

        /// <summary>
        /// 결과 화면을 띄우고, 확인을 누르면 <paramref name="continuation"/>으로 넘어간다.
        /// 자동 검증 도구가 전투를 연달아 돌릴 때는 화면 없이 곧바로 넘어간다 — 누를 사람이 없다.
        /// </summary>
        private void PresentBattleResult(BattleResultData result, Action continuation)
        {
            bool skip = uiManager == null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            skip |= Core.DebugMode.SuiteRunning;
#endif
            if (skip)
            {
                // 검증 도구는 런 종료 뒤에도 씬을 유지해 결과를 읽는다. 메인 메뉴로 보내지 않는다.
                if (!result.GameOver) continuation?.Invoke();
                return;
            }

            // 마지막 적(또는 아군)이 부서지는 연출을 보여 준 뒤 결과를 띄운다 — 곧바로 띄우면 결과 창이
            // 카드 파괴를 통째로 덮었다(Play 모드 확인). 게임 시간으로 기다려 배속을 따른다.
            int serial = ++_battleResultSerial;
            StartCoroutine(ShowBattleResultAfterFinale(serial, result, continuation));
        }

        /// <summary>결과 창 대기 도중 디버그 재시작 등으로 전투가 다시 열리면 옛 결과를 띄우지 않는다.</summary>
        private int _battleResultSerial;

        /// <summary>카드 파괴 연출(<see cref="Effects.Vfx.CardShatter"/>) 길이에 맞춘 대기.</summary>
        private const float BattleResultDelay = 1.2f;

        private System.Collections.IEnumerator ShowBattleResultAfterFinale(int serial, BattleResultData result, Action continuation)
        {
            yield return new WaitForSeconds(BattleResultDelay);
            if (serial != _battleResultSerial || uiManager == null) yield break;
            if (gameState == GameState.RoundInProgress) yield break;
            uiManager.ShowBattleResult(result, continuation);
        }

        /// <summary>전투 승리 보수.</summary>
        public int BaseBattleGoldReward => GoldPerClearBase + GoldPerClearPerStage * CurrentStageForExp;
        // 승리 정산만 보완한다. 처치 이벤트·토큰·드랍·영혼/축전기 성장에는 포함하지 않는다.
        public int ColosseumClearCompensationKills => !eventBattleInProgress &&
            _roundManager?.CurrentThemeHasTag("Colosseum") == true &&
            _roundManager.CurrentCombatKind == StageKind.Normal ? 2 : 0;

        private void GrantClearGold()
        {
            int gold = BaseBattleGoldReward + ColosseumClearCompensationKills * Combat.CombatKillEconomy.GoldForStage(CurrentStageForExp);
            inventoryManager?.AddGold(gold);
            // 골드 보너스는 이번 전투에서 번 골드(처치 + 승리 보수) 전체에 한 번 얹는다.
            float bonusRatio = PartyAuraBonus(code => code.PartyGoldAuraBonus()) + _battleGoldBonus;
            int bonus = Mathf.RoundToInt((_battleKillGold + gold) * Mathf.Max(0f, bonusRatio));
            if (bonus > 0) inventoryManager?.AddGold(bonus);
            Debug.Log($"[골드] 전투 승리 보수 {gold} + 보너스 {bonus}({bonusRatio:P0}) 획득 (현재 {inventoryManager?.Gold})");
        }

        /// <summary>복원된 아군의 코드에 전투 결과를 알린다. 벤치 유닛은 이 전투에 없었다.</summary>
        private void SettleBattleCodes(bool victory)
        {
            GridManager grid = GridManager.Instance;
            if (grid == null) return;
            foreach (Unit hero in grid.heroList.ToList())
            {
                if (hero == null || hero.IsEnemy || hero.currentCell == null || grid.IsBenchCell(hero.currentCell)) continue;
                foreach (Codes.Base.PassiveCode code in hero.ActivePassiveCodesResolved().ToList())
                    code.OnBattleSettled(victory, hero.isActive);
            }
        }

        private void ShowRewardSelection()
        {
            gameState = GameState.RewardSelection;
            var rewards = rewardManager != null
                ? rewardManager.GenerateRewards(RewardManager.RewardCountForStage(_roundManager?.Stage ?? 1),
                    _roundManager?.Round ?? 1, _battleKilledEnemyIds)
                : new List<RewardDef>();
            uiManager?.ShowRewardPanel(rewards);
        }

        /// <summary>
        /// 보스를 넘어선 직후 사건을 예약한다. <b>유닛 이름이 코드에 들어 있지 않다</b> —
        /// 사건 데이터의 <c>triggerBossId</c>가 방아쇠를 들고 있으므로,
        /// 새 영입 사건은 <c>80_stages.yaml</c>에 한 줄 더하는 것으로 끝난다.
        /// </summary>
        private void QueueBossClearEvents()
        {
            // 최종 보스와 중간 보스 둘 다 방아쇠가 된다.
            // 노르드 중부의 합류 분기(시구르드·브륀힐드)가 6슬롯 중간 보스 자리에 있다.
            QueueClearEventsFor(_roundManager?.CurrentBossId ?? 0);
            QueueClearEventsFor(_roundManager?.CurrentMidBossId ?? 0);
        }

        private void QueueClearEventsFor(int enemyId)
        {
            if (enemyId <= 0 || _roundManager == null) return;

            // 격파 기록부터 남긴다. <c>requiresBossDefeatId</c>로 열리는 사건들이 이 기록을 본다.
            //
            // 예전에는 '최초 격파' 자체가 합류 사건의 일회성이라 사건을 찾은 뒤에 기록해야
            // 했다. 지금은 <b>해금 여부</b>가 일회성을 맡으므로 기록이 무엇도 소진하지 않는다.
            SaveSystem.MarkBossDefeated(enemyId);

            foreach (StageEventData triggered in _roundManager.GetEventsTriggeredByBoss(enemyId))
            {
                if (CanOfferEvent(triggered)) RequestEvent(triggered);
            }
        }

        /// <summary>
        /// 테마의 특정 내용 슬롯을 이긴 직후 사건을 예약한다(<c>triggerThemeId</c> + <c>triggerStageInRound</c>).
        /// 천공 1슬롯의 츠쿠요미 합류처럼 범용 적만 서는 전투가 방아쇠일 때 쓴다.
        /// 스테이지가 넘어가기 전이라 테마와 슬롯은 방금 이긴 전투의 값이다.
        /// </summary>
        private void QueueSlotClearEvents()
        {
            if (_roundManager == null) return;
            foreach (StageEventData triggered in _roundManager.GetEventsTriggeredByCurrentSlotClear())
            {
                if (CanOfferEvent(triggered)) RequestEvent(triggered);
            }
        }

        /// <summary>
        /// 이 사건을 지금 띄울 수 있는가.
        /// 영입 사건이라면 <b>이미 해금했거나 일행에 있는</b> 유닛을 다시 제안하지 않는다.
        /// </summary>
        private bool CanOfferEvent(StageEventData stageEvent)
        {
            if (stageEvent == null) return false;
            if (stageEvent.oncePerRun && runManager != null &&
                runManager.HasTriggeredEvent(stageEvent.id)) return false;

            // 체인의 앞 사건을 이번 런에 봤는가. 목록 중 하나면 된다.
            if (stageEvent.requiresRunEventIds != null && stageEvent.requiresRunEventIds.Count > 0 &&
                (runManager == null || !stageEvent.requiresRunEventIds.Any(runManager.HasTriggeredEvent))) return false;

            if (RoundManager.IsBlockedByDeck(stageEvent)) return false;
            if (stageEvent.requiresUnitInParty > 0 && !IsUnitInParty(stageEvent.requiresUnitInParty)) return false;

            int recruitUnitId = stageEvent.RecruitUnitId;
            if (recruitUnitId <= 0) return true;
            if (!stageEvent.RecruitUnitIds.Any(CanRecruitUnit)) return false;

            if (!stageEvent.allowUnlockedRecruit && SaveSystem.IsStarterUnlocked(recruitUnitId)) return false;
            return !IsUnitInParty(recruitUnitId);
        }

        private static bool IsUnitInParty(int unitId)
            => GridManager.Instance != null && GridManager.Instance.heroList.Any(hero =>
                hero != null && hero.isActive && !hero.IsEnemy && hero.ID == unitId);

        /// <summary>
        /// 영입 사건을 끝까지 본 것만으로 그 유닛을 영구 해금한다.
        ///
        /// <b>합류시켰든 거절했든 같다 — 만났다는 사실이 해금 조건이다.</b>
        /// 거절이 해금까지 빼앗으면 선택지가 아니라 함정이 된다 — 그 런에 자리가 없거나
        /// 지금 필요하지 않다는 이유로 거절해도 다음 런부터는 골라 쓸 수 있어야 한다.
        ///
        /// </summary>
        private void GrantRecruitUnlock(StageEventData stageEvent)
        {
            if (stageEvent == null) return;

            // 사건이 여럿을 내밀면 <b>전원</b>을 해금한다. 만났다는 사실이 조건이므로
            // 한 명만 데려가도 나머지가 다음 런에서 사라지면 안 된다.
            foreach (int recruitUnitId in stageEvent.RecruitUnitIds)
            {
                if (CanRecruitUnit(recruitUnitId)) SaveSystem.AddStarterUnlock(recruitUnitId);
            }
        }

        private void ResolveEventBattle(bool victory)
        {
            eventBattleInProgress = false;
            isBattleActive = false;
            gameState = GameState.EventStage;

            StageEventChoiceData resolvedChoice = pendingEventChoice;
            if (victory && resolvedChoice != null)
            {
                ApplyEventChoiceRewards(resolvedChoice);
                runManager?.SaveCurrentRun();
            }

            string resultText = victory
                ? resolvedChoice?.successText ?? "전투에서 승리했다."
                : resolvedChoice?.failureText ?? "전투에서 물러났다.";
            uiManager?.ShowEventResolution(resultText);
        }

        private void ApplyEventChoiceRewards(StageEventChoiceData choice)
        {
            if (choice == null) return;
            MarkCurrentEventTriggered();
            if (choice.grantUnitId > 0)
            {
                if (choice.grantToBench) RecruitSupportUnitToSlot(choice.grantUnitId, true);
                else RecruitSupportUnit(choice.grantUnitId);
            }
            if (choice.grantItemId > 0) inventoryManager?.AddItem(choice.grantItemId);
            if (choice.grantPassiveCodeId <= 0) return;

            IEnumerable<Unit> recipients = choice.grantPassiveToAll
                ? GridManager.Instance.heroList.Where(hero => hero != null && hero.isActive && !hero.IsEnemy)
                : Enumerable.Empty<Unit>();
            foreach (Unit recipient in recipients.ToList())
            {
                recipient.GrantPermanentPassive(choice.grantPassiveCodeId);
            }
        }

        private void MarkCurrentEventTriggered()
        {
            if (currentStageEvent?.oncePerRun == true)
            {
                runManager?.MarkEventTriggered(currentStageEvent.id);
            }
        }

        private bool RecruitSupportUnit(int unitId) => RecruitSupportUnitToSlot(unitId, false);

        internal bool CanRecruitUnit(int unitId)
            => unitDataList?.units?.Any(unit => unit.id == unitId && unit.enabled) == true;

        private bool RecruitSupportUnitToSlot(int unitId, bool benchOnly)
        {
            if (!CanRecruitUnit(unitId) || GridManager.Instance == null) return false;
            if (GridManager.Instance.heroList.Any(hero => hero != null && hero.isActive && !hero.IsEnemy && hero.ID == unitId))
            {
                Debug.LogWarning($"[사건] 서포트 유닛 {unitId} 영입 차단: 이미 일행에 있습니다.");
                return false;
            }
            if (!GridManager.Instance.HasAvailableBenchSlot())
            {
                if (benchOnly) return false;
                if (GridManager.Instance.ActiveAllyFieldCount >= CharacterSelectionManager.MaxSelection) return false;
                for (int x = GridManager.Instance.GetRearColumn(false); x <= GridManager.Instance.GetFrontColumn(false); x++)
                {
                    if (x == 0) continue;
                    for (int y = GridManager.Instance.yMin; y <= GridManager.Instance.yMax; y++)
                    {
                        if (!GridManager.Instance.IsCellAvailable(x, y)) continue;
                        Unit joined = GridManager.Instance.SpawnUnit(x, y, false, unitId, playEntry: true);
                        if (joined != null) MarkNewRecruit(unitId);
                        return joined != null;
                    }
                }
                Debug.LogWarning($"[사건] 서포트 유닛 {unitId} 영입 실패: 빈 슬롯이 없습니다.");
                return false;
            }
            Unit recruited = GridManager.Instance.SpawnUnit(0, 0, false, unitId, true);
            if (recruited != null) MarkNewRecruit(unitId);
            return GridManager.Instance.heroList.Any(hero => hero != null && hero.isActive && !hero.IsEnemy && hero.ID == unitId);
        }

        private void SaveAllyFieldState()
        {
            allyFieldSnapshot.Clear();
            
            // 현재 필드에 있는 아군 유닛들의 좌표와 런 성장 상태를 함께 저장한다.
            // <b>쓰러진 아군도 담는다.</b> 스냅샷에 없으면 라운드 종료 복원이 그 유닛을
            // 통째로 지워 버려, 되살릴 대상 자체가 사라진다.
            foreach (Unit ally in GridManager.Instance.heroList)
            {
                if (ally == null || ally.currentCell == null) continue;
                // 쓰러지면 ID가 0으로 지워지므로 LastActiveId로 정체를 되찾는다.
                if (ally.ID <= 0 && ally.LastActiveId <= 0) continue;
                // 벤치가 아닌 필드에 있는 유닛만 저장
                if (GridManager.Instance.IsBenchCell(ally.currentCell)) continue;

                allyFieldSnapshot.Add(BuildUnitSnapshot(ally, false));
            }
            
            Debug.Log($"아군 필드 상태 저장됨: {allyFieldSnapshot.Count}개 유닛");
        }

        /// <summary>
        /// 전투가 끝난 시점의 <b>체력·궁극기 자원·생사</b>를 전투 전 스냅샷에 덮어쓴다.
        ///
        /// 이 덮어쓰기가 없으면 라운드 종료 복원이 아군을 전투 시작 시점으로 되돌려,
        /// 깎인 체력이 매 전투 원상복구되고 쓰러진 아군까지 되살아난다 — 회복약·부활약이
        /// 존재할 이유가 사라진다. 상태이상·보호막·고유 전투 자원은 의도대로 넘기지 않는다.
        ///
        /// 쓰러진 영웅도 heroList에는 남지만 <c>ID</c>가 0이므로 <see cref="Unit.LastActiveId"/>로 찾는다.
        /// </summary>
        private void CaptureAllyBattleState()
        {
            if (allyFieldSnapshot == null || GridManager.Instance == null) return;

            foreach (UnitSaveData saved in allyFieldSnapshot)
            {
                Unit ally = FindSnapshotAlly(saved, matchCell: true)
                            ?? FindSnapshotAlly(saved, matchCell: false);
                if (ally == null) continue;

                saved.ultimateResource = ally.ManaCurr;
                // 쓰러졌으면 0. 복원 쪽이 이 값을 보고 다시 눕혀 부활 수단의 대상으로 남긴다.
                saved.currentHP = ally.isActive ? ally.HpCurr : 0;
                // 전투 중에 쌓인 영구 중첩(영혼)도 덮어써야 한다. 시작 스냅샷만 쓰면 이번 전투의 성장이 사라진다.
                ally.WriteRunState(saved);
            }
        }

        /// <summary>임시 최대 체력 효과 정리 후의 체력만 덮는다. 마나·영구 성장은 정리 전에 캡처한 값을 유지한다.</summary>
        private void CaptureCleanedAllyHealth()
        {
            if (allyFieldSnapshot == null || GridManager.Instance == null) return;
            foreach (UnitSaveData saved in allyFieldSnapshot)
            {
                Unit ally = FindSnapshotAlly(saved, matchCell: true) ?? FindSnapshotAlly(saved, matchCell: false);
                if (ally != null) saved.currentHP = ally.isActive ? ally.HpCurr : 0;
            }
        }

        /// <summary>스냅샷 한 줄에 대응하는 현재 아군을 찾는다. 쓰러진 유닛은 LastActiveId로 걸린다.</summary>
        private static Unit FindSnapshotAlly(UnitSaveData saved, bool matchCell)
        {
            return GridManager.Instance.heroList.LastOrDefault(hero =>
                hero != null && !hero.IsEnemy &&
                (hero.ID > 0 ? hero.ID : hero.LastActiveId) == saved.unitId &&
                (!matchCell || (hero.currentCell != null &&
                                hero.currentCell.xPos == saved.xPos &&
                                hero.currentCell.yPos == saved.yPos)));
        }

        public void RestoreAllyFieldState()
        {
            if (gameState == GameState.GameOver) return; // 게임 오버 시에는 복원하지 않음
            
            // 현재 필드에 있는 모든 아군 유닛 제거 (벤치는 유지)
            // 현재 필드에 있는 모든 아군 유닛 제거 (벤치는 유지).
            // 비활성화만 하면 리스트와 씬에 잔해가 남아 라운드마다 사본이 쌓이므로 완전히 물린다.
            var fieldAllies = GridManager.Instance.heroList.Where(ally =>
                ally != null && ally.currentCell != null && !GridManager.Instance.IsBenchCell(ally.currentCell)).ToList();

            foreach (Unit ally in fieldAllies)
            {
                Cell vacated = ally.currentCell;
                GridManager.Instance.RetireUnit(ally);
                // 전투 중 사망과 달리 전투 종료 복원은 같은 프레임에 같은 칸을 다시 쓴다.
                // DeactivateUnit이 남긴 2초 예약을 그대로 두면 두 번째 파티원부터 복원이
                // 조용히 실패하므로, 실제로 비운 칸만 즉시 다시 열어 둔다.
                if (vacated != null) vacated.reservedTime = 0f;
            }
            GridManager.Instance.PruneUnitLists();
            
            // 저장된 상태로 아군 필드 복원
            foreach (UnitSaveData saved in allyFieldSnapshot)
            {
                GridManager.Instance.SpawnUnit(saved.xPos, saved.yPos, false, saved.unitId, false);
                Unit restored = GridManager.Instance.heroList
                    .LastOrDefault(hero => hero != null && hero.isActive && !hero.IsEnemy && hero.ID == saved.unitId);
                if (restored == null) continue;

                restored.RestoreRunState(saved);
                // 체력 0은 '이 전투에서 쓰러졌다'는 뜻이다. 다시 눕혀 두어야 부활 수단이
                // 대상으로 삼을 수 있다(RewardManager.IsValidReviveTarget은 !isActive를 본다).
                if (saved.currentHP <= 0) LayDownRestoredAlly(restored);
            }
            
            Debug.Log($"아군 필드 상태 복원됨: {allyFieldSnapshot.Count}개 유닛");
        }

        /// <summary>
        /// 한 유닛의 런 상태를 스냅샷으로 뜬다.
        ///
        /// 쓰러진 유닛은 <c>ID</c>가 0으로 지워지므로 <see cref="Unit.LastActiveId"/>로 정체를 되찾고,
        /// 체력을 0으로 적어 <b>생사</b>를 함께 실어 보낸다 — 복원 쪽이 이 0을 보고 다시 눕힌다.
        /// </summary>
        /// <summary>
        /// 복원된 아군을 쓰러진 상태로 눕히되 <b>자기 칸은 계속 지키게</b> 한다.
        ///
        /// <see cref="Unit.DeactivateUnit"/>은 칸 점유를 풀지만 <c>currentCell</c> 참조는 남긴다.
        /// 그대로 두면 그 칸이 빈 칸으로 보여 다른 아군이 들어오고, 같은 좌표가 스냅샷에 두 줄
        /// 생겨 다음 복원에서 <see cref="GridManager.SpawnUnit"/>이 충돌한다 — 살아 있던 아군의
        /// 복원이 조용히 실패한다. 그래서 눕힌 뒤 점유를 되돌려 자리를 묶어 둔다.
        /// </summary>
        private static void LayDownRestoredAlly(Unit ally)
        {
            if (ally == null) return;

            Cell cell = ally.currentCell;
            ally.DeactivateUnit();
            if (cell == null) return;

            cell.SetOccupiedUnit(ally);
            // DeactivateUnit이 건 2초 예약은 살아 있는 유닛이 들어올 자리를 위한 것이다.
            // 이 칸의 주인은 이미 정해졌으므로 풀어 둔다.
            cell.reservedTime = 0f;
        }

        private static UnitSaveData BuildUnitSnapshot(Unit unit, bool isBench)
        {
            var data = new UnitSaveData
            {
                unitId = unit.ID > 0 ? unit.ID : unit.LastActiveId,
                currentHP = unit.isActive ? unit.HpCurr : 0,
                xPos = unit.currentCell.xPos,
                yPos = unit.currentCell.yPos,
                isBench = isBench,
                ultimateResource = unit.ManaCurr,
            };
            // 레벨 · EXP · 보상 코드 · 영구 중첩을 빠뜨리면 라운드 종료 복원에서 성장이 초기화된다.
            unit.WriteRunState(data);
            return data;
        }

        /// <summary>
        /// 매니저 수명 주기 규칙:
        /// - 씬 배치(Game.unity): GameManager GO(+DataManager/SfxManager/InventoryManager 컴포넌트),
        ///   GridManager, UIManager, DragAndDropManager — 씬 로드 시 함께 생성/파괴된다.
        /// - 런타임 영속(DontDestroyOnLoad): SettingsManager(앱 수명),
        ///   RunManager/RewardManager/CharacterSelectionManager(런 수명) — 이 메서드가 없으면 생성하고,
        ///   런 종료 시 CleanupRunContext()가 런 수명 매니저만 파괴한다.
        /// </summary>
        private void EnsurePersistentManagers()
        {
            if (SettingsManager.Instance == null)
            {
                new GameObject("SettingsManager").AddComponent<SettingsManager>();
            }

            if (RunManager.Instance == null)
            {
                runManager = new GameObject("RunManager").AddComponent<RunManager>();
            }
            else
            {
                runManager = RunManager.Instance;
            }

            if (RewardManager.Instance == null)
            {
                rewardManager = new GameObject("RewardManager").AddComponent<RewardManager>();
            }
            else
            {
                rewardManager = RewardManager.Instance;
            }
        }

        private void StartFromIntent()
        {
            switch (GameStartIntent.Current)
            {
                case GameStartIntent.Intent.NewGame:
                    runManager.StartRun(achievementEligible: true);
                    _roundManager.InitializeStage(1);
                    // 테스트 흐름: 시작 대사를 건너뛰고 즉시 캐릭터 선택으로 이동한다.
                    EnterCharacterSelection();
                    break;
                case GameStartIntent.Intent.Continue:
                    if (runManager.LoadSavedRun())
                    {
                        if (gameState == GameState.Preparation)
                        {
                            StartPreparationTimer();
                        }
                    }
                    else
                    {
                        _roundManager.InitializeStage(1);
                        EnterCharacterSelection();
                    }
                    break;
                case GameStartIntent.Intent.DirectStart:
                default:
                    runManager.StartRun();
                    _roundManager.InitializeStage(1);
                    _roundManager.LoadRound(1);
                    gameState = GameState.Preparation;
                    StartPreparationTimer();
                    break;
            }

            GameStartIntent.Current = GameStartIntent.Intent.DirectStart;
        }

        private void EnterCharacterSelection()
        {
            gameState = GameState.CharacterSelection;
            uiManager?.ShowCharacterSelection();
        }

        /// <summary>
        /// 인트로 시퀀스를 재생하고 끝나면 <paramref name="onComplete"/>를 실행한다.
        /// 인트로 데이터가 없으면 바로 다음 흐름으로 넘어간다(데이터 누락이 진행을 막지 않는다).
        /// </summary>
        private void PlayIntroThen(Action onComplete)
        {
            StageEventData intro = LoadIntroSequence("new_game_intro");
            if (intro == null)
            {
                onComplete?.Invoke();
                return;
            }

            EnterEvent(intro, onComplete);
        }

        private StageEventData LoadIntroSequence(string introId)
        {
            IntroDataList introData = dataManager?.FetchIntroDataList();
            List<StageEventData> intros = introData?.intros;
            if (intros == null || intros.Count == 0)
            {
                Debug.Log("[인트로] 인트로 데이터가 없어 건너뜁니다 (Data/00_intro.yaml).");
                return null;
            }

            StageEventData match = intros.FirstOrDefault(entry => entry != null && entry.id == introId)
                ?? intros.FirstOrDefault(entry => entry != null);
            return match;
        }

        private static void CleanupRunContext()
        {
            CharacterSelectionManager.DestroyInstance();
            RunManager.DestroyInstance();
            RewardManager.DestroyInstance();

            if (Instance != null)
            {
                Destroy(Instance.gameObject);
                Instance = null;
            }
        }
    }
}
