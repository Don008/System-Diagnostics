check Windows 'Installed software registry' {
 $apps=foreach($root in 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall','HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall'){
  if(Test-Path $root){
   Get-ItemProperty "$root\*" | Where-Object {$_.DisplayName -and $_.SystemComponent -ne 1 -and $_.DisplayName -notmatch 'password|secret|token|https?://'} |
    ForEach-Object {("$($_.DisplayName)  $($_.DisplayVersion)" -replace '[\r\n]',' ').Trim()}
  }
 }
 if($apps){row 'Registered applications' (($apps|Sort-Object -Unique) -join [Environment]::NewLine)}
 else{row 'Registered applications' 'No readable registrations' UNKNOWN}
}
inventory CPU Win32_Processor 'Architecture,L2CacheSize,L3CacheSize,SocketDesignation'
inventory CPU Win32_PerfFormattedData_Counters_ProcessorInformation 'Name,ProcessorFrequency,PercentProcessorPerformance,PercentProcessorTime'
inventory RAM Win32_PhysicalMemoryArray 'MemoryDevices,MemoryErrorCorrection,MaxCapacityEx'
check RAM Win32_PhysicalMemory {
 $m=Get-CimInstance Win32_PhysicalMemory
 row 'Unpopulated slots (firmware estimate)' ((Get-CimInstance Win32_PhysicalMemoryArray | Measure-Object MemoryDevices -Sum).Sum-@($m).Count)
 if(@($m | Group-Object Capacity,ConfiguredClockSpeed).Count -gt 1){row 'Mixed capacities or speeds' 'Present' INFORMATION 'Check supported population rules'}
 row 'Physical memory test' 'Offline verification required' 'NOT TESTED' 'N/A' 'N/A' 'Schedule offline diagnostics for suspected memory faults'
}
inventory RAM Win32_PageFileSetting 'InitialSize,MaximumSize'
inventory Storage Win32_DiskPartition 'DiskIndex,Index,Size,Type,BootPartition'
check Storage Get-Volume {row 'Volume health' ((details (Get-Volume) 'DriveLetter,FileSystem,HealthStatus,OperationalStatus') -join ', ')}
check Storage BitLocker {row 'Protection only' ((details (Get-BitLockerVolume) 'MountPoint,ProtectionStatus,VolumeStatus') -join ', ')}
inventory Windows Win32_QuickFixEngineering 'HotFixID,InstalledOn'
inventory Windows Win32_StartupCommand 'Name'
check Windows Win32_PnPSignedDriver {
 $dr=Get-CimInstance Win32_PnPSignedDriver
 row 'Unsigned indicators' (@($dr | Where-Object {$_.IsSigned -eq $false}).Count)
 row 'NIC drivers' ((details ($dr | Where-Object DeviceClass -eq NET) 'DeviceName,DriverVersion,DriverDate') -join ', ')
}
check Windows Services {
 foreach($svc in Get-CimInstance Win32_Service -Filter "Name='RpcSs' OR Name='EventLog' OR Name='Winmgmt'"){
 if($svc.State -ne 'Running' -or $svc.StartMode -eq 'Disabled'){row $svc.Name $svc.State WARNING Running 'Service configuration' 'Review service dependencies'}else{row $svc.Name Running PASS Running}
 }
}
check Windows Minidump {row 'Minidump directory exists' (Test-Path "$env:SystemRoot\Minidump")}
check Windows W32Time {$t=& "$env:SystemRoot\System32\w32tm.exe" /query /status; if($LASTEXITCODE){throw 'unavailable'};row 'Time synchronization' ($t -join ' ')}
check Network Get-NetRoute {row Routes ((details (Get-NetRoute) 'InterfaceIndex,DestinationPrefix,NextHop,RouteMetric') -join ', ')}
check Network Get-NetAdapter {row Duplex ((details (Get-NetAdapter) 'Name,LinkSpeed,FullDuplex,Status') -join ', ')}
