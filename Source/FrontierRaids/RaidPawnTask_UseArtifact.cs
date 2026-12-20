using RimWorld;
using Verse;
using Verse.AI;

namespace FrontierRaids
{
    // 습격 폰이 맵에 나타나면 잠시 멈춰 서서(아이템 사용 시간만큼) 일회용 아티팩트를 사용합니다.
    // 아이템은 사용하는 순간에만 폰 발밑에 만들고 바로 사용합니다. 사용 전에 폰이 쓰러지거나 죽으면 아이템은 남지 않습니다.
    public class RaidPawnTask_UseArtifact : FrontierRaidPawnTask
    {
        public ThingDef artifactDef;
        private int arrivedTick = -1;

        public override bool TickTask(Map map)
        {
            if (pawn.Dead || pawn.Downed)
            {
                return true;
            }

            if (!pawn.Spawned || pawn.Map != map)
            {
                // 드롭 포드 안에 있는 등 아직 도착 전입니다. 너무 오래 기다리면 포기합니다.
                return TicksSinceCreated > GenDate.TicksPerHour * 6;
            }

            int now = Find.TickManager.TicksGame;
            int useDuration = artifactDef.GetCompProperties<CompProperties_Usable>()?.useDuration ?? 120;
            if (arrivedTick < 0)
            {
                arrivedTick = now;
                Job wait = JobMaker.MakeJob(JobDefOf.Wait_Combat);
                wait.expiryInterval = useDuration;
                pawn.jobs.StartJob(wait, JobCondition.InterruptForced);
                return false;
            }

            if (now - arrivedTick < useDuration)
            {
                return false;
            }

            UseNow(map);
            return true;
        }

        private void UseNow(Map map)
        {
            Thing artifact = ThingMaker.MakeThing(artifactDef);
            GenSpawn.Spawn(artifact, pawn.Position, map, WipeMode.Vanish);
            CompUsable usable = artifact.TryGetComp<CompUsable>();
            usable?.UsedBy(pawn);
            if (!artifact.Destroyed)
            {
                Log.Warning("[FrontierRaids] " + pawn.LabelShort + " could not use " + artifactDef.defName + ".");
                artifact.Destroy();
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref artifactDef, "artifactDef");
            Scribe_Values.Look(ref arrivedTick, "arrivedTick", -1);
        }
    }
}
