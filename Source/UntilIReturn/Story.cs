// 스포일러 주의: 이야기 전체의 진행이 들어 있습니다.
using System.Collections.Generic;
using System.Linq;
using AnimaPilgrims;
using FrontierRaids;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace UntilIReturn
{
    public enum Phase
    {
        Waiting,  // 시작 전
        Claims,   // 사람들이 상자를 찾아옴
        Vigil,    // 주인이 상자 곁을 지키는 밤
        Dawn,     // 마지막 선택
        Lost,     // 남이 상자를 가져감
        Recovery, // 상자를 든 습격대가 와 있음
        Bereft,   // 상자를 영영 잃음
        Settled,  // 주인과 상자가 정착함
        Epilogue,
        Growing,  // 2~3년 차(StoryYears.cs)
        Arriving, // 심부름꾼이 걸어오는 중(StoryScenes.cs)
        Done
    }

    public enum DawnChoice
    {
        Go,
        Stay,
        Tree
    }

    public enum BoxPlace
    {
        OnMap,
        WithPlayer, // 상단·수송기 등
        Carried,    // 남이 들고 맵 위에 있음
        Taken,      // 남이 들고 맵을 떠남
        Gone
    }

    public partial class Story : GameComponent
    {
        private const int Day = GenDate.TicksPerDay;
        private const int VigilTicks = 45000;     // 18시간
        private const int VigilRaidTicks = 20000; // 8시간
        private const float CalmRadius = 9.9f;

        // 상자를 노리는 무리가 쓸 변경계 습격. 켜져 있고 DLC가 맞는 것 중에서 고르고, 없으면 기본 습격.
        private static readonly string[] RaidNames =
        {
            "FrontierRaid_UniqueWeapon", "FrontierRaid_ShootingSpecialist", "FrontierRaid_MeleeSpecialist", "FrontierRaid_TurretPack"
        };

        public Phase phase = Phase.Waiting;
        public SealedBox box;
        public Cry cry;
        public Cry falseCry;
        public Pawn stranger;
        public int offer;
        public int ownerVisits;

        private int partIndex;
        private int traitIndex;
        private Pawn courier;
        private bool courierSpoke;
        private bool elderSpoke;
        private bool pilgrimsCalled;
        private Pawn owner;
        private bool ownerGone;
        private bool calmNoticed;
        private bool warned;
        private bool boxForeign;
        private bool strangerActive;
        private bool refusalCounted;
        private bool forced;
        private Role strangerRole;
        private List<Role> queue = new List<Role>();
        private Faction collectors;
        private int nextTick = -1;
        private int raidTick = -1;
        private int deadline = -1;
        private int stageTick = -1;
        private int griefTick = -1;

        public Story(Game game)
        {
        }

        public static Story Current => Verse.Current.Game?.GetComponent<Story>();

        private static int Now => Find.TickManager.TicksGame;

        public string PartLabel => StrangerMaker.HumanParts[partIndex].Label;

        public bool Restless => deadline > 0 && Now > deadline - Day * 2;

        public bool CanForceOpen => phase == Phase.Claims;

        // ---- 시작 ----

        public bool StartNow()
        {
            Map map = Find.CurrentMap;
            return map != null && map.IsPlayerHome && Begin(map);
        }

        // 심부름꾼이 상자를 안고 걸어 들어옵니다. 쓰러지면 이야기가 시작됩니다(StoryScenes.cs).
        private bool Begin(Map map)
        {
            Reset();
            Faction faction = StrangerMaker.GetFaction(StoryDefOf.UntilIReturn_Wounded);
            StrangerMaker.SetRelation(faction, FactionRelationKind.Neutral);
            courier = StrangerMaker.Generate("Tribal_Hunter", PilgrimUtility.GetFaction(), faction, map);
            if (!StartScene(Scene.Courier, courier, map))
            {
                return false;
            }

            box = (SealedBox)ThingMaker.MakeThing(StoryDefOf.UntilIReturn_Box);
            courier.inventory.innerContainer.TryAdd(box);
            phase = Phase.Arriving;
            return true;
        }

        private void Reset()
        {
            if (owner != null)
            {
                Find.WorldPawns.ForcefullyKeptPawns.Remove(owner);
            }

            ResetYears();
            ResetScenes();
            ambushTick = -1;
            box = null;
            stranger = courier = owner = null;
            courierSpoke = elderSpoke = pilgrimsCalled = ownerGone = calmNoticed = warned = boxForeign = false;
            strangerActive = refusalCounted = forced = false;
            ownerVisits = 0;
            raidTick = deadline = stageTick = griefTick = -1;
            collectors = null;
            cry = (Cry)Rand.Range(0, 3);
            falseCry = (Cry)(((int)cry + Rand.Range(1, 3)) % 3);
            partIndex = StrangerMaker.RandomPart();
            traitIndex = Rand.Range(0, StrangerMaker.Traits.Length);

            // 첫 손님은 주인이 아닙니다.
            List<Role> others = new List<Role> { Role.Mourner, Role.Collector, Role.Buyer }.InRandomOrder().ToList();
            List<Role> rest = new List<Role> { others[1], others[2], Role.Owner }.InRandomOrder().ToList();
            queue = new List<Role> { others[0] };
            queue.AddRange(rest);
        }

        public string NoteText()
        {
            string text = "UntilIReturn_Note".Translate(PartLabel);
            if (courierSpoke)
            {
                text += "\n\n" + CourierWords();
            }

            return elderSpoke ? text + "\n\n" + "UntilIReturn_ElderWords".Translate() : text;
        }

        private string CourierWords()
        {
            return "UntilIReturn_CourierWords".Translate(PartLabel, ("UntilIReturn_Trait_" + StrangerMaker.Traits[traitIndex].name).Translate());
        }

        private static void Send(string key, LetterDef def, LookTargets look, string arg = "", string arg2 = "")
        {
            Find.LetterStack.ReceiveLetter(("UntilIReturn_" + key + "Label").Translate(arg, arg2),
                ("UntilIReturn_" + key + "Text").Translate(arg, arg2), def, look);
        }

        // ---- 진행 ----

        public override void GameComponentTick()
        {
            int now = Now;
            if (now % 60 != 0 || phase == Phase.Done)
            {
                return;
            }

            if (phase == Phase.Waiting)
            {
                if (now % 2400 == 0 && UntilIReturnMod.Settings.enabled)
                {
                    WaitToBegin(now);
                }

                return;
            }

            SceneTick(now);
            if (phase == Phase.Arriving || phase == Phase.Waiting)
            {
                return;
            }

            AmbushTick(now);
            if (act != Act.None)
            {
                YearsTick(now);
            }

            if (phase == Phase.Growing || phase == Phase.Done)
            {
                return;
            }

            if (phase == Phase.Epilogue || phase == Phase.Bereft)
            {
                if (now >= stageTick)
                {
                    Finish();
                }

                return;
            }

            if (phase == Phase.Lost)
            {
                if (now >= stageTick && now % 600 == 0)
                {
                    Retaliate();
                }

                return;
            }

            BoxPlace place = Track();
            if (place == BoxPlace.OnMap && now % 240 == 0 && phase != Phase.Recovery)
            {
                // 시각이 240의 배수일 때만 오므로, 한 시간에 한 번 하는 효과도 그 간격 안에서 한 번만 나옵니다.
                BoxEffects.Tick(cry, Calm(), box.PositionHeld, box.MapHeld, now);
            }

            if (phase != Phase.Recovery)
            {
                StrayTick(place);
            }

            switch (phase)
            {
                case Phase.Claims:
                    ClaimsTick(place, now);
                    break;
                case Phase.Vigil:
                    VigilTick(place, now);
                    break;
                case Phase.Dawn:
                    DawnTick(place, now);
                    break;
                case Phase.Recovery:
                    RecoveryTick(place);
                    break;
                case Phase.Settled:
                    SettledTick(place, now);
                    break;
            }
        }

        private void WaitToBegin(int now)
        {
            if (nextTick < 0)
            {
                // 새 게임은 12~20일째, 이미 진행 중인 게임은 2~5일 뒤.
                nextTick = Mathf.Max(Rand.Range(12 * Day, 20 * Day), now + Rand.Range(2 * Day, 5 * Day));
            }

            if (now < nextTick)
            {
                return;
            }

            Map map = Find.Maps.Where(m => m.IsPlayerHome && m.mapPawns.FreeColonistsSpawnedCount >= 3 && !Threatened(m)).RandomElementWithFallback();
            if (map == null || !Begin(map))
            {
                nextTick = now + Day / 4;
            }
        }

        private static bool Threatened(Map map)
        {
            return GenHostility.AnyHostileActiveThreatToPlayer(map);
        }

        // 상자가 어디 있는지. 남이 든 채 쓰러지면 떨어뜨리게 합니다.
        private BoxPlace Track()
        {
            if (box == null || box.Destroyed)
            {
                return boxForeign ? BoxPlace.Taken : BoxPlace.Gone;
            }

            Pawn holder = ThingOwnerUtility.GetAnyParent<Pawn>(box);
            if (holder != null && holder.Faction != Faction.OfPlayer)
            {
                Map map = holder.MapHeld;
                if (map == null)
                {
                    return BoxPlace.Taken;
                }

                if (holder.Dead || holder.Downed)
                {
                    box.holdingOwner?.TryDrop(box, holder.PositionHeld, map, ThingPlaceMode.Near, out Thing _);
                    box.SetForbidden(false, false);
                    boxForeign = false;
                    return BoxPlace.OnMap;
                }

                boxForeign = true;
                return BoxPlace.Carried;
            }

            boxForeign = false;
            if (box.MapHeld != null)
            {
                return BoxPlace.OnMap;
            }

            return box.ParentHolder != null ? BoxPlace.WithPlayer : BoxPlace.Gone;
        }

        public bool Calm()
        {
            if (owner == null || owner.Dead || !owner.Spawned || box?.MapHeld != owner.Map)
            {
                return false;
            }

            return phase == Phase.Settled || owner.Position.InHorDistOf(box.PositionHeld, CalmRadius);
        }

        // ---- 찾아오는 사람들 ----

        private void ClaimsTick(BoxPlace place, int now)
        {
            if (place == BoxPlace.Taken)
            {
                BeginLost();
                return;
            }

            if (place == BoxPlace.Gone)
            {
                Neglect();
                return;
            }

            CourierTick();
            CheckStranger(now);
            ThiefTick(place);
            if (place != BoxPlace.OnMap || !box.MapHeld.IsPlayerHome)
            {
                return;
            }

            Map map = box.MapHeld;
            ElderTick(map);
            CalmTick();
            if (raidTick > 0 && now >= raidTick)
            {
                raidTick = -1;
                FireRaid(map, 0.85f);
            }

            if (!strangerActive && queue.Count > 0 && now >= nextTick)
            {
                if (forced || Ready(map, nextTick, now))
                {
                    nextTick = now + 2500;
                    if (SendStranger(queue[0], map))
                    {
                        queue.RemoveAt(0);
                    }
                }
            }

            if (!strangerActive && queue.Count == 0)
            {
                DeadlineTick(map, now);
            }
        }

        private void CourierTick()
        {
            if (courierSpoke || courier == null || courier.Dead || !courier.Spawned || !courier.Awake() || courier.InMentalState
                || !(courier.InBed() || !courier.Downed))
            {
                return;
            }

            // 치료를 받아 피가 멎은 뒤에야 입을 엽니다.
            if (courier.health.hediffSet.BleedRateTotal > 0.05f || courier.health.capacities.GetLevel(PawnCapacityDefOf.Consciousness) < 0.3f)
            {
                return;
            }

            courierSpoke = true;
            Find.LetterStack.ReceiveLetter("UntilIReturn_CourierLabel".Translate(courier.LabelShort), CourierWords(), LetterDefOf.NeutralEvent, courier);
        }

        // 진짜 순례자의 장로가 와 있으면 한마디 합니다. 첫 손님이 다녀간 뒤 한 번 방문을 부릅니다.
        private void ElderTick(Map map)
        {
            if (elderSpoke)
            {
                return;
            }

            Pawn elder = PilgrimStory.Current?.Elder;
            if (elder != null && elder.Spawned && elder.Map == map && !elder.Downed && elder.Awake()
                && PilgrimUtility.JobOf(elder) != null && !elder.Position.OnEdge(map) && map.reachability.CanReachColony(elder.Position)
                && Now % 2400 == 0 && Rand.Chance(0.1f))
            {
                elderSpoke = true;
                Find.LetterStack.ReceiveLetter("UntilIReturn_ElderLabel".Translate(elder.LabelShort), "UntilIReturn_ElderWords".Translate(),
                    LetterDefOf.NeutralEvent, elder);
                return;
            }

            if (!pilgrimsCalled && !strangerActive && queue.Count <= 3 && Now > nextTick - 3 * Day)
            {
                pilgrimsCalled = true;
                if (AnimaPilgrimsMod.Settings.enabled && !PilgrimUtility.AnyVisit && !Threatened(map) && PilgrimUtility.FindTree(map) != null)
                {
                    PilgrimUtility.TryFire(map);
                }
            }
        }

        private void CalmTick()
        {
            if (!calmNoticed && Calm())
            {
                calmNoticed = true;
                Messages.Message("UntilIReturn_TickingStops".Translate(), box, MessageTypeDefOf.SilentInput, false);
            }
        }

        private bool SendStranger(Role role, Map map)
        {
            if (!CellFinder.TryFindRandomEdgeCellWith(c => c.Standable(map) && !c.Fogged(map) && map.reachability.CanReachColony(c),
                    map, CellFinder.EdgeRoadChance_Neutral, out IntVec3 entry))
            {
                return false;
            }

            Faction faction = StrangerMaker.GetFaction(StoryDefOf.UntilIReturn_Travelers);
            StrangerMaker.SetRelation(faction, FactionRelationKind.Neutral);
            Pawn pawn = null;
            if (role == Role.Owner)
            {
                if (owner != null && !owner.Dead && !owner.Destroyed && !owner.Discarded)
                {
                    if (owner.Spawned || owner.Faction != faction || !owner.IsWorldPawn())
                    {
                        // 이미 정착지에 있거나 붙잡혀 있습니다.
                        ownerGone = owner.Faction == Faction.OfPlayer || owner.HostFaction != null;
                        return ownerGone;
                    }

                    pawn = owner;
                    Find.WorldPawns.RemovePawn(pawn);
                }
                else
                {
                    Faction wolves = Collectors();
                    pawn = StrangerMaker.Generate("Drifter", wolves != null && wolves.def.defName.Contains("Pirate") ? wolves : null, faction, map);
                    StrangerMaker.Shape(pawn, role, partIndex, traitIndex);
                    owner = pawn;
                }
            }
            else
            {
                bool pilgrim = role != Role.Buyer;
                pawn = StrangerMaker.Generate(pilgrim ? "Tribal_Hunter" : "Villager", pilgrim ? PilgrimUtility.GetFaction() : null, faction, map);
                StrangerMaker.Shape(pawn, role, partIndex, traitIndex);
                if (role == Role.Buyer)
                {
                    StrangerMaker.DressWell(pawn, false);
                }
            }

            GenSpawn.Spawn(pawn, entry, map);
            if (!RCellFinder.TryFindRandomSpotJustOutsideColony(pawn, out IntVec3 spot))
            {
                spot = entry;
            }

            offer = Mathf.RoundToInt(Mathf.Clamp(StorytellerUtility.DefaultThreatPointsNow(map) * 1.5f, 700f, 2500f) / 50f) * 50;
            LordMaker.MakeNewLord(faction, new LordJob_Stranger(role, spot, entry), map, new List<Pawn> { pawn });
            stranger = pawn;
            strangerRole = role;
            strangerActive = true;
            refusalCounted = forced = calmNoticed = false;
            Send(role == Role.Buyer ? "Merchant" : role == Role.Owner ? "Drifter" : "Pilgrim", LetterDefOf.NeutralEvent, pawn, pawn.LabelShort);
            return true;
        }

        private static LordJob_Stranger JobOf(Pawn pawn)
        {
            return pawn?.GetLord()?.LordJob as LordJob_Stranger;
        }

        private void CheckStranger(int now)
        {
            if (!strangerActive || (stranger != null && stranger.Spawned && JobOf(stranger) != null))
            {
                return;
            }

            strangerActive = false;
            nextTick = now + Rand.Range(8 * Day, 12 * Day);
            if (strangerRole != Role.Owner)
            {
                return;
            }

            ownerVisits++;
            if (owner == null || owner.Dead || owner.Faction == Faction.OfPlayer || owner.HostFaction != null && owner.guest?.IsPrisoner == true)
            {
                ownerGone = true;
            }
            else if (ownerVisits < 2)
            {
                queue.Add(Role.Owner);
                KeepOwner();
            }
            else
            {
                ownerGone = true;
            }
        }

        public bool IsOwner(Pawn pawn)
        {
            return pawn == owner && phase != Phase.Done && phase != Phase.Waiting;
        }

        private void KeepOwner()
        {
            if (owner != null)
            {
                Find.WorldPawns.ForcefullyKeptPawns.Add(owner);
            }
        }

        // 도둑이 상자를 들면 적이 됩니다.
        private void ThiefTick(BoxPlace place)
        {
            if (place != BoxPlace.Carried || !(stranger?.GetLord()?.CurLordToil is LordToil_StrangerSteal))
            {
                return;
            }

            if (!stranger.HostileTo(Faction.OfPlayer))
            {
                StrangerMaker.SetRelation(stranger.Faction, FactionRelationKind.Hostile);
                Send("Theft", LetterDefOf.ThreatSmall, stranger, stranger.LabelShort);
            }
        }

        public void Refuse(Pawn pawn, bool timeout)
        {
            LordJob_Stranger job = JobOf(pawn);
            if (job == null)
            {
                return;
            }

            if (job.role > Role.Owner)
            {
                LateAnswer(pawn, false);
                return;
            }

            Refused(job.role);
            if (!timeout)
            {
                Messages.Message(("UntilIReturn_Bye_" + job.role).Translate(pawn.LabelShort), pawn, MessageTypeDefOf.SilentInput, false);
            }

            pawn.GetLord().ReceiveMemo(job.role == Role.Mourner ? LordJob_Stranger.ProwlMemo : LordJob_Stranger.LeaveMemo);
        }

        // 거절의 뒷일. 한 사람에 한 번만.
        public void Refused(Role role)
        {
            if (refusalCounted)
            {
                return;
            }

            refusalCounted = true;
            if (role == Role.Collector)
            {
                raidTick = Now + Rand.Range(Day * 3 / 4, Day * 3 / 2);
            }
        }

        public void Notify_Attacked(Role role)
        {
            if (role > Role.Owner)
            {
                LateAttacked(role);
                return;
            }

            Refused(role);
        }

        public void HandedTo(Pawn taker)
        {
            LordJob_Stranger job = JobOf(taker);
            Lord lord = taker.GetLord();
            if (job == null)
            {
                return;
            }

            refusalCounted = true;
            if (job.role == Role.Owner)
            {
                DropFrom(taker, true);
                phase = Phase.Vigil;
                stageTick = Now;
                raidTick = Now + VigilRaidTicks;
                deadline = -1;
                queue.Clear();
                lord.ReceiveMemo(LordJob_Stranger.VigilMemo);
                Send("Vigil", LetterDefOf.PositiveEvent, taker, taker.LabelShort);
                return;
            }

            if (job.role == Role.Buyer)
            {
                Thing silver = ThingMaker.MakeThing(ThingDefOf.Silver);
                silver.stackCount = offer;
                GenPlace.TryPlaceThing(silver, taker.Position, taker.Map, ThingPlaceMode.Near);
            }

            boxForeign = true;
            Messages.Message(("UntilIReturn_Took_" + job.role).Translate(taker.LabelShort), taker, MessageTypeDefOf.SilentInput, false);
            lord.ReceiveMemo(LordJob_Stranger.LeaveMemo);
        }

        private void DropFrom(Pawn pawn, bool forbid)
        {
            box.holdingOwner?.TryDrop(box, pawn.Position, pawn.Map, ThingPlaceMode.Near, out Thing _);
            box.SetForbidden(forbid, false);
            boxForeign = false;
        }

        // ---- 상자가 깨어남 ----

        private void DeadlineTick(Map map, int now)
        {
            if (deadline < 0)
            {
                deadline = now + 15 * Day;
                warned = false;
            }

            if (Calm())
            {
                deadline = Mathf.Max(deadline, now + 3 * Day);
                return;
            }

            if (!warned && Restless)
            {
                warned = true;
                Send("Restless", LetterDefOf.NegativeEvent, box);
            }

            if (now >= deadline)
            {
                Wake("Wake");
            }
        }

        private void Wake(string key)
        {
            IntVec3 at = box.PositionHeld;
            Map map = box.MapHeld;
            BoxEffects.Wake(cry, at, map);
            box.Destroy();
            box = null;
            Thing remains = ThingMaker.MakeThing(ThingDefOf.ComponentSpacer);
            remains.stackCount = 4;
            GenPlace.TryPlaceThing(remains, at, map, ThingPlaceMode.Near);
            Find.LetterStack.ReceiveLetter(("UntilIReturn_" + key + "Label").Translate(), ("UntilIReturn_" + key + "Text").Translate()
                + "\n\n" + ("UntilIReturn_Wake_" + cry).Translate(), LetterDefOf.NegativeEvent, new TargetInfo(at, map));
            EndBereft();
        }

        public void ForceOpened(Pawn opener)
        {
            if (CanForceOpen && box != null && box.Spawned)
            {
                Wake("Opened");
            }
        }

        private void Neglect()
        {
            Send("Neglect", LetterDefOf.NegativeEvent, LookTargets.Invalid);
            EndBereft();
        }

        private void EndBereft()
        {
            phase = Phase.Bereft;
            queue.Clear();
            stageTick = Now + Rand.Range(6 * Day, 10 * Day);
            JobOf(stranger)?.lord.ReceiveMemo(LordJob_Stranger.LeaveMemo);
        }

        // ---- 빼앗긴 상자 ----

        private void BeginLost()
        {
            if (box != null && !box.Destroyed)
            {
                box.Destroy();
            }

            box = null;
            boxForeign = false;
            strangerActive = false;
            phase = Phase.Lost;
            raidTick = deadline = -1;
            stageTick = Now + Rand.Range(10 * Day, 15 * Day);
            Send("Lost", LetterDefOf.NeutralEvent, LookTargets.Invalid);
        }

        // 가져간 무리가 상자를 무기 삼아 돌아옵니다. 되찾을 기회입니다.
        private void Retaliate()
        {
            Map map = Find.Maps.Where(m => m.IsPlayerHome && m.mapPawns.FreeColonistsSpawnedCount > 0).RandomElementWithFallback();
            if (map == null || !Ready(map, stageTick, Now))
            {
                return;
            }

            BoxEffects.Distant(cry, map);
            Pawn carrier = FireRaid(map, 1f).Where(p => p.RaceProps.Humanlike && !p.Downed).RandomElementWithFallback();
            if (carrier == null)
            {
                EndBereft();
                return;
            }

            box = (SealedBox)ThingMaker.MakeThing(StoryDefOf.UntilIReturn_Box);
            carrier.inventory.innerContainer.TryAdd(box);
            boxForeign = true;
            phase = Phase.Recovery;
            Send("Retaliation", LetterDefOf.ThreatBig, carrier);
        }

        private void RecoveryTick(BoxPlace place)
        {
            if (place == BoxPlace.Taken || place == BoxPlace.Gone)
            {
                box = null;
                boxForeign = false;
                Send("Escaped", LetterDefOf.NegativeEvent, LookTargets.Invalid);
                EndBereft();
            }
            else if (place == BoxPlace.OnMap)
            {
                phase = Phase.Claims;
                queue.Clear();
                if (!ownerGone)
                {
                    queue.Add(Role.Owner);
                }

                nextTick = Now + Rand.Range(4 * Day, 6 * Day);
                deadline = -1;
                Send("Recovered", LetterDefOf.PositiveEvent, box);
            }
        }

        // ---- 습격 ----

        private static bool IsCollector(Faction faction)
        {
            return faction != null && !faction.defeated && !faction.temporary && !faction.Hidden && faction.def.humanlikeFaction
                && faction.HostileTo(Faction.OfPlayer);
        }

        private Faction Collectors()
        {
            if (!IsCollector(collectors))
            {
                List<Faction> all = Find.FactionManager.AllFactionsListForReading.Where(IsCollector).ToList();
                collectors = all.Where(f => f.def.defName.Contains("Pirate")).RandomElementWithFallback() ?? all.RandomElementWithFallback();
            }

            return collectors;
        }

        // 상자를 노리는 무리의 습격. 새로 나타난 적을 돌려줍니다.
        private List<Pawn> FireRaid(Map map, float factor)
        {
            Faction faction = Collectors();
            if (faction == null || !Find.Storyteller.difficulty.allowBigThreats)
            {
                return new List<Pawn>();
            }

            Faction travelers = StrangerMaker.GetFaction(StoryDefOf.UntilIReturn_Travelers);
            if (!faction.HostileTo(travelers))
            {
                faction.SetRelationDirect(travelers, FactionRelationKind.Hostile, false, null, null);
            }

            HashSet<Pawn> before = new HashSet<Pawn>(map.mapPawns.AllPawnsSpawned);
            List<IncidentDef> options = RaidNames.Select(n => DefDatabase<IncidentDef>.GetNamedSilentFail(n))
                .Where(d => d != null && FrontierRaidUtility.RequiredModsActive(d) && FrontierRaidsMod.Settings.IsEnabled(d))
                .InRandomOrder().ToList();
            options.Add(IncidentDefOf.RaidEnemy);
            Faction previous = FrontierRaidUtility.forcedFaction;
            FrontierRaidUtility.forcedFaction = faction;
            try
            {
                foreach (IncidentDef def in options)
                {
                    IncidentParms parms = StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.ThreatBig, map);
                    parms.forced = true;
                    parms.faction = faction;
                    parms.raidArrivalMode = PawnsArrivalModeDefOf.EdgeWalkIn;
                    parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;
                    parms.points = Mathf.Max(parms.points * factor, faction.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat, null) * 1.05f);
                    if (def.Worker.TryExecute(parms))
                    {
                        break;
                    }
                }
            }
            finally
            {
                FrontierRaidUtility.forcedFaction = previous;
            }

            return map.mapPawns.AllPawnsSpawned.Where(p => !before.Contains(p) && p.Faction == faction).ToList();
        }

        // ---- 밤과 새벽 ----

        private void VigilTick(BoxPlace place, int now)
        {
            if (place == BoxPlace.Taken)
            {
                BeginLost();
                return;
            }

            if (place == BoxPlace.Gone)
            {
                Neglect();
                return;
            }

            if (!OwnerHere())
            {
                return;
            }

            if (place != BoxPlace.OnMap)
            {
                return;
            }

            CourierTick();
            if (raidTick > 0 && now >= raidTick)
            {
                raidTick = -1;
                FireRaid(owner.Map, 1.1f);
            }

            if (now - stageTick >= VigilTicks && !owner.Downed && box.Spawned && box.Map == owner.Map && Calm()
                && (!Threatened(owner.Map) || now - stageTick > 3 * Day))
            {
                phase = Phase.Dawn;
                stageTick = now;
                ChoiceLetter_Dawn letter = (ChoiceLetter_Dawn)LetterMaker.MakeLetter("UntilIReturn_DawnLabel".Translate(),
                    ("UntilIReturn_Dawn_" + cry).Translate(owner.LabelShort) + "\n\n" + "UntilIReturn_DawnText".Translate(owner.LabelShort),
                    StoryDefOf.UntilIReturn_DawnLetter, new LookTargets(owner));
                letter.title = letter.Label;
                Find.LetterStack.ReceiveLetter(letter);
            }
        }

        // 주인이 죽거나 떠났으면 false. 쓰러졌다 일어났으면 다시 상자 곁으로 보냅니다.
        private bool OwnerHere()
        {
            if (owner == null || owner.Dead || owner.Destroyed || !owner.Spawned && owner.MapHeld == null || owner.guest?.IsPrisoner == true)
            {
                Send("OwnerLost", LetterDefOf.NegativeEvent, box);
                ownerGone = true;
                phase = Phase.Claims;
                raidTick = -1;
                deadline = Now + 3 * Day;
                warned = false;
                return false;
            }

            if (owner.Spawned && !owner.Downed && JobOf(owner) == null && owner.Faction != Faction.OfPlayer && !owner.InMentalState
                && !HealthAIUtility.ShouldSeekMedicalRest(owner))
            {
                if (owner.HostFaction != null)
                {
                    owner.guest.SetGuestStatus(null);
                }

                owner.GetLord()?.Notify_PawnLost(owner, PawnLostCondition.ForcedToJoinOtherLord);
                LordMaker.MakeNewLord(owner.Faction, new LordJob_Stranger(Role.Owner, owner.Position, owner.Position, true), owner.Map, new List<Pawn> { owner });
            }

            return true;
        }

        private void DawnTick(BoxPlace place, int now)
        {
            if (place == BoxPlace.Taken)
            {
                BeginLost();
            }
            else if (place == BoxPlace.Gone)
            {
                Neglect();
            }
            else if (OwnerHere() && now - stageTick > 3 * Day && place == BoxPlace.OnMap)
            {
                ResolveDawn(DawnChoice.Go);
            }
        }

        public void ResolveDawn(DawnChoice choice)
        {
            if (phase != Phase.Dawn || box == null || box.MapHeld == null || owner == null || owner.Dead)
            {
                return;
            }

            Map map = box.MapHeld;
            IntVec3 at = box.PositionHeld;
            string name = owner.LabelShort;
            Lord lord = JobOf(owner)?.lord;
            if (choice == DawnChoice.Stay)
            {
                RecruitUtility.Recruit(owner, Faction.OfPlayer, null);
                box.SetForbidden(false, false);
                phase = Phase.Settled;
                BeginYears(Route.Home, Rand.Range(20, 26));
                Send("Stay", LetterDefOf.PositiveEvent, owner, name);
                return;
            }

            if (choice == DawnChoice.Tree && PilgrimUtility.FindTree(map) is Thing tree)
            {
                box.Destroy();
                box = null;
                GrowAround(tree, map);
                GenPlace.TryPlaceThing(ThingMaker.MakeThing(ThingDefOf.PsychicAmplifier), tree.Position, map, ThingPlaceMode.Near);
                Send("Tree", LetterDefOf.PositiveEvent, tree, name);
            }
            else
            {
                if (box.Spawned)
                {
                    box.DeSpawn();
                }

                box.holdingOwner?.Remove(box);
                owner.inventory.innerContainer.TryAdd(box);
                box = null; // 이제 이야기가 지켜보지 않습니다.
                Thing cell = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("VanometricPowerCell")).TryMakeMinified();
                GenPlace.TryPlaceThing(cell, at, map, ThingPlaceMode.Near);
                Send("Go", LetterDefOf.PositiveEvent, cell, name);
            }

            lord?.ReceiveMemo(LordJob_Stranger.LeaveMemo);
            phase = Phase.Epilogue;
            stageTick = Now + Rand.Range(12 * Day, 18 * Day);
            route = choice == DawnChoice.Tree ? Route.Tree : Route.Away;
        }

        private static void GrowAround(Thing tree, Map map)
        {
            ThingDef grass = DefDatabase<ThingDef>.GetNamedSilentFail("Plant_GrassAnima");
            int left = 20;
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(tree.Position, 7.9f, false))
            {
                if (grass == null || left <= 0)
                {
                    return;
                }

                if (!cell.InBounds(map) || cell.GetEdifice(map) != null || cell.Fogged(map) || !grass.CanEverPlantAt(cell, map))
                {
                    continue;
                }

                cell.GetPlant(map)?.Destroy();
                ((Plant)GenSpawn.Spawn(grass, cell, map)).Growth = 1f;
                left--;
            }
        }

        // ---- 맺음 ----

        private void SettledTick(BoxPlace place, int now)
        {
            if (place == BoxPlace.Gone || place == BoxPlace.Taken)
            {
                // 집에 두기로 한 상자를 잃음
                box = null;
                route = Route.Broken;
                score -= 2;
                phase = Phase.Growing;
                return;
            }

            if (griefTick < 0 && (owner == null || owner.Dead))
            {
                griefTick = now + 10 * Day;
                Send("Grief", LetterDefOf.NegativeEvent, box);
            }
            else if (griefTick > 0 && now >= griefTick)
            {
                box = null; // 더는 아무 일도 하지 않는 상자로 남습니다.
                route = Route.Broken;
                score--;
                phase = Phase.Growing;
            }
        }

        private void Finish()
        {
            Map map = Find.Maps.Where(m => m.IsPlayerHome && m.mapPawns.FreeColonistsSpawnedCount > 0).RandomElementWithFallback();
            if (map == null)
            {
                stageTick = Now + Day;
                return;
            }

            if (phase == Phase.Bereft)
            {
                Send(ownerGone ? "BereftAlone" : "Bereft", LetterDefOf.NeutralEvent, LookTargets.Invalid, PartLabel);
            }
            else
            {
                Thing gift = ThingMaker.MakeThing(ThingDefOf.MedicineUltratech);
                gift.stackCount = 10;
                IntVec3 drop = DropCellFinder.TradeDropSpot(map);
                DropPodUtility.DropThingsNear(drop, map, new[] { gift }, 110, false, false, true, false, true, null);
                Send("Epilogue", LetterDefOf.PositiveEvent, new TargetInfo(drop, map));
            }

            BeginYears(phase == Phase.Bereft ? Route.Broken : route == Route.None ? Route.Away : route, Rand.Range(9, 13));
            phase = Phase.Growing;
        }

        // ---- 개발자 모드 ----

        // 기다리는 시간을 건너뜁니다.
        public void SkipWait()
        {
            SkipYearsWait();
            forced = true;
            nextTick = Now;
            if (raidTick > 0)
            {
                raidTick = Now;
            }

            if (deadline > 0)
            {
                deadline = Mathf.Min(deadline, Now + Day);
            }

            if (phase == Phase.Vigil)
            {
                stageTick = Now - VigilTicks;
            }
            else if (phase == Phase.Lost || phase == Phase.Epilogue || phase == Phase.Bereft)
            {
                stageTick = Now;
            }
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref phase, "phase");
            Scribe_References.Look(ref box, "box");
            Scribe_Values.Look(ref cry, "cry");
            Scribe_Values.Look(ref falseCry, "falseCry");
            Scribe_References.Look(ref stranger, "stranger");
            Scribe_Values.Look(ref offer, "offer");
            Scribe_Values.Look(ref ownerVisits, "ownerVisits");
            Scribe_Values.Look(ref partIndex, "partIndex");
            Scribe_Values.Look(ref traitIndex, "traitIndex");
            Scribe_References.Look(ref courier, "courier");
            Scribe_Values.Look(ref courierSpoke, "courierSpoke");
            Scribe_Values.Look(ref elderSpoke, "elderSpoke");
            Scribe_Values.Look(ref pilgrimsCalled, "pilgrimsCalled");
            Scribe_References.Look(ref owner, "owner");
            Scribe_Values.Look(ref ownerGone, "ownerGone");
            Scribe_Values.Look(ref calmNoticed, "calmNoticed");
            Scribe_Values.Look(ref warned, "warned");
            Scribe_Values.Look(ref boxForeign, "boxForeign");
            Scribe_Values.Look(ref strangerActive, "strangerActive");
            Scribe_Values.Look(ref refusalCounted, "refusalCounted");
            Scribe_Values.Look(ref forced, "forced");
            Scribe_Values.Look(ref strangerRole, "strangerRole");
            Scribe_Collections.Look(ref queue, "queue", LookMode.Value);
            Scribe_References.Look(ref collectors, "collectors");
            Scribe_Values.Look(ref nextTick, "nextTick", -1);
            Scribe_Values.Look(ref raidTick, "raidTick", -1);
            Scribe_Values.Look(ref deadline, "deadline", -1);
            Scribe_Values.Look(ref stageTick, "stageTick", -1);
            Scribe_Values.Look(ref griefTick, "griefTick", -1);
            ExposeYears();
            ExposeScenes();
            if (Scribe.mode == LoadSaveMode.PostLoadInit && queue == null)
            {
                queue = new List<Role>();
            }
        }
    }

    // 떠난 주인을 게임이 정리하지 않고 남겨 두게 합니다(다시 찾아올 수 있음).
    [HarmonyPatch(typeof(WorldPawns), nameof(WorldPawns.PassToWorld))]
    public static class Patch_WorldPawns_PassToWorld
    {
        public static void Prefix(Pawn pawn, ref PawnDiscardDecideMode discardMode)
        {
            if (discardMode == PawnDiscardDecideMode.Decide && pawn != null && !pawn.Dead && Story.Current?.IsOwner(pawn) == true)
            {
                discardMode = PawnDiscardDecideMode.KeepForever;
            }
        }
    }
}
