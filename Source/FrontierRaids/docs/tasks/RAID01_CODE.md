# 습격 1 코드 위치: 특제 무기

> 경로는 `Source/FrontierRaids/` 기준. 줄 번호는 바뀌므로 메서드 이름으로 검색하세요. 파일을 추가·이동하면 이 문서를 같이 고칩니다.
> 공통 코드(부모 클래스, 염색, 설정, 작업 목록)는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidUniqueWeapon.cs` | `IncidentWorker_RaidUniqueWeapon` | `TryExecuteWorker`(편성 제한 켬), `ApplyRaidEffect`, `IsCandidate`, `ReplaceWeapon`, `PickByFactionTech`, `InstallDeathAcidifier` |
| `Patches/Patch_PawnGroupMakerUtility_TryGetRandomPawnGroupMaker.cs` | (공통 패치) | `HasRangedKind`로 근접 전용 편성 제외 |

Def: `Build/FrontierRaids/1.7/Defs/IncidentDefs/FrontierRaids_Incidents.xml`

## 메모 (2026-12-20 CONTEXT.md에서 옮김)

| # | 이름 | 상태 | 필요 DLC (2026-12-20 검토, 위키 기준) | 핵심 동작 |
|---|---|---|---|---|
| 1 | 특제 무기 | 구현 대상 | Odyssey(고유 무기). Death acidifier는 1.7 Core라 Royalty 불필요(2026-12-20 Def 확인) | 원거리 무기 폰 5%의 무기를 파괴하고 랜덤 옵션 특제 무기로 교체. Death acidifier 이식, 선호색 염색. 소모성·유틸리티·일회성 로켓 발사기 제외 |

### 필요한 RimWorld 클래스·Def (작성 당시 [추측], 1.7에서 확인 필요)
**습격 1**: `pawn.equipment.Primary`, `ThingDef.IsRangedWeapon`, `ThingDef.IsMeleeWeapon`, `pawn.equipment.DestroyEquipment`, `ThingMaker.MakeThing`, `pawn.equipment.AddEquipment`, `CompQuality`, `CompUniqueWeapon` / `WeaponTraitDef` (Odyssey 특제 무기), `CompBiocodable` (생체인증, 현재 취소선이라 사용 안 함), `HediffDef "DeathAcidifier"`, `pawn.health.AddHediff`, `BodyPartRecord`.
