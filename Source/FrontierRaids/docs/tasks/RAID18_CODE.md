# 습격 18 코드 위치: 금품(은) 요구 습격

> 경로는 `Source/FrontierRaids/` 기준. 줄 번호는 바뀌므로 메서드 이름으로 검색하세요. 파일을 추가·이동하면 이 문서를 같이 고칩니다.
> 공통 코드(부모 클래스, 설정)는 [COMMON_CODE.md](COMMON_CODE.md), 세계 지도 표시는 [TASK_ENDING_CODE.md](TASK_ENDING_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidExtortion.cs` | `IncidentWorker_RaidExtortion` | `TryExecuteWorker`: 적대 세력 선택(`parms.faction` → `forcedFaction` → `RandomHostileHumanlikeFaction`), 세계 지도 출발 타일(`WorldObject_EndingRaidMarker.TryFindStartTile`)과 같은 방향 가장자리(`GameComponent_EndingRaid.TryFindEntryCell`)에 요구자 1명 생성·스폰, 숨은 중립 세력으로 옮김, 로드 생성, 편지. `SilverFor(points)`: 포인트×1.5, 300~2,000. `GetOrCreateEnvoyFaction`: 세력 하나 재사용 + 플레이어와 중립·호감도 0으로 되돌림 |
| 같은 파일 | `LordJob_Extortion` | `CreateGraph`: `LordToil_WaitForItems`(게임 원본, "?" 표시·우클릭 은 주기) → 다 받음: `LordToil_ExitMap` + `OnPaid` / 1일(`Trigger_TicksPassed`): `LordToil_ExitMap` + 거절 / 플레이어 피해(`Trigger_PawnHarmed`, 지불 후 떠나는 중 포함)·적대 전환: `LordToil_ExitMapAndDefendSelf` + 공격. `Notify_PawnLost`: 사망·포로·노예·세력 변경도 공격. `ConvertToRaid`: 보복 습격 예약(한 번만) + 편지. 저장: 세력, 요구자, 대기 지점, 금액, 출발 타일, 결과(`ExtortionOutcome`) |
| 같은 파일 | `GameComponent_ExtortionRaid`, `ExtortionRaid` | `Schedule(map, faction, entryFrom)`: 2일 뒤 예약 + 세계 지도 표시(`WorldObject_EndingRaidMarker.Spawn`, Def `FrontierRaids_ExtortionRaidMarker`). `GameComponentTick`(250틱): 때가 되면 `RaidEnemy`를 `EdgeWalkIn`으로 출발 방향 가장자리에서 실행(세력이 없거나 적대가 아니면, 또는 실패하면 세력 없이). 저장 키 `extortionRaids`, `extortionNextId` |

Def
- 습격: `Build/FrontierRaids/1.7/Defs/IncidentDefs/FrontierRaids_Incidents.xml` (`FrontierRaid_Extortion`, raidNumber 18, DLC 없음)
- 세력: `Build/FrontierRaids/1.7/Defs/FactionDefs/FrontierRaids_Factions.xml` (`FrontierRaids_ExtortionEnvoys`, 숨은 중립)
- 세계 지도 표시: `Build/FrontierRaids/1.7/Defs/WorldObjectDefs/FrontierRaids_WorldObjects.xml` (`FrontierRaids_ExtortionRaidMarker`, 클래스는 엔딩 습격 표시와 같음, 주황색)
- 번역 키(영문·한글): `FrontierRaids_ExtortionLetterLabel`/`LetterText`, `ExtortionPaid`, `ExtortionRaidComingLabel`, `ExtortionRefusedText`, `ExtortionAttackedText`. 한글 DefInjected는 습격·세력·표시 Def.

## 다른 코드에 바꾼 것 (2026-12-21)

- `WorldObject_EndingRaidMarker.Spawn`에 `defName` 인자(기본값은 엔딩 표시). 가까이서 쓰는 재질 캐시를 Def별로.
- `GameComponent_EndingRaid.TryFindEntryCell`을 public으로.
- `Patch_ThreatsGenerator_MakeThreat`: 엔딩 중 `RaidEnemy` 교체 후보에서 습격 18 제외.

## 확인한 게임 동작 (2026-12-21, 리플렉션)

- Ideology 구걸 퀘스트(`QuestNode_Root_Beggars`, `LordJob_BegForItems.CreateGraph`)는 `ModLister.CheckIdeology`로 막혀 있어 직접 쓰지 않음. 그 안의 `LordToil_WaitForItems`는 막혀 있지 않음: `DrawPawnGUIOverlay`가 대상 폰에 물음표 오버레이, `ExtraFloatMenuOptions`가 `GiveItemsToPawnUtility.GetFloatMenuOptionsForPawn`("GiveItemsTo")으로 우클릭 메뉴, `CountRemaining`은 대상 폰 소지품의 그 물건 수로 셈, 듀티는 대기 지점 근처 배회(`WanderClose_NoNeeds`, 반경 10).
