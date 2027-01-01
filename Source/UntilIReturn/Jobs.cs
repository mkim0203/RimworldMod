// 스포일러 주의
using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace UntilIReturn
{
    // A = 찾아온 사람
    public class JobDriver_TalkStranger : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOnDowned(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.WaitWith(TargetIndex.A, 90, false, true);
            Toil talk = ToilMaker.MakeToil("UntilIReturn_Talk");
            talk.defaultCompleteMode = ToilCompleteMode.Instant;
            talk.initAction = () => Conversation.Open(pawn, job.targetA.Pawn);
            yield return talk;
        }
    }

    // A = 상자, B = 받을 사람
    public class JobDriver_HandOver : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(TargetIndex.A);
            this.FailOnDespawnedOrNull(TargetIndex.B);
            this.FailOnDowned(TargetIndex.B);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch).FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);
            Toil give = ToilMaker.MakeToil("UntilIReturn_HandOver");
            give.defaultCompleteMode = ToilCompleteMode.Instant;
            give.initAction = () =>
            {
                Thing carried = pawn.carryTracker.CarriedThing;
                Pawn taker = job.targetB.Pawn;
                if (carried is SealedBox box && taker != null
                    && pawn.carryTracker.innerContainer.TryTransferToContainer(box, taker.inventory.innerContainer))
                {
                    Story.Current.HandedTo(taker);
                }
            };
            yield return give;
        }
    }

    // A = 상자
    public class JobDriver_ForceOpen : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            yield return Toils_General.WaitWith(TargetIndex.A, 900, true);
            Toil open = ToilMaker.MakeToil("UntilIReturn_ForceOpen");
            open.defaultCompleteMode = ToilCompleteMode.Instant;
            open.initAction = () =>
            {
                if (job.targetA.Thing is PaleSprout)
                {
                    Story.Current.PullSprout(job.targetA.Thing);
                }
                else if (job.targetA.Thing is CopyBox)
                {
                    Story.Current.OpenCopy(pawn);
                }
                else
                {
                    Story.Current.ForceOpened(pawn);
                }
            };
            yield return open;
        }
    }
}
