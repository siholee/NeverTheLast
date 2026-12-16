using System.Linq;
using Entities;

namespace Managers
{
    public static class CommandBattle
    {
        // 테스트 세션은 사용자 자동 설정을 읽거나 쓰지 않는다.
        public static bool ForceAutomatic { get; set; }
        public static bool Automatic
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (Core.DebugMode.SuiteRunning) return true;
#endif
                return ForceAutomatic || Core.SettingsManager.Instance?.AutoBattle == true;
            }
        }
    }

    public partial class ActionScheduler
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // 명령 대기 자체를 검증하는 단일 시나리오의 격리된 수동 입력 구간에서만 사용한다.
        internal bool DebugManualCommandInput;
#endif
        private bool AutomaticCommands
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (DebugManualCommandInput) return false;
#endif
                return CommandBattle.Automatic;
            }
        }
        public bool UsesAutomaticCommands => AutomaticCommands;
        public int CommandChoicesRemaining { get; private set; }
        public int CommandChoicesTotal { get; private set; }
        public bool ActionSurgeUsed => _actionSurgeUsed;
        public bool IsSurgeAction(Unit owner) => _actionSurgeUsed && owner == TurnOwner &&
            owner.ClassCommandIndex >= owner.ActionsPerTurn;
        private Unit _ultimateSupportOwner, _ultimateSupportTarget;
        private bool _actionSurgeUsed;
        public bool CanActivateActionSurge(Unit owner) => owner == TurnOwner && owner == CommandOwner &&
            IsWaitingForCommand && CommandChoicesRemaining == CommandChoicesTotal && !_actionSurgeUsed;
        private void BeginCommandTurn()
        {
            CommandChoicesTotal = CommandChoicesRemaining = TurnOwner.ActionsPerTurn;
            _actionSurgeUsed = false;
            _ultimateSupportOwner = _ultimateSupportTarget = null;
        }
        private void FinishCommandNormal(Unit owner)
        {
            if (_ultimateSupportOwner == owner) _ultimateSupportOwner = _ultimateSupportTarget = null;
            if (owner.HasClasses) owner.ClassCommandIndex = CommandChoicesTotal - CommandChoicesRemaining;
            owner.EndCommandAction();
            if (!owner.IsEnemy && !owner.IsSummon && owner == TurnOwner && CommandChoicesRemaining > 0 && owner.IsOnField &&
                !owner.isControlled && !owner.IsNormalAttackBlocked) CommandOwner = owner;
        }
        private Unit _commandOwner;
        public Unit CommandOwner
        {
            get => _commandOwner;
            private set { if (_commandOwner == value) return; _commandOwner = value; _forecastValid = false; }
        }
        public bool IsWaitingForCommand => CommandOwner != null && _acting == null && _previewing == null;
        private void ClearCommandWait() => CommandOwner = null;
        private bool TickCommandWait()
        {
            if (CommandOwner == null) return false;
            var owner = CommandOwner;
            if (owner != TurnOwner || !owner.IsOnField || owner.isControlled || owner.IsNormalAttackBlocked)
            { ClearCommandWait(); return false; }
            if (AutomaticCommands)
            {
                var action = owner.PickAutoCommand();
                if (action != null) SubmitCommand(action, owner.PickAutoCommandTarget(action));
                else ClearCommandWait(); // 적/대상이 없거나 제어로 막힌 턴을 닫는다.
            }
            return CommandOwner != null || _queue.Count > 0;
        }
        public bool SubmitCommand(CommandActionData action, Unit target)
        {
            var owner = CommandOwner;
            if (!IsWaitingForCommand || owner == null || !owner.CommandActions.Contains(action) ||
                !owner.CanUseCommand(action, out _)) return false;
            if (action.target == CommandTarget.Self && target != null && target != owner) return false;
            if (action.target is CommandTarget.EnemySingle or CommandTarget.EnemyUpTo or CommandTarget.AllySingle &&
                !owner.CommandCandidates(action).Contains(target)) return false;
            if (action.actionSurge)
            {
                if (!owner.SpendActionSurge(action)) return false;
                _actionSurgeUsed = true;
                CommandChoicesRemaining = ++CommandChoicesTotal;
                _forecastValid = false;
                return true;
            }
            if (action.code == 31003)
            {
                if (_actionSurgeUsed || CommandChoicesRemaining != CommandChoicesTotal) return false;
                ClearCommandWait();
                CommandChoicesRemaining = 0;
                Combat.ActionDot.OnActionStarted(owner, ActionKind.Normal);
                if (owner.isActive)
                {
                    Codes.Command.MartialCommands.Prepare(owner);
                    Combat.ActionDot.OnNormalResolved(owner);
                }
                _forecastValid = false;
                return true;
            }
            bool queued = Enqueue(owner, ActionKind.Normal, "main", action.name ?? owner.ActiveNormalCode.AnnouncementName,
                () => { if (owner.ExecuteCommand(action, target)) CommandChoicesRemaining--; },
                () => owner.CanUseCommand(action, out _) &&
                    (action.target is not (CommandTarget.EnemySingle or CommandTarget.EnemyUpTo or CommandTarget.AllySingle) ||
                     owner.CommandCandidates(action).Contains(target)),
                () => { if (_ultimateSupportOwner == owner) _ultimateSupportOwner = _ultimateSupportTarget = null; if (owner.IsOnField && !owner.isControlled && TurnOwner == owner) CommandOwner = owner; },
                () => owner.PrepareCommandAction(action));
            if (queued)
            {
                if (action.preferReadyElementalAttacker) { _ultimateSupportOwner = owner; _ultimateSupportTarget = target; }
                ClearCommandWait();
            }
            return queued;
        }
        private bool WaitingForUltimateSupport(Unit unit)
        {
            if (AutomaticCommands && _ultimateSupportTarget == unit && _ultimateSupportOwner != null &&
                _ultimateSupportOwner.isActive && _ultimateSupportOwner.IsOnField &&
                (_queue.Any(e => e.Unit == _ultimateSupportOwner && e.Kind == ActionKind.Normal) ||
                 _acting == _ultimateSupportOwner && _actingRootKind == ActionKind.Normal)) return true;
            if (!AutomaticCommands || !IsWaitingForCommand || CommandOwner == unit) return false;
            var action = CommandOwner.PickAutoCommand();
            return action?.preferReadyElementalAttacker == true && CommandOwner.PickAutoCommandTarget(action) == unit;
        }
        public bool RequestUltimate(Unit unit, Unit target = null)
        {
            if (unit == null || unit.IsEnemy || unit.IsSummon || !unit.IsOnField || unit.isControlled ||
                unit.ActiveUltimateCode == null || !unit.CanCastUltimateCode() ||
                !unit.ActiveUltimateCode.HasValidTarget() || HasUltimateReserved(unit) ||
                _previewing?.Unit == unit && _previewing.Kind == ActionKind.Ultimate ||
                _acting == unit && _actingRootKind == ActionKind.Ultimate) return false;
            var data = unit.CommandUltimate;
            bool needsTarget = data.target is CommandTarget.EnemySingle or CommandTarget.EnemyUpTo or CommandTarget.AllySingle;
            if (needsTarget && !unit.CommandCandidates(data).Contains(target)) return false;
            return Enqueue(unit, ActionKind.Ultimate, "ult", unit.ActiveUltimateCode.CodeName,
                () => { unit.SetManualUltimateTarget(target); unit.CastUltimateCode(); },
                () => unit.CanCastUltimateCode() && unit.ActiveUltimateCode.HasValidTarget() &&
                    (!needsTarget || unit.CommandCandidates(data).Contains(target)));
        }
    }
}
