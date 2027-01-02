using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Verse;
using Verse.AI;

namespace EnemyTactics
{
    // 비교 전투 첫 판의 움직임 기록. 2초마다 참가자 한 명당 한 줄을 적습니다(개발용, 표로 열 수 있음).
    // 위치: 게임 저장 폴더(Saves가 있는 곳)의 EnemyTactics_BattleLog.csv. 새 전투를 시작하면 덮어씁니다.
    public static class BattleLog
    {
        public const int Interval = 120;
        private const int HitCandidates = 5;
        private const int HarmedTicks = 180;

        private static string FilePath => Path.Combine(GenFilePaths.SaveDataFolderPath, "EnemyTactics_BattleLog.csv");
        private static string FriendlyPath => Path.Combine(GenFilePaths.SaveDataFolderPath, "EnemyTactics_FriendlyFire.csv");

        public static void Start(string label)
        {
            EnemyTacticsSettings s = EnemyTacticsMod.Settings;
            Write(false, $"# {label} | ranged={s.rangedEnabled} squadSize={s.squadSize} melee={s.meleeEnabled} perTarget={s.meleePerTarget} hold={s.holdEnabled} kite={s.kiteEnabled} encircle={s.encircleEnabled} interval={s.intervalTicks}\n"
                + "tick,side,id,weapon,range,x,z,job,jobAge,expiry,destX,destZ,moving,stance,nearest,hittable,harmed,enemyTarget,targetDist,squad,leader,mustering,squadTarget,decision\n");
        }

        // 아군을 맞힌 순간의 위치(모든 판). EnemyTactics_FriendlyFire.csv
        public static void StartFriendlyFire(string label)
        {
            Write(false, $"# {label}\nround,tick,side,weapon,attacker,ax,az,victim,vx,vz,tx,tz,damage,victimMoving,victimJob\n", FriendlyPath);
        }

        public static void FriendlyHit(int round, int tick, bool on, Pawn attacker, Pawn victim, Thing target, float damage)
        {
            Write(true, string.Join(",", round, tick, on ? "on" : "off", attacker.equipment?.Primary?.def.defName ?? "-",
                attacker.thingIDNumber, attacker.Position.x, attacker.Position.z, victim.thingIDNumber, victim.Position.x, victim.Position.z,
                target?.Position.x.ToString() ?? "-", target?.Position.z.ToString() ?? "-", Number(damage),
                Flag(victim.pather?.Moving == true), victim.CurJobDef?.defName ?? "-") + "\n", FriendlyPath);
        }

        public static void Sample(int tick, List<Pawn> on, List<Pawn> off)
        {
            StringBuilder text = new StringBuilder();
            AddSide(text, tick, "on", on, off);
            AddSide(text, tick, "off", off, on);
            Write(true, text.ToString());
        }

        private static void AddSide(StringBuilder text, int tick, string side, List<Pawn> pawns, List<Pawn> enemies)
        {
            int now = Find.TickManager.TicksGame;
            List<Pawn> targets = enemies.Where(CanFight).ToList();
            foreach (Pawn pawn in pawns.Where(CanFight))
            {
                Verb verb = pawn.CurrentEffectiveVerb;
                Job job = pawn.CurJob;
                List<Pawn> near = targets.OrderBy(t => t.Position.DistanceToSquared(pawn.Position)).Take(HitCandidates).ToList();
                int hittable = verb == null || verb.verbProps.IsMeleeAttack ? 0 : near.Count(t => verb.CanHitTarget(t));
                Thing enemy = pawn.mindState.enemyTarget;
                IntVec3 dest = pawn.pather.Moving && pawn.pather.Destination.IsValid ? pawn.pather.Destination.Cell : pawn.Position;
                Fighter fighter = CombatPlanner.FighterOf(pawn);
                FireSquad squad = fighter?.squad;
                text.Append(string.Join(",", tick, side, pawn.thingIDNumber, pawn.equipment.Primary?.def.defName ?? "-",
                    Number(verb?.EffectiveRange ?? 0f), pawn.Position.x, pawn.Position.z,
                    job?.def.defName ?? "-", job == null ? 0 : now - job.startTick, job?.expiryInterval ?? 0,
                    dest.x, dest.z, Flag(pawn.pather.Moving), pawn.stances.curStance?.GetType().Name ?? "-",
                    near.Count > 0 ? Number(near[0].Position.DistanceTo(pawn.Position)) : "-", hittable,
                    Flag(now - pawn.mindState.lastHarmTick < HarmedTicks),
                    enemy?.thingIDNumber.ToString() ?? "-", enemy != null ? Number(enemy.Position.DistanceTo(pawn.Position)) : "-",
                    squad?.number.ToString() ?? "-", Flag(squad != null && squad.Leader == fighter), Flag(squad != null && squad.mustering),
                    squad?.target?.thingIDNumber.ToString() ?? "-", fighter?.decision ?? "-")).Append('\n');
            }
        }

        private static bool CanFight(Pawn pawn)
        {
            return pawn.Spawned && !pawn.Dead && !pawn.Downed;
        }

        private static string Number(float value)
        {
            return value.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        }

        private static string Flag(bool value)
        {
            return value ? "1" : "0";
        }

        private static void Write(bool append, string text, string path = null)
        {
            path = path ?? FilePath;
            try
            {
                if (append)
                {
                    File.AppendAllText(path, text);
                }
                else
                {
                    File.WriteAllText(path, text, new UTF8Encoding(true));
                }
            }
            catch (Exception e)
            {
                Log.WarningOnce("[Enemy Tactics] Could not write the battle log: " + e.Message, 918273645);
            }
        }
    }
}
