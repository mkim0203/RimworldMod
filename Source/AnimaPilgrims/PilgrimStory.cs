using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace AnimaPilgrims
{
    // 무리의 한 사람과 지금까지 방문한 횟수.
    public class PilgrimRecord : IExposable
    {
        public Pawn pawn;
        public int visits;

        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref visits, "visits");
        }
    }

    // 해마다 돌아오는 무리와 이야기 진행. GameComponent_AnimaPilgrims가 저장합니다.
    public class PilgrimStory : IExposable
    {
        public const int LastChapter = 5;

        private List<PilgrimRecord> records = new List<PilgrimRecord>();
        private Pawn elder;
        private int chapter = 1;
        private bool attacked;  // 이번 방문에서 플레이어가 순례자를 공격함
        private bool foresight; // 다음 습격을 하루 전에 꿈으로 알림
        private bool started;   // 방문을 한 번이라도 기록함
        private string previousElder; // 앞선 무리에서 사라진 장로. 있으면 이야기 문구가 달라집니다.
        private Faction hunters;      // 이 무리를 쫓는 해적
        private bool dressed;         // 지금 복장(귀족 의류)이 없던 저장파일을 한 번 처리함

        public static PilgrimStory Current => Verse.Current.Game?.GetComponent<GameComponent_AnimaPilgrims>()?.story;

        public Pawn Elder => elder;
        public int Chapter => chapter;
        public bool Final => chapter >= LastChapter;

        // ---- 돌아오는 무리 ----

        public bool Has(Pawn pawn)
        {
            return records.Any(r => r.pawn == pawn);
        }

        // 죽거나 다른 세력이 된 사람을 뺍니다. 공격받은 방문에서 장로가 죽었으면 이야기가 한 단계 뒤로 갑니다.
        public void Refresh()
        {
            if (elder != null && elder.Dead && attacked)
            {
                chapter = Mathf.Max(1, chapter - 1);
            }

            foreach (PilgrimRecord gone in records.Where(r => !Belongs(r.pawn)).ToList())
            {
                records.Remove(gone);
                if (gone.pawn != null)
                {
                    Find.WorldPawns.ForcefullyKeptPawns.Remove(gone.pawn);
                }
            }

            if (elder != null && !Has(elder))
            {
                elder = null;
            }

            SatisfyDependencies();
        }

        // 약물 의존 유전자가 있는 이종족은 필요한 약을 알아서 구하는 것으로 봅니다. 그냥 두면 다음 방문 전에 결핍으로 죽습니다(60일).
        private void SatisfyDependencies()
        {
            foreach (Pawn pawn in records.Select(r => r.pawn).Where(p => p.genes != null && p.HostFaction == null))
            {
                foreach (Gene_ChemicalDependency gene in pawn.genes.GenesListForReading.OfType<Gene_ChemicalDependency>().ToList())
                {
                    gene.Reset();
                }
            }
        }

        private static bool Belongs(Pawn pawn)
        {
            return pawn != null && !pawn.Dead && !pawn.Destroyed && !pawn.Discarded && pawn.Faction?.def == PilgrimDefOf.AnimaPilgrims_Faction;
        }

        // 새 방문을 시작하며 돌아올 사람을 고릅니다. 장로와 오래 함께한 사람부터. 아무도 없으면 새 무리로 처음부터 시작합니다.
        public List<Pawn> StartVisit(int people)
        {
            Refresh();
            attacked = false;
            List<Pawn> returning = records.Where(r => CanReturn(r.pawn)).OrderByDescending(r => r.pawn == elder).ThenByDescending(r => r.visits)
                .Take(people).Select(r => r.pawn).ToList();
            if (returning.Count == 0)
            {
                NewGroup();
            }

            return returning;
        }

        private void NewGroup()
        {
            records.Clear();
            elder = null;
            hunters = null;
            chapter = 1;
        }

        private static bool CanReturn(Pawn pawn)
        {
            return pawn.IsWorldPawn() && pawn.HostFaction == null && pawn.GetCaravan() == null && !PawnUtility.IsKidnappedPawn(pawn);
        }

        // 이번에 온 사람을 기록하고, 장로가 오지 못했으면 새로 정합니다. 장로가 바뀌었으면 true.
        public bool Join(List<Pawn> pilgrims)
        {
            started = true;
            foreach (Pawn pawn in pilgrims)
            {
                PilgrimRecord record = records.FirstOrDefault(r => r.pawn == pawn);
                if (record == null)
                {
                    record = new PilgrimRecord { pawn = pawn };
                    records.Add(record);
                }

                record.visits++;
            }

            if (elder != null && pilgrims.Contains(elder))
            {
                return false;
            }

            Succeed(pilgrims);
            return true;
        }

        // 가장 여러 번 온 사람, 같으면 나이가 많은 사람이 장로가 됩니다. 초능력에 둔감해 쓰지 못하는 사람(후사르 등)은 다른 사람이 없을 때만.
        public void Succeed(List<Pawn> candidates)
        {
            elder = records.Where(r => candidates.Contains(r.pawn))
                .OrderByDescending(r => r.pawn.GetStatValue(StatDefOf.PsychicSensitivity) > 0f).ThenByDescending(r => r.visits)
                .ThenByDescending(r => r.pawn.ageTracker.AgeBiologicalYears).FirstOrDefault()?.pawn;
        }

        // 이 기능이 없던 저장파일: 지금 와 있는 순례자를 첫 번째 방문으로 기록합니다.
        public void AdoptPresent()
        {
            if (started || records.Count > 0)
            {
                return;
            }

            LordJob_AnimaPilgrims job = Find.Maps.SelectMany(PilgrimUtility.JobsOn).FirstOrDefault();
            List<Pawn> present = job?.Comrades().Where(p => p.RaceProps.Humanlike).ToList();
            if (!present.NullOrEmpty())
            {
                Join(present);
            }
        }

        // 지금 복장(귀족 의류)이 없던 저장파일: 지금 와 있는 장로에게 한 번만 입힙니다. 이후에는 방문할 때 입고 옵니다.
        public void DressPresent()
        {
            if (dressed)
            {
                return;
            }

            dressed = true;
            LordJob_AnimaPilgrims job = Find.Maps.SelectMany(PilgrimUtility.JobsOn).FirstOrDefault();
            List<Pawn> present = job?.Comrades().Where(p => p.RaceProps.Humanlike).ToList();
            if (elder != null && present?.Contains(elder) == true)
            {
                PilgrimGear.DressGroup(present, elder, elder.Map.mapTemperature.OutdoorTemp);
            }
        }

        public void Notify_Attacked()
        {
            attacked = true;
        }

        // 이 무리를 쫓는 해적. 한 번 정하면 그대로 쓰고, 사라지거나 적대가 아니게 되면 다른 적대 해적으로 바꿉니다. 없으면 null.
        public Faction Hunters()
        {
            if (!IsHunter(hunters))
            {
                Find.FactionManager.AllFactionsListForReading.Where(IsHunter).TryRandomElement(out hunters);
            }

            return hunters;
        }

        private static bool IsHunter(Faction faction)
        {
            return faction != null && !faction.defeated && !faction.temporary && !faction.Hidden && faction.def.humanlikeFaction
                && faction.def.defName.Contains("Pirate") && faction.HostileTo(Faction.OfPlayer);
        }

        // ---- 이야기와 보상 ----

        public string NameOf(Pawn pawn)
        {
            return pawn == elder ? "AnimaPilgrims_ElderName".Translate(pawn.LabelShort).ToString() : pawn.LabelShort;
        }

        public void Tell(Pawn speaker)
        {
            if (chapter == 4)
            {
                // 목소리가 정착민에게 닿습니다. 깨어 있는 정착민이 없으면 순례자가 대신합니다.
                speaker = speaker.Map.mapPawns.FreeColonistsSpawned.Where(p => !p.Downed && p.Awake()).RandomElementWithFallback(speaker);
            }

            string key = "AnimaPilgrims_Story" + chapter + "Text" + (previousElder == null ? "" : "Again");
            TaggedString text = key.Translate(NameOf(speaker), previousElder ?? "");
            if (Final && ModsConfig.IdeologyActive)
            {
                text += "\n\n" + "AnimaPilgrims_Story5Archonexus".Translate();
            }

            Find.LetterStack.ReceiveLetter(("AnimaPilgrims_Story" + chapter + "Label").Translate(), text, LetterDefOf.NeutralEvent, speaker,
                speaker.Faction == Faction.OfPlayer ? null : speaker.Faction); // 플레이어 세력을 넣으면 편지 창이 자기 자신과의 관계를 그리려다 오류가 납니다.
        }

        // 플레이어 세력이 들어간 채 저장된 4번째 이야기 편지를 고칩니다.
        public static void RepairLetters()
        {
            string label = "AnimaPilgrims_Story4Label".Translate();
            foreach (Letter letter in Find.Archive.ArchivablesListForReading.OfType<Letter>())
            {
                if (letter.relatedFaction == Faction.OfPlayer && letter.Label.ToString() == label)
                {
                    letter.relatedFaction = null;
                }
            }
        }

        // 개발자 모드에서 마지막 의식을 바로 시작할 때.
        public void SkipToFinal()
        {
            chapter = LastChapter;
        }

        // 마지막 의식은 장로가 이끕니다. 장로가 나설 수 없으면 의식을 맡은 사람이 장로가 됩니다.
        public void LeadFinalRitual(Pawn pawn)
        {
            if (Final && pawn != null)
            {
                elder = pawn;
            }
        }

        // 의식을 마쳤을 때: 이번 이야기의 추가 보상을 주고 다음 이야기로 넘어갑니다. 편지에 덧붙일 문구를 돌려줍니다.
        public string CompleteChapter(LordJob_AnimaPilgrims camp, Pawn ritualist, List<Thing> gifts)
        {
            LeadFinalRitual(ritualist); // 의식 도중 진행자가 바뀌었을 때
            string name = NameOf(elder ?? ritualist);
            string reward = "AnimaPilgrims_Reward" + chapter;
            if (chapter == 1)
            {
                for (int left = 30; left > 0;)
                {
                    Thing herbs = ThingMaker.MakeThing(ThingDefOf.MedicineHerbal);
                    herbs.stackCount = Mathf.Min(left, herbs.def.stackLimit);
                    left -= herbs.stackCount;
                    gifts.Add(herbs);
                }
            }
            else if (chapter == 2)
            {
                foresight = true;
            }
            else if (chapter == 3)
            {
                // 기도를 거부하던 사람이 먼저. 장로와 방금 의식을 마친 사람은 빼며, 남은 사람이 없으면 청하지 않습니다.
                Pawn joiner = camp.People.Where(p => p != elder && p != ritualist && !p.Downed && !p.InMentalState).InRandomOrder()
                    .OrderByDescending(camp.Doubts).FirstOrDefault();
                chapter++;
                if (joiner != null)
                {
                    ChoiceLetter_PilgrimJoin.Send(joiner, NameOf(joiner));
                }

                return "";
            }
            else if (chapter == 4)
            {
                gifts.Add(ThingMaker.MakeThing(ThingDefOf.PsychicAmplifier));
            }
            else
            {
                Thing part = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed(new[] { "ArchotechEye", "ArchotechArm", "ArchotechLeg" }.RandomElement()));
                gifts.Add(part);
                string ending = "\n\n" + reward.Translate(name, part.LabelNoCount);
                camp.VanishSoon(ritualist);
                previousElder = ritualist.LabelShort;
                NewGroup(); // 남은 사람은 떠난 뒤 돌아오지 않습니다.
                return ending;
            }

            chapter++;
            return "\n\n" + reward.Translate(name);
        }

        // 의식을 마칠 때마다 주는 기본 선물: 나무 소형 조각상. 상급 65%, 완벽 30%, 걸작 5%.
        public static Thing MakeBaseGift()
        {
            float roll = Rand.Value;
            QualityCategory quality = roll < 0.05f ? QualityCategory.Masterwork : roll < 0.35f ? QualityCategory.Excellent : QualityCategory.Good;
            Thing sculpture = ThingMaker.MakeThing(DefDatabase<ThingDef>.GetNamed("SculptureSmall"), ThingDefOf.WoodLog);
            sculpture.TryGetComp<CompQuality>()?.SetQuality(quality, ArtGenerationContext.Outsider);
            return sculpture.TryMakeMinified();
        }

        // 예지몽: 이야기꾼이 일으키려던 습격을 하루 미루고 먼저 알립니다. 한 번만 씁니다. 미뤘으면 true.
        public bool TryForesee(FiringIncident incident)
        {
            if (!foresight || !(incident.def.Worker is IncidentWorker_RaidEnemy) || !(incident.parms.target is Map map) || !map.IsPlayerHome
                || !map.mapPawns.FreeColonistsSpawned.TryRandomElement(out Pawn dreamer) || !incident.def.Worker.CanFireNow(incident.parms))
            {
                return false;
            }

            foresight = false;
            Find.Storyteller.incidentQueue.Add(incident.def, Find.TickManager.TicksGame + GenDate.TicksPerDay, incident.parms, GenDate.TicksPerDay / 4);
            Find.LetterStack.ReceiveLetter("AnimaPilgrims_ForesightLabel".Translate(), "AnimaPilgrims_ForesightText".Translate(dreamer.LabelShort),
                LetterDefOf.NegativeEvent, dreamer);
            return true;
        }

        public void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                Refresh(); // 사라진 사람을 참조로 저장하지 않게 합니다.
            }

            Scribe_Collections.Look(ref records, "records", LookMode.Deep);
            Scribe_References.Look(ref elder, "elder");
            Scribe_Values.Look(ref chapter, "chapter", 1);
            Scribe_Values.Look(ref attacked, "attacked");
            Scribe_Values.Look(ref foresight, "foresight");
            Scribe_Values.Look(ref started, "started");
            Scribe_Values.Look(ref previousElder, "previousElder");
            Scribe_References.Look(ref hunters, "hunters");
            Scribe_Values.Look(ref dressed, "dressedNoble");
            if (Scribe.mode == LoadSaveMode.PostLoadInit && records == null)
            {
                records = new List<PilgrimRecord>();
            }
        }
    }

    // 떠난 순례자를 게임이 정리하지 않고 남겨 두게 합니다.
    [HarmonyPatch(typeof(WorldPawns), nameof(WorldPawns.PassToWorld))]
    public static class Patch_WorldPawns_PassToWorld
    {
        public static void Prefix(Pawn pawn, ref PawnDiscardDecideMode discardMode)
        {
            if (discardMode == PawnDiscardDecideMode.Decide && pawn != null && !pawn.Dead
                && pawn.Faction?.def == PilgrimDefOf.AnimaPilgrims_Faction && PilgrimStory.Current?.Has(pawn) == true)
            {
                discardMode = PawnDiscardDecideMode.KeepForever;
            }
        }
    }

    // 예지몽. 대기열에서 나온 사건(미뤄 둔 습격 포함)은 건드리지 않습니다.
    [HarmonyPatch(typeof(Storyteller), nameof(Storyteller.TryFire))]
    public static class Patch_Storyteller_TryFire
    {
        public static bool Prefix(FiringIncident fi, bool queued, ref bool __result)
        {
            if (queued || PilgrimStory.Current?.TryForesee(fi) != true)
            {
                return true;
            }

            __result = true;
            return false;
        }
    }
}
