$ErrorActionPreference='Stop'
if($cpu){
 $t=Get-CimInstance -Namespace root\LibreHardwareMonitor -ClassName Sensor -Filter "SensorType='Temperature'" | Where-Object {$_.Identifier -match 'cpu' -and $_.Name -match 'Core|Package|Tctl|Tdie' -and $null -ne $_.Value}
 $margin=$t | Where-Object Name -match 'Distance to TjMax'
 if($margin -and ($margin | Measure-Object Value -Minimum).Minimum -le 10){throw 'CPU thermal margin'}
 $t=$t | Where-Object Name -notmatch 'Distance|Margin'
 if($t | Where-Object Value -le 0){throw "Invalid sensor"}
 $max=($t | Measure-Object Value -Maximum).Maximum
 if(!$max -or $max -ge $limit){throw 'Temperature'}
}
if($drive){
 $d=Get-Partition -DriveLetter $drive | Get-Disk
 $v=Get-Volume -DriveLetter $drive
 $pd=@(Get-PhysicalDisk | Where-Object {$_.DeviceId -eq $d.Number -and $_.SerialNumber -and $_.SerialNumber.Trim() -eq $d.SerialNumber.Trim()})
 if($pd.Count -ne 1 -or $d.BusType -notin 'NVMe','SATA','ATA' -or $d.HealthStatus -ne 'Healthy' -or $pd[0].HealthStatus -ne 'Healthy' -or $v.HealthStatus -ne 'Healthy'){throw 'Disk guard'}
 $predict=@(Get-CimInstance -Namespace root\wmi -ClassName MSStorageDriver_FailurePredictStatus)
 if($predict.Count -ne 1 -or $predict[0].PredictFailure -ne $false -or ($predict | Where-Object PredictFailure) -or @(Get-Disk).Count -ne 1){throw 'SMART unknown or failed'}
 $r=$pd[0] | Get-StorageReliabilityCounter
 if($r.Temperature -le 0 -or $r.Temperature -ge 55 -or $null -eq $r.ReadErrorsUncorrected -or $null -eq $r.WriteErrorsUncorrected -or $r.ReadErrorsUncorrected -or $r.WriteErrorsUncorrected){throw 'Disk counters'}
}
$bad=try{Get-WinEvent -FilterHashtable @{LogName='System';Level=1,2,3;StartTime=$since} -MaxEvents 100 | Where-Object ProviderName -match 'WHEA|Disk|Ntfs|storport|stornvme|Display|nvlddmkm'}catch{if($_.FullyQualifiedErrorId -notlike 'NoMatchingEventsFound*'){throw}}
if($bad){throw 'Hardware event'}
'OK'
