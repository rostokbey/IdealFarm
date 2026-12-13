using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using IdealFarm;

public static class IdealFarmVillageSetup
{
    const string Root = "Assets/IdealFarm";
    const string Original = Root + "/Scenes/Farm.unity";
    const string Solo = Root + "/Scenes/SoloFarmPreview.unity";
    const string Village = Root + "/Scenes/VillagePreview.unity";
    const string PrefabPath = Root + "/Prefabs/PersonalFarm.prefab";
    static Material grass, path, wood, woodLight, stone, water, roof, cream, gold, pink;

    public static void Setup()
    {
        foreach (var p in new[]{Solo,Village,PrefabPath})
            if (AssetDatabase.LoadMainAssetAtPath(p)) throw new InvalidOperationException("Existing asset: " + p);
        var scene = EditorSceneManager.OpenScene(Original, OpenSceneMode.Single);
        var world = RequireRoot(scene,"Ideal Farm World");
        var player = RequireRoot(scene,"Farm Player");
        if (!player.GetComponent<FarmPlayer>()) throw new InvalidOperationException("FarmPlayer component missing.");
        var camera = scene.GetRootGameObjects().Select(g=>g.GetComponent<Camera>()).FirstOrDefault(c=>c && c.CompareTag("MainCamera"));
        if (!camera) throw new InvalidOperationException("Main camera missing.");
        var spawn = world.transform.Find("07 Player Spawn");
        if (!spawn) throw new InvalidOperationException("Spawn anchor missing.");
        if (world.GetComponentsInChildren<FarmPlayer>(true).Length != 0 || world.GetComponentsInChildren<Camera>(true).Length != 0)
            throw new InvalidOperationException("Farm geometry includes player or camera. Cannot safely make prefab.");
        LoadMaterials();
        if (!AssetDatabase.IsValidFolder(Root+"/Prefabs")) AssetDatabase.CreateFolder(Root,"Prefabs");
        var copy = UnityEngine.Object.Instantiate(world);
        copy.name = "Personal Farm";
        copy.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);
        copy.transform.localScale = Vector3.one;
        var module = copy.AddComponent<FarmPlotModule>();
        module.ConfigurePreview(-1,copy.transform.Find("07 Player Spawn"));
        var prefab = PrefabUtility.SaveAsPrefabAsset(copy,PrefabPath);
        UnityEngine.Object.DestroyImmediate(copy);
        if (!prefab || !prefab.GetComponent<FarmPlotModule>()) throw new InvalidOperationException("Prefab creation failed.");

        // Save new scene copies only. Original scene and registered build scenes stay unchanged.
        UnityEngine.Object.DestroyImmediate(world);
        var soloModule = Place(prefab,scene,0,Vector3.zero,0f);
        PositionPlayer(player,camera,soloModule.SpawnAnchor.position+Vector3.up*.12f);
        Validate(scene,1);
        if (!EditorSceneManager.SaveScene(scene,Solo,false)) throw new InvalidOperationException("Solo save failed.");
        Debug.Log("IDEAL_FARM_SOLO_PREVIEW_READY");

        scene = EditorSceneManager.OpenScene(Solo,OpenSceneMode.Single);
        player = RequireRoot(scene,"Farm Player");
        camera = scene.GetRootGameObjects().Select(g=>g.GetComponent<Camera>()).First(c=>c && c.CompareTag("MainCamera"));
        var old = scene.GetRootGameObjects().Single(g=>g.GetComponent<FarmPlotModule>()!=null);
        UnityEngine.Object.DestroyImmediate(old);
        // Each south-facing gate opens towards the central east-west path.
        Place(prefab,scene,0,new Vector3(-58,0,58),0);
        Place(prefab,scene,1,new Vector3(58,0,58),0);
        Place(prefab,scene,2,new Vector3(-58,0,-58),180);
        Place(prefab,scene,3,new Vector3(58,0,-58),180);
        CreateVillageCenter();
        PositionPlayer(player,camera,new Vector3(0,.12f,-12));
        camera.farClipPlane = Mathf.Max(camera.farClipPlane, 250f);
        Validate(scene,4);
        if (!EditorSceneManager.SaveScene(scene,Village,false)) throw new InvalidOperationException("Village save failed.");
        AssetDatabase.SaveAssets();
        Debug.Log("IDEAL_FARM_VILLAGE_READY | 4 slots | 1 local player | no networking");
    }

    static GameObject RequireRoot(Scene scene,string name)
    {
        var found=scene.GetRootGameObjects().FirstOrDefault(g=>g.name==name);
        if(!found) throw new InvalidOperationException("Missing root: "+name);
        return found;
    }
    static FarmPlotModule Place(GameObject prefab,Scene scene,int slot,Vector3 pos,float angle)
    {
        var instance=(GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);
        instance.name="Personal Farm - Slot "+(slot+1);
        instance.transform.SetPositionAndRotation(pos,Quaternion.Euler(0,angle,0));
        var module=instance.GetComponent<FarmPlotModule>();
        module.ConfigurePreview(slot,instance.transform.Find("07 Player Spawn"));
        PrefabUtility.RecordPrefabInstancePropertyModifications(instance.transform);
        PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
        PrefabUtility.RecordPrefabInstancePropertyModifications(module);
        return module;
    }
    static void PositionPlayer(GameObject player,Camera camera,Vector3 position)
    {
        player.transform.position=position;
        var driver=player.GetComponent<FarmPlayer>();
        driver.followCamera=camera;
        camera.transform.position=position+Vector3.up*1.05f+driver.cameraOffset;
        camera.transform.rotation=Quaternion.LookRotation(-driver.cameraOffset);
        camera.orthographic=true;
        camera.orthographicSize=driver.zoom;
    }
    static void Validate(Scene scene,int count)
    {
        var roots=scene.GetRootGameObjects();
        var plots=roots.SelectMany(g=>g.GetComponentsInChildren<FarmPlotModule>(true)).ToArray();
        if(plots.Length!=count || plots.Select(p=>p.PreviewSlot).Distinct().Count()!=count || plots.Any(p=>!p.SpawnAnchor))
            throw new InvalidOperationException("Invalid plot count, slot or spawn anchor.");
        if(roots.SelectMany(g=>g.GetComponentsInChildren<FarmPlayer>(true)).Count()!=1 || roots.SelectMany(g=>g.GetComponentsInChildren<Camera>(true)).Count(c=>c.CompareTag("MainCamera"))!=1)
            throw new InvalidOperationException("Expected one player and one main camera.");
        foreach(var plot in plots)
        {
            var p=new Vector3(2.5f,0,-7f);
            if(Vector3.Distance(p,plot.ToFarmLocal(plot.ToWorld(p)))>.001f)
                throw new InvalidOperationException("Farm local position conversion failed.");
            var r=Quaternion.Euler(0,45,0);
            if(Quaternion.Angle(r,plot.ToFarmLocal(plot.ToWorld(r)))>.1f)
                throw new InvalidOperationException("Farm local rotation conversion failed.");
        }
        Debug.Log("IDEAL_FARM_LAYOUT_VALIDATED | plots="+count+" | transforms OK");
    }
    static Material Mat(string n)
    {
        var mat=AssetDatabase.LoadAssetAtPath<Material>(Root+"/Materials/"+n+".mat");
        if(!mat) throw new InvalidOperationException("Missing material: "+n);
        return mat;
    }
    static void LoadMaterials()
    {
        grass=Mat("GrassDark"); path=Mat("Path"); wood=Mat("Wood"); woodLight=Mat("WoodLight"); stone=Mat("Stone");
        water=Mat("Water"); roof=Mat("Roof"); cream=Mat("Cream"); gold=Mat("Yellow"); pink=Mat("Pink");
    }
    static Vector3 V(float x,float y,float z)=>new Vector3(x,y,z);
    static Transform Group(string n,Transform parent,Vector3 local)
    {
        var t=new GameObject(n).transform; t.SetParent(parent,false); t.localPosition=local; return t;
    }
    static GameObject Part(PrimitiveType kind,string n,Transform parent,Vector3 pos,Vector3 scale,Material mat,bool collision=false)
    {
        var g=GameObject.CreatePrimitive(kind); g.name=n; g.transform.SetParent(parent,false); g.transform.localPosition=pos; g.transform.localScale=scale;
        g.GetComponent<MeshRenderer>().sharedMaterial=mat;
        if(!collision) UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
        return g;
    }
    static GameObject Box(string n,Transform p,Vector3 pos,Vector3 scale,Material m,bool col=false)=>Part(PrimitiveType.Cube,n,p,pos,scale,m,col);
    static GameObject Cyl(string n,Transform p,Vector3 pos,Vector3 scale,Material m,bool col=false)=>Part(PrimitiveType.Cylinder,n,p,pos,scale,m,col);
    static void CreateVillageCenter()
    {
        var root=new GameObject("Shared Village - Visual Prototype").transform;
        // Base under the four tiles, leaving no gaps at the road crossings.
        Box("Village base",root,V(0,-.57f,0),V(220,1,220),grass,true);
        Box("Central path east west",root,V(0,-.04f,0),V(216,.03f,8),path);
        Box("Central path north south",root,V(0,-.035f,0),V(8,.03f,216),path);
        for(int x=-1;x<=1;x+=2)
            Box("Farm access",root,V(x*58,-.03f,0),V(5,.03f,40),path);
        Box("Village square",root,V(0,-.02f,0),V(36,.03f,15),path);
        var fountain=Group("Fountain - future village bonus",root,V(0,0,0));
        Cyl("Stone basin",fountain,V(0,.28f,0),V(4.8f,.28f,4.8f),stone,true);
        Cyl("Water",fountain,V(0,.58f,0),V(4.25f,.035f,4.25f),water);
        Cyl("Pedestal",fountain,V(0,1.08f,0),V(.7f,.57f,.7f),cream);
        Cyl("Upper bowl",fountain,V(0,1.67f,0),V(1.5f,.14f,1.5f),stone);
        var chest=Group("Village Treasury - future interaction",root,V(-10,0,4));
        Box("Chest base",chest,V(0,.7f,0),V(2.4f,1.4f,1.4f),wood,true);
        Box("Chest lid",chest,V(0,1.5f,0),V(2.5f,.3f,1.5f),woodLight);
        for(int s=-1;s<=1;s+=2) Box("Gold band",chest,V(s*.75f,1.68f,0),V(.18f,.08f,1.55f),gold);
        Box("Lock",chest,V(0,1.12f,-.73f),V(.36f,.4f,.12f),gold);
        var depot=Group("Shared Depot - future interaction",root,V(11,0,4));
        Box("Depot walls",depot,V(0,1.45f,0),V(5,2.9f,4),woodLight,true);
        Box("Depot roof",depot,V(0,3.12f,0),V(5.7f,.5f,4.6f),roof);
        Box("Depot door",depot,V(0,1.12f,-2.03f),V(1.6f,2.25f,.12f),wood);
        Box("Storage crate",depot,V(3,.5f,0),V(.95f,1,.95f),wood);
        var market=Group("Market - future interaction",root,V(-11,0,-4));
        Box("Counter",market,V(0,.7f,0),V(3,1.4f,1.3f),woodLight,true);
        for(int x=-1;x<=1;x+=2) for(int z=-1;z<=1;z+=2)
            Box("Awning post",market,V(x*1.4f,1.8f,z*.62f),V(.12f,3.6f,.12f),wood);
        for(int i=0;i<6;i++) Box("Awning stripe",market,V(-1.5f+i*.6f,3.55f,0),V(.6f,.14f,2.05f),i%2==0?roof:cream);
        var board=Group("Village project board - future interaction",root,V(10,0,-4));
        for(int s=-1;s<=1;s+=2) Box("Board post",board,V(s*.9f,1.1f,0),V(.2f,2.2f,.2f),wood);
        Box("Board",board,V(0,1.7f,0),V(2.4f,1.3f,.2f),woodLight,true);
        Box("Notice",board,V(0,1.7f,-.12f),V(1.6f,.8f,.04f),cream);
        for(int i=0;i<8;i++)
        {
            float x=-5.8f+(i%4)*3.9f,z=i<4?-6.3f:6.3f;
            Cyl("Flower pot",root,V(x,.28f,z),V(.75f,.28f,.75f),woodLight);
            Part(PrimitiveType.Sphere,"Flowers",root,V(x,.76f,z),V(.65f,.65f,.65f),i%2==0?pink:gold);
        }
        // Keep a player from falling off the combined preview terrain.
        for(int s=-1;s<=1;s+=2)
        {
            var t=Group("Invisible outer boundary",root,V(s*109,1,0));
            t.gameObject.AddComponent<BoxCollider>().size=V(.5f,2,218);
            t=Group("Invisible outer boundary",root,V(0,1,s*109));
            t.gameObject.AddComponent<BoxCollider>().size=V(218,2,.5f);
        }
    }
}