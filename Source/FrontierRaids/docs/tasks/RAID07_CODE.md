# 습격 7 코드 위치: 정신 파동기

> 경로는 `Source/FrontierRaids/` 기준. 줄 번호는 바뀌므로 메서드 이름으로 검색하세요. 파일을 추가·이동하면 이 문서를 같이 고칩니다.
> 공통 코드(부모 클래스, 염색, 설정, 작업 목록)는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidPsychicAnimalPulser.cs` | `IncidentWorker_RaidPsychicAnimalPulser` | `ApplyRaidEffect` |
| `Raids/IncidentWorker_RaidArtifactUser.cs` | `IncidentWorker_RaidArtifactUser`(7·8 공통 부모) | `TryExecuteWorker`(1명 제한 켬), `ResolveRaidStrategy`, `ApplyRaidEffect` |
| `RaidPawnTask_UseArtifact.cs` | `RaidPawnTask_UseArtifact` | `TickTask`, `UseNow` |
| `Patches/Patch_PawnGroupMakerUtility_GeneratePawns.cs` | (공통 패치) | `limitToSingleHumanlike` |

Def: `Build/FrontierRaids/1.7/Defs/IncidentDefs/FrontierRaids_Incidents.xml`

## 메모 (2026-12-20 CONTEXT.md에서 옮김)

| # | 이름 | 상태 | 필요 DLC (2026-12-20 검토, 위키 기준) | 핵심 동작 |
|---|---|---|---|---|
| 7 | 정신 파동기 + 식인동물 습격 | 구현 대상 | 없음(코어) [추측] | 폰 1명이 등장 직후 사용, 이후 일반 공격. 식인동물 습격 1회 동시 발생 |

### 클래스 메모
- **`IncidentWorker_RaidArtifactUser`** (추상, `Raids/`): 인간형 세력만, `ImmediateAttack` 고정, 폰 1명 제한 플래그, 그 폰에게 `RaidPawnTask_UseArtifact`. 습격 7, 8의 부모.
- **`RaidPawnTask_UseArtifact`**: 폰이 맵에 나타나면 아이템 사용 시간만큼 `Wait_Combat` 후, 발밑에 아티팩트를 만들어 `CompUsable.UsedBy(pawn)`로 사용(습격 7, 8).

### 필요한 RimWorld 클래스·Def (작성 당시 [추측], 1.7에서 확인 필요)
**습격 7**: `ThingDef "PsychicAnimalPulser"`, `CompUsable` / `CompUseEffect`, `IncidentDefOf.ManhunterPack` (`IncidentWorker_ManhunterPack`).
