$ErrorActionPreference='Stop'
$rows=New-Object Collections.ArrayList
function row($issue,$value,$severity='INFORMATION',$expected='N/A',$cause='N/A',$action='N/A'){
 if([string]::IsNullOrWhiteSpace("$value")){$value='N/A';$severity='UNKNOWN'}
 [void]$rows.Add(@{Component="$part";Issue="$issue";Value="$value";Source="$src";Severity="$severity";Expected="$expected";Cause="$cause";Action="$action";Confidence=$(if($severity -in 'WARNING','CRITICAL'){'Review evidence'}else{'Observed'})})
}
function check($component,$source,[scriptblock]$block){
 $part=$component;$src=$source
 try{& $block | Out-Null}catch{row 'Access or provider unavailable' $null}
}
function details($objects,$fields){
 foreach($o in $objects){(($fields.Split(',') | ForEach-Object {"$_="+$(if($null -ne $o.$_){$o.$_ -join ', '}else{'N/A'})}) -join ' | ')}
}
function inventory($component,$class,$fields){
 check $component $class {row $class ((details (Get-CimInstance $class) $fields) -join "`n")}
}
