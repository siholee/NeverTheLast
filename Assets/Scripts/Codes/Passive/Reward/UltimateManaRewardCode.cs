using BaseClasses;
namespace Codes.Passive.Reward
{
    /// <summary>궁극의 초월·더블 캐스팅. 초기 마나 사다리는 RewardLadderCode가 부여한다.</summary>
    public sealed class UltimateManaRewardCode : RewardPassiveCode
    {
        public const int Initial = 514, Overflow = 772, Double = 919;
        public int Id { get; }
        public UltimateManaRewardCode(PassiveCodeContext context, int id) : base(context, id) => Id = id;
        protected override void OnCast() { }
        protected override void OnStop() => Caster?.ClearManaRewardState(Id);
    }
}
