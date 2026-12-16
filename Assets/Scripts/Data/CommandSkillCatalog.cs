using System;
using System.Collections.Generic;
using System.Linq;
using YamlDotNet.Serialization;
using UnityEngine;

namespace Managers
{
    [Serializable]
    public sealed class CommandSkillDataList { public List<CommandActionData> skills; }

    // 카탈로그 인스턴스는 불변 정의로 공유한다. 충전/대상/시전 상태는 Unit에만 둔다.
    public static class CommandSkillCatalog
    {
        private static Dictionary<string, CommandActionData> _skills;
        public static CommandActionData Find(int id, string kind = "Normal")
        {
            if (kind == "Normal" && id is >= 32000 and < 33000) return Codes.Command.ArcaneCommands.Find(id);
            if (_skills == null)
            {
                var asset = Resources.Load<TextAsset>("Data/21_command_skills");
                var data = new DeserializerBuilder().Build().Deserialize<CommandSkillDataList>(asset.text);
                _skills = data.skills.ToDictionary(s => s.kind + ":" + s.code);
                if (data.skills.GroupBy(s => s.name).Any(g => g.Count() > 1))
                    throw new InvalidOperationException("같은 이름의 명령 기술 정의가 중복되었습니다.");
            }
            return _skills.TryGetValue(kind + ":" + id, out var result) ? result : null;
        }
        public static CommandActionData Resolve(CommandActionData legacy, string kind = "Normal")
            => legacy == null ? null : Find(legacy.code, kind) ?? legacy;
        public static IEnumerable<CommandActionData> All(string kind)
        {
            Find(0);
            var entries = _skills.Values.Where(s => s.kind == kind);
            return kind == "Normal" ? entries.Concat(Codes.Command.ArcaneCommands.All) : entries;
        }
    }
}
