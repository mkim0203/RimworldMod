# 습격 1 코드 위치: 특제 무기

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidUniqueWeapon.cs` | `IncidentWorker_RaidUniqueWeapon` | `TryExecuteWorker`(편성 제한 켬), `ApplyRaidEffect`, `IsCandidate`, `ReplaceWeapon`(`{defName}_Unique`), `PickByFactionTech` |
| `Patches/Patch_PawnGroupMakerUtility_TryGetRandomPawnGroupMaker.cs` | 공통 패치 | `HasRangedKind` |

- Def: `FrontierRaid_UniqueWeapon`. 산성화 장치는 `FrontierRaidUtility.InstallDeathAcidifier`.
- 특성은 게임 `CompUniqueWeapon.PostPostMake`가 랜덤으로 붙임.
