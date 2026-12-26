global using static TownOfHost.Translator;
using TownOfHost;
using TownOfHost.Roles.Core;
using UnityEngine;

namespace AmongUs.GameOptions {
 public enum RoleTypes {Crewmate,Impostor,Engineer,Scientist,Phantom,Tracker}
 public interface IGameOptions {}
}
namespace UnityEngine {
 public struct Vector2 {
  public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;}
  public float sqrMagnitude=>x*x+y*y;
  public static Vector2 operator +(Vector2 a,Vector2 b)=>new(a.x+b.x,a.y+b.y);
  public static Vector2 operator -(Vector2 a,Vector2 b)=>new(a.x-b.x,a.y-b.y);
  public static Vector2 operator *(Vector2 a,float s)=>new(a.x*s,a.y*s);
  public static bool operator ==(Vector2 a,Vector2 b)=>a.x==b.x&&a.y==b.y;
  public static bool operator !=(Vector2 a,Vector2 b)=>!(a==b);
  public override bool Equals(object b)=>b is Vector2 v&&this==v;
  public override int GetHashCode()=>HashCode.Combine(x,y);
 }
 public struct Color {public static Color yellow,gray,clear,white;}
 public static class Mathf {public const float PI=MathF.PI; public static float Abs(float n)=>MathF.Abs(n);public static float Sign(float n)=>MathF.Sign(n);public static int Max(int a,int b)=>Math.Max(a,b);public static int CeilToInt(float n)=>(int)MathF.Ceiling(n);public static float Sin(float n)=>MathF.Sin(n);public static float Cos(float n)=>MathF.Cos(n);}
 public static class Time {public static float fixedDeltaTime=.1f;}
 public class Transform {public Vector2 position;}
}
namespace Hazel {
 public enum SendOption {Reliable,None}
 public class MessageWriter {public readonly List<object> Values=new();public void Write(object v)=>Values.Add(v);public void WritePacked(int v)=>Values.Add(v);}
 public class MessageReader {readonly Queue<object> data;public MessageReader(IEnumerable<object> d){data=new(d);}public int Position;public int Length=>Position+data.Count;object Next(){Position++;return data.Dequeue();}public bool ReadBoolean()=>(bool)Next();public int ReadInt32()=>(int)Next();public int ReadPackedInt32()=>(int)Next();public byte ReadByte()=>(byte)Next();}
}
namespace HarmonyLib {public class HarmonyPatch:Attribute {public HarmonyPatch(params object[] args){}}}
public enum GameOverReason {HumansByTask,ImpostorsByKill}
public enum SystemTypes {Comms}
public class AmongUsClient {public static AmongUsClient Instance=new();public bool AmHost=true;}
public class ShipStatus {public static ShipStatus Instance=new();}
public class ExileController {public static ExileController Instance;}
public class PlayerPhysics {}
public class PlayerOutfit {public int ColorId;}
public class NetworkedPlayerInfo {public byte PlayerId;public bool Disconnected;public PlayerOutfit DefaultOutfit=new();}
public class TextColor {public Color color;}
public class Body {public TextColor BodySprite=new();}
public class Cosmetics {public Body currentBodySprite=new();public TextColor colorBlindText=new();}
public class PlayerControl {
 public static PlayerControl LocalPlayer;
 public NetworkedPlayerInfo Data=new();public byte PlayerId;public bool Alive=true,inVent,onLadder,inMovingPlat,AmOwner,Mod=true;
 public Transform transform=new();public Cosmetics cosmetics=new();public Vector2 TruePosition;
 public RoleBase Role;public AmongUs.GameOptions.RoleTypes NativeRole;
 public readonly List<Vector2> Snaps=new();public int SettingsMarks;
}
namespace TownOfHost.Roles.Core {
 public enum From {TownOfHost_K,TownOfHost_hamo,TownOfHost_Shell,NebulaontheShip}
 public enum HasTask {False,True,ForRecompute}
 public class State {public CustomDeathReason DeathReason;}
 public class SimpleRoleInfo {
  public CustomRoles RoleName;public int ConfigId,Tab;public Action Setup;public string RoleColorCode="red";public Color RoleColor;
  public static SimpleRoleInfo Create(Type type,Func<PlayerControl,RoleBase> factory,CustomRoles role,Func<AmongUs.GameOptions.RoleTypes> native,CustomRoleTypes camp,int config,Action setup,string alias,string color=null,(int,int)? sort=null,bool desync=false,Func<object> introSound=null,Func<string> Desc=null,From from=From.TownOfHost_Shell,bool isNewRole=false,CountTypes countType=CountTypes.Crew)=>new(){RoleName=role,ConfigId=config,Setup=setup};
 }
 public class RoleBase {
  public PlayerControl Player;public State MyState=new();public static List<object> LastRpc;
  public RoleBase(SimpleRoleInfo info,PlayerControl player,Func<HasTask> tasks=null){Player=player;player.Role=this;CustomRoleManager.AllActiveRoles[player.PlayerId]=this;}
  public bool Is(PlayerControl p)=>p?.PlayerId==Player.PlayerId;
  protected Sender CreateSender()=>new();protected static object GetIntroSound(AmongUs.GameOptions.RoleTypes role)=>null;
  public virtual void Add(){}public virtual void OnDestroy(){}public virtual void OnDead(PlayerControl p){}public virtual void OnMurderPlayerAsTarget(MurderInfo i){}public virtual bool GetTemporaryName(ref string name,ref bool NoMarker,bool isForMeeting,PlayerControl seer,PlayerControl seen=null)=>false;public virtual void OnFixedUpdate(PlayerControl p){}public virtual void AfterMeetingTasks(){}public virtual void OnStartMeeting(){}
  public virtual bool OnCompleteTask(uint id)=>true;public virtual bool CanTask()=>true;public virtual bool CanUseAbilityButton()=>true;public virtual bool CanVentMoving(PlayerPhysics p,int id)=>true;public virtual bool OnEnterVent(PlayerPhysics p,int id)=>true;
  public virtual AmongUs.GameOptions.RoleTypes? AfterMeetingRole=>null;public virtual void ApplyGameOptions(AmongUs.GameOptions.IGameOptions opt){}
  public virtual void OnReportDeadBody(PlayerControl p,NetworkedPlayerInfo n){}public virtual string GetProgressText(bool comms=false,bool GameLog=false)=>"";public virtual string GetMark(PlayerControl seer,PlayerControl seen=null,bool isForMeeting=false)=>"";
  public virtual string GetLowerText(PlayerControl seer,PlayerControl seen=null,bool isForMeeting=false,bool isForHud=false)=>"";public virtual string GetAbilityButtonText()=>"Vent";public virtual void ReceiveRPC(Hazel.MessageReader r){}public virtual void CheckWinner(GameOverReason reason){}
 }
 public class Sender:IDisposable {public Hazel.MessageWriter Writer=new();public void Dispose(){RoleBase.LastRpc=Writer.Values;}}
 public class MurderInfo {
  public PlayerControl AttemptKiller,AttemptTarget,AppearanceKiller,AppearanceTarget;public bool DoKill=true;
  public bool IsSuicide=>AttemptKiller?.PlayerId==AttemptTarget?.PlayerId;
  public (PlayerControl,PlayerControl) AttemptTuple=>(AttemptKiller,AttemptTarget);
  public (PlayerControl,PlayerControl) AppearanceTuple=>(AppearanceKiller,AppearanceTarget);
  public MurderInfo(PlayerControl k,PlayerControl t,PlayerControl ak=null,PlayerControl at=null){AttemptKiller=k;AttemptTarget=t;AppearanceKiller=ak??k;AppearanceTarget=at??t;}
 }
 public static class CustomRoleManager {
  public static Dictionary<byte,RoleBase> AllActiveRoles=new();public static HashSet<Func<PlayerControl,PlayerControl,bool,string>> MarkOthers=new();public static HashSet<Action<PlayerControl>> OnFixedUpdateOthers=new();
  public static void OnMurderPlayer(PlayerControl k,PlayerControl t){t.Alive=false;}
  public static void OnCheckMurder(PlayerControl k,PlayerControl t,PlayerControl ak,PlayerControl at,bool a,bool b,int n,CustomDeathReason r){t.Alive=false;}
 }
 public static class MeetingVoteManager {public static void ResetVoteManager(byte id){}}
}
namespace TownOfHost.Roles.Core.Interfaces {
 public interface IKiller {bool CanKill=>true;bool UsesDirectKillCooldown=>true;bool OverrideImpVentButton(out string text){text="";return false;}}
 public interface ILNKiller:IKiller {}
 public interface IAdditionalWinner {bool CheckWin(ref CustomRoles winnerRole);}
 public interface IUsePhantomButton {bool IsPhantomRole=>true;bool IsresetAfterKill=>true;void OnClick(ref bool AdjustKillCooldown,ref bool? ResetCooldown);}
}
namespace TownOfHost {
 public enum CustomRoleTypes {Crewmate,Neutral,Impostor}
 public enum CountTypes {Crew}
 public enum CustomDeathReason {Suicide,RunOver}
 public enum GeneralOption {KillCooldown,ImpostorVision,CanVent,TaskAwakening}
 public enum OptionFormat {Seconds,Times,Multiplier,Players,day}
 public enum OptionZeroNotation {Infinity}
 public record NumberRule(float Min,float Max,float Step);
 public class OptionItem {
  public static Dictionary<int,OptionItem> Items=new();public float Value;public Dictionary<string,string> ReplacementDictionary;
  public OptionItem SetParent(OptionItem p)=>this;public OptionItem SetParentRole(CustomRoles r)=>this;
  public int GetInt()=>(int)Value;public float GetFloat()=>Value;public bool GetBool()=>Value!=0;
  public OptionItem SetOptionName(Func<string> name)=>this;public OptionItem SetValueFormat(OptionFormat format)=>this;public OptionItem SetZeroNotation(OptionZeroNotation format)=>this;
  public static OptionItem Create(SimpleRoleInfo i,int o,object key,NumberRule rule,float value,bool flag,OptionItem parent=null){var item=new OptionItem{Value=value};Items.Add(i.ConfigId+o,item);return item;}
 }
 public class IntegerOptionItem:OptionItem {} public class FloatOptionItem:OptionItem {public static OptionItem Create(SimpleRoleInfo i,int o,object key,FloatValueRule rule,float value,bool flag)=>OptionItem.Create(i,o,key,null,value,flag);}
 public static class BooleanOptionItem {public static OptionItem Create(SimpleRoleInfo i,int o,object key,bool value,bool flag,OptionItem parent=null)=>OptionItem.Create(i,o,key,null,value?1:0,flag,parent);public static OptionItem Create(int id,string key,bool value,int tab,bool flag)=>new();}
 public class SoloWinOption {public static Dictionary<CustomRoles,SoloWinOption> AllData=new();public OptionItem OptionWin;public static void Create(SimpleRoleInfo info,int offset,int defo=0){var item=OptionItem.Create(info,offset,"priority",null,defo,false);AllData.Add(info.RoleName,new(){OptionWin=item});}}
 public static class OverrideTasksData {public static void Create(SimpleRoleInfo i,int offset){}}
 public static class RoleAddAddons {public static void Create(SimpleRoleInfo i,int offset){}}
 public static class RoleHelper {public static CustomRoles[] AllRoles=>Array.Empty<CustomRoles>();public static bool IsNeutralKiller(this CustomRoles r)=>false;public static CustomRoleTypes GetCustomRoleTypes(this CustomRoles r)=>r==CustomRoles.Impostor?CustomRoleTypes.Impostor:CustomRoleTypes.Neutral;public static bool IsImpostor(this CustomRoles r)=>r==CustomRoles.Impostor;public static AmongUs.GameOptions.RoleTypes GetRoleTypes(this CustomRoles r)=>AmongUs.GameOptions.RoleTypes.Impostor;}
 public static class CustomRolesHelper {public static CustomRoles[] AllStandardRoles=Array.Empty<CustomRoles>();}
 public static class Event {public static bool CheckRole(CustomRoles r)=>true;}
 public static class NetworkSafety {public const int NameByteLimit=800;}
 public static class Ext {
  public static TaskState GetPlayerTaskState(this PlayerControl p)=>new();public static PlayerControl GetPlayerControl(this byte id)=>PlayerCatch.AllPlayerControls.FirstOrDefault(p=>p.PlayerId==id);
  public static bool IsAlive(this PlayerControl p)=>p?.Alive==true;public static RoleBase GetRoleClass(this PlayerControl p)=>p.Role;public static CustomRoles GetCustomRole(this PlayerControl p)=>p.Role is MuterDummy?CustomRoles.Muter:CustomRoles.Impostor;
  public static int GetClientId(this PlayerControl p)=>p.PlayerId;public static bool IsModClient(this PlayerControl p)=>p.Mod;public static void SetRealKiller(this PlayerControl p,PlayerControl k){}public static void RpcMeetingKill(this PlayerControl p,PlayerControl t){p.Alive=false;}
  public static Vector2 GetTruePosition(this PlayerControl p)=>p.TruePosition;public static void RpcSnapToForced(this PlayerControl p,Vector2 pos,Hazel.SendOption option){p.Snaps.Add(pos);p.transform.position=pos;p.TruePosition=pos;}
  public static void RpcSetRoleDesync(this PlayerControl p,AmongUs.GameOptions.RoleTypes role,int client)=>p.NativeRole=role;public static void MarkDirtySettings(this PlayerControl p)=>p.SettingsMarks++;
  public static void RpcResetAbilityCooldown(this PlayerControl p,bool Sync=false){}public static void SetKillCooldown(this PlayerControl p){}public static void SetVision(this AmongUs.GameOptions.IGameOptions opt,bool imp){}
  public static string GetNameWithRole(this PlayerControl p)=>"player";public static string RemoveHtmlTags(this string t)=>t;public static bool IsSystemMessage(this string t)=>false;
 }
 public class MuterDummy:RoleBase {public MuterDummy(SimpleRoleInfo i,PlayerControl p):base(i,p){}}
 public static class PlayerCatch {public static PlayerControl GetPlayerById(byte id)=>AllPlayerControls.FirstOrDefault(p=>p.PlayerId==id);public static List<PlayerControl> AllPlayerControls=new();public static IEnumerable<PlayerControl> AllAlivePlayerControls=>AllPlayerControls.Where(p=>p.IsAlive());}
 public static class Main {public static Dictionary<byte,float> AllPlayerSpeed=new();public static RealOptions RealOptionsData=new();public const float LagTime=.1f;public static bool DebugVersion;}
 public class TaskState {public int CompletedTasksCount=99;}
 public static class GameStates {public static bool IsInTask=true,IsMeeting,CalledMeeting,InGame=true,IsEnded;}
 public static class AURoleOptions {public static float EngineerCooldown,EngineerInVentMaxTime,PhantomCooldown;}
 public static class Translator {public static string GetString(string key)=>key;}
 public static class Utils {public static void AllPlayerKillFlash(){}public const string AdditionalWinnerMark="win",AdditionalAliveWinnerMark="alive";public static bool IsActive(SystemTypes s)=>false;public static string ColorString(Color c,string t)=>t;public static void SendMessage(string t,byte id){}}
 public static class UtilsRoleText {public static string GetRoleName(CustomRoles r)=>r.ToString();public static Color GetRoleColor(CustomRoles r)=>new();public static string GetRoleColorAndtext(CustomRoles r)=>r.ToString();}
 public static class UtilsGameLog {public static void AddGameLog(string a,string b){}}
 public static class UtilsName {public static string GetPlayerColor(PlayerControl p)=>"player";}
 public static class UtilsNotifyRoles {public static void NotifyRoles(bool OnlyMeName=false,PlayerControl SpecifySeer=null,bool NoCache=false){}}
 public class LateTask {public static int Scheduled;public static Action Last;public LateTask(Action a,float t,string n,bool log=false){Scheduled++;Last=a;}}
 public static class Logger {public static void Info(string m,string t){}public static void Warn(string m,string t){}public static void Error(string m,string t){}}
 public class Achievement {public Achievement(SimpleRoleInfo i,params object[] args){}}
 public static class Achievements {public static void RpcCompleteAchievement(byte id,int a,Achievement b,int c){}}
}
namespace TownOfHost.Attributes {
 public class PluginModuleInitializer:Attribute {} public class GameModuleInitializer:Attribute {}
}
namespace TownOfHost.Patches {
 public static class PetActionManager {public static Dictionary<byte,Action> Handlers=new();public static void Register(byte id,Action a)=>Handlers[id]=a;public static void Unregister(byte id)=>Handlers.Remove(id);}
 public static class CrewModeSwitchGhost {public static void RestoreTaskGhost(PlayerControl p){}}
}
namespace TownOfHost.Modules {
 public class HermitWarp {
  public bool Loaded,OnLadder;public HermitWarp(PlayerControl p){}public void Cancel()=>Loaded=false;public bool Load(){Loaded=true;return true;}public bool UpdateAim()=>false;
  public static Func<Vector2,bool> Floor=p=>MathF.Abs(p.x)<=5&&MathF.Abs(p.y)<=5;
  public static Func<Vector2,bool> Reachable=p=>true;
  public static List<Vector2> Anchors=new(){new(0,0)};
  public static bool IsStandable(Vector2 p)=>Floor(p);public static bool IsReachable(Vector2 p,List<Vector2> a)=>Reachable(p);public static List<Vector2> FloorAnchors(PlayerControl p)=>Anchors;
 }
 public class CustomNetObject {
  public static int Despawned;public PlayerControl PlayerControl=new();public Vector2 Position;
  // クライアントモードの代わり: ClientMode が true の時に作った物は、絵として記録する
  public static bool ClientMode;public static List<(CustomNetObject Item,ClientLook Look,Vector2 Pos)> Drawings=new();public static int EndDraws;
  protected bool Drawn{get;private set;}protected virtual bool ClientDrawn=>false;protected virtual byte ClientViewer=>255;protected virtual void OnDrawn(){}
  public bool DrawAt(ClientLook look,Vector2 pos){if(!Drawn)return false;Drawings.Add((this,look,pos));return true;}
  protected void EndDraw(){EndDraws++;}
  protected void CreateNetObject(Vector2 p){if(ClientMode&&ClientDrawn){Drawn=true;PlayerControl=null;OnDrawn();}else OnCreated();}protected virtual void OnCreated(){}protected virtual void OnCreateFailed(){}protected void SetName(string n){}protected void SetAppearance(int colorId,string skinId="",string hatId="",string petId="",string visorId="",string displayName=null){}protected void SnapToPosition(Vector2 p){Position=p;}public void Despawn()=>Despawned++;
 }
 public static class NameArtLift {public static int ArtLines(string s)=>1;public static string Wrap(string s)=>s;public static bool TryMeasureOffset(PlayerControl p,int lines,out Vector2 offset,out Vector2 size){offset=size=new();return false;}}
}
namespace TownOfHost.Modules.ChatManager {public static class ChatManager {public static void SendMessage(){}public static void OnDisconnectOrDeadPlayer(byte id){}}}
namespace TownOfHost.Roles.Impostor {
 public static class EvilHermit {
  public enum OptionName {HermitAbilityCooldown,HermitUseCount,HermitMinDistance,HermitMaxDistance,HermitWallOnly}
  public static void Shoot(PlayerControl p,TownOfHost.Modules.HermitWarp w,float min,float max,bool walls,string tag){}
  public static string LowerText(PlayerControl p,TownOfHost.Modules.HermitWarp w,PlayerControl seer,PlayerControl seen,bool m,bool uses,string color)=>"";
 }
}
