#!/usr/bin/env bash
set -euo pipefail

# =============================================================================
# Renew UPnP TCP port-forwarding lease for BankHack HTTPS (:8443) on Cudy router.
# IMPORTANT: Leaves co-tenant Minecraft TCP :25565 completely untouched.
# =============================================================================

if ! command -v upnpc >/dev/null 2>&1; then
  echo "[ERROR] 'upnpc' not found. Install via: sudo pacman -S miniupnpc"
  exit 1
fi

detect_lan_ip() {
  if [[ -n "${PIKACHU_LAN_IP:-}" ]]; then
    echo "$PIKACHU_LAN_IP"
    return 0
  fi

  local route_ip
  route_ip="$(ip -4 route get 192.168.10.1 2>/dev/null | awk '{for (i=1; i<=NF; i++) if ($i=="src") {print $(i+1); exit}}' || true)"
  if [[ -n "$route_ip" ]]; then
    echo "$route_ip"
    return 0
  fi

  if ip -4 addr show dev wlan0 2>/dev/null | grep -q '192\.168\.10\.222/'; then
    echo "192.168.10.222"
    return 0
  fi

  hostname -I 2>/dev/null | awk '{print $1}'
}

LAN_IP="$(detect_lan_ip)"
if [[ -z "$LAN_IP" ]]; then
  echo "[ERROR] Could not determine Pikachu LAN IP. Set PIKACHU_LAN_IP explicitly."
  exit 1
fi

echo "[upnp] Renewing TCP 8443/8444/8445 -> ${LAN_IP} (lease 86400s)..."
upnpc -e "BankHack HTTPS" -a "$LAN_IP" 8443 8443 TCP 86400
upnpc -e "BankHack Grafana" -a "$LAN_IP" 8444 8444 TCP 86400
upnpc -e "BankHack Langfuse" -a "$LAN_IP" 8445 8445 TCP 86400

echo "[upnp] Verifying active 8443/8444/8445 mappings..."
if upnpc -l | grep -E "TCP[[:space:]]+8443->${LAN_IP}:8443" \
   && upnpc -l | grep -E "TCP[[:space:]]+8444->${LAN_IP}:8444" \
   && upnpc -l | grep -E "TCP[[:space:]]+8445->${LAN_IP}:8445"; then
  echo "[OK] UPnP leases active for BankHack HTTPS (:8443), Grafana (:8444), Langfuse (:8445)."
else
  echo "[WARN] UPnP command completed, but one of 8443/8444/8445->$LAN_IP was not listed by 'upnpc -l'."
  exit 1
fi
