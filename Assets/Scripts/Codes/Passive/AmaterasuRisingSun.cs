using System;
using BaseClasses;
using Codes.Base;
using Effects.Base;
using Effects.Buffs;
using Entities;

namespace Codes.Passive
{
    /// <summary>얼음·풀 재료가 있는 적에게 일반공격을 강화한다.</summary>
    public sealed class AmaterasuRisingSun : UniquePassiveCode
    {
        public const string AuraKey = "amaterasu_solar_aim";
        public const float NormalBonus = .30f;
        private bool _working;
        private Action<EventContext> _cleanup;

        public AmaterasuRisingSun(PassiveCodeContext context) : base(context) => CodeName = "태양의 조준";

        public override void CastCode()
        {
            if (_working || Caster == null) return;
            _working = true;
            _cleanup = _ => StopCode();
            Caster.AddListener(BaseEnums.UnitEventType.OnDeath, _cleanup);
            Caster.AddListener(BaseEnums.UnitEventType.OnRoundEnd, _cleanup);
            Caster.AddStatus(BuffStatus.Create(70240, AuraKey, CodeName, Caster, Caster,
                new SolarAim(), category: BaseEnums.StatusCategory.Neutral,
                description: "얼음·풀 원소를 가진 적에게 일반공격 피해 +30%."));
        }

        public override void StopCode()
        {
            if (!_working) return;
            _working = false;
            Caster?.RemoveListener(BaseEnums.UnitEventType.OnDeath, _cleanup);
            Caster?.RemoveListener(BaseEnums.UnitEventType.OnRoundEnd, _cleanup);
            Caster?.RemoveStatusByKey(AuraKey);
            Caster?.RemoveStatusByKey(Ultimate.AmaterasuDaybreak.BuffKey);
        }

        private sealed class SolarAim : BaseEffect
        {
            public SolarAim() : base(0) { }
            public override float OutgoingDamageModifier(Unit attacker, Unit target, DamageContext context)
                => attacker == Target && target != null && NapoleonOrders.IsNormalAttack(context) &&
                   (target.HasCombatElement(BaseEnums.UnitElement.Cryo) || target.HasCombatElement(BaseEnums.UnitElement.Dendro))
                    ? 1f + NormalBonus : 1f;
        }
    }
}