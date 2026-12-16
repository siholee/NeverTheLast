using UnityEngine;

namespace Managers
{
    /// <summary>무한 진행은 8개 전투를 한 표시 스테이지로 묶는다.</summary>
    public static class ProgressionLayout
    {
        public const int BaiumThemeId = 24;
        public const int LegionThemeId = 23;
        public const int OdysseyThemeId = 21;
        public const int JapanSkyThemeId = 25;
        public const int JapanGroundThemeId = 26;
        public const int ColosseumThemeId = 22;
        private const int LegacyThemesPerBlock = 4;
        private const int LegacyBlockLength = 34;
        private const int Length = RoundManager.EncountersPerTheme;

        public static int ThemeOf(int stage) => (Mathf.Max(1, stage) - 1) / Length + 1;
        public static int SlotOf(int stage) => (Mathf.Max(1, stage) - 1) % Length + 1;
        public static int SlotsInTheme(int theme) => Length;
        public static int StageOf(int theme, int slot) => (Mathf.Max(1, theme) - 1) * Length + Mathf.Clamp(slot, 1, Length);
        public static bool IsRest(int stage) => false;
        public static bool IsFixedBoss(int stage) => false;
        public static string Label(int stage) => $"{ThemeOf(stage)}-{SlotOf(stage)}";

        /// <summary>v16~17의 9/10 체크포인트는 기본 8전투를 이미 마친 뒤이므로 다음 묶음의 1로 보낸다.</summary>
        public static int FromCheckpointStage(int stage)
        {
            int index = Mathf.Max(1, stage) - 1;
            return index / LegacyBlockLength * LegacyThemesPerBlock * Length +
                Mathf.Min(index % LegacyBlockLength, LegacyThemesPerBlock * Length) + 1;
        }
    }
}
