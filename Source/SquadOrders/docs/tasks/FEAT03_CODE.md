# FEAT03 코드 위치

> 경로는 `Source/SquadOrders/` 기준.

| 파일 | 클래스 | 역할 |
|---|---|---|
| `FloatMenuOptionProvider_EatEach.cs` | `FloatMenuOptionProvider_EatEach` | 메뉴(`GetOptions`), 대상 음식(`IsFood`, `IsAvailable`), 먹을 수 있는 정착민(`CanEat`), 먹는 양(`AmountToFill`), 배정(`EatEach`), 명령(`OrderToEat`) |
| `FloatMenuOptionProvider_EquipEach.cs` | `FloatMenuOptionProvider_EquipEach` | 찾는 범위(`InSearchArea`)를 함께 씀 |

## 확인한 게임 코드 (IL)

- `FloatMenuOptionProvider_Ingest.GetSingleOptionFor`: 기본 먹기 메뉴. 먹을 수 있는 조건과 경고는 여기 것을 따름.
- `FoodUtility.WillIngestStackCountOf`: 허기를 채울 개수. `maxNumToIngestAtOnce`가 있으면 그만큼으로 제한(식사 1, 초콜릿 4, 페미컨 제한 없음).
- `FoodUtility.GetMaxAmountToPickup`: 다른 정착민이 예약한 양을 뺀 개수.
- `Pawn_JobTracker.TryTakeOrderedJob`: 호출 즉시 예약하므로 다음 정착민 계산에 반영됨. 세 번째 인자가 true면 뒤에 이어서 함.