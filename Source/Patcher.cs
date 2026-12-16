// Dynamic Climate & Seasons - Harmony patch for air conditioning
// Needs the "Harmony" mod by boformer (Steam Workshop 2040656402); CitiesHarmony.API (MIT) finds it.
// Kept apart from the IUserMod class so the mod still loads when Harmony is missing.
using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace DynamicClimate
{
    /// <summary>No Harmony types here: safe to read from anywhere.</summary>
    public static class PatchState
    {
        public static volatile bool Active;
    }

    public static class Patcher
    {
        const string Id = "com.dynamicclimate.cooling";

        public static void PatchAll()
        {
            if (PatchState.Active) return;
            try
            {
                Harmony h = new Harmony(Id);
                // CommonBuildingAI.HandleCommonConsumption(..., ushort mainBuildingID): every building's
                // electricity, water, garbage and so on goes through here (the short version calls it too).
                MethodInfo target = null;
                foreach (MethodInfo m in typeof(CommonBuildingAI).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (m.Name != "HandleCommonConsumption") continue;
                    ParameterInfo[] p = m.GetParameters();
                    if (p.Length == 12 && p[11].Name == "mainBuildingID") { target = m; break; }
                }
                if (target == null)
                {
                    Debug.LogWarning("[DynamicClimate] HandleCommonConsumption not found; air conditioning is off");
                    return;
                }
                MethodInfo prefix = typeof(Patcher).GetMethod("ConsumptionPrefix", BindingFlags.Static | BindingFlags.NonPublic);
                h.Patch(target, new HarmonyMethod(prefix), null, null, null);
                PatchState.Active = true;
                Debug.Log("[DynamicClimate] air conditioning patch applied");
            }
            catch (Exception e)
            {
                Debug.LogError("[DynamicClimate] patch failed: " + e);
            }
        }

        public static void UnpatchAll()
        {
            if (!PatchState.Active) return;
            try
            {
                new Harmony(Id).UnpatchAll(Id);
            }
            catch (Exception e)
            {
                Debug.LogError("[DynamicClimate] unpatch failed: " + e);
            }
            PatchState.Active = false;
        }

        // Hot days: buildings use more electricity for air conditioning.
        static void ConsumptionPrefix(ref int electricityConsumption)
        {
            float f = ClimateEngine.CoolingNow;
            if (f > 1.001f && electricityConsumption > 0)
                electricityConsumption = (int)(electricityConsumption * f + 0.5f);
        }
    }
}
