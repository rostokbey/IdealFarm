using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IdealFarm
{
    // Local gameplay test; not an authoritative online economy.
    public sealed class FarmBuildPrototype : MonoBehaviour
    {
        [Serializable] public class Item { public string name, product; public int price, seconds; public GameObject prefab; }
        [Serializable] public class Placed { public int type,x,z; public long ready,last,fedUntil,fertUntil; public float work; public long craftReady, qualityUntil; public int craftRecipe=-1, craftCount; }
        [Serializable] public class Save { public int profession=-1,money=1200,stock,xp; public int[] inventory=new int[20]; public List<Placed> placed=new List<Placed>(); public VillageLedger village; public List<MarketOrder> orders=new List<MarketOrder>(); public long day=-1,villageJoinAfter,foodUntil,jamUntil,cheeseUntil,butterUntil,candleUntil; public int feedBought,fertBought, dailyMask; }
        public FarmPlotModule farm;
        public FarmPlayer player;
        public Item[] items;
        const string OldKey="IdealFarm.CustomFarm.Prototype.v1", PreviousKey="IdealFarm.CustomFarm.Prototype.v2", Key="IdealFarm.CustomFarm.Prototype.v3";
        const float Grid=5f;
        const int Feed=8, Fert=9;
        static readonly int[] Jobs={0,0,0,1,1,2,2,3,3,1,1,0,2,1,2,3,3};
        static readonly string[] Names={"Kırmızı elma","Yeşil elma","Armut","Buğday","Ot","Yumurta","Süt","Bal","Yem","Gübre","Balmumu","Kaliteli yem","Kaliteli gübre","Un","Ballı reçel","Ballı ekmek","Peynir","Tereyağı","Mum","Kaliteli bal"};
        static readonly int[] Sale={20,22,25,18,10,25,40,35,8,12,18,28,38,30,190,180,110,115,65,85};
        Save data;
        readonly Dictionary<GameObject,Placed> objects=new Dictionary<GameObject,Placed>();
        sealed class Roamer { public Transform body; public Placed p; public Vector3 target; public float wait; }
        readonly List<Roamer> animals=new List<Roamer>();
        Transform content;
        int build=-1, cellX,cellZ, mode; // retained internal state
        bool hasCell, cellValid, home, resetConfirm;
        Material appliedGhost;
        Placed selected;
        string messageText="";
        float messageUntil;
        string message {get=>messageText;set{messageText=value;messageUntil=Time.unscaledTime+5f;}}
        bool ToastVisible=>!string.IsNullOrEmpty(message)&&Time.unscaledTime<messageUntil;
        GameObject ghost, footprint;
        Material ghostGreen,ghostRed;
        float nextSave;
        static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        bool Animal(int t)=>t==5||t==6;
        bool Plant(int t)=>t>=0&&t<=4;
        bool CanBuild(int t)=>data!=null&&t>=0&&t<items.Length&&data.profession==Jobs[t];
        int Level=>1+data.xp/50;
        float Speed=>1f+Mathf.Min(5,Level-1)*.05f;
        string ProfessionName=>new[]{"Meyvecilik","Tarımcılık","Hayvancılık","Arıcılık"}[data.profession];

        void Start()
        {
            if(!farm||!player||items==null||items.Length!=8||items.Any(i=>i==null||!i.prefab||i.seconds<=0)) { Debug.LogError("Farm references missing"); enabled=false; return; }
            var flower=Resources.Load<GameObject>("IdealFarmPremium/FlowerPlot");
            if(!flower){Debug.LogError("FlowerPlot resource missing");enabled=false;return;}
            items=items.Concat(new[]{new Item{name="Çiçek bahçesi",product="",price=90,seconds=1,prefab=flower}}).ToArray();
            // Keep serialized type 6 and existing prefab; only rename the animal.
            items[6].name="Koyun";
            AddWorkshops();
            string loadKey=PlayerPrefs.HasKey(Key)?Key:PlayerPrefs.HasKey(PreviousKey)?PreviousKey:OldKey;
            bool migrate=loadKey==OldKey && PlayerPrefs.HasKey(OldKey);
            string raw=PlayerPrefs.GetString(loadKey,"");
            try { if(!string.IsNullOrEmpty(raw)) data=JsonUtility.FromJson<Save>(raw); } catch(Exception) { data=null; }
            if(data==null||data.placed==null||data.profession< -1||data.profession>3||data.money<0||data.xp<0||data.xp>100000000)
            { if(!string.IsNullOrEmpty(raw)) PlayerPrefs.SetString(Key+".recovery",raw); data=new Save(); migrate=false; }
            if(!string.IsNullOrEmpty(raw)&&!PlayerPrefs.HasKey(Key+".beforeLivingEconomy")){PlayerPrefs.SetString(Key+".beforeLivingEconomy",raw);PlayerPrefs.Save();}
            if(!string.IsNullOrEmpty(raw)&&!PlayerPrefs.HasKey(Key+".beforePrecisionPlacement")){PlayerPrefs.SetString(Key+".beforePrecisionPlacement",raw);PlayerPrefs.Save();}
            if(!string.IsNullOrEmpty(raw)&&!PlayerPrefs.HasKey(Key+".beforeLocalRelease")){PlayerPrefs.SetString(Key+".beforeLocalRelease",raw);PlayerPrefs.Save();}
            if(!string.IsNullOrEmpty(raw)&&!PlayerPrefs.HasKey(Key+".beforeOrchardPlacement")){PlayerPrefs.SetString(Key+".beforeOrchardPlacement",raw);PlayerPrefs.Save();}
            data.inventory=Expand(data.inventory);
            if(data.orders==null)data.orders=new List<MarketOrder>();
            if(data.orders.Any(o=>o==null||o.product<0||o.product>=Names.Length||o.remaining<=0||o.remaining>MaxOrderQty||o.price<=0||o.price>MaxOrderPrice)){Debug.LogError("Invalid local market orders; original save preserved.");data=null;enabled=false;return;}
            RefreshDay();
            if(data.village==null&&!string.IsNullOrEmpty(raw)&&!PlayerPrefs.HasKey(Key+".beforeVillageEconomy")){PlayerPrefs.SetString(Key+".beforeVillageEconomy",raw);PlayerPrefs.Save();}
            if(!string.IsNullOrEmpty(raw)&&!PlayerPrefs.HasKey(Key+".beforeVillageProjects"))
            { PlayerPrefs.SetString(Key+".beforeVillageProjects",raw); PlayerPrefs.Save(); }
            EnsureVillageLedger();
            if(migrate && data.profession>=0) { StarterSupplies(); data.money+=Mathf.Clamp(data.stock,0,100000)*25; data.stock=0; }
            bool wantsVillage=data.profession>=0 && PlayerPrefs.GetInt(VillageKey,0)==1;
            if(data.profession<0) PlayerPrefs.SetInt(VillageKey,0);
            string wanted=wantsVillage?"VillagePlay":"SoloFarmPlay";
            if(SceneManager.GetActiveScene().name!=wanted)
            { if(!Application.CanStreamedLevelBeLoaded(wanted)){Debug.LogError("Missing build scene: "+wanted);data=null;enabled=false;return;} switching=true; SceneManager.LoadSceneAsync(wanted); return; }
            content=new GameObject("Player-owned placements (local coordinates)").transform; content.SetParent(farm.transform,false);
            var valid=new List<Placed>(); int refund=0; long now=Now;
            foreach(var p in data.placed)
            {
                if(p==null||p.type<0||p.type>=items.Length) continue;
                if(!CanBuild(p.type)||!Allowed(p.x,p.z,p.type)||valid.Any(q=>Occupied(p.x,p.z,p.type,q))||valid.Count>=80)
                { if(migrate){refund+=items[p.type].price;continue;} Debug.LogError("Invalid saved placement; original save preserved.");data=null;enabled=false;return; }
                if(migrate) { p.last=now; p.work=Animal(p.type)?0:Mathf.Clamp(items[p.type].seconds-(float)(p.ready-now),0,items[p.type].seconds); p.fedUntil=0; p.fertUntil=0; }
                if(p.type>=9&&(p.craftCount<0||p.craftCount>20||(p.craftCount>0&&(p.craftRecipe<0||p.craftRecipe>=Recipes.Length||Recipes[p.craftRecipe].facility!=p.type)))){Debug.LogError("Invalid saved craft queue; original save preserved.");data=null;enabled=false;return;}
                if(float.IsNaN(p.work)||float.IsInfinity(p.work)) p.work=0;
                p.work=Mathf.Clamp(p.work,0,items[p.type].seconds);
                if(p.last<=0||p.last>now) p.last=now;
                valid.Add(p); Spawn(p);
            }
            data.placed=valid; data.money+=refund; Tick(); Persist();
            message=migrate?"Eski kayit aktarildi. Meslek disi alim iadesi: "+refund+" ID. Eski test urunleri ID oldu.":"Meslegine uygun urunleri sec ve yerlestir.";
            player.PremiumUI=true; player.InputBlocked=data.profession<0;
            EnsureMusic();
            CreateMerchant();
            CreateDailyBoard();
            FindVillageBuildings();
            message="Çiftliğine hoş geldin! B ile inşa et, E ile etkileşime gir.";
            Debug.Log("IDEAL_FARM_LOCAL_RELEASE_READY");
        }
        void StarterSupplies() { if(data.profession==2) data.inventory[Feed]+=8; if(data.profession==0||data.profession==1) data.inventory[Fert]+=4; }
        void Persist(){ if(data==null||switching)return; PlayerPrefs.SetString(Key,JsonUtility.ToJson(data)); PlayerPrefs.Save(); }
        void OnApplicationPause(bool paused){if(paused&&data!=null){Tick();Persist();}}
        void OnApplicationFocus(bool focused){if(!focused&&data!=null){Tick();Persist();}}
        void OnDisable(){if(data!=null&&!switching){Tick();Persist();} if(player){player.PremiumUI=false;player.InputBlocked=false;} if(ghost)Destroy(ghost); if(footprint)Destroy(footprint);if(rangeRoot)rangeRoot.SetActive(false);}
        void OnDestroy(){if(ghostGreen)Destroy(ghostGreen);if(ghostRed)Destroy(ghostRed);if(rangeMaterial)Destroy(rangeMaterial);if(rangeRoot)Destroy(rangeRoot);ReleaseArt();}
        void Tick()
        {
            if(data==null||switching)return; long now=Now;
            foreach(var p in data.placed)
            {
                long from=Math.Max(p.last,now-86400); if(from>now){p.last=now;continue;}
                if(p.type>=8){p.last=now;continue;}
                float active=(float)(now-from);
                if(p.type==7 && HasFlowers(p)) active*=1.25f;
                if(Animal(p.type)) {active=(float)Math.Max(0,Math.Min(now,p.fedUntil)-from);active+=.25f*(float)Math.Max(0,Math.Min(now,Math.Min(p.fedUntil,p.qualityUntil))-from);}
                if(Plant(p.type)) {active+=.35f*(float)Math.Max(0,Math.Min(now,p.fertUntil)-from);active+=.15f*(float)Math.Max(0,Math.Min(now,Math.Min(p.fertUntil,p.qualityUntil))-from);}
                // Split timed bonuses at their actual expiry, including offline time.
                float bonusActive=0;
                if(p.type<=4||p.type==7)bonusActive+=.10f*(float)Math.Max(0,Math.Min(now,data.jamUntil)-from);
                if(Animal(p.type))bonusActive+=.10f*(float)Math.Max(0,Math.Min(now,Math.Min(p.fedUntil,data.cheeseUntil))-from);
                p.work=Mathf.Min(items[p.type].seconds,p.work+(active+bonusActive)*Speed*VillageProductionMultiplier(p.type)); p.last=now;
            }
        }
        // Existing saved cells keep their original coordinates. Edge cells use the
        // inner perimeter of the fence (x=42, z=40), rather than extending outside it.
        // Legacy cells stay exactly where they were. Fine placements use half-metre units.
        const int FineBase=1000;
        static bool Fine(int v)=>v>=920&&v<=1080;
        static bool CropPlot(int t)=>t==3||t==4;
        static bool FruitTree(int t)=>t>=0&&t<=2;
        static bool AnimalPlot(int t)=>t==5||t==6;
        static bool PrecisePlacement(int t)=>FruitTree(t)||CropPlot(t)||AnimalPlot(t);
        static bool SamePlacementGroup(int a,int b)=>(FruitTree(a)&&FruitTree(b))||(CropPlot(a)&&CropPlot(b))||(AnimalPlot(a)&&AnimalPlot(b));
        static float PlacementHalf(int t)=>CropPlot(t)?1.75f:FruitTree(t)?1.60f:HalfFootprint(t);
        static float PlacementGap(int a,int b)=>CropPlot(a)&&CropPlot(b)?0f:.05f;
        static float SnapSpacing(int a,int b)=>Mathf.Ceil((PlacementHalf(a)+PlacementHalf(b)+PlacementGap(a,b))*2f-.0001f)*.5f;
        static int FineCode(float v)=>FineBase+Mathf.RoundToInt(v*2f);
        static float CellX(int x)=>Fine(x)?(x-FineBase)*.5f:Mathf.Abs(x)==8?Mathf.Sign(x)*39.5f:x*Grid;
        static float CellZ(int z)=>Fine(z)?(z-FineBase)*.5f:Mathf.Abs(z)==8?Mathf.Sign(z)*37.5f:z*Grid;
        static Vector3 CellPosition(int x,int z)=>new Vector3(CellX(x),0,CellZ(z));
        static int SnapX(float x)=>Mathf.Abs(x)>37.25f?(x<0?-8:8):Mathf.RoundToInt(x/Grid);
        static int SnapZ(float z)=>Mathf.Abs(z)>36.25f?(z<0?-8:8):Mathf.RoundToInt(z/Grid);
        static bool EdgeCell(int x,int z)=>Mathf.Abs(x)==8||Mathf.Abs(z)==8;
        static float HalfFootprint(int t)=>t==7?.95f:t>=3&&t<=6||t==8?1.85f:2.30f;
        bool Allowed(int x,int z,int type)
        {
            if(Fine(x)||Fine(z))
            {
                if(!Fine(x)||!Fine(z)||!PrecisePlacement(type))return false;
                float cx=CellX(x),cz=CellZ(z),half=PlacementHalf(type);
                if(Mathf.Abs(cx)+half>41.9f||Mathf.Abs(cz)+half>39.9f)return false;
                // Keep the main and cross paths clear, and reserve the farmhouse area.
                if(Mathf.Abs(cx)<2.1f+half||Mathf.Abs(cz)<2f+half)return false;
                if(Mathf.Abs(cx+14)<8+half&&cz+half>0&&cz-half<24)return false;
                return true;
            }
            if(x< -8||x>8||z< -8||z>8||x==0||z==0)return false;
            float a=CellX(x),b=CellZ(z);
            return !(Mathf.Abs(a+14)<8&&b>0&&b<24);
        }
        bool Occupied(int x,int z,int type,Placed p)
        {
            if(p.x==x&&p.z==z)return true;
            if(Fine(x)||Fine(z)||Fine(p.x)||Fine(p.z))
            {
                float a=PlacementHalf(type);
                float b=PlacementHalf(p.type);
                float gap=PlacementGap(type,p.type);
                return Mathf.Abs(CellX(x)-CellX(p.x))<a+b+gap-.0001f&&Mathf.Abs(CellZ(z)-CellZ(p.z))<a+b+gap-.0001f;
            }
            if(!EdgeCell(x,z)&&!EdgeCell(p.x,p.z))return false;
            float spacing=HalfFootprint(type)+HalfFootprint(p.type)+.05f;
            return Mathf.Abs(CellX(x)-CellX(p.x))<spacing&&Mathf.Abs(CellZ(z)-CellZ(p.z))<spacing;
        }
        bool ValidCell(int x,int z)=>CanBuild(build)&&Allowed(x,z,build)&&data.money>=items[build].price&&data.placed.Count<80&&!data.placed.Any(p=>Occupied(x,z,build,p))&&!animals.Any(a=>a.body&&Vector3.Distance(a.body.parent.localPosition+a.body.localPosition,CellPosition(x,z))<2.8f);
        void Spawn(Placed p)
        {
            var g=Instantiate(items[p.type].prefab,content); g.name=items[p.type].name;
            g.SetActive(true); g.transform.localPosition=CellPosition(p.x,p.z); g.transform.localRotation=Quaternion.identity; objects.Add(g,p);
            if(!Animal(p.type))return;
            var actor=new GameObject("Walking animal").transform; actor.SetParent(g.transform,false);
            var children=new List<Transform>(); foreach(Transform child in g.transform) if(child!=actor)children.Add(child);
            foreach(var child in children) { if(child.name=="Fence") child.gameObject.SetActive(false); else if(child.name!="Pasture")child.SetParent(actor,true); }
            var old=g.GetComponent<BoxCollider>(); if(old)old.enabled=false;
            var collider=actor.gameObject.AddComponent<BoxCollider>(); collider.center=new Vector3(0,p.type==6?.85f:.65f,0); collider.size=p.type==6?new Vector3(1.8f,1.8f,3f):new Vector3(1.1f,1.4f,1.5f); collider.isTrigger=true;
            animals.Add(new Roamer{body=actor,p=p,target=g.transform.localPosition,wait=UnityEngine.Random.Range(.5f,2f)});
        }
        bool RoamClear(Vector3 pos,Roamer self)
        {
            if(Mathf.Abs(pos.x)>40f||Mathf.Abs(pos.z)>38f)return false;
            if(Mathf.Abs(pos.x+14)<7&&Mathf.Abs(pos.z-15)<6)return false;
            foreach(var p in data.placed) if(p!=self.p && Vector2.Distance(new Vector2(pos.x,pos.z),new Vector2(CellX(p.x),CellZ(p.z)))<2.9f)return false;
            foreach(var a in animals) if(a!=self&&a.body&&Vector3.Distance(pos,a.body.parent.localPosition+a.body.localPosition)<2.1f)return false;
            if(Vector3.Distance(farm.ToFarmLocal(player.transform.position),pos)<1.5f)return false;
            return true;
        }
        void WalkAnimals()
        {
            foreach(var a in animals)
            {
                if(!a.body)continue; Vector3 origin=a.body.parent.localPosition, current=origin+a.body.localPosition;
                if(a.wait>0){a.wait-=Time.deltaTime;continue;}
                if((a.target-current).sqrMagnitude<.04f)
                {
                    a.wait=UnityEngine.Random.Range(.7f,2.5f);
                    for(int j=0;j<8;j++){Vector2 r=UnityEngine.Random.insideUnitCircle*9f;Vector3 candidate=origin+new Vector3(r.x,0,r.y);if(RoamClear(candidate,a)){a.target=candidate;break;}}
                    continue;
                }
                Vector3 step=Vector3.MoveTowards(current,a.target,Time.deltaTime*(a.p.type==6?.8f:1.25f));
                if(!RoamClear(step,a)){a.target=current;a.wait=.8f;continue;}
                Vector3 direction=step-current;
                if(direction.sqrMagnitude>.00001f)a.body.localRotation=Quaternion.Slerp(a.body.localRotation,Quaternion.LookRotation(-direction),Time.deltaTime*7f);
                a.body.localPosition=step-origin;
            }
        }
        void Choose(int profession)
        {
            if(data.profession!=-1)return;data.profession=profession;StarterSupplies();Persist();message="Meslegin secildi. Markette sadece meslegine uygun uretim var.";
        }
        void ClearGhost(){ if(ghost){ghost.SetActive(false);Destroy(ghost);} if(footprint){footprint.SetActive(false);Destroy(footprint);} ghost=null;footprint=null;hasCell=false;cellValid=false;cellLocked=false;appliedGhost=null; }
        void CancelBuild(){build=-1;ClearGhost();}
        Material Tint(Color c)
        {
            Shader s=Shader.Find("Universal Render Pipeline/Unlit");if(!s)s=items[0].prefab.GetComponentInChildren<Renderer>().sharedMaterial.shader;
            var m=new Material(s);if(m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",c);if(m.HasProperty("_Color"))m.SetColor("_Color",c);return m;
        }
        void SelectBuild(int i)
        {
            if(!CanBuild(i))return;CancelBuild();build=i;selected=null;home=false;mode=0;SetPage(0);
            if(!ghostGreen){ghostGreen=Tint(new Color(.08f,.85f,.24f));ghostRed=Tint(new Color(.95f,.13f,.12f));}
            ghost=Instantiate(items[i].prefab,content);ghost.name="Placement preview";
            foreach(var c in ghost.GetComponentsInChildren<Collider>(true))c.enabled=false;
            footprint=GameObject.CreatePrimitive(PrimitiveType.Cube);footprint.name="Placement footprint";footprint.transform.SetParent(content,false);footprint.transform.localScale=new Vector3(4.6f,.08f,4.6f);footprint.GetComponent<Collider>().enabled=false;
            ghost.SetActive(false);footprint.SetActive(false);message="Çimene dokun/tıkla; yeşilse yerleştir.";
        }
        bool OverUI(Vector2 screen)
        {
            float scale=UiScale;Vector2 gui=new Vector2(screen.x,Screen.height-screen.y)/scale;
            float r=Mathf.Clamp(Mathf.Min(Screen.width,Screen.height)*.105f,38f,90f);
            return page!=0||data.profession<0||gui.y<76||gui.y>UiH-95||(ToastVisible&&new Rect((UiW-500)/2,80,500,36).Contains(gui))||(rangeVisible&&new Rect((UiW-440)/2,124,440,45).Contains(gui))|| (nearby!=null&&nearKind==1&&nearby.type<8&&new Rect(UiW-248,90,236,112).Contains(gui)) ||(new Rect((UiW-210)/2,UiH-127,210,36).Contains(gui)&&build<0&&NearestReady()!=null)||Vector2.Distance(screen,new Vector2(r+22,r+22))<r*1.3f;
        }
        bool Hit(Vector2 screen,out RaycastHit hit)
        {
            hit=default;var cam=player.followCamera;return cam&&Physics.Raycast(cam.ScreenPointToRay(screen),out hit,300f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Collide);
        }
        void Preview(Vector2 screen)
        {
            if(build<0||!ghost||OverUI(screen))return;
            if(!Hit(screen,out var hit)){hasCell=false;cellValid=false;ghost.SetActive(false);footprint.SetActive(false);return;}
            Vector3 local=farm.ToFarmLocal(hit.point);
            if(PrecisePlacement(build))
            {
                // Intersect the local ground plane, not the top of existing objects.
                var ray=player.followCamera.ScreenPointToRay(screen);
                var plane=new Plane(farm.transform.up,farm.ToWorld(Vector3.zero));
                if(!plane.Raycast(ray,out float enter)){hasCell=false;cellValid=false;ghost.SetActive(false);footprint.SetActive(false);return;}
                local=farm.ToFarmLocal(ray.GetPoint(enter));
                cellX=FineCode(Mathf.Clamp(local.x,-40f,40f));cellZ=FineCode(Mathf.Clamp(local.z,-38f,38f));
                // Magnetically align to nearby placements of the same group.
                float best=1.1f*1.1f;int bestX=cellX,bestZ=cellZ;
                foreach(var p in data.placed)
                {
                    if(!SamePlacementGroup(build,p.type))continue;
                    float px=CellX(p.x),pz=CellZ(p.z),spacing=SnapSpacing(build,p.type);
                    for(int k=0;k<4;k++)
                    {
                        float x=px+(k==0?spacing:k==1?-spacing:0f),z=pz+(k==2?spacing:k==3?-spacing:0f);
                        float d=(x-local.x)*(x-local.x)+(z-local.z)*(z-local.z);
                        if(d>=best)continue;
                        int xx=FineCode(x),zz=FineCode(z);
                        if(!Fine(xx)||!Fine(zz)||!ValidCell(xx,zz))continue;
                        best=d;bestX=xx;bestZ=zz;
                    }
                }
                cellX=bestX;cellZ=bestZ;
            }
            else {cellX=SnapX(local.x);cellZ=SnapZ(local.z);}
            hasCell=true;
            cellValid=(PrecisePlacement(build)||(hit.collider.GetComponentInParent<FarmPlotModule>()==farm&&hit.collider.gameObject.name=="Farm ground 100m"))&&Mathf.Abs(local.x)<41.9f&&Mathf.Abs(local.z)<39.9f&&ValidCell(cellX,cellZ);
            var pos=CellPosition(cellX,cellZ);float side=PrecisePlacement(build)?PlacementHalf(build)*2f:EdgeCell(cellX,cellZ)?HalfFootprint(build)*2f:4.6f;footprint.transform.localScale=new Vector3(side,.08f,side);ghost.transform.localPosition=pos;footprint.transform.localPosition=pos+Vector3.up*.06f;
            Material m=cellValid?ghostGreen:ghostRed;
            if(appliedGhost!=m) { foreach(var r in ghost.GetComponentsInChildren<Renderer>(true)) { var mats=r.sharedMaterials; for(int j=0;j<mats.Length;j++)mats[j]=m;r.sharedMaterials=mats;r.SetPropertyBlock(null); } footprint.GetComponent<Renderer>().sharedMaterial=m;appliedGhost=m; }
            ghost.SetActive(true);footprint.SetActive(true);
        }
        bool cellLocked;
        void Update()
        {
            if(switching||data==null)return;
            if(pendingScene!=null){ChangeSceneNow();return;}
            UpdateMusic();
            if(data.profession<0){player.InputBlocked=true;return;}
            Tick();WalkAnimals();if(Time.unscaledTime>=nextSave){nextSave=Time.unscaledTime+10f;Persist();}
            FindNearby();
            RefreshDay();if(page==2 && !NearMerchant())SetPage(0);
            if(page==10&&(selected==null||!InReach(selected)))SetPage(0);
            if((page==6&&!NearVillage(vaultAnchor))||(page==7&&!NearVillage(depotAnchor))||(page==9&&!NearVillage(projectAnchor)))SetPage(0);
#if ENABLE_LEGACY_INPUT_MANAGER
            if(Input.GetKeyDown(KeyCode.Escape)){CancelBuild();SetPage(0);}
            if(Input.GetKeyDown(KeyCode.B))TogglePage(1);
            if(Input.GetKeyDown(KeyCode.I))TogglePage(3);
            if(Input.GetKeyDown(KeyCode.K))TogglePage(4);
            if(Input.GetKeyDown(KeyCode.C))TogglePage(5);
            if(page==0&&build<0){
                if(Input.GetKeyDown(KeyCode.E)){
                    var ready=NearestReady();if(nearKind>=2)Interact();else if(ready!=null)CollectTarget(ready);else Interact();
                    nextRepeatHarvest=Time.unscaledTime+.40f;
                }else if(Input.GetKey(KeyCode.E)&&nearKind<2)RepeatHarvest();
            }
            if(page==0 && build>=0)
            {
                if(Input.GetMouseButtonDown(1))CancelBuild();
                if(Input.touchCount>0)
                {if(Input.touchCount==1&&Input.GetTouch(0).phase==TouchPhase.Began)Pointer(Input.GetTouch(0).position);}
                else {if(!cellLocked)Preview(Input.mousePosition);if(Input.GetMouseButtonDown(0))Pointer(Input.mousePosition);}
            }
#endif
        }
        void Pointer(Vector2 screen)
        {
            if(OverUI(screen)||build<0)return;
            Preview(screen);cellLocked=hasCell;message=cellValid?"Uygun alan: Yerleştir'e bas.":"Uygun değil: başka konum seç.";
        }
        void Place()
        {
            if(build<0)return; if(data.money<items[build].price){message="Yetersiz Bakiye";return;}
            if(!cellLocked||!hasCell||!cellValid||!ValidCell(cellX,cellZ))return;
            Tick();var item=items[build];var p=new Placed{type=build,x=cellX,z=cellZ,last=Now};Spawn(p);data.placed.Add(p);data.money-=item.price;cellLocked=false;hasCell=false;cellValid=false;if(ghost)ghost.SetActive(false);if(footprint)footprint.SetActive(false);selected=p;home=false;Persist();message=data.money<item.price?"Yetersiz Bakiye":item.name+" yerleştirildi. Devam etmek için yeni konum seç.";
        }
        void Harvest()
        {
            Tick();if(selected==null||selected.type>=8||!InHarvestReach(selected)||selected.work<items[selected.type].seconds)return;
            int t=selected.type;if(data.inventory[t]>=int.MaxValue-1||(Animal(t)&&data.inventory[Fert]>=int.MaxValue-1)||(t==7&&data.inventory[Wax]>=int.MaxValue-1))return; data.inventory[t]++;if(Animal(t))data.inventory[Fert]++;if(t==7)data.inventory[Wax]++;selected.work=0;selected.last=Now;int xp=HarvestXp()+(data.foodUntil>Now?1:0)+(data.candleUntil>Now?1:0);data.xp+=xp;Persist();message="+1 "+Names[t]+(Animal(t)?"  •  +1 Gübre":t==7?"  •  +1 Balmumu":"")+"  •  +"+xp+" XP";
        }
        int SupplyPrice(int i)=>i==Feed?8:i==Fert?10:0;
        // NPC is outside every player village. Round fee once per transaction.
        const int MerchantFeePercent=20;
        static long MerchantFee(long gross)=>(gross*MerchantFeePercent+99L)/100L;
        static long MerchantTotal(long gross,bool selling)=>selling?gross-MerchantFee(gross):gross+MerchantFee(gross);
        static int MerchantMaxQuantity(int cap,int unit,long budget,bool selling)
        {
            if(cap<=0||unit<=0||budget<0)return 0;
            int lo=0,hi=cap;
            while(lo<hi)
            {
                int mid=lo+(int)(((long)hi-lo+1)/2);
                if(MerchantTotal((long)unit*mid,selling)<=budget)lo=mid;else hi=mid-1;
            }
            return lo;
        }
        void Supply(int i,int quantity)
        {
            RefreshDay();if(page!=2||!NearMerchant()||!SupplyAllowed(i)||quantity<=0||quantity>DailySupplyLeft(i))return;
            int cost=SupplyPrice(i);long gross=(long)cost*quantity,fee=MerchantFee(gross),total=MerchantTotal(gross,false);
            if(cost<=0||total>data.money||quantity>int.MaxValue-data.inventory[i])return;
            data.money-=(int)total;data.inventory[i]+=quantity;if(i==Feed)data.feedBought+=quantity;else data.fertBought+=quantity;Persist();
            message=Names[i]+" +"+quantity+" • -"+total+" İD (komisyon "+fee+")";
        }
        void FeedAnimal()
        {
            Tick();if(selected==null||!InReach(selected)||!Animal(selected.type)||!HasFeed||selected.fedUntil>Now)return;
            bool good=data.inventory[PremiumFeed]>0;data.inventory[good?PremiumFeed:Feed]--;selected.fedUntil=Now+(good?113:90);selected.qualityUntil=good?selected.fedUntil:0;Persist();message=good?"Kaliteli yem: 113 sn tokluk, +%25 hız":"Hayvan 90 saniye tok.";
        }
        void Fertilize()
        {
            Tick();if(selected==null||!InReach(selected)||!Plant(selected.type)||!HasFert||selected.fertUntil>Now)return;
            bool good=data.inventory[PremiumFert]>0;data.inventory[good?PremiumFert:Fert]--;selected.fertUntil=Now+90;selected.qualityUntil=good?selected.fertUntil:0;Persist();message=good?"90 saniye +%50 üretim hızı":"90 saniye +%35 üretim hızı";
        }
        void Sell(int i,int quantity)
        {
            if(page!=2||!NearMerchant()||i<0||i>=Sale.Length||!NpcBuys(i)||quantity<=0||quantity>data.inventory[i])return;
            long gross=(long)NpcSellBase(i)*quantity,fee=MerchantFee(gross),total=MerchantTotal(gross,true);
            if(total>int.MaxValue-data.money)return;
            data.money+=(int)total;data.inventory[i]-=quantity;Persist();
            message=quantity+" × "+Names[i]+" satıldı • +"+total+" İD (komisyon "+fee+")";
        }
        void MakeFeed(int i){if(data.profession!=1||data.inventory[i]<=0||(i!=3&&i!=4))return;data.inventory[i]--;data.inventory[Feed]+=2;Persist();message="1 "+Names[i]+" -> 2 Yem";}
        void ResetTest()
        {
            PlayerPrefs.SetString(Key+".lastTestBackup",JsonUtility.ToJson(data));
            foreach(var g in objects.Keys)if(g)Destroy(g);objects.Clear();animals.Clear();CancelBuild();selected=null;home=false;mode=0;resetConfirm=false;data=new Save();EnsureVillageLedger();RefreshDay();Persist();message="Yeni test profili.";PlayerPrefs.SetInt(VillageKey,0);PlayerPrefs.Save();SetPage(0);if(SceneManager.GetActiveScene().name!="SoloFarmPlay")pendingScene="SoloFarmPlay";
        }
        // Premium presentation and local scene flow. The online economy is not enabled.
        const string VillageKey="IdealFarm.Premium.LocalVillage";
        int page; // 0 world, 1 build, 2 merchant, 3 inventory, 4 village, 5 profile
        bool switching;
        string pendingScene;
        Transform merchant,dailyBoard;
        Placed nearby;
        int nearKind; // 1 production, 2 NPC, 3 house
        const float Reach=3.5f;
        const float HarvestReach=10f;
        float nextRepeatHarvest;
        bool InHarvestReach(Placed p){var t=ObjectAnchor(p);return t&&Distance(t.position)<=HarvestReach;}
        bool ReadyToCollect(Placed p)=>p!=null&&p.type!=8&&(p.type>=9?(p.craftCount>0&&p.craftReady<=Now&&p.craftRecipe>=0&&p.craftRecipe<Recipes.Length):p.work>=items[p.type].seconds);
        void CollectTarget(Placed p)
        {
            if(page!=0||build>=0||switching||!data.placed.Contains(p))return;
            Tick();if(!ReadyToCollect(p))return;
            if(!InHarvestReach(p)){message="Ürüne yaklaşmalısın (10 m).";return;}
            selected=p;if(p.type>=9)CollectCraft();else Harvest();
        }
        Placed NearestReady()
        {
            Placed best=null;float dist=HarvestReach;
            foreach(var p in data.placed){if(!ReadyToCollect(p))continue;var a=ObjectAnchor(p);if(!a)continue;float d=Distance(a.position);if(d<=dist){dist=d;best=p;}}
            return best;
        }
        void RepeatHarvest()
        {
            if(page!=0||build>=0||Time.unscaledTime<nextRepeatHarvest)return;
            nextRepeatHarvest=Time.unscaledTime+.18f;
            var p=NearestReady();if(p!=null)CollectTarget(p);
        }
        float UiScale=>Mathf.Max(.1f,Mathf.Min(Screen.width/1100f,Screen.height/680f));
        float UiW=>Screen.width/UiScale;
        float UiH=>Screen.height/UiScale;
        readonly List<Texture2D> art=new List<Texture2D>();
        Texture2D panelTex,cardTex,buttonTex,hoverTex,disabledTex,trackTex,fillTex;
        Texture2D[] icons;
        GUIStyle panelStyle,cardStyle,disabledStyle,buttonStyle,accentStyle,headerStyle,labelStyle,smallStyle,numberStyle,centerStyle,selectedMarketText;
        static readonly string[] ItemLabels={"Kırmızı elma ağacı","Yeşil elma ağacı","Armut ağacı","Buğday tarlası","Ot tarlası","Tavuk","Koyun","Arı kovanı","Çiçek bahçesi","Değirmen","Fırın","Reçel atölyesi","Mandıra","Yem atölyesi","Gübre tesisi","Bal işleme atölyesi","Balmumu atölyesi"};
        static readonly string[] JobNames={"Meyvecilik","Tarımcılık","Hayvancılık","Arıcılık"};
        static readonly string[] JobDesc={"Meyve bahçeni kur, ağaçlarını gübrele ve meyvelerini topla.","Buğday ve ot yetiştir. Hayvancılar için yem hazırla.","Hayvanlarını besle. Süt, yumurta ve gübre üret.","Kovanlarını kur. Çiçeklerle bal üretimini hızlandır."};
        static readonly int[] JobIcon={0,3,6,7};
        const float FlowerRadius=10f;
        bool InFlowerRange(int x,int z,Placed p){float dx=CellX(p.x)-CellX(x),dz=CellZ(p.z)-CellZ(z);return dx*dx+dz*dz<=FlowerRadius*FlowerRadius;}
        bool HasFlowers(Placed p)=>data.placed.Any(q=>q.type==8&&InFlowerRange(q.x,q.z,p));
        GameObject rangeRoot;
        Material rangeMaterial;
        readonly List<LineRenderer> rangeLines=new List<LineRenderer>();
        int rangeCount;
        bool rangeVisible,rangePreview;
        static AudioSource farmMusic;
        const string MusicMuteKey="IdealFarm.MusicMuted";
        void EnsureMusic()
        {
            if(farmMusic)return;
            var clip=Resources.Load<AudioClip>("IdealFarmPremium/IdealFarmMusic");
            if(!clip){Debug.LogWarning("IdealFarm music missing");return;}
            var g=new GameObject("Ideal Farm - background music");DontDestroyOnLoad(g);
            farmMusic=g.AddComponent<AudioSource>();farmMusic.clip=clip;farmMusic.loop=true;farmMusic.playOnAwake=false;farmMusic.spatialBlend=0;farmMusic.volume=.28f;
            farmMusic.mute=PlayerPrefs.GetInt(MusicMuteKey,0)==1;
#if !UNITY_WEBGL || UNITY_EDITOR
            farmMusic.Play();
#endif
        }
        void UpdateMusic()
        {
            if(!farmMusic)return;
#if ENABLE_LEGACY_INPUT_MANAGER
            if(!farmMusic.isPlaying&&(Input.anyKeyDown||Input.touchCount>0))farmMusic.Play();
#endif
        }
        void ToggleMusic()
        {
            if(!farmMusic)return;farmMusic.mute=!farmMusic.mute;PlayerPrefs.SetInt(MusicMuteKey,farmMusic.mute?1:0);PlayerPrefs.Save();
            if(!farmMusic.mute&&!farmMusic.isPlaying)farmMusic.Play();
        }
        LineRenderer RangeLine(int index,float radius,float width)
        {
            if(!rangeRoot){rangeRoot=new GameObject("Flower coverage (visual only)");rangeRoot.transform.SetParent(content,false);}
            if(!rangeMaterial)rangeMaterial=Tint(new Color(.04f,.55f,.20f));
            while(rangeLines.Count<=index){var g=new GameObject("Coverage ring");g.transform.SetParent(rangeRoot.transform,false);var line=g.AddComponent<LineRenderer>();line.useWorldSpace=false;line.loop=true;line.sharedMaterial=rangeMaterial;line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;line.receiveShadows=false;line.numCornerVertices=2;line.gameObject.SetActive(false);rangeLines.Add(line);}
            var l=rangeLines[index];l.widthMultiplier=width;
            int segments=index==0?64:24;
            if(l.positionCount!=segments){l.positionCount=segments;for(int i=0;i<segments;i++){float a=i*Mathf.PI*2/segments;l.SetPosition(i,new Vector3(Mathf.Cos(a)*radius,0,Mathf.Sin(a)*radius));}}
            l.gameObject.SetActive(true);return l;
        }
        void LateUpdate()
        {
            rangeVisible=false;rangeCount=0;
            if(rangeRoot)rangeRoot.SetActive(false);
            if(data==null||!content||switching||pendingScene!=null||page!=0||data.profession!=3)return;
            int x,z;rangePreview=build==8&&hasCell&&ghost&&ghost.activeSelf;
            if(rangePreview){x=cellX;z=cellZ;}
            else if(build<0&&nearKind==1&&nearby!=null&&nearby.type==8){x=nearby.x;z=nearby.z;}
            else return;
            rangeVisible=true;
            var main=RangeLine(0,FlowerRadius,.18f);main.transform.localPosition=CellPosition(x,z)+Vector3.up*.16f;
            foreach(var p in data.placed){if(p.type!=7||!InFlowerRange(x,z,p))continue;rangeCount++;var mark=RangeLine(rangeCount,1.7f,.20f);mark.transform.localPosition=CellPosition(p.x,p.z)+Vector3.up*.18f;}
            for(int i=rangeCount+1;i<rangeLines.Count;i++)rangeLines[i].gameObject.SetActive(false);
            rangeRoot.SetActive(true);
        }
        void DrawCoverage()
        {
            if(!rangeVisible)return;
            var r=new Rect((UiW-440)/2,124,440,45);Box(r,panelStyle);
            Label(new Rect(r.x+8,r.y+2,r.width-16,r.height-4),"10 m · "+rangeCount+" kovan · +%25 hız"+(rangePreview?" (önizleme)":""),centerStyle);
        }
        bool SupplyAllowed(int i)=>(i==Feed&&data.profession==2)||(i==Fert&&(data.profession==0||data.profession==1));
        Transform ObjectAnchor(Placed p)
        {
            if(Animal(p.type)){var a=animals.FirstOrDefault(x=>x.p==p);if(a!=null&&a.body)return a.body;}
            foreach(var pair in objects)if(pair.Value==p&&pair.Key)return pair.Key.transform;
            return null;
        }
        float Distance(Vector3 position){Vector3 d=player.transform.position-position;d.y=0;return d.magnitude;}
        bool InReach(Placed p){var t=ObjectAnchor(p);return t&&Distance(t.position)<=Reach;}
        bool NearMerchant()=>merchant&&Distance(merchant.position)<=Reach;
        void CreateMerchant()
        {
            merchant=new GameObject("NPC - Köy tüccarı").transform;
            merchant.SetParent(farm.transform,false);merchant.localPosition=new Vector3(1.2f,0,-9f);
            if(player.visual){var model=Instantiate(player.visual.gameObject,merchant);model.name="Merchant visual";model.transform.localPosition=Vector3.zero;model.transform.localRotation=Quaternion.Euler(0,155,0);model.transform.localScale=Vector3.one*1.12f;
                foreach(var renderer in model.GetComponentsInChildren<Renderer>())if(renderer.name=="Overalls"||renderer.name=="Strap"||renderer.name=="Trouser") {var block=new MaterialPropertyBlock();renderer.GetPropertyBlock(block);block.SetColor("_BaseColor",Hex("A86646"));renderer.SetPropertyBlock(block);}}

        }
        void CreateDailyBoard()
        {
            dailyBoard=new GameObject("Daily order board").transform;dailyBoard.SetParent(farm.transform,false);dailyBoard.localPosition=new Vector3(-1.5f,0,-3.5f);
            ProjectPart(dailyBoard,PrimitiveType.Cube,"Post left",new Vector3(-.65f,.95f,0),new Vector3(.14f,1.9f,.14f),"795A3D");
            ProjectPart(dailyBoard,PrimitiveType.Cube,"Post right",new Vector3(.65f,.95f,0),new Vector3(.14f,1.9f,.14f),"795A3D");
            ProjectPart(dailyBoard,PrimitiveType.Cube,"Board",new Vector3(0,1.6f,0),new Vector3(1.7f,1.1f,.18f),"B08C57");
            ProjectPart(dailyBoard,PrimitiveType.Cube,"Notice",new Vector3(0,1.6f,-.11f),new Vector3(1.1f,.75f,.03f),"F3E3BC");
        }
        void FindNearby()
        {
            nearKind=0;nearby=null;float best=Reach;
            if(merchant){float d=Distance(merchant.position);if(d<=best){best=d;nearKind=2;}}
            if(dailyBoard){float d=Distance(dailyBoard.position);if(d<best){best=d;nearKind=7;}}
            float h=Distance(farm.ToWorld(new Vector3(-14,0,10.5f)));if(h<best){best=h;nearKind=3;}
            foreach(var p in data.placed){var a=ObjectAnchor(p);if(!a)continue;float d=Distance(a.position);if(d<best){best=d;nearby=p;nearKind=1;}}
            if(InVillage && vaultAnchor){float d=Distance(vaultAnchor.position);if(d<=Reach&&d<best){best=d;nearby=null;nearKind=4;}}
            if(InVillage && depotAnchor){float d=Distance(depotAnchor.position);if(d<=5f&& (nearKind==0||d<best)){best=d;nearby=null;nearKind=5;}}
            if(InVillage && projectAnchor){float d=Distance(projectAnchor.position);if(d<=Reach&&(nearKind==0||d<best)){nearby=null;nearKind=6;}}
        }
        string Prompt()
        {
            if(nearKind==2)return "Marketi aç";
            if(nearKind==3)return "Çiftlik bilgileri";
            if(nearKind==4)return "Köy kasasını aç";
            if(nearKind==5)return "Ortak depoyu aç";
            if(nearKind==6)return "Köy projelerini aç";
            if(nearKind==7)return "Günlük siparişler";
            if(nearby==null)return "";
            int t=nearby.type;
            if(t>=9)return nearby.craftCount>0&&nearby.craftReady<=Now?"Üretimi topla":"Atölyeyi aç";
            if(t==8)return "Çiçek bahçesi · Bal desteği";
            if(nearby.work>=items[t].seconds)return Names[t]+" topla";
            if(Animal(t)&&nearby.fedUntil<=Now)return HasFeed?"Yem ver":"Yem gerekli";
            if(Plant(t)&&nearby.fertUntil<=Now&&HasFert)return "Gübrele";
            return "Üretim bilgisi";
        }
        void Interact()
        {
            if(page!=0||build>=0||switching||data.profession<0)return;
            Tick();FindNearby();
            if(nearKind==2){SetPage(2);return;}
            if(nearKind==7){SetPage(11);return;}
            if(nearKind==3){SetPage(5);return;}
            if(nearKind==4&&NearVillage(vaultAnchor)){OpenVillagePage(6);return;}
            if(nearKind==5&&NearVillage(depotAnchor)){OpenVillagePage(7);return;}
            if(nearKind==6&&NearVillage(projectAnchor)){projectFromVault=false;SetPage(9);return;}
            if(nearKind!=1||nearby==null||!InReach(nearby))return;
            selected=nearby;int t=selected.type;
            if(t>=9){if(selected.craftCount>0&&selected.craftReady<=Now)CollectCraft();else{recipeIndex=-1;craftPrice="";SetPage(10);}return;}
            if(t==8){message=data.placed.Count(p=>p.type==7&&InFlowerRange(selected.x,selected.z,p))+" kovan kapsanıyor · +%25 üretim hızı.";return;}
            if(selected.work>=items[t].seconds){Harvest();return;}
            if(Animal(t)&&selected.fedUntil<=Now){if(HasFeed)FeedAnimal();else message="Yem yok. Tüccardan satın al.";return;}
            if(Plant(t)&&selected.fertUntil<=Now&&HasFert){Fertilize();return;}
            message=ItemLabels[t]+" · Üretim %"+Mathf.FloorToInt(100*selected.work/items[t].seconds);
        }
        void SetPage(int value){if(value==2&&page!=2){marketSelling=false;marketItem=-1;marketQuantity=1;}page=value;player.InputBlocked=page!=0||data.profession<0;}
        void TogglePage(int value){if(data.profession<0)return;CancelBuild();SetPage(page==value?0:value);}
        void RequestVillage(bool enter)
        {
            if(enter&&Now<data.villageJoinAfter){message="Yeni köy için kalan süre: "+TimeSpan.FromSeconds(data.villageJoinAfter-Now).ToString(@"d\d\ hh\s\ mm\m");return;}
            string dest=enter?"VillagePlay":"SoloFarmPlay";
            if(!Application.CanStreamedLevelBeLoaded(dest)){message="Sahne build listesinde yok: "+dest;return;}
            if(!enter&&!CanCancelVillageOrders()){message="Köy ilanlarını iptal etmek için envanter veya bakiyede yer aç.";return;}
            if(!enter&&!ReturnPrivateStock()){message="Kişisel depon iade edilemedi; önce envanterini boşalt.";return;}
            if(!enter){CancelVillageOrders();data.villageJoinAfter=Now+96L*3600;}Tick();Persist();PlayerPrefs.SetInt(VillageKey,enter?1:0);PlayerPrefs.Save();pendingScene=dest;player.InputBlocked=true;
        }
        void ChangeSceneNow()
        {
            string target=pendingScene;pendingScene=null;CancelBuild();Persist();switching=true;
            SceneManager.LoadSceneAsync(target);
        }
        static Color Hex(string value){ColorUtility.TryParseHtmlString("#"+value,out Color color);return color;}
        Texture2D Rounded(string color,int r=10)
        {
            var t=new Texture2D(40,40,TextureFormat.RGBA32,false);t.wrapMode=TextureWrapMode.Clamp;Color c=Hex(color);var px=new Color[1600];
            for(int y=0;y<40;y++)for(int x=0;x<40;x++){float dx=Mathf.Max(r-x-.5f,x+.5f-(40-r)),dy=Mathf.Max(r-y-.5f,y+.5f-(40-r));float d=Mathf.Sqrt(Mathf.Max(0,dx)*Mathf.Max(0,dx)+Mathf.Max(0,dy)*Mathf.Max(0,dy));Color a=c;a.a*=Mathf.Clamp01(r+.5f-d);px[y*40+x]=a;}
            t.SetPixels(px);t.Apply(false,true);art.Add(t);return t;
        }
        GUIStyle TextStyle(int size,string color,FontStyle font=FontStyle.Normal,TextAnchor anchor=TextAnchor.MiddleLeft)
        {var s=new GUIStyle(GUI.skin.label){fontSize=size,fontStyle=font,alignment=anchor,wordWrap=true,richText=false};s.normal.textColor=Hex(color);return s;}
        GUIStyle Surface(Texture2D t){return new GUIStyle(){normal={background=t},border=new RectOffset(12,12,12,12)};}
        void EnsureArt()
        {
            if(panelTex)return;
            panelTex=Rounded("1C352DFB");cardTex=Rounded("2A493C");buttonTex=Rounded("3D624E");hoverTex=Rounded("527C61");disabledTex=Rounded("3B4541");trackTex=Rounded("142B24");fillTex=Rounded("DDBB72");
            panelStyle=Surface(panelTex);cardStyle=Surface(cardTex);disabledStyle=Surface(disabledTex);
            buttonStyle=new GUIStyle(GUI.skin.button){fontSize=15,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter,wordWrap=true,border=new RectOffset(12,12,12,12),padding=new RectOffset(7,7,3,3)};
            buttonStyle.normal.background=buttonTex;buttonStyle.hover.background=hoverTex;buttonStyle.active.background=hoverTex;buttonStyle.normal.textColor=buttonStyle.hover.textColor=buttonStyle.active.textColor=Hex("FFF3D6");
            accentStyle=new GUIStyle(buttonStyle);accentStyle.normal.background=fillTex;accentStyle.hover.background=Rounded("F0D394");accentStyle.active.background=accentStyle.hover.background;accentStyle.normal.textColor=accentStyle.hover.textColor=accentStyle.active.textColor=Hex("293B2C");
            headerStyle=TextStyle(26,"FFF2D1",FontStyle.Bold);labelStyle=TextStyle(17,"F6EACD");smallStyle=TextStyle(14,"C4D8C5");numberStyle=TextStyle(19,"F2CE83",FontStyle.Bold);centerStyle=TextStyle(17,"FFF2D1",FontStyle.Bold,TextAnchor.MiddleCenter);
            selectedMarketText=TextStyle(14,"293B2C",FontStyle.Bold);
            icons=new Texture2D[12];for(int i=0;i<icons.Length;i++){var t=Resources.Load<Texture2D>("IdealFarmPremium/Icon"+i);icons[i]=t;}
        }
        void ReleaseArt(){foreach(var t in art)if(t)Destroy(t);art.Clear();}
        void Box(Rect r,GUIStyle s){GUI.Box(r,GUIContent.none,s);}
        void Label(Rect r,string s,GUIStyle style){GUI.Label(r,s,style);}
        void Icon(Rect r,int i){if(icons!=null&&i>=0&&i<icons.Length&&icons[i])GUI.DrawTexture(r,icons[i],ScaleMode.ScaleToFit,true);}
        bool Button(Rect r,string text,bool active=true,bool accent=false)
        {
            if(!active){GUI.Box(r,GUIContent.none,disabledStyle);Label(r,text,centerStyle);return false;}
            return GUI.Button(r,text,accent?accentStyle:buttonStyle);
        }
        void Bar(Rect r,float ratio){GUI.DrawTexture(r,trackTex,ScaleMode.StretchToFill);if(ratio>0)GUI.DrawTexture(new Rect(r.x,r.y,r.width*Mathf.Clamp01(ratio),r.height),fillTex,ScaleMode.StretchToFill);}
        Rect Modal(float width,float height)=>new Rect((UiW-width)/2,(UiH-height)/2,width,height);
        void Dim(){Color c=GUI.color;GUI.color=new Color(0.035f,.08f,.06f,.70f);GUI.DrawTexture(new Rect(0,0,UiW,UiH),Texture2D.whiteTexture);GUI.color=c;}
        void DrawProfession()
        {
            Dim();var r=Modal(Mathf.Min(1000,UiW-32),Mathf.Min(584,UiH-32));Box(r,panelStyle);
            Label(new Rect(r.x+28,r.y+16,r.width-56,44),"İDEAL ÇİFTLİK  /  Mesleğini seç",headerStyle);
            Label(new Rect(r.x+28,r.y+60,r.width-56,34),"Kendi çiftliğinle başla. Uzmanlığını seç ve çiftliğini adım adım kur.",smallStyle);
            float cw=(r.width-64)/4;float cy=r.y+108;float ch=r.height-160;
            for(int i=0;i<4;i++){
                Rect card=new Rect(r.x+18+i*(cw+9),cy,cw,ch);Box(card,cardStyle);
                float iconSize=Mathf.Min(cw-30,140);Icon(new Rect(card.center.x-iconSize/2,cy+18,iconSize,iconSize),JobIcon[i]);
                Label(new Rect(card.x+9,cy+170,cw-18,40),JobNames[i],centerStyle);
                Label(new Rect(card.x+14,cy+213,cw-28,95),JobDesc[i],labelStyle);
                if(Button(new Rect(card.x+12,card.yMax-57,cw-24,43),"Bu mesleği seç",true,true)){Choose(i);SetPage(0);}
            }
            Label(new Rect(r.x+25,r.yMax-45,r.width-50,30),"Başlangıç: 1.200 İD  •  Tek kişilik arazi  •  Mesleğine özel üretim",smallStyle);
        }
        void DrawWorldBadges()
        {
            var cam=player.followCamera;if(!cam)return;
            foreach(var p in data.placed)
            {
                if(p.type==8||(p.type>=9?(p.craftCount<=0||p.craftReady>Now||p.craftRecipe<0||p.craftRecipe>=Recipes.Length):p.work<items[p.type].seconds))continue;var t=ObjectAnchor(p);if(!t)continue;
                float height=p.type>=9?4.4f:p.type<=2?4.6f:Animal(p.type)?2.5f:p.type==7?2.6f:1.9f;
                var q=cam.WorldToScreenPoint(t.position+Vector3.up*height);if(q.z<=0)continue;
                float x=q.x/UiScale,y=(Screen.height-q.y)/UiScale+Mathf.Sin(Time.unscaledTime*3f+p.x)*3;
                if(x<20||x>UiW-20||y<76||y>UiH-90)continue;
                var badge=new Rect(x-18,y-18,36,36);bool inRange=InHarvestReach(p);
                Box(badge,inRange?panelStyle:disabledStyle);ProductIcon(new Rect(x-15,y-15,30,30),p.type>=9?Recipes[p.craftRecipe].output:p.type);
                if(build<0&&!OverUI(new Vector2(x*UiScale,Screen.height-y*UiScale))&&GUI.Button(badge,GUIContent.none,GUIStyle.none))CollectTarget(p);
            }
            VillageBadge(cam,dailyBoard,"Günlük siparişler",2.6f);
            if(InVillage){VillageBadge(cam,vaultAnchor,"Köy kasası",2.1f);VillageBadge(cam,depotAnchor,"Ortak depo",3.8f);VillageBadge(cam,projectAnchor,"Köy projeleri",2.8f);}
            if(merchant){var q=cam.WorldToScreenPoint(merchant.position+Vector3.up*2.8f);float x=q.x/UiScale,y=(Screen.height-q.y)/UiScale;if(q.z>0&&x>65&&x<UiW-65&&y>76&&y<UiH-90){Box(new Rect(x-58,y-15,116,30),panelStyle);Label(new Rect(x-58,y-15,116,30),"Tüccar",centerStyle);}}
        }
        void DrawHUD()
        {
            Box(new Rect(12,10,302,64),panelStyle);Icon(new Rect(20,16,49,49),JobIcon[data.profession]);Label(new Rect(77,13,230,25),ProfessionName+"  /  Lv "+Level,centerStyle);Bar(new Rect(82,43,142,9),(data.xp%50)/50f);Label(new Rect(230,35,75,25),(data.xp%50)+"/50 XP",smallStyle);
            Box(new Rect(UiW-195,10,183,64),panelStyle);Icon(new Rect(UiW-188,18,44,44),10);Label(new Rect(UiW-140,12,119,29),"İD "+data.money.ToString("N0"),numberStyle);Label(new Rect(UiW-140,43,119,21),"Kişisel bakiye",smallStyle);
            float x=(UiW-408)/2;string[] names={"İnşa [B]","Çanta [I]","Köy [K]","Profil [C]"};int[] pages={1,3,4,5};for(int i=0;i<4;i++)if(Button(new Rect(x+i*103,19,99,45),names[i]))TogglePage(pages[i]);
            DrawCoverage();
            if(farmMusic&&Button(new Rect(UiW-191,UiH-84,84,34),farmMusic.mute?"Ses: Kapalı":"Ses: Açık"))ToggleMusic();
            if(Button(new Rect(UiW-100,UiH-84,40,34),"+"))player.zoom=Mathf.Max(6,player.zoom-1.5f);if(Button(new Rect(UiW-54,UiH-84,40,34),"−"))player.zoom=Mathf.Min(18,player.zoom+1.5f);
            if(build>=0){var r=new Rect((UiW-510)/2,UiH-87,510,74);Box(r,panelStyle);Label(new Rect(r.x+12,r.y+5,r.width-24,23),ItemLabels[build]+" · "+(data.money<items[build].price?"Yetersiz Bakiye":cellLocked&&cellValid?"Uygun konum":"Araziye tıkla"),centerStyle);if(Button(new Rect(r.x+10,r.y+34,240,34),"Yerleştir",cellLocked&&hasCell&&cellValid&&ValidCell(cellX,cellZ),true))Place();if(Button(new Rect(r.x+260,r.y+34,240,34),"Vazgeç [ESC]"))CancelBuild();return;}
            if(NearestReady()!=null && GUI.RepeatButton(new Rect((UiW-210)/2,UiH-127,210,36),"Yakındakileri topla",buttonStyle))RepeatHarvest();
            if(nearKind!=0){var r=new Rect((UiW-410)/2,UiH-83,410,66);Box(r,panelStyle);if(Button(new Rect(r.x+8,r.y+8,r.width-16,50),"[E]  "+Prompt(),true,true))Interact();}
            if(ToastVisible){Box(new Rect((UiW-500)/2,80,500,36),panelStyle);Label(new Rect((UiW-484)/2,81,484,34),message,smallStyle);}
            if(nearby!=null&&nearKind==1&&nearby.type<8){int t=nearby.type;var r=new Rect(UiW-248,90,236,t==7?112:85);Box(r,panelStyle);Label(new Rect(r.x+10,r.y+4,216,28),ItemLabels[t],labelStyle);Bar(new Rect(r.x+10,r.y+36,216,10),nearby.work/items[t].seconds);Label(new Rect(r.x+10,r.y+50,216,28),Animal(t)&&nearby.fedUntil<=Now?"Aç · üretim durdu":"Üretim %"+Mathf.FloorToInt(100*nearby.work/items[t].seconds),smallStyle);if(t==7)Label(new Rect(r.x+10,r.y+79,216,28),HasFlowers(nearby)?"Çiçek bonusu: +%25":"Çiçek bonusu: yok",smallStyle);}
        }
        bool marketSelling;
        int marketItem=-1, marketQuantity=1;
        int TradeMax(int i)
        {
            if(i<0||i>=Names.Length)return 0;
            if(marketSelling&&!NpcBuys(i))return 0;
            if(marketSelling)return MerchantMaxQuantity(data.inventory[i],NpcSellBase(i),(long)int.MaxValue-data.money,true);
            if(!SupplyAllowed(i))return 0;
            return MerchantMaxQuantity(Mathf.Min(DailySupplyLeft(i),int.MaxValue-data.inventory[i]),SupplyPrice(i),data.money,false);
        }
        void MarketTab(bool sell)
        {
            if(marketSelling==sell)return;
            marketSelling=sell;marketItem=-1;marketQuantity=1;
        }
        void DrawMerchant(Rect r)
        {
            if(Button(new Rect(r.x+22,r.y+91,182,42),"Satın al",true,!marketSelling))MarketTab(false);
            if(Button(new Rect(r.x+212,r.y+91,182,42),"Ürün sat",true,marketSelling))MarketTab(true);
            Label(new Rect(r.x+408,r.y+94,390,39),"NPC: %20 komisyon • Köy içi ticaret: %0",smallStyle);
            int[] options=marketSelling?Enumerable.Range(0,Names.Length).Where(NpcBuys).ToArray():Enumerable.Range(0,Names.Length).Where(SupplyAllowed).ToArray();
            if(options.Length==0)
            {
                Box(new Rect(r.x+22,r.y+145,r.width-44,210),cardStyle);
                Label(new Rect(r.x+38,r.y+157,740,55),"Arıcılık için yem veya gübre gerekmez.",labelStyle);
                Icon(new Rect(r.x+42,r.y+220,70,70),11);
                Label(new Rect(r.x+126,r.y+215,460,62),"Çiçek bahçesi  •  90 İD\n10 m içindeki kovanlara %25 hız",labelStyle);
                if(Button(new Rect(r.x+126,r.y+280,440,48),"İnşa menüsünü aç [B]",true,true))SetPage(1);
                return;
            }
            if(!options.Contains(marketItem)){marketItem=options[0];marketQuantity=1;}
            float lx=r.x+22,ly=r.y+144;
            for(int row=0;row<options.Length;row++)
            {
                int i=options[row];float yy=ly+row*38;
                if(Button(new Rect(lx,yy,372,35),"",true,marketItem==i)){marketItem=i;marketQuantity=1;}
                ProductIcon(new Rect(lx+5,yy+3,29,29),i);
                // Selected rows have a light background; retain dark readable text.
                var textStyle=marketItem==i?selectedMarketText:smallStyle;
                Label(new Rect(lx+39,yy+1,210,33),Names[i]+" ×"+data.inventory[i],textStyle);
                Label(new Rect(lx+248,yy+1,119,33),(marketSelling?NpcSellBase(i):SupplyPrice(i))+" İD baz",textStyle);
            }
            int index=marketItem;int max=TradeMax(index);int unit=marketSelling?NpcSellBase(index):SupplyPrice(index);
            marketQuantity=max==0?0:Mathf.Clamp(marketQuantity,1,max);
            float x=r.x+408,y=r.y+144;
            Box(new Rect(x,y,390,375),cardStyle);
            ProductIcon(new Rect(x+18,y+15,76,76),index);
            Label(new Rect(x+108,y+12,260,40),Names[index],labelStyle);
            Label(new Rect(x+108,y+51,260,31),"Baz birim: "+unit+" İD",smallStyle);
            Label(new Rect(x+18,y+96,354,29),"Envanter: "+data.inventory[index]+" | Maks: "+max+(marketSelling?"":" | Günlük kalan: "+DailySupplyLeft(index)),smallStyle);
            Label(new Rect(x+18,y+129,354,25),"Adet seç",labelStyle);
            if(Button(new Rect(x+18,y+160,52,43),"−",marketQuantity>1))marketQuantity--;
            Box(new Rect(x+76,y+160,238,43),panelStyle);
            Label(new Rect(x+76,y+160,238,43),marketQuantity.ToString(),centerStyle);
            if(Button(new Rect(x+320,y+160,52,43),"+",marketQuantity<max))marketQuantity++;
            int[] steps={1,5,10};
            for(int j=0;j<steps.Length;j++){int amount=steps[j];if(Button(new Rect(x+18+j*89,y+211,83,38),amount.ToString(),max>=amount))marketQuantity=amount;}
            if(Button(new Rect(x+285,y+211,87,38),"Maks.",max>0))marketQuantity=max;
            long gross=(long)unit*marketQuantity,fee=MerchantFee(gross),total=MerchantTotal(gross,marketSelling);
            Label(new Rect(x+18,y+251,354,25),"Brüt "+gross.ToString("N0")+" | %20 komisyon: "+fee.ToString("N0"),smallStyle);
            Label(new Rect(x+18,y+276,354,32),(marketSelling?"Net alacağın: ":"Toplam ödeme: ")+total.ToString("N0")+" İD",numberStyle);
            if(Button(new Rect(x+18,y+310,354,48),marketSelling?"Satışı onayla":"Satın almayı onayla",marketQuantity>0&&marketQuantity<=max&&NearMerchant(),true))
            {
                if(marketSelling)Sell(index,marketQuantity);else Supply(index,marketQuantity);
                marketQuantity=1;
            }
        }
        void DrawPanel()
        {
            Dim();var r=Modal(820,570);Box(r,panelStyle);
            string[] titles={"","İnşa ve üretim","Tüccar pazarı","Kişisel envanter","Köy yönetimi","Çiftlik profili","Köy kasası","Ortak depo","Oyuncu pazarı · yerel test","Köy projeleri","Üretim atölyesi","Günlük siparişler","Tüketilebilir ürünler"};Label(new Rect(r.x+24,r.y+12,r.width-100,48),titles[page],headerStyle);
            if(Button(new Rect(r.xMax-62,r.y+18,43,38),"X")){SetPage(0);return;}
            Label(new Rect(r.x+24,r.y+63,r.width-48,25),"İD "+data.money+"  •  "+ProfessionName+"  •  Seviye "+Level,smallStyle);
            if(page==1)DrawBuildCatalog(r);
            else if(page==2){DrawMerchant(r);}
            else if(page==3)DrawInventory(r);
            else if(page==10)DrawWorkshop(r);
            else if(page==11)DrawDaily(r);
            else if(page==12)DrawConsumables(r);
            else if(page==4){DrawVillageMenu(r);}
            else if(page==6){DrawVault(r);}
            else if(page==7){DrawDepot(r);}
            else if(page==8){DrawPeerTrade(r);}
            else if(page==9){DrawProjects(r);}
            else if(page==5){Icon(new Rect(r.x+34,r.y+104,110,110),JobIcon[data.profession]);Label(new Rect(r.x+163,r.y+110,600,45),ProfessionName+" · Seviye "+Level,headerStyle);Label(new Rect(r.x+163,r.y+160,600,35),"XP "+data.xp+"  |  Üretim hızı +%"+Mathf.RoundToInt((Speed-1)*100),labelStyle);Bar(new Rect(r.x+163,r.y+201,580,12),(data.xp%50)/50f);Label(new Rect(r.x+25,r.y+250,770,50),"Kişisel yerleşimler: "+data.placed.Count+" / 80",labelStyle);if(Button(new Rect(r.x+25,r.y+375,770,45),resetConfirm?"Vazgeç":"Geliştirici: Yeni meslek testi"))resetConfirm=!resetConfirm;if(resetConfirm){Label(new Rect(r.x+25,r.y+427,770,30),"Aktif yerel V3 profil yedeklenip sıfırlanır.",smallStyle);if(Button(new Rect(r.x+25,r.y+466,770,45),"Onayla ve sıfırla"))ResetTest();}}
            Label(new Rect(r.x+22,r.yMax-33,r.width-44,25),"YEREL PROTOTİP  ·  Hızlandırılmış üretim  ·  "+message,smallStyle);
        }
        // Local-only village ledger. All changes share the existing profile JSON.
        [Serializable] public class VillageLedger
        {
            public int cash, depotLevel=1, funded, peerMoney=5000;
            public int[] projects=new int[4];
            public int xpHalf;
            public int[] personal=new int[10], shared=new int[10];
            public int[] peerStock=new int[]{20,20,20,20,20,20,20,20,20,20};
            public List<string> history=new List<string>();
        }
        static readonly int[] DepotCapacity={500,1000,2000,3500,5000,10000,20000,40000};
        static readonly int[] DepotCost={500,2000,5000,10000,25000,50000,100000};
        VillageLedger V=>data.village;
        bool InVillage=>SceneManager.GetActiveScene().name=="VillagePlay"&&PlayerPrefs.GetInt(VillageKey,0)==1;
        Transform vaultAnchor,depotAnchor;
        int ledgerItem, ledgerQty=1, depotTab;
        bool peerSelling, peerOutside=true, leaveConfirm;
        const int LedgerLimit=1000000000;
        void EnsureVillageLedger()
        {
            if(data.village==null)data.village=new VillageLedger();
            V.cash=Mathf.Clamp(V.cash,0,LedgerLimit); V.depotLevel=Mathf.Clamp(V.depotLevel,1,DepotCapacity.Length);
            V.funded=V.depotLevel<DepotCapacity.Length?Mathf.Clamp(V.funded,0,DepotCost[V.depotLevel-1]-1):0;
            V.peerMoney=Mathf.Clamp(V.peerMoney,0,LedgerLimit);
            V.personal=Expand(V.personal);V.shared=Expand(V.shared);V.peerStock=Expand(V.peerStock);
            for(int i=0;i<Names.Length;i++){V.personal[i]=Mathf.Clamp(V.personal[i],0,40000);V.shared[i]=Mathf.Clamp(V.shared[i],0,40000);V.peerStock[i]=Mathf.Clamp(V.peerStock[i],0,LedgerLimit);}
            if(V.projects==null||V.projects.Length!=ProjectCost.Length)V.projects=new int[ProjectCost.Length];
            for(int i=0;i<ProjectCost.Length;i++)V.projects[i]=Mathf.Clamp(V.projects[i],0,ProjectCost[i]);
            V.xpHalf=Mathf.Clamp(V.xpHalf,0,1);
            if(V.history==null)V.history=new List<string>();if(V.history.Count>40)V.history.RemoveRange(40,V.history.Count-40);
        }
        void FindVillageBuildings()
        {
            if(!InVillage)return;
            var a=GameObject.Find("Village Treasury - future interaction");if(a)vaultAnchor=a.transform;
            var b=GameObject.Find("Shared Depot - future interaction");if(b)depotAnchor=b.transform;
            var board=GameObject.Find("Village project board - future interaction");if(board)projectAnchor=board.transform;
            var center=GameObject.Find("Shared Village - Visual Prototype");if(center)projectCenter=center.transform;
            if(!vaultAnchor||!depotAnchor||!projectAnchor||!projectCenter)Debug.LogWarning("IdealFarm village building anchor missing.");
            RefreshProjects();
        }
        bool NearVillage(Transform t)=>InVillage&&t&&Distance(t.position)<=(t==depotAnchor?5f:Reach);
        int UsedDepot=>V.personal.Sum()+V.shared.Sum();
        int FreeDepot=>Mathf.Max(0,DepotCapacity[V.depotLevel-1]-UsedDepot);
        void RecordVillage(string text)
        {
            V.history.Insert(0,DateTime.Now.ToString("HH:mm")+" · Sen · "+text);
            if(V.history.Count>40)V.history.RemoveAt(40);
            message=text;Persist();
        }
        bool ReturnPrivateStock()
        {
            for(int i=0;i<Names.Length;i++)if((long)data.inventory[i]+V.personal[i]>int.MaxValue)return false;
            int count=V.personal.Sum();for(int i=0;i<Names.Length;i++){data.inventory[i]+=V.personal[i];V.personal[i]=0;}
            if(count>0)RecordVillage("Kişisel depo iadesi: "+count+" ürün");return true;
        }
        void OpenVillagePage(int p){depotProductPage=0;ledgerItem=0;ledgerQty=1;depotTab=0;peerSelling=false;peerOutside=!InVillage;SetPage(p);}
        void VillageBadge(Camera cam,Transform t,string name,float height)
        {
            if(!t)return;var q=cam.WorldToScreenPoint(t.position+Vector3.up*height);float x=q.x/UiScale,y=(Screen.height-q.y)/UiScale;
            if(q.z>0&&x>70&&x<UiW-70&&y>76&&y<UiH-90){Box(new Rect(x-68,y-14,136,28),panelStyle);Label(new Rect(x-68,y-14,136,28),name,centerStyle);}
        }
        void DrawVillageMenu(Rect r)
        {
            float x=r.x+25,y=r.y+104;
            Label(new Rect(x,y,770,45),InVillage?"Ortak köy · Yerel deneme":"Kişisel çiftliğin",headerStyle);
            if(InVillage){Label(new Rect(x,y+53,770,44),"Kasa: "+V.cash+" İD    |    Depo: "+UsedDepot+" / "+DepotCapacity[V.depotLevel-1],numberStyle);Label(new Rect(x,y+105,770,48),"Kasa ve depoyu açmak için köy meydanındaki binaya yaklaş ve E'ye bas.",labelStyle);}
            else Label(new Rect(x,y+53,770,80),"Köy kurduğunda kişisel çiftliğin seninle taşınır. Bu sürümde tek yerel deneme köyü var.",labelStyle);
            if(Button(new Rect(x,y+165,770,50),"Oyuncu pazarı · Alım ve satış ilanları")) {OpenVillagePage(8);return;}
            if(Button(new Rect(x,y+227,770,50),InVillage?(leaveConfirm?"Ayrılmayı onayla":"Köyden ayrıl"):"Köy kur · Yerel önizleme",true,true))
            {if(InVillage&&!leaveConfirm)leaveConfirm=true;else{leaveConfirm=false;RequestVillage(!InVillage);}}
            Label(new Rect(x,y+287,770,74),InVillage?"Ayrılırken kişisel depodaki ürünlerin iade edilir. Ortak bağışlar ve kasa köyde kalır.":(Now<data.villageJoinAfter?"Yeni köy için kalan: "+Math.Ceiling((data.villageJoinAfter-Now)/3600.0)+" saat. Yerel test; sunucu doğrulaması yok.":"Davet ve gerçek üyeler sunucu aşamasında. Ayrılınca 96 saat beklenir (yerel test)."),smallStyle);
            if(leaveConfirm&&Button(new Rect(x,y+365,240,38),"Ayrılmaktan vazgeç"))leaveConfirm=false;
            if(Button(new Rect(x+270,y+365,500,38),"Günlük sipariş panosu"))SetPage(11);
            if(InVillage)Label(new Rect(x,y+409,770,26),"Köy projeleri: "+CompletedProjects+"/4 · "+ProjectSummary(),smallStyle);
        }
        // Shared quantity widget for integer amounts; all operations recheck limits.
        void Amount(Rect r,int max,int[] steps)
        {
            ledgerQty=max<=0?0:Mathf.Clamp(ledgerQty,1,max);
            if(Button(new Rect(r.x,r.y,52,40),"−",ledgerQty>1))ledgerQty--;
            Box(new Rect(r.x+58,r.y,r.width-116,40),panelStyle);Label(new Rect(r.x+58,r.y,r.width-116,40),ledgerQty.ToString("N0"),centerStyle);
            if(Button(new Rect(r.xMax-52,r.y,52,40),"+",ledgerQty<max))ledgerQty++;
            float w=(r.width-18)/4;for(int j=0;j<3;j++){int n=steps[j];if(Button(new Rect(r.x+j*(w+6),r.y+46,w,34),n.ToString(),max>=n))ledgerQty=n;}
            if(Button(new Rect(r.x+3*(w+6),r.y+46,w,34),"Maks.",max>0))ledgerQty=max;
        }
        void VaultMove(bool deposit,int n)
        {
            if(page!=6||!NearVillage(vaultAnchor)||n<=0)return;
            if(deposit){if(n>data.money||n>LedgerLimit-V.cash)return;data.money-=n;V.cash+=n;}
            else{if(n>V.cash||n>int.MaxValue-data.money)return;V.cash-=n;data.money+=n;}
            RecordVillage((deposit?"Kasaya yatırıldı: ":"Kasadan çekildi: ")+n+" İD");
        }
        void DrawVault(Rect r)
        {
            float x=r.x+25,y=r.y+104;
            Icon(new Rect(x,y,74,74),10);Label(new Rect(x+88,y,650,35),V.cash.ToString("N0")+" İD · Ortak bakiye",headerStyle);
            Label(new Rect(x+88,y+37,650,28),"Kişisel bakiye: "+data.money.ToString("N0")+" İD",smallStyle);
            int depositMax=Mathf.Min(data.money,LedgerLimit-V.cash),withdrawMax=Mathf.Min(V.cash,int.MaxValue-data.money);
            Amount(new Rect(x,y+89,770,80),Mathf.Max(depositMax,withdrawMax),new[]{100,500,1000});
            if(Button(new Rect(x,y+180,378,49),"Para yatır",ledgerQty>0&&ledgerQty<=depositMax,true))VaultMove(true,ledgerQty);
            if(Button(new Rect(x+392,y+180,378,49),"Para çek",ledgerQty>0&&ledgerQty<=withdrawMax))VaultMove(false,ledgerQty);
            Label(new Rect(x,y+241,770,28),"Köy işlem geçmişi · Son 5",labelStyle);
            for(int i=0;i<Mathf.Min(5,V.history.Count);i++)Label(new Rect(x,y+270+i*29,770,28),V.history[i],smallStyle);
            Label(new Rect(x,y+418,770,24),"Serbest kasa · Yalnızca yerel test, gerçek ortak bakiye değil.",smallStyle);
        }
        void DepotMove(int action,int i,int n)
        {
            if(page!=7||!NearVillage(depotAnchor)||i<0||i>=Names.Length||n<=0)return;
            bool put=action<2;int[] target=action==0||action==2?V.personal:V.shared;
            if(put){if(n>FreeDepot||n>data.inventory[i])return;data.inventory[i]-=n;target[i]+=n;}
            else{if(n>target[i]||n>int.MaxValue-data.inventory[i])return;target[i]-=n;data.inventory[i]+=n;}
            RecordVillage(Names[i]+" ×"+n+" · "+new[]{"kişisel depoya kondu","köye bağışlandı","kişisel depodan alındı","ortak depodan alındı"}[action]);
        }
        void FundDepot(bool fromVault,int n)
        {
            if(page!=7||!NearVillage(depotAnchor)||V.depotLevel>=DepotCapacity.Length||n<=0)return;
            int remaining=DepotCost[V.depotLevel-1]-V.funded;
            if(n>remaining||n>(fromVault?V.cash:data.money))return;
            if(fromVault)V.cash-=n;else data.money-=n;V.funded+=n;
            if(V.funded==DepotCost[V.depotLevel-1]){V.depotLevel++;V.funded=0;RecordVillage("Depo seviye "+V.depotLevel+" · katkı "+n+" İD");}
            else RecordVillage("Depo katkısı: "+n+" İD"+(fromVault?" (kasa)":" (kişisel)"));
        }
        void DrawDepot(Rect r)
        {
            float x=r.x+22,y=r.y+101;
            Label(new Rect(x,y,770,29),"Seviye "+V.depotLevel+"   ·   "+UsedDepot+" / "+DepotCapacity[V.depotLevel-1]+" ürün",numberStyle);
            Bar(new Rect(x,y+32,770,9),(float)UsedDepot/DepotCapacity[V.depotLevel-1]);
            if(Button(new Rect(x,y+52,250,37),"Kişisel saklama",true,depotTab==0)){depotTab=0;ledgerQty=1;}
            if(Button(new Rect(x+258,y+52,250,37),"Ortak ürünler",true,depotTab==1)){depotTab=1;ledgerQty=1;}
            if(Button(new Rect(x+516,y+52,254,37),"Depoyu geliştir",true,depotTab==2)){depotTab=2;ledgerQty=1;}
            if(depotTab==2)
            {
                if(V.depotLevel>=DepotCapacity.Length){Label(new Rect(x,y+120,770,50),"Depo en yüksek seviyede.",labelStyle);return;}
                int cost=DepotCost[V.depotLevel-1],left=cost-V.funded;
                Label(new Rect(x,y+105,770,48),"Yeni kapasite: "+DepotCapacity[V.depotLevel]+"   |   Katkı: "+V.funded+" / "+cost+" İD",labelStyle);
                Bar(new Rect(x,y+156,770,12),(float)V.funded/cost);
                int own=Mathf.Min(left,data.money),cash=Mathf.Min(left,V.cash);
                Amount(new Rect(x,y+188,770,80),Mathf.Max(own,cash),new[]{100,500,1000});
                if(Button(new Rect(x,y+286,378,50),"Kişisel katkı",ledgerQty>0&&ledgerQty<=own,true))FundDepot(false,ledgerQty);
                if(Button(new Rect(x+392,y+286,378,50),"Kasadan katkı",ledgerQty>0&&ledgerQty<=cash))FundDepot(true,ledgerQty);
                Label(new Rect(x,y+349,770,53),"Parça parça katkı yapılabilir. Hedef dolduğunda kapasite otomatik artar.",smallStyle);return;
            }
            int[] stock=depotTab==0?V.personal:V.shared;
            for(int j=0;j<10;j++){int i=depotProductPage*10+j;if(i>=Names.Length)break;float xx=x+(j%5)*155,yy=y+102+(j/5)*75;if(Button(new Rect(xx,yy,150,70),"",true,ledgerItem==i)){ledgerItem=i;ledgerQty=1;}ProductIcon(new Rect(xx+5,yy+8,34,34),i);var st=ledgerItem==i?selectedMarketText:smallStyle;Label(new Rect(xx+42,yy+4,105,30),Names[i],st);Label(new Rect(xx+8,yy+38,140,28),"Depo "+stock[i]+" | Sen "+data.inventory[i],st);}
            if(Button(new Rect(x+510,y+236,260,23),"Ürün sayfası "+(depotProductPage+1)+" / 2")){depotProductPage=1-depotProductPage;ledgerItem=depotProductPage*10;ledgerQty=1;}
            int putMax=Mathf.Min(FreeDepot,data.inventory[ledgerItem]),takeMax=Mathf.Min(stock[ledgerItem],int.MaxValue-data.inventory[ledgerItem]);
            Amount(new Rect(x,y+257,770,80),Mathf.Max(putMax,takeMax),new[]{1,5,10});
            if(Button(new Rect(x,y+350,378,43),depotTab==0?"Depoya koy":"Köye bağışla",ledgerQty>0&&ledgerQty<=putMax,true))DepotMove(depotTab,ledgerItem,ledgerQty);
            if(Button(new Rect(x+392,y+350,378,43),"Depodan al",ledgerQty>0&&ledgerQty<=takeMax))DepotMove(depotTab+2,ledgerItem,ledgerQty);
            Label(new Rect(x,y+398,770,29),depotTab==0?"Kişisel ürünler ayrılırken geri döner.":"Bağışlanan ürünler ortak olur ve ayrılırken iade edilmez.",smallStyle);
        }
        // Living economy: same local profile; no network authority.
        const int Wax=10,PremiumFeed=11,PremiumFert=12,Flour=13,Jam=14,Bread=15,Cheese=16,Butter=17,Candle=18,QualityHoney=19;
        bool HasFeed=>data.inventory[Feed]>0||data.inventory[PremiumFeed]>0;
        bool HasFert=>data.inventory[Fert]>0||data.inventory[PremiumFert]>0;
        int[] Expand(int[] old){var a=new int[Names.Length];if(old!=null)Array.Copy(old,a,Math.Min(old.Length,a.Length));for(int i=0;i<a.Length;i++)a[i]=Mathf.Max(0,a[i]);return a;}
        bool NpcBuys(int i)=>(i>=0&&i<=7)||i==Wax;
        int NpcSellBase(int i)=>i==7?13:i==Wax?7:Sale[i];
        void RefreshDay(){long day=Now/86400;if(data.day<day){data.day=day;data.feedBought=0;data.fertBought=0;data.dailyMask=0;}}
        int DailySupplyLeft(int i)=>i==Feed?Mathf.Max(0,30-data.feedBought):i==Fert?Mathf.Max(0,20-data.fertBought):0;
        int depotProductPage,buildPage,inventoryPage,recipeIndex=-1;
        string craftQty="1",craftPrice="";
        static int Number(string text,int max){return int.TryParse(text,out int n)&&n>0&&n<=max?n:0;}
        void ProductIcon(Rect r,int i){if(i<10)Icon(r,i);else{int[] map={7,8,9,3,0,3,6,6,7,7};Icon(r,map[i-10]);}}
        void AddWorkshops()
        {
            var list=items.ToList();var root=new GameObject("Workshop templates (inactive)");root.SetActive(false);root.transform.SetParent(transform,false);
            string[] colors={"C8B184","B98664","C18A79","DFD1AD","9FB17C","A68D6E","E5BE63","B88A55"};
            for(int i=0;i<colors.Length;i++){
                var g=new GameObject(ItemLabels[i+9]);g.transform.SetParent(root.transform,false);
                ProjectPart(g.transform,PrimitiveType.Cube,"Foundation",new Vector3(0,.12f,0),new Vector3(4.2f,.24f,4.2f),"AB9574");
                ProjectPart(g.transform,PrimitiveType.Cube,"Workshop walls",new Vector3(0,1.35f,0),new Vector3(3.3f,2.5f,3.3f),colors[i],true);
                var roof=ProjectPart(g.transform,PrimitiveType.Cube,"Roof",new Vector3(0,2.85f,0),new Vector3(3.9f,.55f,3.9f),"7C5141");
                ProjectPart(g.transform,PrimitiveType.Cube,"Door",new Vector3(0,.85f,-1.68f),new Vector3(.8f,1.5f,.1f),"69513C");
                ProjectPart(g.transform,PrimitiveType.Cube,"Window",new Vector3(1,1.65f,-1.69f),new Vector3(.7f,.7f,.12f),"A5D4D4");
                if(i==0){var sail=ProjectPart(g.transform,PrimitiveType.Cube,"Mill sail",new Vector3(0,3.15f,-2.05f),new Vector3(4.2f,.22f,.18f),"E4CFA5");sail.transform.localRotation=Quaternion.Euler(0,0,45);var sail2=ProjectPart(g.transform,PrimitiveType.Cube,"Mill sail",new Vector3(0,3.15f,-2.05f),new Vector3(4.2f,.22f,.18f),"E4CFA5");sail2.transform.localRotation=Quaternion.Euler(0,0,-45);}
                else ProjectPart(g.transform,PrimitiveType.Cube,"Chimney",new Vector3(.95f,3.25f,.65f),new Vector3(.5f,1.1f,.5f),"9A775F");
                list.Add(new Item{name=ItemLabels[i+9],product="",price=new[]{250,300,250,300,220,220,250,220}[i],seconds=1,prefab=g});
            }
            items=list.ToArray();
        }
        void DrawBuildCatalog(Rect r)
        {
            var choices=Enumerable.Range(0,items.Length).Where(CanBuild).ToArray();int pages=Mathf.Max(1,(choices.Length+3)/4);buildPage=Mathf.Clamp(buildPage,0,pages-1);
            for(int j=0;j<4&&buildPage*4+j<choices.Length;j++){
                int i=choices[buildPage*4+j];float y=r.y+96+j*91;Rect c=new Rect(r.x+22,y,r.width-44,80);Box(c,cardStyle);Icon(new Rect(c.x+9,y+6,65,65),i>=9?10:i==8?11:i);
                Label(new Rect(c.x+88,y+4,400,32),ItemLabels[i],labelStyle);Label(new Rect(c.x+88,y+36,400,30),i>=9?"Üretim tesisi · Yaklaş ve E'ye bas":i==8?"10 m içindeki kovanlara +%25 hız":"Üretim: "+items[i].seconds+" sn (test)",smallStyle);
                if(Button(new Rect(c.xMax-165,y+17,150,46),items[i].price+" İD · Seç",data.money>=items[i].price,true)){SelectBuild(i);return;}
            }
            
            if(Button(new Rect(r.x+22,r.y+475,180,40),"Önceki",buildPage>0))buildPage--;Label(new Rect(r.x+230,r.y+475,360,40),"Sayfa "+(buildPage+1)+" / "+pages+" · Çoklu yerleştirme",centerStyle);if(Button(new Rect(r.x+618,r.y+475,180,40),"Sonraki",buildPage+1<pages))buildPage++;
        }
        void DrawInventory(Rect r)
        {
            for(int j=0;j<10;j++){int i=inventoryPage*10+j;if(i>=Names.Length)break;float x=r.x+22+(j%5)*156,y=r.y+105+(j/5)*145;Box(new Rect(x,y,145,132),cardStyle);ProductIcon(new Rect(x+39,y+8,67,67),i);Label(new Rect(x+5,y+76,135,25),Names[i],centerStyle);Label(new Rect(x+5,y+101,135,25),"× "+data.inventory[i],centerStyle);}
            if(Button(new Rect(r.x+22,r.y+408,245,40),"Ürün sayfası "+(inventoryPage+1)+" / 2"))inventoryPage=1-inventoryPage;
            if(Button(new Rect(r.x+275,r.y+408,250,40),"Gıda ve mum kullan"))SetPage(12);
            if(Button(new Rect(r.x+533,r.y+408,265,40),"Oyuncu pazarı"))OpenVillagePage(8);
            Label(new Rect(r.x+22,r.y+470,776,45),"Kaliteli yem/gübre otomatik önceliklidir. İşlenmiş ürünler NPC'de satılmaz. Atölyelere E ile eriş.",smallStyle);
        }
        void DrawConsumables(Rect r)
        {
            int[] ids={Jam,Bread,Cheese,Butter,Candle};string[] effects={"Bitki ve kovan üretimine +%10 / 30 dk","Hasat XP +%10 / 30 dk","Tok hayvan üretimine +%10 / 30 dk","Yeni atölye işlemleri %10 daha kısa / 30 dk","Hasat başına +1 XP / 30 dk"};
            long[] until={data.jamUntil,data.foodUntil,data.cheeseUntil,data.butterUntil,data.candleUntil};
            for(int j=0;j<ids.Length;j++){int i=ids[j];float x=r.x+22,y=r.y+100+j*78;Box(new Rect(x,y,770,72),cardStyle);ProductIcon(new Rect(x+8,y+8,52,52),i);Label(new Rect(x+70,y+2,490,34),Names[i]+" ×"+data.inventory[i]+" · "+Math.Max(0,until[j]-Now)+" sn kaldı",labelStyle);Label(new Rect(x+70,y+36,490,32),effects[j],smallStyle);if(Button(new Rect(x+575,y+14,180,42),"Kullan",data.inventory[i]>0&&until[j]<=Now,true)){Tick();data.inventory[i]--;long end=Now+1800;switch(i){case Jam:data.jamUntil=end;break;case Bread:data.foodUntil=end;break;case Cheese:data.cheeseUntil=end;break;case Butter:data.butterUntil=end;break;case Candle:data.candleUntil=end;break;}Persist();message=Names[i]+" etkisi etkin.";}}
        }
        sealed class Recipe
        {
            public int facility,output,count,seconds;public int[] inputs,amounts;
            public Recipe(int f,int o,int n,int sec,int[] ids,int[] qty){facility=f;output=o;count=n;seconds=sec;inputs=ids;amounts=qty;}
        }
        static readonly Recipe[] Recipes={
            new Recipe(9,Flour,3,12,new[]{3},new[]{3}),
            new Recipe(10,Bread,1,20,new[]{Flour,5,7},new[]{2,1,1}),
            new Recipe(11,Jam,1,18,new[]{0,7},new[]{4,1}),
            new Recipe(11,Jam,1,18,new[]{1,7},new[]{4,1}),
            new Recipe(11,Jam,1,18,new[]{2,7},new[]{4,1}),
            new Recipe(12,Cheese,1,18,new[]{6},new[]{2}),
            new Recipe(12,Butter,1,18,new[]{6},new[]{2}),
            new Recipe(13,Feed,6,12,new[]{3,4},new[]{1,1}),
            new Recipe(13,PremiumFeed,4,20,new[]{Feed,7},new[]{4,1}),
            new Recipe(14,PremiumFert,2,18,new[]{Fert,4},new[]{2,1}),
            new Recipe(11,Candle,1,15,new[]{Wax},new[]{2}), // preserve existing queue index
            new Recipe(15,QualityHoney,1,20,new[]{7},new[]{2}),
            new Recipe(16,Candle,1,15,new[]{Wax},new[]{2}),
            new Recipe(13,PremiumFeed,6,20,new[]{Feed,QualityHoney},new[]{4,1})};
        int RecipeMax(Recipe r){int n=20;for(int i=0;i<r.inputs.Length;i++)n=Mathf.Min(n,data.inventory[r.inputs[i]]/r.amounts[i]);return n;}
        long RefCost(Recipe r)=>r.inputs.Select((id,i)=>(long)Sale[id]*r.amounts[i]).Sum();
        string RecipeText(Recipe r)=>string.Join(" + ",r.inputs.Select((id,i)=>r.amounts[i]+" "+Names[id]))+" → "+r.count+" "+Names[r.output];
        void StartCraft(int index,int n)
        {
            if(page!=10||selected==null||!InReach(selected)||selected.craftCount!=0||index<0||index>=Recipes.Length)return;var r=Recipes[index];if(r.facility!=selected.type||n<=0||n>RecipeMax(r))return;
            for(int i=0;i<r.inputs.Length;i++)data.inventory[r.inputs[i]]-=r.amounts[i]*n;
            selected.craftRecipe=index;selected.craftCount=n;selected.craftReady=Now+(long)Math.Ceiling(r.seconds*n*(data.butterUntil>Now?.90:1.0));Persist();message="Üretim başladı.";
        }
        void CollectCraft(){if(selected==null||!(page==0?InHarvestReach(selected):InReach(selected))||selected.craftCount<=0||selected.craftReady>Now||selected.craftRecipe<0||selected.craftRecipe>=Recipes.Length)return;var r=Recipes[selected.craftRecipe];long n=(long)r.count*selected.craftCount;if(n>int.MaxValue-data.inventory[r.output]){message="Envanter dolu.";return;}data.inventory[r.output]+=(int)n;selected.craftCount=0;selected.craftRecipe=-1;selected.craftReady=0;Persist();message="+"+n+" "+Names[r.output];}
        void DrawWorkshop(Rect box)
        {
            if(selected==null||!InReach(selected))return;float x=box.x+22,y=box.y+100;Label(new Rect(x,y,770,35),ItemLabels[selected.type],numberStyle);
            if(selected.craftCount>0){long left=Math.Max(0,selected.craftReady-Now);Label(new Rect(x,y+55,770,50),"Üretim devam ediyor · "+left+" sn",labelStyle);if(Button(new Rect(x,y+120,770,48),"Ürünleri topla",left==0,true))CollectCraft();return;}
            var rs=Enumerable.Range(0,Recipes.Length).Where(i=>Recipes[i].facility==selected.type).ToArray();if(!rs.Contains(recipeIndex)){recipeIndex=rs[0];craftPrice="";}
            for(int j=0;j<rs.Length;j++){int i=rs[j];if(Button(new Rect(x,y+42+j*42,770,39),RecipeText(Recipes[i]),true,i==recipeIndex)){recipeIndex=i;craftQty="1";craftPrice="";}}
            var r=Recipes[recipeIndex];int n=Number(craftQty,20);long cost=RefCost(r);if(string.IsNullOrEmpty(craftPrice))craftPrice=Sale[r.output].ToString();int unit=Number(craftPrice,MaxOrderPrice);long gross=(long)unit*r.count;
            Label(new Rect(x,y+220,595,28),"Referans malzeme maliyeti: "+cost+" İD / parti · Satış fiyatı/adet",smallStyle);craftPrice=GUI.TextField(new Rect(x+610,y+220,160,28),craftPrice,6);
            Label(new Rect(x,y+251,770,42),"Tahmini kâr: köy "+(gross-cost)+" İD | dış pazar "+(gross-MerchantFee(gross)-cost)+" İD / parti. Referans maliyet; tesis bedeli hariç.",smallStyle);
            Label(new Rect(x,y+300,390,35),"Parti adedi (1–20) · Malzemeyle en fazla "+RecipeMax(r),smallStyle);craftQty=GUI.TextField(new Rect(x+410,y+300,180,35),craftQty,2);
            if(Button(new Rect(x,y+348,770,48),"Üretimi başlat · "+(n*r.seconds)+" sn",n>0&&n<=RecipeMax(r),true))StartCraft(recipeIndex,n);
        }
        [Serializable] public class MarketOrder{public int product,remaining,price;public bool buy,village;}
        static readonly string[] MarketUse={"Reçel atölyesi · Meyveci","Reçel atölyesi · Meyveci","Reçel atölyesi · Meyveci","Değirmen ve yem atölyesi · Tarımcı","Yem ve gübre tesisleri · Tarımcı/Hayvancı","Fırın · Tarımcı","Mandıra · Hayvancı","Reçel, fırın ve kaliteli yem · Meyveci/Tarımcı","Hayvan besleme ve kaliteli yem · Hayvancı/Tarımcı","Bitkiler ve kaliteli gübre · Meyveci/Tarımcı/Hayvancı","Mum üretimi · Arıcı/Meyveci","Hayvan besleme · Hayvancı","Bitki gübreleme · Meyveci/Tarımcı","Fırın · Tarımcı","Bitki/kovan bonusu · Meyveci/Tarımcı/Arıcı","XP bonusu · Tüm meslekler","Hayvan üretim bonusu · Hayvancı","Atölye hız bonusu · Tüm atölyeler","XP bonusu · Tüm meslekler","Yem atölyesi: 4 yem + 1 kaliteli bal → 6 kaliteli yem"};
        int marketTab,marketProduct,orderPage;bool listingBuy,listingVillage;string listingQty="1",listingPrice="35";
        const int MaxOrderQty=10000,MaxOrderPrice=100000;
        long OrderGross(MarketOrder o,int n)=>(long)o.price*n;
        long OrderFee(MarketOrder o,int n)=>o.village?0:MerchantFee(OrderGross(o,n));
        void NewOrder(int n,int price)
        {
            if(n<=0||n>MaxOrderQty||price<=0||price>MaxOrderPrice||data.orders.Count>=40||(listingVillage&&!InVillage))return;
            long gross=(long)n*price;if(listingBuy){if(gross>data.money)return;data.money-=(int)gross;}else{if(n>data.inventory[marketProduct])return;data.inventory[marketProduct]-=n;}
            data.orders.Add(new MarketOrder{product=marketProduct,remaining=n,price=price,buy=listingBuy,village=listingVillage});Persist();message="İlan açıldı. "+(listingBuy?"İD":"Ürün")+" rezerve edildi.";marketTab=1;orderPage=0;
        }
        bool CanCancel(MarketOrder o)=>o.buy?OrderGross(o,o.remaining)<=int.MaxValue-data.money:o.remaining<=int.MaxValue-data.inventory[o.product];
        void CancelOrder(MarketOrder o){if(!CanCancel(o))return;if(o.buy)data.money+=(int)OrderGross(o,o.remaining);else data.inventory[o.product]+=o.remaining;data.orders.Remove(o);Persist();message="İlan iptal edildi, rezerv iade edildi.";}
        bool CanCancelVillageOrders(){long cash=data.money;var stock=data.inventory.Select(v=>(long)v).ToArray();for(int i=0;i<stock.Length;i++)stock[i]+=V.personal[i];foreach(var o in data.orders.Where(o=>o.village)){if(o.buy)cash+=OrderGross(o,o.remaining);else stock[o.product]+=o.remaining;}return cash<=int.MaxValue&&stock.All(v=>v<=int.MaxValue);}
        void CancelVillageOrders(){foreach(var o in data.orders.Where(o=>o.village).ToArray())CancelOrder(o);}
        // Test partner fills only within its actual wallet and stock; no automatic fictional remote buyers.
        int FillMax(MarketOrder o)
        {
            if(o.village&&!InVillage)return 0;int n=o.remaining;
            if(o.buy)return Mathf.Min(n,Mathf.Min(V.peerStock[o.product],Mathf.Min(int.MaxValue-data.inventory[o.product],(LedgerLimit-V.peerMoney)/o.price)));
            return Mathf.Min(n,Mathf.Min(V.peerMoney/o.price,Mathf.Min(LedgerLimit-V.peerStock[o.product],(int.MaxValue-data.money)/o.price)));
        }
        void FillOrder(MarketOrder o,int n)
        {
            if(n<=0||n>FillMax(o)||!data.orders.Contains(o))return;int gross=(int)OrderGross(o,n),net=gross-(int)OrderFee(o,n);
            if(o.buy){V.peerStock[o.product]-=n;data.inventory[o.product]+=n;V.peerMoney+=net;}else{V.peerMoney-=gross;V.peerStock[o.product]+=n;data.money+=net;}
            o.remaining-=n;if(o.remaining==0)data.orders.Remove(o);RecordVillage("Test ilanı gerçekleşti: "+n+" "+Names[o.product]+" · komisyon "+(gross-net));
        }
        void DrawPeerTrade(Rect r)
        {
            float x=r.x+22,y=r.y+100;
            if(Button(new Rect(x,y,375,38),"İlan oluştur",true,marketTab==0))marketTab=0;
            if(Button(new Rect(x+390,y,380,38),"İlanlarım / test işlemleri",true,marketTab==1))marketTab=1;
            if(marketTab==0){
                if(Button(new Rect(x,y+46,375,38),"Satış ilanı",true,!listingBuy))listingBuy=false;if(Button(new Rect(x+390,y+46,380,38),"Alım ilanı",true,listingBuy))listingBuy=true;
                if(Button(new Rect(x,y+90,375,38),"Genel pazar · %20",true,!listingVillage))listingVillage=false;if(Button(new Rect(x+390,y+90,380,38),"Köy içi · %0",InVillage,listingVillage))listingVillage=true;if(!InVillage)listingVillage=false;
                if(Button(new Rect(x,y+137,65,44),"‹"))marketProduct=(marketProduct+Names.Length-1)%Names.Length;if(Button(new Rect(x+705,y+137,65,44),"›"))marketProduct=(marketProduct+1)%Names.Length;ProductIcon(new Rect(x+85,y+136,48,48),marketProduct);Label(new Rect(x+145,y+137,555,44),Names[marketProduct]+" · Envanter: "+data.inventory[marketProduct]+" · Referans: "+Sale[marketProduct],labelStyle);
                Label(new Rect(x,y+189,370,28),"Adet",smallStyle);Label(new Rect(x+390,y+189,380,28),"Birim fiyat (İD)",smallStyle);listingQty=GUI.TextField(new Rect(x,y+220,375,37),listingQty,5);listingPrice=GUI.TextField(new Rect(x+390,y+220,380,37),listingPrice,6);
                int n=Number(listingQty,MaxOrderQty),p=Number(listingPrice,MaxOrderPrice);long gross=(long)n*p,fee=listingVillage?0:MerchantFee(gross);
                Label(new Rect(x,y+268,770,56),"Brüt "+gross+" İD | Satıcı komisyonu "+fee+" | Satıcı net "+(gross-fee)+"\n"+(listingBuy?"Alıcı rezervi: "+gross+" İD":"Rezerve ürün: "+n),labelStyle);
                bool ok=n>0&&p>0&&data.orders.Count<40&&(listingBuy?gross<=data.money:n<=data.inventory[marketProduct]);if(Button(new Rect(x,y+335,770,48),"İlanı oluştur",ok,true))NewOrder(n,p);
                Label(new Rect(x,y+385,770,25),MarketUse[marketProduct],smallStyle);Label(new Rect(x,y+411,770,23),"Yerel test · Gerçek oyuncu bağlantısı ve çevrimdışı satış yok.",smallStyle);
            }else{
                int pages=Mathf.Max(1,(data.orders.Count+3)/4);orderPage=Mathf.Clamp(orderPage,0,pages-1);Label(new Rect(x,y+43,770,35),"Test ortağı: "+V.peerMoney+" İD · İlanlar: "+data.orders.Count+" / 40",smallStyle);
                var rows=data.orders.Skip(orderPage*4).Take(4).ToArray();for(int j=0;j<rows.Length;j++){var o=rows[j];float yy=y+81+j*75;Box(new Rect(x,yy,770,70),cardStyle);Label(new Rect(x+8,yy+3,420,32),(o.buy?"ALIM ":"SATIŞ ")+Names[o.product]+" ×"+o.remaining+" @ "+o.price+" İD",labelStyle);Label(new Rect(x+8,yy+34,420,30),(o.village?"Köy %0":"Genel %20")+" · Test ortağı stok "+V.peerStock[o.product],smallStyle);int max=FillMax(o);if(Button(new Rect(x+430,yy+12,100,44),"Test 1",max>0))FillOrder(o,1);if(Button(new Rect(x+535,yy+12,125,44),"Test "+max,max>0))FillOrder(o,max);if(Button(new Rect(x+665,yy+12,98,44),"İptal",CanCancel(o)&&data.orders.Contains(o)))CancelOrder(o);}
                if(Button(new Rect(x,y+385,160,36),"Önceki",orderPage>0))orderPage--;Label(new Rect(x+170,y+385,430,36),"Sayfa "+(orderPage+1)+" / "+pages,centerStyle);if(Button(new Rect(x+610,y+385,160,36),"Sonraki",orderPage+1<pages))orderPage++;
            }
        }
        static readonly int[][] DailyProducts={new[]{0,1,2},new[]{3,4},new[]{5,6},new[]{7,Wax}};
        void DrawDaily(Rect r)
        {
            RefreshDay();float x=r.x+22,y=r.y+100;Label(new Rect(x,y,770,50),"Günlük köy siparişleri · 00:00 UTC yenilenir\nNPC ticareti değil; sınırlı görev teslimatı.",labelStyle);
            var products=DailyProducts[data.profession];for(int j=0;j<products.Length;j++){int i=products[j],n=3,reward=Sale[i]*n;float yy=y+62+j*85;bool done=(data.dailyMask&(1<<j))!=0;Box(new Rect(x,yy,770,76),cardStyle);ProductIcon(new Rect(x+8,yy+10,55,55),i);Label(new Rect(x+72,yy+4,450,35),n+" "+Names[i]+" · Ödül "+reward+" İD",labelStyle);Label(new Rect(x+72,yy+39,450,28),"Envanter "+data.inventory[i]+" / "+n,smallStyle);if(Button(new Rect(x+545,yy+14,215,46),done?"Teslim edildi":"Teslim et",!done&&data.inventory[i]>=n&&data.money<=int.MaxValue-reward,true)){data.inventory[i]-=n;data.money+=reward;data.dailyMask|=1<<j;Persist();message="Sipariş tamamlandı.";}}
            Label(new Rect(x,y+335,770,52),"Her sipariş günde bir kez tamamlanabilir. Balı pazarda, düşük fiyatla NPC’ye veya bu sınırlı göreve teslim edebilirsin.",smallStyle);
        }

        // Projects are local village assets, not personal belongings.
        // Runtime models are reconstructed from the same saved village ledger.
        static readonly string[] ProjectNames={"Süs havuzu","Çiçek bahçesi","Çiftçi heykeli","Köy ağacı"};
        static readonly string[] ProjectEffects={"Tüm üretime +%3","Meyve ve bala +%5","Hasat deneyimine +%5","Tüm üretime +%5"};
        // Accelerated local test costs, not the final economy.
        static readonly int[] ProjectCost={250,150,500,1000};
        Transform projectAnchor,projectCenter,projectVisual;
        bool projectFromVault;
        bool ProjectDone(int i)=>data!=null&&V!=null&&V.projects!=null&&V.projects.Length==ProjectCost.Length&&V.projects[i]>=ProjectCost[i];
        int CompletedProjects=>Enumerable.Range(0,ProjectCost.Length).Count(ProjectDone);
        int GeneralVillageBonus=> (ProjectDone(0)?3:0)+(ProjectDone(3)?5:0);
        int FruitVillageBonus=>ProjectDone(1)?5:0;
        float VillageProductionMultiplier(int type)
        {
            if(!InVillage)return 1f;
            return 1f+(GeneralVillageBonus+((type<=2||type==7)?FruitVillageBonus:0))*.01f;
        }
        int HarvestXp()
        {
            if(!InVillage||!ProjectDone(2))return 10;
            // 5% of 10 XP is 0.5. Carry the fraction: two harvests earn 21 XP.
            V.xpHalf++;int extra=V.xpHalf/2;V.xpHalf%=2;return 10+extra;
        }
        string ProjectSummary()=>"Genel +%"+GeneralVillageBonus+" | Meyve/bal ek +%"+FruitVillageBonus+" | XP +%"+(ProjectDone(2)?5:0);
        void FundProject(int i,int amount)
        {
            if(page!=9||!NearVillage(projectAnchor)||i<0||i>=ProjectCost.Length||amount<=0)return;
            int remaining=ProjectCost[i]-V.projects[i];
            int available=projectFromVault?V.cash:data.money;
            if(amount>remaining||amount>available)return;
            Tick(); // Settle past production before a new bonus becomes active.
            if(projectFromVault)V.cash-=amount;else data.money-=amount;
            V.projects[i]+=amount;
            bool complete=ProjectDone(i);
            RecordVillage(ProjectNames[i]+": "+amount+" İD ("+(projectFromVault?"kasa":"kişisel")+")"+(complete?" · Tamamlandı":" katkı"));
            if(complete)RefreshProjects();
        }
        void DrawProjects(Rect r)
        {
            float x=r.x+24,y=r.y+98;
            Label(new Rect(x,y,770,27),"Köy projeleri "+CompletedProjects+"/4   •   "+ProjectSummary(),smallStyle);
            if(Button(new Rect(x,y+31,378,38),"Kişisel: "+data.money+" İD",true,!projectFromVault))projectFromVault=false;
            if(Button(new Rect(x+392,y+31,378,38),"Kasa: "+V.cash+" İD",true,projectFromVault))projectFromVault=true;
            int available=projectFromVault?V.cash:data.money;
            for(int i=0;i<ProjectCost.Length;i++)
            {
                float yy=y+78+i*82;
                Box(new Rect(x,yy,770,76),cardStyle);
                Icon(new Rect(x+8,yy+10,45,45),new[]{10,11,10,0}[i]);
                Label(new Rect(x+65,yy+3,415,24),ProjectNames[i]+" · "+ProjectEffects[i],labelStyle);
                Bar(new Rect(x+65,yy+31,380,8),(float)V.projects[i]/ProjectCost[i]);
                Label(new Rect(x+65,yy+43,415,25),V.projects[i]+" / "+ProjectCost[i]+" İD",smallStyle);
                int remaining=ProjectCost[i]-V.projects[i];
                if(remaining<=0){Label(new Rect(x+490,yy+8,264,57),"Tamamlandı · Bonus aktif",centerStyle);continue;}
                int partial=Mathf.Min(100,Mathf.Min(available,remaining));
                if(Button(new Rect(x+468,yy+17,137,42),partial+" İD katkı",partial>0))FundProject(i,partial);
                if(Button(new Rect(x+611,yy+17,151,42),"Tamamla "+remaining,available>=remaining,true))FundProject(i,remaining);
            }
            Label(new Rect(x,y+410,770,25),"Yerel test fiyatları · Her proje bir kez bonus verir.",smallStyle);
        }
        GameObject ProjectPart(Transform root,PrimitiveType shape,string name,Vector3 pos,Vector3 scale,string color,bool solid=false)
        {
            var g=GameObject.CreatePrimitive(shape);g.name=name;g.transform.SetParent(root,false);g.transform.localPosition=pos;g.transform.localScale=scale;
            if(!solid){var c=g.GetComponent<Collider>();if(c)c.enabled=false;}
            var renderer=g.GetComponent<Renderer>();var sample=items[0].prefab.GetComponentInChildren<Renderer>();
            if(sample&&sample.sharedMaterial)renderer.sharedMaterial=sample.sharedMaterial;
            var block=new MaterialPropertyBlock();block.SetColor("_BaseColor",Hex(color));block.SetColor("_Color",Hex(color));renderer.SetPropertyBlock(block);
            return g;
        }
        void RefreshProjects()
        {
            if(!InVillage||!projectCenter)return;
            if(projectVisual){projectVisual.gameObject.SetActive(false);Destroy(projectVisual.gameObject);}
            projectVisual=new GameObject("Completed village projects").transform;projectVisual.SetParent(projectCenter,false);
            // Upgrade the existing fountain instead of creating a second one.
            if(ProjectDone(0))
            {
                for(int j=0;j<8;j++){
                    float a=j*Mathf.PI/4f;Vector3 p=new Vector3(Mathf.Cos(a)*1.55f,.93f,Mathf.Sin(a)*1.55f);
                    ProjectPart(projectVisual,PrimitiveType.Sphere,"Water jet",p,new Vector3(.18f,.73f,.18f),"8DE5F2");
                }
                ProjectPart(projectVisual,PrimitiveType.Sphere,"Fountain ornament",new Vector3(0,2.02f,0),Vector3.one*.6f,"EAC570");
            }
            if(ProjectDone(1))
            {
                foreach(var basePos in new[]{new Vector3(-15.5f,0,5.5f),new Vector3(15.5f,0,-5.5f)}){
                    ProjectPart(projectVisual,PrimitiveType.Cube,"Flower bed",basePos+Vector3.up*.13f,new Vector3(2.8f,.25f,2f),"946C46");
                    for(int j=0;j<12;j++){
                        Vector3 p=basePos+new Vector3((j%4-1.5f)*.63f,.35f,(j/4-1)*.55f);
                        ProjectPart(projectVisual,PrimitiveType.Cylinder,"Stem",p,new Vector3(.09f,.3f,.09f),"488A46");
                        ProjectPart(projectVisual,PrimitiveType.Sphere,"Bloom",p+Vector3.up*.34f,new Vector3(.43f,.24f,.43f),new[]{"F5AAAD","F5D56C","C7A2E8"}[j%3]);
                    }
                }
            }
            if(ProjectDone(2))
            {
                Vector3 p=new Vector3(6.3f,0,-3.4f);
                ProjectPart(projectVisual,PrimitiveType.Cube,"Statue plinth",p+Vector3.up*.38f,new Vector3(1.65f,.76f,1.65f),"B7B9AC",true);
                ProjectPart(projectVisual,PrimitiveType.Capsule,"Farmer statue",p+Vector3.up*1.56f,new Vector3(.72f,.87f,.62f),"D2B579");
                ProjectPart(projectVisual,PrimitiveType.Sphere,"Farmer head",p+Vector3.up*2.46f,Vector3.one*.65f,"D2B579");
                ProjectPart(projectVisual,PrimitiveType.Cylinder,"Farmer hat",p+Vector3.up*2.72f,new Vector3(1.05f,.10f,1.05f),"A58A57");
            }
            if(ProjectDone(3))
            {
                Vector3 p=new Vector3(-6.3f,0,3.4f);
                ProjectPart(projectVisual,PrimitiveType.Cylinder,"Ancient tree trunk",p+Vector3.up*1.55f,new Vector3(.65f,1.55f,.65f),"805437",true);
                for(int j=0;j<4;j++){
                    Vector3 q=p+new Vector3(j==0?0:Mathf.Cos(j*2.1f)*.65f,j==0?4.1f:3.4f,j==0?0:Mathf.Sin(j*2.1f)*.65f);
                    ProjectPart(projectVisual,PrimitiveType.Sphere,"Tree crown",q,new Vector3(2.35f,2.15f,2.35f),j%2==0?"6FA955":"91BD62");
                }
            }
        }

        void OnGUI()
        {
            if(data==null||switching||pendingScene!=null||!player||!player.PremiumUI)return;
            EnsureArt();Matrix4x4 old=GUI.matrix;GUI.matrix=Matrix4x4.Scale(new Vector3(UiScale,UiScale,1));
            try{if(data.profession<0)DrawProfession();else if(page!=0)DrawPanel();else{DrawWorldBadges();DrawHUD();}}
            finally{GUI.matrix=old;}
        }
    }
}