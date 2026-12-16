using System.Collections.Generic;
using System.Linq;
using Helpers;
using Managers.UI.Core;
using Managers.UI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Managers.UI.Screens
{
    /// <summary>런당 테마 첫 준비 직전의 데이터 구동 스토리. 전투 시계와 분리한다.</summary>
    public sealed class ThemeStoryScreen : MonoBehaviour
    {
        private GameManager _game;
        private System.Action _onComplete;
        private List<StageEventDialogueData> _lines;
        private TextMeshProUGUI _body, _speaker, _next;
        private Image _plate, _left, _right;
        private CanvasGroup _leftGroup, _rightGroup, _title;
        private GameObject _banner;
        private GameObject _dialogueRoot;
        private Button _skipButton;
        private GameObject _achievementCaption;
        private TextMeshProUGUI _accountProgress;
        private bool _recruitModal, _dialogueBeforeModal;
        private float _titleTime, _characters, _bannerTime;
        private float _leftAlpha, _rightAlpha;
        private bool _waiting, _skipping, _finishing;
        private float _finishTime;
        public int LineIndex { get; private set; }
        public bool TitleVisible => _title.gameObject.activeSelf;
        public bool WaitingForRecruit => _waiting;
        public bool BannerVisible => _banner.activeSelf;
        public string CurrentText => _body.text;

        private static readonly Color Gold = new(.80f, .68f, .42f);
        private static readonly Color Ink = new(.035f, .065f, .115f, .91f);

        public static ThemeStoryScreen Create(GameManager game, ThemeIntroData data, bool companion)
        {
            Canvas canvas = UIBuild.Canvas("ThemeStoryCanvas", 74);
            var screen = canvas.gameObject.AddComponent<ThemeStoryScreen>();
            screen._game = game;
            screen._lines = data.dialogue.Where(l => string.IsNullOrEmpty(l.branch) ||
                l.branch == (companion ? "companion" : "join")).ToList();
            screen.Build(data);
            screen.ShowLine();
            return screen;
        }

        public static ThemeStoryScreen CreateAccountStory(ThemeIntroData data, System.Action onComplete, string achievementTitle=null)
        {
            Canvas canvas = UIBuild.Canvas("AchievementStoryCanvas", 90);
            var screen = canvas.gameObject.AddComponent<ThemeStoryScreen>();
            screen._onComplete = onComplete;
            screen._lines = data.dialogue.ToList();
            screen.Build(data);
            if(!string.IsNullOrEmpty(achievementTitle))
            {
                var caption=CompanionUI.Panel("AchievementStoryCaption",screen.transform,new Color(.063f,.094f,.173f,.95f),70,48,570,44,Gold,1);
                screen._achievementCaption=caption.gameObject;
                var trophy=CompanionUI.Panel("Trophy",caption.transform,Color.clear,18,12,18,22);
                CompanionUI.Panel("Cup",trophy.transform,Gold,3,0,12,10);
                CompanionUI.Panel("Stem",trophy.transform,Gold,8,9,2,7);
                CompanionUI.Panel("Base",trophy.transform,Gold,4,18,10,2);
                CompanionUI.Panel("HandleL",trophy.transform,Color.clear,0,1,5,8,Gold,1);
                CompanionUI.Panel("HandleR",trophy.transform,Color.clear,13,1,5,8,Gold,1);
                CompanionUI.Text("AchievementStoryTitle",caption.transform,"도전과제 달성 · "+achievementTitle,16,48,0,500,44,CompanionUI.Hex("#F3E7C4"));
                screen._accountProgress=UIBuild.Text("StoryProgress",screen._dialogueRoot.transform,"",15,CompanionUI.Hex("#C9D2E4"),TextAlignmentOptions.MidlineRight);
                UIBuild.Pin(screen._accountProgress.rectTransform,new Vector2(1,0),new Vector2(70,30),new Vector2(-44,18));
                UIBuild.Pin(screen._next.rectTransform,new Vector2(1,0),new Vector2(32,30),new Vector2(-95,22));
                UIScaledText.Attach(screen._body,29);
                UIScaledText.Attach(screen._speaker,24);
            }
            screen.HideTitle();
            screen.ShowLine();
            return screen;
        }

        private void Build(ThemeIntroData data)
        {
            Image background = UIBuild.Solid("StoryBackground", transform, Color.white);
            background.sprite = UIChromeArt.LoadBackdrop(data.backgroundKey);
            UIBuild.Stretch(background.rectTransform);
            background.raycastTarget = false;
            _left = Standing("StoryLeftStanding", 470f, out _leftGroup);
            _right = Standing("StoryRightStanding", 1450f, out _rightGroup);
            Image shade = UIBuild.Solid("StoryGradient", transform, Color.white);
            shade.sprite = UIShapes.VerticalGradient(128, new Color(.02f,.04f,.08f,0f), new Color(.02f,.04f,.08f,.88f));
            UIBuild.Anchor(shade.rectTransform, Vector2.zero, new Vector2(1,0));
            shade.rectTransform.pivot = new Vector2(.5f,0);
            shade.rectTransform.sizeDelta = new Vector2(0,600);
            shade.rectTransform.anchoredPosition = Vector2.zero;
            shade.raycastTarget = false;
            Image catcher = UIBuild.Solid("StoryAdvance", transform, Color.clear);
            UIBuild.Stretch(catcher.rectTransform);
            UIBuild.OnClick(catcher.gameObject, Advance);
            Image box = UIBuild.Panel("StoryDialogue", transform, Ink, UIShapes.Corner.All, 18, Gold, 1);
            _dialogueRoot = box.gameObject;
            UIBuild.Pin(box.rectTransform, new Vector2(.5f,0), new Vector2(1500,200), new Vector2(0,60));
            box.raycastTarget = false;
            _body = UIBuild.Text("StoryBody", box.transform, "", 32, Color.white, TextAlignmentOptions.TopLeft, wrap:true);
            UIBuild.Stretch(_body.rectTransform);
            _body.rectTransform.offsetMin = new Vector2(44,48);
            _body.rectTransform.offsetMax = new Vector2(-70,-44);
            _body.raycastTarget = false;
            _next = UIBuild.Text("StoryNext", box.transform, "▼", 22, Gold, TextAlignmentOptions.Center);
            UIBuild.Pin(_next.rectTransform, new Vector2(1,0), new Vector2(32,30), new Vector2(-32,22));
            _next.raycastTarget = false;
            _plate = UIBuild.Panel("StoryNameplate", box.transform, Ink, UIShapes.Corner.All, 12, Gold, 1);
            UIBuild.Pin(_plate.rectTransform, new Vector2(0,1), new Vector2(260,52), new Vector2(32,0));
            _plate.raycastTarget = false;
            _speaker = UIBuild.Text("StorySpeaker", _plate.transform, "", 26, Color.white, TextAlignmentOptions.Center);
            UIBuild.Stretch(_speaker.rectTransform); _speaker.raycastTarget = false;
            _skipButton = UIBuild.Button("StorySkip", transform, "건너뛰기", Skip);
            UIBuild.Pin(_skipButton.image.rectTransform, new Vector2(1,1), new Vector2(170,50), new Vector2(-52,-42));
            _skipButton.navigation = new Navigation { mode = Navigation.Mode.None };
            Image banner = UIBuild.Panel("StoryRecruitBanner", transform, Ink, UIShapes.Corner.All, 18, Gold, 1);
            banner.sprite = UIShapes.RoundedRect(18,new Color(Ink.r,Ink.g,Ink.b,1f),Gold,2);
            _banner = banner.gameObject;
            UIBuild.Pin(banner.rectTransform, new Vector2(.5f,1), new Vector2(640,110), new Vector2(0,-150));
            Image portraitFrame = UIBuild.Panel("RecruitPortraitFrame", banner.transform, Gold, UIShapes.Corner.All, 44);
            UIBuild.Pin(portraitFrame.rectTransform, new Vector2(0,.5f), new Vector2(88,88), new Vector2(18,0));
            Image portraitMask = UIBuild.Panel("RecruitPortraitMask", portraitFrame.transform, Color.white, UIShapes.Corner.All, 42);
            UIBuild.Stretch(portraitMask.rectTransform, 2, 2);
            portraitFrame.sprite = UIShapes.Disc(88,Gold); portraitFrame.type = Image.Type.Simple;
            portraitMask.sprite = UIShapes.Disc(84,Color.white); portraitMask.type = Image.Type.Simple;
            portraitMask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            Image portrait = UIBuild.Solid("RecruitPortrait", portraitMask.transform, Color.white);
            var recruit = DataManager.LoadUnitDataList()?.units?.Find(u => u.id == data.recruitUnitId);
            portrait.sprite = UIPortraitCrop.Face(SpriteResource.LoadPortrait(recruit?.portrait ?? "ORPHEUS_PORTRAIT"));
            portrait.preserveAspect = true; portrait.raycastTarget = false;
            UIBuild.Stretch(portrait.rectTransform);
            var label = UIBuild.Text("RecruitText", banner.transform, BaseClasses.KoreanParticle.With(recruit?.name ?? "오르페우스", "이", "가") + " 대기석에 합류했다", 30, Color.white, TextAlignmentOptions.Center);
            UIBuild.Stretch(label.rectTransform); label.rectTransform.offsetMin = new Vector2(118,0); label.rectTransform.offsetMax = new Vector2(-18,0); label.raycastTarget = false;
            UIBuild.OnClick(_banner, Advance); _banner.SetActive(false);
            var titleRoot = UIBuild.Container("ThemeTitleCard", transform);
            UIBuild.Stretch(titleRoot);
            _title = titleRoot.gameObject.AddComponent<CanvasGroup>();
            Image titleShade = UIBuild.Solid("TitleShade", titleRoot, new Color(30f/255,42f/255,68f/255,.75f));
            UIBuild.Stretch(titleShade.rectTransform); UIBuild.OnClick(titleShade.gameObject, Advance);
            Image titleBand = UIBuild.Solid("TitleBand", titleRoot, new Color(30f/255,42f/255,68f/255,.55f));
            UIBuild.Anchor(titleBand.rectTransform, new Vector2(0,.5f), new Vector2(1,.5f));
            titleBand.rectTransform.sizeDelta = new Vector2(0,180); titleBand.raycastTarget = false;
            foreach (float y in new[]{-90f,90f})
            {
                Image rule = UIBuild.Solid("TitleRule", titleRoot, Gold);
                UIBuild.Anchor(rule.rectTransform, new Vector2(0,.5f), new Vector2(1,.5f));
                rule.rectTransform.sizeDelta = new Vector2(0,1.5f); rule.rectTransform.anchoredPosition = new Vector2(0,y); rule.raycastTarget = false;
            }
            var title = UIBuild.Text("ThemeTitle", titleRoot, data.title, 64, Color.white, TextAlignmentOptions.Center);
            UIBuild.Pin(title.rectTransform, new Vector2(.5f,.5f), new Vector2(1400,88), new Vector2(0,27)); title.raycastTarget = false;
            var subtitle = UIBuild.Text("ThemeSubtitle", titleRoot, data.subtitle, 30, new Color(242f/255,230f/255,200f/255), TextAlignmentOptions.Center);
            UIBuild.Pin(subtitle.rectTransform, new Vector2(.5f,.5f), new Vector2(1400,48), new Vector2(0,-42)); subtitle.raycastTarget = false;
            _skipButton.transform.SetAsLastSibling();
            _dialogueRoot.SetActive(false);
        }

        private Image Standing(string name, float x, out CanvasGroup group)
        {
            Image image = UIBuild.Solid(name, transform, Color.white);
            image.preserveAspect = true; image.raycastTarget = false;
            UIBuild.Pin(image.rectTransform, new Vector2(0,0), new Vector2(918,918), new Vector2(x,0));
            image.rectTransform.pivot = new Vector2(.5f,0);
            group = image.gameObject.AddComponent<CanvasGroup>(); group.alpha = 0;
            return image;
        }

        private void ShowLine()
        {
            if (LineIndex >= _lines.Count) { BeginFinish(); return; }
            StageEventDialogueData line = _lines[LineIndex];
            // 내레이션도 발화창과 윗변을 맞추되 이름판·본문색·옅은 테는 유지한다.
            var dialogue = _dialogueRoot.GetComponent<Image>();
            dialogue.rectTransform.sizeDelta = new Vector2(1500,200);
            dialogue.sprite = line.narration ? UIShapes.Surface(18,Ink,UIShapes.Corner.All,Gold,1) : UIShapes.RoundedRect(18,Ink,Gold,2);
            _body.rectTransform.offsetMax = new Vector2(-70,line.narration ? -44 : -60);
            _plate.rectTransform.anchoredPosition = new Vector2(32,26);
            _plate.sprite = UIShapes.RoundedRect(12,new Color(30f/255,42f/255,68f/255,1),Gold,1);
            _body.text = _game != null && _game.ThemeStoryDeclined && !string.IsNullOrEmpty(line.declinedText) ? line.declinedText : line.text;
            _body.color = line.narration ? new Color(.81f,.84f,.89f) : Color.white;
            _body.maxVisibleCharacters = 0; _characters = 0;
            _plate.gameObject.SetActive(!line.narration && !string.IsNullOrEmpty(line.speaker));
            _speaker.text = line.speaker;
            if(_accountProgress!=null)_accountProgress.text=$"{LineIndex+1} / {_lines.Count}";
            if(_achievementCaption!=null)_achievementCaption.SetActive(line.standing=="HIMIKO_STANDING");
            var standings = VisibleStandings();
            SetStanding(_left, _leftGroup, standings[0], line.standing, ref _leftAlpha);
            SetStanding(_right, _rightGroup, standings[1], line.standing, ref _rightAlpha);
        }

        private string[] VisibleStandings()
        {
            var slots = new string[2];
            var lastSpoken = new[] { -1, -1 };
            // 현재 줄까지 재구성해 같은 줄을 다시 표시해도 자리와 발화 순서가 바뀌지 않는다.
            for (int i = 0; i <= LineIndex; i++)
            {
                string key = _lines[i].standing;
                if (string.IsNullOrEmpty(key)) continue;
                int slot = System.Array.IndexOf(slots, key);
                if (slot < 0)
                {
                    slot = System.Array.IndexOf(slots, null);
                    if (slot < 0) slot = lastSpoken[0] <= lastSpoken[1] ? 0 : 1;
                    slots[slot] = key;
                }
                lastSpoken[slot] = i;
            }
            return slots;
        }

        private void SetStanding(Image image, CanvasGroup group, string key, string speaking, ref float target)
        {
            var original=SpriteResource.LoadStanding(key); target = original == null ? 0 : 1;
            bool lit = !string.IsNullOrEmpty(key) && key == speaking;
            image.sprite=lit?original:CompanionUI.Tone(original,.6f);
            image.color = lit ? Color.white : new Color(.5f,.5f,.5f,1);
            image.rectTransform.sizeDelta = new Vector2(1056,1056);
            // 원화 위쪽 여백 차이로 오르페우스의 눈높이가 낮아지는 것을 보정한다.
            image.rectTransform.anchoredPosition = new Vector2(image.rectTransform.anchoredPosition.x, (key == "ORPHEUS_STANDING" ? -235 : -190) + (lit ? 0 : 30));
            image.rectTransform.localScale = Vector3.one * (lit ? 1f : .97f);
        }

        public void SetRecruitModal(bool visible)
        {
            if (_recruitModal == visible) return;
            _recruitModal = visible;
            if (visible) _dialogueBeforeModal = _dialogueRoot.activeSelf;
            _dialogueRoot.SetActive(!visible && _dialogueBeforeModal);
            _skipButton.gameObject.SetActive(!visible);
        }

        private void Update()
        {
            if (CharacterUnlockDialog.IsOpen) return;
            float dt = Time.unscaledDeltaTime;
            _leftGroup.alpha = Mathf.MoveTowards(_leftGroup.alpha, _leftAlpha, dt/.25f);
            _rightGroup.alpha = Mathf.MoveTowards(_rightGroup.alpha, _rightAlpha, dt/.25f);
            if (_finishing) { _finishTime += dt; if (_finishTime >= .25f)
                {
                    if (_onComplete != null) { var completed = _onComplete; _onComplete = null; gameObject.SetActive(false); Destroy(gameObject); completed(); }
                    else _game?.CompleteThemeStory();
                } return; }
            if (_game?.uiManager?.IsOverlayOpen == true) return;
            if (TitleVisible)
            {
                _titleTime += dt;
                _title.alpha = Mathf.Min(Mathf.Clamp01(_titleTime/.25f), Mathf.Clamp01((1.2f-_titleTime)/.25f));
                if (_titleTime >= 1.2f) HideTitle();
            }
            else if (!_waiting)
            {
                _characters += dt * 40;
                _body.maxVisibleCharacters = Mathf.FloorToInt(_characters);
                if (BannerVisible) { _bannerTime += dt; if (_bannerTime >= 1.5f) ContinueAfterRecruit(); }
            }
            _next.gameObject.SetActive(!_waiting && !TitleVisible && !BannerVisible && _characters >= _body.text.Length);
            _next.rectTransform.anchoredPosition = new Vector2(_accountProgress!=null?-95:-32,22+Mathf.Sin(Time.unscaledTime*2.5f)*3);
            if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) Advance();
        }

        public void Advance()
        {
            if (_finishing || _waiting || CharacterUnlockDialog.IsOpen || _game?.uiManager?.IsOverlayOpen == true) return;
            if (_game != null) AudioManager.PlayCue("ui.click");
            if (TitleVisible) { HideTitle(); return; }
            if (BannerVisible) { ContinueAfterRecruit(); return; }
            if (_characters < _body.text.Length) { _characters = _body.text.Length; _body.maxVisibleCharacters = int.MaxValue; return; }
            if (_lines[LineIndex].recruit) { _waiting = true; _skipButton.interactable = false; _game.ResolveThemeRecruit(); return; }
            LineIndex++; ShowLine();
        }

        public void Skip()
        {
            if (_waiting || _finishing || CharacterUnlockDialog.IsOpen) return;
            HideTitle(); _skipping = true;
            _dialogueRoot.SetActive(false);
            if (_game != null && _lines.Any(l => l.recruit) && !_game.runManager.HasTriggeredEvent(GameManager.ThemeRecruitEventId(_game.PendingThemeStoryId)))
            { _waiting = true; _skipButton.interactable = false; _game.ResolveThemeRecruit(); }
            else BeginFinish();
        }

        public void RecruitResolved(bool banner)
        {
            _waiting = false; _skipButton.interactable = true;
            _banner.SetActive(banner); _bannerTime = 0;
            if (!banner) ContinueAfterRecruit();
        }

        private void ContinueAfterRecruit()
        {
            _banner.SetActive(false);
            if (_skipping) BeginFinish();
            else { LineIndex++; ShowLine(); }
        }

        private void BeginFinish()
        {
            _finishing = true; _leftAlpha = _rightAlpha = 0; _skipButton.interactable = false;
        }

        private void HideTitle()
        {
            _title.gameObject.SetActive(false);
            _dialogueRoot.SetActive(true);
        }
    }
}
