function StorageReason($failure){
 if($failure.Exception.StatusCode -eq 'AccessDenied' -or $failure.Exception.Message -match 'access.+denied|0x80070005'){return 'Access denied'}
 if($failure.Exception.StatusCode -in 'InvalidClass','InvalidNamespace','NotSupported'){return 'Provider unavailable or unsupported'}
 return 'Query failed or blocked by controller'
}
check Storage Win32_SCSIController {
 $controllers=Get-CimInstance Win32_SCSIController
 if($controllers){row Win32_SCSIController ((details $controllers 'Name,Status,DriverName') -join "`n")}
 foreach($c in $controllers){
  if($c.Status -in 'Error','Degraded','Pred Fail'){row "Controller $($c.Name)" $c.Status WARNING OK 'Controller or driver fault' 'Inspect controller diagnostics and system events'}
 }
}
check Storage SMART {
 try{
 $sm=Get-CimInstance -Namespace root\wmi -ClassName MSStorageDriver_FailurePredictStatus
 }catch{row 'SMART prediction' (StorageReason $_) UNKNOWN 'Active prediction provider' 'WMI access or storage driver limitation' 'Check approved administrator access and device pass-through support';return}
 if(!$sm){row 'SMART prediction' 'No instances reported' UNKNOWN}
 foreach($d in $sm){
 if($d.Active -eq $false){row $d.InstanceName 'Inactive prediction provider' UNKNOWN}
 elseif($null -eq $d.PredictFailure){row $d.InstanceName $null}
 elseif($d.PredictFailure){row $d.InstanceName 'Failure predicted' CRITICAL 'False' 'Drive degradation' 'Verify backups and inspect immediately'}
 else{row $d.InstanceName 'No failure predicted' INFORMATION 'False'}
 }
}
check Storage AttributedSMART {
 try{
  $raw=Get-CimInstance -Namespace root\wmi -ClassName MSStorageDriver_FailurePredictData
  if(!$raw){return}
  $limits=try{Get-CimInstance -Namespace root\wmi -ClassName MSStorageDriver_FailurePredictThresholds}catch{@()}
  $drives=Get-CimInstance Win32_DiskDrive
  foreach($item in $raw){
   $key=$item.InstanceName -replace '_\d+$',''
   $disk=@($drives|Where-Object {$_.PNPDeviceID -eq $key})
   if($disk.Count -ne 1 -or $item.Active -eq $false){continue}
   $d=$disk[0]
   $data=$item.VendorSpecific
   if($data.Count -ne 512 -or (($data|Measure-Object -Sum).Sum % 256) -ne 0){row "Invalid SMART page $($d.Index)" 'Length or checksum' UNKNOWN;continue}
   $threshold=($limits|Where-Object InstanceName -eq $item.InstanceName|Select-Object -First 1).VendorSpecific
   $table=foreach($i in 0..29){
    $k=2+$i*12
    if(!$data[$k]){continue}
    $n=0L
    for($j=5;$j -ge 0;$j--){$n=256L*$n+$data[$k+5+$j]}
    $t=if($threshold.Count -ge 362 -and $threshold[$k] -eq $data[$k]){[int]$threshold[$k+1]}
    @{id=[int]$data[$k];value=[int]$data[$k+3];thresh=$t;raw=@{value=$n}}
   }
   if($table){
    $obj=@{model_name=$d.Model;serial_number=$d.SerialNumber;firmware_version=$d.FirmwareRevision;user_capacity=@{bytes=$d.Size};ata_smart_attributes=@{table=@($table)}}
    row "PhysicalDrive$($d.Index)" ($obj|ConvertTo-Json -Depth 7 -Compress)
   }
  }
 }catch{row 'ATA SMART page' (StorageReason $_) UNKNOWN}
}
check Storage StorageReliabilityCounter {
 foreach($d in Get-PhysicalDisk){
 try{
 $c=$d | Get-StorageReliabilityCounter
 if($null -eq $c -or !($c|Where-Object {$_.Temperature -gt 0 -or $null -ne $_.Wear -or $null -ne $_.PowerOnHours -or $null -ne $_.ReadErrorsUncorrected -or $null -ne $_.WriteErrorsUncorrected})){row "Reliability $($d.DeviceId)" 'No usable counters' UNKNOWN;continue}
 row "Drive $($d.DeviceId)" (details $c 'Temperature,TemperatureMax,Wear,PowerOnHours,ReadErrorsUncorrected,WriteErrorsUncorrected,ReadLatencyMax,WriteLatencyMax')
 foreach($key in 'ReadErrorsUncorrected','WriteErrorsUncorrected'){
 if($c.$key -gt 0){row "Drive $($d.DeviceId) $key" $c.$key WARNING 0 'Media or path degradation' 'Verify backup and inspect device logs'}
 }
 }catch{row "Reliability $($d.DeviceId)" (StorageReason $_) UNKNOWN 'Readable device counters' 'Access or controller limitation' 'Check privileges and driver support'}
 }
}
check Storage Get-VirtualDisk {
 $v=Get-VirtualDisk
 foreach($disk in $v){
 if($disk.HealthStatus -in 'Warning','Unhealthy'){row "Storage Spaces $($disk.FriendlyName)" $disk.HealthStatus $(if($disk.HealthStatus -eq 'Unhealthy'){'CRITICAL'}else{'WARNING'}) Healthy 'Pool, path or member fault' 'Check redundancy and physical disks'}
 }
 if($v){row 'Virtual disks • physical health separate' ((details $v 'FriendlyName,HealthStatus,OperationalStatus,ResiliencySettingName') -join ', ')}else{row 'Storage Spaces' 'No virtual disks reported'}
}





