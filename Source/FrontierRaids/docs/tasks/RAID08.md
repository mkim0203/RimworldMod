# Frontier Raids — 습격 8

> TASK.md에서 분리한 습격 하나의 요구사항입니다(원문 그대로). 공통 규칙은 [COMMON.md](COMMON.md), 구조·클래스·미정 항목은 [../CONTEXT.md](../CONTEXT.md)를 함께 보세요.


생체변이 파동기(Biomutation pulser)

폰 1명이 등장, 등장 직후 생체변이 파동기를 사용 후, 일반 습격 공격을 진행합니다.

---

## 작업 내역

- 구현 (2026-12-20): `FrontierRaid_BiomutationPulser` IncidentDef(Anomaly 필요) + `IncidentWorker_RaidBiomutationPulser`. 습격 7과 같은 부모 `IncidentWorker_RaidArtifactUser`(인간형 1명, `ImmediateAttack`, 도착 후 132틱 뒤 `BiomutationPulser` 사용)를 씀. 효과는 게임 원본(`CompUseEffect_SpawnFleshbeastFromTargetPawns`, 맵의 플레이어 외 동물 → 살덩이 괴물).
- 결정 [해석]: "폰 1명이 등장"은 습격 7과 같은 문장이라 같은 뜻(습격자 딱 1명, 2026-12-20 사용자 답변)으로 봄. 사용 전에 쓰러지면 파동기는 남기지 않음.
- 남은 일: 게임 안 테스트.
