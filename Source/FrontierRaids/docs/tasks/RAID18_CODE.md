# 습격 18 코드 위치: 금품(은) 요구

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md), 세계 지도 표시는 [TASK_ENDING_CODE.md](TASK_ENDING_CODE.md).

모두 `Raids/IncidentWorker_RaidExtortion.cs`

| 클래스 | 주요 메서드 / 역할 |
|---|---|
| `IncidentWorker_RaidExtortion` | `TryExecuteWorker`: 적대 세력 선택(`parms.faction` → `forcedFaction` → 랜덤), 세계 지도 출발 타일(`WorldObject_EndingRaidMarker.TryFindStartTile`)과 같은 방향 가장자리(`GameComponent_EndingRaid.TryFindEntryCell`)에 요구자 스폰. `SilverFor`(금액), `GetOrCreateEnvoyFaction`(재사용, 올 때마다 중립으로 되돌림) |
| `LordJob_Extortion` | `CreateGraph`: `LordToil_WaitForItems`(게임 원본) → 지불 `OnPaid` / 1일 경과 / 피해·적대 전환. `Notify_PawnLost`(사망·포로·노예), `ConvertToRaid`(보복 예약, 한 번만), 결과 `ExtortionOutcome` |
| `GameComponent_ExtortionRaid`, `ExtortionRaid` | `Schedule`: 2일 뒤 예약 + 세계 지도 표시. `GameComponentTick`(250틱): `RaidEnemy`를 `EdgeWalkIn`으로 실행(세력이 없거나 적대가 아니거나 실패하면 세력 없이). 저장 키 `extortionRaids`, `extortionNextId` |

- Def: `FrontierRaid_Extortion`, 세력 `FrontierRaids_ExtortionEnvoys`(`backstoryFilters`가 없으면 설정 오류), 표시 `FrontierRaids_ExtortionRaidMarker`(주황색).
- 번역 키 `FrontierRaids_Extortion*`.

## 확인한 게임 동작

- Ideology 구걸 퀘스트(`QuestNode_Root_Beggars`, `LordJob_BegForItems`)는 `ModLister.CheckIdeology`로 막혀 있어 쓰지 않음. `LordToil_WaitForItems`는 막혀 있지 않음: "?" 오버레이(`DrawPawnGUIOverlay`), 우클릭 메뉴(`ExtraFloatMenuOptions`), 받은 양은 대상 폰 소지품으로 셈(`CountRemaining`).
