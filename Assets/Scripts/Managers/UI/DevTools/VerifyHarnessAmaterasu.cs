#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using BaseClasses;
using Codes.Ultimate;
using Core;
using Entities;
using Managers.Stage;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private IEnumerator ScenarioAmaterasuCore(VerifyScenarioRequest config)
        {
            yield return ScenarioSolarSupportCore(config);
        }

        private IEnumerator ScenarioAmaterasuCombat(VerifyScenarioRequest config)
        {
            _yvFailures.Clear();
            yield return BuildFreshRun("party5_solar_rework");
            yield return PrepareStage(config, Stage(config, 25), false, false, false, 4);
            int normalHits = 0, enhancedActions = 0;
            void Hit(DamageResolvedContext hit)
            {
                if (hit.Attacker?.ID == 40 && hit.DamageContext.HasTag(DamageTag.NormalAttack)) normalHits++;
            }
            void Started(Unit actor, ActionScheduler.ActionKind kind, string label)
            {
                if (actor?.ID == 40 && kind == ActionScheduler.ActionKind.Normal && actor.HasStatusKey(AmaterasuDaybreak.BuffKey))
                    enhancedActions++;
            }
            Unit.AnyDamageDealt += Hit;
            ActionScheduler.AnyActionStarted += Started;
            try
            {
                DebugMode.SuiteRunning = false;
                GameManager.Instance.StartRound();
                yield return WaitForState(BaseEnums.GameState.RoundEnd, 120);
                BaiumCheck("태양 편성 실제 전투 종료", true, GameManager.Instance.gameState == BaseEnums.GameState.RoundEnd);
                BaiumCheck("태양 편성 일반공격 연사", true, normalHits >= 3);
                RecordMechanic("태양 편성 강화 일반행동 수", "자연 전투 관측", enhancedActions.ToString(), true);
            }
            finally { Unit.AnyDamageDealt -= Hit; ActionScheduler.AnyActionStarted -= Started; }
            OsFinish(true);
        }
    }
}
#endif