using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace NomadVillage
{
    // 마을 근처의 불을 끕니다. 불 하나에 한 명씩 맡습니다.
    public class JobGiver_NomadFirefight : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_NomadVillage camp = NomadUtility.JobOf(pawn);
            if (camp == null || !camp.Burning || pawn.WorkTagIsDisabled(WorkTags.Firefighting))
            {
                return null;
            }

            Thing fire = GenClosest.ClosestThingReachable(pawn.Position, pawn.Map, ThingRequest.ForDef(ThingDefOf.Fire), PathEndMode.Touch,
                TraverseParms.For(pawn), 100f, t => camp.NearVillage(t.Position) && Usable(pawn, (Fire)t));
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
    // 행동 순서에 두 번 들어갑니다: 사람 치료는 식사·잠보다 먼저, 동물 치료(animals)는 그 뒤.
    public class JobGiver_NomadCare : ThinkNode_JobGiver
    {
        private const float CareRadius = 100f;
        public bool animals;

        public override ThinkNode DeepCopy(bool resolve = true)
        {
            JobGiver_NomadCare copy = (JobGiver_NomadCare)base.DeepCopy(resolve);
            copy.animals = animals;
            return copy;
        }

        protected override Job TryGiveJob(Pawn pawn)
        {
            LordJob_NomadVillage camp = NomadUtility.JobOf(pawn);
            if (camp == null || !camp.CanDo(pawn, WorkTypeDefOf.Doctor))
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
                if (patient == pawn && camp.People.Any(p => p != pawn && !p.Downed && camp.CanDo(p, WorkTypeDefOf.Doctor)))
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
                    return JobMaker.MakeJob(NomadDefOf.NomadVillage_Care, patient);
                }

                if (patient != pawn && patient.RaceProps.Humanlike && !patient.InBed())
                {
                    Building_Bed bed = RestUtility.FindBedFor(patient, pawn, false);
                    if (bed != null && pawn.CanReserveAndReach(bed, PathEndMode.Touch, Danger.Some))
                    {
                        Job job = JobMaker.MakeJob(NomadDefOf.NomadVillage_Rescue, patient, bed);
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
            return carer.inventory.innerContainer.FirstOrDefault(t => NomadUtility.IsReadyFood(patient, t))
                ?? carer.inventory.innerContainer.FirstOrDefault(t => NomadUtility.IsEdible(patient, t));
        }
    }

    // A = 환자. 치료할 상처가 남아 있는 동안 반복하고, 쓰러져 배고프면 먹입니다. 약초가 있으면 씁니다.
    public class JobDriver_NomadCare : JobDriver_Nomad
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
            // 동물은 상처 하나마다 멈춰, 그사이 다친 사람이나 자기 식사·잠을 먼저 챙길 수 있게 합니다.
            yield return Toils_Jump.JumpIf(approach, () => TargetPawnA.RaceProps.Humanlike && TargetPawnA.health.HasHediffsNeedingTend());
        }

        private void TendAndFeed()
        {
            Pawn patient = TargetPawnA;
            Medicine herbs = pawn.inventory.innerContainer.OfType<Medicine>().FirstOrDefault();
            TendUtility.DoTend(pawn, patient, herbs);

            Thing food = JobGiver_NomadCare.Hungry(patient) ? JobGiver_NomadCare.FoodFor(pawn, patient) : null;
            if (food != null)
            {
                patient.needs.food.CurLevel += food.Ingested(patient, patient.needs.food.NutritionWanted);
            }
        }
    }

    // A = 쓰러진 동료, B = 침낭.
    public class JobDriver_NomadRescue : JobDriver_Nomad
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
