#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Codes.Base;
using Core;
using Effects.Vfx;
using Entities;
using Managers.UI.Core;
using Managers.UI.HUD;
using Managers.Stage;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private IEnumerator ScenarioStageContactApproach(VerifyScenarioRequest config)
        {
            if (VisualModeState.Current != VisualMode.Stage)
            { FailCurrent("stage_contact_approach는 Stage로 실행한다."); yield break; }
            _yvFailures.Clear();
            bool gameEnabled = true;
            yield return YvPrepareScene(config, value => gameEnabled = value);
            ConfigureStageHudEnemies(config);
            foreach (Unit unit in AliveAllies().Concat(AliveEnemies())) YvBoostEnemy(unit);
            yield return GridManager.Instance.WaitForFieldLayoutSettled();
            Unit actor = AliveAllies().First();
            Unit target = AliveEnemies().First();
            var view = CardMotion.ViewOf(actor);
            var victim = CardMotion.ViewOf(target);
            var game = GameManager.Instance;
            float previousSpeed = Time.timeScale;
            float previousDisplayedSpeed = BattleHud.CurrentSpeedMultiplier;
            float previousCaptureDelta = Time.captureDeltaTime;
            bool previousAllyInvincible = DebugMode.AllyInvincible;
            bool previousEnemyInvincible = DebugMode.EnemyInvincible;
            DebugMode.AllyInvincible = DebugMode.EnemyInvincible = false;
            try
            {
                if (config.trigger == "root_photos")
                {
                    DebugMode.SetTimeScale(1f);
                    Time.captureDeltaTime = 0f;
                    Unit marksman = AliveEnemies().Single(unit => unit.ID == 11102);
                    var marksmanView = CardMotion.ViewOf(marksman);
                    Vector3 marksmanHome = marksmanView.transform.position;
                    Vector3 marksmanLogicalHome = marksman.transform.position;
                    int rangedHits = 0;
                    bool impactPending = false, impactCaptured = false;
                    bool rangedContact = false;
                    float rangedMovement = 0f, rangedLogicalMovement = 0f;
                    void ObserveRanged(Unit recipient, BaseClasses.DamageContext context)
                    {
                        if (context.Attacker != marksman || context.CodeType != BaseClasses.BaseEnums.CodeType.Normal ||
                            context.HasTag(BaseClasses.DamageTag.PassiveAttack) || context.HasTag(BaseClasses.DamageTag.BonusDamage)) return;
                        rangedHits++;
                        impactPending = true;
                    }
                    Unit.AnyDamageIncoming += ObserveRanged;
                    try
                    {
                        marksman.ActiveNormalCode.CastCode();
                        float deadline = Time.realtimeSinceStartup + 12f;
                        do
                        {
                            yield return EndOfFrame;
                            rangedMovement = Mathf.Max(rangedMovement, Vector3.Distance(marksmanHome, marksmanView.transform.position));
                            rangedLogicalMovement = Mathf.Max(rangedLogicalMovement, Vector3.Distance(marksmanLogicalHome, marksman.transform.position));
                            rangedContact |= marksmanView.IsContactMotion;
                            if (impactPending && !impactCaptured)
                            {
                                Capture("root_marksman_impact_11102_1");
                                impactCaptured = true;
                            }
                        } while (marksman.isCasting && Time.realtimeSinceStartup < deadline);
                    }
                    finally { Unit.AnyDamageIncoming -= ObserveRanged; }
                    var marksmanKit = Codes.Restored.RestoredEnemyKit.Find(marksman);
                    int expectedHits = Mathf.Max(1, marksmanKit.normalTargets);
                    // 기존 발사 반동은 표시 루트를 움직인다. 접촉 접근 여부와 논리 위치·최종 복원을 별도로 확인한다.
                    float rangedReturnError = Vector3.Distance(marksmanHome, marksmanView.transform.position);
                    YvCheck("사수 대조 촬영", "기존 일반 타수·종료·접촉 접근 없음·논리 위치/복귀 오차 ≤0.001·임팩트 촬영",
                        rangedHits + "/" + expectedHits + "/recoil=" + rangedMovement + "/logical=" + rangedLogicalMovement +
                        "/return=" + rangedReturnError + "/contact=" + rangedContact,
                        rangedHits == expectedHits && !marksman.isCasting && !rangedContact &&
                        rangedLogicalMovement <= .001f && rangedReturnError <= .001f && impactCaptured);

                    Unit prism = AliveEnemies().Single(unit => unit.ID == 11062);
                    var prismRig = CardMotion.ViewOf(prism).StageProxy.Frames;
                    prism.TakeDamage(new BaseClasses.DamageContext(actor, prism.HpMax * 10,
                        BaseClasses.BaseEnums.CodeType.Normal, new List<int> { BaseClasses.DamageTag.TrueDamage }, false));
                    yield return EndOfFrame;
                    Capture("root_prism_down_11062_1");
                    YvCheck("프리즘 DOWN 촬영", "실제 치사 피해 뒤 DOWN·비활성",
                        prismRig.CurrentPose.ToString(), !prism.isActive && prismRig.CurrentPose == Entities.View.SdFrameRig.Pose.DOWN);
                    if (_yvFailures.Count > 0) throw new InvalidOperationException(string.Join(" / ", _yvFailures));
                    yield break;
                }

                bool contactProbe = config.trigger is "contact_r4_probe" or "contact_r4_probe_clean";
                // 매 프레임 PNG·UI rect 수집이 다음 프레임의 게임 시간을 늘린다.
                // 예산은 같은 Time.time/1.8초로 측정하고 촬영은 아래 실제 행동 검사와 복귀 스틸에서 수행한다.
                // 기존 촬영 부하의 대조 실험만 명시적으로 켠다.
                bool captureProbe = config.trigger == "contact_r4_probe";
                int contactSample = 0;
                RecordMechanic("contact_r4_environment", "열린 에디터·실제 프로젝트·실시간 게임 시계", Application.dataPath + "|" + Application.unityVersion, true);
                foreach (float speed in contactProbe ? new[] { 1f, 5f, 5f, 5f, 5f, 5f } : new[] { 1f, 5f })
                {
                    DebugMode.SetTimeScale(speed);
                    Time.captureDeltaTime = 0f;
                    Vector3 home = view.transform.position;
                    Vector3 destination = view.ContactDestination(new[] { target }, false);
                    int hits = 0;
                    float arrivalError = float.PositiveInfinity;
                    bool sameArrivalFrame = false;
                    float started = Time.time;
                    float realStarted = Time.realtimeSinceStartup;
                    int startFrame = Time.frameCount, gcStarted = GC.CollectionCount(0);
                    float maxFrame = 0f, captureMs = 0f, completed = 0f, realCompleted = 0f;
                    bool chargeDone = false;
                    IEnumerator ChargeWithCapture()
                    {
                        yield return CardMotion.Charge(actor, target, (point, direction) =>
                        {
                            hits++;
                            arrivalError = Vector3.Distance(view.transform.position, destination);
                            sameArrivalFrame = view.ContactArrivalFrame == Time.frameCount;
                        });
                        completed = Time.time - started;
                        realCompleted = Time.realtimeSinceStartup - realStarted;
                        chargeDone = true;
                    }
                    StartCoroutine(ChargeWithCapture());
                    float chargeDeadline = Time.realtimeSinceStartup + 5f;
                    do
                    {
                        yield return EndOfFrame;
                        maxFrame = Mathf.Max(maxFrame, Time.unscaledDeltaTime);
                        float beforeCapture = Time.realtimeSinceStartup;
                        if (captureProbe) Capture(hits == 0 ? "contact_approach_" + speed : "contact_impact_return_" + speed);
                        captureMs += (Time.realtimeSinceStartup - beforeCapture) * 1000f;
                    }
                    while (!chargeDone && Time.realtimeSinceStartup < chargeDeadline);
                    YvCheck("접촉 도착 " + speed, "임팩트와 같은 도착 프레임·목표 앞 오차 ≤0.02 world",
                        arrivalError.ToString("F5") + "/" + sameArrivalFrame, arrivalError <= .02f && sameArrivalFrame);
                    YvCheck("접촉 거리 " + speed, "대상 앞 0.1~1.3 몸높이", Vector3.Distance(view.transform.position + destination - home, victim.transform.position).ToString("F4"),
                        Vector3.Distance(destination, victim.transform.position) >= Entities.View.StageFigure.BaseWorldHeight * .1f &&
                        Vector3.Distance(destination, victim.transform.position) <= Entities.View.StageFigure.BaseWorldHeight * 1.3f);
                    YvCheck("복귀·콜백 " + speed, "원점 오차 ≤0.001·콜백 1·모션 해제", hits + "/" + view.ContactOffset,
                        chargeDone && hits == 1 && !view.IsContactMotion && Vector3.Distance(view.transform.position, home) <= .001f);
                    YvCheck("왕복 이동 예산 " + speed, "이동 합계 0.45~0.60초·연출 유한 종료", (Time.time - started).ToString("F4"),
                        Entities.View.UnitCardView.ContactApproachSeconds + Entities.View.UnitCardView.ContactReturnSeconds >= .45f &&
                        Entities.View.UnitCardView.ContactApproachSeconds + Entities.View.UnitCardView.ContactReturnSeconds <= .6f && Time.time - started < 1.8f);
                    RecordMechanic("contact_r4_sample_" + ++contactSample, "접촉 시계·촬영·프레임·GC 관측(예산 판정과 별도)",
                        $"speed={speed:R}; capture={captureProbe}; actor={actor.ID}; target={target.ID}; home={home:R}; destination={destination:R}; victim={victim.transform.position:R}; distance={Vector3.Distance(home,destination):R}; game={Time.time-started:R}; real={Time.realtimeSinceStartup-realStarted:R}; completedGame={completed:R}; completedReal={realCompleted:R}; frames={Time.frameCount-startFrame}; maxFrame={maxFrame:R}; gc0={GC.CollectionCount(0)-gcStarted}; captureMs={captureMs:R}", true);
                    yield return CaptureStill("contact_return_" + speed);
                    if (contactProbe) continue;

                    // 같은 일반행동을 실제 CastCode로 실행해 표현 계층 연결과 판정 횟수를 함께 확인한다.
                    foreach (Unit unit in AliveAllies().Concat(AliveEnemies()).ToList())
                    {
                        var kit = Codes.Restored.RestoredEnemyKit.Find(unit);
                        bool contact = unit.ID is 3 or 7 or 21 or 62 or 81 or 121 or 122 or 123 ||
                            kit?.contact == true && !Codes.Restored.RestoredEnemyKit.Support(kit.normalMode);
                        if (!contact || unit.ActiveNormalCode == null) continue;
                        var activeView = CardMotion.ViewOf(unit);
                        Vector3 activeHome = activeView.transform.position;
                        int actualHits = 0;
                        bool atContact = true;
                        Vector3? firstContact = null;
                        void Observe(Unit recipient, BaseClasses.DamageContext context)
                        {
                            if (context.Attacker != unit || context.CodeType != BaseClasses.BaseEnums.CodeType.Normal ||
                                context.HasTag(BaseClasses.DamageTag.PassiveAttack) || context.HasTag(BaseClasses.DamageTag.BonusDamage)) return;
                            actualHits++;
                            if (firstContact == null)
                                firstContact = activeView.ContactDestination(
                                    kit?.normalMode == "Area" ? AliveAllies() : new List<Unit> { recipient }, kit?.normalMode == "Area");
                            atContact &= activeView.IsContactMotion && Vector3.Distance(activeView.transform.position, firstContact.Value) < .15f;
                            if (actualHits == 1) atContact &= activeView.ContactArrivalFrame == Time.frameCount;
                            Capture("contact_actual_" + unit.ID + "_" + speed);
                        }
                        Unit.AnyDamageIncoming += Observe;
                        try
                        {
                            unit.ActiveNormalCode.CastCode();
                            float deadline = Time.realtimeSinceStartup + 12f;
                            do { yield return EndOfFrame; Capture("contact_action_" + unit.ID + "_" + speed); }
                            while (unit.isCasting && Time.realtimeSinceStartup < deadline);
                        }
                        finally { Unit.AnyDamageIncoming -= Observe; }
                        int expected = kit == null ? 1 : kit.normalMode == "Area" ? AliveAllies().Count : Mathf.Max(1, kit.normalTargets);
                        YvCheck("실제 일반 접촉 " + unit.ID + "/" + speed, "접점에서 기존 타수·완료 뒤 복귀",
                            actualHits + "/" + expected + "/" + atContact,
                            actualHits == expected && atContact && !unit.isCasting && !activeView.IsContactMotion &&
                            Vector3.Distance(activeView.transform.position, activeHome) <= .001f);
                    }

                    foreach (Unit unit in AliveEnemies().ToList())
                    {
                        var kit = Codes.Restored.RestoredEnemyKit.Find(unit);
                        if (kit == null || !kit.contact || Codes.Restored.RestoredEnemyKit.Support(kit.ultimateMode) ||
                            unit.VfxClass is "archer" or "mage" || unit.ActiveUltimateCode == null) continue;
                        var activeView = CardMotion.ViewOf(unit);
                        Vector3 activeHome = activeView.transform.position;
                        int actualHits = 0;
                        bool atContact = true;
                        Vector3? firstContact = null;
                        void Observe(Unit recipient, BaseClasses.DamageContext context)
                        {
                            if (context.Attacker != unit || context.CodeType != BaseClasses.BaseEnums.CodeType.Ultimate) return;
                            actualHits++;
                            if (firstContact == null)
                                firstContact = activeView.ContactDestination(
                                    kit.ultimateMode == "Area" ? AliveAllies() : new List<Unit> { recipient }, kit.ultimateMode == "Area");
                            atContact &= activeView.IsContactMotion && Vector3.Distance(activeView.transform.position, firstContact.Value) < .15f;
                            if (actualHits == 1) atContact &= activeView.ContactArrivalFrame == Time.frameCount;
                        }
                        Unit.AnyDamageIncoming += Observe;
                        try
                        {
                            unit.ActiveUltimateCode.CastCode();
                            float deadline = Time.realtimeSinceStartup + 12f;
                            do { yield return EndOfFrame; Capture("contact_ultimate_" + unit.ID + "_" + speed); }
                            while (unit.isCasting && Time.realtimeSinceStartup < deadline);
                        }
                        finally { Unit.AnyDamageIncoming -= Observe; }
                        int expected = kit.ultimateHits * (kit.ultimateMode == "Area" ? AliveAllies().Count : Mathf.Min(kit.ultimateTargets, AliveAllies().Count));
                        YvCheck("실제 초월 접촉 " + unit.ID + "/" + speed, "접점에서 기존 타수·전체 완료 뒤 복귀",
                            actualHits + "/" + expected + "/" + atContact,
                            actualHits == expected && atContact && !unit.isCasting && !activeView.IsContactMotion &&
                            Vector3.Distance(activeView.transform.position, activeHome) <= .001f);
                    }

                    // 다타 묶음은 같은 접점에서 끝나며 중첩 Charge가 별도 왕복을 열지 않는다.
                    hits = 0;
                    Vector3 firstHit = Vector3.zero;
                    bool stationary = true;
                    IEnumerator MultiHit()
                    {
                        for (int index = 0; index < 2; index++)
                        {
                            yield return CardMotion.Charge(actor, target, (point, direction) =>
                            {
                                if (hits == 0) firstHit = view.transform.position;
                                stationary &= Vector3.Distance(firstHit, view.transform.position) < .001f;
                                hits++;
                            });
                        }
                    }
                    yield return CardMotion.ContactSequence(actor, target, MultiHit());
                    YvCheck("다타 접점 " + speed, "콜백 2·동일 위치·최종 복귀", hits + "/" + stationary,
                        hits == 2 && stationary && view.ContactOffset.sqrMagnitude < .000001f);

                    // 실제 일반행동 입구. 원거리의 몸체 반동과 루트 이동을 구분한다.
                    var ranged = AliveAllies().FirstOrDefault(unit => unit.ID == 1);
                    YvCheck("원거리 검사 편성", "세이(ID 1) 포함", ranged?.UnitName ?? "없음", ranged != null);
                    if (ranged != null)
                    {
                        var rangedView = CardMotion.ViewOf(ranged);
                        Vector3 rangedHome = rangedView.transform.position;
                        float maxMovement = 0f;
                        ranged.ActiveNormalCode.CastCode();
                        float deadline = Time.realtimeSinceStartup + 12f;
                        do
                        {
                            maxMovement = Mathf.Max(maxMovement, Vector3.Distance(rangedHome, rangedView.transform.position));
                            yield return EndOfFrame;
                            Capture("contact_ranged_" + speed);
                        } while (ranged.isCasting && Time.realtimeSinceStartup < deadline);
                        YvCheck("원거리 불이동 " + speed, "종료·루트 오차 ≤0.001", maxMovement.ToString("F6"),
                            !ranged.isCasting && maxMovement <= .001f);
                    }

                    foreach (string boundary in new[] { "control", "cancel", "round", "disable", "target_death", "caster_death" })
                    {
                        actor.isCasting = true;
                        bool done = false;
                        int callbackCount = 0;
                        IEnumerator Interrupted()
                        {
                            yield return CardMotion.Charge(actor, target, (point, direction) => callbackCount++);
                            done = true;
                        }
                        Coroutine running = StartCoroutine(Interrupted());
                        yield return new WaitForSeconds(.10f);
                        if (boundary == "control") actor.isControlled = true;
                        if (boundary == "cancel") { StopCoroutine(running); actor.isCasting = false; }
                        if (boundary == "round") game.gameState = BaseClasses.BaseEnums.GameState.Preparation;
                        if (boundary == "disable") view.gameObject.SetActive(false);
                        // 전투 판정의 사망 효과는 기존 하네스가 검사한다. 이 검사는 사망 직후의 뷰 수명 플래그를 주입한다.
                        if (boundary == "target_death") target.isActive = false;
                        if (boundary == "caster_death") actor.isActive = false;
                        float until = Time.realtimeSinceStartup + 4f;
                        while (!done && boundary != "cancel" && Time.realtimeSinceStartup < until) yield return null;
                        yield return null;
                        YvCheck("접촉 경계 " + boundary + "/" + speed, "원점·수명 해제·중복 콜백 없음",
                            callbackCount + "/" + view.ContactOffset,
                            view.ContactOffset.sqrMagnitude < .000001f && !view.IsContactMotion && callbackCount <= 1 && (done || boundary == "cancel"));
                        actor.isActive = target.isActive = true;
                        actor.isControlled = actor.isCasting = false;
                        game.gameState = BaseClasses.BaseEnums.GameState.RoundInProgress;
                        view.gameObject.SetActive(true);
                        yield return CaptureStill("contact_boundary_" + boundary + "_" + speed);
                    }

                    // 일시정지는 이동과 판정 모두 정지시킨다.
                    actor.isCasting = true;
                    bool pausedDone = false;
                    IEnumerator PausedAttack()
                    {
                        yield return CardMotion.Charge(actor, target, (point, direction) => pausedDone = true);
                    }
                    StartCoroutine(PausedAttack());
                    yield return new WaitForSeconds(.10f);
                    Time.timeScale = 0f;
                    Vector3 pausedAt = view.transform.position;
                    yield return WaitUnscaled(.2f);
                    YvCheck("접촉 일시정지 " + speed, "위치·판정 정지", view.transform.position.ToString(),
                        !pausedDone && Vector3.Distance(pausedAt, view.transform.position) <= .000001f);
                    DebugMode.SetTimeScale(speed);
                    float pauseDeadline = Time.realtimeSinceStartup + 4f;
                    while (view.IsContactMotion && Time.realtimeSinceStartup < pauseDeadline) yield return null;
                    YvCheck("정지 해제 뒤 복귀 " + speed, "제한 시간 내 완료", view.IsContactMotion.ToString(), !view.IsContactMotion);
                    actor.isCasting = false;
                }

                // 테세우스는 비접촉 판정의 단일 베기만 이동하고, 전체 파장은 복귀 뒤 제자리에서 나간다.
                // 실제 스케줄러 라운드를 열고 닫으므로 위의 직접 CastCode 검사가 모두 끝난 뒤에 실행한다.
                Unit theseus = AliveAllies().FirstOrDefault(unit => unit.ID == 21);
                if (theseus != null)
                {
                    var theseusView = CardMotion.ViewOf(theseus);
                    foreach (float speed in new[] { 1f, 5f })
                    {
                        DebugMode.SetTimeScale(speed);
                        Time.captureDeltaTime = 0f;
                        Vector3 theseusHome = theseusView.transform.position;
                        int ultimateHits = 0, waveHits = 0;
                        bool ultimateAtContact = true, waveAtHome = true, recording = true;
                        void ObserveTheseus(Unit recipient, BaseClasses.DamageContext context)
                        {
                            if (context.Attacker != theseus) return;
                            if (context.CodeType == BaseClasses.BaseEnums.CodeType.Ultimate)
                            {
                                ultimateHits++;
                                ultimateAtContact &= theseusView.IsContactMotion && theseusView.ContactArrivalFrame == Time.frameCount &&
                                    context.HasTag(BaseClasses.DamageTag.NonContactAttack);
                            }
                            else if (context.HasTag(BaseClasses.DamageTag.AllTarget))
                            {
                                waveHits++;
                                waveAtHome &= !theseusView.IsContactMotion && Vector3.Distance(theseusView.transform.position, theseusHome) <= .001f;
                            }
                        }
                        IEnumerator RecordTheseus(string tag)
                        {
                            while (recording) { yield return EndOfFrame; Capture(tag); }
                        }
                        void SilenceOthers()
                        {
                            foreach (Unit other in AliveAllies().Concat(AliveEnemies())) if (other != theseus) other.ClearUltimateResource();
                        }
                        int enemyCount = AliveEnemies().Count;
                        Unit.AnyDamageIncoming += ObserveTheseus;
                        Coroutine recorder = StartCoroutine(RecordTheseus("contact_theseus_ultimate_" + speed));
                        try
                        {
                            yield return NordAction(theseus, ActionScheduler.ActionKind.Ultimate, _ => { SilenceOthers(); theseus.FillUltimateResource(); });
                            YvCheck("테세우스 초월 접촉 " + speed, "접점 임팩트 1타·비접촉 태그 유지·완료 뒤 복귀",
                                ultimateHits + "/" + ultimateAtContact, ultimateHits == 1 && ultimateAtContact && !theseusView.IsContactMotion &&
                                Vector3.Distance(theseusView.transform.position, theseusHome) <= .001f);
                            for (int wave = 1; wave <= 2; wave++)
                            {
                                waveHits = 0;
                                yield return NordAction(theseus, ActionScheduler.ActionKind.Normal, scheduler => { SilenceOthers(); scheduler.AdvanceAction(theseus, 1); });
                                YvCheck("테세우스 파장 제자리 " + wave + "/" + speed, "본타 복귀 뒤 전체 파장·이동 없음",
                                    waveHits + "/" + enemyCount + "/" + waveAtHome, waveHits == enemyCount && waveAtHome && !theseusView.IsContactMotion);
                            }
                        }
                        finally { Unit.AnyDamageIncoming -= ObserveTheseus; recording = false; }
                        yield return recorder;
                    }
                }

                int missingViewCallbacks = 0;
                yield return CardMotion.Charge(null, target, (point, direction) => missingViewCallbacks++);
                YvCheck("뷰 없는 접촉", "콜백 1", missingViewCallbacks.ToString(), missingViewCallbacks == 1);
            }
            finally
            {
                actor.isCasting = actor.isControlled = false;
                DebugMode.SetTimeScale(previousDisplayedSpeed);
                Time.timeScale = previousSpeed;
                Time.captureDeltaTime = previousCaptureDelta;
                DebugMode.AllyInvincible = previousAllyInvincible;
                DebugMode.EnemyInvincible = previousEnemyInvincible;
                game.enabled = gameEnabled;
            }
            if (_yvFailures.Count > 0) throw new InvalidOperationException(string.Join(" / ", _yvFailures));
        }

        private IEnumerator PresentationFrames(string tag, float seconds)
        {
            float until=Time.time+seconds;
            do { yield return EndOfFrame; Capture(tag); } while(Time.time<until);
        }
        private IEnumerator ScenarioPresentationPolish(VerifyScenarioRequest config)
        {
            _yvFailures.Clear(); bool enabled=true;
            yield return YvPrepareScene(config,x=>enabled=x);
            var actor=AliveAllies().First(); var target=AliveEnemies().First();
            var view=CardMotion.ViewOf(actor); var victim=CardMotion.ViewOf(target);
                            var rng=UnityEngine.Random.state;
                // 모든 음성 선택·피치·볼륨 변주는 배속과 무관하게 전투 난수와 격리된다.
                foreach(float speed in new[]{1f,4f})
                {
                    float restore=Time.timeScale;Time.timeScale=speed;
                    AudioManager.PlayCue("common.crit");AudioManager.PlayCue("surtr.ultimate.resolve");
                    YvCheck("음성 전투 난수 격리 "+speed,"전투 난수 불변",UnityEngine.Random.state.Equals(rng).ToString(),UnityEngine.Random.state.Equals(rng));
                    Time.timeScale=restore;
                }
            float previousDelta=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/60f;
            try
            {
                victim.PlayHitReaction(1f,true,true);
                YvCheck("피격 연출 전투 난수 격리","전투 난수 불변",UnityEngine.Random.state.Equals(rng).ToString(),UnityEngine.Random.state.Equals(rng));
                yield return PresentationFrames("polish_hit",.35f);
                int hits=0; bool done=false;
                IEnumerator Charge() { yield return CardMotion.Charge(actor,target,(p,d)=> {hits++;victim.PlayHitReaction(1f,true,false);ImpactFx.Slam(p,d,new Color(.55f,.72f,.91f));}); done=true; }
                StartCoroutine(Charge()); yield return PresentationFrames("polish_charge",.14f);
                var portrait=actor.currentCell.portraitRenderer;
                int restingLayer=portrait.sortingLayerID;
                YvCheck("돌진 원화 앞 정렬","상대 HUD보다 앞인 CombatHud 레이어",SortingLayer.IDToName(restingLayer),restingLayer==SortingLayer.NameToID("CombatHud"));
                var pause=GameObject.Find("BattlePauseButton").GetComponent<Button>();
                pause.onClick.Invoke(); yield return null;
                Vector3 position=view.transform.position;
                var body=view.transform.Find("Body");
                Vector3 bodyPosition=body.localPosition,bodyScale=body.localScale;var bodyRotation=body.localRotation;
                yield return WaitUnscaled(.35f);
                bool frozen=body.localPosition==bodyPosition&&body.localScale==bodyScale&&body.localRotation==bodyRotation;
                // HUD의 상시 자원 장식은 UI이므로 움직일 수 있다. 전투 몸체/위치는 멈춰야 한다.
                YvCheck("공격 모션 일시정지","위치 불변·피해 없음·동작 미완료",position+"/"+hits,frozen&&view.transform.position==position&&hits==0&&!done);
                yield return CaptureStill("polish_pause"); pause.onClick.Invoke();
                yield return PresentationFrames("polish_charge",.85f);
                YvCheck("돌진 판정 및 복귀","콜백1회·동작 종료·원점",hits+"/"+done+"/"+view.transform.localPosition,hits==1&&done&&!view.IsPerformingMotion&&view.transform.localPosition.sqrMagnitude<.00001f);
                YvCheck("돌진 정렬 복원","원래 원화 레이어",SortingLayer.IDToName(portrait.sortingLayerID),portrait.sortingLayerID==view.LayerId);
                view.PlayEntry(.06f); yield return PresentationFrames("polish_entry",.95f);
                YvCheck("등장 후 복원","활성·원점·유한 좌표",view.transform.localPosition.ToString(),view.gameObject.activeInHierarchy&&view.transform.localPosition.sqrMagnitude<.00001f);
                yield return new WaitForSeconds(.8f);
                var priorMouse=Mouse.current;var pointer=InputSystem.AddDevice<Mouse>("WorldCardMotionVerification");
                bool wasEnabled=priorMouse!=null&&priorMouse.enabled;
                if(wasEnabled)InputSystem.DisableDevice(priorMouse);
                var inputField=FindFirstObjectByType<FieldPointerInput>();
                bool fieldWasEnabled=inputField.enabled;
                inputField.enabled=true;
                Vector3 baseBodyScale=view.Body.localScale;
                try
                {
                    Vector2 point=view.PortraitFocusScreenRect(Camera.main).center;
                    InputSystem.QueueStateEvent(pointer,new MouseState{position=point});yield return WaitUnscaled(.2f);
                    var field=FindFirstObjectByType<FieldPointerInput>();
                    var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static;
                    var picked=typeof(FieldPointerInput).GetMethod("CellWithUnitAt",flags)?.Invoke(null,new object[]{point}) as Cell;
                    bool blocked=(bool)typeof(FieldPointerInput).GetMethod("IsOverUi",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(field,new object[]{point});
                    YvCheck("전장 입력 경로 진단","원화가 해당 유닛으로 판정",$"point={point} current={Mouse.current?.position.ReadValue()} picked={picked?.name} UI={blocked} field={field.enabled}",picked==actor.currentCell&&!blocked);
                    YvCheck("전장 카드 실제 호버","몸체 소폭 확대",view.Body.localScale.ToString(),view.Body.localScale.x>baseBodyScale.x*1.003f);
                    InputSystem.QueueStateEvent(pointer,new MouseState{position=point,buttons=1});yield return WaitUnscaled(.1f);
                    YvCheck("전장 카드 실제 누름","몸체 눌림",view.Body.localScale.ToString(),view.Body.localScale.x<baseBodyScale.x*.995f);
                    YvCheck("전장 카드 누름 명도","실제 원화 RGB 0.86",portrait.color.ToString(),portrait.color.r<=.87f&&portrait.color.g<=.87f);
                    yield return CaptureStill("polish_world_card_press");
                    InputSystem.QueueStateEvent(pointer,new MouseState{position=new Vector2(Screen.width-2,Screen.height-2)});yield return WaitUnscaled(.5f);
                    YvCheck("전장 카드 밖 해제","비율 복원",view.Body.localScale.ToString(),Vector3.Distance(view.Body.localScale,baseBodyScale)<.0001f);
                    var originalCell=actor.currentCell;
                    GameManager.Instance.gameState=BaseClasses.BaseEnums.GameState.Preparation;
                    point=view.PortraitFocusScreenRect(Camera.main).center;
                    InputSystem.QueueStateEvent(pointer,new MouseState{position=point,buttons=1});yield return WaitUnscaled(.1f);
                    for(int step=1;step<=12;step++)
                    {
                        InputSystem.QueueStateEvent(pointer,new MouseState{position=point+Vector2.right*(35f*step/12f),buttons=1});
                        yield return EndOfFrame;Capture("polish_world_drag_live_move");
                    }
                    YvCheck("원화 영역에서 실제 배치 드래그","끌기 시작",DragAndDropManager.Instance.IsDragging().ToString(),DragAndDropManager.Instance.IsDragging());
                    InputSystem.QueueStateEvent(pointer,new MouseState{position=new Vector2(400,Screen.height-60)});
                    float recoverUntil=Time.realtimeSinceStartup+.3f;
                    while(Time.realtimeSinceStartup<recoverUntil){yield return EndOfFrame;Capture("polish_world_drag_live_cancel");}
                    YvCheck("UI 위 배치 드래그 취소","원래 칸·입력 복원",actor.currentCell.name,!DragAndDropManager.Instance.IsDragging()&&actor.currentCell==originalCell);
                    float dragDelta=Time.captureDeltaTime;Time.captureDeltaTime=0f;_deferCaptureEncoding=true;
                    try
                    {
                        foreach(bool swap in new[]{false,true})
                        {
                            var fromCell=actor.currentCell;
                            point=CardMotion.ViewOf(actor).PortraitFocusScreenRect(Camera.main).center;
                            InputSystem.QueueStateEvent(pointer,new MouseState{position=point,buttons=1});yield return WaitUnscaled(.08f);
                            InputSystem.QueueStateEvent(pointer,new MouseState{position=point+Vector2.right*35f,buttons=1});
                            float setup=Time.realtimeSinceStartup+.42f;
                            while(Time.realtimeSinceStartup<setup){yield return EndOfFrame;Capture("polish_world_drag_pickup_live");}
                            var destination=FindObjectsByType<Cell>(FindObjectsInactive.Exclude,FindObjectsSortMode.None)
                                .First(c=>c.xPos<0&&c.yPos>0&&c!=fromCell&&c.isOccupied==swap);
                            Unit swapped=destination.unit!=null?destination.unit.GetComponent<Unit>():null;
                            Vector2 to=swap?destination.Card.PortraitFocusScreenRect(Camera.main).center:(Vector2)Camera.main.WorldToScreenPoint(destination.transform.position);
                            string tag=swap?"polish_world_drag_swap_live":"polish_world_drag_empty_live";
                            for(int step=1;step<=12;step++)
                            {InputSystem.QueueStateEvent(pointer,new MouseState{position=Vector2.Lerp(point,to,step/12f),buttons=1});yield return EndOfFrame;Capture(tag+"_move");}
                            float hoverUntil=Time.realtimeSinceStartup+.30f;
                            while(Time.realtimeSinceStartup<hoverUntil){yield return EndOfFrame;Capture(tag+"_hover");}
                            YvCheck("전장 "+(swap?"교환":"빈 칸")+" 목적지 표시","목적지 면/배치·교환 표식",
                                destination.name+"/"+destination.DropTargetFeedbackVisible,destination.DropTargetFeedbackVisible);
                            InputSystem.QueueStateEvent(pointer,new MouseState{position=to});
                            float settle=Time.realtimeSinceStartup+.42f;
                            while(Time.realtimeSinceStartup<settle){yield return EndOfFrame;Capture(tag+"_drop");}
                            YvCheck("전장 실제 "+(swap?"교환":"빈 칸 이동"),"드롭 대상 점유·드래그 종료",actor.currentCell.name,actor.currentCell==destination&&!DragAndDropManager.Instance.IsDragging()&&(!swap||swapped.currentCell==fromCell));
                            YvCheck("전장 드롭 뒤 툴팁 보류","포인터 정지 중 숨김",UITooltip.IsShowing(actor.currentCell).ToString(),!UITooltip.IsShowing(actor.currentCell));
                            // 배치판이 접힌 뒤의 실제 카드 위치로 호버한다. 펼친 배치판의 옛 좌표는 교환 뒤 빈 공간이다.
                            Vector2 restoredHover=CardMotion.ViewOf(actor).PortraitFocusScreenRect(Camera.main).center+Vector2.right*12f;
                            InputSystem.QueueStateEvent(pointer,new MouseState{position=restoredHover});
                            yield return WaitUnscaled(.15f);
                            // 화면 합성이 끝난 뒤 읽는다. Update 중 즉시 캡처하면 에디터 뷰포트가 섞인다.
                            yield return EndOfFrame;
                            Capture(tag+"_hover_restored",keepTooltip:true);
                            YvCheck("전장 포인터 이동 뒤 툴팁 복원","8px 이상 이동 뒤 정상 호버",UITooltip.IsShowing(actor.currentCell).ToString(),UITooltip.IsShowing(actor.currentCell));
                            GridManager.Instance.RelocateUnit(actor,fromCell);
                            if(swapped!=null)GridManager.Instance.RelocateUnit(swapped,destination);
                            yield return WaitUnscaled(.4f);
                        }
                    }
                    finally{FlushDeferredCaptures();Time.captureDeltaTime=dragDelta;}
                    GameManager.Instance.gameState=BaseClasses.BaseEnums.GameState.RoundInProgress;
                }
                finally {inputField.enabled=fieldWasEnabled;InputSystem.RemoveDevice(pointer);if(priorMouse!=null&&priorMouse.added){if(wasEnabled)InputSystem.EnableDevice(priorMouse);priorMouse.MakeCurrent();}}
                var game=GameManager.Instance; game.gameState=BaseClasses.BaseEnums.GameState.Preparation;
                yield return null;
                // UI는 실시간 시계다. PNG 압축은 리빌이 끝난 뒤 수행하여 중간 렌더를 누락하지 않는다.
                float uiCaptureDelta=Time.captureDeltaTime;Time.captureDeltaTime=0f;
                _deferCaptureEncoding=true;
                game.uiManager.ShowRewardPanel(new List<RewardDef>{RewardManager.BuildCodeReward(RewardCodeCatalog.Find(808)),RewardManager.BuildCodeReward(RewardCodeCatalog.Find(723)),RewardManager.BuildCodeReward(RewardCodeCatalog.Find(618))});
                var initialReward=RuiFind(GameObject.Find("RewardScreen"),"Reward0");
                var revealGroup=initialReward.GetComponent<CanvasGroup>();
                YvCheck("보상 리빌 시작","alpha 0·보이지 않는 입력 차단",revealGroup.alpha+"/"+revealGroup.blocksRaycasts,revealGroup.alpha==0f&&!revealGroup.blocksRaycasts);
                float minimumPartial=1f;
                float revealUntil=Time.realtimeSinceStartup+.42f;
                while(Time.realtimeSinceStartup<revealUntil)
                {
                    yield return EndOfFrame;
                    Capture("polish_reward_reveal_live");
                    if(revealGroup.alpha>0f)minimumPartial=Mathf.Min(minimumPartial,revealGroup.alpha);
                }
                FlushDeferredCaptures();Time.captureDeltaTime=uiCaptureDelta;
                YvCheck("보상 실시간 리빌","0과 1 사이를 실제 경과",minimumPartial.ToString("F3"),minimumPartial>0f&&minimumPartial<1f);
                yield return PresentationFrames("polish_reward_open",.25f);
                var root=GameObject.Find("RewardScreen"); var card=RuiFind(root,"Reward0");
                var hover=card.GetComponent<UIHoverRing>(); var ev=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left};
                Vector3 cardBase=card.localScale; hover.OnPointerEnter(ev); yield return WaitUnscaled(.15f);
                hover.OnPointerDown(ev); yield return PresentationFrames("polish_card_press",.08f);
                YvCheck("보상 카드 누름 반응","기본 배율보다 작음",card.localScale.ToString(),card.localScale.x<cardBase.x*.995f);
                hover.OnPointerExit(ev); yield return WaitUnscaled(.5f);
                YvCheck("카드 밖 취소 복귀","기본 배율 복원",card.localScale.ToString(),Vector3.Distance(card.localScale,cardBase)<.0001f);
                var button=RuiFind(root,"ConfirmReward").GetComponent<Button>(); button.interactable=true;
                var style=button.GetComponent<UIButtonStyle>(); button.transform.localScale=new Vector3(.9f,.9f,1f);
                style.OnPointerDown(ev); yield return PresentationFrames("polish_button_press",.08f);
                YvCheck("버튼 기본 배율 보존","0.9 기준 누름",button.transform.localScale.ToString(),button.transform.localScale.x<.895f&&button.transform.localScale.z<1f);
                style.OnPointerUp(ev); yield return WaitUnscaled(.5f);
                YvCheck("버튼 누름 해제 복원","설정된 배율 복원",button.transform.localScale.ToString(),Mathf.Abs(button.transform.localScale.x-.9f)<.0001f);
                style.OnPointerDown(ev); yield return WaitUnscaled(.1f); button.gameObject.SetActive(false);
                YvCheck("비활성화 누름 정리","설정된 배율 복원",button.transform.localScale.ToString(),Mathf.Abs(button.transform.localScale.x-.9f)<.0001f);
                button.transform.localScale=Vector3.one; button.gameObject.SetActive(true);button.interactable=false;
                game.uiManager.HideRewardPanel();
                // 정적 상품 화면만으로 리빌 애니메이션을 검수할 수 없다. 실제 시간의 중간 렌더를 남긴다.
                game.uiManager.ShowShopPanel();
                var shopRoot = GameObject.Find("ShopScreen");
                var shopCard = RuiFind(shopRoot,"CodeGood_0");
                var shopReveal = shopCard != null ? shopCard.GetComponent<CanvasGroup>() : null;
                YvCheck("상점 리빌 시작","alpha 0·입력 차단",shopReveal != null ? shopReveal.alpha+"/"+shopReveal.blocksRaycasts : "카드 없음",
                    shopReveal != null && shopReveal.alpha == 0f && !shopReveal.blocksRaycasts);
                float shopDelta=Time.captureDeltaTime;
                Time.captureDeltaTime=0f; _deferCaptureEncoding=true;
                float shopPartial=1f;
                float shopUntil=Time.realtimeSinceStartup+.75f;
                while(Time.realtimeSinceStartup<shopUntil)
                {
                    yield return EndOfFrame; Capture("polish_shop_reveal_live");
                    if(shopReveal != null && shopReveal.alpha>0f)shopPartial=Mathf.Min(shopPartial,shopReveal.alpha);
                }
                FlushDeferredCaptures(); Time.captureDeltaTime=shopDelta;
                YvCheck("상점 실시간 리빌","0과 1 사이를 실제 경과",shopPartial.ToString("F3"),shopPartial>0f&&shopPartial<1f);
                game.uiManager.HideShopPanel();
            }
            finally
            {
                FlushDeferredCaptures();Time.captureDeltaTime=previousDelta;
                if(BattleHud.IsPaused)GameObject.Find("BattlePauseButton")?.GetComponent<Button>()?.onClick.Invoke();
                GameManager.Instance.enabled=enabled;
            }
            if(_yvFailures.Count>0)throw new InvalidOperationException(string.Join(" / ",_yvFailures));
        }
    }
}
#endif
