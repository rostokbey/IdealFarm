using System;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using IdealFarm;

public static class IdealFarmPlayerSetup
{
    const string Root = "Assets/IdealFarm";
    const string ScenePath = Root+"/Scenes/Farm.unity";
    static Material skin, shirt, denim, shoe, straw, band, hair, eyes, blush;
    public static void Setup()
    {
        var scene=EditorSceneManager.OpenScene(ScenePath,OpenSceneMode.Single);
        var roots=scene.GetRootGameObjects();
        var world=roots.FirstOrDefault(g=>g.name=="Ideal Farm World");
        var cam=roots.Select(g=>g.GetComponent<Camera>()).FirstOrDefault(c=>c!=null && c.CompareTag("MainCamera"));
        if (!world || !cam) throw new InvalidOperationException("Farm world or Main Camera not found.");
        if (roots.Any(g=>g.name=="Farm Player")) throw new InvalidOperationException("Farm Player already exists. No duplicate created.");
        string folder=Root+"/Materials/Player";
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(Root+"/Materials","Player");
        skin=Mat("Skin","F0B78B"); shirt=Mat("Shirt","F6E3B1"); denim=Mat("Denim","416C93"); shoe=Mat("Boot","684832"); straw=Mat("Hat","E1BA70"); band=Mat("HatBand","996044"); hair=Mat("Hair","684632"); eyes=Mat("Eye","292D2C"); blush=Mat("Cheek","E99182");
        Transform spawn=world.transform.Find("07 Player Spawn");
        var player=new GameObject("Farm Player");
        player.transform.position=(spawn?spawn.position:new Vector3(0,0,-5))+Vector3.up*.12f;
        var cc=player.AddComponent<CharacterController>();
        cc.height=1.95f; cc.radius=.38f; cc.center=new Vector3(0,.975f,0); cc.stepOffset=.32f; cc.skinWidth=.035f; cc.minMoveDistance=0f;
        var visual=Group("Farmer Visual",player.transform,Vector3.zero);
        visual.localRotation=Quaternion.Euler(0,145,0);
        Part(PrimitiveType.Sphere,"Torso",visual,new Vector3(0,1.01f,0),new Vector3(.78f,.76f,.5f),shirt);
        Part(PrimitiveType.Cube,"Overalls",visual,new Vector3(0,.92f,.23f),new Vector3(.44f,.46f,.13f),denim);
        for(int i=-1;i<=1;i+=2)
        {
            Part(PrimitiveType.Cube,"Strap",visual,new Vector3(i*.19f,1.15f,.23f),new Vector3(.095f,.36f,.085f),denim);
            Part(PrimitiveType.Sphere,"Button",visual,new Vector3(i*.19f,1.03f,.31f),new Vector3(.065f,.065f,.04f),straw);
        }
        Part(PrimitiveType.Sphere,"Head",visual,new Vector3(0,1.57f,0),new Vector3(.78f,.76f,.7f),skin);
        Part(PrimitiveType.Sphere,"Hair",visual,new Vector3(0,1.71f,-.10f),new Vector3(.8f,.58f,.68f),hair);
        for(int i=-1;i<=1;i+=2)
        {
            Part(PrimitiveType.Sphere,"Eye",visual,new Vector3(i*.15f,1.59f,.314f),new Vector3(.09f,.12f,.075f),eyes);
            Part(PrimitiveType.Sphere,"Cheek",visual,new Vector3(i*.23f,1.48f,.295f),new Vector3(.12f,.065f,.04f),blush);
        }
        Part(PrimitiveType.Sphere,"Nose",visual,new Vector3(0,1.5f,.35f),new Vector3(.09f,.09f,.08f),skin);
        Part(PrimitiveType.Cylinder,"Hat brim",visual,new Vector3(0,1.88f,0),new Vector3(1.08f,.045f,.96f),straw);
        Part(PrimitiveType.Cylinder,"Hat crown",visual,new Vector3(0,2.03f,0),new Vector3(.66f,.16f,.62f),straw);
        Part(PrimitiveType.Cylinder,"Hat ribbon",visual,new Vector3(0,1.92f,0),new Vector3(.68f,.04f,.64f),band);
        var ll=Leg(visual,-1); var rl=Leg(visual,1); var la=Arm(visual,-1); var ra=Arm(visual,1);
        var driver=player.AddComponent<FarmPlayer>();
        driver.followCamera=cam; driver.visual=visual; driver.leftLeg=ll; driver.rightLeg=rl; driver.leftArm=la; driver.rightArm=ra;
        // Existing building walls and fence rails already have colliders. Add trunks only.
        foreach(var t in world.GetComponentsInChildren<Transform>(true))
            if(t.name=="Trunk" && !t.GetComponent<Collider>()) t.gameObject.AddComponent<CapsuleCollider>();
        var sun=RenderSettings.sun;
        if(sun) sun.intensity=.85f;
        RenderSettings.ambientLight=Hex("9AA99C");
        cam.transform.position=player.transform.position+Vector3.up*1.05f+driver.cameraOffset;
        cam.transform.rotation=Quaternion.LookRotation(-driver.cameraOffset);
        cam.orthographic=true; cam.orthographicSize=driver.zoom;
        if(!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Unable to save Farm scene.");
        AssetDatabase.SaveAssets();
        Debug.Log("IDEAL_FARM_PLAYER_READY | Camera, CharacterController, keyboard, joystick");
    }
    static Transform Leg(Transform parent,int side)
    {
        var t=Group(side<0?"Left leg":"Right leg",parent,new Vector3(side*.19f,.70f,0));
        Part(PrimitiveType.Capsule,"Trouser",t,new Vector3(0,-.22f,0),new Vector3(.29f,.26f,.30f),denim);
        Part(PrimitiveType.Sphere,"Boot",t,new Vector3(0,-.57f,.10f),new Vector3(.34f,.24f,.49f),shoe);
        return t;
    }
    static Transform Arm(Transform parent,int side)
    {
        var t=Group(side<0?"Left arm":"Right arm",parent,new Vector3(side*.40f,1.22f,0));
        Part(PrimitiveType.Capsule,"Sleeve",t,new Vector3(0,-.13f,0),new Vector3(.24f,.16f,.24f),shirt);
        Part(PrimitiveType.Capsule,"Forearm",t,new Vector3(0,-.35f,0),new Vector3(.20f,.15f,.20f),skin);
        Part(PrimitiveType.Sphere,"Hand",t,new Vector3(0,-.49f,0),new Vector3(.23f,.23f,.23f),skin);
        return t;
    }
    static Transform Group(string n,Transform parent,Vector3 p)
    {var t=new GameObject(n).transform; t.SetParent(parent,false); t.localPosition=p; return t;}
    static void Part(PrimitiveType type,string n,Transform parent,Vector3 p,Vector3 scale,Material mat)
    {
        var g=GameObject.CreatePrimitive(type); g.name=n; g.transform.SetParent(parent,false); g.transform.localPosition=p; g.transform.localScale=scale;
        var col=g.GetComponent<Collider>(); if(col) UnityEngine.Object.DestroyImmediate(col);
        g.GetComponent<MeshRenderer>().sharedMaterial=mat;
    }
    static Color Hex(string hex) { ColorUtility.TryParseHtmlString("#"+hex,out Color c); return c; }
    static Material Mat(string n,string hex)
    {
        string path=Root+"/Materials/Player/"+n+".mat";
        var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(m) return m;
        var shader=Shader.Find("Universal Render Pipeline/Lit");
        if(!shader) throw new InvalidOperationException("URP Lit shader not found.");
        m=new Material(shader); m.color=Hex(hex); m.SetFloat("_Smoothness",.08f); AssetDatabase.CreateAsset(m,path); return m;
    }
}