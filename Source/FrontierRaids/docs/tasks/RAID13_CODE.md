# 습격 13 코드 위치: 생귀오파지 분노

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidSanguophageFury.cs` | `IncidentWorker_RaidSanguophageFury` | `TryExecuteWorker`(바꿔치기 `SetSwap`), `MakeImpidSanguophage`(원래 폰과 같은 종류·세력의 `Impid` 폰을 만들어 `Sanguophage` 유전자를 이종 유전자로 추가, `SetXenotypeDirect`로 표시만 변경), `IsImpidSanguophage`, `ApplyRaidEffect`(염색) |

- Def: `FrontierRaid_SanguophageFury`.
