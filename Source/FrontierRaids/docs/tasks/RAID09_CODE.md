# 습격 9 코드 위치: 혼합 습격

> 경로는 `Source/FrontierRaids/` 기준. 줄 번호는 바뀌므로 메서드 이름으로 검색하세요. 파일을 추가·이동하면 이 문서를 같이 고칩니다.
> 공통 코드(부모 클래스, 염색, 설정, 작업 목록)는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidMixedFactions.cs` | `IncidentWorker_RaidMixedFactions` | `TryExecuteWorker`, `FindSources`, `GetOrCreateMixedFaction`, `ResolveRaidStrategy`, `ApplyRaidEffect` |
| `Patches/Patch_PawnGroupMakerUtility_GeneratePawns.cs` | (공통 패치) | `GenerateMixed`, `SetFactionQuiet`, `MixedRaidSource` |

Def: `Build/FrontierRaids/1.7/Defs/IncidentDefs/FrontierRaids_Incidents.xml`

세력 Def: `Build/FrontierRaids/1.7/Defs/FactionDefs/FrontierRaids_Factions.xml` (`FrontierRaids_MixedHorde`).

## 메모 (2026-12-20 CONTEXT.md에서 옮김)

| # | 이름 | 상태 | 필요 DLC (2026-12-20 검토, 위키 기준) | 핵심 동작 |
|---|---|---|---|---|
| 9 | 1회성 신규 혼합 세력 | 구현 대상 | 필수 없음. 있는 DLC·모드 세력만 참여(Anomaly 괴물 등) | 플레이어 외 모든 세력+아노말리 괴물 혼합(곤충 제외) |

### 클래스 메모
- 습격 9, 10은 `TryExecuteWorker`를 직접 구현(`IncidentWorker_RaidMixedFactions`, `IncidentWorker_RaidTwoFactions`).

### 보류 해제 검토 (2026-12-20)
| # | 보류 이유 | 해제 조건 |
|---|---|---|
| 9 혼합 세력 | 구성·비율 미정. 세력을 매번 새로 만들고 지우면 세이브 문제가 생김 | **보류 해제됨.** 숨은 고정 적대 세력 하나를 재사용(같은 세력·같은 습격 AI라 정착지만 공격). 게임의 세력을 그때그때 읽어와 플레이어 세력만 빼고 전투 편성이 있는 세력은 적대 여부와 상관없이 전부 참여(모드 세력 포함, 원래 세력 관계는 안 바뀜). 곤충 제외. Anomaly 괴물(존재 세력, 변이체 포함은 해석)도 포함하며 Anomaly가 없으면 자연히 빠짐. 참여 세력 수는 2개~전부 중 랜덤(1개 이하면 기본 습격으로 대신), 포인트는 참여 세력끼리 균등 분배하고, 각 세력 폰은 게임 기본 습격 생성 방식으로 만듦(인원 수는 달라도 됨). 검토 필요: 세력 제외 설정. 다른 세력 소속 메카 동작은 게임에서 확인 [추측] |

## 추가 (2026-12-21)

- `IncidentWorker_RaidMixedFactions.RemoveUnaffordableSources(chosen, totalPoints)`: 몫이 최소 편성 포인트보다 작은 세력 제거(반복).
- `IncidentWorker_RaidMixedFactions.FireVanillaRaid(parms)`: 게임 기본 습격으로 대신 보냄(참여 세력 1개 이하일 때).
- `Patch_PawnGroupMakerUtility_GeneratePawns.MinPointsFor(source)`: parms 없이 구한 세력 최소 편성 포인트, 비정상이면 -1.
