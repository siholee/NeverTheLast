using System.Linq;
using Core;

namespace Managers.UI.Screens
{
    /// <summary>완료 연출을 끝내거나 건너뛴 뒤 기존 해금 알림 대기열을 연다.</summary>
    public static class AchievementPresentation
    {
        public static void ShowPending()
        {
            if (UnityEngine.Object.FindFirstObjectByType<ThemeStoryScreen>() != null) return;
            var next = AchievementSystem.GetAll().FirstOrDefault(e => e.PresentationPending);
            if (next == null) { CharacterUnlockDialog.ShowPending(); return; }
            var data = DataManager.LoadAchievementDataList()?.dialogues?.Find(d => d.id == next.Definition.dialogueId);
            if (data?.story?.dialogue == null || data.story.dialogue.Count == 0)
            {
                AchievementSystem.CompletePresentation(next.Definition.id);
                ShowPending();
                return;
            }
            ThemeStoryScreen.CreateAccountStory(data.story, () => {
                AchievementSystem.CompletePresentation(next.Definition.id);
                ShowPending();
            }, next.Definition.title);
        }
    }
}
