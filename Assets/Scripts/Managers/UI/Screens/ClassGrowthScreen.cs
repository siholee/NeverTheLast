using System;
using System.Collections.Generic;
using System.Linq;
using Codes.Command;
using Core;
using Entities;
using Managers.UI.Core;
using Managers.UI.Theme;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Managers
{
    // 선택은 미리보기만 바꾼다. 모든 동료를 확정한 뒤에만 성장 효과를 적용하고 보상 단계로 진행한다.
    internal sealed class ClassGrowthScreen
    {
        private readonly List<Unit> _party;
        private readonly int _cap;
        private readonly Action _complete;
        private readonly Dictionary<Unit, Unit.ClassPlan> _plans = new();
        private Canvas _canvas;
        private Transform _content;
        private int _member, _page;
        private Unit Hero => _party[_member];
        private Unit.ClassPlan Plan => _plans[Hero];
        private string[] _options;
        private string[] _details;
        private Action<int> _select;
        private string _heading;
        private int _selectedOption;
        private bool _finished;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal static bool TestManualSelection;
#endif

        internal static void Open(IEnumerable<Unit> party, int cap, Action complete)
        {
            var units = party.Where(u => u != null && u.HasClasses && u.ClassLevel < cap).Distinct().ToList();
            if (units.Count == 0) { complete(); return; }
            var view = new ClassGrowthScreen(units, cap, complete);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (DebugMode.SuiteRunning && !TestManualSelection) { view.Finish(); return; }
#endif
            view._canvas = UIBuild.Canvas("ClassGrowth", 135);
            var blocker = UIBuild.Solid("Blocker", view._canvas.transform, new Color(.025f,.052f,.103f,.87f));
            UIBuild.Stretch(blocker.rectTransform);
            blocker.raycastTarget = true;
            view.Draw();
        }

        private ClassGrowthScreen(List<Unit> party, int cap, Action complete)
        {
            _party = party; _cap = cap; _complete = complete;
            foreach (var hero in _party) _plans[hero] = hero.PlanClass();
        }

        private void Finish()
        {
            if (_finished) return;
            _finished = true;
            foreach (var u in _party)
            {
                if (u == null) continue;
                u.AdvanceClass(_plans[u].Step, _cap);
                while (u.ClassLevel < _cap && u.AdvanceClass(null, _cap)) { }
            }
            if (_canvas != null)
            {
                _canvas.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(_canvas.gameObject);
            }
            _complete();
        }

        private static void Pin(RectTransform r, float left, float top, float right, float bottom)
            => UIBuild.Anchor(r, new Vector2(left, 1-bottom), new Vector2(right, 1-top));

        private void Label(string value, float l, float t, float r, float b, float size, bool accent = false)
        {
            var text = UIBuild.Text("Label", _content, value, size, accent ? UITheme.Accent : UITheme.TextPrimary,
                TextAlignmentOptions.MidlineLeft, true);
            text.enableAutoSizing = true; text.fontSizeMin = 12; text.fontSizeMax = size;
            Pin(text.rectTransform, l,t,r,b);
        }

        private Button Choice(string value, Action action, float l, float t, float r, float b, bool active = false, float size = 19)
        {
            var button = UIBuild.Button("Choice", _content, value, action, active, size);
            Pin(button.image.rectTransform, l,t,r,b);
            var text = button.GetComponentInChildren<TextMeshProUGUI>(true);
            if (text != null) { text.enableAutoSizing = true; text.fontSizeMin = 12; text.fontSizeMax = size; }
            return button;
        }

        private void Draw()
        {
            if (_content != null)
            {
                _content.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(_content.gameObject);
            }
            var panel = UIBuild.Panel("ClassPanel", UIBuild.SafeArea(_canvas), UITheme.Surface);
            panel.sprite = UIShapes.RoundedRect(16, UITheme.Surface);
            _content = panel.transform;
            Pin(panel.rectTransform, .09f, .075f, .91f, .925f);
            Label("클래스 성장", .04f,.027f,.26f,.112f,34,true);
            Label($"보스 격파    /    합산 레벨 {_cap - 1} → {_cap}     ·     동료 {_party.Count}명",.307f,.03f,.94f,.11f,23);
            var rule = UIBuild.Solid("Divider", _content, UITheme.AccentFaint);
            Pin(rule.rectTransform,.04f,.121f,.96f,.124f);
            int start = _member / 6 * 6;
            for (int i = start; i < Mathf.Min(start+6, _party.Count); i++)
            {
                int at = i;
                var u = _party[i]; var selected = _plans[u];
                float y = .154f + (i-start)*.103f;
                Choice($"{u.UnitName}   ·   {selected.Step.school} {selected.Level}",
                    () => { _member = at; _options = null; Draw(); },.032f,y,.262f,y+.083f,i==_member,18);
            }
            if (_party.Count > 6)
            {
                Choice("이전", () => { _member = start > 0 ? start - 1 : _party.Count - 1; _options = null; Draw(); },.035f,.79f,.135f,.85f);
                Choice("다음", () => { _member = (start + 6) % _party.Count; _options = null; Draw(); },.152f,.79f,.26f,.85f);
            }
            if (_options != null) { DrawOptions(); return; }
            var step = Plan.Step;
            Label(Hero.UnitName + "    " + Hero.ClassSummary + (string.IsNullOrEmpty(Hero.FeatSummary) ? "" : "    /    " + Hero.FeatSummary),
                .306f,.143f,.95f,.214f,24,true);
            for (int i=0;i<3;i++)
            {
                var school = Unit.Schools[i];
                float x = .306f + i*.22f;
                Choice(school + "   " + Hero.SchoolLevel(school) + " → " + (Hero.SchoolLevel(school)+1), () =>
                {
                    if (step.school == school) return;
                    _plans[Hero] = Hero.PlanClass(new ClassStep { school = school });
                    Draw();
                },x,.229f,x+.204f,.31f,step.school==school);
            }
            string role = step.branch ?? Hero.Branch(step.school);
            Label(Growth(step.school, role, Plan.Level),.31f,.331f,.95f,.429f,20);
            var fields = new List<(string label, Action choose)>();
            if (Plan.Level == 3)
            {
                var branches = Unit.Branches(step.school);
                fields.Add(("전직    " + role, () => Options("계열 선택", branches, branches.Select(BranchSummary).ToArray(), Array.IndexOf(branches, role),
                    n => _plans[Hero] = Hero.PlanClass(new ClassStep { school = step.school, branch = branches[n] }))));
            }
            var learned = new List<(string name, string description)>();
            for (int i=0;i<step.skills.Count;i++)
            {
                int at = i;
                var choices = Plan.SkillOptions[i];
                var skill = Unit.ClassSkill(step.skills[i]);
                if (choices.Length == 1) { learned.Add((skill.name, skill.description)); continue; }
                fields.Add(("기술    " + skill.name, () => SelectSkill(choices, step.skills[at], id =>
                {
                    step.skills[at] = id;
                    _plans[Hero] = Hero.PlanClass(step);
                })));
            }
            for (int i=0;i<step.extraCharges.Count;i++)
            {
                int at = i;
                fields.Add(("단기 +1    " + Unit.ClassSkill(step.extraCharges[i]).name, () => SelectSkill(Plan.ChargeOptions[at], step.extraCharges[at], id =>
                {
                    step.extraCharges[at] = id;
                    _plans[Hero] = Hero.PlanClass(step);
                })));
            }
            if (Plan.FeatOptions != null)
                fields.Add(("재주    " + step.feat, () => Options("재주 선택",Plan.FeatOptions,Plan.FeatOptions.Select(FeatSummary).ToArray(), Array.IndexOf(Plan.FeatOptions, step.feat),
                    n => { step.feat = Plan.FeatOptions[n]; _plans[Hero] = Hero.PlanClass(step); })));
            for (int i=0;i<fields.Count;i++)
            {
                float x = .306f + i%2*.33f, y = .455f + i/2*.102f;
                Choice(fields[i].label + "     〉", fields[i].choose, x,y,x+.315f,y+.083f);
            }
            float top = .46f + (fields.Count+1)/2*.102f;
            if (learned.Count > 0 && top + .058f * (learned.Count+1) <= .855f)
            {
                Label("자동 습득",.31f,top,.95f,top+.059f,18,true);
                float height = Mathf.Min(.079f, (.855f-top-.059f)/learned.Count);
                for (int i=0;i<learned.Count;i++)
                {
                    float y = top + .059f + i*height;
                    Label(learned[i].name,.31f,y,.445f,y+height,18,true);
                    Label(learned[i].description,.45f,y,.95f,y+height,17);
                }
            }
            else
            {
                string learn = learned.Count > 0 ? "자동 습득    " + string.Join("  ·  ", learned.Select(s => s.name)) : "현재 선택은 확정 전까지 변경할 수 있습니다.";
                Label(learn,.31f,.76f,.95f,.85f,19,true);
            }
            Choice("전체 추천으로 초기화", () => { foreach (var u in _party) _plans[u] = u.PlanClass(); Draw(); },
                .035f,.885f,.265f,.958f,false,17);
            Label("모든 동료의 선택을 함께 적용합니다.",.31f,.887f,.70f,.955f,18);
            Choice("성장 확정",Finish,.733f,.876f,.955f,.963f,true,22);
        }

        private void SelectSkill(int[] ids, int current, Action<int> select)
        {
            var skills = ids.Select(Unit.ClassSkill).ToArray();
            Options("기술 선택", skills.Select(a=>a.name).ToArray(),skills.Select(SkillSummary).ToArray(), Array.IndexOf(ids, current), n=>select(ids[n]));
        }

        // 습득 전에는 현재 보유량 대신 한 번 쓸 때의 비용과 휴식당 기본 횟수를 비교한다.
        private string SkillSummary(CommandActionData skill)
        {
            string cost = skill.cost switch
            {
                CommandCost.SpellSlot => $"슬롯 {skill.amount}칸",
                CommandCost.ShortRest => $"짧은 휴식당 {skill.charges}회",
                CommandCost.LongRest => $"긴 휴식당 {skill.charges}회",
                CommandCost.Free when skill.code is >= 32001 and <= 32009 => "소마법",
                _ => null
            };
            string description = ArcaneCommands.Description(skill, Plan.Step.branch ?? Hero.ArcaneBranch, Plan.Level);
            return cost == null ? description : $"{cost}  ·  {description}";
        }

        private void Options(string header, string[] options, string[] details, int selected, Action<int> select)
        {
            _selectedOption = selected;
            _page = 0; _heading = header; _options = options; _details = details; _select = select;
            Draw();
        }

        private void DrawOptions()
        {
            int pages = (_options.Length + 4) / 5;
            string current = _selectedOption >= 0 ? $"     ·     현재 선택   {_options[_selectedOption]}" : "";
            Label($"{_heading}     {_page + 1} / {pages}{current}",.306f,.143f,.95f,.211f,24,true);
            for (int i = _page * 5; i < Mathf.Min(_page * 5 + 5, _options.Length); i++)
            {
                int at = i;
                float y = .235f + (i % 5) * .12f;
                Choice(_options[i], () => { _select(at); _options = null; Draw(); },.305f,y,.49f,y+.09f, i == _selectedOption);
                Label(_details[i], .51f,y-.008f,.955f,y+.102f,17);
            }
            if (pages > 1)
            {
                Choice("이전",() => { _page = (_page+pages-1)%pages; Draw(); },.306f,.875f,.43f,.955f);
                Choice("다음",() => { _page = (_page+1)%pages; Draw(); },.442f,.875f,.566f,.955f);
            }
            Choice("돌아가기",() => { _options = null; Draw(); },.75f,.875f,.95f,.955f);
        }

        private static string BranchSummary(string branch) => branch switch
        {
            "스카우트" => "기습과 연타, 행동 폭증으로 물리 공격 기회를 늘립니다.",
            "나이트" => "기존 원소 부착에 반응하는 원소 강타와 강타 횟수를 얻습니다.",
            "가디언" => "도발과 엄호로 아군을 보호하거나 격노로 반격합니다.",
            "아크메이지" => "자기 원소의 4·5등급 주문을 각각 두 가지 중에서 고릅니다. 슬롯이 가장 많습니다.",
            "배틀메이지" => "모든 원소와 지원 주문을 2등급까지 익히고 무기와 연계합니다.",
            "프리스트" => "아군의 차례를 앞당기거나 다음 초월기를 강화하고, 집중으로 동료를 보호합니다.",
            "팔라딘" => "방어력 비례 보호막과 치유, 정화로 전열을 유지합니다.",
            "드루이드" => "본인의 고유 변신·소환을 강화합니다. 해당 고유기가 없으면 전용 기술을 쓸 수 없습니다.",
            "워락" => "저주와 피해 약화로 적을 무력화합니다.",
            _ => ""
        };

        private static string FeatSummary(string feat) => feat switch
        {
            "정밀 공격" => "치명타 확률 +6%p. 18% 이상이면 공용·단일 마셜 공격 피해 +12%",
            "속공" => "속도 +5%. 속도 120 이상이면 자기 차례 첫 공격 피해 +18%",
            "결정타" => "치명타 피해 +10%p. 75% 이상이면 마셜 강타 피해 +18%",
            "원소 숙련" => "특수공격력 +8%. 치명타 확률 18% 이상이면 원소반응 피해 +16%",
            "강인한 몸" => "최대 체력 +8%. 기초값의 120% 이상이면 받는 치유 +15%",
            "철벽" => "방어력 +8%. 기초값의 120% 이상이면 보호막 부여량 +15%",
            "주문 집중" => "특수공격력 +8%. 최대 슬롯 5 이상이면 아케인 슬롯 주문 피해 +12%",
            _ => "속도 +5%. 속도 108 이상이면 치유·보호막 +10%"
        };

        private static string Growth(string school, string branch, int level)
        {
            string common = school switch
            {
                "마셜" => new[] { "파이터 기본기", "강타 +1회 · 상흔 추격", "재주 선택", "자기 차례 행동 +1회", "치명타 확률 +8%p",
                    "재주 선택", "치명타 피해 +16%p", "자기 차례 행동 +1회" }[level-1],
                "아케인" => "주문 습득   ·   최대 슬롯 " + ArcaneCommands.SlotsAt(branch, level),
                _ => new[] { "공통 기술 두 가지", "단기 기술 +1회", "재주와 공통 기술", "치유·보호막 +10%", "공통 기술 추가",
                    "재주 선택", "단기 기술 +1회", "치유·보호막 총 +20%" }[level-1]
            };
            if (branch == null) return common;
            string bonus = level is 3 or 5 ? (level == 3 ? "II 승급" : "III 강화") : branch switch
            {
                "스카우트" => level == 6 ? "치명타 피해 +16%p" : level == 7 ? "속도 +6%" : "공격력 +12%",
                "나이트" => "강타 +1회",
                "가디언" => level switch {4=>"최대 체력 +12%",6=>"방어력 +15%",7=>"받는 피해 −30%",_=>"특수방어력 +15%"},
                "팔라딘" => level switch {4=>"최대 체력 +12%, 방어력 +10%",6=>"수호 맹세 강화",7=>"전열 방어·특방 +15%",_=>"저체력 치유·정화 강화"},
                "워락" => level switch {4=>"특공 +12%",6=>"낙인 +1회",7=>"약화 +1턴",_=>"파멸의 장막 강화"},
                "드루이드" => level switch {4=>"변신·소환 받는 피해 −15%",6=>"호응 +1회",7=>"공명 +1행동",_=>"변신·소환 피해 +35%"},
                "아크메이지" => level switch {4=>"자기 원소 주문 피해 +10%",6=>"특공 +10%",7=>"4등급 주문",_=>"5등급 주문, 자기 원소 피해 +20%"},
                "프리스트" => level switch {4=>"단일 강화 +1턴",6=>"속도 +6%",7=>"집중 강화 +1턴",_=>"4등급 강화"},
                _ => level switch {4=>"공격 후 주문 강화",6=>"공격·특공 +8%",7=>"마력 코팅 강화",_=>"무기·주문 연계 강화"}
            };
            return common + "     /     " + branch + "    " + bonus;
        }
    }
}
