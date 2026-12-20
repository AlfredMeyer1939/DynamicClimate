// Dynamic Climate & Seasons - snow on maps that are not winter maps
// Falling snow and white ground for everyone; snow on roads only for Snowfall owners.
// Falling snow: the game draws rain and snow with the same material and only switches a shader keyword
//   (RainParticleProperties.OnEnable picks it from the map theme). We switch it while it is cold.
// Road snow: NetManager.m_treatWetAsSnow makes roads collect snow instead of getting wet (as on winter maps).
// White ground: winter themes simply use a white grass texture. We blend the map's grass texture
//   towards a snow-white copy of itself by the amount of lying snow.
using System;
using System.Reflection;
using System.Threading;
using ColossalFramework;
using UnityEngine;

namespace DynamicClimate
{
    public class SnowVisuals : MonoBehaviour
    {
        static SnowVisuals instance;

        // falling snow
        RainParticleProperties particles;
        RainProperties spindle;
        FieldInfo fParticleWinter, fSpindleWinter, fCopyX, fCopyY, fCopyZ;
        bool origParticleWinter, origSpindleWinter;
        bool shownSnow;

        // road snow
        bool origTreatWetAsSnow;
        bool roadsSet;

        // ground
        Texture origGrass;
        Vector4 origPollution, origField, origFertility, origForest;
        Texture2D blended;
        Color32[] grassPix, snowPix, outPix;
        int texW, texH;
        float appliedGround;
        float lastBlendTime;
        volatile bool blendReady;
        volatile bool blending;
        float blendingFor;
        bool groundReady;
        Texture lastSetGrass;          // what we last put into _TerrainGrassDiffuse
        float nextWatch;
        float lastOverwriteLog = -999f;

        // ground test (tuning only): 0 off, 1 solid white, 2 solid grey, 3 full snow
        public static volatile int GroundTestMode;
        int appliedTestMode;
        Texture2D testTex;

        public static void Create()
        {
            ClimateEngine e = ClimateEngine.Instance;
            if (e == null || !e.SnowAnywhere) return;
            GameObject go = new GameObject("DynamicClimateSnow");
            instance = go.AddComponent<SnowVisuals>();
        }

        public static void DestroyInstance()
        {
            if (instance != null)
            {
                instance.RestoreAll();
                Destroy(instance.gameObject);
                instance = null;
            }
        }

        void Start()
        {
            BindingFlags bf = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            try
            {
                particles = FindObjectOfType<RainParticleProperties>();
                spindle = FindObjectOfType<RainProperties>();
                fParticleWinter = typeof(RainParticleProperties).GetField("m_IsWinter", bf);
                fCopyX = typeof(RainParticleProperties).GetField("m_RainMaterialCopyX", bf);
                fCopyY = typeof(RainParticleProperties).GetField("m_RainMaterialCopyY", bf);
                fCopyZ = typeof(RainParticleProperties).GetField("m_RainMaterialCopyZ", bf);
                fSpindleWinter = typeof(RainProperties).GetField("m_IsWinter", bf);
                if (particles != null && fParticleWinter != null) origParticleWinter = (bool)fParticleWinter.GetValue(particles);
                if (spindle != null && fSpindleWinter != null) origSpindleWinter = (bool)fSpindleWinter.GetValue(spindle);
            }
            catch (Exception ex) { Debug.LogWarning("[DynamicClimate] snow particles: " + ex.Message); }

            origTreatWetAsSnow = Singleton<NetManager>.instance.m_treatWetAsSnow;

            // When another mod draws the ground (Season mod by Ronya claims "groundSnow" before we start), do not even
            // read the grass texture: it may already be that mod's winter texture, and putting it back later would
            // leave the ground white after winter.
            if (Settings.I.SnowGround && ClimateBoard.GroundSnowOurs)
            {
                try { PrepareGround(); }
                catch (Exception ex) { Debug.LogWarning("[DynamicClimate] snow ground: " + ex); groundReady = false; }
            }
            ClimateEngine.Log("snow visuals ready. particles=" + (particles != null) + " ground=" + groundReady);
        }

        void Update()
        {
            ClimateEngine e = ClimateEngine.Instance;
            if (e == null) return;
            try
            {
                // another mod may draw the snowflakes itself (ClimateBoard.Claim): then leave the particles as the map has them
                if (ClimateBoard.FallingSnowOurs) SetFallingSnow(e.SnowFalling);
                else if (shownSnow != origParticleWinter) SetFallingSnow(origParticleWinter);
                if (e.RoadSnow != roadsSet)
                {
                    roadsSet = e.RoadSnow;
                    Singleton<NetManager>.instance.m_treatWetAsSnow = roadsSet || origTreatWetAsSnow;
                    ClimateEngine.Log("road snow " + roadsSet);
                }
                if (groundReady)
                {
                    if (ClimateBoard.GroundSnowOurs)
                    {
                        if (GroundTestMode != appliedTestMode) ApplyGroundTest(GroundTestMode);
                        if (appliedTestMode == 0) UpdateGround(Settings.I.SnowGround ? e.GroundSnow : 0f);
                        WatchGround();
                    }
                    else if (lastSetGrass != null)
                    {
                        // another mod took the ground over: give back what we changed once, then keep our hands off
                        if (!blending) { ApplyGround(0f); lastSetGrass = null; appliedGround = 0f; blendReady = false; }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogError("[DynamicClimate] snow: " + ex);
                enabled = false;
            }
        }

        // ---------------------------------------------------------------- falling snow

        void SetFallingSnow(bool snow)
        {
            if (particles != null && fParticleWinter != null)
            {
                // the game may set the materials up again (OnEnable); check the flag every frame
                bool cur = (bool)fParticleWinter.GetValue(particles);
                if (cur != snow || shownSnow != snow)
                {
                    fParticleWinter.SetValue(particles, snow);
                    SetKeyword(fCopyX, snow);
                    SetKeyword(fCopyY, snow);
                    SetKeyword(fCopyZ, snow);
                }
            }
            if (spindle != null && fSpindleWinter != null) fSpindleWinter.SetValue(spindle, snow); // no lightning in snow
            shownSnow = snow;
        }

        void SetKeyword(FieldInfo f, bool snow)
        {
            if (f == null) return;
            Material m = f.GetValue(particles) as Material;
            if (m == null) return;
            if (snow) { m.EnableKeyword("SNOWPARTICLE"); m.DisableKeyword("RAINPARTICLE"); }
            else { m.EnableKeyword("RAINPARTICLE"); m.DisableKeyword("SNOWPARTICLE"); }
        }

        // ---------------------------------------------------------------- white ground

        void PrepareGround()
        {
            TerrainProperties tp = Singleton<TerrainManager>.instance.m_properties;
            if (tp == null || tp.m_grassDiffuse == null) return;
            origGrass = tp.m_grassDiffuse;
            origPollution = tp.m_grassPollutionColorOffset;
            origField = tp.m_grassFieldColorOffset;
            origFertility = tp.m_grassFertilityColorOffset;
            origForest = tp.m_grassForestColorOffset;

            // a readable copy of the grass texture (at most 1024 px)
            texW = Mathf.Min(1024, origGrass.width);
            texH = Mathf.Min(1024, origGrass.height);
            RenderTexture rt = RenderTexture.GetTemporary(texW, texH, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            RenderTexture prev = RenderTexture.active;
            Graphics.Blit(origGrass, rt);
            RenderTexture.active = rt;
            Texture2D copy = new Texture2D(texW, texH, TextureFormat.RGBA32, false, true);
            copy.ReadPixels(new Rect(0, 0, texW, texH), 0, 0);
            copy.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            grassPix = copy.GetPixels32();
            Destroy(copy);

            BuildSnowPixels();
            outPix = new Color32[grassPix.Length];
            blended = new Texture2D(texW, texH, TextureFormat.RGBA32, true, true);
            blended.wrapMode = TextureWrapMode.Repeat;
            blended.filterMode = FilterMode.Trilinear;
            blended.anisoLevel = origGrass.anisoLevel;
            groundReady = true;

            long sr = 0, sg = 0, sb = 0;
            for (int i = 0; i < grassPix.Length; i++) { sr += grassPix[i].r; sg += grassPix[i].g; sb += grassPix[i].b; }
            int n = Mathf.Max(1, grassPix.Length);
            Texture2D t2 = origGrass as Texture2D;
            Debug.Log("[DynamicClimate] ground: grass texture '" + origGrass.name + "' " + origGrass.width + "x" + origGrass.height
                + (t2 != null ? " " + t2.format : "") + ", average colour " + (sr / n) + "/" + (sg / n) + "/" + (sb / n)
                + ", colour offsets pollution " + origPollution + " field " + origField + " fertility " + origFertility + " forest " + origForest);
        }

        /// <summary>
        /// The snow copy of the grass texture. The grass texture is read in linear colour, so it is very dark
        /// (sRGB 45 is about 6 here); the pattern is taken relative to its average. The game's terrain shader
        /// draws grass warm (a pure white texture shows cream), so the snow colour leans to blue by SnowCool.
        /// </summary>
        void BuildSnowPixels()
        {
            if (grassPix == null) return;
            float cool = Settings.I.SnowCool;
            // tuned in the game (vanilla temperate, morning and noon): SnowCool 0.75 = 100/118/200 shows as white
            float br = Mathf.Lerp(226f, 58f, cool), bg = Mathf.Lerp(232f, 80f, cool), bb = Mathf.Lerp(242f, 186f, cool);
            string[] sc = Settings.I.SnowColor.Split(',');
            if (sc.Length == 3)
            {
                float r, g, b;
                if (float.TryParse(sc[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out r)
                    && float.TryParse(sc[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out g)
                    && float.TryParse(sc[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out b))
                { br = Mathf.Clamp(r, 0f, 255f); bg = Mathf.Clamp(g, 0f, 255f); bb = Mathf.Clamp(b, 0f, 255f); }
            }
            double sum = 0;
            for (int i = 0; i < grassPix.Length; i++) sum += 0.3f * grassPix[i].r + 0.59f * grassPix[i].g + 0.11f * grassPix[i].b;
            float avg = Mathf.Max(1f, (float)(sum / Mathf.Max(1, grassPix.Length)));
            if (snowPix == null || snowPix.Length != grassPix.Length) snowPix = new Color32[grassPix.Length];
            for (int i = 0; i < grassPix.Length; i++)
            {
                Color32 c = grassPix[i];
                float rel = Mathf.Clamp((0.3f * c.r + 0.59f * c.g + 0.11f * c.b) / avg, 0f, 2f);
                float k = 0.88f + 0.06f * rel; // 0.88 .. 1.0, a faint trace of the grass pattern
                snowPix[i] = new Color32((byte)Mathf.Min(255f, br * k), (byte)Mathf.Min(255f, bg * k), (byte)Mathf.Min(255f, bb * k), c.a);
            }
            Debug.Log("[DynamicClimate] ground: snow colour " + Mathf.RoundToInt(br) + "/" + Mathf.RoundToInt(bg) + "/" + Mathf.RoundToInt(bb) + " (SnowCool " + cool.ToString("0.00") + ")");
        }

        /// <summary>Tuning aid: change how blue the snow texture is and show it at once.</summary>
        public static void AdjustSnowCool(float d)
        {
            if (d == 0f) Settings.I.Load(); // reload the file (the snow colour may have been edited by hand)
            else
            {
                Settings.I.SnowColor = "";
                Settings.I.SnowCool = Mathf.Clamp01(Settings.I.SnowCool + d);
                Settings.I.Save();
            }
            if (instance == null || !instance.groundReady) return;
            instance.BuildSnowPixels();
            instance.appliedTestMode = -1; // rebuild the test texture
            if (GroundTestMode == 0) instance.appliedGround = -1f; // the normal blend is made again
        }

        void UpdateGround(float amount)
        {
            if (blendReady)
            {
                blendReady = false;
                blended.SetPixels32(outPix);
                blended.Apply(true);
                appliedGround = blendingFor;
                ApplyGround(appliedGround);
            }
            if (blending) return;
            bool edge = (amount <= 0.001f && appliedGround > 0.001f) || (amount >= 0.999f && appliedGround < 0.999f);
            if (Mathf.Abs(amount - appliedGround) < 0.04f && !edge) return;
            if (Time.realtimeSinceStartup - lastBlendTime < 1f) return;
            lastBlendTime = Time.realtimeSinceStartup;
            if (amount <= 0.001f) { appliedGround = 0f; ApplyGround(0f); return; }

            // mix the pixels on a worker thread, upload them on the next frames
            blending = true;
            blendingFor = amount;
            ThreadPool.QueueUserWorkItem(delegate(object o)
            {
                try
                {
                    int a = Mathf.RoundToInt(blendingFor * 256f);
                    int b = 256 - a;
                    for (int i = 0; i < outPix.Length; i++)
                    {
                        Color32 g = grassPix[i], sn = snowPix[i];
                        outPix[i] = new Color32((byte)((g.r * b + sn.r * a) >> 8), (byte)((g.g * b + sn.g * a) >> 8),
                                                (byte)((g.b * b + sn.b * a) >> 8), g.a);
                    }
                    blendReady = true;
                }
                catch (Exception) { }
                blending = false;
            });
        }

        void ApplyGround(float amount)
        {
            SetGrass(amount > 0.001f ? (Texture)blended : origGrass);
            float keep = 1f - 0.8f * amount; // polluted or fertile tints fade under the snow
            Shader.SetGlobalVector("_GrassPollutionColorOffset", origPollution * keep);
            Shader.SetGlobalVector("_GrassFieldColorOffset", origField * keep);
            Shader.SetGlobalVector("_GrassFertilityColorOffset", origFertility * keep);
            Shader.SetGlobalVector("_GrassForestColorOffset", origForest * keep);
        }

        void SetGrass(Texture t)
        {
            Shader.SetGlobalTexture("_TerrainGrassDiffuse", t);
            lastSetGrass = t;
        }

        /// <summary>Another mod (a theme or lighting mod) may put its own grass texture back; notice it and keep ours.</summary>
        void WatchGround()
        {
            if (lastSetGrass == null || Time.realtimeSinceStartup < nextWatch) return;
            nextWatch = Time.realtimeSinceStartup + 2f;
            Texture cur = Shader.GetGlobalTexture("_TerrainGrassDiffuse");
            if (cur == lastSetGrass) return;
            if (Time.realtimeSinceStartup - lastOverwriteLog > 60f)
            {
                lastOverwriteLog = Time.realtimeSinceStartup;
                Debug.Log("[DynamicClimate] ground: the grass texture was replaced by something else ('" + (cur != null ? cur.name : "none") + "'); putting ours back");
            }
            if (lastSetGrass != origGrass) Shader.SetGlobalTexture("_TerrainGrassDiffuse", lastSetGrass);
        }

        /// <summary>Tuning aid: paint the whole ground one colour to see how the game's shader tints it.</summary>
        void ApplyGroundTest(int mode)
        {
            appliedTestMode = mode;
            if (testTex != null) { Destroy(testTex); testTex = null; }
            if (mode == 0)
            {
                appliedGround = -1f; // force the normal blend to be put back
                ApplyGround(0f);
                Debug.Log("[DynamicClimate] ground test off");
                return;
            }
            Color32 c = mode == 1 ? new Color32(255, 255, 255, 255) : new Color32(128, 128, 128, 255);
            testTex = new Texture2D(8, 8, TextureFormat.RGBA32, true, true);
            Color32[] px = new Color32[64];
            for (int i = 0; i < px.Length; i++) px[i] = mode == 3 ? snowPix[i * 37 % snowPix.Length] : c;
            testTex.SetPixels32(px);
            testTex.Apply(true);
            testTex.wrapMode = TextureWrapMode.Repeat;
            SetGrass(testTex);
            Shader.SetGlobalVector("_GrassPollutionColorOffset", Vector4.zero);
            Shader.SetGlobalVector("_GrassFieldColorOffset", Vector4.zero);
            Shader.SetGlobalVector("_GrassFertilityColorOffset", Vector4.zero);
            Shader.SetGlobalVector("_GrassForestColorOffset", Vector4.zero);
            Debug.Log("[DynamicClimate] ground test " + mode + " (1 white, 2 grey, 3 snow colour), colour offsets set to zero");
        }

        // ---------------------------------------------------------------- restore

        void RestoreAll()
        {
            try
            {
                if (particles != null && fParticleWinter != null)
                {
                    fParticleWinter.SetValue(particles, origParticleWinter);
                    SetKeyword(fCopyX, origParticleWinter);
                    SetKeyword(fCopyY, origParticleWinter);
                    SetKeyword(fCopyZ, origParticleWinter);
                }
                if (spindle != null && fSpindleWinter != null) fSpindleWinter.SetValue(spindle, origSpindleWinter);
                if (Singleton<NetManager>.exists) Singleton<NetManager>.instance.m_treatWetAsSnow = origTreatWetAsSnow;
                if (groundReady && lastSetGrass != null) ApplyGround(0f);   // only if we changed the ground
                if (blended != null) Destroy(blended);
                if (testTex != null) Destroy(testTex);
                GroundTestMode = 0;
            }
            catch (Exception ex) { Debug.LogWarning("[DynamicClimate] snow restore: " + ex.Message); }
        }
    }
}
