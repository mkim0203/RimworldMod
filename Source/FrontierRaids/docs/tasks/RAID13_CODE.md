# 습격 13 코드 위치: 생귀오파지 분노

> 경로는 `Source/FrontierRaids/` 기준. 줄 번호는 바뀌므로 메서드 이름으로 검색하세요. 파일을 추가·이동하면 이 문서를 같이 고칩니다.
> 공통 코드(부모 클래스, 염색, 설정, 작업 목록)는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidSanguophageFury.cs` | `IncidentWorker_RaidSanguophageFury` | `TryExecuteWorker`(바꿔치기 켬), `MakeImpidSanguophage`(유전자 추가, `SetXenotypeDirect`로 표시 종족을 생귀오파지로), `IsImpidSanguophage`, `ApplyRaidEffect`(염색) |
| `Patches/Patch_PawnGroupMakerUtility_GeneratePawns.cs` | (공통 패치) | `SetSwap`/`SwapPawns` |

Def: `Build/FrontierRaids/1.7/Defs/IncidentDefs/FrontierRaids_Incidents.xml`

## 메모 (2026-12-20 CONTEXT.md에서 옮김)

| # | 이름 | 상태 | 필요 DLC (2026-12-20 검토, 위키 기준) | 핵심 동작 |
|---|---|---|---|---|
| 13 | 생귀오파지 분노 | 완료 (2026-12-20) | Biotech (`Impid`, `TribeSavageImpid`, `Sanguophage`) | 일반 습격자 중 5%(최대 20명)만 임프로 바꾸고 생귀오파지 유전자를 함께 줌(한 폰이 둘 다), 나머지는 그대로. 이 폰들만 선호색 염색 |
