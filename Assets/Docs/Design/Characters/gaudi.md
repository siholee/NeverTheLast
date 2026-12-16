# 가우디 · ID 4

최종 갱신: **2026-12-12** · 🔸 검증 필요

**디바인 1 → 팔라딘 추천 · 근거리**. 자연의 화살을 기본 명령으로 사용한다. 수호 방패와 치유 파동은 기술별 휴식 횟수를 쓴다.

승급과 기술 비용은 [클래스 규칙](../Detail_03_Character.md)을 따른다. 아래 고정 명령과 자동 선택 순서는 클래스 도입 전 기록이다.

[아군 목록](../Detail_08_Confirmed_Characters.md) · [명령 규칙](../Detail_02_Combat.md)

방호형 · Dendro · 마나100. 피해 고유 배율 두 값은1.0이다.

체력 1600(+144) · 공/특공 55/55(+3.575/3.575) · 방/특방 160/160(+12/12) · 속도 98 · 치확 5% · 치피 50%. 성장값은 레벨당 선형 가산이다. 원화/SD/SFX 구매 자산과 기존 GUID는 유지한다.

## 공유 기술 (개편 전)

정의·비용·충전·이름·설명은 21_command_skills.yaml 한 곳, 유닛은 skillIds/ultimateSkillId만 가진다. 충전은 유닛별·기술별이며 1단계의 {code,remaining} 저장을 그대로 사용한다.

| 구분·기술 | ID | 비용 | 효과 |
| --- | ---: | --- | --- |
| 일반 녹음의 아치 | 30040 | 무료 | 단일 적에게 특공180% 특수피해 후 풀 부착(기본75%×특공/특방). |
| 일반 위대한 건축가 | 30041 | 무료 | 아군1명에게 시전자 방어200% 보호막. |
| 일반 대지의 방패 | 30900 | 마나 40 | 마나40. 아군 전체에게 시전자 방어200% 보호막. |
| 초월기 불멸의 유산 | 31004 | 마나 전부 | 마나 전부. 전원 시전자 방어300% 보호막 후 무작위 생존 적에게 특공80% 6회 바운스·풀 부착. |

## 특성 — 사그라다 파밀리아 (34004)

필드에서 아군의 풀 포함 반응 피해·수치 효과+20%. 풀·바위 필드 아군 특공·특방에 가우디 방어20% 가산.

가우디가 생존 필드에 있는 동안 같은 편의 풀 포함 반응 수치에1.2를 곱한다. 연소·개화 피해, 풀+바위 풍화 피해, 과성장 특방 감소에 적용한다. 피해·수치 효과가 없는 휴면/확산의 재료 소모·전달 수·지속은 바꾸지 않는다. 같은 특성 여러 개는 가장 높은 하나다. 다른 원소만의 반응은 그대로다.

필드의 풀·바위 아군(자신·소환수 포함)에게 현재 방어력20%를 특공과 특방에 고정 가산한다. 가우디 스탯 갱신과 행동 시작에서 갱신하며 이탈·사망·StopCode·라운드 종료에 효과와 구독을 정리한다. 불멸의 유산은 매 타격마다 생존 후보를 다시 뽑고 같은 적을 반복 공격할 수 있다.

## 자동 규칙 (개편 전)

위에서 처음 충족한 사용 가능 행동을 선택한다. 데이터: {"code":30900,"selfHpBelow":1.01,"allyHpBelow":1.01,"enemiesAtLeast":0,"resourceAtLeast":40,"chargesAtLeast":0,"requireTaunt":false,"absentStatus":null,"allyWithoutShield":true} → {"code":30041,"selfHpBelow":1.01,"allyHpBelow":0.65,"enemiesAtLeast":0,"resourceAtLeast":0,"chargesAtLeast":0,"requireTaunt":false,"absentStatus":null,"allyWithoutShield":true} → {"code":30040,"selfHpBelow":1.01,"allyHpBelow":1.01,"enemiesAtLeast":0,"resourceAtLeast":0,"chargesAtLeast":0,"requireTaunt":false,"absentStatus":null,"allyWithoutShield":false}. 아군 단일 대상은 최저HP 비율을 우선한다. 충전 아끼기는 chargesAtLeast 조건으로 표현한다.

기존 클래스와 ID/표시 데이터는 보관하고 현재 유닛 슬롯만 새 코드로 바꿨다. Unity Play Mode·하네스·화면·모션·오디오·밸런스 검증은 미실행이다.
