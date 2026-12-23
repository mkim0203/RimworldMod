# 습격 20 코드 위치: 군락 여왕 발견

> 경로는 `Source/FrontierRaids/` 기준. 줄 번호는 바뀌므로 메서드 이름으로 검색하세요. 파일을 추가·이동하면 이 문서를 같이 고칩니다.
> 공통 코드(부모 클래스, 설정)는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidHiveQueen.cs` | `IncidentWorker_RaidHiveQueen` | `TryExecuteWorker`: 일반 군락 굴(`InfestationUtility.SpawnTunnels`) + 붉은 군락 굴 1개. `TryFindSpot`: 산 지붕(`InfestationCellFinder.TryFindCell`) / 오염지대(`TryFindPollutedCell`), 수동 발생이면 `TryFindAnyMountainRoofCell`까지. `ManualFailReason`: 수동 발생 실패 이유 |
| 같은 파일 | `QueenHiveTunnel` | 굴이 끝나면 붉은 군락 생성, 5일 카운트 시작 |
| 같은 파일 | `QueenHive` (`Hive` 상속) | `Hatch`: 여왕 생성, `StartAssault`(모든 곤충을 `LordJob_AssaultColony` 하나로). `Destroy`: 부서지면 취소 메시지. `GetInspectString`: 남은 시간. 저장 키 `frontierRaidsHatchTick` |
| 같은 파일 | `Patch_LordToil_HiveRelated_FindClosestHive` | 가까운 일반 군락이 없으면 곤충이 붉은 군락을 지키게 함(게임은 `ThingDefOf.Hive`만 찾음) |

Def
- 습격: `Build/FrontierRaids/1.7/Defs/IncidentDefs/FrontierRaids_Incidents.xml` (`FrontierRaid_HiveQueen`, raidNumber 20)
- 군락·굴: `Build/FrontierRaids/1.7/Defs/ThingDefs/FrontierRaids_QueenHive.xml` (`FrontierRaids_QueenHive`, `FrontierRaids_QueenHiveTunnel`)
- 번역: `FrontierRaids_HiveQueen*`(영문·한글 Keyed), 한글 DefInjected(IncidentDef, ThingDef)

## 다른 코드에 바꾼 것

- `Patch_ThreatsGenerator_MakeThreat`: 엔딩 중 교체 후보에서 습격 20 제외.

## 확인한 게임 동작 (2026-12-23, 리플렉션)

- 곤충 군락(`IncidentWorker_Infestation`)과 폐기물 군락(`IncidentWorker_WastepackInfestation`, Biotech)은 서로 다른 이벤트. 앞은 산 지붕 아래에 군락(Hive), 뒤는 독성 폐기물이 녹은 자리 근처에 잠든 곤충 고치(군락 없음)가 생김.
- 군락 수 = `max(RoundRandom(포인트 × PointsFactorCurve / 220), 1)`. 군락이 30개 이상이면 발생하지 않음.
- `HiveUtility.SpawnHive`와 `CompSpawnerHives`는 `ThingDefOf.Hive` 또는 부모 Def를 씀 → 붉은 군락에는 `SpawnerHives`를 넣지 않음. 관리(`JobGiver_MaintainHives`)도 일반 군락만 하므로 `Maintainable`을 뺌(안 빼면 스스로 부서짐).
