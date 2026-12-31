# 습격 16 코드 위치: 반란 귀족

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidRebelNoble.cs` | `IncidentWorker_RaidRebelNoble` | `GetOrCreateRebelFaction`, `TryResolveRaidFaction`(항상 반란 제국군), `TryExecuteWorker`(`ImmediateAttack`을 미리 정함. 안 하면 낮은 포인트에서 전략 선택 실패), `GenerateRaidPawns`(귀족 `NobleKinds` + 전투원, 뉴로포머 `PsychicAmplifier`를 소지품에), `RemovePsychicPowers`, `ApplyRaidEffect`(`MarkNoble`, 작업 등록), `TryResolveRaidArriveMode`/`ResolveRaidArriveMode`(`EdgeWalkIn`), `GenerateFighters`(최소 편성 미만이면 빈 목록), `GenerateSingleFighter`(`MinEscorts` 채우기). 습격 17 호위대도 뒤의 둘을 씀 |
| `RaidPawnTask_NobleCallEscort.cs` | `RaidPawnTask_NobleCallEscort` | 60틱마다 조건 확인(`InMentalState`면 보류) → `CallEscort`: 셔틀 `TransportShipMaker.MakeTransportShip` → `ArriveAt` → `Unload` → `FlyAway` |

- Def: `FrontierRaid_RebelNoble`, 세력 `FrontierRaids_RebelEmpire`(`MayRequire` Royalty). 메시지 `FrontierRaids_NobleCalledEscort`.
- 아이콘은 `IsMarkedNoble`로 판단. 제국 전투원도 칭호가 있어 칭호로는 구분할 수 없음.
