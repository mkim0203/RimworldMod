using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;

namespace FrontierRaids
{
    // 패치 대상: PawnGroupMakerUtility.TryGetRandomPawnGroupMaker (세력 편성 중 하나를 commonality 가중치로 고르는 메서드)
    // 이유 (2026-12-20 사용자 요청): 습격 2(사격 전문가)에 근접 전용 편성, 습격 3(근접 전문가)에 원거리 전용 편성이 뽑히지 않게.
    // → requiredGroup 조건이 켜진 동안, 고른 편성이 조건에 맞지 않으면 조건에 맞는 편성 중에서
    //   게임과 같은 방식(commonality 가중치)으로 다시 고릅니다. 맞는 편성이 하나도 없으면 원래 고른 편성을 그대로 둡니다.
    [HarmonyPatch(typeof(PawnGroupMakerUtility), nameof(PawnGroupMakerUtility.TryGetRandomPawnGroupMaker))]
    public static class Patch_PawnGroupMakerUtility_TryGetRandomPawnGroupMaker
    {
        public static Func<PawnGroupMaker, bool> requiredGroup;

        public static void Postfix(PawnGroupMakerParms parms, ref PawnGroupMaker __1, ref bool __result)
        {
            Func<PawnGroupMaker, bool> filter = requiredGroup;
            if (filter == null || !__result || __1 == null || parms?.faction?.def?.pawnGroupMakers == null || filter(__1))
            {
                return;
            }

            if (parms.faction.def.pawnGroupMakers
                .Where(g => g.kindDef == parms.groupKind && g.CanGenerateFrom(parms) && filter(g))
                .TryRandomElementByWeight(g => g.commonality, out PawnGroupMaker chosen))
            {
                __1 = chosen;
            }
        }

        // 편성에 원거리 무기를 드는 폰 종류가 있는지 / 근접 무기나 맨손인 폰 종류가 있는지.
        public static bool HasRangedKind(PawnGroupMaker group) => group.options != null && group.options.Any(o => KindUses(group, o.kind, true));

        public static bool HasMeleeKind(PawnGroupMaker group) => group.options != null && group.options.Any(o => KindUses(group, o.kind, false));

        private static bool KindUses(PawnGroupMaker group, PawnKindDef kind, bool ranged)
        {
            if (kind == null || !kind.RaceProps.Humanlike)
            {
                return false;
            }

            List<string> tags = kind.weaponTags;
            if (tags.NullOrEmpty() || kind.weaponMoney.max <= 0f)
            {
                return !ranged; // 무기가 없으면 맨손(근접).
            }

            return DefDatabase<ThingDef>.AllDefsListForReading.Any(d => d.weaponTags != null
                && d.weaponTags.Any(tags.Contains)
                && (ranged ? d.IsRangedWeapon : d.IsMeleeWeapon));
        }
    }
}
