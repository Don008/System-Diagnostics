check Performance Win32_PerfFormattedData_PerfProc_Process {
 $all=Get-CimInstance Win32_PerfFormattedData_PerfProc_Process | Where-Object {$_.Name -notin 'Idle','_Total'}
 foreach($key in 'PercentProcessorTime','WorkingSetPrivate','IODataBytesPersec'){
 row "Top processes • $key" ((details ($all | Sort-Object $key -Descending | Select-Object -First 10) "Name,IDProcess,$key") -join "`n")
 }
}
check GPU Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine {
 $g=Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine
 row 'Top GPU engines by PID' ((details ($g | Sort-Object UtilizationPercentage -Descending | Select-Object -First 10) 'Name,UtilizationPercentage') -join "`n")
}
