function signature($e){
 # Only selected provider fields. Never export complete messages or command lines.
 try{
 $v=$e.Properties.Value
 $detail=switch("$($e.ProviderName)/$($e.Id)"){
 'Service Control Manager/7009' {"$($v[1]) • timeout $($v[0]) ms"}
 'Service Control Manager/7000' {"$($v[0]) • $($v[1])"}
 'Service Control Manager/7023' {"$($v[0]) • $($v[1])"}
 'Service Control Manager/7043' {"$($v[0])"}
 'Microsoft-Windows-WindowsUpdateClient/20' {"$($v[1]) • 0x$('{0:X8}' -f [int]$v[0])"}
 'Application Error/1000' {"$([IO.Path]::GetFileName([string]$v[0])) • module $([IO.Path]::GetFileName([string]$v[3])) • exception $($v[6])"}
 'Microsoft-Windows-DNS-Client/8018' {if($e.Message -match 'refused the update'){'DNS registration refused'}else{'DNS registration failed'}}
 default {
 if($e.ProviderName -match 'WHEA' -and $e.Message -match 'fatal hardware error'){'Fatal hardware error reported'}
 elseif($e.ProviderName -match 'nvlddmkm' -and $e.Message -match 'Xid\D{0,10}(\d+)'){"Xid $($Matches[1])"}
 }
 }
 if($detail -and $detail.Length -le 220 -and $detail -notmatch 'password|token|secret|recovery|https?://'){return $detail}
 }catch{}
 return 'See local record'
}
foreach($log in 'System','Application'){
 check Events "$log • $days days" {
 $events=try{Get-WinEvent -FilterHashtable @{LogName=$log;StartTime=(Get-Date).AddDays(-$days);Level=1,2,3} -MaxEvents 3000}catch{if($_.FullyQualifiedErrorId -notlike 'NoMatchingEventsFound*'){throw}}
 if(@($events).Count -ge 3000){row 'History capped at 3000 records' 'Partial' UNKNOWN}
 $extra=try{Get-WinEvent -FilterHashtable @{LogName=$log;Level=4;StartTime=(Get-Date).AddDays(-$days);ProviderName=$(if($log -eq 'Application'){'Windows Error Reporting'}else{'Microsoft-Windows-MemoryDiagnostics-Results'})} -MaxEvents 200}catch{if($_.FullyQualifiedErrorId -notlike 'NoMatchingEventsFound*'){row 'Supplemental provider unavailable' $null}}
 if(@($extra).Count -ge 200){row 'Supplemental history capped' 'Partial' UNKNOWN}
 $groups=@($events)+@($extra) | Where-Object {$_ -and ($_.Level -eq 1 -or $_.ProviderName -match 'WHEA|Disk|Ntfs|StorPort|storahci|stornvme|Kernel-Power|BugCheck|WER-SystemError|Service Control Manager|Application Error|Windows Error Reporting|Display|nvlddmkm|MemoryDiagnostics|Resource-Exhaustion|Hyper-V|WindowsUpdate|Tcpip|NDIS|DNS.Client|Kernel-Processor-Power|NetworkProfile')} | Group-Object ProviderName,Id,Level,{signature $_}
 if(!$groups){row 'Matching records in inspected range' 0}
 foreach($g in $groups){
 $a=$g.Group[0];$b=$g.Group[-1];$info=signature $a
 $severity=if($a.Level -le 2 -or ($g.Count -ge 3 -and $a.Level -eq 3)){'WARNING'}else{'INFORMATION'}
 $cause='Historical event. Root cause unconfirmed'
 $action="Inspect $log record $($a.RecordId) and adjacent events"
 switch -Regex ("$($a.ProviderName)/$($a.Id)"){
 'Service Control Manager/7023$' {$cause='Service ended with an error';$action='Match the exit code to the current service state and required features'
 if($info -match 'Downloaded Maps Manager • %%50$'){$severity='INFORMATION';$cause='Optional maps operation unsupported'}}
 'Service Control Manager/70(00|09)$' {$cause='Startup or timeout. Related records may describe one incident';$action='Match service name and timestamp, then check dependencies and current version'}
 'Service Control Manager/7043$' {$cause='Preshutdown processing delayed';$action='Compare servicing activity and shutdown times before changing anything'}
 'WindowsUpdateClient/20$' {$cause=if($info -match '80073D02'){'Package resources in use'}elseif($info -match '80240016'){'Installation busy or pending restart'}else{'Update installation failed'};$action='Check later success for this exact package and review pending servicing'}
 'DNS-Client/8018$' {$cause='Dynamic registration policy or zone permissions. Resolution may still work';$action='Verify authoritative DNS record and registration ownership with the DNS administrator'}
 'Application Error/1000$' {$cause='Application fault. A module name alone cannot identify the underlying defect';$action='Compare crash times with WER, driver changes and application versions'}
 'WHEA|MemoryDiagnostics' {$cause='Possible hardware, memory or firmware error';$action='Review the error record and OEM diagnostics. Schedule offline verification';if($info -eq 'Fatal hardware error reported'){$severity='CRITICAL'}}
 'Disk|StorPort|Ntfs|stornvme|storahci' {$cause='Media, controller or storage path';$action='Verify backup and correlate device identity with controller and SMART logs'}
 'Display|nvlddmkm' {$cause='Graphics driver or adapter instability';$action='Check PCI identity, driver resets, power and thermal history'}
 }
 row "$($a.ProviderName) • ID $($a.Id) • $info" "Level $($a.Level) • count $($g.Count) • first $($b.TimeCreated) • last $($a.TimeCreated) • records $($b.RecordId)–$($a.RecordId)" $severity 'Review recurrence' $cause $action
 }
 }
}
