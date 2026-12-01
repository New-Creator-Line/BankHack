#!/usr/bin/env bash
set -euo pipefail

# =============================================================================
# BankHack Deployment Helper for Server Pikachu (Option 1: Local / SSH)
# Usage:
#   ./deploy/pikachu-deploy.sh              # Interactive branch selector (or current)
#   ./deploy/pikachu-deploy.sh main         # Deploy specific branch non-interactively
# =============================================================================

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"
cd "$REPO_DIR"

TARGET_BRANCH="${1:-}"
COMPOSE_FILES=(-f docker-compose.yml -f docker-compose.prod.yml)

if docker info >/dev/null 2>&1; then
  DOCKER_BIN=(docker)
elif sudo -n docker info >/dev/null 2>&1; then
  DOCKER_BIN=(sudo -n docker)
else
  echo "[ERROR] Cannot access Docker daemon as '$USER' or via passwordless sudo."
  exit 1
fi

if [[ ! -f .env ]]; then
  echo "[ERROR] Missing $REPO_DIR/.env"
  echo "        Create it from template: cp .env.pikachu.example .env"
  exit 1
fi

set -a
# shellcheck disable=SC1091
source .env
set +a

NGINX_PORT="${NGINX_INTERNAL_PORT:-18080}"
CONFIG_PATH="${OLLAMA_TEMP_CONFIG:-./config.yaml}"

if [[ ! -f "$CONFIG_PATH" ]]; then
  echo "[ERROR] Missing config file referenced by OLLAMA_TEMP_CONFIG: $CONFIG_PATH"
  echo "        For temporary Ollama fallback: cp deploy/config.temporary-ollama.example.yaml deploy/config.temporary-ollama.yaml"
  echo "        Or set OLLAMA_TEMP_CONFIG=./config.yaml in .env"
  exit 1
fi

if [[ "${TEMPORARY_OLLAMA_ACTIVE:-false}" == "true" ]]; then
  cat <<'EOF'
=============================================================================
  WARNING: TEMPORARY_OLLAMA_ACTIVE=true
  BankHack ai-gateway is using local Ollama fallback (host.docker.internal:11434)
  via temporary config override. Replace with real NVIDIA_API_KEY and restore
  ./config.yaml before final production/demo evaluation!
=============================================================================
EOF
fi

echo "[1/5] Fetching latest Git refs..."
git fetch --all --prune

if [[ -z "$TARGET_BRANCH" ]]; then
  CURRENT_BRANCH="$(git rev-parse --abbrev-ref HEAD)"
  if [[ -t 0 ]]; then
    mapfile -t REMOTE_BRANCHES < <(git for-each-ref --format='%(refname:short)' refs/remotes/origin | grep -v '^origin/HEAD$' | sed 's#^origin/##')
    echo "Available remote branches:"
    for i in "${!REMOTE_BRANCHES[@]}"; do
      printf "  [%d] %s\n" "$((i + 1))" "${REMOTE_BRANCHES[$i]}"
    done
    read -r -p "Select branch number or name [Enter for '$CURRENT_BRANCH']: " CHOICE
    if [[ -z "$CHOICE" ]]; then
      TARGET_BRANCH="$CURRENT_BRANCH"
    elif [[ "$CHOICE" =~ ^[0-9]+$ ]] && (( CHOICE >= 1 && CHOICE <= ${#REMOTE_BRANCHES[@]} )); then
      TARGET_BRANCH="${REMOTE_BRANCHES[$((CHOICE - 1))]}"
    else
      TARGET_BRANCH="$CHOICE"
    fi
  else
    TARGET_BRANCH="$CURRENT_BRANCH"
  fi
fi

TARGET_BRANCH="${TARGET_BRANCH#origin/}"
echo "[2/5] Deploying branch: $TARGET_BRANCH"

if ! git diff --quiet || ! git diff --cached --quiet; then
  echo "[ERROR] Tracked files in $REPO_DIR have uncommitted modifications. Aborting safely."
  git status --short
  exit 1
fi

if ! git show-ref --verify --quiet "refs/remotes/origin/$TARGET_BRANCH"; then
  echo "[ERROR] Remote branch 'origin/$TARGET_BRANCH' does not exist."
  exit 1
fi

if git show-ref --verify --quiet "refs/heads/$TARGET_BRANCH"; then
  git checkout "$TARGET_BRANCH"
else
  git checkout -B "$TARGET_BRANCH" "origin/$TARGET_BRANCH"
fi

git reset --hard "origin/$TARGET_BRANCH"

echo "[3/5] Validating Compose configuration..."
"${DOCKER_BIN[@]}" compose "${COMPOSE_FILES[@]}" config --quiet

echo "[4/5] Building and starting BankHack containers..."
"${DOCKER_BIN[@]}" compose "${COMPOSE_FILES[@]}" up -d --build --remove-orphans

echo "[5/5] Verifying internal health endpoints on 127.0.0.1:${NGINX_PORT}..."
NGINX_OK=false
GATEWAY_OK=false

for attempt in $(seq 1 45); do
  if ! $NGINX_OK && curl -fsS "http://127.0.0.1:${NGINX_PORT}/nginx-health" >/dev/null 2>&1; then
    NGINX_OK=true
    echo "  [OK] /nginx-health responded 200 OK (attempt ${attempt})"
  fi
  if ! $GATEWAY_OK && curl -fsS "http://127.0.0.1:${NGINX_PORT}/health" >/dev/null 2>&1; then
    GATEWAY_OK=true
    echo "  [OK] /health (ai-gateway via nginx) responded 200 OK (attempt ${attempt})"
  fi
  if $NGINX_OK && $GATEWAY_OK; then
    break
  fi
  sleep 2
done

echo ""
echo "Container states:"
"${DOCKER_BIN[@]}" compose "${COMPOSE_FILES[@]}" ps

if ! $NGINX_OK || ! $GATEWAY_OK; then
  echo "[ERROR] Health check failed (nginx=$NGINX_OK, ai-gateway=$GATEWAY_OK). Check logs:"
  echo "        docker compose -f docker-compose.yml -f docker-compose.prod.yml logs --tail=50 ai-gateway nginx caddy"
  exit 1
fi

echo ""
echo "[DONE] BankHack deployed on branch '$TARGET_BRANCH' (commit $(git rev-parse --short HEAD))."
echo "       External HTTPS URL: https://${BANKHACK_DOMAIN:-bankhack-by.duckdns.org}:8443"
