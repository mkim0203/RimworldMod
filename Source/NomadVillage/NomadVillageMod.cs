using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace NomadVillage
{
    [StaticConstructorOnStartup]
    public static class NomadVillageStartup
    {
        static NomadVillageStartup()
        {
            new Harmony("mhkim.nomadvillage").PatchAll(Assembly.GetExecutingAssembly());
        }
    }

    public class NomadVillageSettings : ModSettings
    {
        public bool enabled = true;
        public bool askFirst; // 들어오기 전에 허락을 묻는 편지를 보냄
        public IntRange stayDays = new IntRange(15, 20);
        public IntRange awayDays = new IntRange(20, 30);

        public void Reset()
        {
            enabled = true;
            askFirst = false;
            stayDays = new IntRange(15, 20);
            awayDays = new IntRange(20, 30);
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref enabled, "enabled", true);
            Scribe_Values.Look(ref askFirst, "askFirst", false);
            Scribe_Values.Look(ref stayDays, "stayDays", new IntRange(15, 20));
            Scribe_Values.Look(ref awayDays, "awayDays", new IntRange(20, 30));
        }
    }

    public class NomadVillageMod : Mod
    {
        public static NomadVillageSettings Settings;

        public NomadVillageMod(ModContentPack content) : base(content)
        {
            Settings = GetSettings<NomadVillageSettings>();
        }

        public override string SettingsCategory()
        {
            return Content.Name;
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(inRect);
            listing.CheckboxLabeled("NomadVillage_SettingEnabled".Translate(), ref Settings.enabled);
            listing.CheckboxLabeled("NomadVillage_SettingAskFirst".Translate(), ref Settings.askFirst, "NomadVillage_SettingAskFirstTip".Translate());
            listing.GapLine();

            listing.Label("NomadVillage_SettingStay".Translate(Settings.stayDays.min, Settings.stayDays.max));
            DaySliders(listing, ref Settings.stayDays, 5f, 60f);
            listing.Label("NomadVillage_SettingAway".Translate(Settings.awayDays.min, Settings.awayDays.max));
            DaySliders(listing, ref Settings.awayDays, 5f, 120f);

            listing.GapLine();
            if (listing.ButtonText("NomadVillage_SettingReset".Translate()))
            {
                Settings.Reset();
            }

            Map map = Current.ProgramState == ProgramState.Playing ? Find.CurrentMap : null;
            if (map == null)
            {
                listing.Label("NomadVillage_NotInGame".Translate());
            }
            else if (listing.ButtonText("NomadVillage_RequestNow".Translate()))
            {
                NomadArrival.RequestWithMessage(map, Settings.askFirst);
            }

            listing.End();
        }

        private static void DaySliders(Listing_Standard listing, ref IntRange days, float min, float max)
        {
            days.min = Mathf.RoundToInt(listing.Slider(days.min, min, max));
            days.max = Mathf.Max(days.min, Mathf.RoundToInt(listing.Slider(days.max, min, max)));
        }
    }

    // 방문 일정, 돌아오는 무리, 습격을 피해 나가 있는 상태를 저장합니다.
    public class GameComponent_NomadVillage : GameComponent
    {
        private static readonly IntRange FirstVisitDays = new IntRange(8, 15);
        private const int CheckInterval = 250;
        private const int CalmTicks = 2500;                           // 적이 사라지고 이만큼 조용하면 돌아옵니다.
        private const int ShelterLimit = GenDate.TicksPerDay * 5;     // 이보다 오래 못 돌아오면 그대로 떠납니다.

        private int nextVisitTick = -1;
        public NomadGroup group = new NomadGroup();

        private Map shelterMap;      // 습격을 피해 떠나온 맵. 없으면 null
        private int shelterTick;
        private int shelterStay;     // 돌아와서 마저 머물 시간
        private int calmTick = -1;

        private const int RefusedVisits = 2;
        private int refusals;        // 앞으로 거래를 거부할 방문 횟수
        private bool refusing;       // 이번 방문에는 거래하지 않음

        public bool Refusing => refusing;

        public static GameComponent_NomadVillage Instance => Current.Game?.GetComponent<GameComponent_NomadVillage>();

        // 이미 와 있거나 잠시 피해 있는 동안에는 새로 오지 않습니다.
        public bool Busy => shelterMap != null || Find.Maps.Any(m => NomadUtility.JobsOn(m).Any());

        public GameComponent_NomadVillage(Game game)
        {
        }

        public override void LoadedGame()
        {
            NomadRare.RepairBooks(group.Everyone);
        }

        public override void GameComponentTick()
        {
            int now = Find.TickManager.TicksGame;
            if (now % CheckInterval != 0)
            {
                return;
            }

            if (shelterMap != null)
            {
                ShelterTick(now);
                return;
            }

            if (now % 2500 != 0 || !NomadVillageMod.Settings.enabled || Busy)
            {
                return;
            }

            if (nextVisitTick < 0)
            {
                nextVisitTick = now + FirstVisitDays.RandomInRange * GenDate.TicksPerDay;
            }

            if (now < nextVisitTick)
            {
                return;
            }

            foreach (Map map in Find.Maps.Where(m => m.IsPlayerHome).InRandomOrder())
            {
                if (NomadArrival.TryRequest(map, NomadVillageMod.Settings.askFirst))
                {
                    return; // 다음 일정은 ScheduleNext가 정합니다.
                }
            }

            nextVisitTick = now + GenDate.TicksPerDay;
        }

        // 들어왔거나, 허락을 물었거나(거절·무응답이면 그대로 지나감), 마을을 떠났을 때 다음 방문을 정합니다.
        public void ScheduleNext()
        {
            nextVisitTick = Find.TickManager.TicksGame + NomadVillageMod.Settings.awayDays.RandomInRange * GenDate.TicksPerDay;
        }

        // 창고를 털리거나 공격받으면 다음 두 번의 방문 동안 거래하지 않습니다.
        public void Offend()
        {
            refusals = RefusedVisits;
        }

        // 새로 정착하러 올 때마다 한 번. 습격을 피했다가 돌아오는 것은 같은 방문입니다.
        public void StartVisit()
        {
            refusing = refusals > 0;
            refusals = Mathf.Max(0, refusals - 1);
        }

        // ---- 습격을 피해 나가기 ----

        public void TakeShelter(Map map, int stayLeft)
        {
            shelterMap = map;
            shelterTick = Find.TickManager.TicksGame;
            shelterStay = Mathf.Max(stayLeft, GenDate.TicksPerDay);
            calmTick = -1;
        }

        public void CancelShelter()
        {
            shelterMap = null;
        }

        private void ShelterTick(int now)
        {
            if (!Find.Maps.Contains(shelterMap))
            {
                shelterMap = null;
                ScheduleNext();
                return;
            }

            if (NomadUtility.JobsOn(shelterMap).Any())
            {
                return; // 아직 나가는 중
            }

            if (now - shelterTick > ShelterLimit)
            {
                Messages.Message("NomadVillage_ShelterGaveUp".Translate(), MessageTypeDefOf.NeutralEvent);
                EndShelter();
                return;
            }

            if (NomadUtility.Poisoned(shelterMap) || NomadThreat.Find(shelterMap, NomadUtility.GetFaction()).Count > 0)
            {
                calmTick = -1;
                return;
            }

            if (calmTick < 0)
            {
                calmTick = now;
            }

            if (now - calmTick < CalmTicks)
            {
                return;
            }

            if (!group.AnyoneLeft)
            {
                EndShelter();
                return;
            }

            if (NomadArrival.TryComeBack(shelterMap, shelterStay))
            {
                shelterMap = null;
            }
        }

        private void EndShelter()
        {
            Village village = shelterMap.GetComponent<MapComponent_NomadVillage>()?.village;
            village?.Abandon(shelterMap, NomadUtility.GetFaction());
            shelterMap = null;
            ScheduleNext();
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref nextVisitTick, "nextVisitTick", -1);
            Scribe_Deep.Look(ref group, "group");
            Scribe_References.Look(ref shelterMap, "shelterMap");
            Scribe_Values.Look(ref shelterTick, "shelterTick");
            Scribe_Values.Look(ref shelterStay, "shelterStay");
            Scribe_Values.Look(ref calmTick, "calmTick", -1);
            Scribe_Values.Look(ref refusals, "refusals");
            Scribe_Values.Look(ref refusing, "refusing");
            group = group ?? new NomadGroup();
        }
    }

    // 해마다 돌아오는 사람과 가축.
    public class NomadGroup : IExposable
    {
        private List<Pawn> members = new List<Pawn>();
        private Pawn leader;

        public bool Has(Pawn pawn)
        {
            return members.Contains(pawn);
        }

        public bool AnyoneLeft => Returning().Any(p => p.RaceProps.Humanlike);

        public IEnumerable<Pawn> Everyone => members;

        public void Add(Pawn pawn)
        {
            if (!members.Contains(pawn))
            {
                members.Add(pawn);
            }
        }

        // 지금 지도자가 없어졌으면 세력이 정한 새 지도자나 사교 능력이 가장 좋은 사람이 잇습니다.
        public Pawn UpdateLeader(List<Pawn> people, Faction faction)
        {
            if (leader == null || leader.Dead || !members.Contains(leader) || leader.Faction != faction || leader.HostFaction != null)
            {
                leader = people.Contains(faction.leader) ? faction.leader
                    : people.OrderByDescending(p => p.skills?.GetSkill(SkillDefOf.Social).Level ?? 0).FirstOrDefault();
            }

            if (leader != null && faction.leader != leader)
            {
                faction.leader = leader;
            }

            return leader;
        }

        // 죽거나 다른 세력이 된 구성원을 뺍니다.
        private void Refresh()
        {
            foreach (Pawn pawn in members.Where(p => p == null || p.Dead || p.Destroyed || p.Discarded || p.Faction?.def != NomadDefOf.NomadVillage_Faction).ToList())
            {
                members.Remove(pawn);
                if (pawn != null)
                {
                    Find.WorldPawns.ForcefullyKeptPawns.Remove(pawn);
                }
            }
        }

        // 지금 맵 밖에 있어 돌아올 수 있는 구성원.
        public List<Pawn> Returning()
        {
            Refresh();
            return members.Where(p => RimWorld.Planet.WorldPawnsUtility.IsWorldPawn(p) && p.HostFaction == null && !PawnUtility.IsKidnappedPawn(p)).ToList();
        }

        public void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                Refresh();
            }

            Scribe_Collections.Look(ref members, "members", LookMode.Reference);
            Scribe_References.Look(ref leader, "leader");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                members = members ?? new List<Pawn>();
                members.RemoveAll(p => p == null);
            }
        }
    }
}
