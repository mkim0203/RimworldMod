using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using HarmonyLib;
using System.Reflection;

namespace FrontierRaids
{
    /// <summary>
    /// Calculates the intermediate threat points used by Frontier Raids.
    /// This is the exact 1.7 DefaultThreatPointsNow value immediately before the
    /// random, adaptation, difficulty threat-scale, and storyteller day factors.
    /// </summary>
    public static class IntermediateThreatPointsCalculator
    {
        private static readonly FieldInfo PointsPerWealthCurveField =
            AccessTools.Field(typeof(StorytellerUtility), "PointsPerWealthCurve");
        private static readonly FieldInfo PointsPerColonistByWealthCurveField =
            AccessTools.Field(typeof(StorytellerUtility), "PointsPerColonistByWealthCurve");
        private static readonly FieldInfo PointsFactorForPawnAgeYearsCurveField =
            AccessTools.Field(typeof(StorytellerUtility), "PointsFactorForPawnAgeYearsCurve");
        private static readonly FieldInfo PointsFactorForColonyMechsCurveField =
            AccessTools.Field(typeof(StorytellerUtility), "PointsFactorForColonyMechsCurve");
        private static readonly FieldInfo PointsFactorForColonySubhumanCurveField =
            AccessTools.Field(typeof(StorytellerUtility), "PointsFactorForColonySubhumanCurve");

        public static float Calculate(IIncidentTarget target)
        {
            if (target is Map map && map.IsPocketMap)
            {
                target = map.PocketMapParent.sourceMap;
            }

            float wealth = target.PlayerWealthForStoryteller;
            float wealthPoints = GetCurve(PointsPerWealthCurveField).Evaluate(wealth);
            float pawnPoints = 0f;

            foreach (Pawn pawn in target.PlayerPawnsForStoryteller)
            {
                if (pawn.IsQuestLodger())
                {
                    continue;
                }

                float points = GetPawnPointsBeforeHealthModifiers(pawn, wealth, target);
                if (points <= 0f)
                {
                    continue;
                }

                if (pawn.ParentHolder is Building_CryptosleepCasket)
                {
                    points *= 0.3f;
                }

                points = Mathf.Lerp(points, points * pawn.health.summaryHealth.SummaryHealthPercent, 0.65f);

                if (pawn.IsSlaveOfColony)
                {
                    points *= 0.75f;
                }

                if (ModsConfig.BiotechActive && pawn.RaceProps.Humanlike)
                {
                    points *= GetCurve(PointsFactorForPawnAgeYearsCurveField)
                        .Evaluate(pawn.ageTracker.AgeBiologicalYearsFloat);
                }

                pawnPoints += points;
            }

            return wealthPoints + pawnPoints;
        }

        private static float GetPawnPointsBeforeHealthModifiers(Pawn pawn, float wealth, IIncidentTarget target)
        {
            if (pawn.IsFreeColonist)
            {
                return GetCurve(PointsPerColonistByWealthCurveField).Evaluate(wealth);
            }

            if (pawn.IsAnimal && pawn.Faction == Faction.OfPlayer && !pawn.Downed &&
                pawn.training.CanAssignToTrain(TrainableDefOf.Release).Accepted)
            {
                float animalPoints = 0.08f * pawn.kindDef.combatPower;
                return target is Caravan ? animalPoints * 0.7f : animalPoints;
            }

            if (pawn.IsColonyMech && !pawn.Downed)
            {
                return pawn.kindDef.combatPower * GetCurve(PointsFactorForColonyMechsCurveField).Evaluate(wealth);
            }

            if (pawn.IsSubhuman)
            {
                return pawn.kindDef.combatPower * GetCurve(PointsFactorForColonySubhumanCurveField).Evaluate(wealth);
            }

            return 0f;
        }

        private static SimpleCurve GetCurve(FieldInfo field)
        {
            return (SimpleCurve)field.GetValue(null);
        }
    }
}
