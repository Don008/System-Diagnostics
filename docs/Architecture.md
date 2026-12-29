# Data flow

~~~mermaid
flowchart LR
  Engine[Shared checks and assessment] --> Desktop[Windows desktop]
  Desktop --> Local[SQLite history and reports]
  Engine --> Agent[Windows agent and encrypted queue]
  Agent -->|HTTPS| Edge[TLS reverse proxy]
  Agent -->|Optional Kerberos| Gateway[Windows gateway]
  Gateway -->|Pinned loopback TLS| API[Python API]
  Browser -->|HTTPS| Edge
  Edge -->|Private network| API
  API --> DB[(PostgreSQL)]
  API --> Reports[PDF and spreadsheet exports]
~~~

The Windows gateway requires a local API instance. Docker exposes only the web edge. Internal enrollment is restricted to loopback. The scheduler retries queued submissions using the original scan identity. The standalone app works without the server.
