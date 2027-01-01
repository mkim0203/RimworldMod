# 2단계 코드 위치

`Source/NomadVillage/`

| 파일 | 클래스와 주요 메서드 |
|---|---|
| NomadTrade.cs | `Patch_TraderTracker_Goods`, `Patch_TraderTracker_GiveSoldThingToPlayer`, `Patch_TraderTracker_GiveSoldThingToTrader`, `Patch_InventoryTracker_DropAllNearPawn` |
| NomadUtility.cs | `IsValuable`, `IsCargo`, `HandOverValuables` |
| LordJob_NomadVillage.cs | `Trading`, `UpdateTrader`, `StopTrading`, `TradeGoods`, `ToStore`, `OwnCount` |
| NomadVillageMod.cs | `NomadGroup.UpdateLeader`, `GameComponent_NomadVillage`(`Offend`, `StartVisit`, `Refusing`) |
| Village.cs | `MarkSold`, `IsSold` |

Defs: `NomadVillage_Trader` (사고팔 수 있는 종류)

## 확인한 게임 코드
- `Pawn_InventoryTracker.DropAllNearPawn`: 죽음·쓰러짐·포로(`Pawn.DropAndForbidEverything`)와 벗기기(`Pawn.Strip`, 시체 포함)가 모두 이것으로 소지품을 떨어뜨립니다.
- `Pawn_TraderTracker.CanTradeNow`: `mindState.wantsToTradeWithColony`가 켜져 있고 팔 물건이 있어야 거래됩니다.
- `PawnComponentsUtility.AddAndRemoveDynamicComponents`: 위 값이 꺼져 있으면 `trader`를 없앱니다.
- `TraderKindDef.WillTrade`: `StockGenerator.HandlesThingDef`가 하나라도 맞아야 거래 창에서 사고팔 수 있습니다.
- `TradeDeal.AddAllTradeables`: 상인의 `Goods`는 종류를 가리지 않고 모두 올립니다.