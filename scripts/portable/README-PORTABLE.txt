Model Context Gateway (MCG) - Portable Edition
==============================================

No Docker or .NET installation is required. Extract this zip anywhere and run:

  Windows:       Double-click start-mcg.bat (or run .\start-mcg.bat in PowerShell)
  Linux / macOS: ./start-mcg.sh

Once started, open the Web Dashboard at:

  http://localhost:8080

MCP client endpoints:
  - Meta-Mode MCP:  http://localhost:8080/sse
  - Admin MCP:      http://localhost:8080/admin
  - Health check:   http://localhost:8080/health

Data & Configuration
--------------------
On first launch, MCG creates a local ./data/ folder next to the executable containing:
  - mcg.db           SQLite database (servers, policies, settings, AppKeys)
  - .master.key      Auto-generated encryption key for stored secrets
  - .openiddict.pfx  Auto-generated OAuth/OIDC signing certificate (via MCG_AUTO_CERT=true)
  - .admin.key       Auto-generated Admin AppKey
  - .client.key      Auto-generated Client AppKey

Optional customization:
  - Copy .env.example to .env and adjust settings (e.g. MCG_PORT=9090).
  - Place a data/custom_servers.json file to seed backend MCP servers on startup
    (set MCG_CUSTOM_SERVERS_MODE=managed to overwrite existing entries on restart;
    default is seed-only to preserve edits made in the Web UI).

Note for macOS users:
  If Gatekeeper blocks the unsigned binary on first run, clear the quarantine attribute:
    xattr -dr com.apple.quarantine .
  Then run:
    ./start-mcg.sh

Documentation: https://spelech.github.io/model-context-gateway/
