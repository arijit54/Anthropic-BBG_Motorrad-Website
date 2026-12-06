#!/usr/bin/env bash
# One-time preparation of a fresh Ubuntu server (22.04 or 24.04, x64 or Arm) for BBG Motorrad.
# Run it from the cloned repository:   sudo deploy/server/install.sh
# Safe to run again. What it does:
#   1. installs Docker (official script) and caps container log size so logs cannot fill the disk
#   2. adds a 2 GB swap file if there is none (building the images needs the headroom on small machines)
#   3. opens ports 80 and 443 in the server's own firewall (Oracle's Ubuntu images block them by default)
#   4. schedules the nightly database backup for the user who ran sudo
set -euo pipefail

if [ "$(id -u)" -ne 0 ]; then echo "Run with sudo: sudo $0" >&2; exit 1; fi
root="$(cd "$(dirname "$0")/../.." && pwd)"
owner="${SUDO_USER:-root}"

echo "== 1. Docker"
if ! command -v docker >/dev/null; then
  curl -fsSL https://get.docker.com | sh
fi
mkdir -p /etc/docker
if [ ! -f /etc/docker/daemon.json ]; then
  cat > /etc/docker/daemon.json <<'JSON'
{ "log-driver": "json-file", "log-opts": { "max-size": "10m", "max-file": "3" } }
JSON
  systemctl restart docker
fi
systemctl enable --now docker >/dev/null
[ "$owner" != root ] && usermod -aG docker "$owner"

echo "== 2. Swap"
if ! swapon --show | grep -q .; then
  fallocate -l 2G /swapfile && chmod 600 /swapfile && mkswap /swapfile >/dev/null && swapon /swapfile
  grep -q '^/swapfile' /etc/fstab || echo '/swapfile none swap sw 0 0' >> /etc/fstab
fi

echo "== 3. Firewall: ports 80 and 443"
if command -v ufw >/dev/null && ufw status | grep -q "Status: active"; then
  ufw allow 80/tcp && ufw allow 443/tcp && ufw allow 443/udp
fi
if command -v iptables >/dev/null; then
  for rule in "-p tcp --dport 80" "-p tcp --dport 443" "-p udp --dport 443"; do
    # shellcheck disable=SC2086
    iptables -C INPUT $rule -j ACCEPT 2>/dev/null || iptables -I INPUT 1 $rule -j ACCEPT
  done
  if command -v netfilter-persistent >/dev/null; then netfilter-persistent save >/dev/null; fi
fi

echo "== 4. Nightly backup at 03:15"
line="15 3 * * * $root/deploy/server/backup.sh >> \$HOME/bbg-backup.log 2>&1"
( crontab -u "$owner" -l 2>/dev/null | grep -v 'deploy/server/backup.sh' || true; echo "$line" ) | crontab -u "$owner" -

echo
echo "Done. Next:"
echo "  1. log out and back in (so '$owner' can use docker without sudo)"
echo "  2. cp .env.example .env && nano .env     (fill in every value, including DOMAIN and ACME_EMAIL)"
echo "  3. deploy/server/compose.sh up -d --build"
