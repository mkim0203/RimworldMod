# 습격 10 코드 위치: 두 세력 전투

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidTwoFactions.cs` | `IncidentWorker_RaidTwoFactions` | `TryExecuteWorker`(통째로 대체, `RaidEnemy` 워커를 2회 실행), `TryFindHostilePair`(절반 포인트 parms로 후보 고름), `CanRaidWithPoints`(전투 편성과 최소 포인트), `MakeRaidParms` |

- Def: `FrontierRaid_TwoFactions`.
