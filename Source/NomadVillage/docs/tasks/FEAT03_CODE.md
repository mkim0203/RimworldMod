# 3단계 코드 위치

`Source/NomadVillage/`

| 파일 | 클래스와 주요 메서드 |
|---|---|
| NomadGrowth.cs | `NomadGrowth`(`Recruits`, `Spend`, `BuyAnimal`) |
| NomadRare.cs | `NomadRare`(`Pool`, `Fits`, `Buy`, `RepairBooks`: `GameComponent_NomadVillage.LoadedGame`에서 부름), `StockGenerator_NomadRare`(거래 창에서 사고팔 수 있게 함) |
| NomadArrival.cs | `TryArrive` |

## 확인한 게임 코드
- StockGeneratorUtility.TryMakeForStockSingle은 품질을 정하지 않습니다. 상인 물건은 Thing.PostGeneratedForTrader에서 품질이 정해지고, Book은 그때(PostQualitySet) 제목과 설명이 생깁니다. 설명이 null이면 거래 창 툴팁(ActiveTip.FinalText)이 매 프레임 오류를 냅니다.
