# 습격 16 코드 — 반란 귀족 습격

- `Raids/IncidentWorker_RaidRebelNoble.cs`
  - `GetOrCreateRebelFaction`: 숨은 세력 `FrontierRaids_RebelEmpire`를 하나 만들어 재사용.
  - `TryResolveRaidFaction`: 항상 반란 제국군.
  - `TryExecuteWorker`: `parms.raidStrategy = ImmediateAttack`을 미리 정함(낮은 포인트에서 전략 선택 실패 오류 방지).
  - `GenerateRaidPawns`(`Patch_PawnGroupMakerUtility_GeneratePawns.replaceGenerator`): 귀족 1명(`NobleKinds`) + 포인트 40%에서 귀족 몫을 뺀 전투원.
  - `RemovePsychicPowers`: 사이캐스트 능력과 `PsychicAmplifier`(사이링크) 제거.
  - `ApplyRaidEffect`: 도착한 귀족에게 `RaidPawnTask_NobleCallEscort` 등록(호위대 포인트 30% = `EscortPointsFraction`, 2026-12-21 변경).
  - `TryResolveRaidArriveMode` / `ResolveRaidArriveMode`: `EdgeWalkIn` 고정.
- `RaidPawnTask_NobleCallEscort.cs`: 60틱마다 확인. 귀족이 `InMentalState`면 부르지 않고 풀릴 때까지 보류(2026-12-24). 부상(흉터 제외) 또는 6시간 → `CallEscort`: 전투원 생성(`GenerateFighters`는 포인트가 `MinPointsToGeneratePawnGroup`보다 낮으면 빈 목록. `MinEscorts`=3명 미만이면 `GenerateSingleFighter`로 채움. `MaxEscorts`=20명 초과분은 `DiscardUnusedPawn`으로 버림), `TransportShipMaker.MakeTransportShip(Ship_Shuttle)` → `ArriveAt` → `Unload`, `FlyAway`. 메시지 `FrontierRaids_NobleCalledEscort`. 내린 호위대는 귀족의 로드(없으면 같은 세력 공격 로드, 그것도 없으면 새 `LordJob_AssaultColony`)에 합류. `RunAfterDeath`.
- `SpecialistIconDrawer`: 반란 제국군 + `MapComponent_FrontierRaids.IsMarkedNoble`인 폰 → `UI/Icons/RoyalFavor` 금색. `ApplyRaidEffect`에서 `MarkNoble(noble)`로 귀족의 `thingIDNumber`를 `nobleIds`(세이브 저장, 값 목록)에 넣음. 제국 전투원도 칭호가 있어 칭호로는 구분 불가(2026-12-21 수정).
- XML: `FactionDefs/FrontierRaids_Factions.xml`(`MayRequire` Royalty, `royalTitleTags` EmpireTitle, 제국 전투 편성), `IncidentDefs`(`FrontierRaid_RebelNoble`, raidNumber 16). 한글 DefInjected, 영문·한글 Keyed.
- `GenerateRaidPawns`: 귀족 `inventory`에 `PsychicAmplifier`(사이링크 뉴로포머) 1개 추가(2026-12-21).
