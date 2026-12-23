# 습격 19 코드 위치: 추적 드론

> 경로는 `Source/FrontierRaids/` 기준. 줄 번호는 바뀌므로 메서드 이름으로 검색하세요. 파일을 추가·이동하면 이 문서를 같이 고칩니다.
> 공통 코드(부모 클래스, 설정, 작업 목록)는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidHunterDrone.cs` | `IncidentWorker_RaidHunterDrone` | `ApplyRaidEffect`: 배낭(`Apparel_PackHunter`) 착용, 작업 등록 |
| `RaidPawnTask_DeployHunterPack.cs` | `RaidPawnTask_DeployHunterPack` | `ShouldDeploy`: 피격 또는 사거리 안에 보이는 적. 발사는 부모 `RaidPawnTask_DeployTurretPack`(습격 5)의 `TickTask` |

Def: `Build/FrontierRaids/1.7/Defs/IncidentDefs/FrontierRaids_Incidents.xml` (`FrontierRaid_HunterDrone`, raidNumber 19)
번역 키: `FrontierRaids_LetterExtra_FrontierRaid_HunterDrone`(영문·한글), 한글 DefInjected.

## 다른 코드에 바꾼 것

- `RaidPawnTask_DeployTurretPack`: 발동 조건을 `ShouldDeploy`(virtual)로 분리. 습격 5의 조건(피격)은 그대로.

## 확인한 게임 동작 (2026-12-23, Odyssey Def와 리플렉션)

- 캡슐 `Grenade_HunterPack`은 `Projectile_SpawnsPawnZeroAge`: 발사자 세력으로 `Drone_Hunter`를 만듦.
- 드론: 이동 속도 3.4, 배터리 12,500틱(5시간), 문을 열 수 있음. AI(`HunterDroneConstant`)는 갈 수 있는 가장 가까운 적에게 감.
- `CompHunterDrone`: 30틱마다 가까운 적을 확인해 도화선(120틱) 시작 → 반경 2.9, Bomb 40 피해. 죽어도(`Notify_Killed`) 피해 정보가 있으면 폭발.
- EMP: 드론 살 종류가 `isOrganic=false`라 기절함(`StunHandler.CanBeStunnedByDamage`).
