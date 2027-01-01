using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace NomadVillage
{
    // 지도자가 파는 물건은 자기 짐이 아니라 마을 창고의 물건과 가축입니다.
    [HarmonyPatch(typeof(Pawn_TraderTracker), nameof(Pawn_TraderTracker.Goods), MethodType.Getter)]
    public static class Patch_TraderTracker_Goods
    {
        public static bool Prefix(Pawn ___pawn, ref IEnumerable<Thing> __result)
        {
            LordJob_NomadVillage camp = NomadUtility.JobOf(___pawn);
            if (camp == null)
            {
                return true;
            }

            __result = camp.TradeGoods(___pawn);
            return false;
        }
    }

    // 산 물건은 지도자 곁에 내려놓고, 유목민이 도로 가져가지 않게 표시합니다. 동물은 게임 방식대로 넘깁니다.
    [HarmonyPatch(typeof(Pawn_TraderTracker), nameof(Pawn_TraderTracker.GiveSoldThingToPlayer))]
    public static class Patch_TraderTracker_GiveSoldThingToPlayer
    {
        public static bool Prefix(Pawn ___pawn, Thing toGive, int countToGive, Pawn playerNegotiator)
        {
            LordJob_NomadVillage camp = NomadUtility.JobOf(___pawn);
            if (camp == null || toGive is Pawn)
            {
                return true;
            }

            Village village = camp.Village;
            IntVec3 cell = village.Contains(___pawn.Position) ? camp.Yard : ___pawn.Position;
            Thing thing = toGive.SplitOff(countToGive);
            thing.PreTraded(TradeAction.PlayerBuys, playerNegotiator, ___pawn);
            if (!GenPlace.TryPlaceThing(thing, cell, ___pawn.Map, ThingPlaceMode.Near, (t, n) => village.MarkSold(t), c => !village.Contains(c)))
            {
                GenPlace.TryPlaceThing(thing, ___pawn.Position, ___pawn.Map, ThingPlaceMode.Near, (t, n) => village.MarkSold(t));
            }

            return false;
        }
    }

    // 죽거나 쓰러지거나 옷을 벗길 때 짐이 떨어지는 곳은 모두 이 메서드를 거칩니다. 귀중품은 떨어뜨리지 않고 동료가 챙깁니다.
    // 이미 맵을 빠져나간 동료도 받을 수 있고, 아무도 남지 않았으면 사라집니다.
    [HarmonyPatch(typeof(Pawn_InventoryTracker), nameof(Pawn_InventoryTracker.DropAllNearPawn))]
    public static class Patch_InventoryTracker_DropAllNearPawn
    {
        public static void Prefix(Pawn_InventoryTracker __instance)
        {
            Pawn pawn = __instance.pawn;
            if (pawn?.Faction?.def != NomadDefOf.NomadVillage_Faction || !__instance.innerContainer.Any(NomadUtility.IsValuable))
            {
                return;
            }

            Map map = pawn.MapHeld;
            Pawn heir = GameComponent_NomadVillage.Instance?.group.Everyone
                .Where(p => p != null && p != pawn && p.RaceProps.Humanlike && !p.Dead && !p.Destroyed && p.HostFaction == null && p.Faction == pawn.Faction)
                .OrderBy(p => p.Downed).ThenByDescending(p => p.MapHeld == map).FirstOrDefault();
            NomadUtility.HandOverValuables(pawn, heir);
        }
    }

    // 판 물건은 지도자가 받아 두었다가 창고에 넣습니다. 동물은 게임 방식대로 무리에 들어갑니다.
    [HarmonyPatch(typeof(Pawn_TraderTracker), nameof(Pawn_TraderTracker.GiveSoldThingToTrader))]
    public static class Patch_TraderTracker_GiveSoldThingToTrader
    {
        public static bool Prefix(Pawn ___pawn, Thing toGive, int countToGive, Pawn playerNegotiator)
        {
            if (NomadUtility.JobOf(___pawn) == null || toGive is Pawn)
            {
                return true;
            }

            Thing thing = toGive.SplitOff(countToGive);
            thing.PreTraded(TradeAction.PlayerSells, playerNegotiator, ___pawn);
            if (!___pawn.inventory.innerContainer.TryAdd(thing))
            {
                thing.Destroy();
            }

            return false;
        }

        public static void Postfix(Pawn ___pawn, Thing toGive)
        {
            if (toGive is Pawn animal)
            {
                NomadUtility.JobOf(___pawn)?.AddToGroup(animal);
            }
        }
    }
}