# 공통 코드 위치

> 경로는 `Source/FrontierRaids/` 기준. 줄 번호는 적지 않으니 메서드 이름으로 검색하세요. 파일을 추가·이동하면 이 문서를 같이 고칩니다.

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `IncidentWorker_FrontierRaid.cs` | `IncidentWorker_FrontierRaid` (모든 습격의 부모, `IncidentWorker_RaidEnemy` 상속) | `CanFireNowSub`(DLC·설정·기지 가치), `BaseChanceThisGame`(켜진 습격 수로 나눔), `PostProcessSpawnedPawns` → `ApplyRaidEffect`(습격별 구현), `GetLetterLabel`/`GetLetterText`, `ManualFailReason`(수동 발생 실패 이유) |
| `FrontierRaidUtility.cs` | `FrontierRaidUtility` | `AllRaidDefs`, `RequiredModsActive`, `ColonyWealthEnough`(스토리텔러 발생만 제한, 수동은 제한 없음), `FireNow`(설정 창)/`Execute`(개발자 메뉴), `RandomHostileHumanlikeFaction`(적대 인간형 세력 균등 랜덤: 습격 2, 3, 12, 15, 17, 18, 21, 엔딩), `forcedFaction`(엔딩 습격이 지정한 세력), `DyeApparelFavoriteColor`/`DyeApparelAndHair`(옷·머리 염색), `CountByFraction`(비율·최소 1·최대), `InstallDeathAcidifier`(1, 15), `RaidComp` |
| `FrontierRaidExtension.cs` | `FrontierRaidExtension` (`DefModExtension`) | 습격 XML 값: `raidNumber`, `requiredPackageIds`, `letterExtraText`, `minColonyWealth`, `endingDay7Candidate`(기본 false), `allowDuringEnding`(기본 true). 이 확장이 붙은 IncidentDef가 설정 창 목록이 됨 |
| `FrontierRaidsSettings.cs` | `FrontierRaidsSettings` | `IsEnabled`/`SetEnabled`, `raidEnabled`(사용자가 바꾼 값만 저장), 아이콘 값(`showIcons`, `iconPosition`, `iconBackgroundColor`, `iconBackgroundAlpha`, `iconOutline`, `iconOutlineColor`), `keepFledRaiderEffects` |
| `FrontierRaidsMod.cs` | `FrontierRaidsStartup`, `FrontierRaidsMod` | Harmony(`mhkim.frontierraids`) `PatchAll`, `DoSettingsWindowContents`, `DoIconSettings`, `DrawDlcIcons` |
| `MapComponent_FrontierRaids.cs` | `MapComponent_FrontierRaids`, `FrontierRaidPawnTask`(저장됨) | `AddTask`/`Tasks`(드롭 포드처럼 폰이 늦게 나타나는 경우에도 씀), `RunAfterDeath`(죽은 뒤에도 실행), `MarkNoble`/`MarkDuplicator`(아이콘 대상, ID 저장), `MapComponentTick`(매 틱 작업, 30틱마다 전문가 오라), `MapComponentUpdate`(아이콘. Ideology·Anomaly·Biotech·Royalty 중 하나라도 있으면 그림. 다른 DLC 습격에 아이콘을 넣으면 여기도 추가), `FinalizeInit`(불러오기 정리) |
| `DebugActions_FrontierRaids.cs` | `DebugActions_FrontierRaids` | 개발자 메뉴 "Frontier Raids" |
| `SpecialistIconDrawer.cs` | `SpecialistIconDrawer` | `TryDraw`(습격 2, 3, 4, 12, 15, 16, 22), `Draw`(위치·배경 원·외곽선 `OutlineWidth`), `MakeCircleTexture`(게임 원 텍스처는 투명도 100%에서 사각형으로 보여 직접 만듦). Material 때문에 csproj가 `Waylith.dll`도 참조 |
| `SpecialistAuraUtility.cs` | `SpecialistAuraUtility` | 습격 2 사수 감독의 주변 버프(게임은 정착민만 대상) |
| `CreepjoinerRaiderUtility.cs` | `CreepjoinerRaiderUtility` | 습격 4 크립조이너의 장단점 채우기·비활성화 |
| `RaidEffectTracker.cs` | `GameComponent_RaidEffects` (저장됨) | "특수 효과 유지" 설정용. `Record`/`RecordIdeo`가 폰 ID별로 모드가 준 효과(`RaidEffectKind`)를 기록, `CleanIfNeeded`가 제거 |
| `IntermediateThreatPointsCalculator.cs` | `IntermediateThreatPointsCalculator` | 중간 위협 포인트 계산. **어디에서도 호출하지 않음** |

## 여러 습격이 함께 쓰는 패치 (`Patches/`)

| 파일 | 쓰는 습격 | 역할 |
|---|---|---|
| `Patch_PawnGroupMakerUtility_GeneratePawns.cs` | 4, 7, 8, 9, 13, 15, 16, 17 | `SetSwap(비율, 최대, 생성 함수)`/`SwapPawns`(4, 13 바꿔치기, 실패하면 원래 폰 유지), `replaceGenerator`(15, 16, 17 전체 교체), `limitToSingleHumanlike`(7, 8), `GenerateMixed`/`SetFactionQuiet`/`MinPointsFor`(9), `ChooseOptions`/`GenerateFromOption`/`GenerateFirstHumanlike`(7, 8, 17: 구성만 고르고 필요한 폰만 생성. 소지 음식 같은 편성 후처리는 없음), `KeepSingleHumanlike`, `DiscardUnusedPawn`(비공개 `WorldPawns.DiscardPawn(p, silentlyRemoveReferences: true)`로 모든 참조를 지우며 버림) |
| `Patch_PawnGroupMakerUtility_TryGetRandomPawnGroupMaker.cs` | 1, 2, 3 | `requiredGroup`에 맞는 편성만 남겨 commonality 가중치로 다시 고름. `HasRangedKind`(1, 2), `HasMeleeKind`(3) |
| `Patch_Pawn_HealthTracker_AddHediff.cs` | 12 (전체 적용) | 부위가 null인 `Hediff_MissingPart` 추가 차단. 저장된 게임은 `RemoveBrokenMissingParts`로 정리 |
| `Patch_GameDataSaveLoader_SaveGame.cs` | 전체 | 저장 직전 관계·기억 정리 |
| `Patch_WorldPawns_AddPawn.cs` | 전체 | 폰이 월드로 갈 때 `CleanIfNeeded`(설정이 꺼져 있을 때)와 27번 버프 제거(`Hediff_BeerCourage.RemoveFrom`, 항상). 비공개 `WorldPawns.AddPawn` prefix |
| `Patch_LordToil_Siege_Builder.cs` | 17 (모든 공성 적용) | `CanBeBuilder`/`SetAsBuilder`: 기술이 있는 인간형(변이체 제외)만 건설 담당. 게임은 동물·메카도 골라 오류가 남 |
| `Patch_ThreatsGenerator_MakeThreat.cs` | 엔딩 | [TASK_ENDING_CODE.md](TASK_ENDING_CODE.md) |
| `Patch_VisibleRaidPoints_Compat.cs` | 전체 | 그 모드의 `IncidentWorkerTypeEnabled(Type)`이 정확한 타입만 비교해서 모드 습격도 `RaidEnemy` 설정을 따르게 함 |

## Def와 번역

- 습격: `Build/FrontierRaids/1.7/Defs/IncidentDefs/FrontierRaids_Incidents.xml` (부모 `FrontierRaidBase`). 습격별 코드 문서에는 따로 적지 않음.
- 숨은 세력: `Build/FrontierRaids/1.7/Defs/FactionDefs/FrontierRaids_Factions.xml`.
- 번역(4개 언어): `Build/FrontierRaids/Languages/` 아래 `English`, `Korean (한국어)`, `ChineseSimplified (简体中文)`, `Russian (Русский)`의 `Keyed/FrontierRaids.xml`과 `DefInjected/`(영문 제외).
- 편지 추가 문구: 키 `FrontierRaids_LetterExtra_{defName}`, 없으면 XML `letterExtraText`.
- 중국어·러시아어 용어는 게임 공식 언어 파일을 따름. 러시아어는 성별·격 변화를 피하려고 `{0}`을 주격 자리에만 씀.

## 확인한 게임 동작

- `IncidentWorker_Raid.TryExecuteWorker`: `RaidStrategyWorker.SpawnThreats` 또는 `PawnGroupMakerUtility.GeneratePawns` → `PawnsArrivalModeWorker.Arrive` → `PostProcessSpawnedPawns` → `MakeLords`.
- `FactionDef.MinPointsToGeneratePawnGroup(kind, parms)`: 포인트가 너무 낮으면 `float.MaxValue`를 돌려줌 → parms 없이 구해서 씀.
- `CompUsable.UsedBy`: `CanBeUsedBy` 확인 후 `CompUseEffect.DoEffect`.
- `PawnGenerator.GeneratePawn`: 계속 실패하면 null을 돌려주거나 예외를 던짐.
