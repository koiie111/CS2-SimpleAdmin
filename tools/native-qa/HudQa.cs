using System.Diagnostics;
using System.Text.Json;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Timers;
using CounterStrikeSharp.API.Modules.Memory;
using CounterStrikeSharp.API.Modules.Utils;
public sealed class HudQa : BasePlugin {
 public override string ModuleName=>"SimpleAdmin isolated native QA";
 public override string ModuleVersion=>"1";
 static readonly string QaRoot=Environment.GetEnvironmentVariable("SIMPLEADMIN_NATIVE_QA_ROOT")??"E:/tmp/simpleadmin-hud-native-qa-20261201";
 static readonly string Input=Path.Combine(QaRoot,"command.txt");
 string last=""; bool sampling; long previous; readonly List<double> frames=[]; readonly List<double> intervals=[];
 public override void Load(bool hotReload) {
  Console.WriteLine("SA_NATIVE_QA DRIVER LOADED");
  RegisterListener<Listeners.OnTick>(()=> { if(!sampling)return;long now=Stopwatch.GetTimestamp();if(previous!=0)intervals.Add((now-previous)*1000.0/Stopwatch.Frequency);previous=now;frames.Add(Server.FrameTime*1000.0); });
  AddTimer(.25f,()=>{
   if(!File.Exists(Input))return;
   string text;try{text=File.ReadAllText(Input).Trim();}catch(IOException){return;}if(text==last)return;last=text;
   var parts=text.Split('|',2);if(parts.Length!=2)return;
   if(parts[1]=="bots8") { Server.ExecuteCommand("bot_join_after_player 0; bot_quota_mode normal; bot_quota 8; bot_stop 1; mp_warmup_start; mp_warmup_pausetimer 1");Console.WriteLine("SA_NATIVE_QA BOTS8 REQUESTED");return; }
   if(parts[1]=="sample-start") { frames.Clear();intervals.Clear();previous=0;sampling=true;Console.WriteLine($"SA_NATIVE_QA {parts[0]} SAMPLE START");return; }
   if(parts[1]=="sample-stop") { sampling=false;File.WriteAllText(Path.Combine(QaRoot,parts[0]+".json"),JsonSerializer.Serialize(new{frame_ms=frames,interval_ms=intervals,players=Utilities.GetPlayers().Count,tick=Server.TickCount}));Console.WriteLine($"SA_NATIVE_QA {parts[0]} SAMPLE STOP");return; }
   if(parts[1]=="mode-a") { Server.ExecuteCommand("css_plugins unload CS2-SimpleAdmin_Panorama"); Console.WriteLine($"SA_NATIVE_QA {parts[0]} MODE A");return; }
   if(parts[1]=="mode-b") { Server.ExecuteCommand("css_plugins load CS2-SimpleAdmin_Panorama"); Console.WriteLine($"SA_NATIVE_QA {parts[0]} MODE B");return; }
   if(parts[1]=="spawn") {
    foreach(var path in new[]{"panorama/layout/custom_game/sa_admin.vxml_c","panorama/layout/custom_game/sa_notice.vxml_c"}) {
     var raw=VirtualFunctions.UTIL_CreateEntityByName("custom_hud_layout",-1);if(raw==IntPtr.Zero)throw new InvalidOperationException("no entity");
     var entity=new CCSCustomHudLayout(raw);using var keys=new CEntityKeyValues();keys.SetString("layout",path);keys.SetBool("observable",false);keys.SetVector("origin",0,0,0);entity.DispatchSpawn(keys);
     Console.WriteLine($"SA_NATIVE_QA SPAWN OK {path} entity={entity.Index}");
    }
    return;
   }
   if(parts[1]=="remove") { foreach(var ent in Utilities.FindAllEntitiesByDesignerName<CCSCustomHudLayout>("custom_hud_layout").ToArray())ent.Remove();Console.WriteLine("SA_NATIVE_QA REMOVE OK");return; }
   if(parts[1]=="state") { Console.WriteLine($"SA_NATIVE_QA STATE players={Utilities.GetPlayers().Count} hud_entities={Utilities.FindAllEntitiesByDesignerName<CCSCustomHudLayout>("custom_hud_layout").Count()} tick={Server.TickCount}");return; }
   if(parts[1]=="quit" || parts[1]=="css_plugins list" || parts[1]=="meta list" || parts[1]=="status")Server.ExecuteCommand(parts[1]);
   Console.WriteLine($"SA_NATIVE_QA {parts[0]} DONE");
  },TimerFlags.REPEAT);
 }
}
