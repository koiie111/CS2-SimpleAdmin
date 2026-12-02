using System.Diagnostics;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Extensions;
using CounterStrikeSharp.API.Modules.Timers;
using CS2_SimpleAdmin.Hud;
public sealed class HudDrawQa : BasePlugin {
 public override string ModuleName=>"SimpleAdmin isolated native DRAW QA";
 public override string ModuleVersion=>"1";
 static readonly string Root=Environment.GetEnvironmentVariable("SIMPLEADMIN_NATIVE_QA_ROOT")??"E:/tmp/simpleadmin-hud-native-qa-20261201";
 string last="";bool drawing;int page,targetPages,viewers;string scenario="";int accepted,rejected;
 public override void Load(bool hotReload) {
  Console.WriteLine("SA_NATIVE_DRAW DRIVER LOADED");
  AddTimer(.10f,()=>{
   if(drawing){DrawStep();return;}
   var input=Path.Combine(Root,"draw-command.txt");if(!File.Exists(input))return;
   string text;try{text=File.ReadAllText(input).Trim();}catch(IOException){return;}if(text==last)return;last=text;
   var parts=text.Split('|',2);if(parts.Length!=2)return;
   var hud=HudProviders.Surface;if(hud==null){Console.WriteLine("SA_NATIVE_DRAW NO_PROVIDER");return;}
   if(parts[1]=="metrics"){Console.WriteLine("SA_NATIVE_DRAW METRICS\n"+hud.Describe());return;}
   if(parts[1]=="empty"){hud.CloseAll();hud.ResetMetrics();Console.WriteLine("SA_NATIVE_DRAW EMPTY\n"+hud.Describe());return;}
   if(parts[1]=="close"){hud.CloseAll();Console.WriteLine("SA_NATIVE_DRAW CLOSED\n"+hud.Describe());return;}
   if(parts[1] is "one" or "eight" or "zero-rows"){
    hud.CloseAll();hud.ResetMetrics();viewers=parts[1]=="eight"?8:1;targetPages=parts[1]=="zero-rows"?1:24;scenario=parts[1];page=accepted=rejected=0;drawing=true;
   }
  },TimerFlags.REPEAT);
 }
 void DrawStep(){
  var hud=HudProviders.Surface;if(hud==null){drawing=false;return;}
  var players=Utilities.GetPlayers().Where(p=>p.IsValid&&p.IsBot&&!p.IsHLTV).Take(viewers).ToArray();
  if(players.Length!=viewers){drawing=false;Console.WriteLine($"SA_NATIVE_DRAW INSUFFICIENT_BOTS requested={viewers} actual={players.Length}");return;}
  foreach(var p in players){
   var rows=scenario=="zero-rows"?Array.Empty<HudRow>():Enumerable.Range(0,8).Select(i=>new HudRow($"QA строка {page}/{i}",()=>{},$"Синтетический текст {i} · страница {page}",Danger:i==7,Icon:"info",Summary:false,Notifications:i==0)).ToArray();
   long showStart=Stopwatch.GetTimestamp(),showBefore=GC.GetAllocatedBytesForCurrentThread();
   if(hud.Show(p,"QA Admin "+page,rows,"Изолированный bot fixture",()=>{},compact:page%2==1,home:page%3==0))accepted++;else rejected++;
   if(page==0 && p==players[0])Console.WriteLine($"SA_NATIVE_DRAW FIRST_SHOW scenario={scenario} total_us={Stopwatch.GetElapsedTime(showStart).TotalMicroseconds:F1} allocated={GC.GetAllocatedBytesForCurrentThread()-showBefore}");
   if(page%4==0)hud.Notice(p,"QA notice · "+page);
  }
  page++;if(page>=targetPages){drawing=false;Console.WriteLine($"SA_NATIVE_DRAW RESULT scenario={scenario} viewers={players.Length} pages={page} accepted={accepted} rejected={rejected}\n"+hud.Describe());Console.WriteLine($"SA_NATIVE_DRAW CAPTURE_BEFORE_CLOSE count={Captures()}");hud.CloseAll();Console.WriteLine($"SA_NATIVE_DRAW CAPTURE_AFTER_CLOSE count={Captures()}");Console.WriteLine("SA_NATIVE_DRAW AFTER_CLOSE\n"+hud.Describe());}
 }
 static int Captures() => Utilities.FindAllEntitiesByDesignerName<CCSCustomHudLayout>("custom_hud_layout").Where(e=>e.IsValid).Sum(e=>Utilities.GetPlayers().Count(p=>p.IsValid&&p.IsBot&&p.Slot<e.PlayerLayoutStates.Count&&e.IsInputCaptureEnabled(p)));
 public override void Unload(bool hotReload){HudProviders.Surface?.CloseAll();}
}
