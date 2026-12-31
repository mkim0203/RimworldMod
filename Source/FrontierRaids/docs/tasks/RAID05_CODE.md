# 습격 5 코드 위치: 포탑 배낭

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidTurretPack.cs` | `IncidentWorker_RaidTurretPack` | `ApplyRaidEffect`(`Apparel_PackTurret` 착용, 작업 등록) |
| `RaidPawnTask_DeployTurretPack.cs` | `RaidPawnTask_DeployTurretPack`(습격 19의 부모) | `TickTask`(15틱마다), `ShouldDeploy`(피격 `lastHarmTick`), `TryFindDeployCell` |

- Def: `FrontierRaid_TurretPack`.
- 주의: AI에게 배낭 사용 작업(`UseVerbOnThing`)을 시키는 방식은 게임에서 동작하지 않아, 배낭 verb의 `defaultProjectile`을 직접 `Launch`함. 포탑 세력은 발사자 세력(`Projectile_SpawnsThing.Impact`).
