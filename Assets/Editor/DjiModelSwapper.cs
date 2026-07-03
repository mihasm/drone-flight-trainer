using UnityEngine;
using UnityEditor;

/// <summary>
/// One-shot tool that swaps the Bebop visual model in Drone.prefab for the
/// DJI Mini 3 model, keeping the flight rig (Rigidbody + controller scripts +
/// colliders) intact. The DJI model's Body / Gimbal / Prop_* groups already
/// have correct pivots, so they stay as separable children ready to animate.
/// </summary>
public static class DjiModelSwapper
{
    const string PrefabPath = "Assets/Resources/Drone.prefab";
    const string FbxPath    = "Assets/Prefabs/DJI_Mini_3.fbx";

    // The FBX imports Z-up (Blender orientation). -90 X stands it upright with
    // the nose facing +Z (Unity forward). Scale fits the Bebop footprint
    // (motors land near X +/-0.29). Tune POS/SCALE here and re-run if needed.
    static readonly Vector3 DjiEuler = new Vector3(-90f, 0f, 0f);
    static readonly Vector3 DjiScale = new Vector3(0.25f, 0.25f, 0.25f);
    static readonly Vector3 DjiPos   = new Vector3(0f, 0.02f, -0.12f);

    [MenuItem("Tools/DJI/Swap Drone Model To DJI Mini 3")]
    public static void Swap()
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        if (fbx == null) { Debug.LogError($"[DjiSwap] FBX not found: {FbxPath}"); return; }

        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            // 1. Remove the old Bebop visual + the old propeller spinner group.
            //    Nothing in code references prop1-4 by name (PropellersController is
            //    pure physics), so the whole subtree can go.
            DestroyChild(root, "BebopLowDef");
            DestroyChild(root, "Propellers");
            DestroyChild(root, "DJI_Mini_3"); // idempotent re-runs

            // 2. Instantiate the DJI model under the Drone root and unpack it so the
            //    Body / Gimbal / Prop_* groups become plain, editable children.
            var dji = (GameObject)PrefabUtility.InstantiatePrefab(fbx, root.transform);
            dji.name = "DJI_Mini_3";
            PrefabUtility.UnpackPrefabInstance(dji, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

            var t = dji.transform;
            t.localPosition = DjiPos;
            t.localRotation = Quaternion.Euler(DjiEuler);
            t.localScale    = DjiScale;

            // 3. DroneStyle is currently dead code, but keep its refs valid (a child
            //    with a Renderer) so it never NREs if wired up later.
            var style = root.GetComponent<DroneStyle>();
            if (style != null)
            {
                var rend = dji.GetComponentInChildren<Renderer>();
                if (rend != null)
                {
                    style.nose = style.top = style.propFL = style.propFR = rend.gameObject;
                    EditorUtility.SetDirty(style);
                }
            }

            // 4. Strip any leftover missing-script components (the orphan on the old
            //    propeller_fl, etc.).
            int removed = 0;
            foreach (var tr in root.GetComponentsInChildren<Transform>(true))
                removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(tr.gameObject);

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Debug.Log($"[DjiSwap] Done. DJI model installed, missing scripts removed: {removed}.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static void DestroyChild(GameObject root, string name)
    {
        var c = root.transform.Find(name);
        if (c != null) Object.DestroyImmediate(c.gameObject);
    }
}
