using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace FrontierRaids
{
    // 2026-12-21 사용자 요청: 세계 지도 연출. 엔딩 경고(1일차) 때 기지에서 떨어진 임의의 지점에 '대규모 습격대' 표시를 만들고,
    // 상단(캐러밴)처럼 길을 따라 기지로 이동해 실제 습격 시각(7일차, +6시간, +12시간)에 도착합니다.
    // 표시는 연출일 뿐이고 실제 습격은 GameComponent_EndingRaid가 일정대로 일으킵니다. 도착하면 사라지고, 엔딩이 취소되면 함께 지웁니다.
    public class WorldObject_EndingRaidMarker : WorldObject
    {
        public const string DefName = "FrontierRaids_EndingRaidMarker";
        private const int MinDistance = 30;
        private const int MaxDistance = 50;

        public string key;
        public PlanetTile startTile = PlanetTile.Invalid;
        public PlanetTile destTile = PlanetTile.Invalid;
        public int departTick;
        public int arrivalTick;

        // 지나가는 타일 목록(출발→도착). 저장하지 않고 필요할 때 다시 구합니다.
        private List<PlanetTile> path;

        // 2026-12-21 사용자 테스트: 멀리서는 확장 아이콘(빨강), 가까이서는 기본 재질(흰색)로 그려져 색이 바뀜.
        // → 가까이서 쓰는 재질도 아이콘 색으로 만듦(게임 원본 WorldObjectDef.Material과 같은 셰이더·렌더 큐 3550).
        // Def마다 따로(습격 18 표시가 같은 클래스를 씀).
        private static readonly Dictionary<WorldObjectDef, Material> cachedMaterials = new Dictionary<WorldObjectDef, Material>();

        public override Material Material
        {
            get
            {
                if (!cachedMaterials.TryGetValue(def, out Material mat))
                {
                    Color color = def.expandingIconColor ?? new Color(0.9f, 0.2f, 0.2f);
                    mat = MaterialPool.MatFrom(def.texture, ShaderDatabase.WorldOverlayTransparentLit, color, 3550);
                    cachedMaterials[def] = mat;
                }

                return mat;
            }
        }

        public int TicksUntilArrival => Mathf.Max(0, arrivalTick - Find.TickManager.TicksGame);

        public static bool TryFindStartTile(PlanetTile home, out PlanetTile start)
        {
            return TileFinder.TryFindPassableTileWithTraversalDistance(home, MinDistance, MaxDistance, out start,
                null, false, TileFinderMode.Random, false, false);
        }

        // defName: 습격 18(은 요구)의 보복 습격대 표시는 같은 클래스에 다른 Def(FrontierRaids_ExtortionRaidMarker)를 씁니다.
        public static WorldObject_EndingRaidMarker Spawn(string key, PlanetTile start, PlanetTile dest, int arrivalTick, string defName = DefName)
        {
            WorldObjectDef def = DefDatabase<WorldObjectDef>.GetNamedSilentFail(defName);
            if (def == null || !start.Valid || !dest.Valid)
            {
                return null;
            }

            WorldObject_EndingRaidMarker marker = (WorldObject_EndingRaidMarker)WorldObjectMaker.MakeWorldObject(def);
            marker.key = key;
            marker.startTile = start;
            marker.destTile = dest;
            marker.departTick = Find.TickManager.TicksGame;
            marker.arrivalTick = arrivalTick;
            marker.Tile = start;
            Find.WorldObjects.Add(marker);
            return marker;
        }

        private List<PlanetTile> Path
        {
            get
            {
                if (path == null)
                {
                    path = new List<PlanetTile>();
                    if (startTile.Valid && destTile.Valid && startTile.Layer == destTile.Layer)
                    {
                        using (WorldPath found = startTile.Layer.Pather.FindPath(startTile, destTile, null, null))
                        {
                            if (found != null && found.Found)
                            {
                                // NodesReversed: 맨 뒤가 출발 타일.
                                for (int i = found.NodesReversed.Count - 1; i >= 0; i--)
                                {
                                    path.Add(found.NodesReversed[i]);
                                }
                            }
                        }
                    }

                    if (path.Count < 2)
                    {
                        path.Clear();
                        path.Add(startTile);
                        path.Add(destTile);
                    }
                }

                return path;
            }
        }

        private float Progress
        {
            get
            {
                int total = Mathf.Max(1, arrivalTick - departTick);
                return Mathf.Clamp01((float)(Find.TickManager.TicksGame - departTick) / total);
            }
        }

        public override Vector3 DrawPos
        {
            get
            {
                List<PlanetTile> p = Path;
                float f = Progress * (p.Count - 1);
                int i = Mathf.Min(Mathf.FloorToInt(f), p.Count - 2);
                Vector3 a = Find.WorldGrid.GetTileCenter(p[i]);
                Vector3 b = Find.WorldGrid.GetTileCenter(p[i + 1]);
                return Vector3.Lerp(a, b, f - i);
            }
        }

        protected override void Tick()
        {
            base.Tick();
            if (Find.TickManager.TicksGame >= arrivalTick)
            {
                Destroy();
                return;
            }

            // 선택·표시가 실제 위치를 따르도록 지나는 타일을 갱신(타일이 바뀔 때만).
            List<PlanetTile> p = Path;
            PlanetTile current = p[Mathf.Clamp(Mathf.RoundToInt(Progress * (p.Count - 1)), 0, p.Count - 1)];
            if (current != Tile)
            {
                Tile = current;
            }
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            string eta = "FrontierRaids_EndingRaidMarkerEta".Translate(TicksUntilArrival.ToStringTicksToPeriod());
            return text.NullOrEmpty() ? eta : text + "\n" + eta;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref key, "key");
            Scribe_Values.Look(ref startTile, "startTile", PlanetTile.Invalid);
            Scribe_Values.Look(ref destTile, "destTile", PlanetTile.Invalid);
            Scribe_Values.Look(ref departTick, "departTick");
            Scribe_Values.Look(ref arrivalTick, "arrivalTick");
        }
    }
}
