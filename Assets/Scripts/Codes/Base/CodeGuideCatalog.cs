using System.Collections.Generic;
using System.Linq;
using Entities;
using UnityEngine;
using YamlDotNet.Serialization;

namespace Codes.Base
{
    /// <summary>
    /// 캐릭터별 추천 코드(Detail_17 §16). 원본은 `21_code_guide.yaml`이다.
    /// 보상 · 상점 카드의 추천 표시와 자동 시뮬레이션의 코드 선택이 같은 표를 쓴다.
    /// 표의 코드가 사다리에 속하면 같은 사다리의 다른 단계도 추천으로 본다.
    /// </summary>
    public static class CodeGuideCatalog
    {
        public enum Phase { Early, Mid, Final }

        public const int EarlyLastStage = 24;
        public const int MidLastStage = 72;

        public sealed class UnitGuide
        {
            public int id;
            public string name;
            public string plan;
            public List<int> early;
            public List<int> mid;
            public List<int> final;
        }

        private sealed class GuideFile
        {
            public List<UnitGuide> units;
        }

        private static Dictionary<int, UnitGuide> _byUnit;

        private static void EnsureLoaded()
        {
            if (_byUnit != null) return;
            _byUnit = new Dictionary<int, UnitGuide>();
            TextAsset asset = Resources.Load<TextAsset>("Data/21_code_guide");
            if (asset == null)
            {
                Debug.LogError("[코드 추천] Data/21_code_guide.yaml을 찾지 못했다. 추천 표시가 비어 보인다.");
                return;
            }
            GuideFile file = new DeserializerBuilder().IgnoreUnmatchedProperties().Build()
                .Deserialize<GuideFile>(asset.text);
            foreach (UnitGuide guide in file?.units ?? new List<UnitGuide>())
                if (guide != null) _byUnit[guide.id] = guide;
        }

        public static Phase PhaseOfStage(int stage)
            => stage <= EarlyLastStage ? Phase.Early : stage <= MidLastStage ? Phase.Mid : Phase.Final;

        public static string PhaseName(Phase phase) => phase switch
        {
            Phase.Early => "초반",
            Phase.Mid => "중반",
            _ => "종결",
        };

        public static UnitGuide Find(int unitId)
        {
            EnsureLoaded();
            return _byUnit.TryGetValue(unitId, out UnitGuide guide) ? guide : null;
        }

        /// <summary>이 코드가 이 캐릭터의 추천인가. 표에 직접 있는 단계를 사다리 일치보다 먼저 본다.</summary>
        public static bool TryMatch(int unitId, int codeId, out Phase phase, out bool sameLadderOnly)
        {
            phase = Phase.Early;
            sameLadderOnly = false;
            UnitGuide guide = Find(unitId);
            if (guide == null || codeId <= 0) return false;
            var lists = new[] { (Phase.Early, guide.early), (Phase.Mid, guide.mid), (Phase.Final, guide.final) };
            foreach ((Phase listPhase, List<int> list) in lists)
            {
                if (list == null || !list.Contains(codeId)) continue;
                phase = listPhase;
                return true;
            }
            foreach ((Phase listPhase, List<int> list) in lists)
            {
                if (list == null || !list.Any(id => SameLadder(id, codeId))) continue;
                phase = listPhase;
                sameLadderOnly = true;
                return true;
            }
            return false;
        }

        private static bool SameLadder(int a, int b)
            => RewardCodeCatalog.IsUpperOf(a, b) || RewardCodeCatalog.IsUpperOf(b, a);

        /// <summary>카드에 띄울 한 줄 — "시 초반 · 세이 종결". 파티에 맞는 사람이 없으면 null.</summary>
        public static string PartyLine(IEnumerable<Unit> party, int codeId, int stage, int maxNames = 3)
        {
            Phase now = PhaseOfStage(stage);
            var matches = new List<(string text, bool current)>();
            foreach (Unit hero in party ?? Enumerable.Empty<Unit>())
            {
                if (hero == null) continue;
                int unitId = hero.ID > 0 ? hero.ID : hero.LastActiveId;
                if (!TryMatch(unitId, codeId, out Phase phase, out bool ladder)) continue;
                matches.Add(($"{hero.UnitName} {PhaseName(phase)}{(ladder ? "부터" : "")}", phase == now));
            }
            if (matches.Count == 0) return null;
            List<string> shown = matches.OrderByDescending(m => m.current).Take(maxNames).Select(m => m.text).ToList();
            string line = string.Join(" · ", shown);
            return matches.Count > shown.Count ? $"{line} 외 {matches.Count - shown.Count}명" : line;
        }
    }
}
