param([ValidateSet('A','B')][string]$Mode,[string]$QaRoot='E:/tmp/simpleadmin-hud-native-qa-20261201',[string]$Baseline='E:/codex-worktrees/simpleadmin-hud-native-baseline',[string]$Candidate='E:/codex-worktrees/simpleadmin-hud-preview',[int]$Samples=3,[int]$Seconds=8,[switch]$NativeEntityCheck,[ValidateSet(0,8)][int]$Bots=0,[switch]$DrawFixture)
$ErrorActionPreference='Stop'
$run=if($Bots -eq 0){$Mode}else{"${Mode}bots$Bots"}
$css="$QaRoot/run/game/csgo/addons/counterstrikesharp";$repo=if($Mode -eq 'A'){$Baseline}else{$Candidate}
$active=Get-CimInstance Win32_Process | Where-Object {$_.ExecutablePath -eq "$QaRoot/run/game/bin/win64/cs2.exe".Replace('/','\')}
if($active){throw 'QA runtime still running; stop the recorded owned PID first'}
Copy-Item "$repo/CS2-SimpleAdmin/bin/Release/net10.0/*" "$css/plugins/CS2-SimpleAdmin" -Recurse -Force
Copy-Item "$repo/CS2-SimpleAdminApi/bin/Release/net10.0/CS2-SimpleAdminApi.dll" "$css/shared/CS2-SimpleAdminApi/CS2-SimpleAdminApi.dll" -Force
$funTarget=if($Mode -eq 'A'){'net8.0'}else{'net10.0'}
Copy-Item "$repo/Modules/CS2-SimpleAdmin_FunCommands/CS2-SimpleAdmin_FunCommands/bin/Release/$funTarget/*" "$css/plugins/CS2-SimpleAdmin_FunCommands" -Recurse -Force
$provider="$css/plugins/CS2-SimpleAdmin_Panorama/CS2-SimpleAdmin_Panorama.dll"
if($Mode -eq 'A'){if(Test-Path $provider){Move-Item $provider "$provider.disabled" -Force}}else{Copy-Item "$Candidate/Modules/CS2-SimpleAdmin_Panorama/bin/Release/net10.0/CS2-SimpleAdmin_Panorama.dll" $provider -Force}
$drawDll="$css/plugins/HudDrawQa/HudDrawQa.dll"
if($Mode -eq 'A'){if(Test-Path $drawDll){Move-Item $drawDll "$drawDll.disabled" -Force}}elseif($DrawFixture){New-Item -ItemType Directory -Force "$css/plugins/HudDrawQa" | Out-Null;Copy-Item "$Candidate/tools/native-draw-qa/bin/Release/net10.0/HudDrawQa.dll" $drawDll -Force;Copy-Item "$Candidate/tools/native-draw-qa/bin/Release/net10.0/HudDrawQa.deps.json" "$css/plugins/HudDrawQa/HudDrawQa.deps.json" -Force}
Get-FileHash "$css/plugins/CS2-SimpleAdmin/CS2-SimpleAdmin.dll","$css/plugins/CS2-SimpleAdmin_FunCommands/CS2-SimpleAdmin_FunCommands.dll","$css/shared/CS2-SimpleAdminApi/CS2-SimpleAdminApi.dll" | Select-Object Path,Hash | ConvertTo-Json | Set-Content "$QaRoot/ab-$run-dll-hashes.json"
if(Test-Path $provider){Get-FileHash $provider | Select-Object Path,Hash | ConvertTo-Json | Set-Content "$QaRoot/ab-$run-provider-hash.json"}
[IO.File]::WriteAllText("$QaRoot/draw-command.txt",'')
@{DatabaseConfig=@{DatabaseType='SQLite';SqliteFilePath="hud-qa-$Mode.sqlite"};MenuConfig=@{MenuType=$(if($Mode -eq 'A'){'selectable'}else{'panorama'})};HudSite=@{Enabled=$false};EnableUpdateCheck=$false;EnableMetrics=$false;ServerChatExport=@{Enabled=$false}} | ConvertTo-Json -Depth 8 | Set-Content "$css/configs/plugins/CS2-SimpleAdmin/CS2-SimpleAdmin.json"
[IO.File]::WriteAllText("$QaRoot/command.txt",'')
$bin="$QaRoot/run/game/bin/win64";$log="$QaRoot/ab-$run-out.log"
$process=Start-Process "$bin/cs2.exe" -WorkingDirectory $bin -WindowStyle Hidden -PassThru -RedirectStandardOutput $log -RedirectStandardError "$QaRoot/ab-$run-error.log" -ArgumentList @('-dedicated','-nosteam','-insecure','-condebug','-console','-dev','-ip','127.0.0.1','-port','27989','+sv_lan','1','+sv_hibernate_when_empty','0','+bot_quota','0','+map','de_dust2')
$process.Id | Set-Content "$QaRoot/dedicated.pid"
function Send-Qa([string]$id,[string]$command){[IO.File]::WriteAllText("$QaRoot/command.tmp","$id|$command");Move-Item "$QaRoot/command.tmp" "$QaRoot/command.txt" -Force}
try{
 for($i=0;$i -lt 100;$i++){if($process.HasExited){throw 'Server exited'};if((Test-Path $log) -and (Select-String -Quiet -SimpleMatch '64 player server started' $log)){break};Start-Sleep -Milliseconds 250}
 Start-Sleep -Seconds 10
 if($Bots -eq 8){Send-Qa "$run-bots" 'bots8';Start-Sleep -Seconds 5}
 Send-Qa "$run-state" 'state';Start-Sleep -Seconds 1
 $rows=@()
 for($n=1;$n -le $Samples;$n++){
  Send-Qa "$run-$n-start" 'sample-start';Start-Sleep -Milliseconds 500
  $process.Refresh();$cpu=$process.TotalProcessorTime.TotalSeconds;$wall=[Diagnostics.Stopwatch]::StartNew()
  Start-Sleep -Seconds $Seconds
  $process.Refresh();$row=@{mode=$Mode;sample=$n;cpu_seconds=$process.TotalProcessorTime.TotalSeconds-$cpu;wall_seconds=$wall.Elapsed.TotalSeconds;private_bytes=$process.PrivateMemorySize64};$rows+=$row
  Send-Qa "$run-$n" 'sample-stop';Start-Sleep -Milliseconds 500
  Write-Output ($row|ConvertTo-Json -Compress)
 }
 if($Samples -gt 0){$rows|ConvertTo-Json|Set-Content "$QaRoot/ab-$run-cpu.json"}
 if($DrawFixture){
  foreach($scenario in @('empty','metrics','zero-rows','one','eight','close','metrics')){[IO.File]::WriteAllText("$QaRoot/draw-command.tmp","$scenario|$scenario");Move-Item "$QaRoot/draw-command.tmp" "$QaRoot/draw-command.txt" -Force;Start-Sleep -Seconds $(if($scenario -in @('one','eight')){4}else{1})}
 }
 if($NativeEntityCheck){Send-Qa 'native-spawn' 'spawn';Start-Sleep -Seconds 1;Send-Qa 'native-state' 'state';Start-Sleep -Seconds 1;Send-Qa 'native-remove' 'remove';Start-Sleep -Seconds 1;Send-Qa 'native-clean' 'state';Start-Sleep -Seconds 1}
}finally{
 Send-Qa "$Mode-quit" 'quit';Start-Sleep -Seconds 1;$process.Refresh();if(-not $process.HasExited){$owned=Get-CimInstance Win32_Process -Filter "ProcessId=$($process.Id)";if($owned.ExecutablePath -eq "$QaRoot/run/game/bin/win64/cs2.exe".Replace('/','\')){Stop-Process -Id $process.Id}}
}
