# Fixture providers shadow Windows cmdlets only within this script.
$ErrorActionPreference='Stop'
function Get-CimInstance($ClassName,$Namespace) {
 switch($ClassName){
  'Win32_DiskDrive' {[pscustomobject]@{PNPDeviceID='unit';Index=0;Model='CT1000BX500SSD1';SerialNumber='fixture'}}
  'MSStorageDriver_FailurePredictData' {
    $bytes=[byte[]]::new(512)
    $bytes[2]=202;$bytes[7]=100;$bytes[14]=173;$bytes[19]=52;$bytes[20]=18
    $bytes[511]=[byte](512-202-100-173-52-18+256)
    if($script:corrupt){$bytes[7]=99}
    [pscustomobject]@{InstanceName='unit_0';Active=$true;VendorSpecific=$bytes}
  }
  'MSStorageDriver_FailurePredictThresholds' {
    $limits=[byte[]]::new(512);$limits[2]=202;$limits[3]=1
    [pscustomobject]@{InstanceName='unit_0';VendorSpecific=$limits}
  }
 }
}
function Get-PhysicalDisk {}
function Get-VirtualDisk {}
foreach($corrupt in $false,$true){
 . "$PSScriptRoot/../src/Core/Common.ps1"
 . "$PSScriptRoot/../src/Storage/Reliability.ps1"
 $r=$rows|Where-Object Source -eq 'AttributedSMART'
 if($corrupt){
  if($r.Issue -notlike 'Invalid SMART page*'){throw 'Damaged ATA page not rejected'}
 }else{
  $a=($r.Value|ConvertFrom-Json).ata_smart_attributes.table
  if($a[0].id -ne 202 -or $a[0].value -ne 0 -or $a[0].thresh -ne 1 -or $a[0].raw.value -ne 100 -or $a[1].raw.value -ne 4660){throw 'ATA page mismatch'}
 }
}
'PASS provider mapping, SMART raw/normalized/threshold decoding and damaged page rejection'

