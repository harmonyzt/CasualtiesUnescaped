using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class BuildCuScreenFx
{
    const string Dir = "Assets/CuFx/";

    // Unity.exe -batchmode -quit -projectPath <unity folder> -executeMethod BuildCuScreenFx.Build -logFile build.log
    public static void Build()
    {
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,
            new[] { GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Direct3D12 });

        var shader = AssetDatabase.LoadAssetAtPath<Shader>(Dir + "CuScreen.shader");
        if (shader == null) throw new Exception("CuScreen.shader did not import");
        if (ShaderUtil.ShaderHasError(shader) || shader.passCount != 7) throw new Exception("CuScreen.shader has compile errors");

        var mat = new Material(shader);
        // Wrap modes match the originals in C:U.
        SetTexture(mat, "_PainImage", "painimage", TextureWrapMode.Clamp);
        SetTexture(mat, "_PainNoise", "painnoise", TextureWrapMode.Mirror);
        SetTexture(mat, "_PainGrain", "paingrain", TextureWrapMode.Mirror);
        SetTexture(mat, "_MoodOverlay", "depressionoverlay", TextureWrapMode.Clamp);
        SetTexture(mat, "_IceOverlay", "screenIce", TextureWrapMode.Clamp);
        SetTexture(mat, "_WarpMask", "aberrationTex", TextureWrapMode.Clamp);
        SetTexture(mat, "_SleepVignette", "unconsciousVignette", TextureWrapMode.Clamp);
        SetTexture(mat, "_BrainTex", "braintex", TextureWrapMode.Repeat);
        SetTexture(mat, "_DirtTex", "lensdirt", TextureWrapMode.Clamp);
        AssetDatabase.CreateAsset(mat, Dir + "CuScreen.mat");
        AssetDatabase.SaveAssets();

        foreach (string name in new[] { "cuscreenfx" })
        {
            string output = "Bundles/" + name + "-build";
            Directory.CreateDirectory(output);
            var build = new AssetBundleBuild { assetBundleName = name, assetNames = new[] { Dir + "CuScreen.mat" } };
            var manifest = BuildPipeline.BuildAssetBundles(output, new[] { build },
                BuildAssetBundleOptions.ForceRebuildAssetBundle, BuildTarget.StandaloneWindows64);
            if (manifest == null) throw new Exception("Bundle build failed: " + name);
        }
        Debug.Log("CuScreenFx bundle built with Unity " + Application.unityVersion);
    }

    static void SetTexture(Material mat, string property, string file, TextureWrapMode wrap)
    {
        string path = Dir + file + ".png";
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) throw new Exception(path + " is missing");
        importer.textureType = TextureImporterType.Default;
        importer.sRGBTexture = true;
        importer.mipmapEnabled = true;
        importer.wrapMode = wrap;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        importer.SaveAndReimport();
        mat.SetTexture(property, AssetDatabase.LoadAssetAtPath<Texture2D>(path));
    }
}
