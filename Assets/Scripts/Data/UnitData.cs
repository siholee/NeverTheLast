using System;
using System.Collections.Generic;

namespace Managers
{
    /// <summary>
    /// 아군 유닛 정의(<c>10_units.yaml</c>). 스탯 · 코드 · 초상화는 <see cref="CombatantData"/>에 있다.
    /// </summary>
    [Serializable]
    public class UnitData : CombatantData
    {
        /// <summary>캐릭터 선택 화면의 한 줄 소개. "뭐 하는 캐릭터인가"만 적는다.</summary>
        public string tagline;
        public string baseClass;
        public string recommendedBranch;
        public bool rangedWeapon;
        public List<int> initialCommands;
        public List<int> divinePriority;
        public List<CommandActionData> actions;
        public List<CommandAutoRule> autoRules;
        public CommandActionData ultimateAction;
        public List<int> skillIds;
        public int ultimateSkillId;
        public int spellSlotsMax;
        public int shortRestSlotRecovery = 1;
        /// <summary>해금 창에서 쓰는 캐릭터별 인사.</summary>
        public string unlockQuote;
        public Dictionary<string,string> unlockSummaries;
        /// <summary>신규 편성과 영입에 노출하는가. 기존 런 복원은 유닛 정의를 그대로 사용한다.</summary>
        public bool enabled = true;
        /// <summary>적에게 주는 피해의 고유 배율. 소유한 소환수의 피해도 포함한다.</summary>
        public float damageOutputMultiplier = 1f;
        /// <summary>개전 시 같은 편 필드에 특수행동 묶음을 열 수 있는 유닛이 없을 때의 추가 피해 배율.</summary>
        public float damageWithoutGateMultiplier = 1f;
        /// <summary>
        /// 플레이어에게 전투 성향을 설명하는 UI 태그(예: Swift, Support, Shielding).
        /// 종족 · 진영 판정에 쓰는 tags와 섞지 않는다. 표시 이름은 <c>UnitTagCatalog</c>가 정한다.
        /// </summary>
        public List<string> archetypeTags;
        /// <summary>잔처럼 행동 전에 소모하는 반격 기회의 기초 최대치. 0이면 해당 자원을 만들지 않는다.</summary>
        public int counterUsesBase;
        /// <summary>
        /// Unlocked / Locked. 편성 자격의 단일 출처다. Unlocked는 처음부터 쓸 수 있고, Locked는 계정 해금
        /// (영입 사건 등)이 있어야 쓴다. 메인 · 서포트 구분은 없다 — 해금된 캐릭터는 누구나 무한 모드에 선다.
        /// </summary>
        public string characterType;
        /// <summary>
        /// 아직 못 얻은 동안 선택 화면에 띄울 해금 조건 한 줄. 비어 있으면 잠금 표시를 하지 않는다.
        /// </summary>
        public string unlockCondition;
        /// <summary>준비 상점의 영입 기본가. 0이면 진열하지 않는다.</summary>
        public int shopRecruitPrice;
    }

    [Serializable]
    public class UnitDataList
    {
        public List<UnitData> units;
    }
}
