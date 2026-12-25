using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    public static class FrontierRaidUtility
    {
        // 엔딩 습격(TASK_ENDING)이 습격을 부르는 동안 지정한 세력. 스스로 세력을 고르는 습격(2, 3)이 이 값을 따릅니다.
        public static Faction forcedFaction;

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

        // 플레이어와 적대인 인간형 세력 중 랜덤 1개(가중치 없이 균등). 습격 가능(FactionCanBeGroupSource)하고,
        // 조건에 맞는 전투(Combat) 편성이 있으며, 현재 포인트로 최소 편성을 채울 수 있는 세력만. 없으면 null.
        // 최소 포인트는 parms 없이 구합니다(낮은 포인트에서 float.MaxValue가 나오는 문제, 9번 수정 참고).
        // 2026-12-25 오류 수정: 습격 금지 세력(예: Anomaly 호락스 교단)과 이 모드의 숨은 전용 세력은 제외합니다.
        //   게임 숨은 세력 중 습격하는 세력(예: Odyssey 약탈자, 궤도 습격 담당)은 남깁니다.
        public static Faction RandomHostileHumanlikeFaction(IncidentWorker_PawnsArrive worker, IncidentParms parms,
            System.Func<PawnGroupMaker, bool> groupFilter = null, FactionDef exclude = null)
        {
            return Find.FactionManager.AllFactions
                .Where(f => f.def != exclude && f.def.humanlikeFaction && !f.def.raidsForbidden
                    && !(f.Hidden && f.def.defName.StartsWith("FrontierRaids_"))
                    && f.HostileTo(Faction.OfPlayer)
                    && worker.FactionCanBeGroupSource(f, parms, false)
                    && f.def.pawnGroupMakers != null
                    && f.def.pawnGroupMakers.Any(m => m.kindDef == PawnGroupKindDefOf.Combat && (groupFilter == null || groupFilter(m)))
                    && HasEnoughPoints(f, parms.points))
                .RandomElementWithFallback();
        }

        private static bool HasEnoughPoints(Faction faction, float points)
        {
            if (points <= 0f)
            {
                return true;
            }

            float min = faction.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat, null);
            return !float.IsNaN(min) && !float.IsInfinity(min) && min <= points;
        }

        // 산성화 장치(DeathAcidifier): 죽으면 장비가 녹아 없어짐. 습격 1, 15.
        public static void InstallDeathAcidifier(Pawn pawn)
        {
            HediffDef acidifier = DefDatabase<HediffDef>.GetNamedSilentFail("DeathAcidifier");
            if (acidifier == null || pawn?.health == null || pawn.health.hediffSet.HasHediff(acidifier))
            {
                return;
            }

            pawn.health.AddHediff(acidifier, pawn.RaceProps.body.corePart);
            GameComponent_RaidEffects.Record(pawn, RaidEffectKind.Hediff, acidifier);
        }

        // 습격 발생에 필요한 최소 기지 가치(XML minColonyWealth). 0이면 제한 없음.
        public static bool ColonyWealthEnough(IncidentDef def, Map map)
        {
            float min = def.GetModExtension<FrontierRaidExtension>()?.minColonyWealth ?? 0f;
            return min <= 0f || map == null || map.wealthWatcher.WealthTotal >= min;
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
                string text = "FrontierRaids_RaidFailed".Translate(def.LabelCap);
                string reason = (def.Worker as IncidentWorker_FrontierRaid)?.ManualFailReason(map);
                Messages.Message(reason.NullOrEmpty() ? text : text + " " + reason, MessageTypeDefOf.RejectInput, false);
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
