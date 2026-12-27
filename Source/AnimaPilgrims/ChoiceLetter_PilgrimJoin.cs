using System.Collections.Generic;
using RimWorld;
using Verse;

namespace AnimaPilgrims
{
    // 3번째 이야기의 보상: 순례자 한 명이 합류를 청합니다. 그 사람이 맵을 떠나면 편지도 사라집니다.
    public class ChoiceLetter_PilgrimJoin : ChoiceLetter
    {
        public Pawn pawn;

        private bool Available => pawn != null && pawn.Spawned && !pawn.Dead && pawn.HostFaction == null
            && pawn.Faction?.def == PilgrimDefOf.AnimaPilgrims_Faction && !pawn.Faction.HostileTo(Faction.OfPlayer);

        public override bool CanDismissWithRightClick => false;

        public override bool CanShowInLetterStack => base.CanShowInLetterStack && Available;

        public override IEnumerable<DiaOption> Choices
        {
            get
            {
                if (ArchivedOnly || !Available)
                {
                    yield return Option_Close;
                    yield break;
                }

                yield return new DiaOption("AnimaPilgrims_JoinAccept".Translate())
                {
                    action = () =>
                    {
                        if (Available)
                        {
                            RecruitUtility.Recruit(pawn, Faction.OfPlayer, null);
                        }

                        Find.LetterStack.RemoveLetter(this);
                    },
                    resolveTree = true
                };
                yield return Option_Reject;
                yield return Option_Postpone;
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref pawn, "pawn");
        }

        public static void Send(Pawn pawn, string name)
        {
            ChoiceLetter_PilgrimJoin letter = (ChoiceLetter_PilgrimJoin)LetterMaker.MakeLetter("AnimaPilgrims_JoinLabel".Translate(),
                "AnimaPilgrims_JoinText".Translate(name), PilgrimDefOf.AnimaPilgrims_JoinLetter, new LookTargets(pawn), pawn.Faction);
            letter.title = letter.Label;
            letter.pawn = pawn;
            Find.LetterStack.ReceiveLetter(letter);
        }
    }
}
