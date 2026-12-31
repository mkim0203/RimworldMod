using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace FrontierRaids
{
    // 습격 27 (2026-12-31 사용자 요청, docs/tasks/RAID27.md): 기분좋은 림들.
    //   맥주병이나 통나무를 든 습격자가 걸어 들어와, 그 자리에서 각자 맥주 2~3병을 마시고 2시간 뒤 모두 돌격합니다.
    //   마시는 중이나 기다리는 중에 공격받으면 바로 돌격합니다. 남는 맥주는 소지품에 있어 쓰러뜨리면 얻을 수 있습니다.
    //   전원에게 버프 FrontierRaids_BeerCourage(더 튼튼하고 느리고 근접 공격이 강함)를 줍니다. 종족과 유전자는 건드리지 않습니다.
    public class IncidentWorker_RaidHappyRims : IncidentWorker_FrontierRaid
    {
        private static readonly IntRange DrinkCount = new IntRange(2, 3);
        private static readonly IntRange SpareCount = new IntRange(1, 2);

        private readonly List<Pawn> arrived = new List<Pawn>();
        private readonly List<Thing> drinks = new List<Thing>();

        private static ThingDef BeerDef => DefDatabase<ThingDef>.GetNamed("Beer");

        protected override bool CanFireNowSub(IncidentParms parms)
        {
            return base.CanFireNowSub(parms) && !InVacuum(parms.target as Map);
        }

        // 걸어서 들어와 마시는 습격이라 궤도·소행성에서는 발생하지 않음(습격 22와 같은 방식).
        private static bool InVacuum(Map map)
        {
            return map != null && map.Biome.inVacuum;
        }

        public override string ManualFailReason(Map map)
        {
            return InVacuum(map) ? "FrontierRaids_HappyRimsFailVacuum".Translate().ToString() : null;
        }

        public override bool FactionCanBeGroupSource(Faction f, IncidentParms parms, bool desperate)
        {
            return base.FactionCanBeGroupSource(f, parms, desperate) && f.def.humanlikeFaction;
        }

        public override void ResolveRaidStrategy(IncidentParms parms, PawnGroupKindDef groupKind)
        {
            parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack; // 도착 뒤 아래에서 술자리 무리로 바꿉니다.
        }

        public override bool TryResolveRaidArriveMode(IncidentParms parms)
        {
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
            return true;
        }

        public override void ResolveRaidArriveMode(IncidentParms parms)
        {
            parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
        }

        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            if (InVacuum(parms.target as Map))
            {
                return false; // 수동 발생도 막음
            }

            arrived.Clear();
            drinks.Clear();
            try
            {
                if (!base.TryExecuteWorker(parms))
                {
                    return false;
                }

                StartDrinkingLord(parms, (Map)parms.target);
                return true;
            }
            finally
            {
                arrived.Clear();
                drinks.Clear();
            }
        }

        // 무리(로드)는 이 다음에 만들어지므로 여기서는 장비와 버프만 주고 폰을 기억합니다.
        protected override void ApplyRaidEffect(IncidentParms parms, Map map, List<Pawn> pawns)
        {
            arrived.AddRange(pawns);

            // 맥주병과 통나무를 번갈아 주어 반반이 되게 합니다. 홀수면 남는 1명은 랜덤.
            bool beerWeapon = Rand.Bool;
            foreach (Pawn pawn in pawns.Where(p => !p.Dead && p.RaceProps.Humanlike).InRandomOrder().ToList())
            {
                GiveWeapon(pawn, beerWeapon ? BeerDef : ThingDefOf.WoodLog);
                beerWeapon = !beerWeapon;
                GiveBeer(pawn, DrinkCount.RandomInRange, drinks);
                GiveBeer(pawn, SpareCount.RandomInRange, null);
                pawn.health.GetOrAddHediff(DefDatabase<HediffDef>.GetNamed(Hediff_BeerCourage.DefName));
            }
        }

        private static void GiveWeapon(Pawn pawn, ThingDef def)
        {
            if (pawn.equipment == null)
            {
                return;
            }

            pawn.equipment.DestroyAllEquipment();
            if (ThingMaker.MakeThing(def) is ThingWithComps weapon)
            {
                pawn.equipment.AddEquipment(weapon);
            }
        }

        // 한 병씩 따로 넣어(합치지 않음) 마실 병과 남길 병을 구분합니다.
        private static void GiveBeer(Pawn pawn, int count, List<Thing> record)
        {
            for (int i = 0; i < count && pawn.inventory != null; i++)
            {
                Thing beer = ThingMaker.MakeThing(BeerDef);
                if (pawn.inventory.innerContainer.TryAdd(beer, false))
                {
                    record?.Add(beer);
                }
            }
        }

        // "즉시 공격" 문장은 이 습격과 맞지 않아 뺍니다.
        protected override string GetLetterText(IncidentParms parms, List<Pawn> pawns)
        {
            string text = base.GetLetterText(parms, pawns);
            string strategyText = parms.raidStrategy?.arrivalTextEnemy;
            return strategyText.NullOrEmpty() ? text : text.Replace("\n\n" + strategyText, "");
        }

        private void StartDrinkingLord(IncidentParms parms, Map map)
        {
            List<Pawn> pawns = arrived.Where(p => p != null && p.Spawned && !p.Dead).ToList();
            if (pawns.Count == 0)
            {
                return;
            }

            // 방금 만들어진 돌격 무리를 해산합니다.
            foreach (Pawn pawn in pawns)
            {
                Lord old = pawn.GetLord();
                old?.RemovePawn(pawn);
                if (old != null && old.ownedPawns.Count == 0 && map.lordManager.lords.Contains(old))
                {
                    map.lordManager.RemoveLord(old);
                }
            }

            Lord lord = LordMaker.MakeNewLord(parms.faction, new LordJob_HappyRims(pawns[0].Position, drinks.ToList()), map, pawns);
            LordToil_DuplicatorRitual.EndOldJobs(lord);
        }
    }

    // 술기운 버프(2027-01-01 사용자: 유전자 대신 버프로 주어 정착민이 유전자를 얻지 못하고 종족도 그대로 오게 함).
    // 효과 수치는 HediffDefs/FrontierRaids_HappyRims.xml. 쓰러짐·수감·노예·영입, 퇴각, 취기와 숙취가 모두 끝남 중 하나면 사라집니다.
    // 맵을 떠날 때는 Patch_WorldPawns_AddPawn이 지웁니다. 제거 조건은 습격 24 Hediff_DevouringFrenzy와 같은 방식.
    public class Hediff_BeerCourage : HediffWithComps
    {
        public const string DefName = "FrontierRaids_BeerCourage";
        private const int CheckInterval = 60;

        private bool drank;
        private bool finished;

        public override bool ShouldRemove => base.ShouldRemove || finished || pawn.Downed || pawn.IsPrisoner || pawn.IsSlave
            || pawn.Faction == Faction.OfPlayer;

        public override void TickInterval(int delta)
        {
            base.TickInterval(delta);
            if (finished || !pawn.IsHashIntervalTick(CheckInterval, delta))
            {
                return;
            }

            // 아직 마시지 않았으면 술이 깬 것으로 보지 않습니다.
            bool drunkOrHungover = HasHediff("AlcoholHigh") || HasHediff("Hangover");
            drank |= drunkOrHungover;
            finished = (drank && !drunkOrHungover) || IsRetreating();
        }

        private bool HasHediff(string name)
        {
            HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(name);
            return hediffDef != null && pawn.health.hediffSet.HasHediff(hediffDef);
        }

        private bool IsRetreating()
        {
            LordToil toil = pawn.GetLord()?.CurLordToil;
            return pawn.MentalStateDef == MentalStateDefOf.PanicFlee || toil is LordToil_PanicFlee || toil is LordToil_ExitMap;
        }

        // 죽으면 표시만 해 둡니다. 되살아나면 바로 사라집니다.
        public override void Notify_PawnDied(DamageInfo? dinfo, Hediff culprit = null)
        {
            base.Notify_PawnDied(dinfo, culprit);
            finished = true;
        }

        public static void RemoveFrom(Pawn pawn)
        {
            HediffDef hediffDef = DefDatabase<HediffDef>.GetNamedSilentFail(DefName);
            Hediff hediff = hediffDef == null || pawn == null || pawn.Dead ? null : pawn.health?.hediffSet?.GetFirstHediffOfDef(hediffDef);
            if (hediff != null)
            {
                pawn.health.RemoveHediff(hediff);
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref drank, "drank");
            Scribe_Values.Look(ref finished, "finished");
        }
    }

    // 마시기 → 2시간 대기 → 돌격. 공격받으면 바로 돌격.
    public class LordJob_HappyRims : LordJob
    {
        public const string ReadyMemo = "FrontierRaids_HappyRimsReady";
        private const int WaitTicks = GenDate.TicksPerHour * 2;
        private const int MaxDrinkTicks = GenDate.TicksPerHour * 3; // 못 마시는 폰이 있어도 이 뒤에는 대기를 시작

        public IntVec3 spot;
        private List<Thing> drinks = new List<Thing>(); // 마실 맥주만(남길 맥주는 없음)
        private int startTick = -1;
        private int finishedTick = -1;

        public LordJob_HappyRims()
        {
        }

        public LordJob_HappyRims(IntVec3 spot, List<Thing> drinks)
        {
            this.spot = spot;
            this.drinks = drinks;
        }

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil_HappyRimsDrink drink = new LordToil_HappyRimsDrink();
            graph.AddToil(drink);
            graph.StartingToil = drink;
            // 두 번째 값: 돌격 중 바닥의 더 좋은 무기를 줍지 않음.
            LordToil_AssaultColony assault = new LordToil_AssaultColony(false, false);
            graph.AddToil(assault);

            Transition toAssault = new Transition(drink, assault);
            toAssault.AddTrigger(new Trigger_HappyRimsAttacked());
            toAssault.AddTrigger(new Trigger_Memo(ReadyMemo));
            toAssault.AddPreAction(new TransitionAction_Custom(() => Messages.Message("FrontierRaids_HappyRimsAssault".Translate(),
                new LookTargets(lord.ownedPawns), MessageTypeDefOf.ThreatBig)));
            toAssault.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(toAssault);
            return graph;
        }

        public Thing NextDrink(Pawn pawn)
        {
            return pawn.inventory == null ? null : drinks.FirstOrDefault(d => d != null && !d.Destroyed && pawn.inventory.Contains(d));
        }

        private bool StillDrinking(Pawn pawn)
        {
            return !pawn.Downed && (NextDrink(pawn) != null
                || (pawn.CurJobDef == JobDefOf.Ingest && drinks.Contains(pawn.CurJob.targetA.Thing)));
        }

        public void CheckProgress()
        {
            int now = Find.TickManager.TicksGame;
            if (startTick < 0)
            {
                startTick = now;
            }

            if (finishedTick < 0 && (now - startTick >= MaxDrinkTicks || !lord.ownedPawns.Any(StillDrinking)))
            {
                finishedTick = now;
            }

            if (finishedTick >= 0 && now - finishedTick >= WaitTicks)
            {
                lord.ReceiveMemo(ReadyMemo);
            }
        }

        public override void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                drinks.RemoveAll(d => d == null || d.Destroyed); // 마신 맥주는 저장하지 않음
            }

            Scribe_Values.Look(ref spot, "spot");
            Scribe_Values.Look(ref startTick, "startTick", -1);
            Scribe_Values.Look(ref finishedTick, "finishedTick", -1);
            Scribe_Collections.Look(ref drinks, "drinks", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                drinks = drinks ?? new List<Thing>();
                drinks.RemoveAll(d => d == null);
            }
        }
    }

    public class LordToil_HappyRimsDrink : LordToil
    {
        private const float WanderRadius = 8f;

        private LordJob_HappyRims Job => (LordJob_HappyRims)lord.LordJob;

        public override IntVec3 FlagLoc => Job.spot;

        public override void LordToilTick()
        {
            base.LordToilTick();
            if (Find.TickManager.TicksGame % 60 == 0)
            {
                LordToil_DuplicatorRitual.EndOldJobs(lord);
                Job.CheckProgress();
            }
        }

        public override void UpdateAllDuties()
        {
            DutyDef duty = DefDatabase<DutyDef>.GetNamed("FrontierRaids_DrinkBeer");
            foreach (Pawn pawn in lord.ownedPawns)
            {
                if (pawn?.mindState != null)
                {
                    pawn.mindState.duty = new PawnDuty(duty, Job.spot, WanderRadius);
                }
            }
        }
    }

    // 소지품의 마실 맥주를 한 병씩 마십니다.
    public class JobGiver_DrinkRaidBeer : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            Thing beer = (pawn.GetLord()?.LordJob as LordJob_HappyRims)?.NextDrink(pawn);
            if (beer == null)
            {
                return null;
            }

            Job job = JobMaker.MakeJob(JobDefOf.Ingest, beer);
            job.count = 1;
            job.ingestTotalCount = true;
            return job;
        }
    }

    // 다른 편에게 공격받았을 때. 취해서 서로 싸우거나 술 때문에 쓰러진 것은 세지 않습니다.
    public class Trigger_HappyRimsAttacked : Trigger
    {
        public override bool ActivateOn(Lord lord, TriggerSignal signal)
        {
            if (signal.type == TriggerSignalType.PawnArrestAttempted)
            {
                return true;
            }

            if (!Trigger_PawnHarmed.SignalIsHarm(signal))
            {
                return false;
            }

            Thing instigator = signal.dinfo.Instigator;
            return instigator == null ? signal.type == TriggerSignalType.PawnDamaged : instigator.Faction != lord.faction;
        }
    }
}
