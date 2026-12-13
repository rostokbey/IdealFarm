using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public static class IdealFarmGraphics
{
    public static void Setup()
    {
        const string folder = "Assets/IdealFarm/Settings";
        const string rendererPath = folder + "/FarmRenderer.asset";
        const string pipelinePath = folder + "/FarmPipeline.asset";

        var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(
            rendererPath
        );

        if (renderer == null)
        {
            renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(renderer, rendererPath);
        }

        var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(
            pipelinePath
        );

        if (pipeline == null)
        {
            pipeline = UniversalRenderPipelineAsset.Create(renderer);
            AssetDatabase.CreateAsset(pipeline, pipelinePath);
        }

        // Web ve mobil icin baslangic grafik ayarlari
        pipeline.renderScale = 1.0f;
        pipeline.msaaSampleCount = 2;
        pipeline.shadowDistance = 45f;
        pipeline.shadowCascadeCount = 1;
        pipeline.supportsHDR = false;

        // URP etkinlestir
        GraphicsSettings.defaultRenderPipeline = pipeline;

        int previousQuality = QualitySettings.GetQualityLevel();

        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = pipeline;
            QualitySettings.vSyncCount = 0;
        }

        QualitySettings.SetQualityLevel(previousQuality, false);

        // Oyun bilgileri
        PlayerSettings.companyName = "RostoK Games";
        PlayerSettings.productName = "Ideal Ciftlik";
        PlayerSettings.bundleVersion = "0.1.0";

        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;

        PlayerSettings.defaultInterfaceOrientation =
            UIOrientation.LandscapeLeft;

        EditorUtility.SetDirty(renderer);
        EditorUtility.SetDirty(pipeline);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("IDEAL_FARM_GRAPHICS_READY");
    }
}