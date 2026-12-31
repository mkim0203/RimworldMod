using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace SquadOrders
{
    // 게임의 약물 복용 버튼은 한 명만 선택했을 때만 나옵니다. 여러 명을 선택했을 때 단체 복용 버튼을 하나 추가합니다.
    [HarmonyPatch(typeof(Pawn_InventoryTracker), nameof(Pawn_InventoryTracker.GetGizmos))]
    public static class Patch_TakeDrugTogether
    {
        public static IEnumerable<Gizmo> Postfix(IEnumerable<Gizmo> __result, Pawn ___pawn)
        {
            foreach (Gizmo gizmo in __result)
            {
                yield return gizmo;
            }

            // 버튼이 사람 수만큼 생기지 않게, 약물을 가진 첫 번째 정착민에게만 붙입니다.
            if (Find.Selector.NumSelected > 1 && CanOrder(___pawn) && FirstCarrier() == ___pawn)
            {
                yield return new Command_Action
                {
                    defaultLabel = "SquadOrders_TakeDrugTogether".Translate(),
                    defaultDesc = "SquadOrders_TakeDrugTogetherDesc".Translate(),
                    icon = Pawn_InventoryTracker.DrugTex,
                    action = OpenMenu
                };
            }
        }

        private static bool CanOrder(Pawn pawn)
        {
            return pawn.Spawned && pawn.IsColonistPlayerControlled && pawn.Drafted && pawn.inventory != null;
        }

        private static IEnumerable<Thing> UsableDrugs(Pawn pawn)
        {
            return pawn.inventory.GetDrugs().Where(drug => FoodUtility.WillIngestFromInventoryNow(pawn, drug));
        }

        private static Pawn FirstCarrier()
        {
            List<object> selected = Find.Selector.SelectedObjectsListForReading;
            for (int i = 0; i < selected.Count; i++)
            {
                if (selected[i] is Pawn pawn && CanOrder(pawn) && UsableDrugs(pawn).Any())
                {
                    return pawn;
                }
            }

            return null;
        }

        private static void OpenMenu()
        {
            List<Pawn> pawns = Find.Selector.SelectedObjectsListForReading.OfType<Pawn>().Where(CanOrder).ToList();
            List<ThingDef> drugs = pawns.SelectMany(UsableDrugs).Select(drug => drug.def).Distinct().OrderBy(def => def.label).ToList();
            List<FloatMenuOption> options = new List<FloatMenuOption>();
            foreach (ThingDef drug in drugs)
            {
                int count = pawns.Count(pawn => DrugToTake(pawn, drug) != null);
                options.Add(count == 0
                    ? new FloatMenuOption("SquadOrders_TakeDrugAllActive".Translate(drug.LabelCap), null)
                    : new FloatMenuOption("SquadOrders_TakeDrugOption".Translate(drug.LabelCap, count), () => TakeTogether(pawns, drug)));
            }

            if (options.Count > 0)
            {
                Find.WindowStack.Add(new FloatMenu(options));
            }
        }

        private static void TakeTogether(List<Pawn> pawns, ThingDef drug)
        {
            foreach (Pawn pawn in pawns)
            {
                Thing thing = CanOrder(pawn) ? DrugToTake(pawn, drug) : null;
                if (thing != null)
                {
                    FoodUtility.IngestFromInventoryNow(pawn, thing);
                }
            }
        }

        // 이미 약효가 있거나 지금 그 약을 먹는 중이면 null.
        private static Thing DrugToTake(Pawn pawn, ThingDef drug)
        {
            if (DrugEffects.IsActive(pawn, drug)
                || (pawn.CurJobDef == JobDefOf.Ingest && pawn.CurJob.targetA.Thing?.def == drug))
            {
                return null;
            }

            return UsableDrugs(pawn).FirstOrDefault(thing => thing.def == drug);
        }
    }
}