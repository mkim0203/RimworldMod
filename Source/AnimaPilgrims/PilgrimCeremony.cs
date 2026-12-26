using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace AnimaPilgrims
{
    // 의식 연출: 이데올로기 취임식(역할 변경 의식)처럼 배경음, 빛줄기, 흩날리는 잎, 연설 효과를 냅니다.
    // 이데올로기가 없으면 그 DLC의 소리와 그림은 빠지고 기본 게임 효과만 나옵니다. 저장하지 않습니다.
    public class PilgrimCeremony
    {
        private static readonly Color[] LeafColors =
        {
            new Color(0.45f, 0.95f, 0.85f), new Color(0.6f, 0.9f, 0.75f), new Color(0.72f, 0.97f, 0.45f)
        };

        private Sustainer music;
        private Mote rays;

        public void Tick(Thing tree, Pawn speaker)
        {
            Map map = tree.Map;
            if (music == null || music.Ended)
            {
                SoundDef sound = DefDatabase<SoundDef>.GetNamedSilentFail("RitualSustainer_Animalist");
                music = sound?.TrySpawnSustainer(SoundInfo.InMap(new TargetInfo(tree), MaintenanceType.PerTick));
            }

            music?.Maintain();

            if (rays == null || rays.Destroyed)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail("Mote_RitualGlowRays");
                rays = def == null ? null : MoteMaker.MakeStaticMote(tree.DrawPos, map, def, 0.7f, true, 0f);
            }

            rays?.Maintain();

            int now = Find.TickManager.TicksGame;
            if (now % 23 == 0)
            {
                ThrowLeaf(tree, "LeafFlipped", new Vector3(-5f, 0f, 3f), 1f);
                ThrowLeaf(tree, "Leaf", new Vector3(5f, 0f, -3f), -1f);
            }

            if (now % 45 == 0)
            {
                FleckDef lines = DefDatabase<FleckDef>.GetNamedSilentFail("SpeechLines");
                if (lines != null)
                {
                    FleckMaker.Static(speaker.DrawPos + new Vector3(0f, 0f, 0.5f), map, lines, 1f);
                }
            }

            if (now % 480 == 0)
            {
                MoteMaker.MakeSpeechBubble(speaker, JobDriver_GiveSpeech.moteIcon);
            }

            if (now % 600 == 0)
            {
                FleckMaker.Static(tree.Position, map, FleckDefOf.PsycastAreaEffect, 4f);
            }
        }

        private static void ThrowLeaf(Thing tree, string defName, Vector3 offset, float direction)
        {
            FleckDef def = DefDatabase<FleckDef>.GetNamedSilentFail(defName);
            if (def == null)
            {
                return;
            }

            Vector3 at = tree.DrawPos + offset + new Vector3(Rand.Range(-2.5f, 2.5f), 0f, Rand.Range(-3f, 3f));
            if (!at.ToIntVec3().InBounds(tree.Map))
            {
                return;
            }

            FleckCreationData leaf = FleckMaker.GetDataStatic(at, tree.Map, def, 1f);
            leaf.velocityAngle = direction > 0f ? 90f : 270f;
            leaf.velocitySpeed = Rand.Range(1.8f, 2.2f);
            leaf.rotation = Rand.Range(0f, 360f);
            leaf.instanceColor = LeafColors.RandomElement();
            tree.Map.flecks.CreateFleck(leaf);
        }

        public static void Finish(Thing tree)
        {
            DefDatabase<SoundDef>.GetNamedSilentFail("RitualConclusion_Positive")?.PlayOneShot(new TargetInfo(tree));
            FleckMaker.Static(tree.Position, tree.Map, FleckDefOf.PsycastAreaEffect, 10f);
        }

        public static SoundDef SpeechSound(Pawn speaker)
        {
            string gender = speaker.gender == Gender.Female ? "Female" : "Male";
            return DefDatabase<SoundDef>.GetNamedSilentFail("Speech_Ideoligious_" + gender)
                ?? DefDatabase<SoundDef>.GetNamedSilentFail("Speech_Throne_" + gender);
        }

        // 진행자는 나무 바로 앞(남쪽)에 섭니다. 막혀 있으면 나무 옆 빈칸.
        public static IntVec3 SpeakerSpot(Pawn pawn, Thing tree)
        {
            IntVec3 front = tree.Position + IntVec3.South;
            return GenAdj.CellsAdjacent8Way(tree).OrderBy(c => c.DistanceToSquared(front))
                .FirstOrDefault(c => c.InBounds(pawn.Map) && c.Standable(pawn.Map) && pawn.CanReach(c, PathEndMode.OnCell, Danger.Some));
        }

        // 나머지는 나무를 둥글게 둘러쌉니다(약 4칸 거리부터 채움).
        public static Job AttendJob(Pawn pawn, LordJob_AnimaPilgrims camp)
        {
            if (!camp.TreeAlive)
            {
                return null;
            }

            IntVec3 root = camp.tree.Position;
            IntVec3 spot = GenRadial.RadialCellsAround(root, 6.9f, false).Where(c => !c.InHorDistOf(root, 2.9f)).InRandomOrder()
                .OrderBy(c => Mathf.RoundToInt(Mathf.Abs(c.DistanceTo(root) - 4f)))
                .FirstOrDefault(c => c.InBounds(pawn.Map) && c.Standable(pawn.Map) && pawn.CanReserveAndReach(c, PathEndMode.OnCell, Danger.Some));
            return spot == default ? null : JobMaker.MakeJob(PilgrimDefOf.AnimaPilgrims_Attend, spot, camp.tree);
        }
    }
}
