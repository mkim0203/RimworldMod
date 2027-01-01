// 스포일러 주의
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace UntilIReturn
{
    public enum Cry
    {
        Cold,
        Wither,
        Dream
    }

    // 상자. 상태와 효과는 모두 Story가 갖고, 여기서는 표시와 조작만 맡습니다.
    public class SealedBox : ThingWithComps
    {
        private static Story Tale => Story.Current;

        private bool Active => Tale?.box == this;

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            string key = !Active ? "UntilIReturn_BoxSilent" : Tale.Feverish ? "UntilIReturn_BoxFever" : Tale.Calm() ? "UntilIReturn_BoxCalm"
                : Tale.Restless ? "UntilIReturn_BoxRestless" : "UntilIReturn_BoxTicking";
            string state = key.Translate();
            return text.NullOrEmpty() ? state : text + "\n" + state;
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            if (Active)
            {
                yield return new Command_Action
                {
                    defaultLabel = "UntilIReturn_ReadNote".Translate(),
                    defaultDesc = "UntilIReturn_ReadNoteDesc".Translate(),
                    icon = def.uiIcon,
                    action = () => Find.WindowStack.Add(new Dialog_MessageBox(Tale.NoteText()))
                };
            }
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption option in base.GetFloatMenuOptions(selPawn))
            {
                yield return option;
            }

            if (!Active || !Tale.CanForceOpen)
            {
                yield break;
            }

            string label = "UntilIReturn_ForceOpen".Translate();
            if (!selPawn.CanReach(this, PathEndMode.Touch, Danger.Deadly))
            {
                yield return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);
                yield break;
            }

            yield return new FloatMenuOption(label, () =>
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation("UntilIReturn_ForceOpenConfirm".Translate(selPawn.LabelShort) + "\n\n" + ("UntilIReturn_OpenHint_" + Tale.cry).Translate(), () =>
                    selPawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(StoryDefOf.UntilIReturn_ForceOpen, this), JobTag.Misc), true)));
        }
    }

    // 2년 차에 누가 가져온, 똑같이 생긴 상자.
    public class CopyBox : ThingWithComps
    {
        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            Story story = Story.Current;
            if (story == null || !story.IsCopy(this))
            {
                return text;
            }

            string state = (story.copyGenuine ? "UntilIReturn_CopySilent" : "UntilIReturn_CopyTicking").Translate();
            return text.NullOrEmpty() ? state : text + "\n" + state;
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption option in base.GetFloatMenuOptions(selPawn))
            {
                yield return option;
            }

            if (Story.Current?.IsCopy(this) == true && selPawn.CanReach(this, PathEndMode.Touch, Danger.Deadly))
            {
                yield return new FloatMenuOption("UntilIReturn_OpenCopy".Translate(), () =>
                    selPawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(StoryDefOf.UntilIReturn_OpenCopy, this), JobTag.Misc));
            }
        }
    }

    // 상자가 주변에 미치는 효과.
    public static class BoxEffects
    {
        private const float PlantRadius = 6.9f;
        private const float DreamRadius = 11.9f;
        private const float WakeRadius = 9.9f;
        private const float WitherWakeRadius = 14.9f;
        private const float ColdPush = -130f;
        private const float ColdFloor = -14f;

        // 250틱마다. 약한 평소 효과.
        public static void Tick(Cry cry, bool calm, IntVec3 at, Map map, int now)
        {
            bool hourly = now % 2500 < 250;
            if (cry == Cry.Cold)
            {
                Chill(calm, at, map, hourly);
            }
            else if (cry == Cry.Wither && hourly)
            {
                Wither(calm, at, map);
            }
            else if (cry == Cry.Dream && hourly)
            {
                Dream(calm, at, map);
            }
        }

        // 진정되면 냉장고처럼 일정한 온도를 지켜 줍니다.
        private static void Chill(bool calm, IntVec3 at, Map map, bool hourly)
        {
            Room room = at.GetRoom(map);
            if (room != null && !room.PsychologicallyOutdoors)
            {
                if (room.Temperature > (calm ? -5f : ColdFloor))
                {
                    GenTemperature.PushHeat(at, map, ColdPush);
                }
            }
            else if (!calm && hourly)
            {
                foreach (IntVec3 cell in GenRadial.RadialCellsAround(at, 2.9f, true))
                {
                    if (cell.InBounds(map) && !cell.Roofed(map))
                    {
                        map.snowGrid.AddDepth(cell, 0.35f);
                    }
                }
            }
        }

        private static IEnumerable<Plant> PlantsNear(IntVec3 at, Map map, float radius)
        {
            return GenRadial.RadialDistinctThingsAround(at, map, radius, true).OfType<Plant>()
                .Where(p => p.def.defName != "Plant_TreeAnima");
        }

        private static void Wither(bool calm, IntVec3 at, Map map)
        {
            List<Plant> plants = PlantsNear(at, map, PlantRadius).ToList();
            if (calm)
            {
                foreach (Plant plant in plants)
                {
                    plant.Growth = Mathf.Min(1f, plant.Growth + 0.012f);
                }

                return;
            }

            foreach (Plant plant in plants.InRandomOrder().Take(3).ToList())
            {
                plant.TakeDamage(new DamageInfo(DamageDefOf.Rotting, Mathf.Max(5f, plant.MaxHitPoints * 0.4f)));
            }

            SpoilFood(at, map, PlantRadius, 5000f);
        }

        private static void SpoilFood(IntVec3 at, Map map, float radius, float ticks)
        {
            foreach (Thing thing in GenRadial.RadialDistinctThingsAround(at, map, radius, true).Where(t => t.def.category == ThingCategory.Item).ToList())
            {
                CompRottable rot = thing.TryGetComp<CompRottable>();
                if (rot != null && rot.Stage == RotStage.Fresh)
                {
                    rot.RotProgress += ticks;
                }
            }
        }

        private static IEnumerable<Pawn> ColonistsNear(IntVec3 at, Map map, float radius)
        {
            return map.mapPawns.FreeColonistsSpawned.Where(p => p.Position.InHorDistOf(at, radius)).ToList();
        }

        private static void Dream(bool calm, IntVec3 at, Map map)
        {
            foreach (Pawn pawn in ColonistsNear(at, map, DreamRadius))
            {
                if (!pawn.Awake())
                {
                    Remember(pawn, calm ? StoryDefOf.UntilIReturn_GoodDream : StoryDefOf.UntilIReturn_BadDream);
                }
            }
        }

        private static void Remember(Pawn pawn, ThoughtDef thought)
        {
            pawn.needs?.mood?.thoughts?.memories?.TryGainMemory(thought);
        }

        // 상자가 깨어날 때. 가까이 있을수록 위험합니다.
        public static void Wake(Cry cry, IntVec3 at, Map map)
        {
            FleckMaker.Static(at, map, FleckDefOf.PsycastAreaEffect, 12f);
            if (cry == Cry.Cold)
            {
                foreach (Pawn pawn in map.mapPawns.AllPawnsSpawned.Where(p => p.RaceProps.IsFlesh && p.Position.InHorDistOf(at, WakeRadius)).ToList())
                {
                    HealthUtility.AdjustSeverity(pawn, HediffDefOf.Hypothermia, 0.3f);
                }

                foreach (IntVec3 cell in GenRadial.RadialCellsAround(at, WakeRadius, true))
                {
                    if (cell.InBounds(map) && !cell.Roofed(map))
                    {
                        map.snowGrid.AddDepth(cell, 1f);
                    }
                }

                ColdSnap(map, 2);
            }
            else if (cry == Cry.Wither)
            {
                foreach (Plant plant in PlantsNear(at, map, WitherWakeRadius).ToList())
                {
                    if (!plant.Destroyed && Rand.Chance(0.6f))
                    {
                        plant.Kill(new DamageInfo(DamageDefOf.Rotting, 999f));
                    }
                }

                SpoilFood(at, map, WakeRadius, GenDate.TicksPerDay * 3f);
            }
            else
            {
                // 곁에 있던 사람만 꿈을 되풀이합니다. 가장 가까운 두 명까지.
                int dazed = 0;
                foreach (Pawn pawn in ColonistsNear(at, map, WakeRadius).OrderBy(p => p.Position.DistanceTo(at)))
                {
                    Remember(pawn, StoryDefOf.UntilIReturn_Wail);
                    if (!pawn.Downed && dazed < 2)
                    {
                        dazed++;
                        pawn.mindState.mentalStateHandler.TryStartMentalState(DefDatabase<MentalStateDef>.GetNamed("Wander_Psychotic"), null, true);
                    }
                }
            }
        }

        // 남의 손에 들어간 상자가 멀리서 우는 소리. 정착지 전체에 영향을 줍니다.
        public static void Distant(Cry cry, Map map)
        {
            if (cry == Cry.Cold)
            {
                ColdSnap(map, 4);
            }
            else if (cry == Cry.Wither)
            {
                foreach (Plant plant in map.listerThings.ThingsInGroup(ThingRequestGroup.Plant).OfType<Plant>()
                    .Where(p => p.sown && Rand.Chance(0.35f)).ToList())
                {
                    plant.Kill(new DamageInfo(DamageDefOf.Rotting, 999f));
                }
            }
            else
            {
                foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned.ToList())
                {
                    Remember(pawn, StoryDefOf.UntilIReturn_BadDream);
                }
            }
        }

        private static void ColdSnap(Map map, int days)
        {
            GameConditionDef snap = DefDatabase<GameConditionDef>.GetNamed("ColdSnap");
            if (!map.gameConditionManager.ConditionIsActive(snap))
            {
                map.gameConditionManager.RegisterCondition(GameConditionMaker.MakeCondition(snap, days * GenDate.TicksPerDay));
            }
        }
    }
}
