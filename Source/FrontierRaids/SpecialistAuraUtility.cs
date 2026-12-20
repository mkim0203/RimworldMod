using System.Collections.Generic;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 습격 2: 사수 감독 주변 효과.
    // 원래 게임의 MarksmanCommand 헤디프는 HediffComp_GiveHediffsInRange의 targetingParameters가 onlyTargetColonists=true라
    // 플레이어 정착민에게만 버프(MarksmanCommandBuff)를 줌 → 적 전문가가 쓰면 본인 헤디프만 남음(2026-12-20 게임 테스트).
    // 그래서 전문가 세력 폰이 MarksmanCommand를 가진 동안, 원래 게임과 같은 규칙(반경 9.9칸, 같은 세력 인간형, 깨어 있고 쇼크 아님)으로
    // 같은 버프를 직접 줍니다. 버프는 연결선(HediffComp_Link)과 짧은 지속시간(HediffComp_Disappears)을 갱신해 원래처럼 범위를 벗어나면 사라집니다.
    public static class SpecialistAuraUtility
    {
        private const string SpecialistFactionDefName = "FrontierRaids_SpecialistBand";
        public const int IntervalTicks = 30;
        private const float Range = 9.9f;
        private const int BuffTicks = IntervalTicks + 15;

        private static HediffDef sourceDef;
        private static HediffDef buffDef;
        private static bool resolved;

        public static void Tick(Map map)
        {
            if (!ModsConfig.IdeologyActive || !Resolve())
            {
                return;
            }

            IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
            for (int i = 0; i < pawns.Count; i++)
            {
                Pawn caster = pawns[i];
                if (caster.Faction == null || caster.Faction.def.defName != SpecialistFactionDefName || caster.Dead
                    || caster.health?.hediffSet?.GetFirstHediffOfDef(sourceDef) == null
                    || !RestUtility.Awake(caster) || caster.health.InPainShock)
                {
                    continue;
                }

                foreach (Pawn ally in map.mapPawns.SpawnedPawnsInFaction(caster.Faction))
                {
                    if (ally == caster || ally.Dead || ally.health == null || !ally.RaceProps.Humanlike
                        || ally.Position.DistanceTo(caster.Position) > Range)
                    {
                        continue;
                    }

                    Hediff buff = ally.health.hediffSet.GetFirstHediffOfDef(buffDef);
                    if (buff == null)
                    {
                        buff = ally.health.AddHediff(buffDef, ally.health.hediffSet.GetBrain());
                    }

                    HediffComp_Link link = buff.TryGetComp<HediffComp_Link>();
                    if (link != null)
                    {
                        link.drawConnection = true;
                        link.other = caster;
                    }

                    HediffComp_Disappears disappears = buff.TryGetComp<HediffComp_Disappears>();
                    if (disappears != null)
                    {
                        disappears.ticksToDisappear = BuffTicks;
                    }
                }
            }
        }

        private static bool Resolve()
        {
            if (!resolved)
            {
                sourceDef = DefDatabase<HediffDef>.GetNamedSilentFail("MarksmanCommand");
                buffDef = DefDatabase<HediffDef>.GetNamedSilentFail("MarksmanCommandBuff");
                resolved = true;
            }

            return sourceDef != null && buffDef != null;
        }
    }
}
