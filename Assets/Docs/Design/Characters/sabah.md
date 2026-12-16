# 사바흐 · ID 3

최종 갱신: **2026-12-12** · 🔸 검증 필요

**마셜 1 → 스카우트 추천 · 근거리**. 파이터의 준비·휩쓸기·강타와 고유 행동 암살·심판을 함께 쓴다. 독 바르기를 배우면 스택 1개로 사용한다.

승급과 기술 비용은 [클래스 규칙](../Detail_03_Character.md)을 따른다. 아래 고정 명령과 자동 선택 순서는 클래스 도입 전 기록이다.

[아군 목록](../Detail_08_Confirmed_Characters.md) · [명령 규칙](../Detail_02_Combat.md)

공격형 · Electro · 아즈라엘7스택. 피해 고유 배율 두 값은1.0이다.

체력 1000(+90) · 공/특공 100/100(+6.5/6.5) · 방/특방 100/100(+7.5/7.5) · 속도 110 · 치확 18% · 치피 60%. 성장값은 레벨당 선형 가산이다. 원화/SD/SFX 구매 자산과 기존 GUID는 유지한다.

## 공유 기술 (개편 전)

정의·비용·충전·이름·설명은 21_command_skills.yaml 한 곳, 유닛은 skillIds/ultimateSkillId만 가진다. 충전은 유닛별·기술별이며 1단계의 {code,remaining} 저장을 그대로 사용한다.

| 구분·기술 | ID | 비용 | 효과 |
| --- | ---: | --- | --- |
| 일반 검격 | 30003 | 무료 | 단일 110+특공132% 번개 공격·부착, 검격 스택+1. 실제 디버프 부여·갱신 시 별도로 행동당 최대1스택. |
| 일반 암살 | 30004 | 스택 1 | 선택한 적과 가까운 우선도 순 최대 2명에게 85.56 + 특공 102.67% 피해와 번개 부착. |
| 일반 심판 | 30005 | 스택 3 | 적 전체에 110 + 특공 132% 피해와 번개 부착. |
| 초월기 아즈라엘 | 30003 | 스택7 전부 | 스택7 전부 소모. 적 전체 150+특공132% 번개 공격·부착. |

## 특성 — 빈틈의 사냥꾼 (34003)

아군·소환수의 적 디버프 실제 부여·갱신 시 행동당 최대1스택. 직접 공격 시 대상 디버프당 피해+15%, 최대3개.

검격의 실제 일반행동 적중 +1은 §3.0 원본대로 유지한다. 특성은 별도로 아군(자신·소환수 포함)의 적 디버프 실제 부여·갱신에서 행동당 최대1을 준다. 따라서 검격에서 새 디버프가 생기면 합계2까지 얻을 수 있다. 단순 지속피해 틱은 충전하지 않는다. 행동 밖 부여는 충전하지 않아 행동당 상한을 우회하지 않는다. 사망·필드 밖은 발동하지 않는다.

직접 공격 시 대상의 CountsAsDebuff 상태 수를 최대3개까지 세어 +15%씩, 최대+45%다. 반응·지속피해는 증폭하지 않는다. 스택은 최대7이다. 초월 시7 전부 소모하며 초월기 자체의 실제 디버프 부여로 이후 다시 충전될 수 있다.

## 자동 규칙 (개편 전)

위에서 처음 충족한 사용 가능 행동을 선택한다. 데이터: {"code":30005,"selfHpBelow":1.01,"allyHpBelow":1.01,"enemiesAtLeast":4,"resourceAtLeast":3,"chargesAtLeast":0,"requireTaunt":false,"absentStatus":null,"allyWithoutShield":false} → {"code":30004,"selfHpBelow":1.01,"allyHpBelow":1.01,"enemiesAtLeast":2,"resourceAtLeast":1,"chargesAtLeast":0,"requireTaunt":false,"absentStatus":null,"allyWithoutShield":false} → {"code":30003,"selfHpBelow":1.01,"allyHpBelow":1.01,"enemiesAtLeast":0,"resourceAtLeast":0,"chargesAtLeast":0,"requireTaunt":false,"absentStatus":null,"allyWithoutShield":false}. 아군 단일 대상은 최저HP 비율을 우선한다. 충전 아끼기는 chargesAtLeast 조건으로 표현한다.

기존 클래스와 ID/표시 데이터는 보관하고 현재 유닛 슬롯만 새 코드로 바꿨다. Unity Play Mode·하네스·화면·모션·오디오·밸런스 검증은 미실행이다.
