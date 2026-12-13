using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class IdealFarmWorld
{
    const string Root = "Assets/IdealFarm";
    const string ScenePath = Root + "/Scenes/Farm.unity";
    static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();
    static Transform world;
    static System.Random rng;

    public static void Create()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
            throw new InvalidOperationException("Farm.unity already exists; refusing overwrite.");
        Folder(Root, "Scenes"); Folder(Root, "Materials");
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) throw new InvalidOperationException("URP Lit shader missing.");
        Mats.Clear(); rng = new System.Random(42);
        Paint("Grass", "91C96D"); Paint("GrassDark", "79B45C"); Paint("GrassLight", "A8D77C");
        Paint("Path", "DDB783"); Paint("Soil", "986444"); Paint("SoilLight", "B98255");
        Paint("Wood", "885638"); Paint("WoodLight", "D2A16B"); Paint("Cream", "FFF0D0");
        Paint("Roof", "BC6553"); Paint("RoofEdge", "8E4539"); Paint("Barn", "CC8060");
        Paint("Leaf", "528F44"); Paint("LeafLight", "79B951"); Paint("LeafDark", "3D783E");
        Paint("Apple", "E85A4C"); Paint("GreenApple", "B6D84F"); Paint("Pear", "F1D16B");
        Paint("Water", "62B8C8", .25f); Paint("WaterLight", "A8E1DA"); Paint("Sand", "E1C48F");
        Paint("Glass", "78B9CA", .3f); Paint("Stone", "9BAA9B"); Paint("White", "FFF6E5");
        Paint("Pink", "F59BA8"); Paint("Yellow", "F6D36A"); Paint("Stem", "477C3F");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        world = new GameObject("Ideal Farm World").transform;
        var terrain = Group("01 Ground and Paths", world);
        Cube("Farm ground 100m", terrain, V(0,-.5f,0), V(100,1,100), "Grass", true);
        Cube("Main road", terrain,V(0,.015f,-8),V(4.2f,.03f,80),"Path");
        Cube("Cross road",terrain,V(0,.02f,0),V(76,.04f,4),"Path");
        Cube("House walkway",terrain,V(-14,.025f,6),V(3,.05f,12),"Path");
        Cube("Barn walkway",terrain,V(19,.025f,7),V(3,.05f,14),"Path");
        // buildings face the camera / south
        var buildings = Group("02 Buildings",world);
        House("Farmhouse", buildings, V(-14,0,15), 9,7,4.8f,"Cream","Roof",true);
        House("Barn", buildings, V(19,0,18), 10,8,5.4f,"Barn","Roof",false);
        House("Chicken coop", buildings, V(33,0,14), 4.6f,4.4f,3.1f,"WoodLight","RoofEdge",false);
        var orchard = Group("03 Orchard - 12 fruit trees",world);
        for(int r=0;r<3;r++) for(int c=0;c<4;c++)
        {
            string fruit = c<2 ? "Apple" : c==2 ? "GreenApple" : "Pear";
            Tree(orchard,V(-31+c*5.0f,0,-8-r*5.5f),fruit,1f+(float)rng.NextDouble()*.16f);
        }
        FenceRect(orchard,-23.5f,-13.5f,21,16); // perimeter with south gate
        var crops=Group("04 Crop plots - 24",world);
        for(int r=0;r<4;r++) for(int c=0;c<6;c++)
        {
            Vector3 p=V(10+c*3.0f,0,-8-r*3.0f);
            var plot=Group("Plot "+(r*6+c+1),crops,p);
            Cube("Soil",plot,V(0,.11f,0),V(2.6f,.22f,2.6f),"Soil");
            for(int i=0;i<3;i++) Cube("Furrow",plot,V(-.75f+i*.75f,.24f,0),V(.25f,.11f,2.2f),"SoilLight");
            if(r<2) for(int i=0;i<4;i++)
            {
                var q=V((i%2)*.85f-.42f,.38f,(i/2)*.85f-.42f);
                Ball("Seedling",plot,q,V(.32f,.35f,.52f),"LeafLight");
                Ball("Leaf",plot,q+V(.15f,.08f,0),V(.32f,.18f,.25f),"Leaf");
            }
        }
        var pond=Group("05 Pond",world,V(30,0,-31));
        Cylinder("Shore",pond,V(0,.045f,0),V(14,.045f,10),"Sand");
        Cylinder("Water",pond,V(0,.12f,0),V(12.6f,.04f,8.7f),"Water");
        for(int i=0;i<5;i++) Cube("Water glint",pond,V(-3+i*1.4f,.165f,Mathf.Sin(i)*1.7f),V(.95f,.012f,.12f),"WaterLight");
        Cube("Pier",pond,V(0,.32f,4.1f),V(2.5f,.24f,4.2f),"WoodLight",true);
        for(int i=0;i<7;i++) Cube("Pier plank",pond,V(0,.46f,2.3f+i*.57f),V(2.6f,.1f,.52f),"Wood");
        for(int i=0;i<8;i++) { float a=i*Mathf.PI/4f; Ball("Shore stone",pond,V(Mathf.Cos(a)*7.1f,.28f,Mathf.Sin(a)*5.0f),V(.8f,.55f,.75f),"Stone"); }
        var decor=Group("06 Fences and Decorations",world);
        FenceRect(decor,19,18,17,16);
        FenceRect(decor,33,14,8,9);
        // perimeter at edges of the active farm area; entrance at the south.
        FenceLine(decor,V(-42,0,-40),V(-3,0,-40)); FenceLine(decor,V(3,0,-40),V(42,0,-40));
        FenceLine(decor,V(-42,0,-40),V(-42,0,40)); FenceLine(decor,V(42,0,-40),V(42,0,40));
        FenceLine(decor,V(-42,0,40),V(42,0,40));
        for(int i=0;i<10;i++) { float x=-38+i*8; Tree(decor,V(x,0,43),null,.85f); }
        for(int i=0;i<18;i++)
        {
            float x=-38+(float)rng.NextDouble()*76;
            float z=i%2==0? -36f+(float)rng.NextDouble()*3 : 34f+(float)rng.NextDouble()*3;
            Flower(decor,V(x,0,z),i%2==0?"Pink":"Yellow");
        }
        Bench(decor,V(-7,0,4)); Bench(decor,V(7,0,4));
        Group("07 Player Spawn",world,V(0,0,-5));
        // Marker only; actual controller is the next step.
        var camGO=new GameObject("Main Camera"); camGO.tag="MainCamera";
        var cam=camGO.AddComponent<Camera>(); camGO.AddComponent<AudioListener>();
        camGO.transform.position=V(52,66,-76); camGO.transform.LookAt(V(0,0,1));
        cam.orthographic=true; cam.orthographicSize=43; cam.nearClipPlane=.1f; cam.farClipPlane=220;
        cam.clearFlags=CameraClearFlags.SolidColor; cam.backgroundColor=Hex("BCDCD8"); cam.allowHDR=false;
        var sunGO=new GameObject("Sun"); var sun=sunGO.AddComponent<Light>(); sun.type=LightType.Directional;
        sunGO.transform.rotation=Quaternion.Euler(48,-35,0); sun.color=Hex("FFF1D7"); sun.intensity=1.15f; sun.shadows=LightShadows.Soft;
        RenderSettings.sun=sun; RenderSettings.ambientMode=AmbientMode.Flat; RenderSettings.ambientLight=Hex("BAC7BB");
        RenderSettings.fog=false;
        // Keep all other registered scenes; make Farm the first enabled scene.
        var old=EditorBuildSettings.scenes.Where(s=>s.path!=ScenePath).ToList();
        old.Insert(0,new EditorBuildSettingsScene(ScenePath,true));
        if(!EditorSceneManager.SaveScene(scene,ScenePath)) throw new InvalidOperationException("Scene save failed.");
        EditorBuildSettings.scenes=old.ToArray(); AssetDatabase.SaveAssets();
        Debug.Log("IDEAL_FARM_WORLD_READY | "+ScenePath+" | Objects: "+scene.GetRootGameObjects().Sum(g=>g.GetComponentsInChildren<Transform>(true).Length));
    }
    static void Folder(string root,string name) { if(!AssetDatabase.IsValidFolder(root+"/"+name)) AssetDatabase.CreateFolder(root,name); }
    static Vector3 V(float x,float y,float z)=>new Vector3(x,y,z);
    static Color Hex(string s) { ColorUtility.TryParseHtmlString("#"+s,out Color c); return c; }
    static void Paint(string name,string hex,float smooth=.05f)
    {
        string path=Root+"/Materials/"+name+".mat";
        var m=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(m==null) { m=new Material(Shader.Find("Universal Render Pipeline/Lit")); m.color=Hex(hex); m.SetFloat("_Smoothness",smooth); AssetDatabase.CreateAsset(m,path); }
        Mats[name]=m;
    }
    static Transform Group(string n,Transform p,Vector3 pos=default(Vector3)) { var t=new GameObject(n).transform; t.SetParent(p,false); t.localPosition=pos; return t; }
    static GameObject Part(PrimitiveType kind,string name,Transform p,Vector3 pos,Vector3 scale,string material,bool collider=false)
    {
        var g=GameObject.CreatePrimitive(kind); g.name=name; g.transform.SetParent(p,false); g.transform.localPosition=pos; g.transform.localScale=scale;
        var r=g.GetComponent<MeshRenderer>(); r.sharedMaterial=Mats[material];
        if(!collider) { var col=g.GetComponent<Collider>(); if(col!=null) UnityEngine.Object.DestroyImmediate(col); }
        return g;
    }
    static GameObject Cube(string n,Transform p,Vector3 pos,Vector3 scale,string m,bool col=false)=>Part(PrimitiveType.Cube,n,p,pos,scale,m,col);
    static GameObject Ball(string n,Transform p,Vector3 pos,Vector3 scale,string m)=>Part(PrimitiveType.Sphere,n,p,pos,scale,m);
    static GameObject Cylinder(string n,Transform p,Vector3 pos,Vector3 scale,string m)=>Part(PrimitiveType.Cylinder,n,p,pos,scale,m);
    static void House(string name,Transform parent,Vector3 pos,float w,float d,float h,string wall,string roof,bool chimney)
    {
        var p=Group(name,parent,pos);
        Cube("Foundation",p,V(0,.16f,0),V(w+.45f,.32f,d+.45f),"Stone",true);
        Cube("Walls",p,V(0,h/2+.3f,0),V(w,h,d),wall,true);
        float slope=30*Mathf.Deg2Rad; float half=w/2+.45f; float rise=Mathf.Tan(slope)*half;
        // Roof halves extend beyond walls, with triangular gables made of persistent primitive trim.
        for(int side=-1;side<=1;side+=2)
        {
            var slab=Cube("Roof slope",p,V(side*half/2,h+.3f+rise/2,0),V(half/Mathf.Cos(slope),.32f,d+.9f),roof);
            slab.transform.localRotation=Quaternion.Euler(0,0,-side*30);
        }
        // Fill the gable volume with horizontal strips. Roof covers the stepped edges.
        for(int i=0;i<12;i++) { float y=(i+.5f)*rise/12; float sw=Mathf.Max(.1f,w*(1-y/rise)); Cube("Gable",p,V(0,h+.3f+y,0),V(sw,rise/12+.025f,d-.05f),wall); }
        Cube("Ridge",p,V(0,h+.3f+rise,0),V(.42f,.33f,d+1.0f),"RoofEdge");
        Cube("Door frame",p,V(0,1.42f,-d/2-.08f),V(w*.25f,2.55f,.18f),"WoodLight");
        Cube("Door",p,V(0,1.4f,-d/2-.2f),V(w*.19f,2.28f,.13f),"Wood");
        Ball("Handle",p,V(w*.065f,1.42f,-d/2-.3f),V(.17f,.17f,.17f),"Yellow");
        for(int s=-1;s<=1;s+=2)
        {
            float x=s*w*.31f; float wy=h*.64f;
            Cube("Window frame",p,V(x,wy,-d/2-.07f),V(w*.21f,1.4f,.18f),"White");
            Cube("Window glass",p,V(x,wy,-d/2-.18f),V(w*.17f,1.12f,.06f),"Glass");
            Cube("Window cross",p,V(x,wy,-d/2-.24f),V(.09f,1.15f,.04f),"White");
            Cube("Window cross",p,V(x,wy,-d/2-.24f),V(w*.17f,.09f,.04f),"White");
            Cube("Corner post",p,V(s*(w/2-.08f),h/2+.3f,-d/2-.03f),V(.25f,h,.28f),"WoodLight");
        }
        Cube("Step",p,V(0,.16f,-d/2-.65f),V(w*.3f,.32f,1.25f),"Stone",true);
        if(chimney) Cube("Chimney",p,V(w*.25f,h+.3f+rise*.65f,d*.23f),V(.8f,2.25f,.85f),"RoofEdge");
    }
    static void Tree(Transform parent,Vector3 pos,string fruit,float scale)
    {
        var t=Group(fruit==null?"Shade tree":fruit+" tree",parent,pos); t.localScale=Vector3.one*scale;
        Cylinder("Trunk",t,V(0,1.1f,0),V(.48f,1.1f,.48f),"Wood");
        Ball("Crown",t,V(0,2.75f,0),V(2.65f,2.6f,2.5f),"Leaf");
        Ball("Crown top",t,V(.13f,3.47f,.1f),V(1.9f,1.85f,1.8f),"LeafLight");
        Ball("Crown side",t,V(-.73f,2.65f,.03f),V(1.65f,1.8f,1.8f),"LeafDark");
        if(fruit!=null) for(int i=0;i<6;i++) { float a=i*Mathf.PI/3f; Ball("Fruit",t,V(Mathf.Cos(a)*1.16f,2.55f+(i%2)*.38f,Mathf.Sin(a)*1.16f),V(.35f,.38f,.35f),fruit); }
    }
    static void FenceLine(Transform p,Vector3 a,Vector3 b)
    {
        float len=Vector3.Distance(a,b); int segments=Mathf.Max(1,Mathf.CeilToInt(len/3f));
        Vector3 delta=(b-a)/segments;
        for(int i=0;i<=segments;i++) Cube("Fence post",p,a+delta*i+V(0,.65f,0),V(.2f,1.3f,.2f),"Wood",true);
        for(int i=0;i<segments;i++) for(int j=0;j<2;j++)
        {
            var rail=Cube("Fence rail",p,a+delta*(i+.5f)+V(0,.42f+j*.48f,0),V(delta.magnitude,.16f,.13f),"WoodLight",true);
            rail.transform.localRotation=Quaternion.Euler(0,-Mathf.Atan2(delta.z,delta.x)*Mathf.Rad2Deg,0);
        }
    }
    static void FenceRect(Transform p,float x,float z,float w,float d)
    {
        float l=x-w/2,r=x+w/2,b=z-d/2,t=z+d/2;
        FenceLine(p,V(l,0,b),V(x-1.6f,0,b)); FenceLine(p,V(x+1.6f,0,b),V(r,0,b));
        FenceLine(p,V(l,0,b),V(l,0,t)); FenceLine(p,V(r,0,b),V(r,0,t)); FenceLine(p,V(l,0,t),V(r,0,t));
    }
    static void Flower(Transform p,Vector3 pos,string color)
    {
        var t=Group("Wildflower",p,pos); Cylinder("Stem",t,V(0,.21f,0),V(.045f,.21f,.045f),"Stem");
        for(int i=0;i<5;i++) { float a=i*2*Mathf.PI/5; Ball("Petal",t,V(Mathf.Cos(a)*.12f,.46f,Mathf.Sin(a)*.12f),V(.16f,.09f,.16f),color); }
        Ball("Center",t,V(0,.48f,0),V(.15f,.1f,.15f),"Yellow");
    }
    static void Bench(Transform p,Vector3 pos)
    {
        var t=Group("Bench",p,pos); Cube("Seat",t,V(0,.55f,0),V(2.2f,.16f,.7f),"WoodLight",true);
        Cube("Back",t,V(0,1.0f,.29f),V(2.2f,.55f,.13f),"WoodLight");
        for(int s=-1;s<=1;s+=2) Cube("Leg",t,V(s*.83f,.25f,0),V(.18f,.5f,.55f),"Wood");
    }
}