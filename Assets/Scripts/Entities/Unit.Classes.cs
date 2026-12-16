using System;
using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Codes.Command;
using Core;
using Managers;
using UnityEngine;

namespace Entities
{
    public partial class Unit
    {
        public const int MaxClassLevel = 8;
        private UnitData _classDefinition;
        private readonly List<ClassStep> _classSteps = new();
        public bool HasClasses => _classDefinition != null;
        public int ClassLevel => _classSteps.Count;
        public int MartialLevel { get; private set; }
        public int ArcaneLevel { get; private set; }
        public int DivineLevel { get; private set; }
        public string MartialBranch { get; private set; }
        public string ArcaneBranch { get; private set; }
        public string DivineBranch { get; private set; }
        public bool IsRangedWeapon => _classDefinition?.rangedWeapon == true;
        public int ClassCommandIndex { get; internal set; }
        public int ClassActionsRemaining => GameManager.Instance?.ActionScheduler?.CommandChoicesRemaining ?? 0;
        public int ActionsPerTurn => 1 + MartialLevel / 4;
        public int DefaultCommand { get; private set; }
        public string StartingClass => _classDefinition?.baseClass;
        public static readonly string[] Schools = { "마셜", "아케인", "디바인" };
        public static readonly string[] Feats = { "정밀 공격", "속공", "결정타", "원소 숙련", "강인한 몸", "철벽", "주문 집중", "격려" };
        private readonly HashSet<string> _feats = new();
        public bool HasFeat(string feat) => _feats.Contains(feat);
        public string ClassSummary => string.Join(" · ", Schools.Where(s => SchoolLevel(s) > 0)
            .Select(s => (Branch(s) ?? s) + " " + SchoolLevel(s)));
        public string FeatSummary => string.Join(" · ", _classSteps.Where(s => !string.IsNullOrEmpty(s.feat)).Select(s => s.feat));
        public int SchoolLevel(string school) => school switch { "마셜" => MartialLevel, "아케인" => ArcaneLevel, "디바인" => DivineLevel, _ => 0 };
        public string Branch(string school) => school switch { "마셜" => MartialBranch, "아케인" => ArcaneBranch, "디바인" => DivineBranch, _ => null };
        public static string[] Branches(string school) => school switch
        {
            "마셜" => new[] { "스카우트", "나이트", "가디언" },
            "아케인" => new[] { "아크메이지", "배틀메이지", "프리스트" },
            "디바인" => new[] { "팔라딘", "드루이드", "워락" },
            _ => Array.Empty<string>()
        };

        public void RestoreArcaneSlots(int count) => SpellSlotsRemaining =
            Mathf.Min(SpellSlotsMax, SpellSlotsRemaining + Mathf.Max(0, count));

        private void ResetClasses(UnitData data)
        {
            _classSteps.Clear(); _feats.Clear();
            MartialLevel = ArcaneLevel = DivineLevel = ClassCommandIndex = DefaultCommand = 0;
            MartialBranch = ArcaneBranch = DivineBranch = null;
            _classDefinition = data?.enabled == true && Schools.Contains(data.baseClass) ? data : null;
        }

        // 선택 창과 확정이 같은 후보를 사용한다. 미리 보기 도중에는 스탯·충전·명령 목록을 변경하지 않는다.
        public sealed class ClassPlan
        {
            public readonly ClassStep Step = new();
            public readonly List<int[]> SkillOptions = new();
            public readonly List<int[]> ChargeOptions = new();
            public string[] FeatOptions;
            public int Level;
        }

        private static IEnumerable<int> MartialUnlocks(int level, string branch)
        {
            if (level == 1) return new[] { 31003, 31004, 31005 };
            if (level == 2) return new[] { MartialCommands.Pursuit };
            if (level == 3) return branch switch
            {
                "스카우트" => new[] { 31006, 31007, 31008, 31009, 31010 },
                "나이트" => new[] { 31011, 31012, 31013 },
                _ => new[] { 31014, 31015, 31016, 31017 }
            };
            if (level == 5) return branch switch
            {
                "스카우트" => new[] { 31018, 31019 },
                "나이트" => new[] { 31020, 31021 },
                _ => new[] { 31022, 31023 }
            };
            return Array.Empty<int>();
        }

        private static int[] FavoredFeats(string branch) => branch switch
        {
            "스카우트" => new[] { 0, 1 }, "나이트" => new[] { 0, 2 },
            "가디언" or "팔라딘" => new[] { 4, 5 }, "드루이드" => new[] { 4, 0 },
            "워락" => new[] { 1, 3 }, "아크메이지" => new[] { 6, 3 },
            "배틀메이지" => new[] { 1, 6 }, _ => new[] { 1, 4 }
        };

        public ClassPlan PlanClass(ClassStep requested = null)
        {
            if (!HasClasses || ClassLevel >= MaxClassLevel) return null;
            string school = ClassLevel > 0 && Schools.Contains(requested?.school) ? requested.school : StartingClass;
            int level = SchoolLevel(school) + 1;
            var plan = new ClassPlan { Level = level };
            var step = plan.Step;
            step.school = school;
            var branches = Branches(school);
            string branch = Branch(school);
            if (level == 3)
            {
                branch = branches.Contains(requested?.branch) ? requested.branch :
                    branches.Contains(_classDefinition.recommendedBranch) ? _classDefinition.recommendedBranch : branches[0];
                step.branch = branch;
            }
            if (level is 3 or 6)
            {
                plan.FeatOptions = FavoredFeats(branch).Select(i => Feats[i]).Concat(Feats)
                    .Distinct().Where(f => !HasFeat(f)).ToArray();
                step.feat = plan.FeatOptions.Contains(requested?.feat) ? requested.feat : plan.FeatOptions[0];
            }
            void Pick(int[] choices, bool charge = false)
            {
                var dest = charge ? step.extraCharges : step.skills;
                var prefs = charge ? requested?.extraCharges : requested?.skills;
                int pref = prefs != null && prefs.Count > dest.Count ? prefs[dest.Count] : 0;
                dest.Add(choices.Contains(pref) ? pref : choices[0]);
                (charge ? plan.ChargeOptions : plan.SkillOptions).Add(choices);
            }
            if (school == "마셜")
            {
                foreach (int id in MartialUnlocks(level, branch))
                    if (_classDefinition.initialCommands?.Contains(id) != true) Pick(new[] { id });
            }
            else if (school == "아케인")
            {
                var known = _classSteps.Where(x => x.school == school).SelectMany(x => x.skills).ToList();
                var original = ArcaneBranch;
                try
                {
                    ArcaneBranch = branch;
                    for (int n = 0; n < 4; n++)
                    {
                        var options = ArcaneCommands.Choices(this, level, known).Select(a => a.code).ToArray();
                        if (options.Length == 0) break;
                        Pick(options);
                        known.Add(step.skills.Last());
                    }
                }
                finally { ArcaneBranch = original; }
            }
            else
            {
                var known = _classSteps.Where(x => x.school == school).SelectMany(x => x.skills)
                    .Concat(_classDefinition.initialCommands ?? new List<int>()).ToList();
                int count = level == 1 ? 2 : level is 3 or 5 ? 1 : 0;
                while (count-- > 0)
                {
                    int max = level < 3 ? 6 : level < 5 ? 9 : 11;
                    // 33012~33017은 계열 전용이다. 기존 저장의 공통 선택 순서는 유지한다.
                    var pool = Enumerable.Range(33001, max);
                    if (level >= 3) pool = pool.Append(DivineCommands.Release);
                    var options = (_classDefinition.divinePriority ?? new List<int>()).Concat(pool)
                        .Where(id => pool.Contains(id) && !known.Contains(id)).Distinct().ToArray();
                    Pick(options);
                    known.Add(step.skills.Last());
                }
                if (level is 3 or 5) Pick(new[] { 33012 + Array.IndexOf(branches, branch) * 2 + (level == 5 ? 1 : 0) });
                int pending = (level >= 2 ? 1 : 0) + (level >= 7 ? 1 : 0) - _classSteps.Sum(s => s.extraCharges.Count);
                var shortSkills = known.Where(id => (id is >= 33001 and <= 33011 or DivineCommands.Release) &&
                    CommandSkillCatalog.Find(id).cost == CommandCost.ShortRest).Distinct().ToArray();
                while (pending-- > 0 && shortSkills.Length > 0) Pick(shortSkills, true);
            }
            return plan;
        }

        private void ApplyClassStep(ClassStep requested)
        {
            var step = PlanClass(requested).Step;
            _classSteps.Add(step);
            if (!string.IsNullOrEmpty(step.feat)) _feats.Add(step.feat);
            switch (step.school)
            {
                case "마셜": MartialLevel++; MartialBranch ??= step.branch; break;
                case "아케인": ArcaneLevel++; ArcaneBranch ??= step.branch; break;
                case "디바인": DivineLevel++; DivineBranch ??= step.branch; break;
            }
        }

        public bool AdvanceClass(ClassStep requested, int cap)
        {
            if (!HasClasses || ClassLevel >= Mathf.Min(MaxClassLevel, cap) || ExecutingCommand != null) return false;
            ApplyClassStep(requested);
            RebuildClassActions();
            RefreshDerivedAttributes();
            return true;
        }

        private void LoadClasses(UnitData data, List<ClassStep> history)
        {
            ResetClasses(data);
            _commands.Clear(); _commandCodes.Clear(); _commandCharges.Clear();
            SpellSlotsMax = SpellSlotsRemaining = 0;
            int cap = RunManager.Instance?.RunActive == true ? RunManager.Instance.ClassCap : 1;
            for (int i = 0; i < cap; i++)
                ApplyClassStep(history != null && i < history.Count ? history[i] : null);
            RebuildClassActions();
        }

        public static CommandActionData ClassSkill(int id) => CommandSkillCatalog.Find(id);

        private void RebuildClassActions()
        {
            var oldLimits = _commands.Where(IsRestCommand).ToDictionary(a => a.code, a => a.charges);
            _commands.Clear(); _commandCodes.Clear();
            int oldSlots = SpellSlotsMax;
            SpellSlotsMax = ArcaneLevel == 0 ? 0 : ArcaneCommands.Slots(this);
            SpellSlotsRemaining = Mathf.Clamp(SpellSlotsRemaining + SpellSlotsMax - oldSlots, 0, SpellSlotsMax);
            var known = _classSteps.SelectMany(s => s.skills).ToList();
            int starter = ArcaneCommands.StartingCantrip(this);
            if (DefaultCommand == 0) DefaultCommand = starter != 0 ? starter : (ID > 0 ? ID : LastActiveId) == 25 ? 30025 : 31000;
            foreach (int id in new[] { DefaultCommand, 31000, 31001, 31002, starter }) AddClassAction(id);
            foreach (int id in _classDefinition.initialCommands ?? new List<int>()) AddClassAction(id);
            if (ArcaneLevel > 0) AddClassAction(32000);
            foreach (int id in known) AddClassAction(id);
            if (ArcaneBranch == "배틀메이지" && ArcaneLevel >= 5)
                foreach (var a in ArcaneCommands.InfusionVariants(this, known)) AddClassAction(a.code);
            foreach (var action in _commands.Where(IsRestCommand))
            {
                int before = oldLimits.GetValueOrDefault(action.code);
                _commandCharges[action.code] = Mathf.Clamp(_commandCharges.GetValueOrDefault(action.code) + action.charges - before, 0, action.charges);
            }
        }

        private void AddClassAction(int id)
        {
            if (id <= 0 || _commandCodes.ContainsKey(id)) return;
            var a = ClassSkill(id) ?? throw new InvalidOperationException($"클래스 기술 {id} 정의 누락");
            if (id == 31008 && UltimateResourceType == BaseEnums.UltimateResourceType.Stack)
            {
                a = a.Copy(); a.amount = 1; a.cost = CommandCost.Stack;
            }
            if (id == 31011)
            {
                a = a.Copy();
                a.name = (Element switch { "Pyro" => "불", "Cryo" => "얼음", "Hydro" => "물", "Anemo" => "바람",
                    "Dendro" => "풀", "Geo" => "바위", "Electro" => "번개", _ => "원소" }) + " 강타";
            }
            int extra = _classSteps.Sum(s => s.extraCharges.Count(x => x == id));
            if (DivineLevel >= 6 && id is 33014 or 33016) extra++;
            if (extra > 0) { a = a.Copy(); a.charges += extra; }
            _commandCodes[id] = id switch
            {
                >= 31000 and < 32000 => MartialCommands.Create(this, a),
                >= 32000 and < 33000 => ArcaneCommands.Create(this, a),
                >= 33000 and < 34000 => DivineCommands.Create(this, a),
                _ => id == _baseNormalCodeId ? NormalCode : CodeFactory.CreateNormalCode(id, new NormalCodeContext { Caster = this })
            };
            _commands.Add(a);
        }
    }
}
