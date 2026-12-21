using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    public static class FrontierRaidUtility
    {
        public static IEnumerable<IncidentDef> AllRaidDefs()
        {
            return DefDatabase<IncidentDef>.AllDefs
                .Where(d => d.HasModExtension<FrontierRaidExtension>())
                .OrderBy(d => d.GetModExtension<FrontierRaidExtension>().raidNumber);
        }

        public static bool RequiredModsActive(IncidentDef def)
        {
            FrontierRaidExtension ext = def.GetModExtension<FrontierRaidExtension>();
            return ext == null || ext.requiredPackageIds.All(id => ModsConfig.IsActive(id));
        }

        public static string MissingModsLabel(IncidentDef def)
        {
            FrontierRaidExtension ext = def.GetModExtension<FrontierRaidExtension>();
            if (ext == null)
            {
                return "";
            }

            return string.Join(", ", ext.requiredPackageIds
                .Where(id => !ModsConfig.IsActive(id))
                .Select(id => id.Substring(id.LastIndexOf('.') + 1)));
        }

        public static bool CanFireManually(IncidentDef def)
        {
            return Current.ProgramState == ProgramState.Playing && Find.CurrentMap != null && FrontierRaidsMod.Settings.IsEnabled(def);
        }

        // 설정 창의 수동 발생 버튼. 켜져 있는 습격만 현재 맵에 바로 발생시킵니다.
        public static void FireNow(IncidentDef def)
        {
            Map map = Find.CurrentMap;
            if (map == null || !FrontierRaidsMod.Settings.IsEnabled(def))
            {
                return;
            }

            Execute(def, map, null);
        }

        // 습격 실행. points가 null이면 스토리텔러 기본 포인트를 씁니다(개발자 메뉴는 포인트를 지정).
        public static void Execute(IncidentDef def, Map map, float? points)
        {
            IncidentParms parms = StorytellerUtility.DefaultParmsNow(def.category, map);
            parms.forced = true;
            if (points.HasValue)
            {
                parms.points = points.Value;
            }

            if (def.Worker.TryExecute(parms))
            {
                Messages.Message("FrontierRaids_RaidFired".Translate(def.LabelCap), MessageTypeDefOf.NeutralEvent, false);
            }
            else
            {
                Messages.Message("FrontierRaids_RaidFailed".Translate(def.LabelCap), MessageTypeDefOf.RejectInput, false);
            }
        }

        // 습격 1, 2, 3, 12, 13 공통: 입은 옷과 머리카락을 폰 본인의 선호색으로 염색합니다.
        public static void DyeApparelFavoriteColor(Pawn pawn)
        {
            ColorDef favorite = pawn.story?.favoriteColor;
            if (favorite == null)
            {
                return;
            }

            DyeApparelAndHair(pawn, favorite.color);
        }

        // 입은 옷과 머리카락을 지정한 색으로 염색합니다(습격 14는 분사 종류별 색).
        public static void DyeApparelAndHair(Pawn pawn, UnityEngine.Color color)
        {
            // 2026-12-20 사용자: 머리카락도 염색.
            if (pawn.story != null)
            {
                pawn.story.HairColor = color;
            }

            if (pawn.apparel != null)
            {
                foreach (Apparel apparel in pawn.apparel.WornApparel)
                {
                    apparel.TryGetComp<CompColorable>()?.SetColor(color);
                }
            }

            if (pawn.Spawned)
            {
                pawn.Drawer.renderer.SetAllGraphicsDirty();
            }
        }

        // 습격 폰 수의 비율(최소 1명, 최대 max명).
        public static int CountByFraction(int total, float fraction, int max)
        {
            return UnityEngine.Mathf.Clamp(UnityEngine.Mathf.RoundToInt(total * fraction), 1, max);
        }

        public static MapComponent_FrontierRaids RaidComp(Map map)
        {
            return map.GetComponent<MapComponent_FrontierRaids>();
        }
    }
}
