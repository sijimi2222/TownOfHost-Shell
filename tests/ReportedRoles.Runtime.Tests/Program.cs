using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using AmongUs.GameOptions;
using TownOfHost;
using TownOfHost.Modules;
using TownOfHost.Patches;
using TownOfHost.Roles.Core;
using TownOfHost.Roles.Core.Interfaces;
using TownOfHost.Roles.Crewmate;
using TownOfHost.Roles.Impostor;
using TownOfHost.Roles.Neutral;
using UnityEngine;

internal static class Program
{
    static int passed,failed;
    static void Check(bool condition,string message){if(!condition)throw new Exception(message);}
    static void Test(string name,Action run)
    {
        OptionItem.Items.Clear();SoloWinOption.AllData.Clear();CustomRoleManager.AllActiveRoles.Clear();
        AmongUsClient.Instance=new();ShipStatus.Instance=new();PlayerCatch.AllPlayerControls.Clear();
        GameStates.IsInTask=true;GameStates.IsMeeting=GameStates.CalledMeeting=false;
        HermitWarp.Floor=p=>MathF.Abs(p.x)<=5&&MathF.Abs(p.y)<=5;
        HermitWarp.Reachable=p=>true;HermitWarp.Anchors=new(){new(0,0)};
        CustomNetObject.Despawned=0;Time.fixedDeltaTime=.1f;LateTask.Scheduled=0;
        CustomWinnerHolder.Reset();
        try {run();passed++;Console.WriteLine("PASS "+name);}
        catch(Exception e){failed++;Console.WriteLine("FAIL "+name+": "+e.Message);}
    }
    static PlayerControl Player(byte id=1)=>new(){PlayerId=id};
    static void Set(object obj,string name,object value)=>obj.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).SetValue(obj,value);
    static T Get<T>(object obj,string name)=>(T)obj.GetType().GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).GetValue(obj);
    static object Invoke(object obj,string name,params object[] args)=>obj.GetType().GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static).Invoke(obj,args);
    static (Banker,PlayerControl) BankerAt(int coins)
    {
        Banker.RoleInfo.Setup();var p=Player();var role=new Banker(p);Set(role,"HaveCoin",coins);
        OptionItem.Items[50314].Value=45;return(role,p);
    }
    static (Muter,PlayerControl) MuterAt(CustomWinner team,int priority)
    {
        Muter.RoleInfo.Setup();var p=Player();var role=new Muter(p);
        CustomWinnerHolder.WinnerTeam=team;CustomWinnerHolder.WinPriority=priority;
        CustomWinnerHolder.WinnerIds.Add(9);return(role,p);
    }
    static bool Winner(IAdditionalWinner role){var name=CustomRoles.NotAssigned;return role.CheckWin(ref name);}
    static (TrainDriver,PlayerControl) Train()
    {
        TrainDriver.RoleInfo.Setup();var p=Player();var role=new TrainDriver(p);
        OptionItem.Items[1002115].Value=0;return(role,p);
    }
    static bool Start(TrainDriver role)
    {
        bool adjust=false;bool? reset=null;((IUsePhantomButton)role).OnClick(ref adjust,ref reset);return reset==true;
    }
    static void Main()
    {
        Test("actual enum fixture is current",()=>{
            var root=new DirectoryInfo(AppContext.BaseDirectory);
            while(root!=null&&!File.Exists(Path.Combine(root.FullName,"TownOfHost.csproj")))root=root.Parent;
            Check(root!=null,"repository root");
            var blocks=new[]{("CustomRoles","Roles/Core/CustomRoleManager.cs"),("CustomWinner","main.cs")}.Select(pair=>{var source=File.ReadAllText(Path.Combine(root.FullName,pair.Item2)).Replace("\r\n","\n");int start=source.IndexOf("public enum "+pair.Item1+"\n",StringComparison.Ordinal);return source.Substring(start,source.IndexOf('}',start)-start+1);});
            var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n",blocks)))).ToLowerInvariant();
            Check(hash==EnumFixture.Hash,"run generate_enums.py after changing the enums");
        });
        Test("banker does not earn a bomb self-death kill",()=>{
            var(r,p)=BankerAt(23);r.OnMurderPlayerAsKiller(new(p,Player(2)));Check(Get<int>(r,"HaveCoin")==38,"legitimate kill");
            p.Alive=false;r.OnMurderPlayerAsKiller(new(p,p));Check(Get<int>(r,"HaveCoin")==38,"suicide reward");
            Check(!Winner(r),"false win below 45");Check(Get<int>(r,"HaveCoin")==8,"death penalty");
        });
        Test("banker death penalty is applied once before end-game evaluation",()=>{
            var(r,p)=BankerAt(60);p.Alive=false;Check(!Winner(r),"late penalty");r.OnDead(p);r.OnFixedUpdate(p);Winner(r);
            Check(Get<int>(r,"HaveCoin")==30&&LateTask.Scheduled==1,"duplicate penalty");
        });
        Test("banker alive and dead thresholds honor options",()=>{
            var(r,p)=BankerAt(45);Check(Winner(r),"alive threshold");Set(r,"HaveCoin",75);p.Alive=false;r.OnDead(p);Check(Winner(r),"dead threshold");
            OptionItem.Items[50315].Value=0;Check(!Winner(r),"dead win disabled");
        });
        Test("banker earns attributed kills despite a fake self-murder appearance",()=>{
            var(r,p)=BankerAt(23);var victim=Player(2);r.OnMurderPlayerAsKiller(new(p,victim,victim,victim));Check(Get<int>(r,"HaveCoin")==38,"lost attributed reward");
            r.OnMurderPlayerAsKiller(new(victim,Player(3),p,Player(3)));Check(Get<int>(r,"HaveCoin")==38,"foreign kill reward");
        });
        Test("muter supersedes crew victory at higher priority",()=>{
            var(r,p)=MuterAt(CustomWinner.Crewmate,0);Check(Winner(r),"eligible");Check(CustomWinnerHolder.WinnerTeam==CustomWinner.Muter&&CustomWinnerHolder.WinnerIds.SetEquals(new[]{p.PlayerId})&&CustomWinnerHolder.AdditionalWinnerRoles.Count==0,"crew winner not replaced");
        });
        Test("muter joins a tied priority instead of forcing solo victory",()=>{
            var(r,p)=MuterAt(CustomWinner.Crewmate,40);Check(Winner(r)&&CustomWinnerHolder.WinnerTeam==CustomWinner.Crewmate&&CustomWinnerHolder.AdditionalWinnerRoles.Contains(CustomRoles.Muter),"tie");
        });
        Test("muter cannot join a higher-priority victory",()=>{
            var(r,p)=MuterAt(CustomWinner.Impostor,45);Check(!Winner(r)&&!CustomWinnerHolder.WinnerIds.Contains(p.PlayerId),"priority bypass");
        });
        Test("dead muter cannot win",()=>{
            var(r,p)=MuterAt(CustomWinner.Crewmate,0);p.Alive=false;Check(!Winner(r)&&CustomWinnerHolder.WinnerTeam==CustomWinner.Crewmate,"dead win");
        });
        Test("obolus winner name and priority use its own enum",()=>{
            Obolus.RoleInfo.Setup();var p=Player();var r=new Obolus(p);Invoke(r,"ForceSoloWin");
            Check(CustomWinnerHolder.WinnerTeam.ToString()=="Obolus","CountKiller label");Check(CustomWinnerHolder.WinPriority==1&&CustomWinnerHolder.WinnerIds.Contains(p.PlayerId),"own priority");
            Check((int)CustomWinner.Obolus==(int)CustomRoles.Obolus,"enum mapping");
        });
        Test("obolus additional-win option does not force a solo team",()=>{
            Obolus.RoleInfo.Setup();OptionItem.Items[553015].Value=1;var r=new Obolus(Player());CustomWinnerHolder.WinnerTeam=CustomWinner.Crewmate;
            Invoke(r,"ForceSoloWin");Check(Winner(r)&&CustomWinnerHolder.WinnerTeam==CustomWinner.Crewmate,"additional option changed");
        });
        Test("nice hermit host keeps engineer ability and vent available before switching",()=>{
            NiceHermit.RoleInfo.Setup();var p=Player();PlayerControl.LocalPlayer=p;PlayerCatch.AllPlayerControls.Add(p);var r=new NiceHermit(p);r.Add();
            Check(r.CanUseAbilityButton()&&r.CanUseImpostorVentButton()&&r.CanTask()&&r.GetAbilityButtonText()=="Vent","engineer blocked");
            Check(!r.OnEnterVent(new(),0)&&r.AfterMeetingRole==RoleTypes.Phantom&&!r.CanTask(),"first switch");
            Check(r.CanUseAbilityButton()&&r.CanUseImpostorVentButton(),"phantom vent blocked");
            r.OnEnterVent(new(),0);Check(r.AfterMeetingRole==RoleTypes.Engineer&&r.CanTask(),"return to engineer");
        });
        Test("dead nice hermit has no live ability buttons",()=>{
            NiceHermit.RoleInfo.Setup();var p=Player();var r=new NiceHermit(p);p.Alive=false;Check(!r.CanUseAbilityButton()&&!r.CanUseImpostorVentButton(),"dead button");
        });
        Test("train carries player on floor and never into an off-map cab",()=>{
            var(r,p)=Train();Check(Start(r),"start");for(int i=0;i<60;i++)r.OnFixedUpdate(p);
            Check(p.Snaps.Any(v=>v.x>0),"no riding");Check(p.Snaps.All(HermitWarp.Floor),"off-map snap");Check(CustomNetObject.Despawned==3,"train not removed");
        });
        Test("client mode train draws pictures, keeps riding and is removed",()=>{
            CustomNetObject.ClientMode=true;CustomNetObject.Drawings.Clear();
            try{
                var(r,p)=Train();Check(Start(r),"start");
                var first=CustomNetObject.Drawings.Take(3).ToArray();
                Check(first.Select(d=>d.Look.Art).SequenceEqual(new[]{ClientArt.Engine,ClientArt.Car,ClientArt.Car}),"3 cars");
                Check(first.Select(d=>d.Pos.x).Distinct().Count()==3,"cars overlap");
                for(int i=0;i<60;i++)r.OnFixedUpdate(p);
                Check(p.Snaps.Any(v=>v.x>0),"no riding");Check(p.Snaps.All(HermitWarp.Floor),"off-map snap");Check(CustomNetObject.Despawned==3,"train not removed");
                var engine=CustomNetObject.Drawings.Where(d=>d.Look.Art==ClientArt.Engine).ToArray();
                Check(engine.Length>3&&engine[^1].Pos.x>engine[0].Pos.x&&!engine[^1].Look.Flag,"engine did not move");
            }finally{CustomNetObject.ClientMode=false;}
        });
        Test("train riding rejects walls even within room bounds",()=>{
            var(r,p)=Train();HermitWarp.Reachable=v=>v.x<=1;Check(Start(r),"start");for(int i=0;i<8;i++)r.OnFixedUpdate(p);
            Check(p.Snaps.Count>0&&p.Snaps.All(v=>v.x<=1),"wall snap");
        });
        Test("train landing rejects every invalid fallback anchor",()=>{
            var(r,p)=Train();HermitWarp.Floor=_=>false;HermitWarp.Anchors=new(){new(100,100)};
            var args=new object[]{new Vector2(100,100),HermitWarp.Anchors,null};Check(!(bool)Invoke(r,"TryFindLanding",args),"unsafe fallback");
        });
        Test("train rejects nonfinite spawn and landing coordinates",()=>{
            var(r,p)=Train();p.TruePosition=new(float.NaN,0);Check(!Start(r)&&Get<int>(r,"usesLeft")==3,"invalid departure");
            var args=new object[]{new Vector2(float.PositiveInfinity,0),HermitWarp.Anchors,null};Check(!(bool)Invoke(r,"TryFindLanding",args),"invalid landing");
        });
        Test("train skips riding on ladders and moving platforms",()=>{
            var(r,p)=Train();Check(Start(r),"start");p.onLadder=true;r.OnFixedUpdate(p);p.onLadder=false;p.inMovingPlat=true;r.OnFixedUpdate(p);Check(p.Snaps.Count==0,"unsafe movement");
        });
        Test("train stops and despawns once on owner death or role disposal",()=>{
            var(r,p)=Train();Check(Start(r),"start");p.Alive=false;r.OnDead(p);r.OnFixedUpdate(p);r.OnDestroy();Check(CustomNetObject.Despawned==3&&p.Snaps.Count==0,"death cleanup");
        });
        // 見た目用のダミーを残したまま会議に入ると、MODなしの人の会議画面が開かない (2026-12-25)
        Test("astel star is removed before the meeting starts",()=>{
            Astel.RoleInfo.Setup();var p=Player();PlayerCatch.AllPlayerControls.Add(p);var r=new Astel(p);
            var pet=TownOfHost.Patches.PetActionManager.Handlers[p.PlayerId];
            pet();r.OnFixedUpdate(p);Check(CustomNetObject.Despawned==0&&Get<AstelStar>(r,"currentStar")!=null,"star missing");
            r.OnReportDeadBody(p,null);Check(CustomNetObject.Despawned==1&&Get<AstelStar>(r,"currentStar")==null,"star survives report");
            r.OnStartMeeting();Check(CustomNetObject.Despawned==1,"removed twice");
            GameStates.IsInTask=false;pet();Check(Get<AstelStar>(r,"currentStar")==null,"star created while a meeting is opening");
        });
        (Destroyer,PlayerControl,Action) Crush(){
            Destroyer.RoleInfo.Setup();
            var p=Player();var t=Player(2);PlayerCatch.AllPlayerControls.Add(p);PlayerCatch.AllPlayerControls.Add(t);var r=new Destroyer(p);
            r.OnCheckMurderAsKiller(new MurderInfo(p,t));return(r,p,LateTask.Last);
        }
        int Marks(Destroyer r)=>((System.Collections.ICollection)typeof(Destroyer).GetField("marks",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).GetValue(r)).Count;
        Test("destroyer marks are removed before the meeting starts",()=>{
            var(r,p,crush)=Crush();crush();Check(Marks(r)==1&&CustomNetObject.Despawned==0,"mark missing");
            r.OnReportDeadBody(p,null);Check(Marks(r)==0&&CustomNetObject.Despawned==1,"mark survives report");
            r.OnStartMeeting();r.OnDestroy();Check(CustomNetObject.Despawned==1,"removed twice");
        });
        Test("destroyer places no mark when the kill itself is reported",()=>{
            var(r,_,crush)=Crush();DestroyerExt.OnMurder=()=>GameStates.CalledMeeting=true;
            try{crush();}finally{DestroyerExt.OnMurder=null;GameStates.CalledMeeting=false;}
            Check(Marks(r)==0,"mark placed while a meeting is opening");
        });
        Test("destroyer picture stays through the meeting in client mode",()=>{
            CustomNetObject.ClientMode=true;CustomNetObject.Drawings.Clear();
            try{var(r,p,crush)=Crush();crush();r.OnReportDeadBody(p,null);r.OnStartMeeting();
                Check(Marks(r)==1&&CustomNetObject.Despawned==0&&CustomNetObject.Drawings.Count==1,"picture removed");}
            finally{CustomNetObject.ClientMode=false;}
        });
        Test("vampire bloodstains are removed before the meeting starts",()=>{
            var root=new DirectoryInfo(AppContext.BaseDirectory);
            while(root!=null&&!File.Exists(Path.Combine(root.FullName,"TownOfHost.csproj")))root=root.Parent;
            var s=File.ReadAllText(Path.Combine(root.FullName,"Roles/Impostor/Vampire.cs"));
            int report=s.IndexOf("override void OnReportDeadBody"),clear=s.IndexOf("RemoveBloodstains();",report),early=s.IndexOf("return;",report);
            Check(report>0&&clear>report&&clear<early,"not removed before the early return");
            Check(s.Contains("override void OnStartMeeting() => RemoveBloodstains();"),"no fallback at meeting start");
        });
        Console.WriteLine($"RESULT {passed} passed, {failed} failed");
        Environment.ExitCode=failed==0?0:1;
    }
}
