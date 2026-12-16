using System.Linq;
using Core;
using Managers.UI.Screens;
using UnityEngine;
using static BaseClasses.BaseEnums;

namespace Managers
{
    public partial class GameManager
    {
        public int PendingThemeStoryId { get; private set; }
        public bool ThemeStoryCompanion { get; private set; }
        public bool ThemeStoryDeclined { get; private set; }
        public ThemeStoryScreen ThemeStory { get; private set; }
        public bool ThemeStoryActive => PendingThemeStoryId > 0 && ThemeStory != null;
        public static string ThemeStoryEventId(int id) => "theme_intro_" + id;
        public static string ThemeRecruitEventId(int id) => id == ProgressionLayout.OdysseyThemeId
            ? OdysseyRecruitEventId : "theme_recruit_" + id;
        private int ThemeRecruitUnitId => DataManager.LoadThemeIntroDataList()?.themeIntros?
            .Find(t => t.themeId == PendingThemeStoryId)?.recruitUnitId ?? 0;

        public void RestoreThemeStory(RunSaveData save)
        {
            if (ThemeStory != null) { ThemeStory.gameObject.SetActive(false); Destroy(ThemeStory.gameObject); }
            ThemeStory = null;
            PendingThemeStoryId = save.pendingThemeStoryId;
            ThemeStoryCompanion = save.themeStoryCompanion;
            ThemeStoryDeclined = save.themeStoryDeclined;
        }

        private bool TryEnterThemeStory()
        {
            int id = _roundManager?.CurrentThemeId ?? 0;
            if (runManager == null || !runManager.RunActive || runManager.HasTriggeredEvent(ThemeStoryEventId(id))) return false;
            ThemeIntroData intro = DataManager.LoadThemeIntroDataList()?.themeIntros?.Find(t => t.themeId == id);
            if (intro?.dialogue == null || intro.dialogue.Count == 0) return false;
            bool resuming = PendingThemeStoryId == id;
            PendingThemeStoryId = id;
            if (!resuming)
            {
                ThemeStoryCompanion = HasStoryRecruit(intro.recruitUnitId);
                ThemeStoryDeclined = false;
            }
            if (ThemeStory != null) { ThemeStory.gameObject.SetActive(false); Destroy(ThemeStory.gameObject); }
            gameState = GameState.EventStage;
            isPreparationTimerActive = false;
            uiManager?.HidePreparationPhasePanel();
            uiManager?.HideEventStagePanel();
            ThemeStory = ThemeStoryScreen.Create(this, intro, ThemeStoryCompanion);
            if (intro.recruitUnitId > 0 && ThemeStoryCompanion)
                runManager.MarkEventTriggered(ThemeRecruitEventId(id));
            runManager.SaveCurrentRun();
            return true;
        }

        private bool HasStoryRecruit(int unitId) => unitId > 0 && GridManager.Instance.heroList.Any(h => h != null && !h.IsEnemy &&
            (h.ID == unitId || h.LastActiveId == unitId) && h.currentCell?.unit == h.gameObject);

        public void ResolveThemeRecruit()
        {
            if (!ThemeStoryActive) return;
            int unitId = ThemeRecruitUnitId;
            if (unitId <= 0 || runManager.HasTriggeredEvent(ThemeRecruitEventId(PendingThemeStoryId))) { ThemeStory.RecruitResolved(false); return; }
            if (HasStoryRecruit(unitId)) { FinishThemeRecruit(true); return; }
            if (!CanRecruitUnit(unitId)) { ThemeStory.RecruitResolved(false); return; }
            string name = unitDataList.units.Find(u => u.id == unitId)?.name ?? "동료";
            var choice = new StageEventChoiceData
            {
                id = "join", grantUnitId = unitId, grantToBench = true,
                recruitDeclineText = "합류 포기",
                rosterFullText = BaseClasses.KoreanParticle.With(name, "이", "가") + " 합류하려 하지만 대기석이 꽉 찼다. 떠나보낼 대기 동료를 고르거나 합류를 포기한다."
            };
            if (!HasRoomForRecruit(choice))
            {
                if (GetDismissableUnits(true).Count == 0) FinishThemeRecruit(false);
                else BeginRecruitRosterPrompt(choice);
                return;
            }
            FinishThemeRecruit(RecruitSupportUnitToSlot(unitId, true));
        }

        private void FinishThemeRecruit(bool joined)
        {
            ThemeStoryDeclined = !joined;
            pendingRecruitChoice = null;
            int unitId = ThemeRecruitUnitId;
            // 합류/포기 모두 기존 사건의 해금 정책을 유지한다.
            if (PendingThemeStoryId == ProgressionLayout.OdysseyThemeId)
                GrantRecruitUnlock(new StageEventData { choices = new() { new StageEventChoiceData { grantUnitId = unitId } } });
            else if (CanRecruitUnit(unitId)) SaveSystem.AddStarterUnlock(unitId, announce: true);
            // 해금 뒤 기록한다. 도중 중단돼도 멱등 해금을 재시도할 수 있다.
            runManager.MarkEventTriggered(ThemeRecruitEventId(PendingThemeStoryId));
            uiManager?.HideEventStagePanel();
            ThemeStory.RecruitResolved(joined);
            if (PendingThemeStoryId != ProgressionLayout.OdysseyThemeId) CharacterUnlockDialog.ShowPending();
        }

        public void CompleteThemeStory()
        {
            if (!ThemeStoryActive) return;
            int id = PendingThemeStoryId;
            ThemeStory.gameObject.SetActive(false);
            Destroy(ThemeStory.gameObject);
            ThemeStory = null;
            PendingThemeStoryId = 0;
            runManager.MarkEventTriggered(ThemeStoryEventId(id));
            gameState = GameState.Preparation;
            StartPreparationTimer();
            runManager.SaveCurrentRun();
        }
    }
}
