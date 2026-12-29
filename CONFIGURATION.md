# Deployment settings

Copy .env.example to a private environment file for Compose overrides. DIAGNOSTICS_BIND and DIAGNOSTICS_PORT control the web listener. Leave the API and PostgreSQL internal. Map uppercase DNS domain keys to organization labels in companies, list site labels in sites, and map CIDR keys to site labels in subnets. Use unique spreadsheet-safe labels up to 31 characters. The longest matching prefix wins. Multiple conflicting sites require manual review. offlineHours is the contact threshold.

For a native API set DIAGNOSTICS_DIR to a protected configuration directory containing password, users.json and settings.json. Configure PGHOST, PGPORT, PGDATABASE and PGUSER for a dedicated application role. Set DIAGNOSTICS_LOCAL_WEB only for native static hosting. Provide a localhost TLS server and a separate trusted LAN certificate.

For automatic enrollment use a domain-joined Windows gateway with Kerberos HTTP service identity, a dedicated authorized computer group and a restricted machine-store RSA key. Configure these DIAGNOSTICS_ variables on that service only

- GATEWAY_DNS, GATEWAY_IP, GATEWAY_PORT and BACKEND_PORT for the listener and local API.
- DOMAIN_SID, COMPUTER_GROUP_SID and NETBIOS_DOMAIN from the directory administrator.
- GATEWAY_KEY_FILE on both gateway and local API, pointing to the same restricted random secret of at least 32 bytes encoded as hex.

Run LanBinding --check and then --activate with the site certificate thumbprint and path to the loopback CA PEM. Keep the loopback leaf server.pem alongside the CA for pinning. Replace pins on renewal. Never forward the internal grant endpoint from the public edge. The default container stack alone cannot authorize Kerberos enrollment.
## Invitation pilot without the Windows gateway

For a TLS-protected Docker installation choose Administration → Issue one-time enrollment. Use a private JSON file with the fields server (trusted HTTPS origin), id (issued identifier) and hours (scan interval from 1 to 168). Keep the one-time ticket out of the file, command line and shell history. Run Diagnostics-Agent.exe --install followed by the private file path as the intended scheduled identity. Supply the ticket via protected redirected standard input. Use --status under the same identity. Verify the new endpoint, scan and queue before revoking any previous identity.
