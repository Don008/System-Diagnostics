check CPU 'CPU sensors' {
 $sample=Read-CpuTelemetry
 if($null -eq $sample.Temperature){
  row 'CPU package / core °C' $sample.Provider UNKNOWN 'CPU-labelled temperature in °C' 'No accessible processor sensor' 'Check the supported OEM sensor provider or an approved running LibreHardwareMonitor or OpenHardwareMonitor instance'
 }else{
  $src=$sample.Provider

  row 'CPU package / core °C' $sample.Temperature INFORMATION 'Review against processor limits' 'Peak of reported CPU sensors' 'Check cooling when close to junction limit'
  if($null -ne $sample.Margin){row 'CPU thermal headroom °C' $sample.Margin $(if($sample.Margin -le 10){'WARNING'}else{'PASS'}) '>10 °C' 'Distance to junction limit' 'Check cooling and load'}
  else{row 'CPU thermal headroom °C' 'Junction limit unavailable' UNKNOWN 'Processor-specific thermal margin' 'Sensor exposes temperature only' 'Review temperature against the processor specification'}
 }
}
