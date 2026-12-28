using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using Verse.Sound;

namespace FrontierRaids
{
    public enum HumanMechPhase
    {
        None,
        Dormant,  // 잠든 상태
        Assault,  // 공격 2시간
        Overload, // 과부하 1시간(멈춤, 방어력 절반)
        Loot      // 보스가 죽고 상자를 두고 다투는 중
    }

    // 습격 23: 고통의 기계인간 1명의 진행 상태(저장됨).
    public class MapComponent_HumanMech : MapComponent
    {
        public const float ActivityRadius = 40f; // 등장 위치에서 이 거리 안에서만 이동·공격
        private const int StayTicks = GenDate.TicksPerDay;
        private const int HuntersArriveTicks = GenDate.TicksPerHour * 3;
        private const int ForcedWakeTicks = GenDate.TicksPerHour * 5; // 아무도 깨우지 않으면 스스로 깨어남
        private const int AssaultTicks = GenDate.TicksPerHour * 2;
        private const int OverloadTicks = GenDate.TicksPerHour;
        private const float WakeRadius = 9.9f;
        private const int HitReactionWindow = 180; // 기술을 쓰던 중에 맞으면 그 기술이 끝난 뒤 이 시간 안에 반응
        private const float DormantSeverity = 0.1f;
        private const float OverloadSeverity = 1f;

        private HumanMechPhase phase;
        private Pawn boss;
        private Faction hunterFaction;
        private float points;
        private IntVec3 anchor;
        private int startTick;
        private int phaseStartTick;
        private bool huntersCame;
        private int lastReactionTick; // 저장하지 않음
        private List<Pawn> hunters = new List<Pawn>();
        private HumanMechCrate crate;

        public MapComponent_HumanMech(Map map) : base(map)
        {
        }

        private static int Now => Find.TickManager.TicksGame;

        public bool Active => phase != HumanMechPhase.None;
        public HumanMechPhase Phase => phase;
        public IntVec3 Anchor => anchor;
        public HumanMechCrate Crate => phase == HumanMechPhase.Loot && crate != null && !crate.Destroyed ? crate : null;
        public Pawn Boss => phase != HumanMechPhase.Loot && boss != null && boss.Spawned && !boss.Dead ? boss : null;

        // ── 등장 ─────────────────────────────────────────────

        public bool Begin(IntVec3 spot, Faction faction, float raidPoints)
        {
            Clear();
            boss = HumanMechUtility.MakeBoss(raidPoints, map, faction);
            if (boss == null)
            {
                return false;
            }

            anchor = spot;
            hunterFaction = faction;
            points = raidPoints;
            startTick = Now;
            phase = HumanMechPhase.Dormant;
            phaseStartTick = Now;
            GenSpawn.Spawn(boss, spot, map);
            LordMaker.MakeNewLord(boss.Faction, new LordJob_HumanMech(spot), map, new List<Pawn> { boss });
            HumanMechUtility.SkipFlash(boss.DrawPos, spot, map);
            Find.LetterStack.ReceiveLetter("FrontierRaids_HumanMechLabel".Translate(), "FrontierRaids_HumanMechText".Translate(),
                LetterDefOf.ThreatBig, new LookTargets(boss));
            Find.TickManager.slower.SignalForceNormalSpeedShort();
            return true;
        }

        private void SpawnHunters()
        {
            huntersCame = true;
            if (hunterFaction == null || hunterFaction.defeated || !hunterFaction.HostileTo(Faction.OfPlayer)
                || !RCellFinder.TryFindRandomPawnEntryCell(out IntVec3 entry, map, CellFinder.EdgeRoadChance_Hostile))
            {
                return;
            }

            IncidentParms parms = new IncidentParms
            {
                target = map,
                faction = hunterFaction,
                points = Mathf.Max(points, hunterFaction.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat) * 1.05f),
                raidStrategy = RaidStrategyDefOf.ImmediateAttack,
                raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn
            };
            PawnGroupMakerParms groupParms = IncidentParmsUtility.GetDefaultPawnGroupMakerParms(PawnGroupKindDefOf.Combat, parms);
            groupParms.generateFightersOnly = true;
            hunters = PawnGroupMakerUtility.GeneratePawns(groupParms).ToList();
            foreach (Pawn pawn in hunters)
            {
                GenSpawn.Spawn(pawn, CellFinder.RandomClosewalkCellNear(entry, map, 8), map);
            }

            if (hunters.Count == 0)
            {
                return;
            }

            LordMaker.MakeNewLord(hunterFaction, new LordJob_HumanMechHunters(anchor), map, hunters);
            Find.LetterStack.ReceiveLetter("FrontierRaids_HumanMechHuntersLabel".Translate(hunterFaction.Name),
                "FrontierRaids_HumanMechHuntersText".Translate(hunterFaction.Name), LetterDefOf.ThreatBig, new LookTargets(hunters), hunterFaction);
        }

        // ── 진행 ─────────────────────────────────────────────

        public override void MapComponentTick()
        {
            switch (phase)
            {
                case HumanMechPhase.None:
                    return;
                case HumanMechPhase.Loot:
                    if (Now % 60 == 0)
                    {
                        TickLoot();
                    }

                    return;
            }

            if (boss != null && boss.Dead)
            {
                BossKilled();
                return;
            }

            if (boss == null || !boss.Spawned || boss.Map != map)
            {
                // 다른 모드 등으로 보스가 맵에서 사라진 경우.
                Withdraw();
                return;
            }

            if (Now - startTick >= StayTicks)
            {
                BossLeaves();
                return;
            }

            ThrowEffects();
            if (phase == HumanMechPhase.Assault && Now % 5 == 0)
            {
                ReactToHit();
            }

            if (Now % 15 != 0)
            {
                return;
            }

            if (!huntersCame && Now - startTick >= HuntersArriveTicks)
            {
                SpawnHunters();
            }

            int inPhase = Now - phaseStartTick;
            if (phase == HumanMechPhase.Dormant && ShouldWake())
            {
                SetPhase(HumanMechPhase.Assault);
                Messages.Message("FrontierRaids_HumanMechAwake".Translate(), boss, MessageTypeDefOf.ThreatBig);
                Find.TickManager.slower.SignalForceNormalSpeedShort();
            }
            else if (phase == HumanMechPhase.Assault && inPhase >= AssaultTicks)
            {
                SetPhase(HumanMechPhase.Overload);
                Messages.Message("FrontierRaids_HumanMechOverload".Translate(), boss, MessageTypeDefOf.PositiveEvent);
            }
            else if (phase == HumanMechPhase.Overload && inPhase >= OverloadTicks)
            {
                SetPhase(HumanMechPhase.Assault);
                Messages.Message("FrontierRaids_HumanMechOverloadEnd".Translate(), boss, MessageTypeDefOf.ThreatSmall);
            }
        }

        // 마지막 반응 뒤에 맞았으면 하던 이동·대기를 멈추고 바로 반응합니다. 기술 시전은 끊지 않습니다.
        private void ReactToHit()
        {
            int hitTick = boss.mindState.lastHarmTick;
            if (hitTick <= lastReactionTick || Now - hitTick > HitReactionWindow || boss.CurJob?.ability != null)
            {
                return;
            }

            Job job = JobGiver_HumanMech.HitReaction(boss, anchor);
            if (job != null)
            {
                lastReactionTick = Now;
                boss.jobs.StartJob(job, JobCondition.InterruptForced);
            }
        }

        private bool ShouldWake()
        {
            if (Now - startTick >= ForcedWakeTicks || boss.mindState.lastHarmTick >= startTick)
            {
                return true;
            }

            return hunters.Any(h => CanAct(h) && h.Position.InHorDistOf(boss.Position, WakeRadius));
        }

        private void SetPhase(HumanMechPhase next)
        {
            phase = next;
            phaseStartTick = Now;
            Hediff core = HumanMechUtility.CoreOf(boss);
            if (core != null)
            {
                core.Severity = next == HumanMechPhase.Overload ? OverloadSeverity : DormantSeverity;
            }

            HumanMechUtility.ApplyGenes(boss, next == HumanMechPhase.Overload);
            boss.pather?.StopDead();
            boss.jobs?.EndCurrentJob(JobCondition.InterruptForced);
        }

        private bool CanAct(Pawn p)
        {
            return p != null && !p.Dead && p.Spawned && p.Map == map && !p.Downed && p.Faction == hunterFaction && !p.IsPrisoner;
        }

        // ── 보스가 떠나거나 죽음 ─────────────────────────────

        private void BossLeaves()
        {
            IntVec3 at = boss.Position;
            HumanMechUtility.SkipFlash(boss.DrawPos, at, map);
            Pawn leaving = boss;
            boss = null;
            leaving.Destroy(DestroyMode.Vanish);
            Find.LetterStack.ReceiveLetter("FrontierRaids_HumanMechLeftLabel".Translate(), "FrontierRaids_HumanMechLeftText".Translate(),
                LetterDefOf.NeutralEvent, new LookTargets(at, map));
            Withdraw();
        }

        private void BossKilled()
        {
            Corpse corpse = boss.Corpse;
            IntVec3 at = corpse != null && corpse.MapHeld == map ? corpse.PositionHeld : boss.PositionHeld;
            if (!at.IsValid || !at.InBounds(map))
            {
                at = anchor;
            }

            boss = null;
            if (corpse != null && !corpse.Destroyed)
            {
                corpse.Destroy(DestroyMode.Vanish);
            }

            HumanMechUtility.Pulse(at.ToVector3Shifted(), map, 10f, 6f);
            foreach (Thing thing in HumanMechLoot.Drops())
            {
                GenPlace.TryPlaceThing(thing, at, map, ThingPlaceMode.Near);
            }

            crate = (HumanMechCrate)ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("FrontierRaids_HumanMechCrate"));
            crate.Fill(HumanMechLoot.CrateContents(HumanMechUtility.RegenCapacity(points)));
            GenPlace.TryPlaceThing(crate, at, map, ThingPlaceMode.Near);

            bool contested = hunters.Any(CanAct);
            Find.LetterStack.ReceiveLetter("FrontierRaids_HumanMechKilledLabel".Translate(),
                contested ? "FrontierRaids_HumanMechKilledContestedText".Translate(hunterFaction.Name) : "FrontierRaids_HumanMechKilledText".Translate(),
                contested ? LetterDefOf.ThreatSmall : LetterDefOf.PositiveEvent, new LookTargets(crate));
            if (!contested)
            {
                Clear();
                return;
            }

            phase = HumanMechPhase.Loot;
            phaseStartTick = Now;
            foreach (Pawn hunter in hunters.Where(CanAct).ToList())
            {
                hunter.mindState.enemyTarget = null;
                hunter.jobs?.EndCurrentJob(JobCondition.InterruptForced);
            }
        }

        private void TickLoot()
        {
            if (crate == null || crate.Destroyed)
            {
                Withdraw(); // 정착민이 열었거나 부서짐
                return;
            }

            if (crate.MapHeld != map)
            {
                Messages.Message("FrontierRaids_HumanMechCrateStolen".Translate(hunterFaction.Name), MessageTypeDefOf.NegativeEvent);
                Withdraw();
                return;
            }

            if (!hunters.Any(CanAct))
            {
                Messages.Message("FrontierRaids_HumanMechCrateSafe".Translate(), crate, MessageTypeDefOf.PositiveEvent);
                Clear();
            }
        }

        // 남은 외부 세력은 걸어서 떠나고 습격이 끝납니다.
        private void Withdraw()
        {
            List<Pawn> leaving = hunters.Where(CanAct).ToList();
            foreach (Pawn pawn in leaving)
            {
                pawn.GetLord()?.Notify_PawnLost(pawn, PawnLostCondition.ForcedToJoinOtherLord, null);
            }

            if (leaving.Count > 0)
            {
                LordMaker.MakeNewLord(hunterFaction, new LordJob_ExitMapBest(LocomotionUrgency.Jog, true, true), map, leaving);
                foreach (Pawn pawn in leaving)
                {
                    pawn.mindState.enemyTarget = null;
                    pawn.jobs?.EndCurrentJob(JobCondition.InterruptForced);
                }
            }

            Clear();
        }

        // 상자를 주울 사람: 갈 수 있는 외부 세력 중 상자에 가장 가까운 한 명.
        public bool ShouldSeize(Pawn pawn)
        {
            HumanMechCrate target = Crate;
            if (target == null || !target.Spawned || !CanCarry(pawn, target))
            {
                return false;
            }

            int distance = pawn.Position.DistanceToSquared(target.Position);
            return !hunters.Any(h => h != pawn && CanAct(h) && h.Position.DistanceToSquared(target.Position) < distance && CanCarry(h, target));
        }

        private static bool CanCarry(Pawn pawn, Thing target)
        {
            return pawn.RaceProps.Humanlike && pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)
                && !pawn.InMentalState && pawn.CanReserveAndReach(target, PathEndMode.ClosestTouch, Danger.Deadly);
        }

        // ── 효과 ─────────────────────────────────────────────

        // 충격파: 영혼나무 순례자 5단계에서 장로가 마지막 기도를 할 때와 같은 효과(소리는 사용자 결정으로 뺌). 피해는 없습니다.
        private void ThrowEffects()
        {
            bool assault = phase == HumanMechPhase.Assault;
            if ((Now - phaseStartTick) % (assault ? 120 : 300) == 0)
            {
                HumanMechUtility.Pulse(boss.DrawPos, map, assault ? 8f : 4f, assault ? 4f : 2f);
            }

            if (phase == HumanMechPhase.Overload && Now % 40 == 0)
            {
                FleckMaker.ThrowSmoke(boss.DrawPos, map, 1f);
                FleckMaker.ThrowMicroSparks(boss.DrawPos, map);
            }
        }

        public override void MapComponentUpdate()
        {
            Pawn shown = Boss;
            if (shown == null || Find.CurrentMap != map || shown.Position.Fogged(map))
            {
                return;
            }

            HumanMechDrawer.Draw(shown, phase, HumanMechUtility.RegenPercent(shown));
        }

        public string StatusText()
        {
            string state;
            switch (phase)
            {
                case HumanMechPhase.Dormant:
                    state = "FrontierRaids_HumanMechInspectDormant".Translate();
                    break;
                case HumanMechPhase.Overload:
                    state = "FrontierRaids_HumanMechInspectOverload".Translate((phaseStartTick + OverloadTicks - Now).ToStringTicksToPeriod());
                    break;
                default:
                    state = "FrontierRaids_HumanMechInspectAssault".Translate((phaseStartTick + AssaultTicks - Now).ToStringTicksToPeriod());
                    break;
            }

            return state
                + "\n" + "FrontierRaids_HumanMechInspectRegen".Translate(Mathf.CeilToInt(HumanMechUtility.RegenLeft(boss)))
                + "\n" + "FrontierRaids_HumanMechInspectLeft".Translate(Mathf.Max(0, startTick + StayTicks - Now).ToStringTicksToPeriod());
        }

        // ── 저장 ─────────────────────────────────────────────

        private void Clear()
        {
            phase = HumanMechPhase.None;
            boss = null;
            hunterFaction = null;
            huntersCame = false;
            lastReactionTick = 0;
            hunters = new List<Pawn>();
            crate = null;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref phase, "humanMechPhase", HumanMechPhase.None);
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                if (phase == HumanMechPhase.None)
                {
                    return;
                }

                hunters.RemoveAll(h => h == null || h.Destroyed || h.Map != map);
            }

            Scribe_References.Look(ref boss, "humanMechBoss");
            Scribe_References.Look(ref hunterFaction, "humanMechHunterFaction");
            Scribe_References.Look(ref crate, "humanMechCrate");
            Scribe_Collections.Look(ref hunters, "humanMechHunters", LookMode.Reference);
            Scribe_Values.Look(ref points, "humanMechPoints");
            Scribe_Values.Look(ref anchor, "humanMechAnchor");
            Scribe_Values.Look(ref startTick, "humanMechStartTick");
            Scribe_Values.Look(ref phaseStartTick, "humanMechPhaseStartTick");
            Scribe_Values.Look(ref huntersCame, "humanMechHuntersCame");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                hunters = hunters ?? new List<Pawn>();
                hunters.RemoveAll(h => h == null);
                if (phase != HumanMechPhase.None && (!ModsConfig.AnomalyActive || !ModsConfig.BiotechActive))
                {
                    Clear();
                }
            }
        }
    }

    public static class HumanMechUtility
    {
        private const string BossKindDefName = "FrontierRaids_HumanMech";
        private const string BossFactionDefName = "FrontierRaids_Tormented";
        private const string CoreDefName = "FrontierRaids_TormentCore";
        private const string RegenDefName = "RapidRegeneration";
        public static readonly string[] AttackAbilities = { "Heatspikes", "FleshmelterBolt", "AgonyPulse" };
        public const string SkipAbility = "EntitySkip";
        public const string FireAbility = "FireBurst";

        // 단계에 따라 바뀌는 유전자(2026-12-28 사용자 요청). 앞의 3개와 Delicate가 사용자 지정, 나머지는 어울리게 추가한 것.
        // 끔찍한 적성 5개는 신진대사를 맞추는 용도: 앞의 4개가 -8, 적성이 +10이라 합계 +2로 허기가 빨라지지 않음.
        private static readonly string[] NormalGenes =
        {
            "Robust", "Unstoppable", "MeleeDamage_Strong", "FireResistant",
            "AptitudeTerrible_Construction", "AptitudeTerrible_Mining", "AptitudeTerrible_Cooking",
            "AptitudeTerrible_Plants", "AptitudeTerrible_Animals"
        };
        private static readonly string[] OverloadGenes = { "Delicate", "FireWeakness", "MeleeDamage_Weak" };

        // 체력(급속 재생 한계량) = 습격 포인트의 절반, 3,000~10,000(2026-12-28 사용자 결정: 포인트 1만이면 5,000).
        private const float RegenPerPoint = 0.5f;
        private const float MinRegen = 3000f;
        private const float MaxRegen = 10000f;

        public static float RegenCapacity(float points)
        {
            return Mathf.Clamp(points * RegenPerPoint, MinRegen, MaxRegen);
        }

        private static readonly AccessTools.FieldRef<Hediff_RapidRegeneration, float> HpRemaining =
            AccessTools.FieldRefAccess<Hediff_RapidRegeneration, float>("hpRemaining");

        private static readonly AccessTools.FieldRef<Hediff_RapidRegeneration, float> HpCapacity =
            AccessTools.FieldRefAccess<Hediff_RapidRegeneration, float>("hpCapacity");

        private static PawnKindDef bossKind;

        public static PawnKindDef BossKind => bossKind ?? (bossKind = DefDatabase<PawnKindDef>.GetNamedSilentFail(BossKindDefName));

        public static bool IsBoss(Pawn pawn)
        {
            return pawn?.kindDef != null && pawn.kindDef == BossKind;
        }

        // 실체 세력은 인간형을 받지 않아(2026-12-28 게임 테스트 오류) 전용 숨은 세력을 게임에 하나만 만들어 재사용합니다.
        private static Faction GetOrCreateBossFaction()
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(BossFactionDefName);
            if (def == null)
            {
                return null;
            }

            Faction faction = Find.FactionManager.FirstFactionOfDef(def);
            if (faction == null)
            {
                faction = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(def, default, true));
                Find.FactionManager.Add(faction);
            }

            return faction;
        }

        private static void MakeHostile(Faction faction, Faction other)
        {
            if (other != null && other != faction && !faction.HostileTo(other))
            {
                faction.SetRelation(new FactionRelation(other, FactionRelationKind.Hostile) { baseGoodwill = -100 });
            }
        }

        public static Pawn MakeBoss(float points, Map map, Faction hunters)
        {
            Faction faction = GetOrCreateBossFaction();
            if (faction == null)
            {
                return null;
            }

            MakeHostile(faction, Faction.OfPlayer);
            MakeHostile(faction, hunters);
            Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(BossKind, faction, PawnGenerationContext.NonPlayer,
                tile: map.Tile, forceGenerateNewPawn: true, canGeneratePawnRelations: false, mustBeCapableOfViolence: true,
                forceNoIdeo: true, forcedXenotype: XenotypeDefOf.Baseliner,
                developmentalStages: DevelopmentalStage.Adult));
            if (pawn == null)
            {
                return null;
            }

            pawn.Name = new NameSingle("FrontierRaids_HumanMechName".Translate());
            pawn.equipment?.DestroyAllEquipment();
            pawn.inventory?.DestroyAll();
            foreach (string name in AttackAbilities.Concat(new[] { SkipAbility, FireAbility }))
            {
                AbilityDef ability = DefDatabase<AbilityDef>.GetNamedSilentFail(name);
                if (ability != null && pawn.abilities.GetAbility(ability) == null)
                {
                    pawn.abilities.GainAbility(ability);
                }
            }

            ApplyGenes(pawn, false);
            pawn.health.AddHediff(DefDatabase<HediffDef>.GetNamed(CoreDefName));
            if (pawn.health.AddHediff(DefDatabase<HediffDef>.GetNamed(RegenDefName)) is Hediff_RapidRegeneration regen)
            {
                regen.SetHpCapacity(RegenCapacity(points));
            }

            return pawn;
        }

        // 두 묶음은 서로 충돌하는 유전자라 반대쪽을 먼저 뺍니다.
        public static void ApplyGenes(Pawn pawn, bool overload)
        {
            if (pawn?.genes == null)
            {
                return;
            }

            foreach (string name in overload ? NormalGenes : OverloadGenes)
            {
                Gene gene = pawn.genes.GenesListForReading.FirstOrDefault(g => g.def.defName == name);
                if (gene != null)
                {
                    pawn.genes.RemoveGene(gene);
                }
            }

            if (!overload)
            {
                // 연약함 유전자는 같은 이름의 특성을 붙이므로, 남아 있으면 지웁니다.
                Trait delicate = pawn.story?.traits?.allTraits.FirstOrDefault(t => t.def.defName == "Delicate");
                if (delicate != null)
                {
                    pawn.story.traits.RemoveTrait(delicate);
                }
            }

            foreach (string name in overload ? OverloadGenes : NormalGenes)
            {
                GeneDef def = DefDatabase<GeneDef>.GetNamedSilentFail(name);
                if (def != null && !pawn.genes.GenesListForReading.Any(g => g.def == def))
                {
                    pawn.genes.AddGene(def, true);
                }
            }
        }

        public static Hediff CoreOf(Pawn pawn)
        {
            return pawn?.health?.hediffSet?.hediffs.FirstOrDefault(h => h.def.defName == CoreDefName);
        }

        private static Hediff_RapidRegeneration RegenOf(Pawn pawn)
        {
            return pawn?.health?.hediffSet?.hediffs.OfType<Hediff_RapidRegeneration>().FirstOrDefault();
        }

        public static float RegenLeft(Pawn pawn)
        {
            Hediff_RapidRegeneration regen = RegenOf(pawn);
            return regen == null ? 0f : Mathf.Max(0f, HpRemaining(regen));
        }

        public static float RegenPercent(Pawn pawn)
        {
            Hediff_RapidRegeneration regen = RegenOf(pawn);
            return regen == null || HpCapacity(regen) <= 0f ? 0f : Mathf.Clamp01(HpRemaining(regen) / HpCapacity(regen));
        }

        public static void Pulse(Vector3 at, Map map, float size, float glow)
        {
            FleckMaker.Static(at, map, FleckDefOf.PsycastAreaEffect, size);
            FleckMaker.ThrowLightningGlow(at, map, glow);
        }

        public static void SkipFlash(Vector3 at, IntVec3 cell, Map map)
        {
            FleckMaker.Static(at, map, FleckDefOf.PsycastSkipFlashEntry, 3f);
            Pulse(at, map, 10f, 6f);
            SoundDefOf.Psycast_Skip_Entry.PlayOneShot(new TargetInfo(cell, map));
        }
    }

    // 보스 몸의 빛과 머리 위 재생량 막대.
    [StaticConstructorOnStartup]
    public static class HumanMechDrawer
    {
        private static readonly Color AssaultColor = new Color(0.75f, 0.3f, 1f);
        private static readonly Color OverloadColor = new Color(1f, 0.45f, 0.1f);
        private static readonly Material BarFilled = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.75f, 0.2f, 0.35f));
        private static readonly Material BarEmpty = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.12f, 0.12f, 0.12f));

        public static void Draw(Pawn boss, HumanMechPhase phase, float regenPercent)
        {
            float wave = 0.5f + 0.5f * Mathf.Sin(Find.TickManager.TicksGame * (phase == HumanMechPhase.Overload ? 0.25f : 0.06f));
            switch (phase)
            {
                case HumanMechPhase.Assault:
                    RitualGlowDrawer.Draw(boss.DrawPos, 5f + wave, AssaultColor, 0.45f + 0.25f * wave);
                    break;
                case HumanMechPhase.Overload:
                    RitualGlowDrawer.Draw(boss.DrawPos, 3.5f, OverloadColor, 0.2f + 0.35f * wave);
                    break;
                default:
                    RitualGlowDrawer.Draw(boss.DrawPos, 3.5f, AssaultColor, 0.2f + 0.1f * wave);
                    break;
            }

            Vector3 center = boss.DrawPos + new Vector3(0f, 0f, -0.75f);
            center.y = AltitudeLayer.MetaOverlays.AltitudeFor();
            GenDraw.DrawFillableBar(new GenDraw.FillableBarRequest
            {
                center = center,
                size = new Vector2(1.1f, 0.12f),
                fillPercent = regenPercent,
                filledMat = BarFilled,
                unfilledMat = BarEmpty,
                margin = 0.05f,
                rotation = Rot4.North
            });
        }
    }

    // 보상 상자. 정착민이 우클릭으로 열면 내용물이 나옵니다. 외부 세력은 상자째 들고 갑니다.
    public class HumanMechCrate : ThingWithComps, IThingHolder
    {
        private ThingOwner<Thing> contents;

        public HumanMechCrate()
        {
            contents = new ThingOwner<Thing>(this);
        }

        public void Fill(List<Thing> things)
        {
            foreach (Thing thing in things)
            {
                contents.TryAdd(thing);
            }
        }

        public ThingOwner GetDirectlyHeldThings()
        {
            return contents;
        }

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, contents);
        }

        public void Open()
        {
            contents.TryDropAll(Position, Map, ThingPlaceMode.Near);
            Destroy(DestroyMode.Vanish);
        }

        // 부서져도 내용물은 남습니다.
        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            if (Spawned && mode == DestroyMode.KillFinalize)
            {
                contents.TryDropAll(Position, Map, ThingPlaceMode.Near);
            }

            contents.ClearAndDestroyContents();
            base.Destroy(mode);
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption option in base.GetFloatMenuOptions(selPawn))
            {
                yield return option;
            }

            string label = "FrontierRaids_HumanMechOpenCrate".Translate();
            if (!selPawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)
                || !selPawn.CanReach(this, PathEndMode.Touch, Danger.Deadly))
            {
                yield return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);
                yield break;
            }

            yield return FloatMenuUtility.DecoratePrioritizedTask(new FloatMenuOption(label, () =>
            {
                this.SetForbidden(false, false);
                selPawn.jobs.TryTakeOrderedJob(
                    JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("FrontierRaids_OpenHumanMechCrate"), this), JobTag.Misc);
            }), selPawn, this);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref contents, "contents", this);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && contents == null)
            {
                contents = new ThingOwner<Thing>(this);
            }
        }
    }

    public class JobDriver_OpenHumanMechCrate : JobDriver
    {
        private const int OpenTicks = 300;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.WaitWith(TargetIndex.A, OpenTicks, true);
            Toil open = ToilMaker.MakeToil("OpenHumanMechCrate");
            open.defaultCompleteMode = ToilCompleteMode.Instant;
            open.initAction = () => (job.targetA.Thing as HumanMechCrate)?.Open();
            yield return open;
        }
    }
}
