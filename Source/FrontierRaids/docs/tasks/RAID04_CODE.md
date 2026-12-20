# 습격 4 코드 위치: 모조먼지

> 경로는 `Source/FrontierRaids/` 기준. 줄 번호는 바뀌므로 메서드 이름으로 검색하세요. 파일을 추가·이동하면 이 문서를 같이 고칩니다.
> 공통 코드(부모 클래스, 염색, 설정, 작업 목록)는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidDeadlifeDust.cs` | `IncidentWorker_RaidDeadlifeDust` | `TryExecuteWorker`(바꿔치기 켬), `MakeCreepjoiner`, `ApplyRaidEffect` |
| `RaidPawnTask_DeadlifeDust.cs` | `RaidPawnTask_DeadlifeDust` | `TickTask`(모조생명 먼지 사용) |
| `CreepjoinerRaiderUtility.cs` | `CreepjoinerRaiderUtility` | `Prepare`, `NeedsRepair`(크립조이너 오류 방지) |
| `SpecialistIconDrawer.cs` | `SpecialistIconDrawer` | 먼지 방출 능력 아이콘 |
| `Patches/Patch_PawnGroupMakerUtility_GeneratePawns.cs` | (공통 패치) | `SetSwap`/`SwapPawns` |

Def: `Build/FrontierRaids/1.7/Defs/IncidentDefs/FrontierRaids_Incidents.xml`

## 메모 (2026-12-20 CONTEXT.md에서 옮김)

| # | 이름 | 상태 | 필요 DLC (2026-12-20 검토, 위키 기준) | 핵심 동작 |
|---|---|---|---|---|
| 4 | 크립조이너 모조먼지 | 구현 대상 | Anomaly (크립조이너 특성 '망자의 군주') | 5%, 최대 10명. 3초마다 주변 시체 3구 이상 확인 후 사용 |

### 클래스 메모
- **`RaidPawnTask_UseAbility`**: 등장 후 지연 또는 전투 시작 시 `Ability.Activate(자신)`(습격 2, 3). **`RaidPawnTask_DeadlifeDust`**: 3초마다 시체 3구 확인 후 모조먼지 방출(습격 4).

### 필요한 RimWorld 클래스·Def (작성 당시 [추측], 1.7에서 확인 필요)
**습격 4**: 크립조이너 `CreepJoinerFormKindDef` 등, 모조먼지(Shambler dust) 능력의 Def 이름 미확인. 시체 탐색은 `GenRadial.RadialDistinctThingsAround`, `Corpse`.
