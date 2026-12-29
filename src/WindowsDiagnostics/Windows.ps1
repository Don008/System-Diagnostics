check Windows Win32_Service {
 $bad=Get-CimInstance Win32_Service -Filter "StartMode='Auto' AND State='Stopped'" | Where-Object {$null -ne $_.ExitCode -and $_.ExitCode -notin 0,1077}
 if(!$bad){row 'Auto service exit errors' 0 PASS 0}
 foreach($svc in $bad){
 $value=details $svc 'Name,DisplayName,State,ExitCode'
 if($svc.Name -eq 'MapsBroker' -and $svc.ExitCode -eq 50){
 row 'Optional maps service unavailable' $value INFORMATION 'Feature dependent' 'Requested operation unsupported' 'Check whether offline maps are required and supported on this build'
 }else{row "Stopped automatic service • $($svc.Name)" $value WARNING 'No service errors' 'Startup failure or dependency' 'Review service events and required role'}
 }
}
check Windows Win32_PnPEntity {
 $devices=Get-CimInstance Win32_PnPEntity -Filter "ConfigManagerErrorCode <> 0 OR PNPClass='Display'"
 if(!($devices|Where-Object {$_.ConfigManagerErrorCode -notin 0,22})){row 'No active device errors reported' 0 PASS 0}
 foreach($d in $devices){
 $part='Windows';$kind='Device'
 if($d.PNPClass -eq 'Display'){
 $part='GPU'
 $kind=if($d.DeviceID -like 'PCI\VEN_10DE*'){'NVIDIA PCI'}elseif($d.DeviceID -like 'PCI\*'){'PCI display'}else{'Virtual or non-PCI display'}
 }
 $v=details $d 'DeviceID,Status,ConfigManagerErrorCode'
 $label="$kind • $($d.Name) • $($d.DeviceID)"
 switch($d.ConfigManagerErrorCode){
 0 {row $label $v $(if($kind -like 'Virtual*'){'INFORMATION'}else{'PASS'}) 'Code 0'}
 22 {row "Disabled • $label" $v INFORMATION 'Policy dependent' 'Disabled in Windows' 'Confirm whether this adapter is required. Check the intended configuration before any change'}
 43 {row "Device stopped • $label" $v CRITICAL 'Code 0' 'Driver or hardware malfunction' 'Check driver history, firmware and independent device diagnostics'}
 default {row $label $v $(if($null -eq $d.ConfigManagerErrorCode){'UNKNOWN'}else{'WARNING'}) 'Code 0' 'Device configuration or driver problem' 'Inspect the device status and vendor documentation'}
 }
 }
}
check Windows Registry {
 $p=(Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending') -or (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired')
 row 'CBS / update reboot pending' $p
}
