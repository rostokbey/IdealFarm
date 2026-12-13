using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using IdealFarm;

public static class IdealFarmCustomSetup
{
    const string Root="Assets/IdealFarm";
    const string Blank=Root+"/Prefabs/EmptyPersonalFarm.prefab";
    const string Catalog=Root+"/Prefabs/BuildCatalog";
    static Material Mat(string n) { var m=AssetDatabase.LoadAssetAtPath<Material>(Root+"/Materials/"+n+".mat"); if(!m) throw new Exception("Missing material "+n); return m; }
    static Transform Need(Transform t,string n) { var child=t.Find(n); if(!child) throw new Exception("Missing "+n); return child; }
    static Vector3 V(float x,float y,float z)=>new Vector3(x,y,z);
    static void Part(Transform root,PrimitiveType type,string n,Vector3 p,Vector3 s,string mat)
    {
        var g=GameObject.CreatePrimitive(type); g.name=n; g.transform.SetParent(root,false); g.transform.localPosition=p; g.transform.localScale=s; g.GetComponent<Renderer>().sharedMaterial=Mat(mat); UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
    }
    static void Box(Transform r,string n,Vector3 p,Vector3 s,string m)=>Part(r,PrimitiveType.Cube,n,p,s,m);
    static void Ball(Transform r,string n,Vector3 p,Vector3 s,string m)=>Part(r,PrimitiveType.Sphere,n,p,s,m);
    static GameObject SaveItem(GameObject g,string key,Vector3 center,Vector3 size,bool trigger)
    {
        var t=g.transform; t.SetPositionAndRotation(Vector3.zero,Quaternion.identity); t.localScale=Vector3.one;
        foreach(var c in g.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.DestroyImmediate(c);
        var box=g.AddComponent<BoxCollider>(); box.center=center; box.size=size; box.isTrigger=trigger;
        var prefab=PrefabUtility.SaveAsPrefabAsset(g,Catalog+"/"+key+".prefab"); UnityEngine.Object.DestroyImmediate(g); if(!prefab) throw new Exception("Prefab failed: "+key); return prefab;
    }
    static GameObject Crop(string key,bool grass)
    {
        var g=new GameObject(key); var t=g.transform;
        Box(t,"Soil",V(0,.12f,0),V(3.5f,.24f,3.5f),"Soil");
        for(int x=-1;x<=1;x++) for(int z=-1;z<=1;z++) { Box(t,"Stem",V(x,.48f,z),V(.10f,.7f,.10f),"Stem"); Ball(t,"Crop",V(x,.85f,z),V(.32f,.6f,.35f),grass?"LeafLight":"Yellow"); }
        return SaveItem(g,key,V(0,.5f,0),V(3.6f,1,3.6f),true);
    }
    static GameObject Animal(string key,bool cow)
    {
        var g=new GameObject(key); var t=g.transform;
        Box(t,"Pasture",V(0,.08f,0),V(3.5f,.16f,3.5f),"GrassDark");
        for(int i=-1;i<=1;i+=2) { Box(t,"Fence",V(i*1.65f,.43f,0),V(.15f,.8f,3.5f),"WoodLight"); Box(t,"Fence",V(0,.43f,i*1.65f),V(3.5f,.8f,.15f),"WoodLight"); }
        if(cow)
        {
            Ball(t,"Body",V(0,.96f,0),V(1.5f,1.1f,2.1f),"White"); Ball(t,"Head",V(0,1.25f,-1.03f),V(.85f,.85f,.8f),"White"); Ball(t,"Muzzle",V(0,1.06f,-1.43f),V(.64f,.42f,.4f),"Pink"); Ball(t,"Spot",V(.61f,1,0),V(.3f,.64f,.8f),"Wood");
            for(int x=-1;x<=1;x+=2) for(int z=-1;z<=1;z+=2) Box(t,"Leg",V(x*.43f,.45f,z*.63f),V(.25f,.8f,.25f),"Wood");
        }
        else
        {
            Ball(t,"Body",V(0,.6f,0),V(.86f,.85f,1.05f),"White"); Ball(t,"Head",V(0,.99f,-.38f),V(.48f,.48f,.48f),"White"); Box(t,"Beak",V(0,.94f,-.66f),V(.16f,.12f,.22f),"Yellow"); Ball(t,"Comb",V(0,1.24f,-.38f),V(.16f,.24f,.25f),"Apple");
            for(int s=-1;s<=1;s+=2) { Box(t,"Foot",V(s*.16f,.22f,0),V(.09f,.3f,.09f),"Yellow"); Ball(t,"Eye",V(s*.2f,1.06f,-.47f),V(.08f,.08f,.08f),"Wood"); }
        }
        return SaveItem(g,key,V(0,.95f,0),V(3.5f,1.9f,3.5f),false);
    }
    static GameObject Hive()
    {
        var g=new GameObject("Hive"); var t=g.transform;
        Box(t,"Stand",V(0,.22f,0),V(1.6f,.44f,1.5f),"Wood");
        for(int i=0;i<4;i++) Box(t,"Hive box",V(0,.58f+i*.29f,0),V(1.5f,.27f,1.35f),i%2==0?"Yellow":"WoodLight");
        Box(t,"Roof",V(0,1.76f,0),V(1.75f,.25f,1.6f),"Roof"); Box(t,"Entrance",V(0,.61f,-.69f),V(.42f,.14f,.1f),"Wood");
        return SaveItem(g,"Hive",V(0,1,0),V(1.8f,2,1.8f),false);
    }
    static void SetupScene(string source,string dest,GameObject blank,FarmBuildPrototype.Item[] items,int count)
    {
        var scene=EditorSceneManager.OpenScene(source,OpenSceneMode.Single);
        var modules=scene.GetRootGameObjects().Select(g=>g.GetComponent<FarmPlotModule>()).Where(m=>m!=null).ToArray();
        if(modules.Length!=count) throw new Exception("Unexpected plot count in "+source);
        FarmPlotModule own=null;
        foreach(var old in modules)
        {
            int slot=old.PreviewSlot; var pos=old.transform.position; var rot=old.transform.rotation;
            var go=(GameObject)PrefabUtility.InstantiatePrefab(blank,scene); go.name="Empty Personal Farm - Slot "+(slot+1); go.transform.SetPositionAndRotation(pos,rot);
            var m=go.GetComponent<FarmPlotModule>(); m.ConfigurePreview(slot,Need(go.transform,"07 Player Spawn"));
            PrefabUtility.RecordPrefabInstancePropertyModifications(go); PrefabUtility.RecordPrefabInstancePropertyModifications(go.transform); PrefabUtility.RecordPrefabInstancePropertyModifications(m);
            if(slot==0) own=m;
            UnityEngine.Object.DestroyImmediate(old.gameObject);
        }
        var player=scene.GetRootGameObjects().Select(g=>g.GetComponent<FarmPlayer>()).FirstOrDefault(p=>p!=null);
        if(!own || !player || !player.followCamera) throw new Exception("Missing player, camera or slot zero");
        player.transform.position=own.SpawnAnchor.position+Vector3.up*.12f;
        player.followCamera.transform.position=player.transform.position+Vector3.up*1.05f+player.cameraOffset;
        player.followCamera.transform.rotation=Quaternion.LookRotation(-player.cameraOffset);
        var manager=new GameObject("Farm Build Prototype").AddComponent<FarmBuildPrototype>(); manager.farm=own; manager.player=player; manager.items=items;
        if(!EditorSceneManager.SaveScene(scene,dest,false)) throw new Exception("Scene save failed: "+dest);
        Debug.Log("IDEAL_FARM_CUSTOM_SCENE_READY | "+dest+" | plots="+count);
    }
    public static void Setup()
    {
        foreach(var p in new[]{Blank,Root+"/Scenes/SoloFarmPlay.unity",Root+"/Scenes/VillagePlay.unity"}) if(AssetDatabase.LoadMainAssetAtPath(p)) throw new Exception("Existing asset "+p);
        if(AssetDatabase.IsValidFolder(Catalog)) throw new Exception("Catalog exists");
        AssetDatabase.CreateFolder(Root+"/Prefabs","BuildCatalog");
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var source=AssetDatabase.LoadAssetAtPath<GameObject>(Root+"/Prefabs/PersonalFarm.prefab");
        if(!source) throw new Exception("PersonalFarm missing");
        var copy=(GameObject)PrefabUtility.InstantiatePrefab(source,scene); PrefabUtility.UnpackPrefabInstance(copy,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
        var orchard=Need(copy.transform,"03 Orchard - 12 fruit trees");
        var trees=new GameObject[3]; string[] treeNames={"Apple tree","GreenApple tree","Pear tree"}; string[] keys={"Apple","GreenApple","Pear"};
        for(int i=0;i<3;i++) { var model=UnityEngine.Object.Instantiate(Need(orchard,treeNames[i]).gameObject); trees[i]=SaveItem(model,keys[i],V(0,1.9f,0),V(2.8f,3.8f,2.8f),false); }
        var buildings=Need(copy.transform,"02 Buildings");
        foreach(var n in new[]{"Barn","Chicken coop"}) UnityEngine.Object.DestroyImmediate(Need(buildings,n).gameObject);
        foreach(var n in new[]{"03 Orchard - 12 fruit trees","04 Crop plots - 24","05 Pond"}) UnityEngine.Object.DestroyImmediate(Need(copy.transform,n).gameObject);
        var ground=Need(copy.transform,"01 Ground and Paths"); UnityEngine.Object.DestroyImmediate(Need(ground,"Barn walkway").gameObject);
        var decor=Need(copy.transform,"06 Fences and Decorations");
        for(int i=decor.childCount-1;i>=0;i--) { var t=decor.GetChild(i); var p=t.localPosition; bool perimeter=t.name.StartsWith("Fence ") && (Mathf.Abs(Mathf.Abs(p.x)-42)<.1f || Mathf.Abs(Mathf.Abs(p.z)-40)<.1f); if(!perimeter) UnityEngine.Object.DestroyImmediate(t.gameObject); }
        copy.name="Empty Personal Farm"; copy.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity); copy.transform.localScale=Vector3.one;
        copy.GetComponent<FarmPlotModule>().ConfigurePreview(-1,Need(copy.transform,"07 Player Spawn"));
        var blank=PrefabUtility.SaveAsPrefabAsset(copy,Blank); UnityEngine.Object.DestroyImmediate(copy); if(!blank) throw new Exception("Blank prefab failed");
        var models=new[]{trees[0],trees[1],trees[2],Crop("Wheat",false),Crop("Grass",true),Animal("Chicken",false),Animal("Cow",true),Hive()};
        string[] names={"Kirmizi elma","Yesil elma","Armut","Bugday tarlasi","Ot tarlasi","Tavuk","Inek","Ari kovani"};
        string[] products={"Elma","Yesil elma","Armut","Bugday","Ot","Yumurta","Sut","Bal"};
        int[] prices={100,150,200,75,50,150,350,200}, times={20,25,30,15,12,25,35,30};
        var items=Enumerable.Range(0,8).Select(i=>new FarmBuildPrototype.Item{name=names[i],product=products[i],price=prices[i],seconds=times[i],prefab=models[i]}).ToArray();
        SetupScene(Root+"/Scenes/SoloFarmPreview.unity",Root+"/Scenes/SoloFarmPlay.unity",blank,items,1);
        SetupScene(Root+"/Scenes/VillagePreview.unity",Root+"/Scenes/VillagePlay.unity",blank,items,4);
        AssetDatabase.SaveAssets(); Debug.Log("IDEAL_FARM_CUSTOM_READY");
    }
}