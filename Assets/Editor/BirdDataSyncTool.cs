using UnityEditor;
using UnityEngine;

/// <summary>
/// BIRDBRAIN > Sync Bird Data To Prefabs: writes each BirdData's stats, cooldowns and ability values into its player
/// and AI prefabs. A match does this to every bird as it spawns anyway (see BirdData.ApplyTo), so this changes nothing
/// in a match. It keeps the prefabs showing the real numbers in the Inspector, and makes a bird dropped straight into
/// a test scene play the same as in a match. Run it again after changing a BirdData.
/// </summary>
public static class BirdDataSyncTool
{
    [MenuItem("BIRDBRAIN/Sync Bird Data To Prefabs")]
    public static void SyncAll()
    {
        BirdDatabase database = BirdDatabase.Instance;
        if (database == null) return;

        int synced = 0;
        foreach (BirdData data in database.birds)
        {
            if (data == null) continue;

            if (Sync(data, data.playerPrefab)) synced++;
            if (Sync(data, data.aiPrefab)) synced++;
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[BirdDataSyncTool] Synced {synced} bird prefabs with their BirdData.");
    }

    private static bool Sync(BirdData data, GameObject prefab)
    {
        if (prefab == null) return false;

        string path = AssetDatabase.GetAssetPath(prefab);
        GameObject root = PrefabUtility.LoadPrefabContents(path);

        try
        {
            // The same code a match runs on a freshly spawned bird, so the prefab ends up with exactly those numbers
            data.ApplyTo(root);
            PrefabUtility.SaveAsPrefabAsset(root, path);
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
