inventory Network Win32_NetworkAdapter 'NetConnectionID,Name,NetEnabled,Speed,NetConnectionStatus'
check Network Win32_NetworkAdapterConfiguration {
 $n=Get-CimInstance Win32_NetworkAdapterConfiguration -Filter 'IPEnabled=True'
 row 'IP configuration' ((details $n 'Description,IPAddress,DefaultIPGateway,DNSServerSearchOrder,DHCPEnabled') -join "`n")
 if(@($n | Where-Object DefaultIPGateway).Count -gt 1){row 'Multiple gateway adapters' 'Present' INFORMATION 'Review metrics'}
}
inventory Network Win32_PerfFormattedData_Tcpip_NetworkInterface 'Name,PacketsReceivedErrors,PacketsOutboundErrors,PacketsReceivedDiscarded,PacketsOutboundDiscarded'
