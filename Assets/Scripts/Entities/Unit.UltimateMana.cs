using System.Collections.Generic;
using System.Linq;
using BaseClasses;
using Codes.Base;
using Codes.Passive.Reward;
using Combat;
using Managers;
using UnityEngine;

namespace Entities
{
    public partial class Unit
    {
        private readonly HashSet<int> _initialManaSources = new();
        private int _storedUltimateMana, _originalUltimateCount, _pendingUltimateCopies, _pendingUltimateEchoes;
        private bool _isUltimateEcho;
        public float UltimateReplayPower => _isUltimateEcho &&
            GameManager.Instance?.ActionScheduler?.ExecutingUnit == this &&
            GameManager.Instance.ActionScheduler.ActingKind == ActionScheduler.ActionKind.Ultimate ? NewRewardCode.EchoPower : 1f;
        public string UltimateReplayName => _pendingUltimateCopies > 0 ? "더블 캐스팅" : "메아리 환영";
        private bool _ultimateCommitted, _ultimateNotified;
        public int StoredUltimateMana => _storedUltimateMana;
        public int OriginalUltimateCount => _originalUltimateCount;
        public bool IsUltimateReplay { get; private set; }
        public bool HasPendingUltimateCopy => _pendingUltimateCopies > 0 || _pendingUltimateEchoes > 0;
        private bool HasManaReward(int id) => ActivePassiveCodesResolved().OfType<UltimateManaRewardCode>().Any(x => x.Id == id);

        internal int OwnNormalActionMana => IsEnemy ? EnemyManaPerNormalAction : ManaPerNormalAction;

        internal bool IsResolvingScheduledNormalAction
        {
            get
            {
                var scheduler = GameManager.Instance?.ActionScheduler;
                return scheduler?.ExecutingUnit == this && scheduler.ActingKind == ActionScheduler.ActionKind.Normal;
            }
        }

        private void RecoverNormalActionMana()
        {
            if (!IsOnField || IsSummon || !IsResolvingScheduledNormalAction) return;

            if (ExecutingCommand?.cost == CommandCost.Mana || ExecutingCommand?.code is 31002 or 31003 or 32000) return;
            RecoverMana(Mathf.RoundToInt(OwnNormalActionMana * Codes.Command.CommandFleetTrait.AttackManaMultiplier(this)));
            if (IsEnemy || GridManager.Instance == null) return;

            var element = DirectAttack.InnateElement(this);
            var allies = GridManager.Instance.heroList
                .Where(unit => unit != null && unit != this && !unit.IsEnemy && !unit.IsSummon && unit.IsOnField)
                .ToList();
            foreach (Unit ally in allies)
            {
                if (!ally.IsOnField) continue;
                bool sameElement = element != BaseEnums.UnitElement.None && DirectAttack.InnateElement(ally) == element;
                // 충전받는 유닛의 효율만 적용한다. 행동 중인 유닛 전용 보상은 전파하지 않는다.
                ally.RecoverMana(sameElement ? ManaPerSameElementAllyAction : ManaPerOtherAllyAction,
                    includeActionBonus: false);
            }
        }

        public void GrantInitialMana(int sourceId, int amount)
        {
            if (UltimateResourceType != BaseEnums.UltimateResourceType.Mana || !IsOnField || !_initialManaSources.Add(sourceId)) return;
            AddUltimateResource(amount);
        }

        private void ResetBattleUltimateState()
        {
            _initialManaSources.Clear();
            _storedUltimateMana = _originalUltimateCount = _pendingUltimateCopies = _pendingUltimateEchoes = 0;
            _isUltimateEcho = false;
            IsUltimateReplay = _ultimateCommitted = _ultimateNotified = false;
        }

        public void ClearManaRewardState(int id)
        {
            if (id == UltimateManaRewardCode.Overflow) _storedUltimateMana = 0;
            if (id == UltimateManaRewardCode.Double) { _pendingUltimateCopies = 0; _originalUltimateCount = 0; }
            if (id == NewRewardCode.Echo) _pendingUltimateEchoes = 0;
            RefreshView();
        }

        internal void DiscardUnavailableUltimateReplay()
        {
            if (HasPendingUltimateCopy && (UltimateCode == null || !UltimateCode.HasValidTarget()))
                _pendingUltimateCopies = _pendingUltimateEchoes = 0;
        }

        public void CastUltimateReplay()
        {
            if (!HasPendingUltimateCopy || !isActive || !IsOnField || isControlled || isCasting || UltimateCode == null) return;
            if (!UltimateCode.HasValidTarget())
            {
                _pendingUltimateCopies = _pendingUltimateEchoes = 0;
                return;
            }
            bool echo = _pendingUltimateCopies == 0;
            if (echo) _pendingUltimateEchoes--; else _pendingUltimateCopies--;
            BeginUltimateCast(true, echo);
        }

        private void BeginUltimateCast(bool replay, bool echo = false)
        {
            IsUltimateReplay = replay;
            _isUltimateEcho = echo;
            _ultimateCommitted = _ultimateNotified = false;
            bool deferred = UltimateCode.DefersActivationUntilImpact;
            if (!deferred) ConsumeUltimateActivationResource();
            UltimateCode.CastCode();
            if (!deferred) NotifyUltimateActivation();
        }

        /// <summary>완료/취소 모두 자원 이동을 한 번만 처리한다. 무료 복제는 소비·저장분 이동·자기 카운트가 없다.</summary>
        internal void FinishUltimateAction()
        {
            if (!IsUltimateReplay && _ultimateCommitted && isActive && IsOnField)
            {
                int stored = _storedUltimateMana;
                _storedUltimateMana = 0;
                if (stored > 0) AddUltimateResource(stored);
            }
            if (!isActive || !IsOnField || isControlled || (UltimateCode is BaseUltimateCode body && !body.CompletedNormally))
                _pendingUltimateCopies = _pendingUltimateEchoes = 0;
            IsUltimateReplay = _ultimateCommitted = _isUltimateEcho = false;
        }
    }
}
