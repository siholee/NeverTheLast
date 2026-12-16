using System.Linq;
using Core;
using Helpers;
using Managers.UI.Core;
using Managers.UI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Managers.UI
{
    /// <summary>캐릭터 스탠딩과 비대칭 작전 타일을 분리한 밝은 로비.</summary>
    public class MainMenuUI : MonoBehaviour
    {
        private SettingsUI _settings;
        private Screens.WikiScreen _wiki;
        private Screens.AchievementsScreen _achievements;
        private Button _achievementTile;
        private CanvasGroup _lobbyContent;
        private void Start()
        {
            transform.SetParent(null, false);
            _settings = GetComponent<SettingsUI>();
            if (_settings == null) _settings = gameObject.AddComponent<SettingsUI>();
            Canvas runtime = BuildMenu();

            // 씬의 구형 캔버스와 같은 이름을 재사용하면 UIBuild가 비활성 캔버스를 돌려줘
            // 새 밝은 메뉴가 전부 보이지 않았다. 컴포넌트가 붙은 루트는 살리고 렌더만 끈다.
            foreach (Canvas old in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
            {
                if (old == runtime) continue;
                old.enabled = false;
                GraphicRaycaster raycaster = old.GetComponent<GraphicRaycaster>();
                if (raycaster != null) raycaster.enabled = false;
            }
            Screens.AchievementPresentation.ShowPending();
        }

        // 로비는 창 안의 버튼 목록이 아니라 원화 + 독립된 작전 타일이다.
        // 명일방주의 비대칭 탐색 구조를 참고하되 실제 여정/자료실/설정 기능만 배치한다.
        private Canvas BuildMenu()
        {
            Canvas canvas = UIBuild.Canvas("MainMenuBrightCanvas", 10);
            canvas.gameObject.SetActive(true);
            Image sky = UIBuild.Solid("SkyCitadel", canvas.transform, Color.white);
            sky.sprite = UIChromeArt.MainMenuBackground;
            sky.type = Image.Type.Simple;
            sky.raycastTarget = false;
            UIBuild.Stretch(sky.rectTransform);
            RectTransform root = UIBuild.SafeArea(canvas);
            var content = UIBuild.Container("LobbyContent", root);
            UIBuild.Stretch(content);
            _lobbyContent = UIBuild.Group(content.gameObject);
            root = content;

            Sprite sei = SpriteResource.LoadStanding("SEI_STANDING") ?? SpriteResource.LoadStanding("SHI_STANDING");
            Image character = UIBuild.Solid("LobbyCharacter", root, Color.white);
            character.sprite = sei;
            // Solid의 기본 Sliced는 preserveAspect를 무시한다. 원화는 반드시 Simple이다.
            character.type = Image.Type.Simple;
            character.preserveAspect = true;
            character.raycastTarget = false;
            character.enabled = sei != null;
            UIBuild.Anchor(character.rectTransform, new Vector2(.12f, -.08f), new Vector2(.60f, .99f));

            Image brandLight = UIBuild.Solid("BrandLight", root, Color.white);
            brandLight.sprite = UIShapes.Glow(128, new Color(1f, 1f, 1f, .85f));
            brandLight.type = Image.Type.Simple;
            brandLight.raycastTarget = false;
            UIBuild.Anchor(brandLight.rectTransform, new Vector2(-.06f, .79f), new Vector2(.31f, 1.04f));
            Copy(root, "Brand", "NEVER THE LAST", 28f, UITheme.Accent, .045f, .895f, .35f, .965f, true);
            Copy(root, "Edition", "신들의 기록 · 끝나지 않은 여정", 16f, UITheme.TextSecondary, .046f, .867f, .35f, .905f);
            Image brandRule = UIBuild.Divider("BrandRule", root);
            brandRule.raycastTarget = false;
            UIBuild.Anchor(brandRule.rectTransform, new Vector2(.046f, .85f), new Vector2(.155f, .85f));
            brandRule.rectTransform.sizeDelta = new Vector2(0f, 2f);

            Image identityLight = UIBuild.Solid("IdentityLight", root, Color.white);
            identityLight.sprite = UIShapes.Glow(128, new Color(1f, 1f, 1f, .84f));
            identityLight.type = Image.Type.Simple;
            identityLight.raycastTarget = false;
            UIBuild.Anchor(identityLight.rectTransform, new Vector2(-.04f, .09f), new Vector2(.29f, .43f));
            Copy(root, "CharacterIndex", "함께하는 동료", 17f, UITheme.Accent, .05f, .305f, .25f, .345f, true);
            Copy(root, "Name", "세이", 38f, UITheme.TextPrimary, .05f, .235f, .26f, .305f, true);
            Copy(root, "Role", "대지를 고르는 수호자", 18f, UITheme.TextSecondary, .052f, .20f, .28f, .242f);

            RunSaveData save = SaveSystem.HasSave() ? SaveSystem.LoadRun() : null;
            RectTransform terminal = UIBuild.Container("LobbyTerminal", root);
            Screens.CompanionUI.At(terminal,1100,262,744,642);
            Copy(terminal,"TerminalLabel","여정",18,UITheme.Accent,0,1,.5f,1.055f,true);
            Copy(terminal,"TerminalMode","무한 모드",16,UITheme.TextSecondary,.77f,1,1,1.055f);
            terminal.Find("TerminalMode").GetComponent<TextMeshProUGUI>().alignment=TextAlignmentOptions.MidlineRight;
            var newRun=LobbyTile(terminal,"NewRun","새로운 여정","해금한 동료 최대 다섯과 함께",UIIcon.Route,
                ()=>OnNewGame(),0,0,1,1,true,true);
            Screens.CompanionUI.At(newRun.image.rectTransform,0,38,744,206);
            var resume=LobbyTile(terminal,"Continue","여정 이어가기","",UIIcon.Arrow,OnContinue,0,0,1,1,false,save!=null);
            Screens.CompanionUI.At(resume.image.rectTransform,0,260,744,168);
            Copy(resume.transform,"SaveTitle","여정 이어가기",28,save==null?UITheme.TextMuted:UITheme.TextPrimary,.038f,.68f,.75f,.94f,true);
            resume.transform.Find("Heading").gameObject.SetActive(false);resume.transform.Find("TileMotif").gameObject.SetActive(false);
            if(save==null) Copy(resume.transform,"SaveSummary","저장된 여정이 없습니다",16,UITheme.TextMuted,.038f,.18f,.95f,.54f);
            else
            {
                var arrow=UIBuild.Icon("Arrow",resume.transform,UIIcon.Arrow,Screens.CompanionUI.Navy);
                UIBuild.Anchor(arrow.rectTransform,new Vector2(.925f,.73f),new Vector2(.965f,.91f));
                Copy(resume.transform,"SaveSummary",SaveSummary(save),22,UITheme.Accent,.038f,.28f,.41f,.62f,true);
                Copy(resume.transform,"SavePhase",SavePhase(save),15,UITheme.TextSecondary,.038f,.08f,.44f,.34f);
                var units=DataManager.LoadUnitDataList()?.units;
                int i=0;
                foreach(var hero in save.heroUnits.OrderBy(u=>u.isBench).Take(5))
                {
                    var unit=units?.FirstOrDefault(u=>u.id==hero.unitId);
                    var frame=UIBuild.Solid("SavePartyFrame"+i,resume.transform,Color.white);
                    frame.sprite=UIShapes.RoundedRect(16,Color.white);frame.pixelsPerUnitMultiplier=2;
                    Screens.CompanionUI.At(frame.rectTransform,366+i*70,83,62,62);
                    frame.raycastTarget=false;frame.gameObject.AddComponent<Mask>().showMaskGraphic=false;
                    Screens.CompanionUI.Portrait("SaveParty"+i,frame.transform,unit,0,0,62,62);
                    var edge=UIBuild.Solid("PortraitEdge",frame.transform,Color.white);
                    edge.sprite=UIShapes.RoundedRect(16,Color.clear,new Color(29/255f,42/255f,78/255f,.18f),3);
                    edge.pixelsPerUnitMultiplier=2;edge.raycastTarget=false;UIBuild.Stretch(edge.rectTransform);i++;
                }
            }
            _achievementTile=LobbyTile(terminal,"Achievements","도전과제","",UIIcon.Guide,
                ()=>{(_achievements??=new Screens.AchievementsScreen()).Show();RefreshAchievements();},0,0,1,1,false,true);
            Screens.CompanionUI.At(_achievementTile.image.rectTransform,0,444,364,112);
            _achievementTile.transform.Find("TileMotif").gameObject.SetActive(false);
            var wiki=LobbyTile(terminal,"Wiki","자료실","전투 · 동료 · 코드",UIIcon.Guide,
                ()=> (_wiki??=new Screens.WikiScreen()).ShowArticle("home"),0,0,1,1,false,true);
            Screens.CompanionUI.At(wiki.image.rectTransform,380,444,364,112);
            var settings=LobbyTile(terminal,"Settings","설정","화면과 사운드",UIIcon.Menu,OnSettings,0,0,1,1,false,true,true);
            Screens.CompanionUI.At(settings.image.rectTransform,0,572,364,84);
            var quit=LobbyTile(terminal,"Quit","게임 종료","",UIIcon.Close,OnQuit,0,0,1,1,false,true,true);
            Screens.CompanionUI.At(quit.image.rectTransform,380,572,364,84);
            quit.gameObject.SetActive(!Application.isMobilePlatform);
            RefreshAchievements();
            Copy(root, "Version", $"NEVER THE LAST   /   DEMO {Application.version}", 14f,
                UITheme.TextSecondary, .046f, .035f, .45f, .075f);
            return canvas;
        }

        internal static string SaveSummary(RunSaveData save)
        {
            string theme=DataManager.LoadStageThemeDataList()?.stageThemes?.FirstOrDefault(t=>t.id==save.currentThemeId)?.name??"여정";
            return theme+" · "+ProgressionLayout.Label(save.currentStage);
        }
        internal static string SavePhase(RunSaveData save)=> (save.pendingThemeStoryId>0?"이야기":"준비 단계")+" · 골드 "+save.gold;
        private void RefreshAchievements()
        {
            if(_achievementTile==null)return;
            var all=AchievementSystem.GetAll();var next=all.FirstOrDefault(e=>!e.Completed);
            var rewards=DataManager.LoadUnitDataList()?.units?.Where(u=>next?.RewardUnitIds.Contains(u.id)==true).ToArray();
            var unit=rewards?.FirstOrDefault();
            foreach(var key in new[]{"AchievementSummary","RewardPreview","NewAchievementDot"})
            {var old=_achievementTile.transform.Find(key);if(old!=null){old.gameObject.SetActive(false);old.SetParent(null,false);Destroy(old.gameObject);}}
            Screens.CompanionUI.Text("AchievementSummary",_achievementTile.transform,
                $"달성 {all.Count(e=>e.Completed)} / {all.Count} · "+(next==null?"모두 달성":"다음 해금 "+string.Join(" · ",rewards?.Select(u=>u.name)??Enumerable.Empty<string>())),
                15,26,72,310,48,UITheme.TextSecondary);
            if(unit!=null)
            {
                var art=Screens.CompanionUI.Portrait("RewardPreview",_achievementTile.transform,unit,284,20,58,58,true);
                art.color=new Color(.62f,.62f,.62f,1);
                Screens.CompanionUI.Lock(art.transform,19,19,20);
            }
            var dot=Screens.CompanionUI.Panel("NewAchievementDot",_achievementTile.transform,Screens.CompanionUI.Gold,342,10,12,12);
            dot.sprite=UIShapes.Disc(24,Screens.CompanionUI.Gold);dot.gameObject.SetActive(all.Any(e=>e.Unconfirmed));
        }

        private static void Copy(Transform parent, string key, string text, float size, Color ink,
            float left, float bottom, float right, float top, bool bold = false)
        {
            var label = UIBuild.Text(key, parent, text, size, ink);
            if (bold) label.fontStyle = FontStyles.Bold;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            label.raycastTarget = false;
            UIBuild.Anchor(label.rectTransform, new Vector2(left, bottom), new Vector2(right, top));
        }

        private static Button LobbyTile(Transform parent, string key, string title, string description,
            UIIcon icon, System.Action action, float left, float bottom, float right, float top,
            bool primary, bool enabled, bool compact = false)
        {
            Button button = UIBuild.Button(key, parent, "", action, primary);
            UIBuild.Anchor(button.image.rectTransform, new Vector2(left, bottom), new Vector2(right, top));
            button.image.sprite = UIShapes.RoundedRect(10, primary ? UITheme.Accent : new Color(.97f, .985f, 1f, .96f),
                primary ? Color.clear : UITheme.MetalSilver, primary ? 0 : 1);
            button.interactable = enabled;
            UIBuild.Elevate(button.image, 8, .12f, 5);
            Color ink = primary ? UITheme.TextOnAccent : enabled ? UITheme.TextPrimary : UITheme.TextDisabled;
            // 큰 기호는 주 행동의 오른쪽 여백만 쓰고 본문과 겹치지 않는다.
            Image motif = UIBuild.Icon("TileMotif", button.transform, icon,
                primary ? new Color(ink.r, ink.g, ink.b, .18f)
                    : new Color(UITheme.Accent.r, UITheme.Accent.g, UITheme.Accent.b, enabled ? .52f : .20f));
            motif.sprite = UILineIcons.Get(icon, 192);
            motif.gameObject.SetActive(false);
            UIBuild.Anchor(motif.rectTransform, new Vector2(.73f, .20f), new Vector2(.95f, .80f));
            Copy(button.transform, "Heading", title, primary ? 32f : compact ? 22f : 25f, ink,
                .055f, compact ? .30f : .41f, .85f, compact ? .83f : .82f, true);
            if (!string.IsNullOrEmpty(description))
                Copy(button.transform, "Description", description, primary ? 18f : compact ? 14f : 16f, ink,
                    .055f, compact ? .08f : .16f, .91f, compact ? .39f : .41f);
            if (primary)
            {
                Image arrow = UIBuild.Icon("Arrow", button.transform, UIIcon.Arrow, ink);
                UIBuild.Anchor(arrow.rectTransform, new Vector2(.925f, .73f), new Vector2(.965f, .91f));
                Image line = UIBuild.Solid("TileAccent", button.transform, new Color(.64f, .84f, .96f, .9f));
                line.raycastTarget = false;
                UIBuild.Anchor(line.rectTransform, Vector2.zero, new Vector2(1f, 0f));
                line.rectTransform.sizeDelta = new Vector2(0f, 3f);
            }
            return button;
        }

        public static void OnNewGame(int preselect=0)
        {
            if (SaveSystem.HasSave())
                Screens.ConfirmDialog.Ask("새로운 여정", "진행 중인 여정을 정리하고 새로 시작할까요?", "새로 시작", ()=>BeginNewGame(preselect));
            else BeginNewGame(preselect);
        }
        private static void BeginNewGame(int preselect=0)
        {
            GameStartIntent.SelectionUnitId=preselect;
            SaveSystem.DeleteSave();
            GameStartIntent.Current = GameStartIntent.Intent.NewGame;
            GameManager.LoadBattleScene();
        }
        private static void OnContinue()
        {
            if (!SaveSystem.HasSave()) return;
            GameStartIntent.Current = GameStartIntent.Intent.Continue;
            GameManager.LoadBattleScene();
        }
        private void Update()
        {
            if (_lobbyContent != null)
            {
                // 설정 모달 뒤에는 배경만 남겨 잘린 메뉴 문구와 원화 얼굴이 읽기를 방해하지 않게 한다.
                bool settingsOpen = _settings != null && _settings.IsOpen;
                _lobbyContent.alpha = Mathf.Lerp(_lobbyContent.alpha, settingsOpen ? 0f : 1f,
                    1f-Mathf.Exp(-Time.unscaledDeltaTime*24f));
                _lobbyContent.blocksRaycasts = _lobbyContent.interactable = !settingsOpen;
            }
#if ENABLE_INPUT_SYSTEM
            bool escape = UnityEngine.InputSystem.Keyboard.current?.escapeKey.wasPressedThisFrame == true;
#else
            bool escape = Input.GetKeyDown(KeyCode.Escape);
#endif
            if (!escape || (_wiki?.IsVisible != true && _achievements?.IsVisible != true)) return;
            if (GuideTermTooltip.TryDismiss()) return;
            Screens.ModalScreen.TryEscapeTop();
        }
        private void OnSettings() => _settings?.Open();
        private static void OnQuit() => Application.Quit();
        public void CloseSettings() => _settings?.Close();
    }
}
