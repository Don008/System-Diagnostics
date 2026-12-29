# Count only completed days. Do not infer zero counts before the retained log starts.
foreach($log in 'System','Application'){
 check Events "$log daily" {
 $until=(Get-Date).Date
 $since=$until.AddDays(-30)
 $oldest=(Get-WinEvent -LogName $log -Oldest -MaxEvents 1).TimeCreated
 $records=try{Get-WinEvent -FilterHashtable @{LogName=$log;Level=1,2;StartTime=$since;EndTime=$until} -MaxEvents 10001}catch{if($_.FullyQualifiedErrorId -notlike 'NoMatchingEventsFound*'){throw}}
 $n=@($records).Count
 if($n -gt 10000){$oldest=$records[-1].TimeCreated}
 $daysSeen=@{}
 foreach($e in $records){if($e){$date=$e.TimeCreated.Date;if(!$daysSeen[$date]){$daysSeen[$date]=@(0,0)};$daysSeen[$date][0]++;if($e.ProviderName -eq 'Application Error' -and $e.Id -eq 1000){$daysSeen[$date][1]++}}}
 $lines=for($i=0;$i -lt 30;$i++){
 $date=$since.AddDays($i)
 $nums=if($date -lt $oldest){'N/A,N/A'}elseif($daysSeen.ContainsKey($date)){$daysSeen[$date] -join ','}else{'0,0'}
 $date.ToString('yyyy-MM-dd')+','+$nums
 }
 row "$log daily errors and crashes" ($lines -join ';')
 }
}
