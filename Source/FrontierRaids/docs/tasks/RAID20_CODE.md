# 습격 20 코드 위치: 군락 여왕 발견

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

모두 `Raids/IncidentWorker_RaidHiveQueen.cs`

| 클래스 | 주요 메서드 / 역할 |
|---|---|
| `IncidentWorker_RaidHiveQueen` | `TryExecuteWorker`: 일반 군락(`InfestationUtility.SpawnTunnels`) + 붉은 군락 굴 1개. `TryFindSpot`: 산 지붕(`InfestationCellFinder.TryFindCell`) / 오염지대(`TryFindPollutedCell`) / 수동일 때 `TryFindAnyMountainRoofCell`. `ManualFailReason` |
| `QueenHiveTunnel` | 굴이 끝나면 붉은 군락 생성, 5일 카운트 시작 |
| `QueenHive` (`Hive` 상속) | `Hatch`(여왕), `StartAssault`(모든 곤충을 `LordJob_AssaultColony` 하나로), `Destroy`(취소 메시지), `GetInspectString`. 저장 키 `frontierRaidsHatchTick` |
| `Patch_LordToil_HiveRelated_FindClosestHive` | 가까운 일반 군락이 없으면 붉은 군락을 지키게 함(게임은 `ThingDefOf.Hive`만 찾음) |

- Def: `FrontierRaid_HiveQueen`, `1.7/Defs/ThingDefs/FrontierRaids_QueenHive.xml`(`FrontierRaids_QueenHive`, `FrontierRaids_QueenHiveTunnel`). 번역 키 `FrontierRaids_HiveQueen*`.

## 확인한 게임 동작

- `IncidentWorker_Infestation`(산 지붕, 군락)과 `IncidentWorker_WastepackInfestation`(Biotech, 폐기물, 고치)은 다른 이벤트.
- 군락 수 = `max(RoundRandom(포인트 × PointsFactorCurve / 220), 1)`. 군락이 30개 이상이면 발생하지 않음.
- 붉은 군락에는 `SpawnerHives`와 `Maintainable`을 넣지 않음. `CompSpawnerHives`와 관리(`JobGiver_MaintainHives`)는 일반 군락만 다루고, `Maintainable`이 있으면 스스로 부서짐.
