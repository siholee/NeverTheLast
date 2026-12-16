using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Combat;
using Entities;
using Managers;
using UnityEngine;
using Element = BaseClasses.BaseEnums.UnitElement;

namespace Codes.Command
{
    // 시전 비용과 습득 조건은 분리한다. 예를 들어 배틀메이지가 배운 가속도 프리스트의 가속과 같은 기술이다.
    public static partial class ArcaneCommands
    {
        public const int Recovery = 32000;
        public const int Overcharge = 32070;
        public const int Infusion = 32071;
        public const int Coating = 32072;
        public const int Spellblade = 32073;
        private const string Archmage = "아크메이지", Battlemage = "배틀메이지", Priest = "프리스트";
        private static readonly Element[] Schools =
        {
            Element.Pyro, Element.Hydro, Element.Dendro, Element.Anemo, Element.Electro,
            Element.Cryo, Element.Geo, Element.Void, Element.None
        };
        private static readonly Dictionary<int, CommandActionData> Spells = BuildCatalog();
        public static IEnumerable<CommandActionData> All => Spells.Values;
        internal static bool IsPriestSpell(int id) => id is >= 32081 and <= 32097;
        internal static bool IsConcentration(int id)
            => id is 32012 or 32028 or 32049 or 32069 or >= 32089 and <= 32094 or 32096 or 32097 or 32115;
        private static int FocusTurns(CommandActionData action, string branch, int level)
            => action.duration + (branch == Priest && level >= 7 && IsPriestSpell(action.code) && IsConcentration(action.code) ? 1 : 0);
        internal static string Description(CommandActionData action, string branch, int level)
        {
            int turns = FocusTurns(action, branch, level);
            return turns == action.duration ? action.description :
                action.description.Replace($"집중 {action.duration}턴", $"집중 {turns}턴");
        }
        internal static bool IsLearnable(int id)
            => id != Recovery && id is not (>= 32101 and <= 32107) && Spells.ContainsKey(id);
        public static CommandActionData Find(int code) => Spells.TryGetValue(code, out var data) ? data : null;
        public static NormalCode Create(Unit caster, CommandActionData action)
            => new ArcaneSpell(new NormalCodeContext { Caster = caster }, action);

        private static readonly int[] ArchSlots = { 0, 2, 3, 5, 6, 8, 9, 10, 12 };
        private static readonly int[] BattleSlots = { 0, 2, 3, 3, 4, 4, 5, 5, 6 };
        private static readonly int[] PriestSlots = { 0, 2, 3, 4, 5, 6, 7, 8, 9 };
        private static readonly int[] StandardCount = { 0, 4, 6, 8, 9, 11, 12, 13, 14 };
        private static readonly int[] BattleCount = { 0, 4, 6, 9, 11, 14, 16, 18, 20 };

        public static int Slots(Unit caster) => SlotsAt(caster.ArcaneBranch, caster.ArcaneLevel);

        internal static int SlotsAt(string branch, int level)
        {
            var table = branch switch
            {
                Archmage => ArchSlots, Battlemage => BattleSlots, _ => PriestSlots
            };
            return table[Mathf.Clamp(level, 0, table.Length - 1)];
        }

        private static int HeroId(Unit caster) => caster.ID > 0 ? caster.ID : caster.LastActiveId;
        public static int StartingCantrip(Unit caster) => HeroId(caster) switch
        {
            44 => 32001, 4 => 32003, 64 => 32004, 168 or 166 or 45 => 32005,
            1 or 101 => 32007, 164 or 167 => 32009, _ => 0
        };

        // 코드당 한 번만 학습하며 고유 소마법·자원 회복·원소 부여의 선택 원소는 주문 수에서 제외한다.
        public static IEnumerable<CommandActionData> Choices(Unit caster, int level, IReadOnlyList<int> known)
        {
            if (caster == null || level is < 1 or > 8) return Enumerable.Empty<CommandActionData>();
            string branch = caster.ArcaneBranch;
            var learned = new HashSet<int>(known ?? System.Array.Empty<int>());
            int basic = StartingCantrip(caster);
            learned.RemoveWhere(code => code == basic || !IsLearnable(code));
            var counts = branch == Battlemage ? BattleCount : StandardCount;
            int index = learned.Count - counts[level - 1];
            if (index < 0 || learned.Count >= counts[level]) return Enumerable.Empty<CommandActionData>();
            var school = DirectAttack.InnateElement(caster);

            bool Eligible(CommandActionData d)
            {
                int id = d.code;
                if (id == basic || learned.Contains(id)) return false;
                if (level <= 2)
                    return index < (level == 1 ? 2 : 1) ? id is >= 32001 and <= 32009 : id is >= 32011 and <= 32015;
                if (branch == Priest)
                {
                    if (!IsPriestSpell(id)) return false;
                    if (level == 8) return d.amount == 4;
                    if (level == 5 && index == 0) return d.amount == 3;
                    return d.amount <= (level >= 5 ? 3 : 2);
                }
                if (branch == Battlemage)
                {
                    if (level == 3 && index == 0) return id == Infusion;
                    if (level == 5 && index == 0) return id == Spellblade;
                    return id is >= 32001 and <= 32036 or >= 32081 and <= 32088 or Coating;
                }
                if (branch != Archmage) return false;
                if (level == 5 && index == 1) return id == Overcharge;
                if (id is not (>= 32021 and <= 32069 or >= 32111 and <= 32124)) return false;
                bool own = school == d.element && school != Element.None;
                if (level == 3 && index == 0) return own && d.amount == 2;
                if (level is 5 or 7 or 8) return own && d.amount == (level == 5 ? 3 : level - 3);
                return (own || d.element == Element.None) && d.amount <= (level == 6 ? 3 : 2);
            }

            var preferred = Preferred(HeroId(caster), level, branch);
            return All.Where(Eligible).OrderBy(d =>
            {
                int position = System.Array.IndexOf(preferred, d.code);
                return position < 0 ? int.MaxValue : position;
            }).ThenBy(d => d.code);
        }

        public static int[] Recommended(Unit caster, int level, IReadOnlyList<int> known)
        {
            var learned = new List<int>(known ?? System.Array.Empty<int>());
            int start = learned.Count;
            while (Choices(caster, level, learned).FirstOrDefault() is { } next) learned.Add(next.code);
            return learned.Skip(start).ToArray();
        }

        public static IEnumerable<CommandActionData> InfusionVariants(Unit caster, IReadOnlyList<int> known)
        {
            if (caster.ArcaneLevel < 5 || caster.ArcaneBranch != Battlemage) yield break;
            var own = DirectAttack.InnateElement(caster);
            for (int code = 32001; code <= 32007; code++)
                if (Find(code).element != own && (code == StartingCantrip(caster) || known.Contains(code)))
                    yield return Find(code + 100);
        }

        private static int[] Preferred(int unitId, int level, string branch)
        {
            if (level == 1) return unitId switch
            {
                44 => new[] { 32009, 32004, 32012, 32013 },
                168 => new[] { 32002, 32006, 32013, 32011 },
                101 => new[] { 32002, 32008, 32011, 32013 },
                166 => new[] { 32002, 32006, 32012, 32013 },
                164 => new[] { 32003, 32002, 32011, 32012 },
                100 => new[] { 32007, 32004, 32011, 32013 },
                _ => new[] { 32002, 32005, 32011, 32013 }
            };
            if (level == 2) return unitId switch
            {
                101 => new[] { 32006, 32015 },
                166 => new[] { 32004, 32011 },
                _ => new[] { 32001, 32012 }
            };
            if (branch == Priest) return level switch
            {
                3 when unitId == 25 => new[] { 32088, 32086 },
                3 => new[] { 32085, 32086 }, 4 => new[] { 32083 },
                5 => new[] { 32091, 32089 }, 6 => new[] { 32092 },
                7 => new[] { 32090 }, _ => new[] { 32093 }
            };
            if (branch == Battlemage) return level switch
            {
                3 when unitId == 167 => new[] { 32026, 32085 },
                3 when unitId == 168 => new[] { 32028, 32086 },
                3 => new[] { 32023, 32085 }, 4 => new[] { 32027, 32086 },
                5 => new[] { 32021, Coating }, 6 => new[] { 32028, 32088 },
                7 => new[] { 32033, 32030 }, _ => new[] { 32025, 32087 }
            };
            return level switch
            {
                3 => new[] { 32023, 32027, 32028, 32022, 32035 },
                5 => new[] { 32046, 32041, 32049, 32053 },
                6 when unitId == 44 => new[] { 32069 },
                6 => new[] { 32045, 32042, 32050, 32054 },
                _ => System.Array.Empty<int>()
            };
        }

        public static int RecoverableSlots(Unit caster)
            => caster.UltimateResourceType == BaseEnums.UltimateResourceType.Mana
                ? Mathf.Min(2, Mathf.Min(caster.SpellSlotsMax - caster.SpellSlotsRemaining, caster.ManaCurr / 20))
                : 0;

        public static bool CanUse(Unit caster, CommandActionData action, out string reason)
        {
            reason = "";
            if (action.code == Recovery && RecoverableSlots(caster) <= 0)
                reason = caster.SpellSlotsRemaining >= caster.SpellSlotsMax ? "주문 슬롯 가득 참" : "마나 20 필요";
            else if (action.code == Overcharge && !caster.CommandActions.Any(a => CanOvercharge(caster, a)
                         && a.amount <= caster.SpellSlotsRemaining - action.amount && caster.CommandCandidates(a).Count > 0))
                reason = "과충전 후 쓸 수 있는 자기 원소 주문 없음";
            return reason.Length == 0;
        }

        internal static bool CanOvercharge(Unit caster, CommandActionData action)
            => action.code is (>= 32021 and <= 32068 or >= 32111 and <= 32124) && action.ratio > 0 && action.amount >= 2 &&
               action.element != Element.None && action.element == DirectAttack.InnateElement(caster);

        public static bool AcceptTarget(Unit caster, CommandActionData action, Unit target)
            => action.code switch
            {
                Recovery => target == caster,
                32028 => target.HasAttachedElement(Element.Electro),
                32090 => target.currentCell != null && GridManager.Instance != null &&
                         target.currentCell.xPos == GridManager.Instance.GetFrontColumn(caster.IsEnemy),
                32095 => target != caster && target.TakesScheduledTurns && GameManager.Instance?.ActionScheduler?.ActionProgress(target) < 1f,
                32096 => !target.IsSummon && target.ActiveUltimateCode?.AttackForm > 0,
                _ => true
            };

        private static Dictionary<int, CommandActionData> BuildCatalog()
        {
            var table = new Dictionary<int, CommandActionData>();
            CommandActionData Spell(int code, string name, int grade, string text, CommandTarget target,
                Element school = Element.None, float ratio = 0, int hits = 1, float chance = .75f)
            {
                var action = new CommandActionData
                {
                    code = code, name = name, description = text, target = target, element = school,
                    cost = grade > 0 ? CommandCost.SpellSlot : CommandCost.Free, amount = grade,
                    hits = hits, stat = BaseEnums.StatType.SpecialAttack, specialDamage = ratio > 0,
                    ratio = ratio, elementChance = school == Element.None || ratio <= 0 ? 0 : chance
                };
                table.Add(code, action);
                return action;
            }
            const CommandTarget one = CommandTarget.EnemySingle, all = CommandTarget.EnemyAll,
                ally = CommandTarget.AllySingle, team = CommandTarget.AllyAll, self = CommandTarget.Self;
            Spell(Recovery, "비전 회복", 0, "자신의 마나를 한 칸당 20씩 써서 빈 주문 슬롯을 최대 2칸 회복합니다.", self).cost = CommandCost.Mana;
            string[] names = { "화염살", "물방울 탄환", "자연의 화살", "바람 칼날", "전자포", "서리 광선", "땅 고르기", "공허 광선", "냉혹한 손길" };
            for (int i = 0; i < names.Length; i++)
                Spell(32001 + i, names[i], 0, i == 8
                    ? "특공 80% 피해. 대상의 해로운 상태 하나당 직접 피해가 12%씩 최대 60% 증가합니다."
                    : "특공 80% 피해. 낮은 확률로 원소를 부착합니다.", one, Schools[i], .8f, chance: .25f);
            table[32009].debuffDamageBonus = .12f;
            table[32009].debuffDamageCap = 5;
            Spell(32011, "마법 화살", 1, "적 한 명에게 특공 40% 피해를 3회 줍니다.", one, ratio: .4f, hits: 3);
            Spell(32012, "쇠약의 저주", 1, "특공 140% 피해. 집중 2턴 동안 가하는 피해 20% 감소를 시도합니다.", one, ratio: 1.4f);
            var arrow = Spell(32013, "약화 화살", 1, "특공 120% 피해. 2턴간 방어력과 특공을 20%씩 낮춥니다.", one, ratio: 1.2f);
            arrow.defenseReduction = arrow.specialAttackReduction = .2f;
            Spell(32014, "비전 화살", 1, "특공 135% 피해. 대상의 특방을 25% 무시합니다.", one, ratio: 1.35f);
            Spell(32015, "충격파", 1, "같은 열에 특공 75% 피해. 한 명만 맞으면 120%입니다.", one, ratio: .75f);

            Spell(32021, "작열 광선", 2, "특공 60% 피해 3회. 낮은 확률로 불을 한 번 부착합니다.", one, Element.Pyro, .6f, 3, .25f);
            Spell(32022, "불씨", 2, "특공 145% 피해. 해로운 상태가 있으면 195%입니다.", one, Element.Pyro, 1.45f);
            Spell(32023, "물대포", 2, "특공 165% 피해. 2턴간 공격력을 15% 낮춥니다.", one, Element.Hydro, 1.65f);
            Spell(32024, "물결", 2, "같은 열에 특공 110% 피해. 한 명만 맞으면 180%입니다.", one, Element.Hydro, 1.1f);
            Spell(32025, "가시 덩굴", 2, "특공 150% 피해. 2턴간 속도를 15% 낮춥니다.", one, Element.Dendro, 1.5f);
            Spell(32026, "꽃가루", 2, "전체 특공 95% 피해. 맹독 상태라면 145%입니다.", all, Element.Dendro, .95f);
            Spell(32027, "전격", 2, "특공 90% 피해를 2회 줍니다.", one, Element.Electro, .9f, 2);
            Spell(32028, "천벌", 2, "번개가 부착된 적 전체에 특공 120% 피해. 집중 2턴간 적중한 적마다 번개 아군 공격력 +8%, 최대 40%.",
                all, Element.Electro, 1.2f, chance: 0).attachedElectroOnly = true;
            Spell(32029, "얼음창", 2, "특공 170% 피해. 속도가 감소한 적에게는 220%입니다.", one, Element.Cryo, 1.7f);
            Spell(32030, "서릿바람", 2, "같은 열에 특공 105% 피해. 2턴간 속도를 15% 낮춥니다.", one, Element.Cryo, 1.05f);
            Spell(32031, "회오리", 2, "특공 155% 피해. 같은 열의 다른 적 한 명에게 70% 피해.", one, Element.Anemo, 1.55f);
            Spell(32032, "맞바람", 2, "특공 150% 피해. 시전자보다 빠른 적에게는 210%입니다.", one, Element.Anemo, 1.5f);
            Spell(32033, "바위창", 2, "특공 170% 피해. 대상의 특방을 30% 무시합니다.", one, Element.Geo, 1.7f);
            Spell(32034, "균열", 2, "같은 열에 특공 100% 피해. 2턴간 방어력을 15% 낮춥니다.", one, Element.Geo, 1f).defenseReduction = .15f;
            Spell(32035, "파동 방출", 2, "적 전체에 특공 130% 피해를 줍니다.", all, ratio: 1.3f);
            Spell(32036, "마력 분쇄", 2, "특공 160% 피해. 강인도를 추가로 10 삭감합니다.", one, ratio: 1.6f).toughnessReduction = 40;

            Spell(32041, "화염구", 3, "전체 특공 180% 피해. 낮은 확률로 불을 부착합니다.", all, Element.Pyro, 1.8f, chance: .25f);
            Spell(32042, "화염 기둥", 3, "특공 245% 피해. 해로운 상태가 있으면 300%입니다.", one, Element.Pyro, 2.45f);
            Spell(32043, "불비", 4, "적 전체에 특공 75% 피해를 3회 줍니다.", all, Element.Pyro, .75f, 3);
            Spell(32044, "태양 폭발", 5, "전체 특공 260% 피해. 주 대상에게 120% 추가 피해.", one, Element.Pyro, 2.6f);
            Spell(32045, "급류", 3, "특공 250% 피해. 같은 열의 다른 적에게 90% 피해.", one, Element.Hydro, 2.5f);
            Spell(32046, "파도", 3, "전체 특공 170% 피해. 2턴간 공격력을 15% 낮춥니다.", all, Element.Hydro, 1.7f);
            Spell(32047, "해일", 4, "전체 특공 220% 피해. 주 대상에게 70% 추가 피해.", one, Element.Hydro, 2.2f);
            Spell(32048, "대홍수", 5, "전체 특공 270% 피해. 한 명만 남으면 430%입니다.", all, Element.Hydro, 2.7f);
            Spell(32049, "독무", 3, "전체 특공 150% 피해. 풀 부착 없이 집중 2턴간 맹독을 시도합니다.", all, Element.Dendro, 1.5f, chance: 0);
            Spell(32050, "가시숲", 3, "전체 특공 165% 피해. 2턴간 속도를 15% 낮춥니다.", all, Element.Dendro, 1.65f);
            Spell(32051, "덩굴 감옥", 4, "특공 310% 피해. 지속피해 종류마다 25%p 증가, 최대 3종.", one, Element.Dendro, 3.1f);
            Spell(32052, "만개", 5, "전체 특공 250% 피해. 지속피해가 있는 적에게는 340%입니다.", all, Element.Dendro, 2.5f);
            Spell(32053, "연쇄 번개", 3, "서로 다른 적 최대 3명에게 특공 210% 피해를 줍니다.",
                CommandTarget.EnemyUpTo, Element.Electro, 2.1f).targetCount = 3;
            Spell(32054, "낙뢰", 3, "특공 85% 피해를 3회 줍니다.", one, Element.Electro, .85f, 3);
            Spell(32055, "뇌운", 4, "전체 특공 215% 피해. 이미 번개가 부착된 적에게는 270%입니다.", all, Element.Electro, 2.15f);
            Spell(32056, "뇌폭", 5, "주 대상에게 특공 100% 피해 4회, 나머지 적에게 150% 피해.", one, Element.Electro, 1f, 4);
            Spell(32057, "빙결 파편", 3, "특공 120% 피해 2회. 2턴간 속도를 20% 낮춥니다.", one, Element.Cryo, 1.2f, 2);
            Spell(32058, "눈보라", 3, "전체 특공 160% 피해. 2턴간 특방을 15% 낮춥니다.", all, Element.Cryo, 1.6f).specialDefenseReduction = .15f;
            Spell(32059, "고드름 스파이크", 4, "전체 특공 230% 피해. 낮은 확률로 얼음을 부착합니다.", all, Element.Cryo, 2.3f, chance: .25f);
            Spell(32060, "빙하 붕괴", 5, "전체 특공 255% 피해. 속도가 감소한 적에게는 350%입니다.", all, Element.Cryo, 2.55f);
            Spell(32061, "소용돌이", 3, "적 전체에 특공 175% 피해를 줍니다.", all, Element.Anemo, 1.75f);
            Spell(32062, "바람의 창", 3, "특공 250% 피해. 이번 전투에 행동한 적에게는 300%입니다.", one, Element.Anemo, 2.5f);
            Spell(32063, "폭풍의 눈", 4, "주 대상에게 특공 280% 피해, 나머지 적에게 150% 피해.", one, Element.Anemo, 2.8f);
            Spell(32064, "태풍의 눈", 5, "전체 특공 260% 피해. 원소가 부착된 적에게는 335%입니다.", all, Element.Anemo, 2.6f);
            Spell(32065, "낙석", 3, "특공 240% 피해. 강인도를 추가로 15 삭감합니다.", one, Element.Geo, 2.4f).toughnessReduction = 45;
            Spell(32066, "지진", 3, "전체 특공 165% 피해. 2턴간 방어력을 20% 낮춥니다.", all, Element.Geo, 1.65f).defenseReduction = .2f;
            Spell(32067, "암석 붕괴", 4, "특공 320% 피해. 대상의 특방을 40% 무시합니다.", one, Element.Geo, 3.2f);
            Spell(32068, "파괴의 파동", 5, "전체 특공 250% 피해. 강인도 30 삭감. 부착 없음.", all, Element.Geo, 2.5f, chance: 0).toughnessReduction = 30;
            Spell(32069, "쇠약 결계", 3, "집중 3턴 동안 적의 첫 일반행동 시작에 방어력 20% 감소를 1턴 부여합니다.", self).duration = 3;
            // 7·8레벨은 기존 추천을 먼저 보여 주고, 같은 원소·같은 등급에서 다른 전술을 선택할 수 있게 한다.
            Spell(32111, "화형", 4, "특공 275% 피해. 적의 해로운 상태 하나당 45%p씩 최대 135%p 증가합니다.", one, Element.Pyro, 2.75f);
            Spell(32112, "잿불 장막", 5, "같은 열에 특공 275% 피해. 불 부착 없이 화상 부여를 시도합니다. 대상의 일반행동 2회 동안 유지됩니다.", one, Element.Pyro, 2.75f, chance: 0);
            Spell(32113, "씻어 내는 파도", 4, "같은 열에 특공 205% 피해. 적마다 이로운 상태의 해제를 시도해 성공하면 해제 가능한 효과를 모두 지웁니다.", one, Element.Hydro, 2.05f).dispel = true;
            Spell(32114, "푸른 해류", 5, "같은 열에 특공 270% 피해. 적중한 적마다 자신 외 아군의 행동을 10%씩 최대 30% 앞당깁니다.", one, Element.Hydro, 2.7f);
            Spell(32115, "뿌리 그물", 4, "같은 열에 특공 190% 피해. 풀 부착 없이 집중 2턴간 받는 지속피해를 50% 늘립니다.", one, Element.Dendro, 1.9f, chance: 0);
            Spell(32116, "숲의 수확", 5, "특공 290% 피해. 풀 부착 없이 대상의 지속피해를 각각 한 번 즉시 발동합니다. 기간은 유지됩니다.", one, Element.Dendro, 2.9f, chance: 0);
            Spell(32117, "유도 전류", 4, "최대 3명에게 특공 185% 피해. 이미 감전된 적에게는 265% 피해를 주고 2턴간 특방을 25% 낮춥니다.",
                CommandTarget.EnemyUpTo, Element.Electro, 1.85f).targetCount = 3;
            Spell(32118, "뇌전 도약", 5, "주 대상에게 특공 350% 피해. 번개가 부착됐거나 감전된 다른 적에게도 315% 피해를 줍니다.", one, Element.Electro, 3.5f);
            Spell(32119, "서리 쐐기", 4, "특공 245% 피해. 감속된 적에게는 350%입니다. 적의 다음 행동을 35% 늦추려 시도합니다.", one, Element.Cryo, 2.45f);
            Spell(32120, "겨울 감옥", 5, "특공 350% 피해. 행동불능인 적에게는 525%입니다. 2턴간 공격과 특공을 25%씩 낮춥니다.", one, Element.Cryo, 3.5f).specialAttackReduction = .25f;
            Spell(32121, "역풍 장벽", 4, "전체 특공 150% 피해. 행동 게이지가 절반 이상인 적에게는 235% 피해를 주고 행동을 25% 늦추려 시도합니다.", all, Element.Anemo, 1.5f);
            Spell(32122, "돌풍 회랑", 5, "주 대상에게 특공 365% 피해. 다른 열의 같은 위치에 있는 적에게도 365% 피해를 줍니다. 한 명만 맞으면 440%입니다.", one, Element.Anemo, 3.65f);
            Spell(32123, "함몰", 4, "같은 열에 특공 200% 피해. 바위 부착 없이 강인도를 50 삭감합니다.", one, Element.Geo, 2f, chance: 0).toughnessReduction = 50;
            Spell(32124, "파성추", 5, "보호막을 관통하는 특공 375% 피해. 보호막이 있는 적에게는 500%입니다.", one, Element.Geo, 3.75f);
            Spell(Overcharge, "과충전", 2, "다음 자기 차례 종료까지 다음 자기 원소 2등급 이상 공격 주문 한 번의 직접 피해가 60% 증가합니다.", self);
            Spell(Infusion, "원소 부여", 1, "자신의 고유 원소를 무기에 부여합니다. 이후 자기 차례 3회 동안 유지됩니다.", self);
            string[] elements = { "불", "물", "풀", "바람", "번개", "얼음", "바위" };
            for (int i = 0; i < elements.Length; i++)
                Spell(32101 + i, "원소 부여 · " + elements[i], 1, "무기에 " + elements[i] + " 원소를 부여합니다. 이후 자기 차례 3회 동안 유지됩니다.", self, Schools[i]);
            Spell(Coating, "마력 코팅", 1, "다음 공용 공격 2회에 특공 60% 피해를 더합니다. 배틀메이지 7부터 80%.", self);
            Spell(Spellblade, "마력 가르기", 2, "공격력 80% 피해와 특공 100% 피해를 차례로 줍니다.", one, ratio: 1, hits: 2);

            Spell(32081, "전투 지휘", 1, "아군 한 명의 공격력이 20% 증가합니다.", ally);
            Spell(32082, "마력 집중", 1, "아군 한 명의 특공이 20% 증가합니다.", ally);
            Spell(32083, "마력 망토", 1, "아군 한 명의 특방이 30% 증가합니다.", ally);
            Spell(32084, "강철 의지", 1, "아군 한 명의 방어력이 30% 증가합니다.", ally);
            Spell(32085, "가속", 2, "자신 이외의 아군 한 명의 속도가 25% 증가합니다.", ally).excludeCaster = true;
            Spell(32086, "정조준", 2, "아군 한 명의 치명타 확률이 15%p 증가합니다.", ally);
            Spell(32087, "원소 조율", 2, "아군 한 명의 원소반응 피해가 25% 증가합니다.", ally);
            Spell(32088, "공성 지휘", 2, "아군 한 명의 강인도 삭감량이 25% 증가합니다.", ally);
            Spell(32089, "돌 피부", 3, "집중 2턴간 아군 한 명이 받는 피해를 40% 줄입니다.", ally);
            Spell(32090, "전열 강화", 3, "집중 3턴간 아군 전열의 방어력과 특방이 25% 증가합니다.", team).duration = 3;
            Spell(32091, "승전의 노래", 3, "집중 3턴간 아군 전체의 공격력과 특공이 15% 증가합니다.", team).duration = 3;
            Spell(32092, "약점 간파", 3, "집중 3턴간 아군 전체의 치명타 피해가 30%p 증가합니다.", team).duration = 3;
            Spell(32093, "총공세", 4, "집중 3턴간 아군 전체의 직접 피해가 25%, 속도가 10% 증가합니다.", team).duration = 3;
            Spell(32094, "철통 방어", 4, "집중 3턴간 아군 전체가 받는 피해를 25% 줄이고 특방이 15% 증가합니다.", team).duration = 3;
            var signal = Spell(32095, "돌격 신호", 2, "자신 외 아군 한 명의 다음 행동을 50% 앞당깁니다.", ally);
            signal.advance = .5f;
            signal.excludeCaster = true;
            Spell(32096, "초월의 서약", 3, "집중 2턴 동안 아군 한 명의 다음 공격 초월기 한 번의 직접 피해가 65% 증가합니다.", ally);
            Spell(32097, "구원의 종", 4, "집중 3턴 동안 아군 각자가 처음 받는 적 행동 한 번의 직접 피해를 70% 줄입니다.", team).duration = 3;
            return table;
        }
    }
}
