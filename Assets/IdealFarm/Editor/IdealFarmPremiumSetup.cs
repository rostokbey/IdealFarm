using System;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using IdealFarm;

public static class IdealFarmPremiumSetup
{
    const string Root="Assets/IdealFarm";
    const string ResourcesPath=Root+"/Resources/IdealFarmPremium";
    static Material Mat(string name){var m=AssetDatabase.LoadAssetAtPath<Material>(Root+"/Materials/"+name+".mat");if(!m)throw new Exception("Missing material: "+name);return m;}
    static void Part(Transform parent,PrimitiveType kind,string name,Vector3 pos,Vector3 scale,Material material)
    {
        var g=GameObject.CreatePrimitive(kind);g.name=name;g.transform.SetParent(parent,false);g.transform.localPosition=pos;g.transform.localScale=scale;
        g.GetComponent<Renderer>().sharedMaterial=material;UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
    }
    public static void Setup()
    {
        string solo=Root+"/Scenes/SoloFarmPlay.unity",village=Root+"/Scenes/VillagePlay.unity";
        foreach(var path in new[]{solo,village})
        {
            var scene=EditorSceneManager.OpenScene(path,OpenSceneMode.Single);
            var roots=scene.GetRootGameObjects();var managers=roots.SelectMany(r=>r.GetComponentsInChildren<FarmBuildPrototype>(true)).ToArray();
            var plots=roots.SelectMany(r=>r.GetComponentsInChildren<FarmPlotModule>(true)).ToArray();
            if(managers.Length!=1||plots.Length!=(path==solo?1:4))throw new Exception("Invalid scene layout: "+path);
            var m=managers[0];if(!m.farm||m.farm.PreviewSlot!=0||!m.player||!m.player.visual||!m.player.followCamera||m.items==null||m.items.Length!=8||m.items.Any(i=>i==null||!i.prefab||i.seconds<=0))throw new Exception("Invalid scene references: "+path);
            Debug.Log("IDEAL_FARM_PREMIUM_SCENE_OK | "+path+" | plots="+plots.Length);
        }
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        for(int i=0;i<12;i++)if(!AssetDatabase.LoadAssetAtPath<Texture2D>(ResourcesPath+"/Icon"+i+".png"))throw new Exception("Missing icon "+i);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var g=new GameObject("FlowerPlot");var t=g.transform;
        Part(t,PrimitiveType.Cube,"Flower bed",new Vector3(0,.12f,0),new Vector3(3.5f,.24f,3.5f),Mat("Soil"));
        for(int x=-1;x<=1;x++)for(int z=-1;z<=1;z++){
            Part(t,PrimitiveType.Cylinder,"Stem",new Vector3(x,.47f,z),new Vector3(.055f,.32f,.055f),Mat("Stem"));
            for(int k=0;k<5;k++){float angle=k*Mathf.PI*2/5;Part(t,PrimitiveType.Sphere,"Petal",new Vector3(x+Mathf.Cos(angle)*.19f,.83f,z+Mathf.Sin(angle)*.19f),new Vector3(.29f,.18f,.29f),Mat((x+z+2)%2==0?"Pink":"White"));}
            Part(t,PrimitiveType.Sphere,"Flower centre",new Vector3(x,.90f,z),new Vector3(.25f,.18f,.25f),Mat("Yellow"));
        }
        var col=g.AddComponent<BoxCollider>();col.center=new Vector3(0,.48f,0);col.size=new Vector3(3.6f,1f,3.6f);col.isTrigger=true;
        var prefab=PrefabUtility.SaveAsPrefabAsset(g,ResourcesPath+"/FlowerPlot.prefab");UnityEngine.Object.DestroyImmediate(g);if(!prefab)throw new Exception("Flower prefab failed");
        var other=EditorBuildSettings.scenes.Where(s=>s.path!=solo&&s.path!=village).ToList();
        other.Insert(0,new EditorBuildSettingsScene(village,true));other.Insert(0,new EditorBuildSettingsScene(solo,true));EditorBuildSettings.scenes=other.ToArray();
        if(EditorBuildSettings.scenes[0].path!=solo||!EditorBuildSettings.scenes[0].enabled||EditorBuildSettings.scenes[1].path!=village||!EditorBuildSettings.scenes[1].enabled)throw new Exception("Build scene order invalid");
        AssetDatabase.SaveAssets();AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        EditorSceneManager.OpenScene(solo,OpenSceneMode.Single);
        Debug.Log("IDEAL_FARM_PREMIUM_UPDATE_READY | Solo first | Village optional | 12 icons | FlowerPlot");
    }
}