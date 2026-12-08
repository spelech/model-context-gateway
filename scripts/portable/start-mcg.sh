#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$SCRIPT_DIR"

# Load optional .env overrides from the portable directory
if [[ -f ".env" ]]; then
  set -a
  # shellcheck disable=SC1091
  source ".env"
  set +a
fi

export ASPNETCORE_ENVIRONMENT="${ASPNETCORE_ENVIRONMENT:-Production}"
export MCG_AUTO_CERT="${MCG_AUTO_CERT:-true}"
export MCG_PORT="${MCG_PORT:-8080}"
export ASPNETCORE_URLS="${ASPNETCORE_URLS:-http://localhost:${MCG_PORT}}"

echo "============================================================"
echo " Model Context Gateway (MCG) - Portable Edition"
echo "============================================================"
echo " Dashboard:    ${ASPNETCORE_URLS}"
echo " MCP Endpoint: ${ASPNETCORE_URLS}/sse"
echo " Admin MCP:    ${ASPNETCORE_URLS}/admin"
echo " Data Folder:  ${SCRIPT_DIR}/data"
echo " Press Ctrl+C to stop."
echo "============================================================"
echo

exec "${SCRIPT_DIR}/mcg" "$@"
