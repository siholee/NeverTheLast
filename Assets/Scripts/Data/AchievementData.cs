using System;
using System.Collections.Generic;
using System.Linq;

namespace Managers
{
    [Serializable] public sealed class AchievementDataList
    {
        public List<AchievementData> achievements;
        public List<AchievementDialogueData> dialogues;
    }
    [Serializable] public sealed class AchievementData
    {
        public string id, title, description, conditionType, dialogueId;
        public int conditionUnitId, targetCount, rewardUnitId, displayOrder;
        public bool hidden;
        // 기존 단일 보상 필드는 유지하고, 두 필드를 합친 집합을 모든 지급·표시에 쓴다.
        public List<int> rewardUnitIds;
        public int[] RewardUnitIds => new[] { rewardUnitId }.Concat(rewardUnitIds ?? new List<int>())
            .Where(id => id > 0).Distinct().ToArray();
    }
    [Serializable] public sealed class AchievementDialogueData
    {
        public string id;
        public ThemeIntroData story;
    }
}
