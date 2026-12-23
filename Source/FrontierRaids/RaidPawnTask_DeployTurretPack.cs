using RimWorld;
using Verse;
using Verse.Sound;

namespace FrontierRaids
{
    // 포탑 배낭을 입은 습격 폰이 공격당하면(lastHarmTick 갱신) 근처 칸으로 포탑 캡슐을 발사합니다.
    // 2026-12-20 게임 테스트: AI에게 verb 작업(UseVerbOnThing)을 시키는 방식은 포탑을 설치하지 않았습니다.
    // 그래서 배낭 verb가 마지막에 하는 일(캡슐 투사체 발사 + 배낭 소모)을 직접 실행합니다.
    // 캡슐(Projectile_SpawnsThing)은 착지하면 발사한 폰의 세력으로 포탑을 만듭니다.
    public class RaidPawnTask_DeployTurretPack : FrontierRaidPawnTask
    {
        private const int CheckInterval = 15;
        private const float MinDeployDistance = 2.9f;
        private const float MaxDeployDistance = 7.9f;

        public Apparel pack;

        public override bool TickTask(Map map)
        {
            if (pack == null || pack.Destroyed || pawn.Dead || pawn.apparel == null || !pawn.apparel.Wearing(pack))
            {
                return true;
            }

            if (!pawn.Spawned || pawn.Downed || !pawn.IsHashIntervalTick(CheckInterval))
            {
                return false;
            }

            if (!ShouldDeploy(map))
            {
                return false;
            }

            VerbProperties verbProps = pack.def.Verbs.Count > 0 ? pack.def.Verbs[0] : null;
            ThingDef projectileDef = verbProps?.defaultProjectile;
            if (projectileDef == null)
            {
                Log.Warning("[FrontierRaids] " + pack.def.defName + " has no projectile; giving up.");
                return true;
            }

            if (!TryFindDeployCell(map, out IntVec3 cell))
            {
                return false;
            }

            Projectile projectile = (Projectile)GenSpawn.Spawn(projectileDef, pawn.Position, map);
            projectile.Launch(pawn, pawn.DrawPos, cell, cell, ProjectileHitFlags.IntendedTarget, false, pack, null);
            verbProps.soundCast?.PlayOneShot(new TargetInfo(pawn.Position, map));
            pack.Destroy();
            return true;
        }

        // 배낭을 쓸 때인지. 포탑 배낭은 등장한 뒤 공격당했을 때만 씁니다(습격 19는 조건을 더함).
        protected virtual bool ShouldDeploy(Map map)
        {
            return pawn.mindState.lastHarmTick > createdTick;
        }

        private bool TryFindDeployCell(Map map, out IntVec3 result)
        {
            IntVec3 origin = pawn.Position;
            return CellFinder.TryFindRandomCellNear(origin, map, (int)MaxDeployDistance, c =>
                c.Standable(map)
                && c.DistanceTo(origin) >= MinDeployDistance
                && c.GetFirstPawn(map) == null
                && c.GetFirstBuilding(map) == null
                && GenSight.LineOfSight(origin, c, map), out result);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref pack, "pack");
        }
    }
}
