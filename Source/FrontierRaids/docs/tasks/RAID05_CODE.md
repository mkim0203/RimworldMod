# 습격 5 코드 위치: 포탑 배낭

> 경로는 `Source/FrontierRaids/` 기준. 줄 번호는 바뀌므로 메서드 이름으로 검색하세요. 파일을 추가·이동하면 이 문서를 같이 고칩니다.
> 공통 코드(부모 클래스, 염색, 설정, 작업 목록)는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidTurretPack.cs` | `IncidentWorker_RaidTurretPack` | `ApplyRaidEffect` |
| `RaidPawnTask_DeployTurretPack.cs` | `RaidPawnTask_DeployTurretPack` | `TickTask`, `TryFindDeployCell` |

Def: `Build/FrontierRaids/1.7/Defs/IncidentDefs/FrontierRaids_Incidents.xml`

## 메모 (2026-12-20 CONTEXT.md에서 옮김)

| # | 이름 | 상태 | 필요 DLC (2026-12-20 검토, 위키 기준) | 핵심 동작 |
|---|---|---|---|---|
| 5 | 포탑 배낭 | 구현 대상 | Anomaly (`Apparel_PackTurret`) | 피격 시 포탑 설치, 최대 10명 |

### 클래스 메모
- **`RaidPawnTask_DeployTurretPack`**: `lastHarmTick`로 피격 감지 → 포탑 캡슐 투사체를 직접 발사하고 배낭 제거(습격 5). AI에게 verb 작업을 시키는 방식은 게임에서 동작하지 않았음.

### 보류 해제 검토 (2026-12-20)
| # | 보류 이유 | 해제 조건 |
|---|---|---|
| 5 포탑 배낭 | AI가 포탑 배낭(1회용, 사거리 22.9칸)을 스스로 쓰지 않음 | **보류 해제됨.** 피격 시 근처 칸에 강제로 발동하는 코드를 넣으면 됨 |
