# Frontier Raids — 습격 8

> TASK.md에서 분리한 습격 하나의 요구사항입니다(원문 그대로). 공통 규칙은 [COMMON.md](COMMON.md), 구조·클래스·미정 항목은 [../CONTEXT.md](../CONTEXT.md)를 함께 보세요.


생체변이 파동기(Biomutation pulser)

폰 1명이 등장, 등장 직후 생체변이 파동기를 사용 후, 일반 습격 공격을 진행합니다.

---

## 작업 내역

- 구현 (2026-12-20): `FrontierRaid_BiomutationPulser` IncidentDef(Anomaly 필요) + `IncidentWorker_RaidBiomutationPulser`. 습격 7과 같은 부모 `IncidentWorker_RaidArtifactUser`(인간형 1명, `ImmediateAttack`, 도착 후 132틱 뒤 `BiomutationPulser` 사용)를 씀. 효과는 게임 원본(`CompUseEffect_SpawnFleshbeastFromTargetPawns`, 맵의 플레이어 외 동물 → 살덩이 괴물).
- 결정 [해석]: "폰 1명이 등장"은 습격 7과 같은 문장이라 같은 뜻(습격자 딱 1명, 2026-12-20 사용자 답변)으로 봄. 사용 전에 쓰러지면 파동기는 남기지 않음.
- 오류 수정 (2026-12-21 게임 테스트, 저장 시 "will not be saved" 경고 다수): 습격자 1명만 남길 때 `Take(1)`을 썼는데, 게임은 편성 하나의 폰을 한꺼번에 만들어서 나머지 폰이 맵·월드 어디에도 없이 남았음. 이 폰들과 관계(배우자 등)가 생긴 정착민이 저장되지 않는 폰을 가리켜 경고, 불러올 때도 "Could not resolve reference" 경고. → `KeepSingleHumanlike`가 첫 인간형 1명만 쓰고 나머지는 `DiscardUnusedPawn`으로 관계·기억 정리 후 버림. 이미 저장에 남은 참조는 저장 직전 정리(`Patch_GameDataSaveLoader_SaveGame`)가 지움.
- 남은 일: 게임 안 테스트.
- 2026-12-21 사용자 결정(속도): 습격 7과 같은 수정(공통 부모). 첫 인간형 1명만 만듦. 빌드 통과.
