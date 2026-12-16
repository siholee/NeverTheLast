using System;
using System.Collections.Generic;
using UnityEngine;

namespace Core
{
    [Serializable] public sealed class AchievementAccount
    {
        public List<AchievementProgress> entries = new();
        public List<int> selectionHighlightIds = new();
    }
    [Serializable] public sealed class AchievementProgress
    {
        public string id;
        public int current;
        public bool completed, rewardClaimed, presentationSeen, acknowledged;
        public List<string> countedRunIds = new();
    }
    public static partial class SaveSystem
    {
        private const string KeyAchievements = "NTL_Achievements_v1";
        public static AchievementAccount LoadAchievements()
        {
            LoadTrainedCharacters();
            AchievementAccount data;
            try { data = JsonUtility.FromJson<AchievementAccount>(ReadString(KeyAchievements, "")); }
            catch (ArgumentException) { data = null; }
            data ??= new AchievementAccount();
            data.entries ??= new();
            data.entries.RemoveAll(e => e == null || string.IsNullOrWhiteSpace(e.id));
            data.selectionHighlightIds ??= new();
            foreach (var entry in data.entries) entry.countedRunIds ??= new();
            return data;
        }
        public static void SaveAchievements(AchievementAccount data)
        {
            LoadTrainedCharacters();
            WriteString(KeyAchievements, JsonUtility.ToJson(data));
            Flush();
        }
    }
}
