using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace GoldOnRails {
public sealed class RailsGame : MonoBehaviour {
    [Serializable] public class Geometry { public float[] pos,uv,normal; public int[] inds; }
    [Serializable] public class Node { public int parent,geometry,color; public float[] pos,rot,scale; public string name,action,context,label; public bool line,unlit,skip,hidden,inverse; }
    [Serializable] public class Room { public Node[] nodes; public Geometry[] meshes; }
    sealed class HitBox { public string action,context; }
    sealed class Label { public GameObject root; public TextMesh text; public Renderer surface; public int row; }
    sealed class CardView { public Transform mesh; public TextMesh text; public Vector3 start,destination; public float startTime; public int row,index; public bool hidden; }
    RulesData data;
    Rules game;
    Camera view;
    AudioSource audioOut;
    Font font;
    Shader shader;
    readonly Dictionary<string,Transform> nodes=new Dictionary<string,Transform>();
    readonly Dictionary<Collider,HitBox> targets=new Dictionary<Collider,HitBox>();
    readonly Dictionary<string,Label> buttons=new Dictionary<string,Label>();
    readonly List<Label> tableLabels=new List<Label>();
    readonly Dictionary<Card,CardView> cards=new Dictionary<Card,CardView>();
    readonly Dictionary<string,AudioClip> clips=new Dictionary<string,AudioClip>();
    readonly Dictionary<int,Material> colors=new Dictionary<int,Material>();
    readonly Vector3 room=new Vector3(0,2.32f,-3.8f),tableCamera=new Vector3(0,4.62f,-.73f),rails=new Vector3(.68f,3.8f,-5.45f);
    Vector3 cameraTarget;
    float yaw,pitch=16,desiredYaw,desiredPitch=16,previousYaw,previousPitch;
    bool focused,menu,mute,sequence,awaitLever,rolling,summary;
    float transferStart,transferEnd;
    int displayWallet,displayBank,portrait=-1;
    string aimText="";
    GUIStyle body,heading,center,small,button;
    static Vector3 Position(float[] v)=>new Vector3(v[0],v[1],-v[2]);
    static Vector3 Scale(float[] v)=>new Vector3(v[0],v[1],v[2]);
    static Color Gray(float x)=>new Color(x,x,x);
    void Awake(){
        data=JsonUtility.FromJson<RulesData>(Resources.Load<TextAsset>("Rules").text);
        font=Font.CreateDynamicFontFromOSFont("Arial",64);
        shader=Resources.Load<Shader>("RailMaterial");
        BuildRoom();
        var cameraObject=new GameObject("Камера");
        view=cameraObject.AddComponent<Camera>();view.nearClipPlane=.05f;view.farClipPlane=30;view.backgroundColor=Gray(.665f);view.clearFlags=CameraClearFlags.SolidColor;
        cameraObject.AddComponent<AudioListener>();audioOut=gameObject.AddComponent<AudioSource>();audioOut.playOnAwake=false;
        foreach(var name in new[]{"slide","flip","gold","lever","crush"})clips[name]=Resources.Load<AudioClip>("audio/"+name);
        ResetRun();
        var args=Environment.GetCommandLineArgs();int capture=Array.IndexOf(args,"-railsSmoke");
        if(capture>=0&&capture+1<args.Length)StartCoroutine(Smoke(args[capture+1]));
    }
    IEnumerator Smoke(string directory){
        yield return new WaitForSecondsRealtime(1.0f);
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(directory,"unity-room.png"));
        yield return new WaitForSecondsRealtime(.5f);
        Act("tableFocus");Act("deal");
        yield return new WaitForSecondsRealtime(1.25f);
        ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(directory,"unity-table.png"));
        yield return new WaitForSecondsRealtime(.6f);
        Debug.Log("UNITY_PLAYER_SMOKE_OK");
        Application.Quit();
    }
    void ResetRun(){
        StopAllCoroutines();ClearCards();
        game=new Rules(data);focused=menu=sequence=awaitLever=rolling=summary=false;portrait=-1;
        view.transform.position=room;cameraTarget=room;yaw=desiredYaw=0;pitch=desiredPitch=16;
        Cursor.lockState=CursorLockMode.None;Refresh();
    }
    Material MaterialFor(int rgb,bool unlit){
        var key=rgb+(unlit?1<<24:0);
        if(colors.TryGetValue(key,out var existing))return existing;
        var mat=new Material(shader);
        mat.color=new Color(((rgb>>16)&255)/255f,((rgb>>8)&255)/255f,(rgb&255)/255f);
        mat.SetFloat("_Unlit",unlit?1:0);colors[key]=mat;return mat;
    }
    static Mesh BuildMesh(Geometry g,bool lines){
        var mesh=new Mesh();int n=g.pos.Length/3;
        var vertices=new Vector3[n];for(int i=0;i<n;i++)vertices[i]=new Vector3(g.pos[3*i],g.pos[3*i+1],-g.pos[3*i+2]);mesh.vertices=vertices;
        if(g.uv.Length==2*n){var uv=new Vector2[n];for(int i=0;i<n;i++)uv[i]=new Vector2(g.uv[i*2],g.uv[i*2+1]);mesh.uv=uv;}
        if(!lines)for(int i=0;i+2<g.inds.Length;i+=3){int x=g.inds[i];g.inds[i]=g.inds[i+2];g.inds[i+2]=x;}
        mesh.SetIndices(g.inds,lines?MeshTopology.Lines:MeshTopology.Triangles,0);
        if(g.normal.Length==3*n){var normal=new Vector3[n];for(int i=0;i<n;i++)normal[i]=new Vector3(g.normal[i*3],g.normal[i*3+1],-g.normal[i*3+2]);mesh.normals=normal;}
        return mesh;
    }
    void BuildRoom(){
        var roomData=JsonUtility.FromJson<Room>(Resources.Load<TextAsset>("Room").text);
        var objects=new Transform[roomData.nodes.Length];var meshes=new Dictionary<int,Mesh>();var root=new GameObject("Станция").transform;root.SetParent(transform,false);
        for(int i=0;i<objects.Length;i++){
            var n=roomData.nodes[i];var o=new GameObject(string.IsNullOrEmpty(n.name)?"Деталь":n.name);var t=o.transform;objects[i]=t;
            t.SetParent(n.parent<0?root:objects[n.parent],false);t.localPosition=Position(n.pos);t.localScale=Scale(n.scale);t.localRotation=new Quaternion(-n.rot[0],-n.rot[1],n.rot[2],n.rot[3]);
            if(!string.IsNullOrEmpty(n.name))nodes[n.name]=t;
            if(n.geometry<0||n.skip)continue;
            if(!meshes.TryGetValue(n.geometry,out var mesh)){mesh=BuildMesh(roomData.meshes[n.geometry],n.line);meshes[n.geometry]=mesh;}
            o.AddComponent<MeshFilter>().sharedMesh=mesh;
            var mr=o.AddComponent<MeshRenderer>();mr.sharedMaterial=MaterialFor(n.color<0?0xffffff:n.color,n.unlit||n.line);
            if(n.hidden)mr.enabled=false;
            if(!string.IsNullOrEmpty(n.action)||!string.IsNullOrEmpty(n.context)){
                var c=o.AddComponent<BoxCollider>();c.center=mesh.bounds.center;c.size=Vector3.Max(mesh.bounds.size,Vector3.one*.035f);
                targets[c]=new HitBox{action=n.action,context=n.context};
            }
            if(!string.IsNullOrEmpty(n.label)){
                var label=new Label{root=o,surface=mr,text=MakeText(t,n.label,mesh.bounds.size.x,mesh.bounds.size.y,n.inverse?Color.white:Color.black),row=tableLabels.Count};
                mr.sharedMaterial=MaterialFor(n.inverse?0x222222:0xf0f0f0,true);
                tableLabels.Add(label);
                if(!string.IsNullOrEmpty(n.action))buttons[n.action]=label;
                else if(n.label=="5")buttons["bet"]=label;
            }
        }
        var table=nodes["table"].gameObject.AddComponent<BoxCollider>();table.center=new Vector3(0,.92f,0);table.size=new Vector3(4.46f,.19f,3.31f);targets[table]=new HitBox{action="tableFocus"};
    }
    TextMesh MakeText(Transform parent,string value,float width,float height,Color color){
        var o=new GameObject("Текст");o.transform.SetParent(parent,false);o.transform.localPosition=new Vector3(0,0,-.013f);
        var text=o.AddComponent<TextMesh>();text.font=font;text.fontSize=64;text.anchor=TextAnchor.MiddleCenter;text.alignment=TextAlignment.Center;text.color=color;
        text.GetComponent<MeshRenderer>().sharedMaterial=font.material;
        SetLabel(text,value,width,height);return text;
    }
    static void SetLabel(TextMesh text,string value,float width,float height){
        text.text=value;int count=value.Split('\n').Max(s=>s.Length);
        text.characterSize=Math.Min(height*.10f,width*.12f/Math.Max(1,count));
    }
    void SetPortrait(){
        if(portrait==game.index)return;portrait=game.index;var info=data.portraits[portrait];var t=nodes["dealerSprite"];
        var mr=t.GetComponent<MeshRenderer>();var tex=Resources.Load<Texture2D>("dealers/level-"+(portrait+1));
        if(mr.sharedMaterial!=null&&mr.sharedMaterial.name=="Portrait")Destroy(mr.sharedMaterial);
        var mat=new Material(shader){name="Portrait",mainTexture=tex};mat.SetFloat("_Unlit",1);mat.SetFloat("_Cutoff",.13f);mr.sharedMaterial=mat;
        t.localScale=new Vector3(info.width,info.height,1);t.localPosition=new Vector3(0,info.floor+info.height*.5f,1.94f);
    }
    void Play(string id,float volume=.6f){if(!mute&&clips.TryGetValue(id,out var clip)&&clip)audioOut.PlayOneShot(clip,volume);}
    bool Can(string id){
        switch(id){
            case "deal":return game.CanBet;
            case "plus":return game.CanBet&&game.bet<game.wallet;
            case "minus":return game.CanBet&&game.bet>game.Station.minimum;
            case "hit":case "stand":return game.phase==Phase.Playing;
            case "double":return game.CanDouble;
            case "split":return game.CanSplit;
            case "shield":return game.CanShield;
            case "lever":return game.CanLever;
            default:return true;
        }
    }
    void Refresh(){
        SetPortrait();
        foreach(var kv in buttons){
            var id=kv.Key;var l=kv.Value;
            string value=id=="bet"?game.bet.ToString():id=="plus"?"+"+Math.Min(game.Station.step,Math.Max(0,game.wallet-game.bet)):id=="minus"?"−"+game.Station.step:id=="shield"&&game.shieldArmed?"ЩИТ ✓":l.text.text;
            var bounds=l.surface.GetComponent<MeshFilter>().sharedMesh.bounds;
            SetLabel(l.text,value,bounds.size.x,bounds.size.y);
            l.surface.sharedMaterial=MaterialFor(id=="bet"?0x222222:Can(id)?0xf0f0f0:0x777777,true);
        }
        foreach(var l in tableLabels) l.root.SetActive(focused);
        UpdatePiles(game.wallet,game.bank);UpdateInventory();UpdateCards();
        nodes["tram"].localPosition=new Vector3(0,.16f,2.36f);nodes["handle"].localRotation=Quaternion.identity;
    }
    static GameObject Cube(Transform parent,Vector3 pos,Vector3 dimensions,Material material){
        var obj=GameObject.CreatePrimitive(PrimitiveType.Cube);obj.transform.SetParent(parent,false);obj.transform.localPosition=pos;obj.transform.localScale=dimensions;
        obj.GetComponent<MeshRenderer>().sharedMaterial=material;Destroy(obj.GetComponent<BoxCollider>());return obj;
    }
    readonly List<GameObject> tokens=new List<GameObject>();
    string lastItems=null;
    void UpdateInventory(){
        var key=string.Join(",",game.items.Select(i=>i.id));if(lastItems==key)return;lastItems=key;
        foreach(var obj in tokens)Destroy(obj);tokens.Clear();
        for(int i=0;i<game.items.Count;i++){
            var obj=Cube(nodes["item"+i],new Vector3(0,.16f,0),new Vector3(.27f,.32f,.11f),MaterialFor(i%2==0?0xb5b5b5:0x676767,false));obj.transform.localRotation=Quaternion.Euler(0,0,12);tokens.Add(obj);
        }
    }
    void UpdatePiles(int player,int bank){
        int total=player+bank;
        foreach(var pair in new[]{("playerBag",12,player),("railBag",18,bank)}){
            int unit=Mathf.Max(1,Mathf.CeilToInt((float)total/pair.Item2));
            for(int i=0;i<pair.Item2;i++){
                var t=nodes[pair.Item1+i];float part=Mathf.Clamp01((float)(pair.Item3-unit*i)/unit);
                t.gameObject.SetActive(part>0);t.localScale=Vector3.one*(.38f+.24f*Mathf.Sqrt(part));
            }
        }
    }
    void ClearCards(){foreach(var card in cards.Values)Destroy(card.mesh.gameObject);cards.Clear();}
    void UpdateCards(){
        var rows=new List<List<Card>>{game.dealer};rows.AddRange(game.hands.Select(h=>h.cards));
        var all=rows.SelectMany(x=>x).ToHashSet();
        foreach(var key in cards.Keys.Where(x=>!all.Contains(x)).ToArray()){Destroy(cards[key].mesh.gameObject);cards.Remove(key);}
        int delay=0;
        for(int i=0;i<rows.Count;i++)for(int j=0;j<rows[i].Count;j++){
            var card=rows[i][j];bool hidden=i==0&&j==1&&game.phase==Phase.Playing;
            var target=new Vector3(-.62f+j*Mathf.Min(.36f,2.24f/Mathf.Max(1,rows[i].Count-1)),.108f+j*.001f,i==0?1.085f:i==1?.52f:-.045f);
            if(!cards.TryGetValue(card,out var face)){
                var mesh=Cube(nodes["cardStage"],new Vector3(1.69f,.18f,1.04f),new Vector3(.315f,.026f,.41f),MaterialFor(0xf4f4f4,true)).transform;
                var surface=new GameObject("Face").transform;surface.SetParent(mesh,false);surface.localPosition=new Vector3(0,.55f,0);surface.localScale=new Vector3(1/.315f,1/.41f,1/.026f);surface.localRotation=Quaternion.Euler(90,0,0);
                face=new CardView{mesh=mesh,text=MakeText(surface,"",.30f,.39f,Color.black),start=mesh.localPosition,destination=target,startTime=Time.unscaledTime+delay++*.085f,row=i,index=j,hidden=hidden};
                cards[card]=face;Play("slide",.3f);
            }
            if(face.hidden&&!hidden)Play("flip",.35f);
            face.hidden=hidden;face.destination=target;face.text.text=focused&&!hidden?card.rank+"\n"+card.suit:"◇";SetLabel(face.text,face.text.text,.30f,.34f);
        }
        foreach(var l in tableLabels){
            if(l.text.text.StartsWith("ДИЛЕР"))SetLabel(l.text,"ДИЛЕР"+(game.dealer.Count>0?" "+Rules.Score(game.phase==Phase.Playing?game.dealer.Take(1):game.dealer):""),.83f,.30f);
            if(l.text.text.StartsWith("ТЫ"))SetLabel(l.text,"ТЫ"+(game.hands.Count>0?" "+game.PlayerScore(game.hands[0]):""),.83f,.30f);
        }
    }
    void Focus(bool on){
        if(focused==on)return;
        focused=on;
        if(on){previousYaw=desiredYaw;previousPitch=desiredPitch;desiredYaw=0;desiredPitch=77;cameraTarget=tableCamera;}
        else{desiredYaw=previousYaw;desiredPitch=previousPitch;cameraTarget=room;}
        Cursor.lockState=CursorLockMode.None;
        foreach(var l in tableLabels)l.root.SetActive(on);UpdateCards();
    }
    public void Act(string id){
        if(sequence||menu||!Can(id))return;
        if(id=="tableFocus"){Focus(true);return;}
        if(id=="lever"){StartCoroutine(Train());return;}
        int previous=game.round;
        switch(id){
            case "deal":ClearCards();game.Deal();break;case "hit":game.Hit();break;case "stand":game.Stand();break;
            case "double":game.Double();break;case "split":game.Split();break;case "shield":game.Shield();break;
            case "plus":game.ChangeBet(1);break;case "minus":game.ChangeBet(-1);break;default:return;
        }
        Refresh();if(previous!=game.round)StartCoroutine(Settle());
    }
    IEnumerator Settle(){
        sequence=true;yield return new WaitForSeconds(.65f);cameraTarget=rails;desiredYaw=58;desiredPitch=34;
        displayWallet=game.wallet-game.net;displayBank=game.bank+game.net;UpdatePiles(displayWallet,displayBank);
        yield return new WaitForSeconds(.33f);summary=true;
        if(game.net!=0){
            var bag=Instantiate(nodes["railBag0"].gameObject);bag.SetActive(true);bag.transform.localScale=Vector3.one*.8f;
            Vector3 from=new Vector3(5.04f,.39f,-2.77f),to=new Vector3(3.35f,.67f,-4.14f);
            if(game.net<0){var swap=from;from=to;to=swap;}
            for(float t=0;t<1;t+=Time.unscaledDeltaTime/.5f){bag.transform.position=Vector3.Lerp(from,to,t)+Vector3.up*Mathf.Sin(t*Mathf.PI);yield return null;}
            Destroy(bag);Play("gold",.45f);displayWallet=game.wallet;displayBank=game.bank;UpdatePiles(displayWallet,displayBank);
        }
        yield return new WaitForSeconds(.35f);summary=false;
        if(game.phase==Phase.Lost){Focus(false);cameraTarget=room;desiredYaw=62;desiredPitch=20;awaitLever=true;sequence=false;yield break;}
        Focus(true);cameraTarget=tableCamera;desiredYaw=0;desiredPitch=77;yield return new WaitForSeconds(.3f);sequence=false;
    }
    IEnumerator Train(){
        bool slow=game.LeverEndsRun;if(!game.BeginLever())yield break;sequence=true;awaitLever=false;rolling=slow;
        Focus(false);cameraTarget=slow?rails:room;desiredYaw=64;desiredPitch=slow?31:16;Play("lever");float duration=slow?7.9f:2.3f;bool sound=false;
        for(float t=0;t<1;t+=Time.unscaledDeltaTime/duration){
            var z=2.36f-Mathf.Pow(t,1.25f)*10.9f;
            nodes["tram"].localPosition=new Vector3(0,.16f,z);nodes["handle"].localRotation=Quaternion.Euler(0,0,-Mathf.Min(1,t*13)*43);
            for(int i=0;i<18;i++){var bag=nodes["railBag"+i];if(z-1.06f<bag.position.z)bag.gameObject.SetActive(false);}
            if(t>.55f&&!sound){sound=true;Play("crush",.55f);}yield return null;
        }
        game.FinishLever();sequence=rolling=false;Cursor.lockState=CursorLockMode.None;
    }
    static bool Down(KeyCode a,KeyCode b)=>Input.GetKey(a)||Input.GetKey(b);
    void Update(){
        bool dialog=game.phase==Phase.Shop||game.phase==Phase.Won||(game.phase==Phase.Lost&&game.leverUsed&&!sequence);
        if(Input.GetKeyDown(KeyCode.M))mute=!mute;
        if(Input.GetKeyDown(KeyCode.Escape)&&!sequence&&!awaitLever){menu=!menu;Cursor.lockState=CursorLockMode.None;}
        if(!sequence&&!menu&&!dialog&&!focused&&!awaitLever){
            float d=100*Time.unscaledDeltaTime;
            if(Down(KeyCode.A,KeyCode.LeftArrow))desiredYaw-=d;if(Down(KeyCode.D,KeyCode.RightArrow))desiredYaw+=d;
            if(Down(KeyCode.W,KeyCode.UpArrow))desiredPitch-=d;if(Down(KeyCode.S,KeyCode.DownArrow))desiredPitch+=d;
            if(Input.GetMouseButton(1)||Cursor.lockState==CursorLockMode.Locked){desiredYaw+=Input.GetAxisRaw("Mouse X")*2.7f;desiredPitch-=Input.GetAxisRaw("Mouse Y")*2.7f;}
            desiredPitch=Mathf.Clamp(desiredPitch,-74,74);
        }
        float blend=1-Mathf.Exp(-14*Time.unscaledDeltaTime);
        yaw=Mathf.LerpAngle(yaw,desiredYaw,blend);pitch=Mathf.Lerp(pitch,desiredPitch,blend);
        view.transform.SetPositionAndRotation(Vector3.Lerp(view.transform.position,cameraTarget,blend),Quaternion.Euler(pitch,yaw,0));
        view.fieldOfView=Mathf.Max(54,2*Mathf.Atan(Mathf.Tan(.71f)/view.aspect)*Mathf.Rad2Deg);
        foreach(var c in cards.Values){
            float t=Mathf.Clamp01((Time.unscaledTime-c.startTime)/.3f);c.mesh.localPosition=Vector3.Lerp(c.start,c.destination,1-Mathf.Pow(1-t,3))+Vector3.up*Mathf.Sin(t*Mathf.PI)*.17f;
        }
        Cursor.visible=dialog||menu||focused;
        if(menu||dialog||sequence)return;
        bool click=Input.GetMouseButtonDown(0),interact=click||Input.GetKeyDown(KeyCode.E);
        if(awaitLever){if(interact)Act("lever");return;}
        var ray=focused?view.ScreenPointToRay(Input.mousePosition):view.ViewportPointToRay(new Vector3(.5f,.5f));
        aimText="";
        foreach(var hit in Physics.RaycastAll(ray,24).OrderBy(h=>h.distance)){
            if(!targets.TryGetValue(hit.collider,out var item))continue;
            string action=item.action;
            if(focused&&!buttons.ContainsKey(action)&&action!="deal")continue;
            if(!focused&&action!="lever"&&(!string.IsNullOrEmpty(action)||item.context=="tableDeck"))action="tableFocus";
            if(!focused){
                if(action=="tableFocus")aimText="Стол";else if(action=="lever")aimText="Рычаг";
                else if(item.context=="dealerBags")aimText="Баланс дилера · "+game.bank;
                else if(item.context=="reserve")aimText="Твой баланс · "+game.wallet;
                else if(item.context=="dealer")aimText="Дилер · "+data.portraits[game.index].name;
                else if(item.context=="tram")aimText="Вагонетка";
                else if(item.context=="deck")aimText="Колода · "+game.shoe.Count;
                else if(item.context.StartsWith("slot")&&int.TryParse(item.context.Substring(4),out int slot)&&slot<game.items.Count)aimText=game.items[slot].name+"\n"+game.items[slot].description;
            }
            if(interact&&!string.IsNullOrEmpty(action))Act(action);if(!string.IsNullOrEmpty(action)||!string.IsNullOrEmpty(aimText))break;
        }
        if(click&&!focused&&string.IsNullOrEmpty(aimText))Cursor.lockState=CursorLockMode.Locked;
    }
    void Style(){
        if(body!=null)return;
        body=new GUIStyle(GUI.skin.label){font=font,fontSize=16,wordWrap=true};
        heading=new GUIStyle(body){fontSize=28,fontStyle=FontStyle.Bold};
        center=new GUIStyle(body){alignment=TextAnchor.MiddleCenter};
        small=new GUIStyle(body){fontSize=13,alignment=TextAnchor.MiddleRight};
        button=new GUIStyle(GUI.skin.button){font=font,fontSize=16,wordWrap=true};
    }
    void Dim(float alpha){var c=GUI.color;GUI.color=new Color(0,0,0,alpha);GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);GUI.color=c;}
    void OnGUI(){
        if(game==null)return;Style();
        if(menu||game.phase==Phase.Shop||game.phase==Phase.Won||(game.phase==Phase.Lost&&game.leverUsed&&!sequence)){
            Dim(.8f);float width=Mathf.Min(Screen.width-24,580),height=Mathf.Min(Screen.height-24,540);var panel=new Rect((Screen.width-width)/2,(Screen.height-height)/2,width,height);
            GUI.Box(panel,"");GUILayout.BeginArea(new Rect(panel.x+18,panel.y+16,panel.width-36,panel.height-32));
            if(menu){
                GUILayout.Label("Правила блэкджека",heading);
                GUILayout.Label("Цель — набрать больше очков, чем дилер, и уложиться в 21.\n\nКарты 2–10 стоят по номиналу. Валет, дама и король стоят по 10. Туз стоит 1 или 11.\n\nМожно взять карту, остановиться, удвоить ставку с одной дополнительной картой или разделить пару.\n\nДилер добирает до 17. Равные очки дают ничью. Блэкджек платит 3:2.",body);
                if(GUILayout.Button("Начать новый забег",button))ResetRun();
            }else if(game.phase==Phase.Shop){
                GUILayout.Label("Лавка у путей",heading);GUILayout.Label("Твой баланс "+game.wallet+" · На покупки "+(game.wallet-game.NextCost)+" · Следующий стол "+game.NextCost,body);
                foreach(var offer in game.offers){
                    GUILayout.Label(offer.item.name+" · "+offer.item.description,body);
                    bool enabled=GUI.enabled;GUI.enabled=game.CanBuy(offer);
                    if(GUILayout.Button(offer.purchased?"Куплено":"Купить · "+offer.price,button)){game.Buy(offer);UpdateInventory();}GUI.enabled=enabled;
                }
                foreach(var item in game.items.ToArray())if(GUILayout.Button("Убрать "+item.name,button)){game.Discard(item);UpdateInventory();}
                if(GUILayout.Button("Следующая станция",button)){
                    game.Next();ClearCards();focused=false;cameraTarget=room;desiredYaw=0;desiredPitch=16;Refresh();
                }
            }else{
                GUILayout.Label(game.phase==Phase.Won?"Золото спасено":"Поражение",heading);GUILayout.Label(game.reason+"\nТвой баланс "+game.wallet,body);
                if(GUILayout.Button("Начать новый забег",button))ResetRun();
            }
            GUILayout.EndArea();return;
        }
        if(awaitLever||rolling){
            Dim(.52f);
            if(awaitLever){var v=view.WorldToScreenPoint(nodes["grip"].position);GUI.Label(new Rect(v.x,Screen.height-v.y,55,40),"➤",heading);}
            return;
        }
        if(summary){
            var box=new Rect(Screen.width/2-145,24,290,60);GUI.Box(box,"");
            GUI.Label(box,(game.net>0?"Ты выиграл "+game.net:game.net<0?"Дилер выиграл "+(-game.net):"Балансы прежние")+"\nТы "+displayWallet+" · Дилер "+displayBank,center);
        }else if(!sequence&&focused){
            var panel=new Rect(Screen.width-242,15,225,75);GUI.Box(panel,"");GUI.Label(panel,(game.index+1)+"/"+data.stations.Length+" · "+game.Station.name+"  \nТы "+game.wallet+" · Дилер "+game.bank+"  \nМин. ставка "+game.Station.minimum+"  ",small);
            if(GUI.Button(new Rect(Screen.width/2-54,Screen.height-67,108,55),"↓",heading))Focus(false);
        }else if(!sequence){
            var dot=new Rect(Screen.width/2-3,Screen.height/2-3,6,6);GUI.DrawTexture(dot,Texture2D.whiteTexture);
            if(!string.IsNullOrEmpty(aimText)){var tip=new Rect(Screen.width/2-145,Screen.height/2+12,290,54);GUI.Box(tip,"");GUI.Label(tip,aimText,center);}
        }
    }
}
}
