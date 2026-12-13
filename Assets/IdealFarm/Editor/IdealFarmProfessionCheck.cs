using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using IdealFarm;

public static class IdealFarmProfessionCheck
{
    public static void Verify()
    {
        foreach(var name in new[]{"SoloFarmPlay","VillagePlay"})
        {
            string path="Assets/IdealFarm/Scenes/"+name+".unity";
            var scene=EditorSceneManager.OpenScene(path,OpenSceneMode.Single);
            var roots=scene.GetRootGameObjects();
            var managers=roots.SelectMany(r=>r.GetComponentsInChildren<FarmBuildPrototype>(true)).ToArray();
            var plots=roots.SelectMany(r=>r.GetComponentsInChildren<FarmPlotModule>(true)).ToArray();
            if(managers.Length!=1 || plots.Length!=(name=="SoloFarmPlay"?1:4)) throw new Exception("Unexpected manager/plot count: "+name);
            var m=managers[0];
            if(!m.farm||m.farm.PreviewSlot!=0||!m.player||!m.player.followCamera||m.items==null||m.items.Length!=8||m.items.Any(i=>i==null||!i.prefab||i.price<=0||i.seconds<=0)) throw new Exception("Missing scene references: "+name);
            Debug.Log("IDEAL_FARM_PROFESSION_SCENE_OK | "+name+" | plots="+plots.Length+" | items="+m.items.Length);
        }
        Debug.Log("IDEAL_FARM_PROFESSION_UPDATE_READY");
    }
}