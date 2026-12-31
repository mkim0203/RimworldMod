# 습격 23 코드 위치: 고통의 기계인간

> 경로는 `Source/FrontierRaids/` 기준. 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

| 파일 | 클래스 | 주요 메서드 / 역할 |
|---|---|---|
| `Raids/IncidentWorker_RaidHumanMech.cs` | `IncidentWorker_RaidHumanMech` | 발생 조건, `TryFindSpot`(등장 위치), `FindFaction`(외부 세력) |
| 〃 | `HumanMechLoot` | `CrateContents`, `Drops`, `Gear` |
| `MapComponent_HumanMech.cs` | `MapComponent_HumanMech` | 단계(`HumanMechPhase`: Dormant/Assault/Overload/Loot)와 저장. `Begin`, `SpawnHunters`, `SetPhase`, `BossLeaves`, `BossKilled`, `TickLoot`, `Withdraw`, `ShouldSeize`, `ReactToHit`, `ThrowEffects`(충격파), `StatusText` |
| 〃 | `HumanMechUtility` | `MakeBoss`, `GetOrCreateBossFaction`, `IsBoss`, `ApplyGenes`(`NormalGenes`, `OverloadGenes`), `RegenLeft`/`RegenPercent`, `Pulse`, `SkipFlash` |
| 〃 | `HumanMechDrawer`, `HumanMechCrate`, `JobDriver_OpenHumanMechCrate` | 몸의 빛(`RitualGlowDrawer`)과 재생량 막대 / 상자와 열기 |
| `HumanMechAI.cs` | `LordJob_HumanMech`, `LordJob_HumanMechHunters` | 보스 무리, 외부 세력 무리 |
| 〃 | `JobGiver_HumanMech` | 기술·순간이동·거리 유지, `HitReaction` |
| 〃 | `JobGiver_SeizeHumanMechCrate`, `JobGiver_HuntHumanMech`, `JobGiver_FollowHumanMech` | 외부 세력 행동 |
| `Patches/Patch_HumanMech.cs` | 보스 전용 패치 | 쓰러짐 방지, 기절 면역, 근접전에 묶임 방지, `Patch_HumanMech_FinishPathJobs`, `Patch_HumanMech_NoRelations`, 음성 제거, 선택 정보 |

- Def(`Build/FrontierRaids/1.7/`): `Defs/ThingDefs/FrontierRaids_HumanMech.xml`, `Defs/DutyDefs/FrontierRaids_HumanMechAI.xml`, 세력 `FrontierRaids_Tormented`, `Patches/FrontierRaids_HumanMechIcons.xml`(아이콘이 없는 기술 3개에 지정).
- `PirateShipCargo`(습격 21)의 `Metals`, `BodyParts`, `AddStacks`를 같이 씀. 고치면 이 습격의 보상도 바뀜.
- 충격파 원본: `Source/AnimaPilgrims/PilgrimCeremony.cs`의 `FinaleTick`. 다른 모드라 참조하지 않고 같은 호출을 따로 씀.

## 주의 (패치와 설정이 필요한 이유)

- 존재 세력은 인간형 폰을 받지 않아 전용 숨은 세력을 씀.
- `JobGiver_ReactToCloseMeleeThreat`가 무리 임무보다 먼저 실행되어 근접전에서 기술을 쓰지 않음 → 보스는 건너뜀.
- 길찾기는 다른 스레드에서 계산하며 `pawn.CurJob`과 `curDriver`를 읽음(`PathGridDoorsBlockedJob.Execute`). 작업을 바꾸는 중에 읽히면 NullReferenceException → 보스가 작업을 바꾸기 전에 `PathFinder.ForceCompleteScheduledJobs`. 원인 폰이 보스라는 것은 추정.
- 보스가 다른 폰의 배우자로 뽑히면 이름 형식(`NameTriple` 가정)이 달라 외부 세력이 오지 못함 → 가족 후보에서 뺌(죽은 보스 포함).
- 상자는 닫힌 그림 하나로 고정(무작위 그림에 열린 모양이 섞여 있음). 장갑·투구는 `smeltable`을 꺼야 로딩 오류가 없음.

## 확인한 게임 동작

- 기술: `EntitySkip`(순간이동), `Heatspikes`(12연발, 사거리 24.9), `FleshmelterBolt`(피해 150, 반경 2.49), `AgonyPulse`(대기 15초), `FireBurst`(Biotech). 고통구체인지 확인하는 호출은 보이지 않음.
- `JobGiver_NociosphereFight`는 `CompNociosphere`를 읽어 인간형에 쓸 수 없음. `JobGiver_NociosphereSkip`은 적과 19.9칸 안의 빈칸으로 순간이동.
- `Hediff_RapidRegeneration`: `SetHpCapacity`가 한계량을 정하고, `hpRemaining`이 0이 되면 사라져 그 뒤에는 정상적으로 죽음.
- `Pawn_HealthTracker.CheckForStateChange`: `kindDef.forceDeathOnDowned`면 쓰러질 때 사망. `ShouldBeDowned`는 비공개.
- `Pawn_HealthTracker.ShouldBeDeadFromLethalDamageThreshold`: 부상 심각도 합을 `LethalDamageThreshold`와 비교.
- `StunHandler.StunFor`(기절 적용, 대상은 `parent`), `JobGiver_AIFightEnemy.FindAttackTarget`(대상 고르기), `Ability.CanCast`/`GetJob`/`verb.CanHitTarget`.
- `Steal` 작업(`JobDriver_TakeAndExitMap`): targetA 물건, targetB 나갈 칸.
- 폰 음성: `LifeStageUtility.PlayNearestLifestageSound`. `blocksMentalBreaks`는 HediffDef가 아니라 stage 안에 적음.
- 고통구체 Def: `Races_Entities_Misc.xml`, `PawnKinds_Entities.xml`.
