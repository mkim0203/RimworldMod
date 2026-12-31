# 습격 9 코드 위치: 혼합 습격

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidMixedFactions.cs` | `IncidentWorker_RaidMixedFactions` | `TryExecuteWorker`, `FindSources`, `RemoveUnaffordableSources`(포인트가 모자란 세력 제거, 반복), `FireVanillaRaid`(기본 습격으로 대신), `GetOrCreateMixedFaction`, `ResolveRaidStrategy`, `ApplyRaidEffect` |
| `Patches/Patch_PawnGroupMakerUtility_GeneratePawns.cs` | 공통 패치 | `GenerateMixed`, `MixedRaidSource`, `MinPointsFor`(비정상 값이면 -1), `SetFactionQuiet` |

- Def: `FrontierRaid_MixedFactions`, 세력 `FrontierRaids_MixedHorde`. 세력의 `maxPawnCostPerTotalPointsCurve`는 없으면 게임 시작 때 설정 오류가 나서 넣은 자리표시.
- 주의: `MinPointsFor`의 비정상 값 확인을 빼면 낮은 포인트에서 폰 생성이 끝나지 않아 게임이 멈춤.
- `SetFactionQuiet`: 인간형 폰을 비인간형 세력으로 옮길 때 나는 `Faction.Notify_PawnJoined` 오류 로그를 피하려고 옮기는 순간만 `humanlikeFaction`을 켬.
