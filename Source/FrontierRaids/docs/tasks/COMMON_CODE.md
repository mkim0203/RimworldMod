# 공통 코드 위치

> 경로는 `Source/FrontierRaids/` 기준. 줄 번호는 바뀌므로 메서드 이름으로 검색하세요. 파일을 추가·이동하면 이 문서를 같이 고칩니다.

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `IncidentWorker_FrontierRaid.cs` | `IncidentWorker_FrontierRaid` (모든 습격의 부모, `IncidentWorker_RaidEnemy` 상속) | `CanFireNowSub`(DLC·설정 확인), `BaseChanceThisGame`(켜진 습격 수로 나눔), `PostProcessSpawnedPawns` → `ApplyRaidEffect`(습격별 구현), `GetLetterLabel`/`GetLetterText`(편지에 `letterExtraText` 추가) |
| `FrontierRaidUtility.cs` | `FrontierRaidUtility` | `AllRaidDefs`, `RequiredModsActive`, `FireNow`/`Execute`(즉시 발생·개발자 메뉴), `DyeApparelFavoriteColor`/`DyeApparelAndHair`(옷·머리 염색), `CountByFraction`(비율·최소 1·최대), `RaidComp` |
| `FrontierRaidExtension.cs` | `FrontierRaidExtension` | IncidentDef 확장: `raidNumber`, `requiredPackageIds`, `letterExtraText` |
| `FrontierRaidsSettings.cs` | `FrontierRaidsSettings` | `IsEnabled`/`SetEnabled`(습격별 켜기·끄기 저장) |
| `FrontierRaidsMod.cs` | `FrontierRaidsStartup`, `FrontierRaidsMod` | Harmony `PatchAll`; 설정 창 `DoSettingsWindowContents`(설명·아이콘 설정은 고정, 습격 목록은 `Widgets.BeginScrollView` 스크롤, 2026-12-21), `DrawDlcIcons` |
| `MapComponent_FrontierRaids.cs` | `MapComponent_FrontierRaids`, `FrontierRaidPawnTask` | `AddTask`, `MarkNoble`/`IsMarkedNoble`(습격 16 귀족 아이콘 대상, ID 저장), `MarkDuplicator`/`IsMarkedDuplicator`(습격 22 복제술사 아이콘 대상, ID 저장), `MapComponentTick`(작업 실행, 30틱마다 전문가 오라), `MapComponentUpdate`(아이콘), `FinalizeInit`(불러오기 정리: 크립조이너, 부위 없는 손상) |
| `DebugActions_FrontierRaids.cs` | `DebugActions_FrontierRaids` | 개발자 메뉴 "Execute frontier raid with points..." |
| `IntermediateThreatPointsCalculator.cs` | `IntermediateThreatPointsCalculator` | 위협 포인트 계산 보조 |

## 여러 습격이 함께 쓰는 패치 (`Patches/`)

| 파일 | 쓰는 습격 | 역할 |
|---|---|---|
| `Patch_PawnGroupMakerUtility_GeneratePawns.cs` | 4, 7, 8, 9, 13 | `limitToSingleHumanlike`(7·8 한 명), `mixedSources`/`GenerateMixed`/`SetFactionQuiet`(9 혼합), `SetSwap`/`ClearSwap`/`SwapPawns`(4·13 바꿔치기) |
| `Patch_PawnGroupMakerUtility_TryGetRandomPawnGroupMaker.cs` | 1, 2, 3 | `requiredGroup`이 켜진 동안 맞지 않는 편성 재선택. `HasRangedKind`/`HasMeleeKind` |
| `Patch_Pawn_HealthTracker_AddHediff.cs` | 12 (전체에 적용) | 부위 null인 '부위 없음' 추가 차단, `RemoveBrokenMissingParts` |
| `Patch_GameDataSaveLoader_SaveGame.cs` | 전체 | 저장 직전 버려진 폰을 가리키는 관계·기억 정리 |
| `Patch_VisibleRaidPoints_Compat.cs` | 전체 | Visible Raid Points 호환(그 모드가 있을 때만) |

Def: `Build/FrontierRaids/1.7/Defs/IncidentDefs/FrontierRaids_Incidents.xml` (습격), `Build/FrontierRaids/1.7/Defs/FactionDefs/FrontierRaids_Factions.xml` (2·3 전문가 세력, 9 혼합 세력).

## 메모 (2026-12-20 CONTEXT.md에서 옮김)

### 클래스 메모
- **`FrontierRaidsStartup`** (`[StaticConstructorOnStartup]`): `new Harmony("mhkim.frontierraids").PatchAll(...)`. 패치는 `Patches/` 폴더.
- **`Patch_PawnGroupMakerUtility_GeneratePawns`**: Postfix. `limitToSingleHumanlike` 플래그가 켜진 동안만 결과를 인간형 1명으로 줄임(습격 7, 8). `mixedSources`가 있고 대상 세력이 숨은 혼합 세력이면 참여 세력별로 폰을 만들어 혼합 세력으로 옮긴 목록으로 바꿈(습격 9). `SetSwap(비율, 최대, 생성 함수)`가 켜져 있으면 인간형 습격자 일부를 생성 함수가 만든 폰으로 바꿔치기(습격 4 크립조이너, 습격 13 임프 겸 생귀오파지; 실패 시 원래 폰 유지).
- **`Patch_Pawn_HealthTracker_AddHediff`**: Prefix. 부위가 null인 `Hediff_MissingPart` 추가를 막음(습격 12 급속 재생 폰이 쓰러질 때 생기던 매 틱 NRE). 저장된 게임은 `MapComponent_FrontierRaids.FinalizeInit`에서 그런 상태를 지움.
- **`Patch_GameDataSaveLoader_SaveGame`**: Prefix. 저장(수동·자동) 직전에 버려진(Discarded) 폰을 가리키는 관계(`DirectPawnRelation`)·기억(`Thought_Memory`)을 지움("otherPawn … not deep-saved" 경고 방지). 지운 내용과, 어디에도 속하지 않은 폰을 가리키는 관계는 로그로 남김(원인 확인용).
- **`Patch_PawnGroupMakerUtility_TryGetRandomPawnGroupMaker`**: Postfix. `requiredGroup` 조건이 켜진 동안(습격 1, 2, 3) 조건에 맞지 않는 편성이 뽑히면 맞는 편성 중에서 commonality 가중치로 다시 고름. 습격 1, 2는 원거리 폰 종류가 있는 편성, 습격 3은 근접·맨손 폰 종류가 있는 편성.
- **`Patch_VisibleRaidPoints_Compat`**: Postfix(호환, 그 모드가 있을 때만 적용). Visible Raid Points의 `IncidentWorkerTypeEnabled(Type)`이 정확한 타입만 비교해 이 모드 습격에 레이드 포인트가 안 보이던 문제. 이 모드 습격 워커는 그 모드의 "적대 습격(RaidEnemy)" 설정을 따름. 다른 포인트 표시 모드는 각자 판정 방식이 달라 일반 호환은 하지 않음(2026-12-20).
- Def 파일: `Build/FrontierRaids/1.7/Defs/FactionDefs/FrontierRaids_Factions.xml` (숨은 세력: 습격 9 `FrontierRaids_MixedHorde`, 습격 2·3 `FrontierRaids_SpecialistBand` — 해적 상속, 전용 이념, 습격마다 이름 변경).
- 확인한 게임 동작(IL 호출 목록, 2026-12-20): `IncidentWorker_Raid.TryExecuteWorker`는 `RaidStrategyWorker.SpawnThreats` 또는 `PawnGroupMakerUtility.GeneratePawns` → `PawnsArrivalModeWorker.Arrive` → `PostProcessSpawnedPawns` 순서. `CompUsable.UsedBy`는 `CanBeUsedBy`(Flesh, 도달·예약 확인) 후 `CompUseEffect.DoEffect` 실행.
- 게임 코드 확인 방법: 이 PC에는 디컴파일 소스가 없음. 스크래치 폴더의 리플렉션 도구로 시그니처와 메서드의 호출 목록(IL)만 봄.
- **`FrontierRaidsMod : Mod`**: `Settings` static 필드, 설정 창(습격별 on/off 체크박스 + 필요 DLC 아이콘 + "지금 발생" 버튼, 꺼진 습격은 버튼 흐리게).
- **`FrontierRaidsSettings`**: `raidEnabled` (defName → bool, 사용자가 바꾼 값만 저장). DLC 없으면 항상 off.
- **`FrontierRaidExtension : DefModExtension`**: `raidNumber`, `requiredPackageIds`(예: `Ludeon.RimWorld.Anomaly`), `letterExtraText`. 이 확장이 붙은 IncidentDef가 설정 창 목록이 됨.
- **`IncidentWorker_FrontierRaid : IncidentWorker_RaidEnemy`** (추상): `CanFireNowSub`에서 DLC·on/off 확인, `PostProcessSpawnedPawns`에서 `ApplyRaidEffect(parms, map, pawns)` 호출, 편지 제목·본문에 습격 이름과 `letterExtraText` 추가.
- **`MapComponent_FrontierRaids`**: `FrontierRaidPawnTask`(IExposable, 폰 참조 저장) 목록을 매 틱 처리. 드롭 포드처럼 폰이 늦게 나타나는 경우에 씀. `FinalizeInit`에서 장단점이 빈 크립조이너 습격자를 고침(습격 4, `CreepjoinerRaiderUtility`). `MapComponentUpdate`에서 전문가 세력 폰의 이념 역할 아이콘(습격 2·3)과 적대 폰의 모조생명 먼지 방출 능력 아이콘(습격 4)을 몸 중앙에 그림(`SpecialistIconDrawer`; Material 사용 때문에 csproj가 `Waylith.dll`도 참조).
- **`DebugActions_FrontierRaids`**: 개발자 메뉴 "Frontier Raids" 묶음. 습격 → 포인트를 골라 `FrontierRaidUtility.Execute(def, map, points)`로 실행(꺼 둔 습격도 가능).
- **`SpecialistAuraUtility`**: 습격 2 사수 감독의 주변 버프를 적 세력에도 적용(원래 게임은 정착민만). `MapComponentTick`에서 30틱마다 호출.
- **`FrontierRaidUtility`**: `AllRaidDefs`, `RequiredModsActive`, `FireNow`(수동 발생, `StorytellerUtility.DefaultParmsNow` + `forced=true`).
- **`IntermediateThreatPointsCalculator.Calculate(IIncidentTarget)`**: 중간 위협 포인트 = 부 포인트 + 폰 포인트 합계. 1.7 `StorytellerUtility.DefaultThreatPointsNow`의 앞부분을 복제하고, 랜덤·적응도·난이도 위협 비율·이야기꾼 일수 계수는 뺌. `StorytellerUtility`의 private 커브 5개를 `AccessTools.Field` 리플렉션으로 읽음. 포켓맵이면 원래 맵으로 바꿔서 계산. **아직 어디에서도 호출하지 않음.**

설정 창 코드 스타일 참고: `Source/BabAndJam/BabAndJamSettings.cs` (`ModSettings` + `Scribe_Values.Look` + `Mod.Settings` static 필드 패턴).

### 공통으로 쓰는 RimWorld 클래스·Def (작성 당시 [추측], 1.7에서 확인 필요)
- 습격 폰 확보 지점: `IncidentWorker_Raid.TryGenerateRaidInfo(IncidentParms, out List<Pawn>, bool)` Postfix, 또는 `IncidentWorker_RaidEnemy`. 폰 도착 이후: `PawnsArrivalModeWorker.Arrive`.
- 포인트: `IncidentParms.points`, `StorytellerUtility.DefaultThreatPointsNow`, 기존 `IntermediateThreatPointsCalculator`.
- 수동 발생: `IncidentDef` + `IncidentWorker` 서브클래스, `IncidentWorker.TryExecute(parms)`, `StorytellerUtility.DefaultParmsNow`. 또는 `[DebugAction]`.
- 설정: `ModSettings`, `Mod.DoSettingsWindowContents`, `Listing_Standard.CheckboxLabeled`, `Mod.SettingsCategory`.
- DLC 확인: `ModsConfig.RoyaltyActive / IdeologyActive / BiotechActive / AnomalyActive` (Odyssey는 `ModsConfig.OdysseyActive` [추측]).
- 염색: `pawn.story.favoriteColor` (1.6부터 `ColorDef`일 수 있음), `Apparel.SetColor` 또는 `CompColorable.SetColor`, `pawn.apparel.WornApparel`.
- 지연 실행(5초 = 300틱, 3초 = 180틱): `MapComponent` 또는 `GameComponent`의 `Tick`, `Find.TickManager.TicksGame`, `GenTicks`.

## 번역 (2026-12-20)

| 파일 | 내용 |
|---|---|
| `Build/FrontierRaids/Languages/English/Keyed/FrontierRaids.xml` | 영문 키: 설정 창(`FrontierRaids_SettingsDesc1/2`, `FireNow`, `DlcRequired`, `Off`), 메시지(`RaidFired`, `RaidFailed`), 편지 추가 문구(`FrontierRaids_LetterExtra_{defName}`) |
| `Build/FrontierRaids/Languages/Korean (한국어)/Keyed/FrontierRaids.xml` | 같은 키의 한글 |
| `Build/FrontierRaids/Languages/Korean (한국어)/DefInjected/IncidentDef/`, `FactionDef/` | 습격·세력 Def의 한글 label/description 등 (Def XML 자체는 영문) |

편지 추가 문구는 `IncidentWorker_FrontierRaid.GetLetterText`가 키를 찾고, 키가 없으면 XML `letterExtraText`를 씁니다.

## 적대 세력 랜덤 선택 (2026-12-21)

- `FrontierRaidUtility.RandomHostileHumanlikeFaction(worker, parms, groupFilter, exclude)`: 플레이어 적대 인간형 세력 중 균등 랜덤(습격 금지 세력·모드 숨은 세력 제외, 습격 가능, Combat 편성 조건, 최소 편성 포인트 충족). 습격 2, 3, 12에서 사용.

## 추가 (2026-12-21, 습격 15)

- `FrontierRaidExtension.minColonyWealth` + `FrontierRaidUtility.ColonyWealthEnough`: `IncidentWorker_FrontierRaid.CanFireNowSub`에서 스토리텔러 발생에 기지 가치 조건(수동 발생은 제한 없음).
- `FrontierRaidUtility.InstallDeathAcidifier`: 산성화 장치 이식(습격 1, 15).
- `Patch_PawnGroupMakerUtility_GeneratePawns.replaceGenerator`: 습격 폰 결과 전체 바꿔치기(습격 15).
- `Patch_PawnGroupMakerUtility_GeneratePawns.ChooseOptions` / `GenerateFromOption`: 적은 인원 습격(7, 8, 17)용 빠른 생성. `TryGetRandomPawnGroupMaker` + `ChoosePawnGenOptionsByPoints`(전체 포인트)로 구성만 고르고, 필요한 폰만 `PawnGenerator.GeneratePawn`(kind, 세력, 타일, 이념, 제노타입, 거주민, 나이 제한은 게임 일반 편성과 같게; 음식 소지품 등 편성 후처리는 없음). 1명 제한(`limitToSingleHumanlike`)은 `GenerateFirstHumanlike`, 실패하면 예전 방식(전체 생성 후 `KeepSingleHumanlike`).
- `Patch_PawnGroupMakerUtility_GeneratePawns.KeepSingleHumanlike` / `DiscardUnusedPawn`: 쓰지 않는 생성 폰을 관계·기억 정리 후, 비공개 `WorldPawns.DiscardPawn(p, silentlyRemoveReferences: true)`(리플렉션)로 이야기·전투 기록 등 모든 참조를 조용히 지우며 버림(실패하면 tale·battle log 직접 정리 후 `PassToWorld`)(습격 4, 7, 8, 13, 16, 17).

## 아이콘 표시 설정 (2026-12-21)

- `FrontierRaidsSettings`: `iconPosition`(`IconPosition` Top/Center/Bottom), `iconBackgroundColor`(`IconBackgroundColors` 번호), `iconBackgroundAlpha`, `IconBackground`.
- `FrontierRaidsMod.DoIconSettings`: 설정 창 한 줄(위치 메뉴, 배경색 메뉴, 투명도 슬라이더). 번역 키 `FrontierRaids_Icon*`.
- `SpecialistIconDrawer.Draw`: 모든 아이콘이 설정에 따라 위치·배경 원(`MakeCircleTexture`로 만든 원)을 그림.
- 외곽선: `FrontierRaidsSettings.iconOutline`, `iconOutlineColor`, `IconOutline`; `SpecialistIconDrawer.Draw`(`OutlineWidth`); 설정 창 두 번째 줄.
- `RaidEffectTracker.cs`: `GameComponent_RaidEffects`(세이브)가 폰 ID별로 모드가 준 효과(`RaidEffectKind` Hediff·Ability·Gene·Role·Xenotype + defName)를 기록(`Record`, 각 습격 적용 지점과 `InstallDeathAcidifier`에서 호출). `Patches/Patch_WorldPawns_AddPawn.cs`(비공개 `WorldPawns.AddPawn` prefix) → `CleanIfNeeded`: 설정 `keepFledRaiderEffects`(기본 true)가 꺼져 있고 살아 있는 비플레이어·비포로 폰이면 기록된 효과 제거 + 급속 재생 일반 제거(이전 세이브용). `MapComponent_FrontierRaids.FinalizeInit`에서 옵션이 꺼져 있으면 기존 월드 폰도 정리. 설정 키 `FrontierRaids_KeepFledRaiderEffects`/`Desc`(영문·한글).
- `Patches/Patch_LordToil_Siege_Builder.cs`: 비공개 `LordToil_Siege.CanBeBuilder` postfix(인간형·비변이체·`skills` 있음만 true), `SetAsBuilder` prefix(조건 밖이면 `SetAsDefender`로 대체). 모든 공성 로드에 적용(2026-12-21 오류 수정).
