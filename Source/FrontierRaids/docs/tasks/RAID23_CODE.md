# 습격 23 코드 위치: 고통의 기계인간

> 경로는 `Source/FrontierRaids/` 기준. 파일을 추가·이동하면 이 문서를 같이 고칩니다.
> 공통 코드는 [COMMON_CODE.md](COMMON_CODE.md).

## 모드 코드

- `Raids/IncidentWorker_RaidHumanMech.cs`: 발생 조건, 등장 위치(`TryFindSpot`), 외부 세력 선택(`FindFaction`). `HumanMechLoot`(`CrateContents`, `Drops`, `Gear`): 상자와 전리품.
- `MapComponent_HumanMech.cs`
  - `MapComponent_HumanMech`: 단계(`HumanMechPhase`: Dormant/Assault/Overload/Loot) 진행과 저장. `Begin`, `SpawnHunters`, `SetPhase`, `BossLeaves`, `BossKilled`, `TickLoot`, `Withdraw`, `ShouldSeize`, `ReactToHit`(피격 감지), `ThrowEffects`(충격파), `StatusText`.
  - `HumanMechUtility`: 보스 생성(`MakeBoss`), 전용 세력(`GetOrCreateBossFaction`, Def는 `FactionDefs/FrontierRaids_Factions.xml`), `IsBoss`, 상태별 유전자(`ApplyGenes`, `NormalGenes`, `OverloadGenes`), 재생량(`RegenLeft`, `RegenPercent`), `Pulse`, `SkipFlash`.
  - `HumanMechDrawer`: 몸의 빛(`RitualGlowDrawer` 재사용)과 재생량 막대.
  - `HumanMechCrate`, `JobDriver_OpenHumanMechCrate`: 보상 상자와 열기 작업.
- `HumanMechAI.cs`: `LordJob_HumanMech`(보스), `LordJob_HumanMechHunters`(외부 세력), `JobGiver_HumanMech`(기술·순간이동·거리 유지, 피격 반응 `HitReaction`), `JobGiver_SeizeHumanMechCrate`, `JobGiver_HuntHumanMech`, `JobGiver_FollowHumanMech`.
- `Patches/Patch_HumanMech.cs`: 쓰러짐 방지, 기절 면역, 근접전에 묶임 방지, 길찾기 계산 마치기(`Patch_HumanMech_FinishPathJobs`), 가족 후보 제외(`Patch_HumanMech_NoRelations`), 음성 제거, 선택 정보. 모두 보스에게만 적용.
- `Raids/IncidentWorker_RaidGravship.cs`의 `PirateShipCargo`(`Metals`, `BodyParts`, `AddStacks`)를 같이 씀. 고치면 이 습격의 보상도 바뀜.
- `Build/FrontierRaids/1.7/Patches/FrontierRaids_HumanMechIcons.xml`: 고통구체 기술의 아이콘 지정.
- Def(`Build/FrontierRaids/1.7/Defs/`): `ThingDefs/FrontierRaids_HumanMech.xml`(폰 종류, 고통의 핵 상태, 겉옷, 상자), `DutyDefs/FrontierRaids_HumanMechAI.xml`, `IncidentDefs/FrontierRaids_Incidents.xml`.
## 확인한 게임 코드 (2026-12-28, IL 호출 목록과 Def)

- 기술 Def: `Anomaly/Defs/AbilityDefs/Abilities.xml`의 `EntitySkip`(순간이동), `Heatspikes`(12연발, 사거리 24.9), `FleshmelterBolt`(피해 150, 반경 2.49), `AgonyPulse`(대기 15초).
- `Verb_EntitySkip`, `Verb_AbilityShoot`, `CompAbilityEffect_Teleport`(`Apply`, `Valid`), `CompAbilityEffect_GiveHediffPsychic`: 고통구체인지 확인하는 호출이 보이지 않음.
- `JobGiver_NociosphereFight`, `JobGiver_NociosphereSkip`: 고통구체용 AI. 앞의 것은 `CompNociosphere`의 공격 목록을 읽으므로 인간형에는 쓸 수 없음. 뒤의 것은 적과 19.9칸 안의 빈칸을 골라 `Ability.GetJob`으로 순간이동.
- `Pawn_HealthTracker.ShouldBeDeadFromLethalDamageThreshold`: 부상 심각도 합을 `LethalDamageThreshold`와 비교.
- 고통구체 Def: `Races_Entities_Misc.xml`(방어력, `killedLeavings`), `PawnKinds_Entities.xml`.

- `Hediff_RapidRegeneration`: `SetHpCapacity`가 `hpCapacity`와 `hpRemaining`을 정함. `Notify_Regenerated`가 `hpRemaining`을 줄이고 0이 되면 상태가 사라짐(그 뒤에는 정상적으로 죽음).
- `Pawn_HealthTracker.ShouldBeDowned`(비공개), `CheckForStateChange`: 쓰러질 때 `kindDef.forceDeathOnDowned`면 사망.
- `StunHandler.StunFor`: 기절 적용 지점. `parent`가 대상.
- `Ability.CanCast`(대기시간 등), `Ability.GetJob(target, dest)`, `ability.verb.CanHitTarget`.
- `JobGiver_AIFightEnemy.FindAttackTarget`: 대상 고르기 재정의 지점.
- `JobDriver_TakeAndExitMap`(JobDef `Steal`): targetA 물건, targetB 나갈 칸.
- `LifeStageUtility.PlayNearestLifestageSound`: 폰 음성 재생(본문은 읽지 않고 패치 대상이 있는 것만 확인).
- `Core/Defs/ThinkTreeDefs/Humanlike.xml`: `JobGiver_ReactToCloseMeleeThreat`가 무리 임무(DutyDef)보다 먼저 실행됨.
- `PathFinder`: `Map.MapPreTick`의 `PathFinderTick`이 계산을 다른 스레드에 맡기고 다음 틱에 거둠. `ForceCompleteScheduledJobs`로 바로 끝낼 수 있음.
- `PathGridDoorsBlockedJob.Execute`: `pawn.CurJob`, `pawn.jobs.curDriver`를 다른 스레드에서 읽음. `Pawn_JobTracker.StartJob`은 `curJob` 다음에 `curDriver`를 넣고, `CleanupCurrentJob`은 `curDriver`부터 비움.
- `PawnGenerator.GeneratePawnRelations`: 살아 있거나 죽은 모든 인간형 폰 중에서 관계를 고름(`PawnRelationWorker.GenerationChance`). `SpouseRelationUtility.ResolveNameForSpouseOnGeneration`은 배우자 이름이 `NameTriple`이라고 가정함.
- 화염 뿌리기: `Biotech/Defs/AbilityDefs/Abilities.xml`의 `FireBurst`.
- `blocksMentalBreaks`는 HediffDef가 아니라 stage 안에 적음.
## 참고할 모드 코드

- 급속 재생: `Raids/IncidentWorker_RaidUnnaturalRegeneration.cs`
- 단계 진행·저장·세력 무리: `MapComponent_PirateGravship.cs`
- 보상 물품 고르기: `Raids/IncidentWorker_RaidGravship.cs`의 `PirateShipCargo`
- 충격파: `Source/AnimaPilgrims/PilgrimCeremony.cs`의 `FinaleTick`. `FleckDefOf.PsycastAreaEffect`(크기 4~10), `FleckMaker.ThrowLightningGlow`(2~5). 원본의 `SoundDefOf.PsycastPsychicPulse` 소리는 쓰지 않음(사용자 결정). 다른 모드라 참조하지 않고 같은 호출을 FrontierRaids에 따로 씀
- 빛 그리기: `RaidPawnTask_DuplicationRitual.cs`의 `DrawGlow`
