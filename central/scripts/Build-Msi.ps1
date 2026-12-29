param([Parameter(Mandatory)][string]$AgentPath)
$ErrorActionPreference='Stop'
$exe=Get-Item -LiteralPath $AgentPath
$out=(New-Item -ItemType Directory -Path "$PSScriptRoot/../dist" -Force).FullName
$filename='Diagnostics-Agent.msi'
$idsFile="$PSScriptRoot/../private/msi-ids.json"
if(!(Test-Path $idsFile)){
 $null=New-Item -ItemType Directory -Force "$PSScriptRoot/../private"
 @{product=[guid]::NewGuid();upgrade=[guid]::NewGuid();component=[guid]::NewGuid()}|ConvertTo-Json|Set-Content $idsFile
}
$ids=Get-Content $idsFile -Raw|ConvertFrom-Json
$work=(New-Item -ItemType Directory -Path "$out/$([guid]::NewGuid())").FullName
$msi="$work/Diagnostics-Agent.msi"
Push-Location $work
try{
 @"
.OPTION EXPLICIT
.Set CabinetNameTemplate=agent.cab
.Set DiskDirectoryTemplate=.
.Set MaxDiskSize=0
.Set Cabinet=on
.Set Compress=off
"$($exe.FullName)" AgentFile
"@ | Set-Content .\agent.ddf -Encoding ascii
 & "$env:SystemRoot/System32/makecab.exe" /F agent.ddf | Out-Null
 if($LASTEXITCODE -or !(Test-Path agent.cab)){throw 'CAB creation failed'}
 $i=New-Object -ComObject WindowsInstaller.Installer
 function Invoke-InstallerMethod($obj,$name,[object[]]$values){$obj.GetType().InvokeMember($name,'InvokeMethod',$null,$obj,$values)}
 $db=Invoke-InstallerMethod $i OpenDatabase @($msi,3)
 function Invoke-InstallerQuery($sql,$record=$null){
   try{$v=Invoke-InstallerMethod $db OpenView @($sql);Invoke-InstallerMethod $v Execute @($record);Invoke-InstallerMethod $v Close @()}
   catch{throw "MSI SQL failed $sql $_"}
 }
 function New-InstallerTable($name,$columns,$pk){
   $def=($columns.Split(',')|ForEach-Object {$a=$_.Trim().Split(' ',2);('`{0}` {1}' -f $a[0],$a[1])}) -join ','
   Invoke-InstallerQuery ('CREATE TABLE `{0}` ({1} PRIMARY KEY {2})' -f $name,$def,$pk)
 }
 function Add-InstallerRow($name,[object[]]$data){
   $t=Invoke-InstallerMethod $db OpenView @(('SELECT * FROM `{0}`' -f $name))
   Invoke-InstallerMethod $t Execute @($null)
   $r=Invoke-InstallerMethod $i CreateRecord @($data.Count)
   for($n=0;$n -lt $data.Count;$n++){if($null -ne $data[$n]){$r.GetType().InvokeMember('StringData','SetProperty',$null,$r,@(($n+1),[string]$data[$n]))}}
   Invoke-InstallerMethod $t Modify @(1,$r)
   Invoke-InstallerMethod $t Close @()
 }
 New-InstallerTable Property 'Property CHAR(72) NOT NULL,Value CHAR(0) NOT NULL LOCALIZABLE' '`Property`'
 $properties=@{ProductCode=([guid]$ids.product).ToString('B').ToUpperInvariant();Manufacturer='System Diagnostics';ProductName='System Diagnostics Central Agent';ProductLanguage='1033';ProductVersion='1.0.0';ALLUSERS='1';UpgradeCode=([guid]$ids.upgrade).ToString('B').ToUpperInvariant()}
 $version=$exe.VersionInfo.FileVersion
 $properties.REBOOT="ReallySuppress"
 $properties.ProductVersion=([version]$version).ToString(3)
 foreach($k in $properties.Keys){Add-InstallerRow Property @($k,$properties[$k])}
 New-InstallerTable Directory 'Directory CHAR(72) NOT NULL,Directory_Parent CHAR(72),DefaultDir CHAR(255) NOT NULL LOCALIZABLE' '`Directory`'
 Add-InstallerRow Directory @('TARGETDIR',$null,'SourceDir')
 Add-InstallerRow Directory @('ProgramFiles64Folder','TARGETDIR','.')
 Add-InstallerRow Directory @('INSTALLDIR','ProgramFiles64Folder','DIAGAGT|Diagnostics Central Agent')
 New-InstallerTable Component 'Component CHAR(72) NOT NULL,ComponentId CHAR(38),Directory_ CHAR(72) NOT NULL,Attributes SHORT NOT NULL,Condition CHAR(255),KeyPath CHAR(72)' '`Component`'
 Add-InstallerRow Component @('AgentComponent',([guid]$ids.component).ToString('B').ToUpperInvariant(),'INSTALLDIR',256,$null,'AgentFile')
 New-InstallerTable Feature 'Feature CHAR(38) NOT NULL,Feature_Parent CHAR(38),Title CHAR(64) LOCALIZABLE,Description CHAR(255) LOCALIZABLE,Display SHORT,Level SHORT NOT NULL,Directory_ CHAR(72),Attributes SHORT NOT NULL' '`Feature`'
 Add-InstallerRow Feature @('Agent',$null,'Diagnostic Agent',$null,1,1,'INSTALLDIR',0)
 New-InstallerTable FeatureComponents 'Feature_ CHAR(38) NOT NULL,Component_ CHAR(72) NOT NULL' '`Feature_`,`Component_`'
 Add-InstallerRow FeatureComponents @('Agent','AgentComponent')
 New-InstallerTable File 'File CHAR(72) NOT NULL,Component_ CHAR(72) NOT NULL,FileName CHAR(255) NOT NULL LOCALIZABLE,FileSize LONG NOT NULL,Version CHAR(72),Language CHAR(20),Attributes SHORT,Sequence SHORT NOT NULL' '`File`'
 Add-InstallerRow File @('AgentFile','AgentComponent','DIAGAGT.EXE|Diagnostics-Agent.exe',$exe.Length,$version,$null,16384,1)
 New-InstallerTable Media 'DiskId SHORT NOT NULL,LastSequence SHORT NOT NULL,DiskPrompt CHAR(64) LOCALIZABLE,Cabinet CHAR(255),VolumeLabel CHAR(32),Source CHAR(72)' '`DiskId`'
 Add-InstallerRow Media @(1,1,$null,'#agent.cab',$null,$null)
 New-InstallerTable InstallExecuteSequence 'Action CHAR(72) NOT NULL,Condition CHAR(255),Sequence SHORT' '`Action`'
  New-InstallerTable CustomAction 'Action CHAR(72) NOT NULL,Type SHORT NOT NULL,Source CHAR(72),Target CHAR(255)' '`Action`'
  Add-InstallerRow CustomAction @('SetupComputer',3602,'AgentFile','--msi-setup')
  Add-InstallerRow CustomAction @('RemoveComputer',3090,'AgentFile','--msi-remove')
  Add-InstallerRow InstallExecuteSequence @('SetupComputer','NOT (REMOVE ~= "ALL")',1350)
  Add-InstallerRow InstallExecuteSequence @('RemoveComputer','Installed AND REMOVE ~= "ALL"',750)
 $seq=100
 foreach($action in 'CostInitialize','FileCost','CostFinalize','InstallValidate','InstallInitialize','ProcessComponents','UnpublishFeatures','RemoveFiles','InstallFiles','RegisterUser','RegisterProduct','PublishFeatures','PublishProduct','InstallFinalize'){
  Add-InstallerRow InstallExecuteSequence @($action,$null,$seq);$seq+=100
 }
 $stream=Invoke-InstallerMethod $i CreateRecord @(1)
 Invoke-InstallerMethod $stream SetStream @(1,"$work/agent.cab")
 Invoke-InstallerQuery "INSERT INTO ``_Streams`` (``Name``,``Data``) VALUES ('agent.cab', ?)" $stream
 $summary=$db.GetType().InvokeMember('SummaryInformation','GetProperty',$null,$db,@(20))
 $props=@{2='Installation Database';3='Diagnostics Central Agent';4='System Diagnostics';7='x64;1033';9=([guid]::NewGuid().ToString('B').ToUpper());14=500;15=2;19=2}
 foreach($k in $props.Keys){$summary.GetType().InvokeMember('Property','SetProperty',$null,$summary,@($k,$props[$k]))}
 Invoke-InstallerMethod $summary Persist @()
 Invoke-InstallerMethod $db Commit @()
 Copy-Item $msi "$out/$filename" -Force
 Get-FileHash "$out/$filename"
}finally{Pop-Location}
