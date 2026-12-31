using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RimWorld;
using UnityEngine;
using Verse;

namespace SquadOrders
{
    // 약물과 그 약효(Hediff)를 연결하고, 약효가 얼마나 남았는지 계산합니다.
    public static class DrugEffects
    {
        private class Effect
        {
            public ThingDef drug;
            public float dose;
        }

        private class Peak
        {
            public float severity;
        }

        // 복용 직후로 보는 시간. 이때 본 수치를 가득 찬 상태로 삼습니다(내성으로 약하게 들어간 경우 포함).
        private const int FreshTicks = 2500;

        private static Dictionary<HediffDef, Effect> byHediff;
        private static Dictionary<ThingDef, List<HediffDef>> byDrug;
        private static readonly ConditionalWeakTable<Hediff, Peak> Peaks = new ConditionalWeakTable<Hediff, Peak>();

        private static void EnsureBuilt()
        {
            if (byHediff != null)
            {
                return;
            }

            byDrug = new Dictionary<ThingDef, List<HediffDef>>();
            Dictionary<HediffDef, Effect> effects = new Dictionary<HediffDef, Effect>();
            foreach (ThingDef drug in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                CompProperties_Drug props = drug.GetCompProperties<CompProperties_Drug>();
                if (props == null || drug.ingestible?.outcomeDoers == null)
                {
                    continue;
                }

                foreach (IngestionOutcomeDoer doer in drug.ingestible.outcomeDoers)
                {
                    HediffDef hediff = (doer as IngestionOutcomeDoer_GiveHediff)?.hediffDef;
                    if (hediff == null || hediff.chemicalNeed != null
                        || (props.chemical != null && (hediff == props.chemical.toleranceHediff || hediff == props.chemical.addictionHediff)))
                    {
                        continue; // 내성과 중독은 약효가 아닙니다.
                    }

                    if (!byDrug.TryGetValue(drug, out List<HediffDef> list))
                    {
                        byDrug[drug] = list = new List<HediffDef>();
                    }

                    list.Add(hediff);
                    if (!effects.ContainsKey(hediff))
                    {
                        effects[hediff] = new Effect { drug = drug, dose = ((IngestionOutcomeDoer_GiveHediff)doer).severity };
                    }
                }
            }

            byHediff = effects;
        }

        public static bool TryGetDrug(HediffDef hediff, out ThingDef drug)
        {
            EnsureBuilt();
            bool found = byHediff.TryGetValue(hediff, out Effect effect);
            drug = effect?.drug;
            return found;
        }

        public static bool IsActive(Pawn pawn, ThingDef drug)
        {
            EnsureBuilt();
            if (!byDrug.TryGetValue(drug, out List<HediffDef> hediffs))
            {
                return false;
            }

            foreach (HediffDef def in hediffs)
            {
                Hediff hediff = pawn.health.hediffSet.GetFirstHediffOfDef(def);
                if (hediff == null)
                {
                    continue;
                }

                // 루시페륨처럼 약효가 줄지 않는 약은 욕구가 채워져 있는 동안만 사용 중으로 봅니다.
                Need_Chemical need = FadesOverTime(hediff) ? null : NeedFor(pawn, drug);
                if (need == null || need.CurCategory == DrugDesireCategory.Satisfied)
                {
                    return true;
                }
            }

            return false;
        }

        // 남은 약효 비율(0~1).
        public static float Remaining(Pawn pawn, Hediff hediff)
        {
            HediffComp_Disappears disappears = hediff.TryGetComp<HediffComp_Disappears>();
            if (disappears != null && disappears.disappearsAfterTicks > 0)
            {
                return Mathf.Clamp01(disappears.ticksToDisappear / (float)disappears.disappearsAfterTicks);
            }

            EnsureBuilt();
            if (!byHediff.TryGetValue(hediff.def, out Effect effect))
            {
                return 1f;
            }

            if (!FadesOverTime(hediff))
            {
                Need_Chemical need = NeedFor(pawn, effect.drug);
                return need == null ? 1f : Mathf.Clamp01(need.CurLevelPercentage);
            }

            float severity = hediff.Severity;
            if (!Peaks.TryGetValue(hediff, out Peak peak))
            {
                peak = new Peak { severity = hediff.ageTicks < FreshTicks ? severity : effect.dose };
                Peaks.Add(hediff, peak);
            }

            // 겹쳐 먹어 수치가 올라가면 그때부터 다시 가득 찬 상태로 봅니다.
            peak.severity = Mathf.Max(peak.severity, severity);
            return peak.severity <= 0f ? 1f : Mathf.Clamp01(severity / peak.severity);
        }

        private static bool FadesOverTime(Hediff hediff)
        {
            if (hediff.TryGetComp<HediffComp_Disappears>() != null)
            {
                return true;
            }

            HediffComp_SeverityPerDay comp = hediff.TryGetComp<HediffComp_SeverityPerDay>();
            return comp != null && comp.SeverityChangePerDay() < 0f;
        }

        private static Need_Chemical NeedFor(Pawn pawn, ThingDef drug)
        {
            NeedDef need = drug.GetCompProperties<CompProperties_Drug>()?.chemical?.addictionHediff?.chemicalNeed;
            return need == null ? null : pawn.needs?.TryGetNeed(need) as Need_Chemical;
        }
    }
}