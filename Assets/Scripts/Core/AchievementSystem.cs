using System;
using System.Collections.Generic;
using System.Linq;
using Managers;

namespace Core
{
    /// <summary>저장된 출발 편성으로 계정 도전과제를 판정한다.</summary>
    public static class AchievementSystem
    {
        public sealed class Entry
        {
            public AchievementData Definition { get; internal set; }
            public int Current { get; internal set; }
            public int Target => Definition.targetCount;
            public int RewardUnitId => Definition.rewardUnitId;
            public IReadOnlyList<int> RewardUnitIds => Definition.RewardUnitIds;
            public bool Completed { get; internal set; }
            public bool RewardClaimed { get; internal set; }
            public bool Unconfirmed { get; internal set; }
            public bool PresentationPending { get; internal set; }
        }
        public static IReadOnlyList<Entry> GetAll()
        {
            var account = SaveSystem.LoadAchievements();
            GrantPendingRewards(account);
            return Definitions().Select(d => {
                var p = account.entries.Find(e => e.id == d.id);
                return new Entry { Definition = d, Current = p?.current ?? 0,
                    Completed = p?.completed == true, RewardClaimed = p?.rewardClaimed == true,
                    Unconfirmed = p?.completed == true && !p.acknowledged,
                    PresentationPending = p?.completed == true && !p.presentationSeen };
            }).ToArray();
        }
        private static IEnumerable<AchievementData> Definitions() =>
            (DataManager.LoadAchievementDataList()?.achievements ?? new())
                .OrderBy(d => d.displayOrder).ThenBy(d => d.id);

        public static void RecordRunEnded(string runId, IReadOnlyList<int> departureIds, bool eligible)
        {
            if (!eligible || string.IsNullOrEmpty(runId) || departureIds == null) return;
            var account = SaveSystem.LoadAchievements();
            foreach (var d in Definitions())
            {
                if (d.conditionType != "RunEndedWithDepartureUnit" || !departureIds.Contains(d.conditionUnitId)) continue;
                var p = account.entries.Find(e => e.id == d.id);
                if (p == null) { p = new AchievementProgress { id = d.id }; account.entries.Add(p); }
                if (p.completed || p.countedRunIds.Contains(runId)) continue;
                p.countedRunIds.Add(runId);
                p.current = Math.Min(Math.Max(1, d.targetCount), p.current + 1);
                p.completed = p.current >= Math.Max(1, d.targetCount);
                // 완료를 먼저 남기고 멱등인 기존 계정 해금을 실행한다. 중단 시 조회가 지급을 재개한다.
                SaveSystem.SaveAchievements(account);
            }
            GrantPendingRewards(account);
        }
        public static void RecordAllyDamageOverTimeApplied(string battleId, int count, bool eligible)
        {
            if (!eligible || count <= 0 || string.IsNullOrEmpty(battleId)) return;
            var account = SaveSystem.LoadAchievements();
            foreach (var d in Definitions().Where(d => d.conditionType == "AllyDamageOverTimeApplied"))
            {
                var p = account.entries.Find(e => e.id == d.id);
                if (p == null) { p = new AchievementProgress { id = d.id }; account.entries.Add(p); }
                if (p.completed || p.countedRunIds.Contains(battleId)) continue;
                p.countedRunIds.Add(battleId);
                p.current = (int)Math.Min(Math.Max(1, d.targetCount), (long)p.current + count);
                p.completed = p.current >= Math.Max(1, d.targetCount);
                SaveSystem.SaveAchievements(account);
            }
            GrantPendingRewards(account);
        }
        private static void GrantPendingRewards(AchievementAccount account)
        {
            foreach (var d in Definitions())
            {
                var p = account.entries.Find(e => e.id == d.id);
                if (p?.completed != true || p.rewardClaimed) continue;
                foreach (int id in d.RewardUnitIds) SaveSystem.AddStarterUnlock(id, announce: true);
                p.rewardClaimed = true;
                SaveSystem.SaveAchievements(account);
            }
        }
        public static void CompletePresentation(string id)
        {
            var account = SaveSystem.LoadAchievements();
            var p = account.entries.Find(e => e.id == id);
            if (p?.completed != true || p.presentationSeen) return;
            p.presentationSeen = true;
            var d = Definitions().FirstOrDefault(d => d.id == id);
            foreach (int reward in d?.RewardUnitIds ?? Array.Empty<int>())
                if (!account.selectionHighlightIds.Contains(reward)) account.selectionHighlightIds.Add(reward);
            SaveSystem.SaveAchievements(account);
        }
        public static void Acknowledge(string id)
        {
            var account = SaveSystem.LoadAchievements();
            var p = account.entries.Find(e => e.id == id);
            if (p?.completed != true) return;
            p.acknowledged = true;
            SaveSystem.SaveAchievements(account);
        }
        public static int[] ConsumeSelectionHighlights()
        {
            var account = SaveSystem.LoadAchievements();
            var ids = account.selectionHighlightIds.Where(Managers.SynergyCatalog.IsExposed).ToArray();
            account.selectionHighlightIds.RemoveAll(ids.Contains);
            SaveSystem.SaveAchievements(account);
            return ids;
        }
    }
}
