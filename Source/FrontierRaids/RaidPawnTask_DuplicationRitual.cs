using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;
using Verse.Sound;

namespace FrontierRaids
{
    // 습격 22: 복제술사 한 명의 진행. 자리로 이동 → 무기 2점 내려놓기 → (의식 3시간 → 복제 → 복제체가 무기 장착) × 2.
    // 모든 술사가 끝나면 LordJob_DuplicatorRitual에 알려 돌격합니다. 연출은 게임의 광신도 의식(PsychicRitualToil_InvokeHorax)과 같은 효과·소리입니다.
    public class RaidPawnTask_DuplicationRitual : FrontierRaidPawnTask
    {
        private const int RitualTicks = GenDate.TicksPerHour * 3;
        private const int MaxTravelTicks = GenDate.TicksPerHour / 2; // 몇 칸 옮기는 시간. 그 안에 못 가면 그 자리에서 시작
        private const int MaxEquipTicks = 600;                       // 이 안에 무기를 못 들면 나무 철퇴
        private const int CompleteSoundTicks = 300;
        private const float CandleRadius = 2.5f;
        private const int CandleCount = 6;

        private enum Stage : byte
        {
            Travel,
            Ritual,
            Equip,
            Done
        }

        public Lord lord;
        public List<Thing> weapons = new List<Thing>();
        private Stage stage;
        private int stageStartTick = -1;
        private int completed;
        private Pawn clone;

        // 연출용. 저장하지 않으며 불러오면 다시 만듭니다.
        private Effecter ongoing;
        private Effecter completeSoon;
        private Effecter progressBar;
        private Sustainer soundHuman;
        private Sustainer soundOngoing;
        private bool completeSoundPlayed;
        private readonly List<Mote> motes = new List<Mote>();

        // 2026-12-24 사용자 결정: 기존 색과 붉은색을 번갈아(4초 주기) 표시. 붉은 원은 직접 그리고, 고리·그림자·촛불 모트에도 붉은색을 입힙니다.
        private const int ColorCycleTicks = 240;
        private static readonly Color RitualRed = new Color(1f, 0.12f, 0.08f);

        // 0이면 기존 색, 1이면 붉은색.
        private float RedAmount => 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * (TicksInStage % ColorCycleTicks) / ColorCycleTicks);

        // MapComponentUpdate에서 화면에 보이는 맵일 때만 부릅니다.
        public void DrawGlow()
        {
            if (stage == Stage.Ritual && ongoing != null && pawn != null && pawn.Spawned)
            {
                RitualGlowDrawer.Draw(pawn.DrawPos, CandleRadius * 2f + 1f, RitualRed, RedAmount * 0.6f);
            }
        }

        private int TicksInStage => Find.TickManager.TicksGame - stageStartTick;

        public override bool TickTask(Map map)
        {
            if (!(lord?.CurLordToil is LordToil_DuplicatorRitual) || !pawn.Spawned || pawn.Downed)
            {
                if (stage == Stage.Ritual && pawn.Spawned)
                {
                    TargetInfo at = new TargetInfo(pawn.Position, map);
                    SoundDefOf.PsychicRitual_Interrupted.PlayOneShot(at);
                    SoundDefOf.PsychicRitual_Interrupted_Human.PlayOneShot(at);
                }

                return true;
            }

            if (stageStartTick < 0)
            {
                stageStartTick = Find.TickManager.TicksGame;
            }

            switch (stage)
            {
                case Stage.Travel:
                    TickTravel(map);
                    break;
                case Stage.Ritual:
                    TickEffects(map);
                    if (TicksInStage >= RitualTicks)
                    {
                        CompleteRitual(map);
                    }

                    break;
                case Stage.Equip:
                    if (pawn.IsHashIntervalTick(30) && CloneArmed())
                    {
                        SetStage(completed < IncidentWorker_RaidDuplicator.WeaponsPerDuplicator ? Stage.Ritual : Stage.Done);
                    }

                    break;
                case Stage.Done:
                    if (pawn.IsHashIntervalTick(60) && OtherTasks(map).All(t => t.stage == Stage.Done))
                    {
                        lord.ReceiveMemo(LordJob_DuplicatorRitual.DoneMemo);
                        return true;
                    }

                    break;
            }

            return false;
        }

        private IEnumerable<RaidPawnTask_DuplicationRitual> OtherTasks(Map map)
        {
            return FrontierRaidUtility.RaidComp(map).Tasks.OfType<RaidPawnTask_DuplicationRitual>().Where(t => t != this && t.lord == lord);
        }

        private void SetStage(Stage next)
        {
            stage = next;
            stageStartTick = Find.TickManager.TicksGame;
            completeSoundPlayed = false;
        }

        private void TickTravel(Map map)
        {
            if (!pawn.IsHashIntervalTick(30))
            {
                return;
            }

            LordJob_DuplicatorRitual job = (LordJob_DuplicatorRitual)lord.LordJob;
            if (!pawn.Position.InHorDistOf(job.CellOf(pawn), 1.5f) && TicksInStage < MaxTravelTicks)
            {
                return;
            }

            // 도착한 칸을 의식 자리로 삼고 임무를 '의식'으로 바꿉니다.
            job.SetCell(pawn, pawn.Position);
            pawn.pather?.StopDead();
            lord.CurLordToil.UpdateAllDuties();
            pawn.jobs?.EndCurrentJob(JobCondition.InterruptForced);

            for (int i = 0; i < weapons.Count; i++)
            {
                Thing weapon = weapons[i];
                if (weapon != null && pawn.inventory.innerContainer.Contains(weapon)
                    && pawn.inventory.innerContainer.TryDrop(weapon, pawn.Position, map, ThingPlaceMode.Near, out Thing dropped))
                {
                    dropped.SetForbidden(true, false);
                    weapons[i] = dropped;
                }
            }

            if (!OtherTasks(map).Any(t => t.stage != Stage.Travel))
            {
                Messages.Message("FrontierRaids_DuplicatorRitualStarted".Translate(), pawn, MessageTypeDefOf.ThreatSmall);
            }

            SetStage(Stage.Ritual);
        }

        private void CompleteRitual(Map map)
        {
            EndEffects();
            EffecterDefOf.PsychicRitual_Complete.SpawnMaintained(pawn.Position, map, 1f);
            completed++;
            clone = null;

            // 정착민을 먼저, 안 되면 근처의 습격자 한 명을 복제합니다.
            Pawn original = DuplicationUtility.BestColonist(map);
            if (!TryClone(original, map))
            {
                original = lord.ownedPawns
                    .Where(p => p != pawn && p.Spawned && !p.Dead && p.RaceProps.Humanlike)
                    .OrderBy(p => p.Position.DistanceToSquared(pawn.Position))
                    .FirstOrDefault() ?? pawn;
                TryClone(original, map);
            }

            if (clone != null)
            {
                Messages.Message("FrontierRaids_DuplicatorCloned".Translate(original.LabelShort), clone, MessageTypeDefOf.ThreatSmall);
            }

            SetStage(Stage.Equip);
        }

        private bool TryClone(Pawn original, Map map)
        {
            if (original == null)
            {
                return false;
            }

            try
            {
                IntVec3 cell = CellFinder.RandomClosewalkCellNear(pawn.Position, map, 3);
                if (!AnomalyUtility.TryDuplicatePawn(original, cell, map, out Pawn made, lord.faction, true, false, false)
                    || made == null || !made.Spawned)
                {
                    return false;
                }

                made.equipment?.DestroyAllEquipment(); // 무기는 바닥의 것을 씁니다.
                lord.AddPawn(made);
                clone = made;
                return true;
            }
            catch (System.Exception e)
            {
                Log.Warning("[FrontierRaids] Duplicator raid: failed to duplicate " + original.LabelShort + ": " + e);
                return false;
            }
        }

        // 복제체가 무기를 들었거나 더 기다릴 필요가 없으면 true.
        private bool CloneArmed()
        {
            if (clone == null || !clone.Spawned || clone.Dead || clone.Downed || clone.equipment == null || clone.equipment.Primary != null
                || clone.WorkTagIsDisabled(WorkTags.Violent))
            {
                return true;
            }

            Thing weapon = completed - 1 < weapons.Count ? weapons[completed - 1] : null;
            bool usable = weapon != null && weapon.Spawned && weapon.Map == clone.Map && EquipmentUtility.CanEquip(weapon, clone)
                && clone.CanReserveAndReach(weapon, PathEndMode.ClosestTouch, Danger.Deadly);
            if (usable && TicksInStage < MaxEquipTicks)
            {
                if (clone.CurJobDef != JobDefOf.Equip)
                {
                    clone.jobs.StartJob(JobMaker.MakeJob(JobDefOf.Equip, weapon), JobCondition.InterruptForced);
                }

                return false;
            }

            if (DuplicationUtility.MakeWoodenMace() is ThingWithComps mace)
            {
                clone.equipment.AddEquipment(mace);
            }

            return true;
        }

        private void TickEffects(Map map)
        {
            IntVec3 cell = pawn.Position;
            TargetInfo target = new TargetInfo(cell, map);
            int ticksLeft = RitualTicks - TicksInStage;

            if (ongoing == null)
            {
                ongoing = EffecterDefOf.PsychicRitual_Sustained.Spawn(cell, map, 1f);
                AddMote(MoteMaker.MakeAttachedOverlay(pawn, ThingDefOf.Mote_HateChantShadow, Vector3.zero));
                AddMote(MoteMaker.MakeAttachedOverlay(pawn, ThingDefOf.Mote_PsychicRitualInvocation, Vector3.zero));
                ThingDef[] candles = { ThingDefOf.Mote_RitualCandleA, ThingDefOf.Mote_RitualCandleB, ThingDefOf.Mote_RitualCandleC };
                for (int i = 0; i < CandleCount; i++)
                {
                    float angle = 2f * Mathf.PI * i / CandleCount;
                    Vector3 loc = cell.ToVector3Shifted() + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * CandleRadius;
                    if (loc.ToIntVec3().InBounds(map))
                    {
                        AddMote(MoteMaker.MakeStaticMote(loc, map, candles[i % candles.Length], 1f, true, 0f));
                    }
                }
            }

            ongoing.EffectTick(target, target);
            foreach (Mote mote in motes)
            {
                if (!mote.Destroyed)
                {
                    mote.Maintain();
                    mote.instanceColor = Color.Lerp(Color.white, RitualRed, RedAmount);
                }
            }

            if (completeSoon == null && ticksLeft <= EffecterDefOf.PsychicRitual_CompleteSoon.maintainTicks)
            {
                completeSoon = EffecterDefOf.PsychicRitual_CompleteSoon.Spawn(target, target, 1f);
            }

            completeSoon?.EffectTick(target, target);

            if (progressBar == null)
            {
                progressBar = EffecterDefOf.ProgressBarAlwaysVisible.SpawnAttached(pawn, map, 1f);
            }

            progressBar.EffectTick(pawn, TargetInfo.Invalid);
            if (progressBar.children.Count > 0 && progressBar.children[0] is SubEffecter_ProgressBar bar && bar.mote != null)
            {
                bar.mote.progress = Mathf.Clamp01((float)TicksInStage / RitualTicks);
                bar.mote.alwaysShow = true;
            }

            if (ticksLeft > CompleteSoundTicks)
            {
                Sustain(ref soundHuman, SoundDefOf.PsychicRitual_Ongoing_Human, target);
                if (TicksInStage >= RitualTicks * 0.6f)
                {
                    Sustain(ref soundOngoing, SoundDefOf.PsychicRitual_Ongoing, target);
                }
            }
            else if (!completeSoundPlayed)
            {
                completeSoundPlayed = true;
                SoundDefOf.PsychicRitual_Complete.PlayOneShot(target);
            }

            if (Rand.MTBEventOccurs(8f, 60f, 1f))
            {
                SocialInteractionUtility.ImitateInteractionWithNoPawn(pawn, InteractionDefOf.CreepyWords);
            }
        }

        private void AddMote(Mote mote)
        {
            if (mote != null)
            {
                motes.Add(mote);
            }
        }

        // 매 틱 유지하지 않으면 저절로 끝나는 방식이라 따로 끊지 않아도 됩니다.
        private static void Sustain(ref Sustainer sustainer, SoundDef sound, TargetInfo target)
        {
            if (sustainer == null || sustainer.Ended)
            {
                sustainer = sound.TrySpawnSustainer(SoundInfo.InMap(target, MaintenanceType.PerTick));
            }

            sustainer?.Maintain();
        }

        private void EndEffects()
        {
            ongoing?.Cleanup();
            completeSoon?.Cleanup();
            progressBar?.Cleanup();
            ongoing = completeSoon = progressBar = null;
            soundHuman = soundOngoing = null;
            motes.Clear(); // 유지를 멈추면 서서히 사라집니다.
        }

        public override void Finish()
        {
            EndEffects();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref lord, "lord");
            Scribe_References.Look(ref clone, "clone");
            Scribe_Values.Look(ref stage, "stage");
            Scribe_Values.Look(ref stageStartTick, "stageStartTick", -1);
            Scribe_Values.Look(ref completed, "completed");
            if (Scribe.mode == LoadSaveMode.Saving)
            {
                // 부서진 무기는 저장하지 않되, 순서(1회차, 2회차)가 바뀌지 않게 빈칸으로 둡니다.
                for (int i = 0; i < weapons.Count; i++)
                {
                    if (weapons[i] != null && weapons[i].Destroyed)
                    {
                        weapons[i] = null;
                    }
                }
            }

            Scribe_Collections.Look(ref weapons, "weapons", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && weapons == null)
            {
                weapons = new List<Thing>();
            }
        }
    }

    // 습격 22: 바닥에 부드럽게 퍼지는 빛 원. 텍스처를 직접 만들어 씁니다.
    [StaticConstructorOnStartup]
    public static class RitualGlowDrawer
    {
        private const int Size = 128;
        private static readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
        private static Material material;

        public static void Draw(Vector3 pos, float diameter, Color color, float alpha)
        {
            if (alpha <= 0.01f)
            {
                return;
            }

            if (material == null)
            {
                material = MaterialPool.MatFrom(MakeGlowTexture(), ShaderDatabase.Transparent, Color.white);
            }

            color.a = alpha;
            Block.SetColor(ShaderPropertyIDs.Color, color);
            pos.y = AltitudeLayer.MoteLow.AltitudeFor();
            Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(pos, Quaternion.identity, new Vector3(diameter, 1f, diameter)), material, 0, null, 0, Block);
        }

        private static Texture2D MakeGlowTexture()
        {
            Texture2D tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            float r = Size / 2f;
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float dx = x + 0.5f - r;
                    float dy = y + 0.5f - r;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) / r);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * (2f - a)));
                }
            }

            tex.Apply();
            return tex;
        }
    }
}
