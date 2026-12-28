using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace AnimaPilgrims
{
    // 죽은 순례자를 영혼나무 근처에 묻고, 다음 방문 때 나무 기도를 시작하기 전에 그 무덤에서 한 번 기도합니다.
    public class PilgrimGraves : IExposable
    {
        private const float NearestToTree = 8.9f;  // 영혼잔디와 나무 기도 자리를 피합니다.
        private const float FarthestFromTree = 15.9f;
        private const float BestDistance = 10f;
        private const int PrayTicks = GenDate.TicksPerHour + 1000; // 1시간 + 집에서 걸어오는 시간
        private const int WaitTimeout = GenDate.TicksPerDay;       // 이만큼 지나도 못 하면 나무 기도를 시작합니다.
        private const int MaxDiggers = 2;

        private LordJob_AnimaPilgrims camp;
        private bool done;          // 이번 방문의 무덤 기도를 마쳤거나 할 필요가 없음
        private bool told;
        private int prayTick = -1;  // 무덤 기도를 시작한 때

        // 60틱마다 다시 찾습니다. 저장하지 않습니다.
        private List<Corpse> unburied = new List<Corpse>();
        private List<Building_Grave> graves = new List<Building_Grave>();
        private bool pending;
        private readonly HashSet<Corpse> refused = new HashSet<Corpse>(); // 무덤이 받아 주지 않은 시신

        private Map Map => camp.Map;
        private static int Now => Find.TickManager.TicksGame;

        // 무덤 기도가 남아 있어 나무 기도를 미루는 중.
        public bool Pending => pending;
        public bool Praying => !done && prayTick >= 0 && Now < prayTick + PrayTicks && camp.Phase == PilgrimPhase.Worship;
        // 떠나기 전에 묻을 동료가 남았는지.
        public bool BurialLeft => unburied.Count > 0 || Diggers.Any();
        private IEnumerable<Pawn> Diggers => camp.People.Where(p => p.CurJobDef == PilgrimDefOf.AnimaPilgrims_Bury);

        public void Bind(LordJob_AnimaPilgrims job)
        {
            camp = job;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref done, "done");
            Scribe_Values.Look(ref told, "told");
            Scribe_Values.Look(ref prayTick, "prayTick", -1);
        }

        private static bool IsPilgrim(Corpse corpse)
        {
            Pawn pawn = corpse?.InnerPawn;
            return pawn != null && pawn.RaceProps.Humanlike && pawn.Faction?.def == PilgrimDefOf.AnimaPilgrims_Faction;
        }

        // 이번 방문 전에 죽은 사람.
        private bool Old(Corpse corpse)
        {
            return corpse.timeOfDeath < camp.ArriveTick;
        }

        // 묻을 시신과 기도할 무덤을 다시 찾습니다. phaseStart: 지금 단계가 시작된 때.
        public void Update(int phaseStart)
        {
            List<Pawn> able = camp.People.Where(p => !p.Downed && camp.CanDo(p, WorkTypeDefOf.Hauling)).ToList();
            unburied = Map.listerThings.ThingsInGroup(ThingRequestGroup.Corpse).OfType<Corpse>()
                .Where(c => IsPilgrim(c) && !refused.Contains(c) && !c.Position.Fogged(Map) && c.GetSlotGroup() == null // 정착지 저장 구역의 것은 건드리지 않습니다.
                    && able.Any(p => p.CanReach(c, PathEndMode.Touch, Danger.Some))).ToList();
            if (unburied.Count > 0 && !able.Any(p => GraveCell(p).IsValid))
            {
                unburied.Clear(); // 묻을 땅이 없음
            }

            UpdatePrayer(phaseStart);
        }

        private void UpdatePrayer(int phaseStart)
        {
            if (done)
            {
                pending = false;
                return;
            }

            // 정착민이 만들어 준 무덤도 포함합니다. 파헤쳐져 빈 무덤은 빠집니다.
            graves = Map.listerThings.ThingsInGroup(ThingRequestGroup.Grave).OfType<Building_Grave>()
                .Where(g => IsPilgrim(g.Corpse) && Old(g.Corpse) && camp.People.Any(p => p.CanReach(g, PathEndMode.Touch, Danger.Some)))
                .OrderBy(g => g.Corpse.timeOfDeath).ToList();
            bool burying = unburied.Any(Old) || Diggers.Any();
            bool worship = camp.Phase == PilgrimPhase.Worship;
            if ((graves.Count == 0 && !burying) || camp.Phase > PilgrimPhase.Worship || (worship && prayTick < 0 && Now - phaseStart > WaitTimeout))
            {
                done = true;
                pending = false;
                return;
            }

            pending = true;
            if (!worship)
            {
                return;
            }

            bool calm = !camp.Alarm && !camp.Burning;
            if (prayTick >= 0)
            {
                if (!calm)
                {
                    prayTick = -1; // 끊겼으면 조용해진 뒤 다시 모입니다.
                }
                else if (Now >= prayTick + PrayTicks)
                {
                    done = true;
                    pending = false;
                }

                return;
            }

            int hour = GenLocalDate.HourOfDay(Map);
            if (graves.Count > 0 && !burying && calm && hour >= 6 && hour < 20)
            {
                Gather();
            }
        }

        private void Gather()
        {
            prayTick = Now;
            if (!told)
            {
                told = true;
                Messages.Message("AnimaPilgrims_GravePrayer".Translate(), new LookTargets(graves), MessageTypeDefOf.NeutralEvent);
            }

            foreach (Pawn pawn in camp.People.ToList())
            {
                JobDef current = pawn.CurJobDef;
                if (!pawn.Downed && current != null && current != JobDefOf.LayDown && current != JobDefOf.Ingest
                    && current != PilgrimDefOf.AnimaPilgrims_Care && current != PilgrimDefOf.AnimaPilgrims_Rescue && current != PilgrimDefOf.AnimaPilgrims_Hunt)
                {
                    LordJob_AnimaPilgrims.StopJob(pawn);
                }
            }
        }

        // ---- 기도 ----

        // 장로는 첫 무덤, 나머지는 무덤마다 고르게 나눠 섭니다.
        public Job PrayJob(Pawn pawn)
        {
            if (!Praying || camp.Alarm || prayTick + PrayTicks - Now < 250)
            {
                return null;
            }

            List<Building_Grave> open = graves.Where(g => g.Spawned && g.HasCorpse).ToList();
            Pawn elder = PilgrimStory.Current?.Elder;
            int turn = camp.People.OrderByDescending(p => p == elder).ToList().IndexOf(pawn);
            for (int i = 0; i < open.Count; i++)
            {
                Building_Grave grave = open[(turn + i) % open.Count];
                IntVec3 spot = GenRadial.RadialCellsAround(grave.Position, 4.9f, false)
                    .Where(c => c.InBounds(Map) && c.Standable(Map) && !c.GetThingList(Map).Any(t => t is Building)
                        && GenSight.LineOfSight(c, grave.Position, Map) && pawn.CanReserveAndReach(c, PathEndMode.OnCell, Danger.Some))
                    .DefaultIfEmpty(IntVec3.Invalid).First();
                if (spot.IsValid)
                {
                    return JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_GravePray, spot, grave);
                }
            }

            return null;
        }

        // ---- 매장 ----

        public Job BuryJob(Pawn pawn)
        {
            if (unburied.Count == 0 || camp.Alarm || camp.Burning || !camp.CanDo(pawn, WorkTypeDefOf.Hauling))
            {
                return null;
            }

            // 다친 동료의 치료가 먼저입니다. 떠날 때는 기다리지 않습니다.
            if (camp.Phase == PilgrimPhase.Worship && camp.Comrades().Any(p => p.RaceProps.Humanlike && p.health.HasHediffsNeedingTend()))
            {
                return null;
            }

            // 지난 방문에 남겨진 시신은 기도 전에 묻어야 하므로 더 여럿이 나섭니다.
            int limit = pending ? Mathf.Max(MaxDiggers, camp.People.Count() / 3) : MaxDiggers;
            if (Diggers.Count(p => p != pawn) >= limit)
            {
                return null;
            }

            Corpse corpse = unburied.Where(c => c.Spawned && !refused.Contains(c)).OrderByDescending(Old)
                .ThenBy(c => c.Position.DistanceToSquared(pawn.Position)).FirstOrDefault(c => pawn.CanReserveAndReach(c, PathEndMode.Touch, Danger.Some));
            IntVec3 cell = corpse == null ? IntVec3.Invalid : GraveCell(pawn);
            if (!cell.IsValid)
            {
                return null;
            }

            Job job = JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Bury, corpse, cell);
            job.count = 1;
            return job;
        }

        private static CellRect RectAt(IntVec3 cell)
        {
            return GenAdj.OccupiedRect(cell, Rot4.South, ThingDefOf.Grave.size);
        }

        // 파 두고 아직 비어 있는 주인 없는 무덤.
        public Building_Grave EmptyGraveAt(IntVec3 cell)
        {
            return cell.GetThingList(Map).OfType<Building_Grave>().FirstOrDefault(g => g.Position == cell && g.def == ThingDefOf.Grave && g.Faction == null && !g.HasCorpse);
        }

        // 무덤 자리: 파다 만 무덤 → 이미 있는 순례자 무덤 옆 → 나무에서 10칸쯤 떨어진 곳.
        private IntVec3 GraveCell(Pawn pawn)
        {
            IntVec3 tree = camp.TreeAlive ? camp.tree.Position : Map.GetComponent<MapComponent_PilgrimHouse>()?.tree ?? IntVec3.Invalid;
            if (!tree.IsValid)
            {
                return IntVec3.Invalid;
            }

            List<IntVec3> around = GenRadial.RadialCellsAround(tree, FarthestFromTree, true).Where(c => c.InBounds(Map)).ToList();
            List<IntVec3> taken = Diggers.Where(p => p != pawn).Select(p => p.CurJob.targetB.Cell).ToList();
            IntVec3 dug = around.Where(c => !taken.Contains(c) && EmptyGraveAt(c) != null && pawn.CanReserveAndReach(c, PathEndMode.Touch, Danger.Some))
                .DefaultIfEmpty(IntVec3.Invalid).First();
            if (dug.IsValid)
            {
                return dug;
            }

            HashSet<IntVec3> row = new HashSet<IntVec3>(taken);
            row.UnionWith(Map.listerThings.ThingsInGroup(ThingRequestGroup.Grave).OfType<Building_Grave>()
                .Where(g => g.Faction == null || IsPilgrim(g.Corpse)).Select(g => g.Position));
            return around.Where(c => c.DistanceTo(tree) > NearestToTree)
                .OrderByDescending(c => row.Contains(c + new IntVec3(2, 0, 0)) || row.Contains(c + new IntVec3(-2, 0, 0)))
                .ThenBy(c => Mathf.Abs(c.DistanceTo(tree) - BestDistance))
                .Where(c => CanDig(c, tree) && !taken.Any(t => RectAt(t).ExpandedBy(1).Overlaps(RectAt(c)))
                    && pawn.CanReserveAndReach(c, PathEndMode.Touch, Danger.Some))
                .DefaultIfEmpty(IntVec3.Invalid).First();
        }

        // 팔 수 있는 빈 땅인지. 건물·물건·나무·영혼잔디와 정착지의 구역은 피하고, 다른 무덤과 한 칸 띄웁니다.
        private bool CanDig(IntVec3 cell, IntVec3 tree)
        {
            CellRect rect = RectAt(cell);
            return rect.Cells.All(c => c.InBounds(Map) && !c.Fogged(Map) && c.Standable(Map) && c.DistanceTo(tree) > NearestToTree
                    && ThingDefOf.Grave.terrainAffordanceNeeded is TerrainAffordanceDef needed && c.GetAffordances(Map).Contains(needed)
                    && Map.zoneManager.ZoneAt(c) == null
                    && !c.GetThingList(Map).Any(t => t is Building || t is Blueprint || t is Frame || t.def.category == ThingCategory.Item
                        || (t is Plant p && (p.def.plant.IsTree || p.sown || p.def == ThingDefOf.Plant_GrassAnima))))
                && !rect.ExpandedBy(1).Cells.Any(c => c.InBounds(Map) && c.GetThingList(Map).Any(t => t is Building_Grave));
        }

        // 구덩이를 다 팠을 때. 그사이 자리가 막혔으면 false.
        public bool Dig(IntVec3 cell)
        {
            if (EmptyGraveAt(cell) != null)
            {
                return true;
            }

            IntVec3 tree = camp.TreeAlive ? camp.tree.Position : Map.GetComponent<MapComponent_PilgrimHouse>()?.tree ?? IntVec3.Invalid;
            if (!CanDig(cell, tree))
            {
                return false;
            }

            foreach (IntVec3 c in RectAt(cell))
            {
                c.GetPlant(Map)?.Destroy();
            }

            // 주인 없는 무덤이라 정착민이 다른 시신을 넣지 않습니다.
            GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Grave), cell, Map, Rot4.South, WipeMode.VanishOrMoveAside);
            return true;
        }

        public void Bury(Corpse corpse, IntVec3 cell)
        {
            Building_Grave grave = EmptyGraveAt(cell);
            if (corpse != null && grave != null && !grave.TryAcceptThing(corpse, false))
            {
                refused.Add(corpse); // 같은 시신을 끝없이 다시 나르지 않게 합니다.
            }

            unburied.Remove(corpse);
        }
    }

    // A = 순례자의 시신, B = 무덤 자리. 구덩이를 파고 시신을 옮겨 묻습니다.
    public class JobDriver_PilgrimBury : JobDriver_Pilgrim
    {
        private const int DigTicks = 1200;
        private const int CoverTicks = 500;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed) && pawn.Reserve(TargetB, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            this.FailOnDestroyedOrNull(TargetIndex.A);
            Toil goToCorpse = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch).FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Jump.JumpIf(goToCorpse, () => Camp.Graves.EmptyGraveAt(TargetB.Cell) != null);
            yield return Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.Touch);
            yield return Work(DigTicks, TargetIndex.B).WithEffect(() => EffecterDefOf.ConstructDirt, TargetIndex.B);
            yield return Toils_General.Do(() =>
            {
                if (!Camp.Graves.Dig(TargetB.Cell))
                {
                    EndJobWith(JobCondition.Incompletable);
                }
            });
            yield return goToCorpse;
            yield return Toils_Haul.StartCarryThing(TargetIndex.A);
            yield return Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.Touch);
            yield return Work(CoverTicks, TargetIndex.B).WithEffect(() => EffecterDefOf.ConstructDirt, TargetIndex.B);
            yield return Toils_General.Do(() => Camp.Graves.Bury(pawn.carryTracker.CarriedThing as Corpse, TargetB.Cell));
        }
    }
}
