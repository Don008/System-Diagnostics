inventory Hardware Win32_ComputerSystem 'Manufacturer,Model,Domain,HypervisorPresent,TotalPhysicalMemory'
inventory Hardware Win32_BaseBoard 'Manufacturer,Product,Version'
inventory Hardware Win32_BIOS 'SerialNumber,SMBIOSBIOSVersion'
check Windows Win32_OperatingSystem {
 $os=Get-CimInstance Win32_OperatingSystem
 row 'OS / build / uptime' "$($os.Caption) • $($os.BuildNumber) • $([math]::Round(((Get-Date)-$os.LastBootUpTime).TotalHours,1)) h"
 row 'Available RAM (MiB)' ([math]::Round($os.FreePhysicalMemory/1024))
}
inventory CPU Win32_Processor 'Name,NumberOfCores,NumberOfLogicalProcessors,LoadPercentage,CurrentClockSpeed,MaxClockSpeed'
inventory RAM Win32_PhysicalMemory 'DeviceLocator,Capacity,Manufacturer,SerialNumber,Speed,ConfiguredClockSpeed,DataWidth,TotalWidth'
inventory RAM Win32_PerfFormattedData_PerfOS_Memory 'AvailableMBytes,CommittedBytes,CommitLimit,PagesPersec'
inventory RAM Win32_PageFileUsage 'AllocatedBaseSize,CurrentUsage,PeakUsage'
check GPU Win32_VideoController {
 foreach($v in Get-CimInstance Win32_VideoController){
 $kind=if($v.Name -match 'Remote|Hyper-V|Virtual|VMware|Citrix|Indirect'){'Virtual / remote'}else{'Display adapter'}
 row "$kind • $($v.Name)" (details $v 'PNPDeviceID,DriverVersion,AdapterRAM,ConfigManagerErrorCode')

 }
}
