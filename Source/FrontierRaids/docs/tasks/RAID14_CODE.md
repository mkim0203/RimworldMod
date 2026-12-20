# 습격 14 코드 위치: 속에서 우러나오는 분사

> 경로는 `Source/FrontierRaids/` 기준. 줄 번호는 바뀌므로 메서드 이름으로 검색하세요. 파일을 추가·이동하면 이 문서를 같이 고칩니다.
> 공통 코드(부모 클래스, 염색, 설정, 작업 목록)는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidInnerSpew.cs` | `IncidentWorker_RaidInnerSpew` | `ApplyRaidEffect`(화염·산성 반씩 배정, 색 염색) |

Def: `Build/FrontierRaids/1.7/Defs/IncidentDefs/FrontierRaids_Incidents.xml`

## 메모 (2026-12-20 CONTEXT.md에서 옮김)

| # | 이름 | 상태 | 필요 DLC (2026-12-20 검토, 위키 기준) | 핵심 동작 |
|---|---|---|---|---|
| 14 | 속에서 우러나오는 분사 | 완료 (2026-12-20) | Biotech (`FireSpew`, `AcidSpray` 유전자) | 10%, 최대 30명. 선정 폰을 반으로 나눠 화염/산성 분사 유전자 하나씩. 능력 사용은 게임 기본 AI. 화염 빨강, 산성 초록 염색 |
