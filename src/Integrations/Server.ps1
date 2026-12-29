check Hardware Hyper-V {
 $os=Get-CimInstance Win32_OperatingSystem
 row 'Server OS' ($os.ProductType -ne 1)
 $svc=Get-Service vmms -ErrorAction SilentlyContinue
 if($svc){
 row 'Hyper-V management service' $svc.Status
 foreach($vm in Get-VM){
 row "VM • $($vm.Name)" (details $vm 'State,Status,CPUUsage,MemoryAssigned,MemoryDemand,MemoryStatus,Uptime')
 foreach($snap in Get-VMSnapshot -VM $vm){row "Checkpoint age days • $($vm.Name)" ([math]::Floor(((Get-Date)-$snap.CreationTime).TotalDays))}
 foreach($disk in Get-VMHardDiskDrive -VM $vm){
 if($disk.Path -match '^[A-Za-z]:\\'){row "Local virtual disk • $($vm.Name)" (details (Get-VHD -Path $disk.Path) 'VhdType,Size,FileSize')}
 }
 }
 }else{row 'Hyper-V management service' 'Not detected'}
}
inventory Hardware Win32_Fan 'Name,Status,DesiredSpeed'
inventory Hardware Win32_TemperatureProbe 'Name,Status,CurrentReading'
inventory Hardware Win32_Battery 'Name,Status,BatteryStatus,EstimatedChargeRemaining'
inventory Hardware Win32_SystemEnclosure 'SMBIOSAssetTag,ChassisTypes,PowerSupplyState,ThermalState'

check Hardware PowerSupply {
 row 'PSU' ((details (Get-CimInstance -Namespace root\wmi -ClassName CIM_PowerSupply) 'Name,Status,TotalOutputPower') -join ', ')
}
