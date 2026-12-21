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
- 오류 수정 (2026-12-21 게임 테스트, 저장 시 "will not be saved" 경고 다수): 습격자 1명만 남길 때 `Take(1)`을 썼는데, 게임은 편성 하나의 폰을 한꺼번에 만들어서 나머지 폰이 맵·월드 어디에도 없이 남았음. 이 폰들과 관계(배우자 등)가 생긴 정착민이 저장되지 않는 폰을 가리켜 경고, 불러올 때도 "Could not resolve reference" 경고. → `KeepSingleHumanlike`가 첫 인간형 1명만 쓰고 나머지는 `DiscardUnusedPawn`으로 관계·기억 정리 후 버림. 이미 저장에 남은 참조는 저장 직전 정리(`Patch_GameDataSaveLoader_SaveGame`)가 지움.
- 남은 일: 게임 안 테스트(드롭 포드 진입, 전략 워커가 폰을 따로 만드는 경우 1명 제한이 안 걸릴 수 있음).
- 2026-12-21 사용자 결정(속도): 원인 확인: 습격자 몇 명만 쓰는데도 습격 포인트만큼 편성 전체 폰(7000포인트면 수십 명, 장비·관계·이념 포함)을 다 만든 뒤 나머지를 버렸음. 이제 게임과 같은 함수로 편성 구성만 고르고(폰 생성 없음) 첫 인간형 1명만 만듦. 뽑히는 종류는 같음. 빌드 통과.
