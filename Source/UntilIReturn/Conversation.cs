// 스포일러 주의
using System.Collections.Generic;
using AnimaPilgrims;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace UntilIReturn
{
    // 찾아온 사람과의 대화 창.
    public static class Conversation
    {
        private const int KeenSocial = 8; // 사교가 이 이상이면 태도를 읽습니다.

        public static void Open(Pawn talker, Pawn stranger)
        {
            Story story = Story.Current;
            if (story == null || !(stranger?.GetLord()?.LordJob is LordJob_Stranger job) || story.stranger != stranger)
            {
                return;
            }

            Role role = job.role;
            if (role > Role.Owner)
            {
                OpenLate(story, talker, stranger, role);
                return;
            }

            string greeting = role == Role.Owner && story.ownerVisits > 0 ? "UntilIReturn_Greet_OwnerAgain" : "UntilIReturn_Greet_" + role;
            TaggedString text = greeting.Translate(story.offer);
            if (talker.skills != null && talker.skills.GetSkill(SkillDefOf.Social).Level >= KeenSocial)
            {
                text += "\n\n" + ("UntilIReturn_Notice_" + role).Translate(talker.LabelShort);
            }

            DiaNode root = new DiaNode(text);
            string what = role == Role.Owner ? "UntilIReturn_What_" + story.cry : role == Role.Mourner ? "UntilIReturn_What_" + story.falseCry
                : "UntilIReturn_What_" + role;
            root.options.Add(Ask("UntilIReturn_AskWhat", what, root));
            root.options.Add(Ask("UntilIReturn_AskCourier", "UntilIReturn_Courier_" + role, root));
            if (role != Role.Buyer)
            {
                root.options.Add(Ask("UntilIReturn_AskPart", "UntilIReturn_Part_" + role, root, story.PartLabel));
            }

            bool ready = story.box != null && story.box.Spawned && story.box.Map == stranger.Map;
            DiaOption near = new DiaOption("UntilIReturn_LetNear".Translate());
            if (role == Role.Buyer)
            {
                near = Ask("UntilIReturn_LetNear", "UntilIReturn_Near_Buyer", root);
            }
            else
            {
                near.resolveTree = true;
                near.action = () => stranger.GetLord()?.ReceiveMemo(LordJob_Stranger.ApproachMemo);
                DisableUnless(near, ready);
            }

            root.options.Add(near);

            DiaOption give = new DiaOption((role == Role.Buyer ? "UntilIReturn_Sell" : "UntilIReturn_Give").Translate(story.offer))
            {
                resolveTree = true,
                action = () =>
                {
                    Job haul = JobMaker.MakeJob(StoryDefOf.UntilIReturn_HandOver, story.box, stranger);
                    haul.count = 1;
                    story.box.SetForbidden(false, false);
                    talker.jobs.TryTakeOrderedJob(haul, JobTag.Misc);
                }
            };
            DisableUnless(give, ready && talker.CanReserveAndReach(story.box, PathEndMode.ClosestTouch, Danger.Deadly));
            root.options.Add(give);

            root.options.Add(new DiaOption("UntilIReturn_SendAway".Translate())
            {
                resolveTree = true,
                action = () => story.Refuse(stranger, false)
            });
            root.options.Add(new DiaOption("UntilIReturn_Later".Translate()) { resolveTree = true });
            Find.WindowStack.Add(new Dialog_NodeTree(root, true, false, stranger.LabelShortCap));
        }

        // 2~3년 차에 찾아오는 사람들.
        private static void OpenLate(Story story, Pawn talker, Pawn stranger, Role role)
        {
            string variant = role == Role.Envoy ? (story.envoyHonest ? "Plain" : "Sweet") : role == Role.Bearer ? (story.copyGenuine ? "Silent" : "Even")
                : role == Role.Child ? (story.Kind ? "Kind" : "Cruel") : "";
            TaggedString text = ("UntilIReturn_Greet_" + role + (role == Role.Child ? variant : role == Role.Bearer && story.route != Route.Home ? "Alone" : "")).Translate(talker.LabelShort);
            if (role != Role.Child && talker.skills != null && talker.skills.GetSkill(SkillDefOf.Social).Level >= KeenSocial)
            {
                text += "\n\n" + ("UntilIReturn_Notice_" + role + variant).Translate(talker.LabelShort);
            }

            DiaNode root = new DiaNode(text);
            root.options.Add(Ask("UntilIReturn_Ask1_" + role, "UntilIReturn_Say1_" + role + (role == Role.Child ? story.route.ToString() : variant), root));
            root.options.Add(Ask("UntilIReturn_Ask2_" + role, "UntilIReturn_Say2_" + role + variant, root));
            if (role != Role.Child)
            {
                root.options.Add(new DiaOption(("UntilIReturn_Accept_" + role).Translate())
                {
                    resolveTree = true,
                    action = () => story.LateAnswer(stranger, true)
                });
                root.options.Add(new DiaOption("UntilIReturn_SendAway".Translate())
                {
                    resolveTree = true,
                    action = () => story.LateAnswer(stranger, false)
                });
            }

            root.options.Add(new DiaOption("UntilIReturn_Later".Translate()) { resolveTree = true });
            Find.WindowStack.Add(new Dialog_NodeTree(root, true, false, stranger.LabelShortCap));
        }

        private static void DisableUnless(DiaOption option, bool ready)
        {
            if (!ready)
            {
                option.Disable("UntilIReturn_BoxNotHere".Translate());
            }
        }

        private static DiaOption Ask(string question, string answer, DiaNode root, string arg = "")
        {
            DiaNode node = new DiaNode(answer.Translate(arg));
            node.options.Add(new DiaOption("UntilIReturn_Back".Translate()) { link = root });
            return new DiaOption(question.Translate(arg)) { link = node };
        }
    }

    // 3년 차의 마지막 선택.
    public class ChoiceLetter_Final : ChoiceLetter
    {
        private static bool Available => Story.Current?.act == Act.Choice;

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

                yield return Choice(FinalChoice.Stay);
                Map map = Story.Current.child?.MapHeld;
                if (map != null && PilgrimUtility.FindTree(map) != null)
                {
                    yield return Choice(FinalChoice.Tree);
                }

                yield return Choice(FinalChoice.Free);
                yield return Option_Postpone;
            }
        }

        private DiaOption Choice(FinalChoice choice)
        {
            return new DiaOption(("UntilIReturn_Final_" + choice).Translate())
            {
                resolveTree = true,
                action = () =>
                {
                    Find.LetterStack.RemoveLetter(this);
                    Story.Current.ResolveFinal(choice);
                }
            };
        }
    }

    // 새벽의 선택.
    public class ChoiceLetter_Dawn : ChoiceLetter
    {
        private static bool Available => Story.Current?.phase == Phase.Dawn;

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

                yield return Choice("UntilIReturn_DawnGo", DawnChoice.Go);
                yield return Choice("UntilIReturn_DawnStay", DawnChoice.Stay);
                Map map = Story.Current.box?.MapHeld;
                if (map != null && PilgrimUtility.FindTree(map) != null)
                {
                    yield return Choice("UntilIReturn_DawnTree", DawnChoice.Tree);
                }

                yield return Option_Postpone;
            }
        }

        private DiaOption Choice(string key, DawnChoice choice)
        {
            return new DiaOption(key.Translate())
            {
                resolveTree = true,
                action = () =>
                {
                    Find.LetterStack.RemoveLetter(this);
                    Story.Current.ResolveDawn(choice);
                }
            };
        }
    }
}
