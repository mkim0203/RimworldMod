using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using Verse.AI;

namespace SquadOrders
{
    // 여러 명을 선택하고 무기를 우클릭했을 때 "각자 착용" 메뉴를 추가합니다. 게임이 이 클래스를 자동으로 찾아 등록합니다.
    public class FloatMenuOptionProvider_EquipEach : FloatMenuOptionProvider
    {
        private const string UniqueSuffix = "_Unique";

        protected override bool Drafted => true;
        protected override bool Undrafted => true;
        protected override bool Multiselect => true;
        protected override bool RequiresManipulation => true;

        protected override bool AppliesInt(FloatMenuContext context)
        {
            return context.IsMultiselect;
        }

        public override IEnumerable<FloatMenuOption> GetOptions(FloatMenuContext context)
        {
            HashSet<ThingDef> shown = new HashSet<ThingDef>();
            List<Pawn> pawns = null;
            foreach (Thing clicked in context.ClickedThings)
            {
                if (!IsEquippableWeapon(clicked.def))
                {
                    continue;
                }

                ThingDef baseDef = BaseDefOf(clicked.def);
                if (shown.Contains(baseDef))
                {
                    continue;
                }

                List<ThingDef> family = FamilyOf(baseDef);
                if (!Candidates(family, clicked, context.map).Any())
                {
                    continue;
                }

                if (pawns == null)
                {
                    pawns = context.ValidSelectedPawns.ToList();
                }

                List<Pawn> users = pawns.Where(p => CanUseWeapon(p, baseDef)).ToList();
                if (users.Count == 0)
                {
                    continue;
                }

                shown.Add(baseDef);
                string label = "SquadOrders_EquipEach".Translate(baseDef.label);
                if (baseDef.IsRangedWeapon && users.Any(p => p.story?.traits != null && p.story.traits.HasTrait(TraitDefOf.Brawler)))
                {
                    label += " " + "EquipWarningBrawler".Translate();
                }

                Map map = context.map;
                yield return new FloatMenuOption(label, () => EquipEach(users, baseDef, family, clicked, map));
            }
        }

        private static bool IsEquippableWeapon(ThingDef def)
        {
            // 나무, 맥주처럼 무기로도 쓸 수 있는 자원은 제외합니다.
            return def.IsWeapon && def.stackLimit == 1 && def.HasComp(typeof(CompEquippable));
        }

        // 특제 무기는 "Gun_AssaultRifle_Unique"처럼 별도 Def라서, 이름으로 일반 무기와 묶습니다.
        private static ThingDef BaseDefOf(ThingDef def)
        {
            if (def.defName.EndsWith(UniqueSuffix))
            {
                string baseName = def.defName.Substring(0, def.defName.Length - UniqueSuffix.Length);
                return DefDatabase<ThingDef>.GetNamedSilentFail(baseName) ?? def;
            }

            return def;
        }

        private static List<ThingDef> FamilyOf(ThingDef baseDef)
        {
            List<ThingDef> family = new List<ThingDef> { baseDef };
            ThingDef unique = DefDatabase<ThingDef>.GetNamedSilentFail(baseDef.defName + UniqueSuffix);
            if (unique != null)
            {
                family.Add(unique);
            }

            return family;
        }

        private static IEnumerable<Thing> Candidates(List<ThingDef> family, Thing clicked, Map map)
        {
            foreach (ThingDef def in family)
            {
                foreach (Thing weapon in map.listerThings.ThingsOfDef(def))
                {
                    if (weapon.Spawned
                        && !weapon.IsForbidden(Faction.OfPlayer)
                        && !weapon.Position.Fogged(map)
                        && (weapon == clicked || InSearchArea(weapon, map))
                        && !weapon.IsBurning())
                    {
                        yield return weapon;
                    }
                }
            }
        }

        internal static bool InSearchArea(Thing weapon, Map map)
        {
            return StoreUtility.IsInAnyStorage(weapon)
                || (SquadOrdersMod.Settings.useHomeArea && map.areaManager.Home[weapon.Position]);
        }

        private static bool CanUseWeapon(Pawn pawn, ThingDef def)
        {
            return pawn.equipment != null
                && !pawn.WorkTagIsDisabled(WorkTags.Violent)
                && !(def.IsRangedWeapon && pawn.WorkTagIsDisabled(WorkTags.Shooting));
        }

        private static bool CanTake(Pawn pawn, Thing weapon)
        {
            // 결속 무기는 착용하면 되돌릴 수 없어 확인 창이 필요하므로 단체 착용에서는 제외합니다.
            return EquipmentUtility.CanEquip(weapon, pawn)
                && (!pawn.IsQuestLodger() || EquipmentUtility.QuestLodgerCanEquip(weapon, pawn))
                && !EquipmentUtility.AlreadyBondedToWeapon(weapon, pawn)
                && EquipmentUtility.GetPersonaWeaponConfirmationText(weapon, pawn).NullOrEmpty()
                && pawn.CanReserveAndReach(weapon, PathEndMode.ClosestTouch, Danger.Deadly, 1, -1, null, true);
        }

        private static int QualityOf(Thing weapon)
        {
            return weapon.TryGetQuality(out QualityCategory quality) ? (int)quality : -1;
        }

        // 기술이 높은 정착민부터 가장 높은 등급을 받고, 등급이 같으면 가까운 무기를 받습니다.
        private static void EquipEach(List<Pawn> users, ThingDef baseDef, List<ThingDef> family, Thing clicked, Map map)
        {
            SkillDef skill = baseDef.IsRangedWeapon ? SkillDefOf.Shooting : SkillDefOf.Melee;
            List<Thing> remaining = Candidates(family, clicked, map).ToList();
            int ordered = 0;
            int shortage = 0;
            foreach (Pawn pawn in users
                .Where(p => p.Spawned && p.Map == map && !p.Downed)
                .OrderByDescending(p => p.skills?.GetSkill(skill)?.Level ?? 0))
            {
                Thing current = pawn.equipment.Primary;
                bool hasSame = current != null && family.Contains(current.def);
                int currentQuality = hasSame ? QualityOf(current) : int.MinValue;

                Thing best = remaining
                    .Where(w => QualityOf(w) > currentQuality)
                    .OrderByDescending(QualityOf)
                    .ThenBy(w => w.Position.DistanceToSquared(pawn.Position))
                    .FirstOrDefault(w => CanTake(pawn, w));
                if (best == null)
                {
                    if (!hasSame)
                    {
                        shortage++;
                    }

                    continue;
                }

                remaining.Remove(best);
                if (pawn.jobs.TryTakeOrderedJob(JobMaker.MakeJob(JobDefOf.Equip, best), JobTag.Misc))
                {
                    ordered++;
                    FleckMaker.Static(best.DrawPos, map, FleckDefOf.FeedbackEquip);
                }
            }

            if (shortage > 0)
            {
                Messages.Message("SquadOrders_EquipShortage".Translate(baseDef.label, shortage), MessageTypeDefOf.CautionInput, false);
            }
            else if (ordered == 0)
            {
                Messages.Message("SquadOrders_EquipNothingBetter".Translate(baseDef.label), MessageTypeDefOf.RejectInput, false);
            }
        }
    }
}