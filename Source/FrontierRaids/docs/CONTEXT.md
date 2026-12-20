# Frontier Raids 작업 요약 (CONTEXT)

> 목적: 새 작업을 시작할 때 이 문서만 먼저 읽고, 필요한 파일만 골라 열기 위한 요약입니다.
> 작성일: 2026-12-20. 이 시점 코드 기준이며, 코드가 바뀌면 이 문서도 갱신하세요.
> 표기: **[확인됨]** = 이 폴더의 파일에서 직접 확인. **[추측]** = RimWorld 1.5/1.6 지식 기반이라 1.7 DLL에서 이름·시그니처를 확인해야 함.

## 1. 모드 기본 정보 [확인됨]

| 항목 | 값 |
|---|---|
| packageId | `mhkim.frontierraids` (Harmony `brrainz.harmony` 선행) |
| 게임 버전 | RimWorld 1.7 전용 (`About.xml` supportedVersions 1.7) |
| 네임스페이스 | `FrontierRaids` |
| 프로젝트 | `Source/FrontierRaids/FrontierRaids.1.7.csproj` (솔루션 `RimworldMod.sln`에 포함) |
| 타깃 | `net10.0`, `LangVersion latest`, `Nullable disable` |
| 출력 경로 | `Build/FrontierRaids/1.7/Assemblies/FrontierRaids.dll` (2026-12-20 Build 폴더로 정리) |

## 2. 폴더 구조 [확인됨]

```
림월드 모드 작업/
├─ RimworldMod.sln                 # BabAndJam, BabAndJam.1.7, FrontierRaids.1.7
├─ docs/AGENT.md, DEVELOPMENT_RULES.md, PROJECT.md   # 공통 규칙
├─ Build/                          # 모드별 배포 폴더 (2026-12-20 정리, Assemblies만 gitignore)
│  ├─ BabAndJam/  About/, 1.6/Assemblies/, 1.7/Assemblies/
│  └─ FrontierRaids/
│     ├─ About/About.xml
│     └─ 1.7/Assemblies/ (빌드 결과), 1.7/Defs/
└─ Source/FrontierRaids/
   ├─ FrontierRaids.1.7.csproj
   ├─ FrontierRaidsMod.cs          # 시작 클래스 + Mod 클래스
   ├─ IntermediateThreatPointsCalculator.cs
   ├─ README.md                    # 구현 상태 / 확인 필요 항목
   └─ docs/
      ├─ TASK.md                   # 습격 목록(색인)
      ├─ CONTEXT.md                # 이 문서
      └─ tasks/COMMON.md, RAID01~11.md  # 공통 규칙 + 습격별 요구사항 원문
```

Def는 `Build/FrontierRaids/1.7/Defs/IncidentDefs/FrontierRaids_Incidents.xml`에 있습니다(2026-12-20). `Languages/`, `Patches/` 폴더는 아직 없습니다.
소스 추가 파일(2026-12-20, 습격 12~14 워커 `IncidentWorker_RaidUnnaturalRegeneration`·`RaidSanguophageFury`·`RaidInnerSpew` 포함): `FrontierRaidsSettings.cs`, `FrontierRaidExtension.cs`, `FrontierRaidUtility.cs`, `IncidentWorker_FrontierRaid.cs`, `MapComponent_FrontierRaids.cs`, `RaidPawnTask_*.cs`, 습격별 워커는 `Raids/` 폴더.

## 3. 기존 클래스 [확인됨]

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
- **`RaidPawnTask_UseArtifact`**: 폰이 맵에 나타나면 아이템 사용 시간만큼 `Wait_Combat` 후, 발밑에 아티팩트를 만들어 `CompUsable.UsedBy(pawn)`로 사용(습격 7, 8).
- **`RaidPawnTask_DeployTurretPack`**: `lastHarmTick`로 피격 감지 → 포탑 캡슐 투사체를 직접 발사하고 배낭 제거(습격 5). AI에게 verb 작업을 시키는 방식은 게임에서 동작하지 않았음.
- **`RaidPawnTask_UseAbility`**: 등장 후 지연 또는 전투 시작 시 `Ability.Activate(자신)`(습격 2, 3). **`RaidPawnTask_DeadlifeDust`**: 3초마다 시체 3구 확인 후 모조먼지 방출(습격 4).
- **`IncidentWorker_RaidSpecialist`** (추상, `Raids/`): 5% 선정, 이념에 역할이 있으면 `Precept_Role.Assign`, 없으면 능력만, 선호색 염색(습격 2, 3). 염색·인원 계산은 `FrontierRaidUtility.DyeApparelFavoriteColor` / `CountByFraction`.
- 습격 9, 10은 `TryExecuteWorker`를 직접 구현(`IncidentWorker_RaidMixedFactions`, `IncidentWorker_RaidTwoFactions`).
- **`IncidentWorker_RaidArtifactUser`** (추상, `Raids/`): 인간형 세력만, `ImmediateAttack` 고정, 폰 1명 제한 플래그, 그 폰에게 `RaidPawnTask_UseArtifact`. 습격 7, 8의 부모.
- **`FrontierRaidUtility`**: `AllRaidDefs`, `RequiredModsActive`, `FireNow`(수동 발생, `StorytellerUtility.DefaultParmsNow` + `forced=true`).
- **`IntermediateThreatPointsCalculator.Calculate(IIncidentTarget)`**: 중간 위협 포인트 = 부 포인트 + 폰 포인트 합계. 1.7 `StorytellerUtility.DefaultThreatPointsNow`의 앞부분을 복제하고, 랜덤·적응도·난이도 위협 비율·이야기꾼 일수 계수는 뺌. `StorytellerUtility`의 private 커브 5개를 `AccessTools.Field` 리플렉션으로 읽음. 포켓맵이면 원래 맵으로 바꿔서 계산. **아직 어디에서도 호출하지 않음.**

설정 창 코드 스타일 참고: `Source/BabAndJam/BabAndJamSettings.cs` (`ModSettings` + `Scribe_Values.Look` + `Mod.Settings` static 필드 패턴).

## 4. 공통 발동 규칙 (tasks/COMMON.md 요약)

- ~~중간 포인트 ≥ 5,000이면 변형 습격이 발생~~ → 2026-12-20 사용자 결정: 5,000점 제약 없음. 중간 포인트 계산은 발동 조건으로 안 씀 [해석].
- "5%" = 습격 폰 숫자의 5% (2026-12-20 결정).
- 각 습격은 게임 습격 종류(`IncidentDef`)로 등록, 이야기꾼이 고름 (2026-12-20 결정).
- 모드 옵션: 습격마다 **수동 발생 버튼**과 **on/off 체크박스**.
- 특정 역할 폰은 **의류를 본인 선호색으로 염색** (습격 1, 2, 3).
- 필요한 DLC가 없으면 그 습격의 on/off 기본값은 off (2026-12-20, COMMON.md). DLC가 여러 개면 모두 있어야 on.

## 5. 습격 14종 (원문: tasks/RAIDnn.md)

| # | 이름 | 상태 | 필요 DLC (2026-12-20 검토, 위키 기준) | 핵심 동작 |
|---|---|---|---|---|
| 1 | 특제 무기 | 구현 대상 | Odyssey(고유 무기). Death acidifier는 1.7 Core라 Royalty 불필요(2026-12-20 Def 확인) | 원거리 무기 폰 5%의 무기를 파괴하고 랜덤 옵션 특제 무기로 교체. Death acidifier 이식, 선호색 염색. 소모성·유틸리티·일회성 로켓 발사기 제외 |
| 2 | 사격 전문가 + 사수 감독 | 구현 대상 (스킬 사용은 어려우면 보류) | Ideology | 5%, 최대 10명. 등장 5초 후 사수 감독 사용. 염색 |
| 3 | 근접 전문가 + 광폭화 | 구현 대상 (스킬 사용은 어려우면 보류) | Ideology | 5%, 최대 10명. 전투 시작 시 광폭화. 염색 |
| 4 | 크립조이너 모조먼지 | 구현 대상 | Anomaly (크립조이너 특성 '망자의 군주') | 5%, 최대 10명. 3초마다 주변 시체 3구 이상 확인 후 사용 |
| 5 | 포탑 배낭 | 구현 대상 | Anomaly (`Apparel_PackTurret`) | 피격 시 포탑 설치, 최대 10명 |
| 6 | 모조생명 등짐/포탄 + 사망 폭발 | **보류** | Anomaly | 각각 최대 10명, 동시 소지 안 함 |
| 7 | 정신 파동기 + 식인동물 습격 | 구현 대상 | 없음(코어) [추측] | 폰 1명이 등장 직후 사용, 이후 일반 공격. 식인동물 습격 1회 동시 발생 |
| 8 | 생체변이 파동기 | 구현 대상 | Anomaly | 폰 1명이 등장 직후 사용, 이후 일반 공격 |
| 9 | 1회성 신규 혼합 세력 | 구현 대상 | 필수 없음. 있는 DLC·모드 세력만 참여(Anomaly 괴물 등) | 플레이어 외 모든 세력+아노말리 괴물 혼합(곤충 제외) |
| 10 | 2세력 교전 | 구현 대상 | 없음(코어) [추측] | 서로 적대인 두 세력의 기본 습격을 포인트 절반씩 2회 발생. 교전은 기본 룰 |
| 11 | 아이템 탈취 | **보류** | 코어, 파괴용 망치가 브리치 도끼면 Ideology일 수 있음 [추측] | 보호막 벨트 + 파괴용 망치. 대기 후 고주스 사용, 침대 파괴, 아이템 탈취 후 도주. 정착민은 공격하지 않음 |
| 12 | 부자연적 재생 | 완료 (2026-12-20) | Anomaly (`RapidRegeneration` 헤디프 [해석]) | 5%, 최대 10명. 급속 재생, 한계량은 원래 게임 규칙(습격 포인트), 재생량이 남으면 죽지 않음. 선호색 염색 |
| 13 | 생귀오파지 분노 | 완료 (2026-12-20) | Biotech (`Impid`, `TribeSavageImpid`, `Sanguophage`) | 일반 습격자 중 5%(최대 20명)만 임프로 바꾸고 생귀오파지 유전자를 함께 줌(한 폰이 둘 다), 나머지는 그대로. 이 폰들만 선호색 염색 |
| 14 | 속에서 우러나오는 분사 | 완료 (2026-12-20) | Biotech (`FireSpew`, `AcidSpray` 유전자) | 10%, 최대 30명. 선정 폰을 반으로 나눠 화염/산성 분사 유전자 하나씩. 능력 사용은 게임 기본 AI. 화염 빨강, 산성 초록 염색 |

### 보류 습격 정리 (2026-12-20 검토, 위키 기준·1.7 코드 미확인)

2026-12-20 사용자 결정: 5, 9, 10번 보류 해제(구현 대상). 6, 11번은 보류 유지.

| # | 보류 이유 | 해제 조건 |
|---|---|---|
| 5 포탑 배낭 | AI가 포탑 배낭(1회용, 사거리 22.9칸)을 스스로 쓰지 않음 | **보류 해제됨.** 피격 시 근처 칸에 강제로 발동하는 코드를 넣으면 됨 |
| 6 모조생명 등짐/포탄 | 포탄은 박격포용이라 폰이 쏠 수 없어 사망 시 모조먼지를 퍼뜨리는 상태이상을 새로 만들어야 함. 되살아난 망자가 어느 편이 되는지 확인 필요 [추측] | **사용자 결정으로 보류 유지** |
| 9 혼합 세력 | 구성·비율 미정. 세력을 매번 새로 만들고 지우면 세이브 문제가 생김 | **보류 해제됨.** 숨은 고정 적대 세력 하나를 재사용(같은 세력·같은 습격 AI라 정착지만 공격). 게임의 세력을 그때그때 읽어와 플레이어 세력만 빼고 전투 편성이 있는 세력은 적대 여부와 상관없이 전부 참여(모드 세력 포함, 원래 세력 관계는 안 바뀜). 곤충 제외. Anomaly 괴물(존재 세력, 변이체 포함은 해석)도 포함하며 Anomaly가 없으면 자연히 빠짐. 참여 세력 수는 2개~전부 중 랜덤(1개 이하면 기본 습격으로 대신), 포인트는 참여 세력끼리 균등 분배하고, 각 세력 폰은 게임 기본 습격 생성 방식으로 만듦(인원 수는 달라도 됨). 검토 필요: 세력 제외 설정. 다른 세력 소속 메카 동작은 게임에서 확인 [추측] |
| 10 2세력 교전 | 두 세력 모두 정착지를 노려서, 서로 우선 공격하게 하려면 전용 AI가 필요 | **보류 해제됨.** 전용 AI 대신 서로 다른 적대 세력의 기본 습격을 현재 포인트 절반씩 2회 발생, 교전은 기본 룰(2026-12-20 사용자 결정). 두 세력은 플레이어와 적대이면서 서로도 적대인 쌍만(기본 적대 습격 제약 때문, 2026-12-20 사용자 결정). 진입은 게임 기본 룰. 검토 필요: 설정에서 비율 조절. 쌍이 없으면 기본 습격 1회(전체 포인트는 해석). |
| 11 아이템 탈취 | 대기→고주스→침대 파괴→탈취→도주 AI를 직접 만들어야 하고, 정착민 반격까지 막아야 함 | **사용자 결정으로 보류 유지** |

## 6. 습격별 필요할 RimWorld 클래스·Def (모두 [추측], 1.7에서 확인 필요)

**공통**
- 습격 폰 확보 지점: `IncidentWorker_Raid.TryGenerateRaidInfo(IncidentParms, out List<Pawn>, bool)` Postfix, 또는 `IncidentWorker_RaidEnemy`. 폰 도착 이후: `PawnsArrivalModeWorker.Arrive`.
- 포인트: `IncidentParms.points`, `StorytellerUtility.DefaultThreatPointsNow`, 기존 `IntermediateThreatPointsCalculator`.
- 수동 발생: `IncidentDef` + `IncidentWorker` 서브클래스, `IncidentWorker.TryExecute(parms)`, `StorytellerUtility.DefaultParmsNow`. 또는 `[DebugAction]`.
- 설정: `ModSettings`, `Mod.DoSettingsWindowContents`, `Listing_Standard.CheckboxLabeled`, `Mod.SettingsCategory`.
- DLC 확인: `ModsConfig.RoyaltyActive / IdeologyActive / BiotechActive / AnomalyActive` (Odyssey는 `ModsConfig.OdysseyActive` [추측]).
- 염색: `pawn.story.favoriteColor` (1.6부터 `ColorDef`일 수 있음), `Apparel.SetColor` 또는 `CompColorable.SetColor`, `pawn.apparel.WornApparel`.
- 지연 실행(5초 = 300틱, 3초 = 180틱): `MapComponent` 또는 `GameComponent`의 `Tick`, `Find.TickManager.TicksGame`, `GenTicks`.

**습격 1**: `pawn.equipment.Primary`, `ThingDef.IsRangedWeapon`, `ThingDef.IsMeleeWeapon`, `pawn.equipment.DestroyEquipment`, `ThingMaker.MakeThing`, `pawn.equipment.AddEquipment`, `CompQuality`, `CompUniqueWeapon` / `WeaponTraitDef` (Odyssey 특제 무기), `CompBiocodable` (생체인증, 현재 취소선이라 사용 안 함), `HediffDef "DeathAcidifier"`, `pawn.health.AddHediff`, `BodyPartRecord`.
**습격 2·3**: `Precept_Role` (`IdeoRole_ShootingSpecialist`, `IdeoRole_MeleeSpecialist`), `Precept_Role.Assign`, `pawn.Ideo`, `AbilityDef "MarksmanCommand"`(사수 감독), `AbilityDef "BerserkTrance"`(광폭화), `pawn.abilities`, `Ability.QueueCastingJob` / `Ability.Activate`.
**습격 4**: 크립조이너 `CreepJoinerFormKindDef` 등, 모조먼지(Shambler dust) 능력의 Def 이름 미확인. 시체 탐색은 `GenRadial.RadialDistinctThingsAround`, `Corpse`.
**습격 7**: `ThingDef "PsychicAnimalPulser"`, `CompUsable` / `CompUseEffect`, `IncidentDefOf.ManhunterPack` (`IncidentWorker_ManhunterPack`).
**습격 8**: `ThingDef "BiomutationPulser"` (Anomaly), 사용 방식은 7번과 같은 `CompUsable` 계열.
**습격 11**: `ThingDef "Apparel_ShieldBelt"`, `"GoJuice"`, `Thing.Ingested` 또는 `JobDefOf.Ingest`, 파괴용 망치 = `MeleeWeapon_BreachAxe`(?), `LordJob`(`LordJob_Steal`, `LordJob_AssaultColony` 계열), `LordToil`, `JobDefOf.AttackMelee`(침대 대상), `Building_Bed`.

## 7. 빌드 방법 [확인됨 + 일부 추측]

```
dotnet build "Source/FrontierRaids/FrontierRaids.1.7.csproj"
```
- 참조 DLL (경로 하드코딩): `C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Assembly-CSharp.dll`, `UnityStubs.dll`, Harmony `...\workshop\content\294100\2009463077\1.7\Assemblies\0Harmony.dll`. 모두 `Private=false`라 출력 폴더에 복사되지 않음.
- 결과: `Build/FrontierRaids/1.7/Assemblies/FrontierRaids.dll`. 빌드 후 csproj의 `CopyToRimWorldMods` 타깃이 `Build/FrontierRaids` 전체를 `RimWorld\Mods\FrontierRaids`로 복사(덮어쓰기, 지우지는 않음, 2026-12-20).
- 게임에 넣는 방법(Mods 폴더 복사/링크)은 문서에 없음 [확인 필요].
- 이 클라우드 환경에는 RimWorld DLL이 없어 빌드할 수 없음. 빌드 확인은 사용자 PC에서 해야 함.

## 8. 미정 항목과 문서 간 불일치

**정해야 할 것**
1. **특제 무기의 정체**: Odyssey의 고유 무기(`CompUniqueWeapon`)인지, 품질·생체인증 무기인지. 대상 `ThingDef` 목록.
2. ~~5%의 의미~~ → 2026-12-20 결정: 습격 폰 숫자의 5% (COMMON.md). 습격 1의 최대 인원 수는 미정.
3. ~~어떤 변형을 언제 고르는지~~ → 2026-12-20 결정: 5,000점 제약 없음. 각 습격을 게임 습격 종류(`IncidentDef`)로 등록해 이야기꾼이 고름.
4. ~~변형 방식~~ → 2026-12-20 결정: 습격마다 새 `IncidentDef` + `IncidentWorker` 추가. 수동 발생 버튼·on/off도 이 Def 기준.
5. **습격 4 모조먼지**: 정확한 능력/아이템 Def. README는 확인 필요 항목으로 두었는데 TASK는 구현 대상.
6. **습격 11 탈취 AI**: 대기 시간, "아이템"의 범위, 도주 조건, 침대를 몇 개 부수는지. "파괴용 망치"가 어떤 무기인지.
7. **습격 2·3 스킬**: 적대 폰에게 이념 역할을 줄 수 있는지 1.7에서 확인. 안 되면 스킬 없이 진행(TASK 허용).
8. ~~습격 12·13·14 확인 필요~~ → 2026-12-20 사용자 결정, 각 RAID 파일 작업 내역 참고.

**불일치**
- **위협 포인트 기준** (2026-12-20 5,000점 제약이 없어져 발동 조건으로는 더 이상 안 씀 [해석]): TASK는 "Visible Raid Points 1.6 버전을 사용해서 진행", README는 "1.7에서 함께 쓰지 말고 자체 계산기 사용". 코드는 README 쪽(자체 계산기).
- **"초기값"**: TASK 공식은 초기값 + 부 + 폰인데, `IntermediateThreatPointsCalculator`에는 초기값 항이 없음 (부 + 폰만).
- **습격 1 문장 순서**: 처리 흐름 3번과 5번이 둘 다 "5% 선정". "이유: …ThingDef 목록…지정되지 않았습니다" 문장이 README 문구가 섞여 들어간 것으로 보임. 생체인증 규칙은 취소선(삭제).
- **오타**: 습격 3 "광속화" → 광폭화, 습격 6 "체크 구지는 3포" → 3초 [추측], 습격 11 "정착민은 공격을 하지 않고" → 습격자가 정착민을 공격하지 않는다는 뜻 [추측].
- **문서 경로**: `docs/AGENT.md`는 `Docs/…`, `Source/{모드}/Docs/TASKS.md`라고 쓰지만 실제는 소문자 `docs/`, 파일명 `TASK.md`.
- **README "확인 필요" 항목 2(사수 감독/광폭화)와 3(모조먼지)**: TASK에서는 구현 대상이라 범위 확인 필요.

## 9. 작업 규칙 요약 (docs/DEVELOPMENT_RULES.md, AGENT.md)

- 기존 구조·스타일 유지, 요청 외 기능 추가 금지.
- Harmony 패치는 대상과 이유를 설명.
- 불확실한 API는 추측하지 않음 (이 문서의 [추측] 항목은 구현 전에 1.7 DLL에서 확인).
- 작업 후 `Source/FrontierRaids/README.md` 갱신, 빌드 오류 확인.
- 권장: 습격 하나당 작업 하나. 읽을 파일은 CONTEXT.md + tasks/COMMON.md + 해당 tasks/RAIDnn.md. 디컴파일 코드는 필요한 클래스만 찾아서 읽기.

## 10. 진행 기록 규칙 (2026-12-20 사용자 확정)

내역을 한 파일에 쌓지 않고 나눠서 적습니다. 그래야 매번 읽는 양이 늘지 않습니다.

1. **TASK.md 목록표**: 습격별 상태를 한 단어로만 적습니다. `대기`, `진행 중`, `완료`, `보류` 중 하나.
2. **tasks/RAIDnn.md 맨 아래 "작업 내역"**: 그 습격에서 구현한 것, 정한 결정, 남은 일을 짧게 적습니다. 다시 작업할 때 그 파일만 읽으면 되도록.
3. **README.md**: 플레이어 입장에서 바뀐 기능만 적습니다 (DEVELOPMENT_RULES 8번).
4. 모드 전체에 걸친 구조·클래스 변경은 이 CONTEXT.md에 반영합니다.
