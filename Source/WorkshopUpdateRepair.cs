// Keeps the Content Manager's Share (UPDATE) button for this mod's own Workshop item.
// NOTE: built with the C# 3 compiler (see build.ps1).
//
// Why: the stock Content Manager can leave EntryData.detailsPending = true when a valid cache means
// no details request is sent. PackageEntry only runs SetDetails (which shows the Share button to the
// item's author) when detailsPending is false, so the author's button disappears while the
// "by <author>" label (read from the cache) still shows. Same fix as the Kaiju Project mod uses for
// its own item (idea shared on this PC, 2026-12-21).
//
// What it does: in the main menu only, once a second, finds the Content Manager row of item
// 3857004498. If the signed-in Steam user is that item's author and the details are stuck as
// pending with a valid cache, it clears the pending flag and lets the row refresh itself. The stock
// ownership check still decides whether the button shows. It never uploads anything, and it does
// nothing for players who are not the author.
using System;
using System.Collections.Generic;
using System.Reflection;
using ColossalFramework;
using ColossalFramework.PlatformServices;
using UnityEngine;

namespace DynamicClimate
{
    public sealed class WorkshopUpdateRepair : MonoBehaviour
    {
        const ulong ItemId = 3857004498UL;
        static WorkshopUpdateRepair instance;
        static readonly Dictionary<EntryData, bool> logged = new Dictionary<EntryData, bool>();
        static readonly BindingFlags Inst = BindingFlags.Instance | BindingFlags.NonPublic;
        static FieldInfo entryDataField;
        static FieldInfo pendingField;
        static MethodInfo refreshMethod;
        float nextScan;

        public static void Enable()
        {
            if (instance != null) return;
            entryDataField = typeof(PackageEntry).GetField("m_EntryData", Inst);
            pendingField = typeof(EntryData).GetField("m_DetailsPending", Inst);
            refreshMethod = typeof(PackageEntry).GetMethod("OnEntryDataChanged", Inst);
            if (entryDataField == null || pendingField == null || refreshMethod == null)
            {
                Debug.LogWarning("[DynamicClimate] Workshop UPDATE button repair unavailable: the game's Content Manager changed.");
                return;
            }
            GameObject go = new GameObject("DynamicClimate.WorkshopUpdateRepair");
            UnityEngine.Object.DontDestroyOnLoad(go);
            instance = go.AddComponent<WorkshopUpdateRepair>();
        }

        public static void Disable()
        {
            if (instance != null) { UnityEngine.Object.Destroy(instance.gameObject); instance = null; }
            logged.Clear();
        }

        void Update()
        {
            if (Time.realtimeSinceStartup < nextScan) return;
            nextScan = Time.realtimeSinceStartup + 1f;
            // The Content Manager is only in the main menu: do nothing while a city is loaded.
            if (Singleton<LoadingManager>.exists && Singleton<LoadingManager>.instance.m_loadingComplete) return;
            try
            {
                PackageEntry[] entries = UnityEngine.Object.FindObjectsOfType<PackageEntry>();
                for (int i = 0; i < entries.Length; i++) TryRepair(entries[i]);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[DynamicClimate] Workshop UPDATE button repair stopped: " + e.Message);
                enabled = false;
            }
        }

        static void TryRepair(PackageEntry entry)
        {
            if (entry == null) return;
            EntryData data = entryDataField.GetValue(entry) as EntryData;
            if (data == null || data.publishedFileId != new PublishedFileId(ItemId)) return;
            ulong user = PlatformService.userID.AsUInt64;
            if (!logged.ContainsKey(data))
            {
                logged[data] = true;
                Debug.Log("[DynamicClimate] Workshop UPDATE state: item=" + ItemId + ", user=" + user + ", author=" + data.authorID
                    + ", pending=" + data.detailsPending + ", needsRefresh=" + data.needUpdateData);
            }
            if (!data.detailsPending) return;
            if (user == 0 || data.authorID != user || data.needUpdateData) return; // not the author, or the cache really needs a new request
            pendingField.SetValue(data, false);
            refreshMethod.Invoke(entry, null);
            Debug.Log("[DynamicClimate] Restored the author's Workshop UPDATE button for item " + ItemId);
        }
    }
}
