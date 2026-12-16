# 세이 · ID 1

최종 갱신: **2026-12-12** · 🔸 검증 필요

**디바인 1 → 팔라딘 추천 · 근거리**. 땅 고르기로 결정을 모을 수 있다. 수호 방패와 고통스러운 상처는 기술별 휴식 횟수를 쓴다.

승급과 기술 비용은 [클래스 규칙](../Detail_03_Character.md)을 따른다. 아래 고정 명령과 자동 선택 순서는 클래스 도입 전 기록이다.

[아군 목록](../Detail_08_Confirmed_Characters.md) · [명령 규칙](../Detail_02_Combat.md)

지원형 · Geo · 마나120. 피해 고유 배율 두 값은1.0이다.

체력 950(+85.5) · 공/특공 75/75(+4.875/4.875) · 방/특방 95/95(+7.125/7.125) · 속도 112 · 치확 5% · 치피 50%. 성장값은 레벨당 선형 가산이다. 원화/SD/SFX 구매 자산과 기존 GUID는 유지한다.

## 공유 기술 (개편 전)

정의·비용·충전·이름·설명은 21_command_skills.yaml 한 곳, 유닛은 skillIds/ultimateSkillId만 가진다. 충전은 유닛별·기술별이며 1단계의 {code,remaining} 저장을 그대로 사용한다.

| 구분·기술 | ID | 비용 | 효과 |
| --- | ---: | --- | --- |
| 일반 땅고르기 | 30010 | 무료 | 단일 적에게 55+특공100% 특수피해. 창세의 결정+1, 기본25%×특공/특방 바위 부착. |
| 일반 대지의 방패 | 30900 | 마나 40 | 마나40. 아군 전체에게 시전자 방어200% 보호막. |
| 일반 창세의 노래 | 30011 | 짧은 휴식당 2회 | 짧은 휴식당2회. 아군 전체 가하는 피해+25%, 대상3턴. |
| 초월기 빅뱅 | 31001 | 마나 전부 | 마나 전부. 적 전체 방어200% 피해, 기본25%×특공/특방 바위 부착. 결정은 유지. |

## 특성 — 창세의 결정 (34001)

창세의 결정7에 도달하면 7회 바운스 우선 추가행동 예약. 실행 시 결정0, 마나와 독립.

창세의 결정(sei_genesis_crystal)은 최대7인 별도 전투 자원이다. 마나120은 초월기/대지의 방패에 쓴다. HUD 원형 자원은 마나, 별도 고유 자원에는 결정0~7을 표시한다.

땅고르기 적중마다 결정+1, 7에서 우선 추가행동을 예약하고 실행 직전에7개를 소모한다. 대기 중 추가 충전은 막는다. 파쇄는7회 바운스이며 생존 적을 매번 무작위로 뽑고 반복 가능하다. 바위 부착은 각 실제 타격마다 기본25%×특공/특방이다. 빅뱅 초월기는 마나 전부를 사용하며 결정을 소모하지 않는다. 예전 보호막 피격 충전·추가행동 뒤 보호막·집중 오라는 새 키트에 없다.

## 자동 규칙 (개편 전)

위에서 처음 충족한 사용 가능 행동을 선택한다. 데이터: {"code":30900,"selfHpBelow":1.01,"allyHpBelow":0.6,"enemiesAtLeast":0,"resourceAtLeast":40,"chargesAtLeast":0,"requireTaunt":false,"absentStatus":null,"allyWithoutShield":true} → {"code":30011,"selfHpBelow":1.01,"allyHpBelow":1.01,"enemiesAtLeast":3,"resourceAtLeast":0,"chargesAtLeast":2,"requireTaunt":false,"absentStatus":"command.skill.30011","allyWithoutShield":false} → {"code":30010,"selfHpBelow":1.01,"allyHpBelow":1.01,"enemiesAtLeast":0,"resourceAtLeast":0,"chargesAtLeast":0,"requireTaunt":false,"absentStatus":null,"allyWithoutShield":false}. 아군 단일 대상은 최저HP 비율을 우선한다. 충전 아끼기는 chargesAtLeast 조건으로 표현한다.

기존 클래스와 ID/표시 데이터는 보관하고 현재 유닛 슬롯만 새 코드로 바꿨다. Unity Play Mode·하네스·화면·모션·오디오·밸런스 검증은 미실행이다.
