# 엔딩 습격 코드 (Task Ending) — 엔딩 이벤트 동시 습격

- `EndingRaid/GameComponent_EndingRaid.cs`
  - `GameComponent_EndingRaid`: 일정 목록(`EndingRaidSchedule`: 맵, 경고 틱, 습격 틱)과 이미 등록한 키를 저장. 250틱마다 확인.
  - `Notify_EndingStarted(key, map)`: 1일 뒤 경고, 7일 뒤 습격 등록.
  - `FireEndingRaids(map)`: 후보(습격 1, 2, 3, 4, 5, 12, 13, 14, 15, 19 중 켜진 것)에서 3개를 골라 같은 세력으로 `FireInWaves`. 후보가 3개 미만이면 습격 9를 3회.
  - `FireInWaves(defs, map, faction)` (2026-12-21): 편지 후 첫 습격 즉시, 나머지는 `WaveIntervalTicks`(6시간) 간격으로 `EndingRaidWave`(def, 맵, 세력, 발생 틱; 저장 키 `endingRaidWaves`)에 예약. `GameComponentTick`이 때가 되면 `FireWithFallback`(세력이 없거나 적대가 아니면 세력 없이, 실패하면 세력 없이 재시도).
  - `FindCommonFaction`: `RandomHostileHumanlikeFaction`으로 고르고 세 습격의 `FactionCanBeGroupSource`를 모두 통과하는 세력(최대 10번 시도).
  - 진입 (2026-12-21): `Fire`가 `parms.raidArrivalMode = EdgeWalkIn`, `TryFindEntryCell`(맵 타일→`entryFrom` 방향 `GetRotFromTo`, `CellFinder.TryFindRandomEdgeCellWith`)로 `spawnCenter`. `entryFrom`은 `SpawnMarkers`가 정한 표시 출발 타일로, `EndingRaidSchedule`·`EndingRaidWave`에 저장(키 `entryFrom`). `IncidentWorker_RaidMixedFactions.FireVanillaRaid`도 진입 방식·위치를 넘김.
  - `EndingRaidSource` (2026-12-21): 엔딩을 일으킨 것(key, kind=ShipReactor/RoyalAscentQuest, 반응로 `Thing` 또는 `Quest` 참조). `ShouldCancel`: 반응로 파괴(참조 null 포함), 퀘스트가 진행·성공 이외 상태. 일정(`EndingRaidSchedule.source`)과 남은 습격(`EndingRaidWave.source`)이 각각 저장하고, `CancelEndedSources`가 250틱마다 key로 묶어 지움 + 메시지.
  - `SpawnMarkers(schedule, map)` (2026-12-21): 경고 편지 때 `WorldObject_EndingRaidMarker` 3개 생성(도착 = `raidTick + WaveIntervalTicks * i`). 표시 key는 `source.key`, 없으면 `EndingRaidSchedule.key`(Notify에 넘긴 key). `CancelEndedSources`가 같은 key 표시를 지움.
  - `Patch_CompHibernatable_Startup`: 우주선 반응로(`Building_ShipReactor`) 가동 → 코어 엔딩 시작.
  - `Patch_Quest_Accept`: `EndGame_RoyalAscent` 퀘스트 수락 → Royalty 엔딩 시작.
- `EndingRaid/WorldObject_EndingRaidMarker.cs` (2026-12-21): 세계 지도의 '대규모 습격대' 표시(Def `FrontierRaids_EndingRaidMarker`, `1.7/Defs/WorldObjectDefs/FrontierRaids_WorldObjects.xml`, 캐러밴 텍스처, 아이콘 색 빨강, 한글 DefInjected). `TryFindStartTile`(`TileFinder.TryFindPassableTileWithTraversalDistance`, 30~50칸), `Spawn`. 경로는 `startTile.Layer.Pather.FindPath`로 구한 타일 목록(저장 안 하고 불러온 뒤 다시 구함, 못 찾으면 출발→도착 직선). 시간 비율로 `DrawPos`를 타일 사이 보간, `Tick`에서 지나는 타일로 `Tile` 갱신, 도착 틱이 되면 `Destroy`. 저장: key, 출발·도착 타일, 출발·도착 틱. 정보창 키 `FrontierRaids_EndingRaidMarkerEta`. `Material` 재정의: `def.expandingIconColor` 색으로 `MaterialPool.MatFrom(texture, WorldOverlayTransparentLit, color, 3550)`(가까이서도 빨강 유지).
- 습격 18이 함께 씀 (2026-12-21): `WorldObject_EndingRaidMarker.Spawn(..., defName)`(기본값 엔딩 표시, 재질 캐시는 Def별), `GameComponent_EndingRaid.TryFindEntryCell`(public). `Patch_ThreatsGenerator_MakeThreat`는 습격 18을 교체 후보에서 뺌.
- `FrontierRaidUtility.forcedFaction`: 동시 습격 중 지정 세력. `IncidentWorker_RaidSpecialist`(습격 2, 3)가 따름. 나머지 습격은 `parms.faction`을 그대로 씀.
- `DebugActions_FrontierRaids`: "Ending raid: fire now", "Ending raid: schedule as if ending started", "Ending raid: world markers only (1h/2h/3h)"(표시만, 2026-12-21).
- `SendStartLetter(defs, map)`: `FireEndingRaids`에서 습격 실행 직전 `LetterDefOf.ThreatBig` 편지. 키 `FrontierRaids_EndingRaidStartLabel`/`Text`({0} = 습격 이름 목록, 각 줄에 `FrontierRaids_EndingRaidWaveNow`/`WaveLater`({0}=시간) 도착 시간)(2026-12-21).
- `Patches/Patch_ThreatsGenerator_MakeThreat.cs` (2026-12-21): `ThreatsGenerator.MakeThreat`(비공개 정적) 후처리. 결과가 `RaidEnemy`이고 대상이 맵이면 50%(`ReplaceChance`) 확률로 켜진 모드 습격 중 `CanFireNow`를 통과하는 것 하나로 `def`만 바꿈(포인트 등 `parms`는 생성기 값 그대로). 이 생성기를 쓰는 곳은 우주선 가동 중 이야기꾼(`StorytellerComp_ThreatsGenerator`, `Map_RaidBeacon` 맵)과 왕족 승천 퀘스트뿐(게임 1.7 데이터 확인).
