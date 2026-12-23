using Verse;

namespace FrontierRaids
{
    // 추적 드론 배낭을 입은 습격 폰이 공격당하거나, 노리는 적이 배낭 사거리 안에 보이면 근처 칸에 드론을 풉니다.
    // 캡슐(Projectile_SpawnsPawnZeroAge)은 착지하면 발사한 폰의 세력으로 드론을 만들고, 그 뒤 추적과 폭발은 게임 원본 AI가 합니다.
    public class RaidPawnTask_DeployHunterPack : RaidPawnTask_DeployTurretPack
    {
        protected override bool ShouldDeploy(Map map)
        {
            if (base.ShouldDeploy(map))
            {
                return true;
            }

            Thing enemy = pawn.mindState.enemyTarget;
            return enemy != null
                && enemy.Spawned
                && enemy.Map == map
                && pack.def.Verbs.Count > 0
                && pawn.Position.InHorDistOf(enemy.Position, pack.def.Verbs[0].range)
                && GenSight.LineOfSightToThing(pawn.Position, enemy, map);
        }
    }
}
