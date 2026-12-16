using BaseClasses;
using Codes.Base;

namespace Codes.Passive.Reward
{
    /// <summary>
    /// 보상 코드 ID(500~999) → 클래스. 데이터 구동 코드(<see cref="RewardStatCode"/>)는 표만 보고 만들고,
    /// 기믹이 있는 코드는 여기 스위치에 한 줄씩 잇는다. 구현이 없으면 null — 보상 풀이 후보에서 뺀다.
    /// </summary>
    public static class RewardCodeFactory
    {
        public static PassiveCode Create(int codeId, PassiveCodeContext context)
        {
            CodeCatalog.Entry entry = RewardCodeCatalog.Find(codeId);
            if (entry == null) return null;
            // 저장된 활성/보관 목록 전체가 무효화되지 않도록 폐기 ID는 무효과 자리로 복원한다.
            if (codeId == 513) return new RetiredRewardCode(context, codeId);
            // 재사용 ID도 사다리 데이터가 우선이다(664 · 839 포함).
            if (!string.IsNullOrEmpty(entry.ladderEffect)) return new RewardLadderCode(context, codeId);
            if (codeId is UltimateManaRewardCode.Overflow or UltimateManaRewardCode.Double)
                return new UltimateManaRewardCode(context, codeId);
            // 시간여행자938 · 이세계로의 여행939 · 메아리 환영940도 같은 전투 수명을 사용한다.
            if (System.Array.IndexOf(NewRewardCode.Ids, codeId) >= 0) return new NewRewardCode(context, codeId);
            if (System.Array.IndexOf(DebuffRewardCode.Ids, codeId) >= 0) return new DebuffRewardCode(context, codeId);
            if (System.Array.IndexOf(SpecialElementRewardCode.Ids, codeId) >= 0) return new SpecialElementRewardCode(context, codeId);
            if (System.Array.IndexOf(SingleAttackRewardCode.Ids, codeId) >= 0) return new SingleAttackRewardCode(context, codeId);
            if (System.Array.IndexOf(FollowUpRewardCode.Ids, codeId) >= 0) return new FollowUpRewardCode(context, codeId);
            if (System.Array.IndexOf(SummonIdeaRewardCode.Ids, codeId) >= 0) return new SummonIdeaRewardCode(context, codeId);
            if (System.Array.IndexOf(SecretSupportRewardCode.Ids, codeId) >= 0) return new SecretSupportRewardCode(context, codeId);
            if (TreasuryRewardCode.Supports(codeId)) return new TreasuryRewardCode(context, codeId);

            if(!string.IsNullOrEmpty(entry.capacitorStat)) return new CapacitorCode(context,codeId);

            PassiveCode special = CreateSpecific(codeId, context);
            if (special != null) return special;

            bool dataDriven = entry.flatStats != null || entry.percentStats != null ||
                              (entry.damageTag > 0 && entry.damageTagBonus > 0f);
            return dataDriven ? new RewardStatCode(context, codeId) : null;
        }

        /// <summary>구현된 보상 코드인가. 보상 풀 · 상점이 미구현 코드를 내밀지 않게 묻는다.</summary>
        public static bool IsImplemented(int codeId) => Create(codeId, new PassiveCodeContext()) != null;

        private static PassiveCode CreateSpecific(int codeId, PassiveCodeContext context)
            => RewardCodes.Create(codeId, context);

        private sealed class RetiredRewardCode : RewardPassiveCode
        {
            public RetiredRewardCode(PassiveCodeContext context, int id) : base(context, id) { }
            protected override void OnCast() { }
        }
    }
}
