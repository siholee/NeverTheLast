using BaseClasses;
using System.Linq;
using Entities;
using Managers.UI.Core;
using Managers.UI.Screens;
using Managers.UI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Managers.UI.HUD
{
    /// <summary>
    /// 전투 화면 HUD 전체를 조립하고 매 프레임 갱신한다.
    ///
    /// 상단 — 단계·재화·진행 예고·배속/메뉴. 좌측 — 행동 순서. 우측 — 피해 기록.
    /// 양 진영은 기존 적 원화·하단 정보판 구조를 공유한다. 준비 명령은 하단 리본에 모은다.
    /// </summary>
    public class BattleHud : MonoBehaviour
    {
        /// <summary>배속 단계. 버튼을 누를 때마다 순환한다.</summary>
        private static readonly float[] SpeedSteps = { 1f, 2f, 3f, 4f, 5f };

        /// <summary>
        /// 화면에 보이는 배속에 곱해지는 기준 시간 배율.
        ///
        /// 0.5.3의 1배속은 0.5.2의 2배속과 같은 실제 전투 속도다.
        /// </summary>
        private const float BaseTimeScale = 1f;

        /// <summary>
        /// 플레이어에게 보이는 배속. 실제 <see cref="Time.timeScale"/>에도 같은 배율을 적용하며,
        /// 상단 버튼·F1 패널·디버그 배너는 모두 이 값을 한 원천으로 표시한다.
        /// </summary>
        public static float CurrentSpeedMultiplier { get; private set; } = 1f;

        /// <summary>기존 연출·음향의 0.5배 기준 보정을 유지한다. 새 1배의 표시 수명도 기존 2배와 같다.</summary>
        public static float EffectSpeedMultiplier => CurrentSpeedMultiplier * 2f;

        private CommandBattlePanel _commands;
        private TopStatusBar _topBar;
        private FeatureEnemyBanner _featureBanner;
        private ActionQueuePanel _queue;
        private CanvasGroup _contentVisibility;
        private DamageMeterPanel _damageMeter;
        private CodexScreen _codex;

        private TextMeshProUGUI _goldLabel;
        private TextMeshProUGUI _phaseLabel;
        private TreasuryPointStrip _treasury;

        public static bool IsPaused { get; private set; }
        public static void RestorePlayback()
        {
            if (_active != null) _active.ApplySpeed(CurrentSpeedMultiplier);
            else Time.timeScale=1f;
        }
        private void TogglePause()
        {
            IsPaused=!IsPaused;
            _topBar.SetPaused(IsPaused);
            RestorePlayback();
        }
        public bool DamageMeterVisible { get; private set; } = true;
        public void ToggleDamageMeter() { DamageMeterVisible=!DamageMeterVisible; _topBar?.SetMeterVisible(DamageMeterVisible); }
        public bool HandleMeterShortcut(bool pressed)
        {
            var selected=EventSystem.current?.currentSelectedGameObject;
            bool editing=selected!=null && (selected.GetComponentInParent<TMP_InputField>()!=null || selected.GetComponentInParent<InputField>()!=null);
            if(!pressed||editing)return false; ToggleDamageMeter(); return true;
        }
        private int _speedIndex;
        private static BattleHud _active;
        public static bool HandleFieldClick(Entities.Unit unit) => _active?._commands?.HandleFieldClick(unit) == true;

        public static BattleHud Create()
        {
            var go = new GameObject("BattleHud");
            return go.AddComponent<BattleHud>();
        }

        private void Awake()
        {
            _active = this;
            IsPaused = false;
            Canvas canvas = UIBuild.Canvas("BattleHudCanvas", 10);
            transform.SetParent(canvas.transform, false);
            RectTransform safeRoot = UIBuild.SafeArea(canvas);
            _contentVisibility = safeRoot.gameObject.AddComponent<CanvasGroup>();

            _commands = new CommandBattlePanel(safeRoot);
            _queue = new ActionQueuePanel(safeRoot);
            _damageMeter = new DamageMeterPanel(safeRoot);
            _topBar = new TopStatusBar(safeRoot, CycleSpeed, TogglePause, ToggleCodex, OpenMenu, ToggleDamageMeter, _commands.AutoButton);
            BuildResourceStrip(_topBar.ResourceRoot);
            _treasury = new TreasuryPointStrip(safeRoot);
            _featureBanner = new FeatureEnemyBanner(safeRoot);

            _codex = new CodexScreen();
            // 양 진영의 전장 카드가 체력/자원/상태를 직접 표시한다.
            ApplySpeed();
        }

        /// <summary>HUD가 사라진 뒤에도 느려진 시간 배율이 남지 않게 되돌린다.</summary>
        private void OnDestroy()
        {
            _queue?.Dispose();
            _treasury?.Dispose();
            if (_active == this) _active = null;
            IsPaused = false;
            CurrentSpeedMultiplier = 1f;
            Time.timeScale = 1f;
        }

        /// <summary>상단 중앙의 골드·전투 상태 표시.</summary>
        private void BuildResourceStrip(Transform parent)
        {
            // 상단 바는 한 장이어야 한다. 자원은 별도 유리 카드를 만들지 않고 헤더 레일에 직접 얹는다.
            RectTransform strip = (RectTransform)parent;
            Image coin = UIBuild.Icon("GoldIcon", strip.transform, UIIcon.Coin, UITheme.TextPrimary);
            UIBuild.Pin(coin.rectTransform, new Vector2(0.06f, 0.5f), new Vector2(28,28), Vector2.zero);

            _goldLabel = UIBuild.Text("Gold", strip.transform, "0", 24,
                UITheme.TextPrimary, TextAlignmentOptions.Center);
            UIBuild.Anchor(_goldLabel.rectTransform, new Vector2(0.12f, 0f), new Vector2(0.50f, 1f), 8f, 0f);

            Image div2 = UIBuild.Divider("Div2", strip.transform);
            UIBuild.Pin(div2.rectTransform, new Vector2(0.52f, 0.5f), new Vector2(1f, 28f), Vector2.zero);

            _phaseLabel = UIBuild.Text("Phase", strip.transform, "", UITheme.FontBody,
                UITheme.TextSecondary, TextAlignmentOptions.Center);
            UIBuild.Anchor(_phaseLabel.rectTransform, new Vector2(0.55f, 0f), new Vector2(1f, 1f), 8f, 0f);
        }

        private BaseEnums.GameState? _shownPhase;
        private void LateUpdate() => _commands?.LateTick();
        private int _shownEnemyCount=-1;
        private void Update()
        {
            bool foreground = _codex?.IsOpen == true || ModalScreen.HasVisibleScreen ||
                              GameManager.Instance?.uiManager?.IsPauseMenuOpen == true;
            _contentVisibility.alpha = foreground ? 0f : 1f;
            _contentVisibility.blocksRaycasts = !foreground;
            var game=GameManager.Instance;
            if(game!=null)
            {
                int enemies=GridManager.Instance?.enemyList?.Count(u=>u!=null && u.isActive)??0;
                if(_shownPhase!=game.gameState || _shownEnemyCount!=enemies)
                {
                    _shownPhase=game.gameState;_shownEnemyCount=enemies;
                    SetPhase(game.gameState,enemies);
                }
            }
            _commands?.Tick(!foreground);
            _treasury?.Tick();
            _topBar?.Tick();
            _queue?.Tick();
            _damageMeter?.Tick(DamageMeterVisible);
            _featureBanner?.Refresh();
            _codex?.Tick();

            // ESC 메뉴(와 그 위의 자료실)가 떠 있는 동안에는 TAB을 받지 않는다. 캐릭터 창은
            // 메뉴보다 위 캔버스라, 받으면 자료실 검색창에 타이핑하다 창이 덮어 버린다.
            bool menuOpen = GameManager.Instance?.uiManager?.IsPauseMenuOpen == true;
            HandleMeterShortcut(Input.GetKeyDown(KeyCode.BackQuote));
            if (Input.GetKeyDown(KeyCode.Escape) && _commands?.Cancel() != true) HandleEscape();
            else if (Input.GetKeyDown(KeyCode.Tab) && !menuOpen) ToggleCodex();
        }

        // ── 외부(UIManager)에서 호출하는 갱신 ────────────────────────

        public void SetGold(int gold)
        {
            if (_goldLabel == null) return;
            _goldLabel.text = $"{gold}";
        }

        public void SetPhase(BaseEnums.GameState state, int remainingEnemies)
        {
            if (_phaseLabel == null) return;
            if(IsPaused&&state==BaseEnums.GameState.RoundInProgress){_phaseLabel.text="일시정지";return;}
            _phaseLabel.text = state switch
            {
                BaseEnums.GameState.Preparation => "준비",
                BaseEnums.GameState.CharacterSelection => "캐릭터 선택",
                BaseEnums.GameState.RoundInProgress => remainingEnemies > 0
                    ? $"전투 중 · 적 {remainingEnemies}"
                    : "전투 중",
                BaseEnums.GameState.RoundEnd => "라운드 종료",
                BaseEnums.GameState.RewardSelection => "보상 선택",
                BaseEnums.GameState.EventStage => "사건",
                BaseEnums.GameState.RunComplete => "런 완료",
                BaseEnums.GameState.GameOver => "게임 오버",
                _ => "",
            };
        }

        // ── 버튼 동작 ────────────────────────────────────────────────

        private void CycleSpeed()
        {
            _speedIndex = 0;
            for (int i = 0; i < SpeedSteps.Length; i++)
            {
                if (SpeedSteps[i] <= CurrentSpeedMultiplier + 0.001f) continue;
                _speedIndex = i;
                break;
            }
            ApplySpeed();
        }

        /// <summary>상단 버튼과 F4가 공유하는 배속 순환 입구.</summary>
        public static void CycleSpeedFromInput()
        {
            _active?.CycleSpeed();
        }

        /// <summary>현재 단계의 배속을 시간 배율과 표시에 함께 반영한다.</summary>
        private void ApplySpeed()
        {
            ApplySpeed(SpeedSteps[_speedIndex]);
        }

        private void ApplySpeed(float speed)
        {
            CurrentSpeedMultiplier = Mathf.Clamp(speed, 0.25f, 20f);
            Time.timeScale = IsPaused || GameManager.Instance?.uiManager?.IsPauseMenuOpen == true ? 0f : CurrentSpeedMultiplier * BaseTimeScale;
            _topBar?.SetSpeedLabel(CurrentSpeedMultiplier);
        }

        /// <summary>디버그 패널도 HUD와 같은 사용자 배속 상태를 바꾸게 한다.</summary>
        public static bool TrySetSpeedMultiplier(float speed)
        {
            if (_active == null) return false;
            _active.ApplySpeed(speed);
            return true;
        }

        public bool IsCodexOpen => _codex != null && _codex.IsOpen;

        public void HandleEscape()
        {
            if (GameManager.Instance?.uiManager?.IsPauseMenuOpen != true && IsCodexOpen)
                _codex.Hide();
            else OpenMenu();
        }

        internal CodexScreen CodexForVerification => _codex;
        internal CommandBattlePanel CommandPanelForVerification => _commands;

        public void ToggleCodex()
        {
            if (_codex == null) return;
            if (_codex.IsOpen) _codex.Hide();
            else _codex.Show();
        }

        public void ShowUnitDetail(Unit unit)
        {
            _codex?.Show(unit);
        }

        /// <summary>ESC와 우상단 ≡ 버튼은 같은 입력이다. 둘 다 여기로 온다.</summary>
        private static void OpenMenu()
        {
            GameManager.Instance?.uiManager?.HandleEscape();
        }
    }
}
