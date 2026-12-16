using System;
using BaseClasses;
using Codes.Base;
using Effects.Base;
using Effects.Buffs;
using Entities;

namespace Codes.Passive.Reward
{
    /// <summary>
    /// 빌드 씨앗 사다리 중 스탯 · 피해 태그로 표현되지 않는 항목(Detail_17 §2.3).
    /// 수치는 `20_codes.yaml`의 <c>ladderEffect</c> · <c>ladderValue</c>가 원본이다.
    /// </summary>
    public sealed class RewardLadderCode : RewardPassiveCode, IRewardAuraSource
    {
        private const string SummonFamily = "summon_damage";

        private readonly string _effect;
        private readonly float _ratio;

        public RewardLadderCode(PassiveCodeContext context, int rewardId) : base(context, rewardId)
        {
            _effect = Entry?.ladderEffect ?? "";
            _ratio = (Entry?.ladderValue ?? 0f) / 100f;
        }

        public string AuraFamily => _effect == "SummonDamage" ? SummonFamily : "";
        public float AuraValue => IsActive && _effect == "SummonDamage" ? _ratio : 0f;

        protected override void OnCast()
        {
            switch (_effect)
            {
                case "InitialMana":
                    Caster.GrantInitialMana(UltimateManaRewardCode.Initial, UnityEngine.Mathf.RoundToInt(Entry.ladderValue));
                    break;
                case "ManaEfficiency":
                    AddStatus(Caster, new ManaEfficiencyEffect(1f + _ratio));
                    break;
                case "OutgoingHealing":
                    AddStatus(Caster, new OutgoingHealingEffect(1f + _ratio));
                    break;
                case "OutgoingShield":
                    AddStatus(Caster, new OutgoingShieldEffect(1f + _ratio));
                    break;
                case "DotDamage":
                    AddStatus(Caster, new ConditionalOutgoingDamageMultiplierEffect(
                        damage => damage?.IsDamageOverTime == true, 1f + _ratio));
                    break;
                case "SpecialDamage":
                    Unit owner = Caster;
                    AddStatus(owner, new ConditionalOutgoingDamageMultiplierEffect(
                        damage => SpecialElementRewardCode.IsSpecialHit(owner, damage), 1f + _ratio));
                    break;
                case "SummonDamage":
                    foreach (Unit ally in FieldAllies())
                        AddStatus(ally, new SummonAuraEffect(), key: RewardAura.KeyOf(SummonFamily),
                            category: BaseEnums.StatusCategory.Neutral);
                    break;
            }
        }

        private sealed class OutgoingHealingEffect : BaseEffect
        {
            private readonly float _multiplier;
            public OutgoingHealingEffect(float multiplier) : base(0) => _multiplier = multiplier;
            public override bool IsBeneficial => true;
            public override float OutgoingHealingMultiplierModifier(Unit source, Unit target)
                => source == Target ? _multiplier : 1f;
        }

        private sealed class OutgoingShieldEffect : BaseEffect
        {
            private readonly float _multiplier;
            public OutgoingShieldEffect(float multiplier) : base(0) => _multiplier = multiplier;
            public override bool IsBeneficial => true;
            public override float OutgoingShieldMultiplierModifier(Unit source, Unit target)
                => source == Target ? _multiplier : 1f;
        }

        /// <summary>619 · 721과 같은 계열이라 값은 질의마다 최고값으로 다시 구한다.</summary>
        private sealed class SummonAuraEffect : BaseEffect
        {
            public SummonAuraEffect() : base(0) { }

            public override float OutgoingDamageModifier(Unit attacker, Unit target, DamageContext context)
            {
                if (attacker != Target) return 1f;
                float value = RewardAura.Best(Target, SummonFamily);
                if (value <= 0f) return 1f;
                bool summon = attacker.IsSummon || attacker.CountsAsSummon ||
                              (context != null && context.HasTag(DamageTag.SummonAttack));
                return summon ? 1f + value : 1f;
            }
        }
    }
}
