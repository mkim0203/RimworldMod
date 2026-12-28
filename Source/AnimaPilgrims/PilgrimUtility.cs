using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace AnimaPilgrims
{
    [DefOf]
    public static class PilgrimDefOf
    {
        public static IncidentDef AnimaPilgrims_Visit;
        public static FactionDef AnimaPilgrims_Faction;
        public static WorkTypeDef Cooking;
        public static PawnKindDef AnimaPilgrims_Pacifist;
        public static DutyDef AnimaPilgrims_Stay;
        public static DutyDef AnimaPilgrims_Defend;
        public static DutyDef AnimaPilgrims_Carrier;
        public static DutyDef AnimaPilgrims_Chase;
        public static ThoughtDef AnimaPilgrims_WatchedPrayer;
        public static ThoughtDef AnimaPilgrims_WitnessedAscension;
        public static JobDef AnimaPilgrims_Unload;
        public static JobDef AnimaPilgrims_Build;
        public static JobDef AnimaPilgrims_Clean;
        public static JobDef AnimaPilgrims_PlaceBed;
        public static JobDef AnimaPilgrims_PackBed;
        public static JobDef AnimaPilgrims_Forage;
        public static JobDef AnimaPilgrims_Hunt;
        public static JobDef AnimaPilgrims_PickUp;
        public static JobDef AnimaPilgrims_Store;
        public static JobDef AnimaPilgrims_Butcher;
        public static JobDef AnimaPilgrims_Cook;
        public static JobDef AnimaPilgrims_Pray;
        public static JobDef AnimaPilgrims_Light;
        public static JobDef AnimaPilgrims_Ritual;
        public static JobDef AnimaPilgrims_Finale;
        public static JobDef AnimaPilgrims_Attend;
        public static JobDef AnimaPilgrims_Care;
        public static JobDef AnimaPilgrims_Rescue;
        public static JobDef AnimaPilgrims_BurnTree;
        public static JobDef AnimaPilgrims_Bury;
        public static JobDef AnimaPilgrims_GravePray;
        public static LetterDef AnimaPilgrims_JoinLetter;
        public static HediffDef AnimaPilgrims_Blessing;
        public static AbilityDef SolarPinhole;
        public static ThingDef RawBerries;
        public static ThingDef Plant_Bush;
        public static ThingDef Apparel_RobeRoyal;
        public static ThingDef Apparel_VestRoyal;
        public static ThingDef Apparel_Corset;
        public static ThingDef Apparel_ShirtRuffle;
        public static ThingDef Apparel_Pants;
        public static ThingDef Apparel_TribalA;
        public static ThingDef Apparel_Cape;
        public static ThingDef WoolMuffalo;
        public static ThingDef WoolMegasloth;

        static PilgrimDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(PilgrimDefOf));
        }
    }

    public static class PilgrimUtility
    {
        public static bool TryFire(Map map)
        {
            IncidentDef def = PilgrimDefOf.AnimaPilgrims_Visit;
            IncidentParms parms = StorytellerUtility.DefaultParmsNow(def.category, map);
            parms.forced = true;
            return def.Worker.TryExecute(parms);
        }

        // 설정 창 버튼과 개발자 모드에서 바로 부를 때. 결과를 화면에 알립니다.
        public static void TryFireWithMessage(Map map)
        {
            bool fired = TryFire(map);
            Messages.Message((fired ? "AnimaPilgrims_Fired" : "AnimaPilgrims_FireFailed").Translate(),
                fired ? MessageTypeDefOf.NeutralEvent : MessageTypeDefOf.RejectInput, false);
        }

        public static LordJob_AnimaPilgrims JobOf(Pawn pawn)
        {
            return pawn.GetLord()?.LordJob as LordJob_AnimaPilgrims;
        }

        public static IEnumerable<LordJob_AnimaPilgrims> JobsOn(Map map)
        {
            return map.lordManager.lords.Select(l => l.LordJob).OfType<LordJob_AnimaPilgrims>();
        }

        // 순례자 무리는 하나뿐이므로 다른 맵에 와 있어도 새로 오지 않습니다.
        public static bool AnyVisit => Find.Maps.Any(m => JobsOn(m).Any());

        public static Thing FindTree(Map map)
        {
            ThingDef def = ThingDefOf.Plant_TreeAnima;
            return def == null ? null : map.listerThings.ThingsOfDef(def).FirstOrDefault(t => t.Spawned && !t.Position.Fogged(map));
        }

        public static Faction GetFaction()
        {
            FactionDef def = PilgrimDefOf.AnimaPilgrims_Faction;
            Faction faction = Find.FactionManager.FirstFactionOfDef(def);
            if (faction == null)
            {
                faction = FactionGenerator.NewGeneratedFaction(new FactionGeneratorParms(def, UsesIdeo ? IdeoParms(def) : default, true));
                Find.FactionManager.Add(faction);
            }

            EnsureIdeo(faction);
            return faction;
        }

        // 새 순례자의 이종족: 바이오테크의 일반인과 이종족 중 같은 확률로 고릅니다(다른 DLC·모드 것은 제외). 바이오테크가 없으면 null(기본 인간).
        // 무작위 생성에서 빼 둔 특수 이종족(factionlessGenerationWeight 0, 생귀오파지)은 나오지 않습니다.
        public static XenotypeDef RandomXenotype()
        {
            return ModsConfig.BiotechActive
                && DefDatabase<XenotypeDef>.AllDefs.Where(x => x.modContentPack != null
                    && x.modContentPack.PackageId.EqualsIgnoreCase(ModContentPack.BiotechModPackageId) && x.factionlessGenerationWeight > 0f).TryRandomElement(out XenotypeDef xenotype) ? xenotype : null;
        }

        // 전투를 못 하는 이종족(하이메이트). 부족 병종은 전투가 필수라 게임이 만들지 못하므로 무기 없는 전용 병종(AnimaPilgrims_Pacifist)으로 만듭니다.
        public static bool Pacifist(XenotypeDef xenotype)
        {
            return xenotype != null && xenotype.genes.Any(g => (g.disabledWorkTags & WorkTags.Violent) != WorkTags.None);
        }

        // ---- 사상 (이데올로기) ----

        private static bool UsesIdeo => ModsConfig.IdeologyActive && !Find.IdeoManager.classicMode;

        // FactionDef에 적은 고정 사상(Animist 구조 + Tree connection)을 만드는 값.
        private static IdeoGenerationParms IdeoParms(FactionDef def)
        {
            return new IdeoGenerationParms(def, forcedMemes: def.forcedMemes, fixedIdeo: true, name: def.ideoName,
                description: def.ideoDescription);
        }

        // 이 기능이 없던 저장파일에서 만들어진 세력은 무작위 사상을 갖고 있으므로 한 번 바꿉니다. 맵에 있는 순례자도 함께 바꿉니다.
        public static void EnsureIdeo(Faction faction)
        {
            FactionDef def = faction.def;
            if (!UsesIdeo || faction.ideos == null || def.forcedMemes.NullOrEmpty()
                || (faction.ideos.PrimaryIdeo != null && def.forcedMemes.All(faction.ideos.PrimaryIdeo.HasMeme)))
            {
                return;
            }

            faction.ideos.ChooseOrGenerateIdeo(IdeoParms(def));
            foreach (Pawn pawn in Find.Maps.SelectMany(m => m.mapPawns.SpawnedPawnsInFaction(faction)).Where(p => p.RaceProps.Humanlike).ToList())
            {
                pawn.ideo?.SetIdeo(faction.ideos.PrimaryIdeo);
            }
        }

        public static void SetPlayerRelation(Faction faction, FactionRelationKind kind)
        {
            Faction player = Faction.OfPlayer;
            if (faction.RelationKindWith(player) == kind)
            {
                return;
            }

            faction.SetRelationDirect(player, kind, false, null, null);
            if (faction.RelationKindWith(player) != kind)
            {
                faction.SetRelation(new FactionRelation(player, kind) { baseGoodwill = kind == FactionRelationKind.Hostile ? -100 : 0 });
                foreach (Map map in Find.Maps)
                {
                    map.attackTargetsCache.Notify_FactionHostilityChanged(faction, player);
                }
            }
        }

        // 순례자가 짐으로 가져오는 침낭.
        public static Thing MakePackedBed()
        {
            ThingDef leather = DefDatabase<ThingDef>.GetNamedSilentFail("Leather_Plain") ?? ThingDefOf.Cloth;
            return ThingMaker.MakeThing(ThingDefOf.Bedroll, leather).TryMakeMinified();
        }

        // ---- 식량 ----

        // 먹을 수 있는 것 전부(날것 포함, 사람 고기 제외).
        public static bool IsEdible(Pawn pawn, Thing t)
        {
            return t.def.IsNutritionGivingIngestible && !t.def.IsDrug && !(t is Corpse) && t.def.ingestible.sourceDef?.race?.Humanlike != true
                && pawn.WillEat(t);
        }

        // 조리하지 않고 먹는 음식(식사, 페미컨 등).
        public static bool IsReadyFood(Pawn pawn, Thing t)
        {
            return IsEdible(pawn, t) && !IsRaw(t);
        }

        // 모닥불에서 요리할 재료: 날고기, 열매, 채소, 알.
        public static bool IsRaw(Thing t)
        {
            IngestibleProperties food = t.def.ingestible;
            return food != null && (food.preferability == FoodPreferability.RawBad || food.preferability == FoodPreferability.RawTasty)
                && (food.foodType & (FoodTypeFlags.Meat | FoodTypeFlags.VegetableOrFruit | FoodTypeFlags.AnimalProduct)) != 0;
        }

        // 먹을 것을 뒤져 볼 만한 야생 덤불.
        public static bool IsForageBush(Plant p, float minGrowth)
        {
            return !p.sown && p.def == PilgrimDefOf.Plant_Bush && p.Growth >= minGrowth;
        }

        public static bool IsRawMeat(Thing t)
        {
            return t.def.IsMeat;
        }

        public static float Nutrition(Pawn holder, System.Func<Thing, bool> filter)
        {
            return holder.inventory.innerContainer.Where(filter).Sum(t => t.GetStatValue(StatDefOf.Nutrition) * t.stackCount);
        }
    }

    // 집 설계도의 한 칸. remove면 짓지 않고 치웁니다(집을 넓힐 때 옛 벽·모닥불).
    public class PlanItem : IExposable
    {
        public ThingDef def;
        public ThingDef stuff;
        public IntVec3 cell;
        public bool done;
        public bool remove;

        public int WoodCost => remove ? 0 : def.CostListAdjusted(stuff).Where(c => c.thingDef == ThingDefOf.WoodLog).Sum(c => c.count);

        public void ExposeData()
        {
            Scribe_Defs.Look(ref def, "def");
            Scribe_Defs.Look(ref stuff, "stuff");
            Scribe_Values.Look(ref cell, "cell");
            Scribe_Values.Look(ref done, "done");
            Scribe_Values.Look(ref remove, "remove");
        }
    }

    // 순례자가 마지막으로 머문 집의 자리와 그때의 영혼나무 위치. 집이 다 부서져도 다음 순례자가 같은 자리에 다시 짓게 합니다.
    public class MapComponent_PilgrimHouse : MapComponent
    {
        public CellRect house;
        public IntVec3 tree = IntVec3.Invalid;

        public MapComponent_PilgrimHouse(Map map) : base(map)
        {
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref house, "house");
            Scribe_Values.Look(ref tree, "tree", IntVec3.Invalid);
        }
    }

    // 집 자리 찾기와 설계. 안쪽 세로 8칸: 침낭 2줄(위·아래) + 가운데 4칸에 식탁·의자·모닥불. 가로는 인원에 맞춰 늘어납니다.
    public static class PilgrimHouse
    {
        public const int MaxPeople = 20;
        private const float MaxTreeDistance = 90f;
        private const int InnerHeight = 8;
        private const int YardDepth = 4; // 문(왼쪽 벽) 바깥 짐 자리

        // 영혼나무의 인공 건물 감점 반경(게임 Def 값)보다 1칸 바깥.
        private static float MinTreeDistance(Thing tree)
        {
            float radius = tree.def.GetCompProperties<CompProperties_MeditationFocus>()?.offsets.OfType<FocusStrengthOffset_ArtificialBuildings>()
                .Select(o => o.radius).DefaultIfEmpty(0f).Max() ?? 0f;
            return radius + 1f;
        }

        private static float TreeDistance(CellRect rect, Thing tree)
        {
            return rect.ClosestCellTo(tree.Position).DistanceTo(tree.Position);
        }

        private static int InnerWidth(int people)
        {
            return Mathf.Max(5, Mathf.CeilToInt(people / 2f));
        }

        public static bool TryFindSite(Map map, Thing tree, int people, out CellRect rect)
        {
            int width = InnerWidth(people) + 2;
            int height = InnerHeight + 2;
            int fullWidth = Mathf.Max(width, InnerWidth(MaxPeople) + 2); // 나중에 가장 크게 넓혀도 나무에 영향을 주지 않을 자리
            float minDistance = MinTreeDistance(tree);
            rect = default;
            float best = float.MaxValue;
            CellRect area = CellRect.CenteredOn(tree.Position, (int)MaxTreeDistance).ClipInsideRect(CellRect.WholeMap(map).ContractedBy(12));
            TraverseParms walk = TraverseParms.For(TraverseMode.PassDoors);
            for (int x = area.minX; x + width - 1 <= area.maxX; x++)
            {
                for (int z = area.minZ; z + height - 1 <= area.maxZ; z++)
                {
                    CellRect candidate = new CellRect(x, z, width, height);
                    float distance = TreeDistance(candidate, tree);
                    if (TreeDistance(new CellRect(x, z, fullWidth, height), tree) < minDistance || distance >= best || distance > MaxTreeDistance || !SiteClear(map, candidate))
                    {
                        continue;
                    }

                    if (map.reachability.CanReach(candidate.CenterCell, tree, PathEndMode.Touch, walk)
                        && map.reachability.CanReachMapEdge(candidate.CenterCell, walk))
                    {
                        best = distance;
                        rect = candidate;
                    }
                }
            }

            return best < float.MaxValue;
        }

        private static bool SiteClear(Map map, CellRect rect)
        {
            // 집 둘레 1칸과 문 앞 짐 자리도 비어 있어야 문과 짐 자리가 막히지 않습니다.
            return CellsClear(map, WithYard(rect));
        }

        private static bool CellsClear(Map map, CellRect needed, bool allowItems = false)
        {
            foreach (IntVec3 c in needed)
            {
                if (!c.InBounds(map) || c.Fogged(map) || c.Roofed(map) || map.zoneManager.ZoneAt(c) != null || map.areaManager.Home[c]
                    || c.GetTerrain(map).IsWater || !c.SupportsStructureType(map, ThingDefOf.Wall.terrainAffordanceNeeded))
                {
                    return false;
                }

                foreach (Thing t in c.GetThingList(map))
                {
                    if (t is Pawn || (allowItems && t.def.category == ThingCategory.Item) || t.def.category == ThingCategory.Filth || t.def.category == ThingCategory.Ethereal || t.def.category == ThingCategory.Mote)
                    {
                        continue;
                    }

                    // 보통 풀·나무는 집을 지으며 치웁니다. 심은 작물과 특별한 나무는 피합니다.
                    if (!(t is Plant plant) || plant.sown || plant.def.plant.treeCategory == TreeCategory.Super)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        // 영혼나무 위치가 그대로면, 얼마나 부서졌든 지난번 집 자리를 다시 씁니다. 플레이어가 차지했거나 넓힐 자리가 없으면 쓰지 않습니다.
        public static bool TryFindRemembered(Map map, Thing tree, int people, out CellRect rect, out CellRect old)
        {
            rect = default;
            old = default;
            MapComponent_PilgrimHouse last = map.GetComponent<MapComponent_PilgrimHouse>();
            if (last == null || last.tree != tree.Position || !Unclaimed(map, last.house) || !TryFit(map, tree, last.house, people, out CellRect wide))
            {
                return false;
            }

            TraverseParms walk = TraverseParms.For(TraverseMode.PassDoors);
            IntVec3 door = new IntVec3(wide.minX, 0, wide.minZ + 4);
            if (!map.reachability.CanReach(door, tree, PathEndMode.Touch, walk) || !map.reachability.CanReachMapEdge(door, walk))
            {
                return false;
            }

            rect = wide;
            old = last.house;
            return true;
        }

        // 옛 집을 이번 인원에 맞춥니다. 모든 칸이 영혼나무의 감점 반경 밖에 있어야 합니다.
        // 그대로(모자라면 동쪽으로 넓혀) 쓸 수 없으면, 필요한 크기로 줄이거나 서쪽·동쪽으로 가장 조금 옮긴 자리를 고릅니다.
        private static bool TryFit(Map map, Thing tree, CellRect old, int people, out CellRect rect)
        {
            int needed = InnerWidth(people) + 2;
            rect = new CellRect(old.minX, old.minZ, Mathf.Max(old.Width, needed), old.Height);
            if (Fits(map, tree, old, rect))
            {
                return true;
            }

            for (int shift = 0; shift < old.Width; shift++)
            {
                rect = new CellRect(old.minX - shift, old.minZ, needed, old.Height);
                if (Fits(map, tree, old, rect))
                {
                    return true;
                }

                rect = new CellRect(old.minX + shift, old.minZ, needed, old.Height);
                if (Fits(map, tree, old, rect))
                {
                    return true;
                }
            }

            return false;
        }

        // 옛 집과 그 둘레가 아닌 새 칸만 비어 있는지 봅니다. 바닥에 떨어진 물건은 지으면서 옆으로 옮겨지므로 막지 않습니다.
        private static bool Fits(Map map, Thing tree, CellRect old, CellRect rect)
        {
            if (TreeDistance(rect, tree) < MinTreeDistance(tree))
            {
                return false;
            }

            CellRect used = WithYard(old);
            return WithYard(rect).Cells.All(c => used.Contains(c) || CellsClear(map, CellRect.SingleCell(c), true));
        }

        private static CellRect WithYard(CellRect rect)
        {
            CellRect all = rect.ExpandedBy(1);
            all.minX -= YardDepth;
            return all;
        }

        // 이전 순례자가 남긴 집 찾기: 나무 식탁·문·동쪽 벽의 위치가 이 모드의 설계와 맞는 집.
        // 이번 인원에 맞출 수 있는(TryFit) 집만 고르고, 플레이어가 차지한 집은 쓰지 않습니다.
        public static bool TryFindExisting(Map map, Thing tree, int people, out CellRect rect, out CellRect oldRect)
        {
            rect = default;
            oldRect = default;
            float best = MaxTreeDistance;
            bool found = false;
            TraverseParms walk = TraverseParms.For(TraverseMode.PassDoors);
            foreach (Thing table in map.listerThings.ThingsOfDef(ThingDefOf.Table2x2c))
            {
                IntVec3 door = new IntVec3(table.Position.x - 2, 0, table.Position.z);
                if (table.Stuff != ThingDefOf.WoodLog || !door.InBounds(map) || door.GetFirstThing(map, ThingDefOf.Door) == null)
                {
                    continue;
                }

                int width = 0;
                for (int w = 7; w <= 12 && width == 0; w++)
                {
                    IntVec3 c = new IntVec3(door.x + w - 1, 0, door.z);
                    if (c.InBounds(map) && c.GetFirstThing(map, ThingDefOf.Wall) != null)
                    {
                        width = w;
                    }
                }

                CellRect old = new CellRect(door.x, door.z - 4, width, InnerHeight + 2);
                if (width == 0 || !StillPilgrimHouse(map, old) || !TryFit(map, tree, old, people, out CellRect wide))
                {
                    continue;
                }

                float distance = TreeDistance(old, tree);
                if (distance <= best && map.reachability.CanReach(door, tree, PathEndMode.Touch, walk) && map.reachability.CanReachMapEdge(door, walk))
                {
                    best = distance;
                    rect = wide;
                    oldRect = old;
                    found = true;
                }
            }

            return found;
        }

        private static bool StillPilgrimHouse(Map map, CellRect rect)
        {
            if (!Unclaimed(map, rect))
            {
                return false;
            }

            List<IntVec3> edge = rect.EdgeCells.Distinct().ToList();
            return edge.Count(c => c.GetFirstThing(map, ThingDefOf.Wall) != null) * 2 >= edge.Count;
        }

        // 플레이어의 구역·생활 구역·건물이나 다른 건물이 없는 자리.
        private static bool Unclaimed(Map map, CellRect rect)
        {
            if (!rect.InBounds(map))
            {
                return false;
            }

            foreach (IntVec3 c in rect)
            {
                if (map.zoneManager.ZoneAt(c) != null || map.areaManager.Home[c])
                {
                    return false;
                }

                foreach (Thing t in c.GetThingList(map))
                {
                    if (t is Building && ((t.Faction != null && t.Faction.def != PilgrimDefOf.AnimaPilgrims_Faction) || !IsHousePart(t.def)))
                    {
                        return false;
                    }

                    if (t is Blueprint || t is Frame)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static bool IsHousePart(ThingDef def)
        {
            return def == ThingDefOf.Wall || def == ThingDefOf.Door || def == ThingDefOf.Table2x2c || def == ThingDefOf.Stool
                || def == ThingDefOf.Campfire || def == ThingDefOf.Bedroll;
        }

        // 이미 있는 부분은 다 지은 것으로 표시하고, 새 설계와 맞지 않는 옛 부분은 먼저 치우게 합니다. 옛 집(old)에서 새 집 밖이 된 부분은 침낭까지 치웁니다.
        public static void MarkExisting(Map map, CellRect rect, CellRect old, List<PlanItem> plan)
        {
            plan.RemoveAll(p => p.remove);
            foreach (PlanItem item in plan)
            {
                item.done = item.cell.GetThingList(map).Any(t => t.def == item.def && t.Position == item.cell);
            }

            List<PlanItem> removals = new List<PlanItem>();
            foreach (IntVec3 c in rect.Cells.Union(old.Cells))
            {
                foreach (Thing t in c.GetThingList(map))
                {
                    if (t is Building && t.Position == c && t.Faction != Faction.OfPlayer && (t.def != ThingDefOf.Bedroll || !rect.Contains(c)) && IsHousePart(t.def)
                        && !plan.Any(p => p.cell == c && p.def == t.def))
                    {
                        removals.Add(new PlanItem { def = t.def, cell = c, remove = true });
                    }
                }
            }

            plan.InsertRange(0, removals);
        }

        public static void MakePlan(CellRect rect, int people, List<PlanItem> plan, List<IntVec3> beds)
        {
            ThingDef wood = ThingDefOf.WoodLog;
            CellRect inner = rect.ContractedBy(1);
            IntVec3 door = new IntVec3(rect.minX, 0, inner.minZ + 3);
            Add(plan, ThingDefOf.Door, wood, door);
            foreach (IntVec3 c in rect.EdgeCells.Distinct())
            {
                if (c != door)
                {
                    Add(plan, ThingDefOf.Wall, wood, c);
                }
            }

            AddTable(plan, inner, 1);
            if (inner.Width >= 8)
            {
                AddTable(plan, inner, 4);
            }

            Add(plan, ThingDefOf.Campfire, null, new IntVec3(inner.maxX, 0, inner.minZ + 3));

            for (int i = 0; i < people; i++)
            {
                beds.Add(new IntVec3(inner.minX + i / 2, 0, i % 2 == 0 ? inner.minZ : inner.maxZ - 1));
            }
        }

        private static void AddTable(List<PlanItem> plan, CellRect inner, int column)
        {
            int x = inner.minX + column;
            Add(plan, ThingDefOf.Table2x2c, ThingDefOf.WoodLog, new IntVec3(x, 0, inner.minZ + 3));
            for (int i = 0; i < 2; i++)
            {
                Add(plan, ThingDefOf.Stool, ThingDefOf.WoodLog, new IntVec3(x + i, 0, inner.minZ + 2));
                Add(plan, ThingDefOf.Stool, ThingDefOf.WoodLog, new IntVec3(x + i, 0, inner.minZ + 5));
            }
        }

        private static void Add(List<PlanItem> plan, ThingDef def, ThingDef stuff, IntVec3 cell)
        {
            plan.Add(new PlanItem { def = def, stuff = def.MadeFromStuff ? stuff : null, cell = cell });
        }
    }
}
