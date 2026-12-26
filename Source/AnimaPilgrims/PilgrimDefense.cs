using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace AnimaPilgrims
{
    // 순례자에게만 주는 가호(받는 피해 감소 등). 정착민으로 합류하는 등 세력이 바뀌면 사라집니다.
    public class Hediff_AnimaBlessing : HediffWithComps
    {
        public override bool ShouldRemove => base.ShouldRemove || pawn.Faction?.def != PilgrimDefOf.AnimaPilgrims_Faction;
    }

    public static class PilgrimGear
    {
        private const int MinCombatSkill = 10;

        // 전투 기술 최소치, 무기 품질 '좋음' 이상, 가호, 약초.
        public static void Prepare(Pawn pawn)
        {
            pawn.skills?.GetSkill(SkillDefOf.Shooting).EnsureMinLevelWithMargin(MinCombatSkill);
            pawn.skills?.GetSkill(SkillDefOf.Melee).EnsureMinLevelWithMargin(MinCombatSkill);
            pawn.skills?.GetSkill(SkillDefOf.Medicine).EnsureMinLevelWithMargin(5);

            CompQuality quality = pawn.equipment?.Primary?.TryGetComp<CompQuality>();
            if (quality != null && quality.Quality < QualityCategory.Good)
            {
                quality.SetQuality(QualityCategory.Good, ArtGenerationContext.Outsider);
            }

            Thing herbs = ThingMaker.MakeThing(ThingDefOf.MedicineHerbal);
            herbs.stackCount = 3;
            pawn.inventory.innerContainer.TryAdd(herbs);
            Bless(pawn);
        }

        public static void Bless(Pawn pawn)
        {
            pawn.health.AddHediff(PilgrimDefOf.AnimaPilgrims_Blessing);
        }
    }

    // 가장 먼저: 동료를 문 동물을 함께 공격하고, 적이 가까이 오면 하던 일을 멈추고 집 앞에 모입니다.
    // 누군가 적과 맞서면 모두 그 사람 곁으로 달려가 함께 싸웁니다.
    public class JobGiver_PilgrimRally : ThinkNode_JobGiver
    {
        private const float HelpRadius = 40f;
        public const float EngageRadius = 30f;
        private const float SupportRadius = 8f;
        private const float GatherRadius = 10f;

        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_AnimaPilgrims camp = PilgrimUtility.JobOf(pawn);
            if (camp == null)
            {
                return null;
            }

            Pawn beast = camp.Beast;
            if (beast != null && !pawn.WorkTagIsDisabled(WorkTags.Violent) && beast.Position.InHorDistOf(pawn.Position, HelpRadius)
                && pawn.CanReach(beast, PathEndMode.Touch, Danger.Deadly))
            {
                return JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Hunt, beast);
            }

            // 적이 이미 가까우면 다음 순서(JobGiver_AIDefendPoint)가 싸우게 합니다.
            if (!camp.Alarm || camp.EnemyNear(pawn.Position, EngageRadius))
            {
                return null;
            }

            Pawn front = pawn.WorkTagIsDisabled(WorkTags.Violent) ? null : camp.Front;
            if (front == null && camp.OnRoad)
            {
                return null; // 길에서는 싸우지 못하는 사람도 혼자 집으로 가지 않습니다.
            }

            IntVec3 goal = front?.Position ?? camp.Yard;
            if (pawn.Position.InHorDistOf(goal, front == null ? GatherRadius : SupportRadius))
            {
                return null;
            }

            IntVec3 spot = CellFinder.RandomClosewalkCellNear(goal, pawn.Map, 6);
            if (!pawn.CanReach(spot, PathEndMode.OnCell, Danger.Deadly))
            {
                return null;
            }

            Job job = JobMaker.MakeJob(JobDefOf.Goto, spot);
            job.locomotionUrgency = LocomotionUrgency.Sprint;
            job.expiryInterval = front == null ? 240 : 120; // 싸우는 동료가 움직이면 따라가게 자주 다시 고릅니다.
            job.checkOverrideOnExpire = true;
            return job;
        }
    }

    // 집과 영혼나무 근처의 불을 끕니다. 불 하나에 한 명씩 맡습니다.
    public class JobGiver_PilgrimFirefight : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_AnimaPilgrims camp = PilgrimUtility.JobOf(pawn);
            if (camp == null || !camp.Burning || pawn.WorkTagIsDisabled(WorkTags.Firefighting))
            {
                return null;
            }

            Thing fire = GenClosest.ClosestThingReachable(pawn.Position, pawn.Map, ThingRequest.ForDef(ThingDefOf.Fire), PathEndMode.Touch,
                TraverseParms.For(pawn), 100f, t => camp.NearCamp(t.Position) && Usable(pawn, (Fire)t));
            return fire == null ? null : JobMaker.MakeJob(JobDefOf.BeatFire, fire);
        }

        // 몸에 붙은 불은 본인이 끄므로(게임 기본 행동) 다른 동료의 것만 돕고, 적의 것은 두고 봅니다.
        private static bool Usable(Pawn pawn, Fire fire)
        {
            if (fire.parent is Pawn burning && (burning == pawn || burning.HostileTo(pawn)))
            {
                return false;
            }

            return pawn.CanReserve(fire);
        }
    }

    // 다친 동료를 치료하고, 쓰러진 동료를 침낭으로 옮기고 먹입니다.
    // 행동 순서에 두 번 들어갑니다: 순례자 치료는 식사·잠보다 먼저, 동물 치료(animals)는 그 뒤.
    public class JobGiver_PilgrimCare : ThinkNode_JobGiver
    {
        private const float CareRadius = 100f;
        public bool animals;

        public override ThinkNode DeepCopy(bool resolve = true)
        {
            JobGiver_PilgrimCare copy = (JobGiver_PilgrimCare)base.DeepCopy(resolve);
            copy.animals = animals;
            return copy;
        }

        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_AnimaPilgrims camp = PilgrimUtility.JobOf(pawn);
            if (camp == null)
            {
                return null;
            }

            foreach (Pawn patient in camp.Comrades().Where(p => p.RaceProps.Animal == animals).OrderByDescending(p => p.health.hediffSet.BleedRateTotal).ToList())
            {
                bool tend = patient.health.HasHediffsNeedingTend();
                if (!tend && !patient.Downed)
                {
                    continue;
                }

                // 자기 치료는 도와줄 동료가 없을 때만.
                if (patient == pawn && camp.People.Any(p => p != pawn && !p.Downed))
                {
                    continue;
                }

                if ((!patient.Position.InHorDistOf(camp.Center, CareRadius) && !patient.Position.InHorDistOf(pawn.Position, CareRadius))
                    || (camp.Alarm && !patient.Position.InHorDistOf(pawn.Position, 15f))
                    || (patient != pawn && !pawn.CanReserveAndReach(patient, PathEndMode.Touch, Danger.Some)))
                {
                    continue;
                }

                if (tend || (Hungry(patient) && FoodFor(pawn, patient) != null))
                {
                    return JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Care, patient);
                }

                if (patient != pawn && patient.RaceProps.Humanlike && !patient.InBed())
                {
                    Building_Bed bed = RestUtility.FindBedFor(patient, pawn, false);
                    if (bed != null && pawn.CanReserveAndReach(bed, PathEndMode.Touch, Danger.Some))
                    {
                        Job job = JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Rescue, patient, bed);
                        job.count = 1;
                        return job;
                    }
                }
            }

            return null;
        }

        public static bool Hungry(Pawn patient)
        {
            return patient.Downed && patient.RaceProps.Humanlike && patient.needs?.food != null && patient.needs.food.CurLevelPercentage < 0.4f;
        }

        public static Thing FoodFor(Pawn carer, Pawn patient)
        {
            return carer.inventory.innerContainer.FirstOrDefault(t => PilgrimUtility.IsReadyFood(patient, t))
                ?? carer.inventory.innerContainer.FirstOrDefault(t => PilgrimUtility.IsEdible(patient, t));
        }
    }

    // A = 환자. 치료할 상처가 남아 있는 동안 반복하고, 쓰러져 배고프면 먹입니다. 약초가 있으면 씁니다.
    public class JobDriver_PilgrimCare : JobDriver_Pilgrim
    {
        private const int TendTicks = 420;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return TargetPawnA == pawn || pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            this.FailOnDespawnedOrNull(TargetIndex.A);
            Toil approach = Toils_General.Label();
            yield return approach;
            if (TargetPawnA != pawn)
            {
                yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            }

            yield return Toils_General.Do(() =>
            {
                if (TargetPawnA != pawn && !TargetPawnA.Downed && !TargetPawnA.InBed())
                {
                    PawnUtility.ForceWait(TargetPawnA, TendTicks, pawn, true);
                }
            });
            yield return Work(TendTicks, TargetIndex.A);
            yield return Toils_General.Do(TendAndFeed);
            // 동물은 상처 하나마다 멈춰, 그사이 다친 순례자나 자기 식사·잠을 먼저 챙길 수 있게 합니다.
            yield return Toils_Jump.JumpIf(approach, () => TargetPawnA.RaceProps.Humanlike && TargetPawnA.health.HasHediffsNeedingTend());
        }

        private void TendAndFeed()
        {
            Pawn patient = TargetPawnA;
            Medicine herbs = pawn.inventory.innerContainer.OfType<Medicine>().FirstOrDefault();
            TendUtility.DoTend(pawn, patient, herbs);

            Thing food = JobGiver_PilgrimCare.Hungry(patient) ? JobGiver_PilgrimCare.FoodFor(pawn, patient) : null;
            if (food != null)
            {
                patient.needs.food.CurLevel += food.Ingested(patient, patient.needs.food.NutritionWanted);
            }
        }
    }

    // A = 쓰러진 동료, B = 침낭.
    public class JobDriver_PilgrimRescue : JobDriver_Pilgrim
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed) && pawn.Reserve(TargetB, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            FailIfNotCamping();
            this.FailOnDespawnedOrNull(TargetIndex.B);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch).FailOnDespawnedOrNull(TargetIndex.A)
                .FailOn(() => !TargetPawnA.Downed);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);
            yield return Toils_Reserve.Release(TargetIndex.B);
            yield return Toils_Bed.TuckIntoBed(TargetIndex.B, TargetIndex.A, false);
        }
    }
}
