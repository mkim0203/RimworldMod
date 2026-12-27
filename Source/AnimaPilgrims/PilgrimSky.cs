using RimWorld;
using UnityEngine;
using Verse;

namespace AnimaPilgrims
{
    // 마지막 의식의 하늘: 어두운 청록빛 하늘, 장로에게 내려오는 빛기둥, 사라질 때의 섬광.
    // PilgrimCeremony가 매 틱 값을 넣고, 값이 끊기면 서서히 사라집니다. 날씨 효과라 저장되지 않습니다.
    [StaticConstructorOnStartup]
    public class WeatherEvent_PilgrimSky : WeatherEvent
    {
        private static readonly Material BeamMat = MaterialPool.MatFrom("Other/OrbitalBeam", ShaderDatabase.MoteGlow, MapMaterialRenderQueues.OrbitalBeam);
        private static readonly Material BeamEndMat = MaterialPool.MatFrom("Other/OrbitalBeamEnd", ShaderDatabase.MoteGlow, MapMaterialRenderQueues.OrbitalBeam);
        private static readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
        private static readonly Color BeamColor = new Color(0.65f, 1f, 0.93f);

        private static readonly SkyTarget Dark = new SkyTarget(0f,
            new SkyColorSet(new Color(0.16f, 0.34f, 0.4f), new Color(0.85f, 0.85f, 0.85f), new Color(0.3f, 0.5f, 0.55f), 1.15f), 1f, 1f);
        private static readonly SkyTarget Bright = new SkyTarget(0f,
            new SkyColorSet(new Color(0.75f, 1f, 0.97f), new Color(0.85f, 0.85f, 0.85f), new Color(0.8f, 1f, 1f), 1.2f), 1f, 1f);

        private Vector3 at;
        private float dark;
        private float beam;
        private float flash;
        private int fedTick;

        public WeatherEvent_PilgrimSky(Map map) : base(map)
        {
            fedTick = Find.TickManager.TicksGame;
        }

        private bool Fed => Find.TickManager.TicksGame <= fedTick + 2;

        public override bool Expired => !Fed && dark <= 0f && beam <= 0f && flash <= 0f;

        public override SkyTarget SkyTarget => SkyTarget.Lerp(Dark, Bright, Mathf.Max(flash, beam * 0.35f));

        public override float SkyTargetLerpFactor => Mathf.Clamp01(Mathf.Max(dark * 0.85f, flash));

        public void Feed(Vector3 position, float darkness, float light)
        {
            fedTick = Find.TickManager.TicksGame;
            at = position;
            dark = Mathf.Clamp01(darkness);
            beam = Mathf.Clamp01(light);
        }

        public void Flash()
        {
            flash = 1f;
        }

        public override void FireEvent()
        {
        }

        public override void WeatherEventTick()
        {
            flash = Mathf.Max(0f, flash - 1f / 150f);
            if (!Fed)
            {
                dark = Mathf.Max(0f, dark - 1f / 300f);
                beam = Mathf.Max(0f, beam - 1f / 150f);
            }
        }

        public override void WeatherEventDraw()
        {
            if (beam <= 0f)
            {
                return;
            }

            float width = Mathf.Lerp(1.5f, 5f, beam);
            float endHeight = width * 0.5f;
            float length = map.Size.z - at.z + 10f;
            Color color = BeamColor;
            color.a = beam * (0.72f + Mathf.Sin(Find.TickManager.TicksGame * 0.15f) * 0.04f);
            Block.SetColor(ShaderPropertyIDs.Color, color);
            float y = AltitudeLayer.MetaOverlays.AltitudeFor();

            Vector3 middle = new Vector3(at.x, y, at.z + (endHeight + length) * 0.5f);
            Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(middle, Quaternion.identity, new Vector3(width, 1f, length)), BeamMat, 0, null, 0, Block);
            Vector3 end = new Vector3(at.x, y, at.z);
            Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(end, Quaternion.identity, new Vector3(width, 1f, endHeight)), BeamEndMat, 0, null, 0, Block);
        }
    }
}
