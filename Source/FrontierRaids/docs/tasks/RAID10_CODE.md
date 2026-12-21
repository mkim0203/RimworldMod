# 습격 10 코드 위치: 두 세력 전투

> 경로는 `Source/FrontierRaids/` 기준. 줄 번호는 바뀌므로 메서드 이름으로 검색하세요. 파일을 추가·이동하면 이 문서를 같이 고칩니다.
> 공통 코드(부모 클래스, 염색, 설정, 작업 목록)는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidTwoFactions.cs` | `IncidentWorker_RaidTwoFactions` | `TryExecuteWorker`, `TryFindHostilePair`, `MakeRaidParms`, `ApplyRaidEffect` |

Def: `Build/FrontierRaids/1.7/Defs/IncidentDefs/FrontierRaids_Incidents.xml`

## 메모 (2026-12-20 CONTEXT.md에서 옮김)

| # | 이름 | 상태 | 필요 DLC (2026-12-20 검토, 위키 기준) | 핵심 동작 |
|---|---|---|---|---|
| 10 | 2세력 교전 | 구현 대상 | 없음(코어) [추측] | 서로 적대인 두 세력의 기본 습격을 포인트 절반씩 2회 발생. 교전은 기본 룰 |

### 클래스 메모
- 습격 9, 10은 `TryExecuteWorker`를 직접 구현(`IncidentWorker_RaidMixedFactions`, `IncidentWorker_RaidTwoFactions`).

### 보류 해제 검토 (2026-12-20)
| # | 보류 이유 | 해제 조건 |
|---|---|---|
| 10 2세력 교전 | 두 세력 모두 정착지를 노려서, 서로 우선 공격하게 하려면 전용 AI가 필요 | **보류 해제됨.** 전용 AI 대신 서로 다른 적대 세력의 기본 습격을 현재 포인트 절반씩 2회 발생, 교전은 기본 룰(2026-12-20 사용자 결정). 두 세력은 플레이어와 적대이면서 서로도 적대인 쌍만(기본 적대 습격 제약 때문, 2026-12-20 사용자 결정). 진입은 게임 기본 룰. 검토 필요: 설정에서 비율 조절. 쌍이 없으면 기본 습격 1회(전체 포인트는 해석). |

## 추가 (2026-12-21)

- `IncidentWorker_RaidTwoFactions.CanRaidWithPoints(faction, points)`: Combat 편성이 있고 최소 편성 포인트(parms 없이 계산)가 points 이하인지. `TryFindHostilePair`에 절반 포인트 parms를 넘겨 후보를 고름.
