#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BaseClasses;
using Combat;
using Core;
using Effects.Vfx;
using Entities;
using Entities.View;
using Managers.Stage;
using Managers.UI.HUD;
using UnityEngine;

namespace Managers.UI.DevTools
{
    public sealed partial class VerifyHarnessRunner
    {
        private readonly string _sdCaptureSession = Guid.NewGuid().ToString("N");

        private IEnumerator ScenarioSdFrames(VerifyScenarioRequest config, bool actionsOnly = false)
        {
            if (config.trigger == "catalog_preview") { yield return SdCatalogPreview(); yield break; }
            if (config.trigger == "fix_v19") { yield return SdFixV19(); yield break; }
            if (config.trigger == "themes_v17") { yield return SdThemesV17(); yield break; }
            if (config.trigger == "legion_v16") { yield return SdLegionV16(config); yield break; }
            if (config.trigger == "catalog_v1011") { yield return SdCatalogV1011(config); yield break; }
            if (config.trigger == "down_fade_v11") { yield return SdDownFadeV11(config); yield break; }
            if (config.trigger == "registered_enemies") { yield return SdRegisteredEnemies(config); yield break; }
            if (config.trigger == "registered_theme") { yield return SdRegisteredTheme(config); yield break; }
            bool enabled = GameManager.Instance.enabled;
            float prior = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            if (config.trigger == "temporary")
            {
                try { yield return SdTemporaryAssignments(config); }
                finally { GameManager.Instance.enabled = enabled; Time.captureDeltaTime = prior; Time.timeScale = 1f; }
                yield break;
            }
            yield return S8Prepare(config);
            var game = GameManager.Instance;
            var grid = GridManager.Instance;
            var roster = DataManager.LoadUnitDataList().units;
            var registered = DataManager.LoadStageFigureDataList().figures.Where(p => p.sd != null)
                .GroupBy(p => p.sd.prefix).Select(g => g.FirstOrDefault(p => p.sd.prefix == p.sprite.Replace("_STANDING", "_SD")) ?? g.First()).ToArray();
            var units = AliveAllies().OrderBy(u => Array.FindIndex(registered,
                p => p.sprite == roster.Single(d => d.id == u.ID).standing)).ToArray();
            var deathRigs = units.ToDictionary(u => u, u => u.currentCell.Card.StageProxy.Frames);
            var deathIds = units.ToDictionary(u => u, u => u.ID);
            var observedDeaths = new HashSet<int>();
            var seen = new HashSet<string>();
            var sequenceSteps = new Dictionary<int, int>();
            var actionSequences = new HashSet<int>();
            var normalSequences = new HashSet<int>();
            var normalActors = new HashSet<int>();
            void StartAction(Unit actor, ActionScheduler.ActionKind kind, string label)
            {
                if (actor == null) return;
                if (kind == ActionScheduler.ActionKind.Normal) normalActors.Add(actor.ID);
                else normalActors.Remove(actor.ID);
            }
            var pending = new Queue<(SdFrameRig rig, SdFrameRig.Pose pose)>();
            void Observe(SdFrameRig rig, SdFrameRig.Pose pose)
            {
                if (!units.Contains(rig.BoundUnit)) return;
                int id = rig.UnitId;
                sequenceSteps.TryGetValue(id, out int step);
                if (pose == SdFrameRig.Pose.WINDUP) sequenceSteps[id] = 1;
                else if (pose == SdFrameRig.Pose.STRIKE && step == 1) sequenceSteps[id] = 2;
                else if (pose == SdFrameRig.Pose.IDLE && step == 2)
                {
                    actionSequences.Add(id);
                    if (normalActors.Contains(id)) normalSequences.Add(id);
                    sequenceSteps[id] = 0;
                }
                else if (pose == SdFrameRig.Pose.HIT) sequenceSteps[id] = 0;
                pending.Enqueue((rig, pose));
                // 사망 사본/침식 전에 발행된 실제 DOWN을 같은 프레임의 Unity 카메라로 보존한다.
                if (pose == SdFrameRig.Pose.DOWN) SdRenderPose(rig, rig.Renderer, pose);
            }
            void Died(Unit unit, Unit attacker)
            {
                if (!deathRigs.TryGetValue(unit, out var rig) || rig == null) return;
                if (rig.CurrentPose == SdFrameRig.Pose.DOWN && FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None)
                    .Any(r => r.sprite != null && r.sprite.name == rig.Profile.prefix+"_DOWN")) observedDeaths.Add(deathIds[unit]);
                SdFeetCheck(rig,"death_event",true);
            }
            SdFrameRig.PoseChanged += Observe;
            ActionScheduler.AnyActionStarted += StartAction;
            Unit.AnyUnitDied += Died;
            try
            {
                var poses = Enum.GetValues(typeof(SdFrameRig.Pose)).Cast<SdFrameRig.Pose>().ToArray();
                RecordMechanic("sd_data_catalog", "97_stage_figures의 전용 SD별 전체 프레임 로드",
                    $"characters={registered.Length}, frames={registered.Length * poses.Length}|" + string.Join(",", registered.Select(p => p.sd.prefix)),
                    registered.Length > 0 && registered.All(p => poses.All(pose => Resources.Load<Sprite>("Sprite/SD/" + p.sd.prefix + "_" + pose) != null)));
                foreach (var profile in registered) SdSourceProfileCheck(profile.sd, profile.sd.prefix);
                RecordMechanic("sd_environment", "열린 에디터 IPC·Stage·5명", Application.dataPath + "|" + Application.unityVersion,
                    VisualModeState.Current == VisualMode.Stage && units.Length == 5);
                foreach (var unit in units)
                {
                    var view = unit.currentCell.Card; var figure = view.StageProxy; var rig = figure?.Frames;
                    RecordMechanic("sd_registered_" + unit.ID, "단일 SD·표시 렌더러/chest·손/머리 앵커", rig?.Renderer.sprite.name,
                        rig != null && !figure.Head.enabled && view.PortraitRenderer == rig.Renderer &&
                        Vector3.Distance(unit.currentCell.CardCenter, rig.ChestWorld) < .0001f && VfxSpace.CastPoint(unit, null) == rig.HandWorld);
                    if (rig == null) continue;
                    SdSourceCheck(rig);
                    yield return SdCapture(rig, SdFrameRig.Pose.IDLE, seen);
                }
                RecordStageFigureChecks("sd", Camera.main, grid.heroList.Concat(grid.enemyList).Where(u => u.currentCell != null).Select(u => u.currentCell).Distinct().ToList());
                RecordMechanic("sd_proxy_fallback", "미등록 적은 기존 프록시", string.Join(",", AliveEnemies().Select(u => u.currentCell.Card.StageProxy.SpriteKey)),
                    AliveEnemies().All(u => u.currentCell.Card.StageProxy.Frames == null));
                if (!actionsOnly)
                {
                yield return EndOfFrame;
                var treasury = FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(r => r.name == "PartyTreasury");
                var left = units.Max(u => u.currentCell.Card.StageHudHitRect(Camera.main).xMax);
                var right = AliveEnemies().Min(u => u.currentCell.Card.StageHudHitRect(Camera.main).xMin);
                RecordMechanic("sd_d8_hidden", "재보 없는 편성: 패널 숨김·양쪽 줄 간격14px", $"active={treasury.gameObject.activeSelf}, gap={right-left}",
                    !TreasuryPointStrip.ShouldShow && !treasury.gameObject.activeSelf && Mathf.Abs(right-left-14f)<1f);
                yield return CaptureStill("battle_5v5_no_treasury");
                }

                // 실제 스케줄러/고유 코드 흐름에서 시전·정점을 채집한다. 포즈 직접 지정은 하지 않는다.
                // 사망 방지 캐릭터는 배속별 새 편성에서 검사한다. 자원/효과를 지우거나 판정을 바꾸지 않는다.
                var speeds = config.trigger == "isolated_speed" || actionsOnly ? new[] { config.timeScale } : new[] { 1f, 5f };
                foreach (float speed in speeds)
                {
                    Time.timeScale = speed;
                    game.ActionScheduler.BeginRound();
                    foreach (var unit in units) unit.FillUltimateResource();
                    bool paused = false, cutin = false;
                    int finished = 0; void Finish(Unit u, ActionScheduler.ActionKind k) => finished++;
                    ActionScheduler.AnyActionFinished += Finish;
                    try
                    {
                        float deadline = Time.realtimeSinceStartup + 100f;
                        while (finished < 35 && Time.realtimeSinceStartup < deadline)
                        {
                            game.ActionScheduler.Tick(Time.deltaTime);
                            yield return EndOfFrame;
                            foreach (var u in units.Where(u => u.isActive)) SdFeetCheck(u.currentCell.Card.StageProxy.Frames, "action_" + speed, false);
                            while (pending.Count > 0)
                            {
                                var item = pending.Dequeue();
                                if (item.rig != null && item.rig.Ready && item.rig.CurrentPose == item.pose && item.pose != SdFrameRig.Pose.DOWN)
                                    yield return SdCapture(item.rig, item.pose, seen);
                            }
                            var windup = units.Select(u => u.currentCell?.Card.StageProxy?.Frames).FirstOrDefault(r => r != null && r.CurrentPose == SdFrameRig.Pose.WINDUP);
                            if (!paused && windup != null)
                            {
                                paused = true; var pose = windup.CurrentPose; var sprite = windup.Renderer.sprite;
                                float start = Time.time;
                                Time.timeScale = 0f; yield return WaitUnscaled(.3f);
                                RecordMechanic("sd_pause_" + speed, "1/5배에서 0.3초 정지: 포즈·스프라이트·scaled 시간 불변", $"{pose}/{windup.CurrentPose}|{start}/{Time.time}",
                                    pose == windup.CurrentPose && sprite == windup.Renderer.sprite && Mathf.Abs(Time.time-start)<.0001f);
                                Time.timeScale = speed;
                            }
                            foreach (var u in units.Where(UltimateCutIn.IsShowing))
                            {
                                cutin = true;
                                RecordMechanic("sd_cutin_" + speed, "초월기 컷인 중 시전자 WINDUP·컷인은 스탠딩", u.UnitName,
                                    u.currentCell.Card.StageProxy.Frames.CurrentPose == SdFrameRig.Pose.WINDUP);
                            }
                            if (finished >= 15 && units.All(u => seen.Contains(u.ID+"_WINDUP") && seen.Contains(u.ID+"_STRIKE")) && paused && cutin) break;
                        }
                        RecordMechanic("sd_action_coverage_" + speed, "실제 행동·포즈·정지·초월기 관측", $"finished={finished}, paused={paused}, cutin={cutin}", finished >= 15 && paused && cutin);
                    }
                    finally { ActionScheduler.AnyActionFinished -= Finish; game.ActionScheduler.EndRound(); }
                    foreach (var u in units) u.ActiveUltimateCode?.StopCode();
                    yield return new WaitForSeconds(.8f);
                    foreach (var support in units.Where(u => !actionSequences.Contains(u.ID) ||
                        ((u.ID is 124 or 125 or 162 or 200) && !normalSequences.Contains(u.ID))))
                    {
                        bool complete = false;
                        IEnumerator Normal()
                        {
                            yield return NordAction(support, ActionScheduler.ActionKind.Normal, scheduler =>
                            {
                                foreach (var u in units.Concat(AliveEnemies())) u.ClearUltimateResource();
                                if (support.ID == 200) { PartyTreasury.BeginBattle(); PartyTreasury.Charge(support,1); }
                                scheduler.AdvanceAction(support,1);
                            });
                            complete = true;
                        }
                        var action = StartCoroutine(Normal());
                        while (!complete)
                        {
                            yield return EndOfFrame;
                            while (pending.Count > 0)
                            {
                                var item = pending.Dequeue();
                                if (item.rig != null && item.rig.Ready && item.rig.CurrentPose == item.pose)
                                    yield return SdCapture(item.rig,item.pose,seen);
                            }
                        }
                        yield return action;
                        RecordMechanic("sd_support_fixture_"+support.ID,"자연 관측 누락 시 실제 일반행동 지정·만사 무사만 재보 전투 초기화/재보1 공급",support.UnitName,normalSequences.Contains(support.ID));
                    }
                }
                Time.timeScale = 1f;
                foreach (var unit in units)
                {
                    RecordMechanic("sd_action_sequence_" + unit.ID, "실제 WINDUP→STRIKE→IDLE 관측", unit.UnitName, actionSequences.Contains(unit.ID));
                    if (unit.ID is 124 or 125 or 162 or 200)
                        RecordMechanic("sd_support_normal_" + unit.ID, "치유/지원 캐릭터 실제 일반행동 WINDUP→STRIKE→IDLE", unit.UnitName, normalSequences.Contains(unit.ID));
                }
                Unit attacker = AliveEnemies().First();
                foreach (var unit in units)
                {
                    var rig = unit.currentCell.Card.StageProxy.Frames;
                    unit.TakeDamage(new DamageContext(attacker, 7, BaseEnums.CodeType.Normal, new List<int> { DamageTag.TrueDamage }, false));
                    yield return EndOfFrame;
                    yield return SdCapture(rig, SdFrameRig.Pose.HIT, seen);
                    yield return new WaitForSeconds(.25f);
                    unit.TakeDamage(new DamageContext(attacker, 7, BaseEnums.CodeType.Normal, new List<int> { DamageTag.TrueDamage }, false));
                    yield return new WaitForSeconds(.25f);
                    RecordMechanic("sd_hit_extend_" + unit.ID, "연타 마지막 피해부터0.42초 유지", rig.CurrentPose.ToString(), rig.CurrentPose == SdFrameRig.Pose.HIT);
                    yield return new WaitForSeconds(.22f);
                    RecordMechanic("sd_hit_idle_" + unit.ID, "마지막 타0.42초 뒤IDLE", rig.CurrentPose.ToString(), rig.CurrentPose == SdFrameRig.Pose.IDLE);
                }
                var controlled = units.First(); var controlledRig = controlled.currentCell.Card.StageProxy.Frames;
                controlled.ControlStarts(new ControlContext(attacker, 2));
                controlled.TakeDamage(new DamageContext(attacker, 7, BaseEnums.CodeType.Normal, new List<int> { DamageTag.TrueDamage }, false));
                yield return EndOfFrame;
                RecordMechanic("sd_control_idle", "제어 중IDLE 고정", controlledRig.CurrentPose.ToString(), controlledRig.CurrentPose == SdFrameRig.Pose.IDLE);
                controlled.ControlEnds();

                if (!actionsOnly)
                {
                // 적에게도 같은 SD 등록 키를 사용하는 fixture: 실제 강인도 피해/격파, 이어 실제 사망.
                var provider = grid.SpawnUnit(-2, 4, false, 25, playEntry: false);
                provider.CastPassiveCode();
                var enemySd = grid.SpawnUnit(2, 4, true, 1001, playEntry: false);
                YvBoostEnemy(enemySd); enemySd.GrantToughness(1, units.First());
                grid.RefreshFieldLayout(); yield return grid.WaitForFieldLayoutSettled(); yield return EndOfFrame;
                // 현재 적 SD 데이터는 없다. 표시 fixture만 세이 원화로 구성하고 판정 유닛은 늑대 그대로 둔다.
                enemySd.currentCell.Card.StageProxy.Configure(Helpers.SpriteResource.LoadStanding("SEI_STANDING"), enemySd, enemySd.currentCell.Card.transform);
                var enemyRig = enemySd.currentCell.Card.StageProxy.Frames;
                bool broken = false; void Break(CombatDefeatContext c) { if (c.Grantor == enemySd) broken = true; }
                Toughness.Broken += Break;
                try { enemySd.TakeDamage(new DamageContext(units.First(), 7, BaseEnums.CodeType.Normal, new List<int> { DamageTag.TrueDamage }, false)); }
                finally { Toughness.Broken -= Break; }
                yield return EndOfFrame;
                RecordMechanic("sd_break_no_down", "실제 강인도 격파: 생존·DOWN 없음·적 좌우반전", $"broken={broken}, pose={enemyRig?.CurrentPose}, flip={enemyRig?.Renderer.flipX}",
                    broken && enemySd.isActive && enemyRig != null && enemyRig.CurrentPose != SdFrameRig.Pose.DOWN && enemyRig.Renderer.flipX);
                var upper = enemySd.currentCell.Card.StageHudHitRect(Camera.main);
                RecordMechanic("sd_d9_upper", "증원 카드118×105·아랫줄과4px", upper.ToString(), Mathf.Abs(upper.width-118)<1 && Mathf.Abs(upper.height-105)<1 && Mathf.Abs(upper.y-172)<1);
                yield return CaptureStill("reinforcement_105px");
                var treasuryAlly = grid.SpawnUnit(-1, 4, false, 65, playEntry: false);
                treasuryAlly.CastPassiveCode(); PartyTreasury.BeginBattle(); PartyTreasury.Charge(treasuryAlly, 4);
                yield return EndOfFrame; yield return null; yield return EndOfFrame;
                var treasury = FindObjectsByType<RectTransform>(FindObjectsInactive.Include, FindObjectsSortMode.None).First(r => r.name == "PartyTreasury");
                var left = units.Where(u=>u.currentCell!=null).Max(u=>u.currentCell.Card.StageHudHitRect(Camera.main).xMax);
                var right = AliveEnemies().Where(u=>u!=enemySd).Min(u=>u.currentCell.Card.StageHudHitRect(Camera.main).xMin);
                RecordMechanic("sd_d8_visible", "재보 아군과Active: 패널 표시·중앙164px 확보", $"active={treasury.gameObject.activeSelf}, gap={right-left}, available={PartyTreasury.Available}",
                    TreasuryPointStrip.ShouldShow && treasury.gameObject.activeSelf && Mathf.Abs(right-left-164f)<1f && PartyTreasury.Available == 4);
                yield return CaptureStill("treasury_visible");
                }

                foreach (var unit in units)
                {
                    var rig = deathRigs[unit];
                    int unitId = deathIds[unit];
                    if (!unit.isActive)
                    {
                        // 에비스의 실제 피해 분담으로 동료도 같은 치사 피해에서 사망한다. 풀 반환 전 DOWN/퇴장 사본을 확인했다.
                        RecordMechanic("sd_death_shared_"+unitId,"같은 실제 피해에서 동시 사망·피해 순간 DOWN/퇴장 사본 관측",$"observed={observedDeaths.Contains(unitId)}",observedDeaths.Contains(unitId));
                        RecordMechanic("sd_death_"+unitId,"실제 사망: 원본DOWN·퇴장 사본DOWN","피해 순간 관측",observedDeaths.Contains(unitId));
                        if (observedDeaths.Contains(unitId)) seen.Add(unitId+"_DOWN");
                        continue;
                    }
                    int initialClones = Summons.Of(unit).Count(s => s.SummonKind == "uchi_clone");
                    int maximum = initialClones + 3;
                    int attempts = 0, prevented = 0, guarded = 0;
                    bool downExitObserved = false;
                    while (unit.isActive && unit.HpCurr > 0 && attempts < maximum)
                    {
                        attempts++;
                        int hp = unit.HpCurr, shield = unit.ShieldCurr;
                        int clones = Summons.Of(unit).Count(s => s.SummonKind == "uchi_clone");
                        bool applied = false, survived = false, substitute = false;
                        int remaining = clones, hpAfter = hp, shieldAfter = shield, actionId = -1;
                        var damagePose = rig.CurrentPose;
                        void ApplyLethal()
                        {
                            actionId = game.ActionScheduler.CurrentActionId;
                            unit.TakeDamage(new DamageContext(attacker, unit.HpMax * 10, BaseEnums.CodeType.Normal, new List<int> { DamageTag.TrueDamage }, false));
                            survived = unit.isActive && unit.HpCurr > 0;
                            remaining = Summons.Of(unit).Count(summon => summon.SummonKind == "uchi_clone");
                            hpAfter = unit.HpCurr; shieldAfter = unit.ShieldCurr; damagePose = rig.CurrentPose;
                            substitute = survived && remaining < clones && hp == hpAfter && shield == shieldAfter;
                            if (!survived) downExitObserved = damagePose == SdFrameRig.Pose.DOWN &&
                                FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).Any(r => r.sprite != null && r.sprite.name == rig.Profile.prefix+"_DOWN");
                            applied = true;
                        }
                        // 대신맞기만 별도 적 행동 ID가 필요하다. 나머지는 검증된 v3 즉시 피해 fixture를 유지한다.
                        if (initialClones > 0)
                            yield return CfRun(s => s.EnqueueAdditional(attacker, "sd_death_fixture", "SD 사망 fixture", ApplyLethal), () => applied);
                        else ApplyLethal();
                        if (substitute) guarded += clones - remaining;
                        else if (survived) prevented++;
                        RecordMechanic($"sd_death_attempt_{unitId}_{attempts}", "분신 대신맞기는 피해0·IDLE, 실제 피격 생존HIT·실제 사망DOWN",
                            $"actionId={actionId}, survived={survived}, substitute={substitute}, clones={clones}->{remaining}, hp={hp}->{hpAfter}, shield={shield}->{shieldAfter}, pose={damagePose}",
                            applied && damagePose == (substitute ? SdFrameRig.Pose.IDLE : survived ? SdFrameRig.Pose.HIT : SdFrameRig.Pose.DOWN));
                        if (substitute) yield return new WaitForSeconds(.45f);
                        else if (survived) yield return EndOfFrame;
                        if (substitute && remaining == 0)
                        {
                            unit.TakeDamage(new DamageContext(attacker, 7, BaseEnums.CodeType.Normal, new List<int> { DamageTag.TrueDamage }, false));
                            RecordMechanic("sd_guard_exhausted_hit_" + unitId, "분신 소모 후 실제 피해는 주인HIT", $"hp={unit.HpCurr}, pose={rig.CurrentPose}", rig.CurrentPose == SdFrameRig.Pose.HIT);
                            yield return new WaitForSeconds(.45f);
                        }
                    }
                    RecordMechanic("sd_death_fixture_" + unitId, "최대(초기분신수+3)회 치사 피해·대신맞기/사망 방지 소모 횟수 기록",
                        $"attempts={attempts}, maximum={maximum}, initialClones={initialClones}, guarded={guarded}, prevented={prevented}, alive={unit.isActive}, hp={unit.HpCurr}", !unit.isActive);
                    RecordMechanic("sd_death_"+unitId, "실제 사망: 원본DOWN·퇴장 사본DOWN", $"{rig.CurrentPose}, exitDownAtDamage={downExitObserved}",
                        !unit.isActive && rig.CurrentPose == SdFrameRig.Pose.DOWN && downExitObserved);
                    yield return new WaitForSeconds(.09f);
                    yield return EndOfFrame;
                    yield return SdCapture(rig, SdFrameRig.Pose.DOWN, seen);
                    yield return new WaitForSeconds(.7f);
                }
                RecordMechanic("sd_sheet_coverage", $"현재 편성{units.Length}명×{poses.Length}포즈 실제 흐름 촬영", string.Join(",", seen.OrderBy(s=>s)), seen.Count == units.Length * poses.Length);
            }
            finally
            {
                SdFrameRig.PoseChanged -= Observe;
                ActionScheduler.AnyActionStarted -= StartAction;
                Unit.AnyUnitDied -= Died;
                game.ActionScheduler.EndRound(); game.gameState = BaseEnums.GameState.Preparation; game.enabled = enabled;
                Time.captureDeltaTime = prior; Time.timeScale = 1f;
            }
        }

        // 운영 로스터에 없는 테마도 YAML·원본·Resources·크기 산식까지 검사한다. 전투 편성은 복원하지 않는다.
        private IEnumerator SdFixV19()
        {
            var catalog = DataManager.LoadStageFigureDataList();
            string[] keys = { "BERSERKER", "EINHAR", "VOLVA", "NORN", "RAGNAR", "ODIN_PHASE1", "VALKYRIE",
                "SIGURD", "BRYNHILD", "VELITES", "TRIBUNE", "OPTIO", "MURMILLO", "MARCELLUS", "THRAEX",
                "SECUTOR", "FROST_GIANT", "EQUITES", "SCORPIO", "KAMAITACHI", "ITTAN_MOMEN", "KARASU_TENGU",
                "DAITENGU", "NURIKABE", "WANYUDO", "JOROGUMO", "TSUCHIGUMO", "SIREN", "SCYLLA",
                "VOID_MARKSMAN", "VOID_DEER", "VOID_DRAGON" };
            float[] heights = { 230, 230, 230, 230, 245, 270, 300.353762f, 245, 245, 230, 245, 238, 238,
                245, 238, 238, 330, 238, 230, 250, 250, 250, 316.25f, 275, 250, 250, 345, 230, 287.5f, 240, 240, 330 };
            // 현행 60_enemies의 tier 우선. 비활성 노르드/공허는 fa5dad77의 tier를 유지한다.
            var ranked = new HashSet<string> { "RAGNAR", "ODIN_PHASE1", "SIGURD", "BRYNHILD", "MURMILLO",
                "MARCELLUS", "THRAEX", "SECUTOR", "FROST_GIANT", "DAITENGU", "TSUCHIGUMO", "SCYLLA", "VOID_DEER", "VOID_DRAGON" };
            var top = new HashSet<string> { "KAMAITACHI", "ITTAN_MOMEN", "KARASU_TENGU", "DAITENGU", "NURIKABE",
                "WANYUDO", "JOROGUMO", "TSUCHIGUMO", "VOID_MARKSMAN", "VOID_DEER", "VOID_DRAGON" };
            for (int i = 0; i < keys.Length; i++)
            {
                string key = keys[i];
                var rows = catalog.figures.Where(p => p.sd?.prefix == key + "_SD").ToArray();
                RecordMechanic("sd_v19_row_" + key, "97 전용 행 1개 존재", rows.Length.ToString(), rows.Length == 1);
                if (rows.Length != 1) continue;
                var data = rows[0].sd;
                data.Validate();
                SdSourceProfileCheck(data, "v19_" + key);
                bool crown = !top.Contains(key);
                float rank = ranked.Contains(key) ? 1.15f : 1f;
                float pixels = StageLayout.BodyHeightPx * (crown ? SdFrameRig.CrownHeightScale : 1f) * rank * data.scale;
                RecordMechanic("sd_v19_profile_" + key, "5프레임·좌향·crown/top 경로·rank 포함 기대 높이±.001px(전투 미검사)",
                    $"crown={data.crownY}, top={data.topY}, scale={data.scale:R}, rank={rank:R}, px={pixels:R}, expected={heights[i]:R}",
                    data.facing == "left" && data.feetY == 1220f &&
                    (crown ? !float.IsNaN(data.crownY) && data.crownY >= data.topY : float.IsNaN(data.crownY)) &&
                    Mathf.Abs(pixels - heights[i]) <= .001f &&
                    Enum.GetValues(typeof(SdFrameRig.Pose)).Cast<SdFrameRig.Pose>().All(pose => Resources.Load<Sprite>("Sprite/SD/" + data.prefix + "_" + pose) != null));
            }
            string[] cleaned = { "NURIKABE", "VOID_SCOUT", "ABYSS_HUNTER", "VOID_SLAUGHTERER", "HIPPOCAMPUS",
                "SIREN", "ABYSS_HORROR", "EQUITES", "SCORPIO", "VELITES", "OPTIO" };
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                foreach (string key in cleaned)
                    foreach (SdFrameRig.Pose pose in Enum.GetValues(typeof(SdFrameRig.Pose)))
                    {
                        string path = Path.Combine(Application.dataPath, "Resources/Sprite/SD", key + "_SD_" + pose + ".png");
                        bool loaded = File.Exists(path) && texture.LoadImage(File.ReadAllBytes(path));
                        int lowAlpha = loaded ? texture.GetPixels32().Count(p => p.a > 0 && p.a < 16) : -1;
                        RecordMechanic("sd_v19_alpha_" + key + "_" + pose, "원본 PNG alpha1..15 0개",
                            $"loaded={loaded}, lowAlpha={lowAlpha}", loaded && lowAlpha == 0);
                    }
            }
            finally { Destroy(texture); }
            yield break;
        }

        private IEnumerator SdThemesV17()
        {
            var catalog = DataManager.LoadStageFigureDataList();
            string[] keys = { "MURMILLO", "HOPLOMACHUS", "THRAEX", "RETIARIUS", "SECUTOR", "DIMACHAERUS",
                "MARCELLUS", "SABINA", "SPARTACUS", "BERSERKER", "EINHAR", "VOLVA", "NORN", "RAGNAR", "THOR",
                "APOCALYPSE_GIANT", "FROST_GIANT", "VOID_SEED", "FROST_SEED", "VOID_PRISM_CRYO", "VOID_WOLF_CRYO",
                "VOID_BOAR_CRYO", "VOID_MONSTROUS_BIRD_CRYO", "VOID_MARKSMAN_CRYO", "VOID_VANGUARD_CRYO",
                "VOID_SCOUT", "ABYSS_HUNTER", "VOID_SLAUGHTERER", "HIPPOCAMPUS", "ABYSS_HORROR", "SIREN", "SCYLLA" };
            float[] heights = { 238, 238, 238, 238, 238, 238, 245, 245, 270, 230, 230, 230, 230, 245, 270,
                  290, 330, 250, 287.5f, 215, 205, 190, 225, 240, 265, 250, 225f, 250, 250, 287.5f, 230, 287.5f };
            // 상어 SD 표시 배율 .90에 맞춘 현행 프로필 기대 높이(250×.90).
            // 등록 시 현행 60_enemies에 32종 모두 없어 fa5dad77의 tier를 사용했다.
            var ranked = new HashSet<string> { "MURMILLO", "HOPLOMACHUS", "THRAEX", "RETIARIUS", "SECUTOR",
                "DIMACHAERUS", "MARCELLUS", "SABINA", "SPARTACUS", "RAGNAR", "THOR", "APOCALYPSE_GIANT",
                "FROST_GIANT", "FROST_SEED", "ABYSS_HORROR", "SCYLLA" };
            for (int i = 0; i < keys.Length; i++)
            {
                var data = catalog.figures.Single(p => p.sprite == keys[i] + "_STANDING").sd;
                data.Validate();
                SdSourceProfileCheck(data, "v17_" + keys[i]);
                bool crown = i <= 16 || keys[i] is "SIREN" or "SCYLLA";
                float rank = ranked.Contains(keys[i]) ? 1.15f : 1f;
                float pixels = StageLayout.BodyHeightPx * (crown ? SdFrameRig.CrownHeightScale : 1f) * rank * data.scale;
                RecordMechanic("sd_v17_profile_" + keys[i], "5프레임·좌향·정수리/top 경로·등급 포함 기준 높이(전투 미검사)",
                    $"crown={data.crownY}, top={data.topY}, scale={data.scale:R}, px={pixels:R}, rank={rank:R}",
                    data.prefix == keys[i] + "_SD" && data.facing == "left" && data.feetY == 1220f &&
                    (crown ? !float.IsNaN(data.crownY) && data.crownY >= data.topY : float.IsNaN(data.crownY)) &&
                    Mathf.Abs(pixels - heights[i]) < .001f &&
                    Enum.GetValues(typeof(SdFrameRig.Pose)).Cast<SdFrameRig.Pose>().All(pose => Resources.Load<Sprite>("Sprite/SD/" + data.prefix + "_" + pose) != null));
            }
            var seed = catalog.figures.Single(p => p.sprite == "VOID_SEED_STANDING").sd;
            var frost = catalog.figures.Single(p => p.sprite == "FROST_SEED_STANDING").sd;
            RecordMechanic("sd_v17_seed_ratio", "혹한의 씨앗 기준 표시 높이 ≥ 공허의 씨앗 ×1.15",
                $"void={seed.scale:R}, frost={frost.scale:R}, rank=1.15", frost.scale * 1.15f >= seed.scale * 1.15f);
            yield break;
        }

        private IEnumerator SdLegionV16(VerifyScenarioRequest config)
        {
            var catalog = DataManager.LoadStageFigureDataList();
            string[] keys = { "HASTATI", "PRINCIPES", "TRIARII", "CENTURION", "VELITES", "SCORPIO",
                "EQUITES", "OPTIO", "TRIBUNE", "AGRIPPA", "OCTAVIA", "CAESAR" };
            float[] heights = { 230, 230, 238, 238, 230, 230, 238, 238, 245, 0, 0, 270 };
            RecordMechanic("sd_v16_approach_default", "approach 생략 기본 true", new SdFrameData().approach.ToString(), new SdFrameData().approach);
            RecordMechanic("sd_v16_approach_catalog", "파싱된 전체 SD 중 CAESAR만 접근 이동 비활성",
                string.Join(",", catalog.figures.Where(p => p.sd != null && !p.sd.approach).Select(p => p.sprite)),
                catalog.figures.Count(p => p.sd != null && !p.sd.approach) == 1 &&
                catalog.figures.Single(p => p.sprite == "CAESAR_STANDING").sd.approach == false);
            for (int i = 0; i < keys.Length; i++)
            {
                var data = catalog.figures.Single(p => p.sprite == keys[i] + "_STANDING").sd;
                SdSourceProfileCheck(data, "v16_" + keys[i]);
                bool ally = keys[i] is "AGRIPPA" or "OCTAVIA";
                float rank = keys[i] == "CAESAR" ? 1.15f : 1f;
                float pixels = StageLayout.BodyHeightPx * SdFrameRig.CrownHeightScale * rank * data.scale;
                RecordMechanic("sd_v16_profile_" + keys[i], "5프레임·방향·정수리·등급 포함 기준 높이",
                    $"crown={data.crownY}, top={data.topY}, scale={data.scale:R}, px={pixels:R}",
                    !float.IsNaN(data.crownY) && data.crownY >= data.topY && data.facing == (ally ? "right" : "left") &&
                    data.approach == (keys[i] != "CAESAR") && (ally ? data.scale == 1f : Mathf.Abs(pixels - heights[i]) < .001f) &&
                    Enum.GetValues(typeof(SdFrameRig.Pose)).Cast<SdFrameRig.Pose>().All(pose => Resources.Load<Sprite>("Sprite/SD/" + data.prefix + "_" + pose) != null));
            }
            bool enabled = GameManager.Instance.enabled;
            float prior = Time.captureDeltaTime, speed = Time.timeScale;
            try
            {
                Time.captureDeltaTime = 1f / 60f;
                yield return S8Prepare(config);
                RecordMechanic("sd_v16_live_lineup", "요청한 적·두 아군의 실제 Stage 리그 생성",
                    string.Join(",", AliveEnemies().Select(u => u.ID)),
                    config.vfxEnemyIds.All(id => AliveEnemies().Any(u => u.ID == id && u.currentCell.Card.StageProxy?.Frames != null)) &&
                    new[] { 100, 101 }.All(id => AliveAllies().Any(u => u.ID == id && u.currentCell.Card.StageProxy?.Frames != null)));
                foreach (var unit in AliveAllies().Concat(AliveEnemies()))
                {
                    var rig = unit.currentCell.Card.StageProxy?.Frames;
                    if (rig == null || !keys.Any(k => rig.Profile.prefix == k + "_SD")) continue;
                    SdSourceCheck(rig);
                    RecordMechanic("sd_v16_facing_" + unit.ID, "진영에 맞는 SD 방향", rig.Profile.facing,
                        rig.Renderer.flipX == (unit.IsEnemy == (rig.Profile.facing == "right")));
                    // 현행 CAESAR kit.contact도 false다. HASTATI에 표시 옵션만 임시 적용해 필드 자체의 차단도 검사한다.
                    bool fixture = rig.Profile.prefix == "HASTATI_SD";
                    if (rig.Profile.approach && !fixture) continue;
                    var view = unit.currentCell.Card;
                    bool originalApproach = rig.Profile.approach;
                    if (fixture) rig.Profile.approach = false;
                    try
                    {
                        Vector3 origin = view.transform.position;
                        int callbacks = 0, destinations = 0;
                        bool stationary = true;
                        IEnumerator Presentation()
                        {
                            for (int frame = 0; frame < 3; frame++)
                            {
                                stationary &= !view.IsContactMotion && Vector3.Distance(origin, view.transform.position) < .0001f;
                                yield return null;
                            }
                            callbacks++;
                        }
                        yield return CardMotion.ContactSequence(unit, AliveAllies().First(), Presentation());
                        yield return CardMotion.ContactSequenceAt(unit, () => { destinations++; return origin + Vector3.right * 10f; }, Presentation());
                        RecordMechanic("sd_v16_stationary_" + unit.ID, "approach=false: ContactSequence/At 이동 없이 연출 각각 1회 완료",
                            $"callbacks={callbacks}, destinations={destinations}, delta={Vector3.Distance(origin, view.transform.position):R}",
                            view.CanApproachContact && stationary && callbacks == 2 && destinations == 0 && !view.IsContactMotion &&
                            Vector3.Distance(origin, view.transform.position) < .0001f &&
                            (!fixture || (Codes.Restored.RestoredEnemyKit.Find(unit)?.contact == true && unit.VfxClass == "saber")));
                    }
                    finally { rig.Profile.approach = originalApproach; }
                }
                yield return CaptureStill("legion_v16_registered");
            }
            finally
            {
                GameManager.Instance.DebugResetBattle(); GameManager.Instance.enabled = enabled;
                Time.captureDeltaTime = prior; Time.timeScale = speed;
            }
        }

        // 등록 fixture는 실제 행동과 피해/사망을 관측하고, 전체화면 촬영도 결과에 남긴다.
        private IEnumerator SdRegisteredEnemies(VerifyScenarioRequest config)
        {
            bool enabled = GameManager.Instance.enabled;
            float prior = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            yield return S8Prepare(config, startRound: true);
            var game = GameManager.Instance;
            var foes = AliveEnemies().ToArray();
            var rigs = foes.ToDictionary(u => u, u => u.currentCell.Card.StageProxy.Frames);
            var steps = new Dictionary<int, int>();
            var sequences = new HashSet<int>();
            var seen = new HashSet<string>();
            var dead = new HashSet<int>();
            void Observe(SdFrameRig rig, SdFrameRig.Pose pose)
            {
                if (!rigs.Values.Contains(rig)) return;
                int id = rig.UnitId;
                steps.TryGetValue(id, out int step);
                if (pose == SdFrameRig.Pose.WINDUP) steps[id] = 1;
                else if (pose == SdFrameRig.Pose.STRIKE && step == 1) steps[id] = 2;
                else if (pose == SdFrameRig.Pose.IDLE && step == 2) { sequences.Add(id); steps[id] = 0; }
                if (seen.Add(id + "_" + pose)) SdRenderPose(rig, rig.Renderer, pose);
                SdFeetCheck(rig, "enemy_" + pose, true);
            }
            void Died(Unit unit, Unit attacker)
            {
                if (rigs.TryGetValue(unit, out var rig) && rig != null && rig.CurrentPose == SdFrameRig.Pose.DOWN)
                    dead.Add(rig.UnitId);
            }
            SdFrameRig.PoseChanged += Observe; Unit.AnyUnitDied += Died;
            try
            {
                foreach (var ally in AliveAllies()) YvBoostEnemy(ally);
                yield return CaptureStill("registered_enemy_lineup");
                foreach (var unit in foes)
                {
                    var rig = rigs[unit];
                    RecordMechanic("sd_enemy_registered_" + unit.ID, "실제 적 SD 좌향·좌향 원본 무반전/우향 공용 원본 반전·단일 렌더러", rig?.Profile.prefix,
                        rig != null && rig.Renderer.flipX == (rig.Profile.facing != "left") && !unit.currentCell.Card.StageProxy.Head.enabled && unit.currentCell.Card.PortraitRenderer == rig.Renderer);
                    if (rig == null) continue;
                    SdSourceCheck(rig); Observe(rig, rig.CurrentPose);
                    Vector3 Pixel(float x, float y)
                    {
                        var s = rig.Renderer.sprite;
                        return rig.Renderer.transform.TransformPoint(new Vector3((x / 1024f - .5f) * s.bounds.size.x * (rig.Renderer.flipX ? -1f : 1f), (.5f - y / 1280f) * s.bounds.size.y));
                    }
                    float anchorError = new[] { Vector3.Distance(Pixel(rig.Profile.head.x, rig.Profile.head.y), rig.HeadWorld), Vector3.Distance(Pixel(rig.Profile.chest.x, rig.Profile.chest.y), rig.ChestWorld), Vector3.Distance(Pixel(rig.Profile.hand.x, rig.Profile.hand.y), rig.HandWorld) }.Max();
                    RecordMechanic("sd_enemy_anchors_" + unit.ID, "좌향 렌더러의 머리/몸/손 접점과 리그 앵커 일치", anchorError.ToString("R"), anchorError < .0001f && VfxSpace.CastPoint(unit, null) == rig.HandWorld);
                    yield return NordAction(unit, ActionScheduler.ActionKind.Normal, scheduler =>
                    {
                        foreach (var u in AliveAllies().Concat(AliveEnemies())) u.ClearUltimateResource();
                        scheduler.AdvanceAction(unit, 1);
                    });
                    yield return EndOfFrame;
                    RecordMechanic("sd_enemy_sequence_" + unit.ID, "실제 일반행동 WINDUP→STRIKE→IDLE", unit.UnitName, sequences.Contains(unit.ID));
                    var attacker = AliveAllies().First();
                    float hitAt = Time.time;
                    unit.TakeDamage(new DamageContext(attacker, 7, BaseEnums.CodeType.Normal, new List<int> { DamageTag.TrueDamage }, false));
                    yield return new WaitForSeconds(.25f);
                    RecordMechanic("sd_enemy_hit_hold_" + unit.ID, "실제 피해 후0.25초 HIT 유지", $"{rig.CurrentPose}, elapsed={Time.time - hitAt:R}, frame={Time.frameCount}", rig.CurrentPose == SdFrameRig.Pose.HIT);
                    yield return new WaitForSeconds(.20f);
                    // 코루틴은 LateUpdate보다 먼저 재개된다. 게임 시간을 더 보내지 않고 같은 프레임의 포즈 반영 뒤 검사한다.
                    yield return EndOfFrame;
                    RecordMechanic("sd_enemy_hit_idle_" + unit.ID, "실제 피해 후0.42초 경과 IDLE", $"{rig.CurrentPose}, elapsed={Time.time - hitAt:R}, frame={Time.frameCount}", rig.CurrentPose == SdFrameRig.Pose.IDLE);
                    int id = unit.ID;
                    int attempts = 0;
                    while (unit.isActive && unit.HpCurr > 0 && attempts < 3)
                    {
                        attempts++;
                        unit.TakeDamage(new DamageContext(attacker, unit.HpMax * 10, BaseEnums.CodeType.Normal, new List<int> { DamageTag.TrueDamage }, false));
                        bool survived = unit.isActive && unit.HpCurr > 0;
                        RecordMechanic($"sd_enemy_lethal_{id}_{attempts}", "실제 부활은 생존HIT·소모 뒤 실제 사망DOWN", $"survived={survived}, pose={rig.CurrentPose}",
                            rig.CurrentPose == (survived ? SdFrameRig.Pose.HIT : SdFrameRig.Pose.DOWN));
                        if (survived) yield return new WaitForSeconds(.45f);
                    }
                    RecordMechanic("sd_enemy_death_" + id, "실제 치사 피해·사망 사건의 DOWN", rig.CurrentPose.ToString(), dead.Contains(id) && !unit.isActive && rig.CurrentPose == SdFrameRig.Pose.DOWN);
                    yield return new WaitForSeconds(.7f);
                }
                RecordMechanic("sd_enemy_pose_coverage", "적 전원 5포즈 실제 선택 렌더러 촬영", string.Join(",", seen.OrderBy(x => x)), seen.Count == foes.Length * 5);
            }
            finally
            {
                SdFrameRig.PoseChanged -= Observe; Unit.AnyUnitDied -= Died;
                game.ActionScheduler.EndRound(); game.gameState = BaseEnums.GameState.Preparation; game.enabled = enabled;
                Time.captureDeltaTime = prior; Time.timeScale = 1f;
            }
        }

        private IEnumerator SdRegisteredTheme(VerifyScenarioRequest config)
        {
            yield return PrepareStage(config, Stage(config, 8), startBattle: true, allyInvincible: false, enemyInvincible: false);
            var game = GameManager.Instance;
            int actions = 0; void End(Unit unit, ActionScheduler.ActionKind kind) => actions++;
            ActionScheduler.AnyActionFinished += End;
            try
            {
                var foes = AliveEnemies().ToArray();
                RecordMechanic("sd_theme_lineup_" + config.vfxThemeId, "실제 테마 패턴·전용 SD 적 편성", string.Join(",", foes.Select(u => u.ID)), game.RoundManager.CurrentThemeId == config.vfxThemeId && foes.Length > 0 && foes.All(u => u.currentCell.Card.StageProxy.Frames != null));
                yield return WaitUnscaled(.4f); yield return CaptureStill("registered_party_" + config.vfxThemeId);
                float deadline = Time.realtimeSinceStartup + 30f;
                while (actions < 3 && game.gameState == BaseEnums.GameState.RoundInProgress && Time.realtimeSinceStartup < deadline) yield return null;
                RecordMechanic("sd_theme_battle_" + config.vfxThemeId, "실제 Stage 전투 행동3개 이상", actions.ToString(), actions >= 3 && VisualModeState.Current == VisualMode.Stage);
                yield return CaptureStill("registered_combat_" + config.vfxThemeId);
            }
            finally { ActionScheduler.AnyActionFinished -= End; game.DebugResetBattle(); }
        }

        private IEnumerator SdTemporaryAssignments(VerifyScenarioRequest config)
        {
            yield return S8Prepare(config);
            var grid = GridManager.Instance;
            var profiles = DataManager.LoadStageFigureDataList().figures.Where(p => p.sd != null).ToDictionary(p => p.sprite);
            var roster = DataManager.LoadUnitDataList().units.Where(d => !string.IsNullOrWhiteSpace(d.standing) &&
                profiles.TryGetValue(d.standing, out var p) && p.sd.prefix != d.standing.Replace("_STANDING", "_SD")).ToArray();
            void Check(Unit unit)
            {
                var view = unit.currentCell.Card;
                var figure = view.StageProxy;
                var rig = figure?.Frames;
                var expected = profiles[DataManager.LoadUnitDataList().units.Single(d => d.id == unit.ID).standing].sd;
                var frames = Enum.GetValues(typeof(SdFrameRig.Pose)).Cast<SdFrameRig.Pose>()
                    .Select(pose => Resources.Load<Sprite>("Sprite/SD/" + expected.prefix + "_" + pose)).ToArray();
                RecordMechanic("sd_temporary_" + unit.ID, "donor 5프레임·동일 측정값·단일 실제 렌더러·정상 셰이더·프록시 없음",
                    $"{unit.UnitName}|{expected.prefix}|{rig?.Renderer.sprite.name}|frames={frames.Count(s => s != null)}",
                    rig != null && !figure.Head.enabled && view.PortraitRenderer == rig.Renderer && rig.Renderer.enabled &&
                    rig.Renderer.sprite.name == expected.prefix + "_IDLE" && JsonUtility.ToJson(rig.Profile) == JsonUtility.ToJson(expected) &&
                    frames.All(s => s != null && s.texture != null) && rig.Renderer.sharedMaterial.shader.isSupported &&
                    rig.Renderer.sharedMaterial.shader.name == "NeverTheLast/StageFigureSlice");
                if (rig != null) SdRenderPose(rig, rig.Renderer, rig.CurrentPose);
            }
            yield return EndOfFrame;
            foreach (var unit in AliveAllies()) Check(unit);
            yield return CaptureStill("temporary_mixed_battle_5v5");
            for (int offset = 0; offset < roster.Length; offset += 5)
            {
                foreach (var unit in grid.heroList.ToArray()) grid.RetireUnit(unit);
                yield return null;
                for (int i = 0; i < 5 && offset + i < roster.Length; i++)
                    grid.SpawnUnit(i < 3 ? -1 : -2, i < 3 ? i + 1 : i - 2, false, roster[offset + i].id, playEntry: false);
                grid.RefreshFieldLayout();
                yield return grid.WaitForFieldLayoutSettled();
                yield return EndOfFrame;
                foreach (var unit in AliveAllies()) Check(unit);
            }
            bool allRegistered = DataManager.LoadUnitDataList().units.All(d => !string.IsNullOrWhiteSpace(d.standing) &&
                profiles.TryGetValue(d.standing, out var profile) && Enum.GetValues(typeof(SdFrameRig.Pose)).Cast<SdFrameRig.Pose>()
                    .All(pose => Resources.Load<Sprite>("Sprite/SD/" + profile.sd.prefix + "_" + pose) != null));
            RecordMechanic("sd_temporary_catalog", "10_units 전체 아군 SD 연결·임시 목록 확인(전체 전용이면0명)",
                $"temporary={string.Join(",", roster.Select(d => d.id))}, allRegistered={allRegistered}", allRegistered);
        }

        // 기존 아군 한 명의 상태만 읽는 별도 표시 리그로 기획 동료의 포즈 전환을 검사한다.
        private IEnumerator SdCatalogPreview()
        {
            var catalog = DataManager.LoadStageFigureDataList();
            catalog.Validate();
            var profiles = catalog.figures.Where(p => p.sd != null).ToDictionary(p => p.sprite);
            var prefixes = new HashSet<string>(profiles.Values.Select(p => p.sd.prefix));
            for (int heads = 1; heads < 6; heads++) prefixes.Add($"SCYLLA_H{heads}_SD");
            var poses = Enum.GetValues(typeof(SdFrameRig.Pose)).Cast<SdFrameRig.Pose>().ToArray();
            var missing = new List<string>();
            foreach (string prefix in prefixes)
            {
                foreach (var pose in poses)
                {
                    string key = prefix + "_" + pose;
                    if (Resources.Load<Sprite>("Sprite/SD/" + key) == null) missing.Add(key);
                }
            }
            RecordMechanic("sd_catalog_preview", "전체 SD 5동작 로드",
                $"{prefixes.Count}세트 · 누락 {missing.Count}장 {string.Join(", ", missing)}", missing.Count == 0);

            Unit actor = AliveAllies().First(u => !u.isControlled);
            var root = new GameObject("SdCatalogPreview") { hideFlags = HideFlags.HideAndDontSave };
            var child = new GameObject("Body");
            child.transform.SetParent(root.transform, false);
            var body = child.AddComponent<SpriteRenderer>();
            var rig = root.AddComponent<SdFrameRig>();
            var material = new Material(Resources.Load<Shader>("Shaders/StageFigureSlice"));
            body.sharedMaterial = material;
            try
            {
                foreach (var key in new[] { "LAVOISIER", "BRADAMANTE", "ASCLEPIUS", "SKADI" })
                {
                    var data = profiles[key + "_STANDING"].sd;
                    SdSourceProfileCheck(data, key);
                    bool ready = rig.Configure(data, actor, body, 2.5f, false);
                    RecordMechanic("sd_preview_" + key, "전용 5동작과 우향 앵커", data.prefix,
                        ready && data.prefix == key + "_SD" && data.facing == "right" &&
                        body.sprite.name == data.prefix + "_IDLE" && rig.HeadWorld.y > rig.ChestWorld.y &&
                        rig.ChestWorld.y > rig.FeetWorld.y && rig.HeadBounds.Contains(rig.HeadWorld));
                    if (!ready) continue;
                    foreach (var pose in poses)
                    {
                        switch (pose)
                        {
                            case SdFrameRig.Pose.WINDUP: rig.BeginContact(); break;
                            case SdFrameRig.Pose.STRIKE: rig.ContactImpact(); break;
                            case SdFrameRig.Pose.HIT: rig.EndContact(); rig.ObserveDamage(); break;
                            case SdFrameRig.Pose.DOWN: rig.ObserveDeath(); break;
                        }
                        RecordMechanic($"sd_pose_{key}_{pose}", "포즈 전환·전용 스프라이트", body.sprite.name,
                            rig.CurrentPose == pose && body.sprite.name == $"{data.prefix}_{pose}");
                        if (!Application.isBatchMode) SdRenderSelected(body, key, pose, preview: true);
                    }
                }
            }
            finally { Destroy(root); Destroy(material); }
            yield break;
        }

        private IEnumerator SdCatalogV1011(VerifyScenarioRequest config)
        {
            var game = GameManager.Instance;
            bool enabled = game.enabled;
            try
            {
                yield return S8Prepare(config);
                var profiles = DataManager.LoadStageFigureDataList().figures.Where(p => p.sd != null)
                    .GroupBy(p => p.sd.prefix).Select(g => g.First()).ToArray();
                foreach (var profile in profiles) SdSourceProfileCheck(profile.sd, profile.sd.prefix);
                foreach (var ally in AliveAllies()) SdSourceCheck(ally.currentCell.Card.StageProxy.Frames);
                RecordStageFigureChecks("catalog_v1011", Camera.main,
                    GridManager.Instance.heroList.Concat(GridManager.Instance.enemyList).Where(u => u.currentCell != null).Select(u => u.currentCell).Distinct().ToList());
                RecordMechanic("sd_catalog_v1011", "124 SD prefixes / 620 frames, full-canvas feet, strict YAML defaults", profiles.Length.ToString(), profiles.Length == 124);
                yield return CaptureStill("catalog_v1011");
            }
            finally { game.DebugResetBattle(); game.enabled = enabled; }
        }
        private IEnumerator SdDownFadeV11(VerifyScenarioRequest config)
        {
            var game = GameManager.Instance;
            bool enabled = game.enabled;
            float prior = Time.captureDeltaTime, speed = Time.timeScale;
            try
            {
                Time.captureDeltaTime = 1f / 60f; Time.timeScale = config.timeScale > 0 ? config.timeScale : 1f;
                yield return S8Prepare(config);
                var profiles = DataManager.LoadStageFigureDataList().figures;
                var flagged = profiles.Where(p => p.sd?.downFade == true).ToArray();
                RecordMechanic("sd_v11_flag", "SHI만 데이터 DOWN 페이드", string.Join(",", flagged.Select(p => p.sprite)),
                    flagged.Length == 1 && flagged[0].sprite == "SHI_STANDING");
                var shi = AliveAllies().Single(u => u.currentCell.Card.StageProxy.Frames.Profile.prefix == "SHI_SD");
                var rig = shi.currentCell.Card.StageProxy.Frames;
                var other = AliveAllies().First(u => u != shi).currentCell.Card.StageProxy.Frames;
                int actions = game.ActionScheduler.ActionCount;
                float started = Time.time;
                shi.Die(AliveEnemies().First());
                var remnant = FindObjectsByType<SdDownRemnant>(FindObjectsSortMode.None).SingleOrDefault(r => r.Owner == shi);
                RecordMechanic("sd_v11_down_start", "실제 사망 DOWN·사본 시작 알파1", $"pose={rig.CurrentPose}, alpha={remnant?.Renderer.color.a:R}",
                    rig.CurrentPose == SdFrameRig.Pose.DOWN && remnant != null && Mathf.Abs(remnant.Renderer.color.a - 1f) < .001f);
                if (remnant == null) yield break;
                var samples = new List<string>();
                int curveSamples = 0, heldSamples = 0;
                bool correct = true, paused = false, capturedMid = false, capturedEnd = false;
                float last = 1f;
                while (Time.time - started < 1.05f)
                {
                    yield return EndOfFrame;
                    float age = Time.time - started;
                    if (remnant == null) { correct = false; break; }
                    float alpha = remnant.Renderer.color.a;
                    // 기대식은 제품 함수 대신 직접 계산한다. 실제 선택 사망 사본을 매프레임 읽는다.
                    float expected = age >= .6f ? .35f : 1f - .65f * age / .6f;
                    correct &= Mathf.Abs(alpha - expected) < .003f && alpha <= last + .001f;
                    last = alpha;
                    if (age > 0 && age < .6f) curveSamples++;
                    if (age >= .6f) heldSamples++;
                    samples.Add($"{Time.frameCount}|{age:R}|{alpha:R}|{expected:R}");
                    if (!capturedMid && age >= .3f)
                    {
                        capturedMid = true;
                        yield return CaptureStill("shi_down_fade_mid");
                    }
                    if (!capturedEnd && age >= .6f)
                    {
                        capturedEnd = true;
                        yield return CaptureStill("shi_down_fade_end");
                    }
                    if (!paused && age >= .2f)
                    {
                        paused = true;
                        float activeSpeed = Time.timeScale; Time.timeScale = 0f;
                        float before = Time.time;
                        yield return WaitUnscaled(.15f); yield return EndOfFrame;
                        RecordMechanic("sd_v11_pause", "일시정지 중 DOWN 알파·시계 불변", $"alpha={remnant.Renderer.color.a:R}",
                            Mathf.Abs(remnant.Renderer.color.a - alpha) < .001f && Time.time == before);
                        Time.timeScale = activeSpeed;
                    }
                }
                RecordMechanic("sd_v11_curve", "0~0.6초 1→.35 단조감소·0.6초 이후 유지(공통퇴장0.56초 후에도 남음)",
                    string.Join("\n", samples), correct && curveSamples >= 3 && heldSamples >= 3);
                RecordMechanic("sd_v11_independent", "다른 SD 알파1·스케줄러 행동수 불변", $"other={other.Renderer.color.a:R}, actions={game.ActionScheduler.ActionCount}",
                    !other.Profile.downFade && Mathf.Abs(other.Renderer.color.a - 1f) < .001f && actions == game.ActionScheduler.ActionCount);
                bool revived = shi.ReviveAfterBattle();
                yield return EndOfFrame; yield return null;
                rig = shi.currentCell.Card.StageProxy.Frames;
                RecordMechanic("sd_v11_revive", "부활 후 사본 제거·IDLE 알파1", $"revived={revived}, pose={rig.CurrentPose}, alpha={rig.Renderer.color.a:R}",
                    revived && remnant == null && rig.CurrentPose == SdFrameRig.Pose.IDLE && Mathf.Abs(rig.Renderer.color.a - 1f) < .001f);
                shi.Die(AliveEnemies().First());
                yield return new WaitForSeconds(.7f);
                GridManager.Instance.OnRoundEnd();
                yield return null;
                RecordMechanic("sd_v11_round_cleanup", "라운드 종료로 반투명 사본 정리", FindObjectsByType<SdDownRemnant>(FindObjectsSortMode.None).Length.ToString(),
                    !FindObjectsByType<SdDownRemnant>(FindObjectsSortMode.None).Any());
                _activeLineup = null;
                game.enabled = true;
                yield return EnsureLineup(config);
                yield return S8Prepare(config);
                rig = AliveAllies().Single(u => u.currentCell.Card.StageProxy.Frames.Profile.prefix == "SHI_SD").currentCell.Card.StageProxy.Frames;
                RecordMechanic("sd_v11_restart", "새 전투 SHI IDLE·알파1·사본 없음", $"pose={rig.CurrentPose}, alpha={rig.Renderer.color.a:R}",
                    rig.CurrentPose == SdFrameRig.Pose.IDLE && Mathf.Abs(rig.Renderer.color.a - 1f) < .001f &&
                    !FindObjectsByType<SdDownRemnant>(FindObjectsSortMode.None).Any());
            }
            finally
            {
                game.DebugResetBattle(); game.enabled = enabled;
                Time.captureDeltaTime = prior; Time.timeScale = speed;
            }
        }

        private void SdSourceCheck(SdFrameRig rig)
        {
            SdSourceProfileCheck(rig.Profile, rig.BoundUnit.ID.ToString());
            SdFeetCheck(rig, "initial", true);
            var data = rig.Profile;
            if (!float.IsNaN(data.crownY))
            {
                var sprite = rig.Renderer.sprite;
                Vector3 Pixel(float y) => rig.Renderer.transform.TransformPoint(new Vector3(0,
                    (.5f - y / 1280f) * sprite.bounds.size.y, 0));
                float actual = Vector3.Distance(Pixel(data.feetY), Pixel(data.crownY));
                float expected = rig.GetComponent<StageFigure>().BodyWorldHeight * SdFrameRig.CrownHeightScale * data.scale;
                RecordMechanic("sd_crown_height_" + rig.UnitId, "실제 렌더러 발~정수리 높이=공통 높이×K×scale, 장식 topY 유지",
                    $"actual={actual:R}, expected={expected:R}, crown={data.crownY:R}, top={data.topY:R}",
                    Mathf.Abs(actual - expected) < .0001f && data.crownY >= data.topY &&
                    rig.HeadBounds.Contains(rig.HeadWorld));
            }
        }

        private void SdSourceProfileCheck(SdFrameData data, string key)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                foreach (SdFrameRig.Pose pose in Enum.GetValues(typeof(SdFrameRig.Pose)))
                {
                texture.LoadImage(File.ReadAllBytes(Path.Combine(Application.dataPath, "Resources/Sprite/SD", data.prefix+"_"+pose+".png")));
                var pixels = texture.GetPixels32(); int bottom = 0;
                // 괴조 두 원본의 생존 포즈만 지면 위로 부유한다. DOWN과 데이터 발 좌표는 지면을 유지한다.
                int maxX = texture.width;
                for (int y = 0; y < texture.height; y++) for (int x = 0; x < maxX; x++)
                    if (pixels[y*texture.width+x].a >= 129) bottom = Mathf.Max(bottom, texture.height-1-y);
                bool floating = pose != SdFrameRig.Pose.DOWN &&
                    (data.prefix == "VOID_MONSTROUS_BIRD_SD" || data.prefix == "VOID_MONSTROUS_BIRD_CRYO_SD");
                bool bottomValid = floating ? data.feetY == 1220f && bottom >= 1085 && bottom <= 1125 : Mathf.Abs(bottom-data.feetY)<=1;
                RecordMechanic("sd_source_feet_"+key+"_"+pose, "Unity에서 원본RGBA alpha≥129 하단·괴조 생존 포즈 부유 범위 재측정", $"{texture.width}×{texture.height}, measured={bottom}, data={data.feetY}, floating={floating}, x<{maxX}, errorPx={Mathf.Abs(bottom-data.feetY):R}",
                    texture.width == 1024 && texture.height == 1280 && bottomValid);
                }
            }
            finally { Destroy(texture); }
#if UNITY_EDITOR
            foreach (SdFrameRig.Pose pose in Enum.GetValues(typeof(SdFrameRig.Pose)))
            {
                string path = "Assets/Resources/Sprite/SD/" + data.prefix + "_" + pose + ".png";
                var importer = (UnityEditor.TextureImporter)UnityEditor.AssetImporter.GetAtPath(path);
                var settings = new UnityEditor.TextureImporterSettings(); importer.ReadTextureSettings(settings);
                var platform = importer.GetPlatformTextureSettings("Standalone");
                RecordMechanic("sd_import_"+key+"_"+pose, "Sprite·Center·FullRect·알파·밉맵끔·1024·BC7 HQ100", path,
                    Resources.Load<Sprite>("Sprite/SD/"+data.prefix+"_"+pose) != null && importer.textureType == UnityEditor.TextureImporterType.Sprite &&
                    importer.alphaIsTransparency && !importer.mipmapEnabled && importer.maxTextureSize == 1024 && settings.spriteAlignment == (int)SpriteAlignment.Center &&
                    settings.spriteMeshType == SpriteMeshType.FullRect && platform.overridden && platform.format == UnityEditor.TextureImporterFormat.BC7 && platform.compressionQuality == 100);
            }
#endif
        }

        private void SdFeetCheck(SdFrameRig rig, string tag, bool record)
        {
            if (rig == null) return;
            var sprite = rig.Renderer.sprite;
            Vector3 point = new((rig.Profile.faceX/1024f-.5f)*sprite.bounds.size.x,
                (.5f-rig.Profile.feetY/1280f)*sprite.bounds.size.y, 0f);
            if (rig.Renderer.flipX) point.x = -point.x;
            Vector3 foot = rig.Renderer.transform.TransformPoint(point);
            float error = Vector2.Distance(Camera.main.WorldToScreenPoint(foot), Camera.main.WorldToScreenPoint(rig.transform.position));
            if (record || error > 1f) RecordMechanic("sd_feet_"+tag+"_"+rig.UnitId+"_"+rig.CurrentPose,
                "프레임의 데이터 발 좌표=유닛 표시 원점(기존 몸체 모션 제외)±1px", error.ToString("F6"), error <= 1f);
        }

        private IEnumerator SdCapture(SdFrameRig rig, SdFrameRig.Pose pose, HashSet<string> seen)
        {
            string key = rig.UnitId+"_"+pose;
            if (seen.Contains(key) || rig.CurrentPose != pose) yield break;
            seen.Add(key);
            if (pose != SdFrameRig.Pose.DOWN) SdRenderPose(rig, rig.Renderer, pose);
            SdFeetCheck(rig, "capture", true);
            var bounds = rig.Renderer.bounds;
            if (pose == SdFrameRig.Pose.DOWN)
            {
                var ghost = FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None).FirstOrDefault(r => r.sprite != null && r.sprite.name == rig.Profile.prefix+"_DOWN");
                if (ghost != null) bounds = ghost.bounds;
            }
            Vector3 min = Camera.main.WorldToScreenPoint(bounds.min), max = Camera.main.WorldToScreenPoint(bounds.max);
            RecordMechanic("sd_capture_"+key, "실제 Unity 화면 크롭 영역(좌하단xy)", $"{min.x:F3},{min.y:F3},{max.x-min.x:F3},{max.y-min.y:F3}", true);
            yield return CaptureStill("pose_"+key);
        }

        // 실제 행동에서 선택된 렌더러를 단독 촬영한다. 포즈/재질/색을 지정하거나 원본 PNG를 합성하지 않는다.
        private void SdRenderPose(SdFrameRig rig, SpriteRenderer renderer, SdFrameRig.Pose pose)
            => SdRenderSelected(renderer, rig.UnitId.ToString(), pose);

        private void SdRenderSelected(SpriteRenderer renderer, string key, SdFrameRig.Pose pose, string category = "sd_frames", bool preview = false)
        {
            string directory = Path.Combine(_requestDirectory, "diagnostics", category, _sdCaptureSession);
            string path = Path.Combine(directory, $"{key}_{pose}.png");
            if (!preview && File.Exists(path)) return;
            var go = new GameObject("SdVerifyCamera") { hideFlags = HideFlags.HideAndDontSave };
            var camera = go.AddComponent<Camera>();
            int layer = renderer.gameObject.layer;
            RenderTexture active = RenderTexture.active;
            var target = RenderTexture.GetTemporary(400, 500, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(400, 500, TextureFormat.RGBA32, false);
            try
            {
                camera.CopyFrom(Camera.main); camera.enabled = false;
                camera.targetTexture = target; camera.cullingMask = 1 << 31;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.055f,.085f,.14f,1f);
                camera.orthographic = true;
                camera.orthographicSize = renderer.sprite.bounds.size.y * Mathf.Abs(renderer.transform.lossyScale.y) * .53f;
                camera.aspect = .8f;
                camera.transform.rotation = renderer.transform.rotation;
                camera.transform.position = renderer.bounds.center - camera.transform.forward * 20f;
                renderer.gameObject.layer = 31;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0,0,400,500),0,0); pixels.Apply();
                if (preview)
                {
                    Capture($"sd_catalog_{key}_{pose}", renderedPixels: pixels);
                    return;
                }
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(path, pixels.EncodeToPNG());
                RecordMechanic("sd_render_"+key+"_"+pose, "실제 포즈 렌더러 단독 Unity 촬영(위치·몸체 모션은 카메라가 추적)", path, true);
            }
            finally
            {
                renderer.gameObject.layer = layer; RenderTexture.active = active;
                camera.targetTexture = null; RenderTexture.ReleaseTemporary(target);
                Destroy(pixels); Destroy(go);
            }
        }
    }
}
#endif
