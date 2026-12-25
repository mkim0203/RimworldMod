# 습격 15 코드 위치: 메카니터 습격

> 경로는 `Source/FrontierRaids/` 기준. 줄 번호는 바뀌므로 메서드 이름으로 검색하세요. 파일을 추가·이동하면 이 문서를 같이 고칩니다.
> 공통 코드(부모 클래스, 염색, 설정, 작업 목록)는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidMechanitor.cs` | `IncidentWorker_RaidMechanitor` | `TryExecuteWorker`(세력 선택, 생성 함수 연결), `GenerateRaidPawns`(분대 + 남은 포인트 일반 폰), `Squads`(구성 5개), `PrepareMechanitor`(메크링크·산성화 장치·염색), `TryResolveRaidArriveMode`/`ResolveRaidArriveMode`(가장자리 진입) |
| `Patches/Patch_PawnGroupMakerUtility_GeneratePawns.cs` | (공통 패치) | `replaceGenerator`(결과 바꿔치기) |
| `FrontierRaidUtility.cs` | `FrontierRaidUtility` | `InstallDeathAcidifier`, `ColonyWealthEnough`, `RandomHostileHumanlikeFaction` |
| `IncidentWorker_FrontierRaid.cs` | `IncidentWorker_FrontierRaid` | `CanFireNowSub`(기지 가치 조건) |
| `FrontierRaidExtension.cs` | `FrontierRaidExtension` | `minColonyWealth` |

Def: `Build/FrontierRaids/1.7/Defs/IncidentDefs/FrontierRaids_Incidents.xml` (`FrontierRaid_Mechanitor`)
번역: `Languages/*/Keyed/FrontierRaids.xml`(`FrontierRaids_LetterExtra_FrontierRaid_Mechanitor`), `Languages/Korean (한국어)/DefInjected/IncidentDef/`

## 추가 (2026-12-21)

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `RaidPawnTask_MechanitorLink.cs` | `RaidPawnTask_MechanitorLink` | `TickTask`(메카니터 사망 시 메카 폭주), `mechs` 저장 |
| `Raids/IncidentWorker_RaidMechanitor.cs` | 〃 | `links`(생성 중 짝 기록), `ApplyRaidEffect`(짝 등록) |
| `SpecialistIconDrawer.cs` | `SpecialistIconDrawer` | `TryDraw`의 메크링크 아이콘 |
| `RaidPawnTask_MechUncontrolledEffect.cs` | `RaidPawnTask_MechUncontrolledEffect` | 폭주한 메카에 `MechUncontrolled` 효과(폭주가 끝나면 종료) |
| `MapComponent_FrontierRaids.cs` | `FrontierRaidPawnTask` | `RunAfterDeath`(죽은 뒤에도 작업 실행) |
- (2026-12-25) `IncidentWorker_RaidMechanitor.ArriveModeFor`: 진공 맵(`map.Biome.inVacuum`)이면 EdgeDrop, 아니면 EdgeWalkIn.
