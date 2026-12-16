using BaseClasses;
using Effects.Base;
using Entities;

namespace Effects.Neutral
{
    /// <summary>
    /// 도발 효과
    /// 우선도를 증가시켜 적의 공격을 끌어당깁니다.
    /// </summary>
    public class TauntEffect : BaseEffect
    {
        public TauntEffect(int effectId, float coefficient = 1f) : base(effectId, coefficient)
        {
            EffectName = "도발";
            EffectDescription = $"우선도를 {coefficient} 증가시킵니다.";
            Category = BaseEnums.EffectCategory.Neutral;
        }
        
        public override int TargetPriorityAdditiveModifier(Unit unit) => unit == Target ? (int)Coefficient : 0;
    }
}
