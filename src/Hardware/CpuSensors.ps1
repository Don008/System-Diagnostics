function Read-CpuTelemetry {
 $notes=@()
 foreach($provider in 'LibreHardwareMonitor','OpenHardwareMonitor','Dell DCIM'){
  try {
   if($provider -eq 'Dell DCIM'){
    # CIM_NumericSensor BaseUnits 2 means degrees Celsius. Restrict OEM sensors to explicit CPU labels.
    $devices=Get-CimInstance -Namespace root\dcim\sysman -ClassName DCIM_NumericSensor -OperationTimeoutSec 3 -ErrorAction Stop
    $degrees=foreach($d in $devices){
     if($d.BaseUnits -eq 2 -and $null -ne $d.CurrentReading -and $null -ne $d.UnitModifier -and "$($d.ElementName) $($d.Name)" -match '(CPU|Processor)' -and "$($d.ElementName) $($d.Name)" -notmatch 'Margin|Distance|Ambient|Inlet|Exhaust|VRM|Limit|Threshold|TjMax'){
      [double]$d.CurrentReading * [math]::Pow(10,[int]$d.UnitModifier)
     }
    }
    $margin=$null
   }else{
    $devices=Get-CimInstance -Namespace "root\$provider" -ClassName Sensor -Filter "SensorType='Temperature'" -OperationTimeoutSec 3 -ErrorAction Stop |
       Where-Object {$_.Identifier -match '/[^/]*cpu[^/]*/' -and $null -ne $_.Value}
    $margin=($devices|Where-Object Name -match 'Distance to TjMax'|Measure-Object Value -Minimum).Minimum
    $degrees=$devices|Where-Object {$_.Name -match 'CPU|Package|Core|Tctl|Tdie|CCD' -and $_.Name -notmatch 'Margin|Distance|Ambient|Limit|Threshold|TjMax|VRM'}|ForEach-Object {[double]$_.Value}
   }
   $max=($degrees|Where-Object {$_ -gt 0 -and $_ -lt 150}|Measure-Object -Maximum).Maximum
   if($null -ne $max){return [pscustomobject]@{Provider=$provider;Temperature=$max;Margin=$margin}}
   $notes+="$provider no valid processor reading"
  }catch{
   $reason=if($_.Exception.StatusCode -eq 'AccessDenied' -or $_.Exception.Message -match 'access.+denied'){'access denied'}elseif($_.Exception.StatusCode -eq 'InvalidNamespace' -or $_.Exception.Message -match 'invalid namespace'){'namespace absent'}else{'provider unavailable'}
   $notes+="$provider $reason"
  }
 }
 [pscustomobject]@{Provider=($notes -join ' | ');Temperature=$null;Margin=$null}
}
