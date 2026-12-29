# Build and installation

## Windows x64

Use the .NET 10 SDK with Windows desktop targeting. From the repository root in PowerShell run

~~~powershell
dotnet restore SystemDiagnostics.csproj --locked-mode
dotnet build SystemDiagnostics.csproj -c Debug
Push-Location tests
dotnet "../bin/Debug/net10.0-windows/System Diagnostics.dll" --self-test
Get-Content results.txt
Pop-Location
dotnet publish SystemDiagnostics.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
dotnet publish central/agent/Agent.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
dotnet build central/LanBinding/LanBinding.csproj -c Release
~~~

Run the desktop executable from its publish folder. Start with a non-elevated Quick Scan. Select optional intensive checks only during approved maintenance. Review missing evidence before making replacement decisions.

## Private server

From central on a protected Linux Docker Compose host with Python 3.12, run the following. Choose a unique administrator name. The interactive prompt creates local password verifiers and database secrets.

~~~sh
umask 077
python3 scripts/accounts.py operator admin
~~~

Provision a trusted server chain in private/tls/server.pem and its matching restricted key in private/tls/server.key. Use a certificate valid for the client DNS name. Review private/settings.json. Keep the private directory accessible to its owner only. Then run

~~~sh
docker compose --env-file ../.env.example config --quiet
docker compose --env-file ../.env.example up -d --build
docker compose ps
~~~

Open the trusted HTTPS name on port 9443 from the host. The default binding is loopback. Authenticate, verify an initially empty fleet, and select an authorized enrollment flow. Keep database volumes and private settings backed up separately. Recreate API containers after replacing mounted configuration. Never discard volumes during upgrades.

## Agent pilot

Configure the Windows gateway first for machine authentication. Set the machine environment variable DIAGNOSTICS_SERVER to its HTTPS origin. From a controlled Windows build host use PowerShell with makecab and Windows Installer available.

~~~powershell
./central/scripts/Build-Msi.ps1 -AgentPath ./central/agent/bin/Release/net10.0-windows/win-x64/publish/Diagnostics-Agent.exe
~~~

Protect the generated central/private/msi-ids.json for future packaging. Review and sign the installer. Use an authorized pilot under LocalSystem with msiexec /i Diagnostics-Agent.msi /qn /norestart. Check the Diagnostics-Central-System task, first report and next synchronization. Do not roll out until authentication, uninstall, upgrade and recovery are tested in your environment.
