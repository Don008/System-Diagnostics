inventory Storage Win32_DiskDrive 'Index,Manufacturer,Model,SerialNumber,FirmwareRevision,InterfaceType,Size,Status'
check Storage Get-PhysicalDisk {
 foreach($d in Get-PhysicalDisk){
 row $d.FriendlyName (details $d 'DeviceId,SerialNumber,FirmwareVersion,MediaType,BusType,Size,PhysicalLocation,OperationalStatus')
 switch($d.HealthStatus){
 Healthy {row "OS disk health • $($d.DeviceId)" Healthy INFORMATION Healthy}
 Unhealthy {row "OS disk health • $($d.DeviceId)" Unhealthy CRITICAL Healthy 'Disk or path fault' 'Verify backup and inspect drive'}
 Warning {row "OS disk health • $($d.DeviceId)" Warning WARNING Healthy 'Storage warning' 'Inspect controller logs'}
 default {row 'Disk health' $null}
 }
 }
}
check Storage Win32_LogicalDisk {
 foreach($d in Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3'){
 row $d.DeviceID (details $d 'FileSystem,Size,FreeSpace')
 if($d.Size -and $null -ne $d.FreeSpace -and $d.FreeSpace/$d.Size -lt 0.1){row "$($d.DeviceID) free %" ([math]::Round(100*$d.FreeSpace/$d.Size,2)) WARNING '>=10%' 'Low free space' 'Review storage allocation'}
 }
}
inventory Storage Win32_PerfFormattedData_PerfDisk_PhysicalDisk 'Name,CurrentDiskQueueLength,DiskReadBytesPersec,DiskWriteBytesPersec'
