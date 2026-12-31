# 엔딩 습격 코드 (Task Ending)

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

- `EndingRaid/GameComponent_EndingRaid.cs` — `GameComponent_EndingRaid`(250틱마다 확인, 저장됨)
  - `Notify_EndingStarted(key, map)`: 1일 뒤 경고, 7일 뒤 습격 등록(`EndingRaidSchedule`: 맵, 경고·습격 틱, `source`, `entryFrom`).
  - `FireEndingRaids(map)`: 후보에서 3개(모자라면 습격 9를 3회) → `SendStartLetter` → `FireInWaves`.
  - `FireInWaves`: 첫 습격은 즉시, 나머지는 `WaveIntervalTicks`(6시간) 간격으로 `EndingRaidWave`에 예약(저장 키 `endingRaidWaves`). 때가 되면 `FireWithFallback`(세력이 없거나 적대가 아니거나 실패하면 세력 없이).
  - `FindCommonFaction`: `RandomHostileHumanlikeFaction`으로 골라 세 습격의 `FactionCanBeGroupSource`를 모두 통과하는 세력(최대 10번).
  - `Fire`: `EdgeWalkIn`, `spawnCenter`는 `TryFindEntryCell`(맵 타일 → `entryFrom` 방향의 가장자리 칸, public, 습격 18도 씀). `IncidentWorker_RaidMixedFactions.FireVanillaRaid`도 진입 방식·위치를 넘김.
  - `EndingRaidSource`: 엔딩을 일으킨 반응로 또는 퀘스트 참조. `ShouldCancel` → `CancelEndedSources`가 같은 key의 일정·남은 습격·표시를 지우고 메시지.
  - `SpawnMarkers`: 경고 때 표시 3개 생성.
  - `Patch_CompHibernatable_Startup`(`Building_ShipReactor` 가동), `Patch_Quest_Accept`(`EndGame_RoyalAscent` 수락).
- `EndingRaid/WorldObject_EndingRaidMarker.cs`: 세계 지도 표시. `TryFindStartTile`(30~50칸), `Spawn(..., defName)`(기본값 엔딩 표시, 습격 18은 다른 Def). 경로는 저장하지 않고 불러온 뒤 다시 구함(못 찾으면 직선). `Material` 재정의: 하지 않으면 가까이 확대할 때 흰색으로 보임. Def는 `1.7/Defs/WorldObjectDefs/FrontierRaids_WorldObjects.xml`.
- `EndingRaid/Alert_EndingRaidMarker.cs`: 추상 `Alert_EndingRaidMarker`와 말단 클래스 `Alert_EndingRaidMarker1`~`6`(도착 순서 `Index`). 게임 `AlertsReadout`이 말단 클래스를 자동으로 만들어 패치가 필요 없음. 문구는 표시 Def의 이름·설명을 그대로 씀.
- `Patches/Patch_ThreatsGenerator_MakeThreat.cs`: 결과가 `RaidEnemy`이고 대상이 맵이면 50%(`ReplaceChance`)로 `allowDuringEnding`이고 `CanFireNow`를 통과하는 모드 습격으로 `def`만 바꿈(`parms`는 그대로).
- 지정 세력 `FrontierRaidUtility.forcedFaction`은 스스로 세력을 고르는 습격이 따름. 나머지는 `parms.faction`을 씀.
- `DebugActions_FrontierRaids`: 엔딩 테스트 메뉴 3개.
- 번역 키 `FrontierRaids_EndingRaid*`.

## 확인한 게임 동작

- 반응로가 가동되면 맵에 `Map_RaidBeacon` 태그가 붙어 `StorytellerComp_OnOffCycle`의 일반 위협에서 빠지고, `StorytellerComp_ThreatsGenerator`가 대신 습격을 냄. `ThreatsGenerator.GetPossibleIncidents`는 종류를 `RaidEnemy`와 `MechCluster`로 고정. 승천 퀘스트(`QuestNode_GenerateThreats`)도 같은 생성기를 씀.
