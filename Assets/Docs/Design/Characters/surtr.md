# 수르트 · ID 81

최종 갱신: **2026-12-12** · 🔸 검증 필요

**마셜 1 → 가디언 추천 · 근거리**. 공용 공격과 무료 마셜 공격 시 최대 체력의 10%를 소모하고 실제 소모량의 200%만큼 추가 피해를 준다. 체력은 1 이상 남긴다. 라그나로크는 공격력 240%의 불 피해를 적 전체에 주고, 같은 방식으로 계산한 추가 피해를 적들에게 나눈다.

승급과 기술 비용은 [클래스 규칙](../Detail_03_Character.md)을 따른다. 아래 고정 명령과 자동 선택 순서는 클래스 도입 전 기록이다.

[아군 목록](../Detail_08_Confirmed_Characters.md) · [명령 규칙](../Detail_02_Combat.md)

만능형 · Pyro · 마나120. 피해 고유 배율 두 값은1.0이다.

체력 1250(+112.5) · 공/특공 85/85(+5.5/5.5) · 방/특방 125/125(+9.375/9.375) · 속도 98 · 치확 5% · 치피 50%. 성장값은 레벨당 선형 가산이다. 원화/SD/SFX 구매 자산과 기존 GUID는 유지한다.

## 공유 기술 (개편 전)

정의·비용·충전·이름·설명은 21_command_skills.yaml 한 곳, 유닛은 skillIds/ultimateSkillId만 가진다. 충전은 유닛별·기술별이며 1단계의 {code,remaining} 저장을 그대로 사용한다.

| 구분·기술 | ID | 비용 | 효과 |
| --- | ---: | --- | --- |
| 일반 무스펠의 검 | 30081 | 무료 | 단일 공격. HP40% 이상이면 최대HP10% 소모, 소모 비율×2.5만큼 공격력 증가 1턴. 실제 적중 시 전원 방어20% 보호막 2턴. |
| 일반 화염의 장벽 | 30082 | 무료 | 자신에게 도발과 받는 피해 30% 감소 2턴. |
| 일반 잿불 | 30083 | 짧은 휴식당 1회 | 자신의 최대 체력 25% 회복. |
| 초월기 라그나로크 | 30081 | 마나 전부 | 적 전체 공격. 검과 같은 HP 소모·공격력 증가. 대상별 시작 피해는 아즈라엘의 약80%. |

## 특성 — 불의 수호 (34081)

실제 일반·초월 공격 적중 시 행동당1회, 생존 필드 아군 전원 수르트 방어20% 보호막 2턴, 비중첩 갱신.

체력 소모는 기존 HealthCost.Pay/AnyPaid를 통한다. 피해·피격 마나·반격을 발생시키지 않는다. 판정 시점의 최대HP를 저장한 뒤 실제 소모량/그 최대HP×2.5를 공격력 가산 비율로 부여한다. 최대HP10% 소모 시 공격력+25%, 1소유자턴이며 이번 공격부터 적용한다. 40% 미만은 새 소모·버프를 만들지 않는다. 이미 받은 버프는 원래 수명을 따른다.

실제 일반/초월 공격 적중에서 행동ID당 한 번 전원 보호막을 부여한다. 반응·지속피해·보너스 피해는 발동하지 않는다. 같은 수르트 출처의 보호막만 잔량을 교체하고 2대상턴으로 갱신한다. 공통 보호막에 기여분을 기록하며 다른 보호막은 보존한다.

시작 계수는 공통 StatDamage를 사용한다. 데이터의 flat을 해당 레벨 기본 공격력으로 나눈 추가 계수로 환산하여 전체 계수가 공격력 버프를 받는다(normalizeFlatToBaseStat). 기본값은 검 82.5+공×1.16470588, 초월 120+공×1.24235294에 해당한다. Lv1 검은 사바흐의75%, 자해 후93.75%다. 치명·버프·방어 이후의 실측값은 아니다.

## 자동 규칙 (개편 전)

위에서 처음 충족한 사용 가능 행동을 선택한다. 데이터: {"code":30083,"selfHpBelow":0.5,"allyHpBelow":1.01,"enemiesAtLeast":0,"resourceAtLeast":0,"chargesAtLeast":1,"requireTaunt":false,"absentStatus":null,"allyWithoutShield":false} → {"code":30082,"selfHpBelow":0.65,"allyHpBelow":1.01,"enemiesAtLeast":0,"resourceAtLeast":0,"chargesAtLeast":0,"requireTaunt":false,"absentStatus":"command.surtr.wall","allyWithoutShield":false} → {"code":30081,"selfHpBelow":1.01,"allyHpBelow":1.01,"enemiesAtLeast":0,"resourceAtLeast":0,"chargesAtLeast":0,"requireTaunt":false,"absentStatus":null,"allyWithoutShield":false}. 아군 단일 대상은 최저HP 비율을 우선한다. 충전 아끼기는 chargesAtLeast 조건으로 표현한다.

기존 클래스와 ID/표시 데이터는 보관하고 현재 유닛 슬롯만 새 코드로 바꿨다. Unity Play Mode·하네스·화면·모션·오디오·밸런스 검증은 미실행이다.
