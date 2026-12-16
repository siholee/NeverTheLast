using System;
using System.Collections;
using System.Collections.Generic;
using BaseClasses;
using Codes.Base;
using Combat;
using Effects.Base;
using Effects.Buffs;
using Entities;
using Managers;

namespace Codes.Command
{
    public sealed class CommandMoonPact : BaseUltimateCode
    {
        private readonly CommandActionData _data;
        private readonly List<Unit> _targets = new();
        private Action<EventContext> _normal, _cleanup;
        private int _remaining;
        private string Key => "command.moon.pact." + Caster.GetEntityId();
        public CommandMoonPact(UltimateCodeContext context) : base(context)
        { _data = CommandSkillCatalog.Find(31045, "Ultimate"); CodeName = _data.name; }
        public override int BaseShieldAmount => UnityEngine.Mathf.RoundToInt(Caster.DefCurr * _data.shieldRatio);
        public override bool HasValidTarget() => CommandParts.Allies(Caster).Count > 0;
        protected override bool RequiresCompletionEvidence => true;
        protected override IEnumerator Perform()
        {
            yield return DirectAttack.HitOne("tsukuyomi.ultimate", Caster, Caster, () =>
            {
                if (!DirectAttack.CasterCanContinue(Caster, true)) return;
                // 이전 계약을 먼저 걷어 자기 버프가 다음 시전의 기초 특공으로 들어가지 않게 한다.
                Clear();
                float power = Caster.StatValue(BaseEnums.StatType.SpecialAttack) * _data.casterSpecialAttackBonus;
                int shield = BaseShieldAmount;
                foreach (var ally in CommandParts.Allies(Caster))
                {
                    ally.AddShield(shield, Caster);
                    ally.AddStatus(BuffStatus.Create(_data.code, Key, CodeName, Caster, ally,
                        new PactPower(power), duration: 0, isBeneficial: true));
                    _targets.Add(ally);
                    MarkEffectApplied();
                }
                _remaining = _data.duration;
                _normal = _ => { if (--_remaining <= 0) Clear(); };
                _cleanup = _ => Clear();
                Caster.AddListener(BaseEnums.UnitEventType.OnNormalActionResolved, _normal);
                Caster.AddListener(BaseEnums.UnitEventType.OnDeath, _cleanup);
                Caster.AddListener(BaseEnums.UnitEventType.OnRoundEnd, _cleanup);
                AudioManager.PlayAction(Caster, SfxActionSlot.Ultimate, SfxCuePhase.Resolve, CodeName);
            });
        }
        protected override void OnStoppedExternally() => Clear();
        private void Clear()
        {
            if (_normal != null) Caster?.RemoveListener(BaseEnums.UnitEventType.OnNormalActionResolved, _normal);
            if (_cleanup != null)
            {
                Caster?.RemoveListener(BaseEnums.UnitEventType.OnDeath, _cleanup);
                Caster?.RemoveListener(BaseEnums.UnitEventType.OnRoundEnd, _cleanup);
            }
            foreach (var target in _targets) if (target != null) target.RemoveStatusByKey(Key);
            _targets.Clear(); _normal = _cleanup = null;
        }
        private sealed class PactPower : BaseEffect
        {
            private readonly float _amount;
            public PactPower(float amount) : base(0) => _amount = amount;
            public override bool IsBeneficial => true;
            public override float StatFlatModifier(Unit unit, BaseEnums.StatType stat) =>
                Caster != null && Caster.isActive && Caster.IsOnField && stat == BaseEnums.StatType.SpecialAttack ? _amount : 0;
        }
    }
}
