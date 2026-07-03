using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;

/// <summary>
/// Rebuilds the DJI Mini 3 materials that were lost when the model was converted
/// GLB -> FBX. The FBX baked absolute texture paths into a non-existent .fbm
/// sidecar and only carried 2 of the 4 maps, so it imported untextured.
///
/// This restores the original glTF look: textures (extracted from the source GLB
/// and repacked for URP) live in DJI_Textures/, six URP/Lit materials matching the
/// glTF material definitions are written to DJI_Materials/, and the FBX importer is
/// remapped onto them. Finally it re-runs the model swap so Drone.prefab picks up
/// the fixed materials. One-shot: Tools > DJI > Fix DJI Mini 3 Textures.
/// </summary>
public static class DjiTextureFixer
{
    const string FbxPath = "Assets/Prefabs/DJI_Mini_3.fbx";
    const string TexDir  = "Assets/Prefabs/DJI_Textures";
    const string MatDir  = "Assets/Prefabs/DJI_Materials";

    const string BaseColor   = TexDir + "/DJI_BaseColor.png";
    const string Normal      = TexDir + "/DJI_Normal.png";
    const string MetalSmooth = TexDir + "/DJI_MetallicSmoothness.png";
    const string Occlusion   = TexDir + "/DJI_Occlusion.png";
    const string GlassTex    = TexDir + "/DJI_Glass.png";

    [MenuItem("Tools/DJI/Fix DJI Mini 3 Textures")]
    public static void Fix()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath) == null)
        {
            Debug.LogError($"[DjiTex] FBX not found: {FbxPath}");
            return;
        }

        ConfigureTextures();
        if (!AssetDatabase.IsValidFolder(MatDir))
            AssetDatabase.CreateFolder("Assets/Prefabs", "DJI_Materials");

        // Build the six materials from the source glTF definitions.
        var jishen = MakeMat("JiShen", Color.white, metallic: 1f, smoothness: 1f, transparent: false,
            baseMap: BaseColor, normal: Normal, metalGloss: MetalSmooth, occlusion: Occlusion);

        var plastic = MakeMat("DJI_Plastic", new Color(0.01f, 0.01f, 0.01f, 1f),
            metallic: 0f, smoothness: 0.7f, transparent: false);

        var glass = MakeMat("DJI_Glass", new Color(0f, 0f, 0f, 0.2f),
            metallic: 0f, smoothness: 1f, transparent: true);

        var matGray = MakeMat("DJI_Material", new Color(0.3f, 0.3f, 0.3f, 0.8f),
            metallic: 0f, smoothness: 0.6f, transparent: true);

        var bug = MakeMat("DJI_BUG", new Color(0f, 0f, 0f, 1f),
            metallic: 0f, smoothness: 0.566f, transparent: false);

        var screen = MakeMat("DJI_Screen", new Color(0.8f, 0.8f, 0.8f, 1f),
            metallic: 0f, smoothness: 0.5f, transparent: true, baseMap: GlassTex);

        // Map every FBX material slot onto the rebuilt material by its source name.
        var importer = (ModelImporter)AssetImporter.GetAtPath(FbxPath);
        var sourceMats = new List<AssetImporter.SourceAssetIdentifier>();
        foreach (var obj in AssetDatabase.LoadAllAssetsAtPath(FbxPath))
        {
            if (obj is Material m)
                sourceMats.Add(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name));
        }
        // Fall back to the known glTF slot names if the FBX exposes none as sub-assets.
        if (sourceMats.Count == 0)
            foreach (var n in new[] { "JiShen", "材质.001", "glass", "Material", "BUG", "材质" })
                sourceMats.Add(new AssetImporter.SourceAssetIdentifier(typeof(Material), n));

        var log = new List<string>();
        foreach (var id in sourceMats)
        {
            string key = id.name.ToLowerInvariant();
            Material target;
            if (key.Contains("jishen"))        target = jishen;
            else if (key.Contains("glass"))    target = glass;
            else if (key.Contains("bug"))      target = bug;
            else if (key == "material")        target = matGray;
            else if (id.name.Contains("材质")) target = id.name.Contains("001") ? plastic : screen;
            else                               target = jishen; // body is the dominant slot
            importer.AddRemap(id, target);
            log.Add($"{id.name} -> {target.name}");
        }

        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        importer.SaveAndReimport();

        Debug.Log($"[DjiTex] Remapped {log.Count} FBX material slots:\n  " + string.Join("\n  ", log));

        // Re-instantiate the model in Drone.prefab so it carries the fixed materials.
        DjiModelSwapper.Swap();
        Debug.Log("[DjiTex] Done. DJI Mini 3 textures restored.");
    }

    static void ConfigureTextures()
    {
        SetLinear(MetalSmooth);
        SetLinear(Occlusion);
        SetNormalMap(Normal);
        AssetDatabase.ImportAsset(BaseColor);
        AssetDatabase.ImportAsset(GlassTex);
    }

    static void SetLinear(string path)
    {
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        if (ti == null) return;
        ti.sRGBTexture = false;
        ti.SaveAndReimport();
    }

    static void SetNormalMap(string path)
    {
        var ti = (TextureImporter)AssetImporter.GetAtPath(path);
        if (ti == null) return;
        ti.textureType = TextureImporterType.NormalMap;
        ti.SaveAndReimport();
    }

    static Material MakeMat(string name, Color baseColor, float metallic, float smoothness,
        bool transparent, string baseMap = null, string normal = null,
        string metalGloss = null, string occlusion = null)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        string path = $"{MatDir}/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
        else mat.shader = shader;

        mat.SetColor("_BaseColor", baseColor);
        mat.SetColor("_Color", baseColor);
        mat.SetFloat("_Metallic", metallic);
        mat.SetFloat("_Smoothness", smoothness);
        mat.SetFloat("_Cull", (float)CullMode.Off); // glTF materials are double-sided

        if (!string.IsNullOrEmpty(baseMap))
        {
            var t = AssetDatabase.LoadAssetAtPath<Texture>(baseMap);
            mat.SetTexture("_BaseMap", t);
            mat.SetTexture("_MainTex", t);
        }
        if (!string.IsNullOrEmpty(normal))
        {
            mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture>(normal));
            mat.SetFloat("_BumpScale", 1f);
            mat.EnableKeyword("_NORMALMAP");
        }
        if (!string.IsNullOrEmpty(metalGloss))
        {
            mat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture>(metalGloss));
            mat.SetFloat("_SmoothnessTextureChannel", 0f); // smoothness from metallic-map alpha
            mat.EnableKeyword("_METALLICSPECGLOSSMAP");
        }
        if (!string.IsNullOrEmpty(occlusion))
        {
            mat.SetTexture("_OcclusionMap", AssetDatabase.LoadAssetAtPath<Texture>(occlusion));
            mat.SetFloat("_OcclusionStrength", 1f);
            mat.EnableKeyword("_OCCLUSIONMAP");
        }

        if (transparent) SetTransparent(mat);
        else             SetOpaque(mat);

        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void SetOpaque(Material mat)
    {
        mat.SetFloat("_Surface", 0f);
        mat.SetFloat("_SrcBlend", (float)BlendMode.One);
        mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
        mat.SetFloat("_ZWrite", 1f);
        mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.SetOverrideTag("RenderType", "Opaque");
        mat.renderQueue = (int)RenderQueue.Geometry;
    }

    static void SetTransparent(Material mat)
    {
        mat.SetFloat("_Surface", 1f);
        mat.SetFloat("_Blend", 0f);
        mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        mat.SetFloat("_ZWrite", 0f);
        mat.SetFloat("_AlphaClip", 0f);
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = (int)RenderQueue.Transparent;
    }
}
