using BaseClasses;
using Codes.Normal;
using Codes.Passive;
using Codes.Special;
using Codes.Ultimate;
using Codes.Restored;
using Codes.Checkpoints;

namespace Codes.Base
{
  /// <summary>
  /// 숫자 ID를 코드 클래스로 잇는다. 슬롯마다 네임스페이스가 따로라 특성 201과
  /// 궁극기 201은 무관하다 — 스위치도 슬롯마다 하나씩이다.
  ///
  /// 2026-09 전면 개편으로 옛 캐릭터 · 적의 코드는 전부 걷어냈다. 캐릭터를 하나씩
  /// 다시 만들면서 여기에 한 줄씩 되돌려 넣는다. ID 규칙은 Detail_11 §1.5를 따른다 —
  /// 아군 일반 · 궁극기는 유닛 ID와 같고, 고유 특성은 유닛 ID + 200, 적 공용은 1000번대다.
  /// </summary>
  public static class CodeFactory
  {
    /// <summary>
    /// 만든 코드에 요청한 ID를 새긴다. 코드 클래스는 제 ID를 모르므로
    /// <b>ID는 여기서만 정확히 알 수 있다.</b> 화면이 `20_codes.yaml`의 설명을 찾을 때 쓴다.
    /// </summary>
    private static T Tag<T>(T code, int codeId) where T : Code
    {
      if (code != null) code.CatalogId = codeId;
      return code;
    }

    public static PassiveCode CreatePassiveCode(int codeId, PassiveCodeContext context)
      => Tag(BuildPassive(codeId, context), codeId);

    private static PassiveCode BuildPassive(int codeId, PassiveCodeContext context)
    {
      return codeId switch
      {
        34164 or 34166 => new Codes.Command.CommandWeaveGardenTrait(context, codeId),
        34100 or 34101 => new Codes.Command.CommandFleetTrait(context, codeId),
        34165 or 34168 => new Codes.Command.CommandPhase4Trait(context, codeId),
        34044 => new Codes.Command.CommandPhase3Trait(context),
        34167 => new Codes.Command.CommandDotFeast(context),
        34001 or 34003 or 34004 or 34064 or 34081 or 34082 or 34160 => new Codes.Command.CommandTrait(context, codeId),
        300 => new AgrippaUnsinkableFormation(context),
        301 => new OctaviaEncirclement(context),
        221 => new TheseusReturningWave(context),
        364 => new NephthysPoisonGarden(context),
        365 => new AtalantePoisonHunt(context),
        366 => new NeithCatalyticWeave(context),
        367 => new EreshkigalUnderworldFeast(context),
        368 => new NicolTeslaGenerator(context),
        240 => new AmaterasuRisingSun(context),
        362 => new AstolfoTravelKit(context),
        363 => new EbisuSharedFortune(context),
        Checkpoint48.CommandId => new VoidLegionCommand(context),
        23004 => new CaesarLegion(context),
        23003 => new ColosseumResolve(context),
        21160 or 21161 or 21162 or 21164 or 21165 or 21166 or 23091 or 23092 => new JapanEnemyTrait(context),
        21142 or 21143 or 21144 or 21145 or 21146 or 22071 or 23090 => new OdysseyEnemyTrait(context),
        21034 or 21038 => new LegionOfficerAura(context),
        >= 21000 and <= 24000 => new RestoredEnemyPassive(context),
        225 => new OrpheusCheatedDeath(context),
        210 => new ShakespeareLanguage(context),
        324 => new ThothLivingRecords(context),
        323 => new SetDesertBlood(context),
        325 => new IsisThreefoldGuard(context),
        320 => new HorusShatteringHorizon(context),
        222 => new OrionSirius(context),
        283 => new SkadiFrostMantle(context),
        201 => new SeiBigBang(context),              // 세이 — 빅뱅
        202 => new ShiFinalVerse(context),            // 시 — 멸망의 시
        204 => new GaudiSagradaFamilia(context),
        203 => new SabahDebuffHunter(context),         // 사바흐 — 빈틈 포착
        207 => new JeanIronSanction(context),          // 잔 — 철권제재
        220 => new PygmalionGalatea(context),         // 피그말리온 — 갈라테아
        244 => new HimikoBlaze(context),
        245 => new TsukuyomiNight(context),
        360 => new MarieSupply(context),
        361 => new NapoleonOrders(context),           // 나폴레옹 — 대육군의 지휘
        281 => new SurtrLastEmber(context),
        282 => new FreyaGentleHands(context),
        280 => new LokiUnboundWolf(context),          // 로키 — 풀려난 늑대
        260 => new ChandraNishakara(context),         // 찬드라 — 니샤카라
        261 => new YamaDeathVerdict(context),         // 야마 — 죽음의 선고
        262 => new AgniBurnToTheEnd(context),         // 아그니 — 끝까지 태워 주지
        263 => new IndraDevaKing(context),            // 인드라 — 데바의 왕
        264 => new VayuTailwind(context),             // 바유 — 바람이 남긴 길
        400 => new MansaRoyalWarrant(context),
        420 => new IshtarGoldenMagazine(context),
        265 => new KuberaPatronage(context),          // 쿠베라 — 재보천의 후원
        266 => new VarunaLawLevee(context),           // 바루나 — 법이 만든 제방
        267 => new SuryaExecution(context),        // 수리야 — 종언 표식
        321 => new AnubisSoulHarvest(context),        // 아누비스 — 영혼 수확
        380 => new UchiTaoist(context),               // 우치 — 도사란 무엇인가
        322 => new BastetReliableGuard(context),      // 바스테트 — 든든한 경호대가 있다고!
        // 보상 코드 500~999는 표(20_codes.yaml) 기반 팩토리가 받는다(Detail_17).
        >= RewardCodeCatalog.MinId and <= RewardCodeCatalog.MaxId
          => Codes.Passive.Reward.RewardCodeFactory.Create(codeId, context),
        _ => null,
      };
    }

    public static NormalCode CreateNormalCode(int codeId, NormalCodeContext context)
      => Tag(BuildNormal(codeId, context), codeId);

    private static NormalCode BuildNormal(int codeId, NormalCodeContext context)
    {
      return codeId switch
      {
        30045 or 30046 or 30047 or 30025 or 30026 or 30027 or 30660 or 30661 or 30640 or 30641 or 30101 or 30102 or 30100 or 30902 or 30650 or 30680 or 30681 or 30682 or 30440 or 30441 or 30442 or 30670 or 30671 or 30672 or 30010 or 30011 or 30040 or 30041 or 30064 or 30065 or 30066 or 30084 or 30160 or 30161 or 30900 or 30901 => new Codes.Command.CatalogNormal(context, codeId),
        100 => new AgrippaReorganize(context),
        101 => new OctaviaRisingTide(context),
        21 => new TheseusSeaCleaver(context),
        164 => new NephthysPoisonSeed(context),
        165 => new AtalanteHuntingArrow(context),
        166 => new NeithThunderArrow(context),
        167 => new EreshkigalUnendingWound(context),
        168 => new NicolAlternatingMotor(context),
        40 => new AmaterasuSunVolley(context),
        162 => new AstolfoProvokingHorn(context),
        163 => new EbisuLuckyCast(context),
        Checkpoint48.CommandId => new VoidLegionStrike(context),
        Checkpoint48.EscortShotId => new VoidPunisherShot(context),
        >= 11020 and <= 11025 or 12004 or 13003 => new ColosseumNormal(context),
        >= 11000 and <= 14000 => new RestoredEnemyNormal(context),
        25 => new OrpheusMelody(context),
        10 => new ShakespeareInspiration(context),
        124 => new ThothLifeScript(context),
        123 => new SetBloodStrike(context),
        125 => new IsisWovenShield(context),
        120 => new HorusStarbreaker(context),
        22 => new OrionHunt(context),
        83 => new SkadiSnowHunt(context),
        1 => new SeiGroundLeveling(context),         // 세이 — 땅고르기
        2 => new ShiGhostSlash(context),              // 시 — 귀참
        4 => new GaudiNormalAttack(context),
        30003 => new Codes.Command.CommandStrike(context, 30003),
        30004 => new Codes.Command.CommandStrike(context, 30004),
        30005 => new Codes.Command.CommandStrike(context, 30005),
        30081 => new Codes.Command.CommandStrike(context, 30081),
        30082 => new Codes.Command.SurtrCommandUtility(context, false),
        30083 => new Codes.Command.SurtrCommandUtility(context, true),
        3 => new SabahLightningSlash(context),        // 사바흐 — 검격 / 번개 베기
        7 => new JeanHolyStrike(context),              // 잔 — 신성한 일격
        20 => new PygmalionEmber(context),            // 피그말리온 — 불씨
        44 => new HimikoEmber(context),
        45 => new TsukuyomiMoonShot(context),
        160 => new MarieIceShot(context),
        161 => new NapoleonCommandShot(context),      // 나폴레옹 — 포격 지점 지정(피해 없는 지휘)
        81 => new SurtrEmberBlade(context),
        82 => new FreyaRestoringLight(context),
        80 => new LokiTrickWind(context),             // 로키 — 기만의 칼바람
        60 => new ChandraSachi(context),              // 찬드라 — 샤친
        61 => new YamaRollOfDeathLightning(context),  // 야마 — 명부의 낙뢰
        62 => new AgniEmberFist(context),             // 아그니 — 불씨를 다지는 주먹
        63 => new IndraThunderbolt(context),          // 인드라 — 뇌정
        64 => new VayuGust(context),                  // 바유 — 돌풍
        200 => new MansaRoyalShield(context),
        220 => new IshtarVenusShot(context),
        65 => new KuberaCoinToss(context),            // 쿠베라 — 금화 투척
        66 => new VarunaSacredRope(context),          // 바루나 — 금줄
        67 => new SuryaNameBullet(context),           // 수리야 — 이름을 부르는 탄환
        121 => new AnubisHeartScale(context),         // 아누비스 — 심장의 저울
        180 => new UchiCloneArt(context),             // 우치 — 분신술
        UchiCloneStrike.CodeId => new UchiCloneStrike(context), // 소환수 — 분신 일격(500번대)
        FenrirClaw.CodeId => new FenrirClaw(context),           // 소환수 — 펜리르의 발톱(501)
        ThothScribeHeal.CodeId => new ThothScribeHeal(context),
        IsisGuardianStrike.CodeId => new IsisGuardianStrike(context),
        122 => new BastetCatPunch(context),            // 바스테트 — 냥냥펀치
        EnemyBasicNormalIds.Charge => new EnemyCharge(context),
        EnemyBasicNormalIds.Shot => new EnemyShot(context),
        _ => null,
      };
    }

    public static SpecialCode CreateSpecialCode(int codeId, SpecialCodeContext context)
      => Tag(BuildSpecial(codeId, context), codeId);

    private static SpecialCode BuildSpecial(int codeId, SpecialCodeContext context)
    {
      return codeId switch
      {
        33064 => new Codes.Command.VayuWandering(context),
        60 => new ChandraChangya(context),            // 찬드라 — 창야
        61 => new YamaDeathRound(context),            // 야마 — 죽음의 순회
        62 => new AgniFirstToBurn(context),           // 아그니 — 제일 먼저 태울 곳
        63 => new IndraVajra(context),                // 인드라 — 바즈라
        64 => new VayuEyeOfTyphoon(context),          // 바유 — 태풍의 눈
        65 => new KuberaGoldRush(context),            // 쿠베라 — 골드 러쉬
        67 => new SuryaSunsetVolley(context),
        66 => new VarunaOverflowingJudgment(context), // 바루나 — 넘치는 판결
        161 => new NapoleonGrandVolley(context),      // 나폴레옹 — 일제 사격
        _ => null,
      };
    }

    public static UltimateCode CreateUltimateCode(int codeId, UltimateCodeContext context)
      => Tag(BuildUltimate(codeId, context), codeId);

    private static UltimateCode BuildUltimate(int codeId, UltimateCodeContext context)
    {
      return codeId switch
      {
        31045 => new Codes.Command.CommandMoonPact(context),
        31025 or 31164 or 31166 or 31100 or 31101 or 31165 or 31168 or 31044 or 31167 or 31001 or 31004 or 31064 or 31082 or 31160 => new Codes.Command.CatalogUltimate(context, codeId),
        100 => new AgrippaWinningPosition(context),
        101 => new OctaviaClosingHorizon(context),
        21 => new TheseusReturningCurrent(context),
        164 => new NephthysClosedGarden(context),
        165 => new AtalanteHuntingSeason(context),
        166 => new NeithThunderWeave(context),
        167 => new EreshkigalReturnHome(context),
        168 => new NicolThunderGrid(context),
        162 => new AstolfoReturnGift(context),
        163 => new EbisuSafeHarbor(context),
        40 => new AmaterasuDaybreak(context),
        Checkpoint48.CommandId => new VoidLegionAdvance(context),
        >= 11020 and <= 11025 or 12004 or 13003 => new ColosseumUltimate(context),
        >= 11000 and <= 14000 => new RestoredEnemyUltimate(context),
        25 => new OrpheusLament(context),
        10 => new ShakespeareQuestion(context),
        124 => new ThothScribe(context),
        123 => new SetCrimsonDesert(context),
        125 => new IsisStellarProcession(context),
        120 => new HorusSolarRelease(context),
        22 => new OrionStarPiercer(context),
        83 => new SkadiIcicleSpike(context),
        1 => new SeiSongOfGenesis(context),          // 세이 — 창세의 노래
        2 => new ShiFinalBell(context),               // 시 — 만종
        4 => new GaudiImmortalLegacy(context),
        30003 => new Codes.Command.CommandUltimate(context, false),
        30081 => new Codes.Command.CommandUltimate(context, true),
        3 => new SabahAzrael(context),                // 사바흐 — 아즈라엘
        7 => new JeanTensionRising(context),          // 잔 — 텐션 오르는데!
        20 => new PygmalionSharpThorns(context),      // 피그말리온 — 날카로운 가시
        44 => new HimikoBlazeFocus(context),
        45 => new TsukuyomiMoonlitPact(context),
        160 => new MarieEmergencySupply(context),
        161 => new NapoleonGrandBattery(context),     // 나폴레옹 — 아우스터리츠의 태양
        81 => new SurtrRagnarok(context),
        82 => new FreyaBrisingamen(context),
        80 => new LokiTwilight(context),              // 로키 — 신들의 황혼
        60 => new ChandraSoma(context),               // 찬드라 — 소마
        61 => new YamaLastArrival(context),           // 야마 — 언젠가 다다를 마지막
        62 => new AgniRaiseTheStakes(context),        // 아그니 — 내가 판을 키워 주지
        63 => new IndraGathering(context),            // 인드라 — 팔방의 소집
        64 => new VayuStorm(context),                 // 바유 — 만류의 회랑
        200 => new MansaGoldenProcession(context),
        220 => new IshtarRoyalBarrage(context),
        65 => new KuberaTreasury(context),            // 쿠베라 — 복리의 보고
        66 => new VarunaUnderSameLaw(context),        // 바루나 — 동일한 법 아래
        67 => new SuryaNoEscape(context),             // 수리야 — 도망칠 곳은 없어
        121 => new AnubisBookOfTheDead(context),      // 아누비스 — 사자의 서
        180 => new UchiManchunhwau(context),          // 우치 — 만천화우
        122 => new BastetOneMoreHit(context),          // 바스테트 — 미운 놈 한 대 더 때리기
        EnemyBasicUltimateIds.Smash => new EnemySmash(context),
        EnemyBasicUltimateIds.Volley => new EnemyVolley(context),
        EnemyBasicUltimateIds.GroundBreaker => new EnemyGroundBreaker(context),
        EnemyBasicUltimateIds.VoidBreath => new EnemyVoidBreath(context),
        _ => null,
      };
    }
  }
}
