# Frontier Raids — 습격 7

> TASK.md에서 분리한 습격 하나의 요구사항입니다(원문 그대로). 공통 규칙은 [COMMON.md](COMMON.md), 구조·클래스·미정 항목은 [../CONTEXT.md](../CONTEXT.md)를 함께 보세요.


정신 파동기(Psychic animal pulser) + 식인동물 습격

폰 1명이 등장, 등장 직후 정신 파동기를 사용 후, 일반 습격 공격을 진행합니다.

식인동물 습격도 같이 1회 발생합니다.

---

## 작업 내역

- 구현 (2026-12-20): `FrontierRaid_PsychicAnimalPulser` IncidentDef + `IncidentWorker_RaidPsychicAnimalPulser`(부모 `IncidentWorker_RaidArtifactUser`, 습격 8과 공유). 인간형 세력만, 전략은 `ImmediateAttack` 고정. 워커 실행 중에만 Harmony Postfix(`PawnGroupMakerUtility.GeneratePawns`)로 폰을 인간형 1명으로 줄임. 그 폰에게 `RaidPawnTask_UseArtifact`를 붙여, 맵에 나타나면 132틱 멈춰 선 뒤 발밑에 `PsychicAnimalPulser`를 만들어 `CompUsable.UsedBy`로 사용. 같은 시점에 `ManhunterPack` 1회 발생.
- 결정 (2026-12-20 사용자): 습격자는 딱 1명. 식인동물 습격 포인트는 이야기꾼 기본값.
- 결정 [해석]: 사용 전에 폰이 쓰러지거나 죽으면 파동기는 남기지 않음(전리품 방지).
- 남은 일: 게임 안 테스트(드롭 포드 진입, 전략 워커가 폰을 따로 만드는 경우 1명 제한이 안 걸릴 수 있음).
