# 습격 15 코드 위치: 메카니터

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidMechanitor.cs` | `IncidentWorker_RaidMechanitor` | `TryExecuteWorker`(세력, 생성 함수 연결), `GenerateRaidPawns`(분대 + 일반 폰, `replaceGenerator`), `Squads`(구성 5개), `PrepareMechanitor`(메크링크·산성화 장치·염색), `ArriveModeFor`(진공 맵이면 EdgeDrop, 아니면 EdgeWalkIn), `links`/`ApplyRaidEffect`(메카니터와 메카 짝 등록) |
| `RaidPawnTask_MechanitorLink.cs` | `RaidPawnTask_MechanitorLink` | 짝(`mechs`)을 저장하고, 메카니터가 죽으면 메크링크 제거와 메카 폭주(`BerserkMechanoid`). `RunAfterDeath` 필요 |
| `RaidPawnTask_MechUncontrolledEffect.cs` | `RaidPawnTask_MechUncontrolledEffect` | 폭주 동안 `MechUncontrolled` 효과 |

- Def: `FrontierRaid_Mechanitor`(`minColonyWealth` 100000). 폭주 메시지 키 `FrontierRaids_MechsBerserk`.

## 확인한 게임 동작

- `MechanitorUtility.ShouldBeMechanitor`는 플레이어 세력만 통과 → 적 메카니터에게는 지휘 연결이 없어 짝을 직접 저장.
- 죽은 폰은 Destroyed 상태로 시체 안에 남음 → 작업 목록에서 지워지지 않게 `RunAfterDeath`를 씀.
- 대역폭/전투력: 밀리터 1/45, 리져너리 2/150, 센추리온 5/250, 사이더 2/150, 파이크맨 2/110, 메카니터 -/85.
- 궤도 진입 제한: `FactionCanBeGroupSource`의 `arrivalLayerWhitelist`, `onlyAllowWhitelistedArrivals`. 진공복: `PawnApparelGenerator.NeedVacuumResistance`.
