# 습격 19 코드 위치: 추적 드론

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidHunterDrone.cs` | `IncidentWorker_RaidHunterDrone` | `ApplyRaidEffect`: 배낭(`Apparel_PackHunter`) 착용, 작업 등록 |
| `RaidPawnTask_DeployHunterPack.cs` | `RaidPawnTask_DeployHunterPack` | `ShouldDeploy`(피격 또는 사거리 안 적). 발사는 부모 `RaidPawnTask_DeployTurretPack`(습격 5) |

- Def: `FrontierRaid_HunterDrone`.

## 확인한 게임 동작

- `Grenade_HunterPack`은 `Projectile_SpawnsPawnZeroAge`: 발사자 세력으로 `Drone_Hunter`를 만듦.
- 드론: 이동 속도 3.4, 배터리 5시간, 문을 열 수 있음. AI(`HunterDroneConstant`)는 갈 수 있는 가장 가까운 적에게 감.
- `CompHunterDrone`: 적이 가까우면 도화선 120틱 → 반경 2.9, 폭발 피해 40. 피해로 죽어도 폭발. EMP에 기절함.
