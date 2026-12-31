using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace FrontierRaids
{
    // 2026-12-31 사용자 요청: 정착지 화면에서도 보이도록, 세계 지도의 '대규모 습격대' 표시마다 오른쪽 알림 목록에
    // 붉은색으로 남은 시간을 한 줄씩 보여 줍니다. 클릭하면 게임 기본 동작으로 세계 지도의 그 습격대로 이동합니다.
    // 게임은 Alert의 말단 클래스마다 하나씩만 만들므로, 줄 수만큼 클래스를 두고 도착이 빠른 순서로 나눠 맡습니다.
    public abstract class Alert_EndingRaidMarker : Alert
    {
        private static readonly Color TextColor = new Color(1f, 0.35f, 0.3f);
        private static readonly Color BackColor = new Color(0.25f, 0f, 0f, 0.6f);
        private static readonly List<WorldObject_EndingRaidMarker> tmpMarkers = new List<WorldObject_EndingRaidMarker>();

        // 도착이 빠른 순서로 몇 번째 습격대인지(0부터).
        protected abstract int Index { get; }

        protected Alert_EndingRaidMarker()
        {
            defaultPriority = AlertPriority.High;
        }

        protected override Color BGColor => BackColor;

        private WorldObject_EndingRaidMarker Marker
        {
            get
            {
                tmpMarkers.Clear();
                List<WorldObject> all = Find.WorldObjects.AllWorldObjects;
                for (int i = 0; i < all.Count; i++)
                {
                    // 습격 18(은 요구)도 같은 클래스를 쓰므로 엔딩 표시 Def만 셉니다.
                    if (all[i] is WorldObject_EndingRaidMarker marker && !marker.Destroyed
                        && marker.def.defName == WorldObject_EndingRaidMarker.DefName)
                    {
                        tmpMarkers.Add(marker);
                    }
                }

                tmpMarkers.SortBy(m => m.arrivalTick, m => m.ID);
                WorldObject_EndingRaidMarker result = Index < tmpMarkers.Count ? tmpMarkers[Index] : null;
                tmpMarkers.Clear();
                return result;
            }
        }

        public override AlertReport GetReport()
        {
            WorldObject_EndingRaidMarker marker = Marker;
            return marker != null ? AlertReport.CulpritIs(marker) : AlertReport.Inactive;
        }

        public override string GetLabel()
        {
            WorldObject_EndingRaidMarker marker = Marker;
            return marker == null
                ? string.Empty
                : (marker.LabelCap + ": " + marker.TicksUntilArrival.ToStringTicksToPeriod()).Colorize(TextColor);
        }

        public override TaggedString GetExplanation()
        {
            return Marker?.def.description ?? string.Empty;
        }
    }

    // 엔딩 하나에 습격대 3개. 우주선과 왕족 승천이 겹치는 경우까지 6줄.
    public class Alert_EndingRaidMarker1 : Alert_EndingRaidMarker { protected override int Index => 0; }

    public class Alert_EndingRaidMarker2 : Alert_EndingRaidMarker { protected override int Index => 1; }

    public class Alert_EndingRaidMarker3 : Alert_EndingRaidMarker { protected override int Index => 2; }

    public class Alert_EndingRaidMarker4 : Alert_EndingRaidMarker { protected override int Index => 3; }

    public class Alert_EndingRaidMarker5 : Alert_EndingRaidMarker { protected override int Index => 4; }

    public class Alert_EndingRaidMarker6 : Alert_EndingRaidMarker { protected override int Index => 5; }
}
