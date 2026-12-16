using System.Collections.Generic;
using System.Linq;
using Effects.Buffs;

namespace Entities
{
    public partial class Unit
    {
        private sealed class ShieldContribution { public int Remaining; }
        private readonly Dictionary<string, ShieldContribution> _timedShields = new();
        // 수명 있는 보호막도 생성/흡수는 공통 AddShield/RemoveShield를 통한다.
        public void RefreshTimedShield(string key, string name, int amount, int turns, Unit source)
        {
            RemoveStatusByKey(key);
            int before = ShieldCurr;
            AddShield(amount, source);
            var contribution = new ShieldContribution { Remaining = ShieldCurr - before };
            _timedShields[key] = contribution;
            var status = BuffStatus.Create(139081, key, name, source, this, new LifetimeMarkerEffect(() =>
            {
                if (!_timedShields.TryGetValue(key, out var current) || current != contribution) return;
                _timedShields.Remove(key);
                // 다른 출처 보호막의 잔량은 건드리지 않는다.
                int remaining = contribution.Remaining;
                contribution.Remaining = 0;
                RemoveShieldContribution(remaining);
            }), turns, isBeneficial: true);
            AddStatus(status);
        }
        private void ConsumeTimedShieldContributions(int amount)
        {
            foreach (var contribution in _timedShields.Values.ToList())
            {
                int consumed = UnityEngine.Mathf.Min(amount, contribution.Remaining);
                contribution.Remaining -= consumed; amount -= consumed;
                if (amount <= 0) break;
            }
        }
        private void RemoveShieldContribution(int amount)
        {
            ShieldCurr = UnityEngine.Mathf.Max(0, ShieldCurr - UnityEngine.Mathf.Max(0, amount));
            if (ShieldCurr == 0) ShieldMax = 0;
            AnyShieldChanged?.Invoke(this); RefreshView();
        }
    }
}
