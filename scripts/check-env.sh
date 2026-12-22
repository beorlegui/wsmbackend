#!/usr/bin/env bash
# Documenta el entorno donde se ejecuta el CI (para la memoria de GPI-II).
# Uso: ./scripts/check-env.sh | tee env-report.md
set -u

have() { command -v "$1" >/dev/null 2>&1; }
ver()  { if have "$1"; then "$@" 2>&1 | head -1; else echo "NO INSTALADO"; fi; }

echo "# Informe de entorno"
echo
echo "Generado: $(date -u +'%Y-%m-%d %H:%M:%S UTC')"
echo
echo "## Sistema"
echo '```'
if [ -f /etc/os-release ]; then . /etc/os-release; echo "SO:        ${PRETTY_NAME:-desconocido}"; fi
echo "Kernel:    $(uname -r)"
echo "Arquitec.: $(uname -m)"
echo "Usuario:   $(id -un) (uid=$(id -u))"
echo "Hostname:  $(hostname)"
echo "CPUs:      $(nproc)"
echo "RAM:       $(free -h 2>/dev/null | awk '/^Mem:/{print $2" total, "$7" disponible"}')"
echo "Disco /:   $(df -h / | awk 'NR==2{print $2" total, "$4" libre"}')"
if [ -f /.dockerenv ] || grep -qa container /proc/1/environ 2>/dev/null; then
  echo "Contenedor: sí"
else
  echo "Contenedor: no detectado"
fi
if have systemctl && [ -d /run/systemd/system ]; then echo "systemd:   sí"; else echo "systemd:   no (usar nohup/tmux para el runner)"; fi
if have sudo && sudo -n true 2>/dev/null; then echo "sudo:      sí (sin contraseña)"; elif have sudo; then echo "sudo:      sí (pide contraseña)"; else echo "sudo:      no"; fi
echo '```'
echo
echo "## Herramientas"
echo
echo "| Herramienta | Versión |"
echo "|---|---|"
echo "| git     | $(ver git --version) |"
echo "| docker  | $(ver docker --version) |"
echo "| dotnet  | $(ver dotnet --version) |"
echo "| node    | $(ver node --version) |"
echo "| npm     | $(ver npm --version) |"
echo "| python3 | $(ver python3 --version) |"
echo "| java    | $(ver java -version) |"
echo "| curl    | $(ver curl --version | cut -d' ' -f1-2) |"
echo "| jq      | $(ver jq --version) |"
echo
if have docker; then
  if docker info >/dev/null 2>&1; then echo "Docker daemon accesible: **sí**"; else echo "Docker daemon accesible: **no** (¿permisos? ¿socket?)"; fi
  echo
fi
echo "## Conectividad"
echo
echo "| Destino | Resultado |"
echo "|---|---|"
if have curl; then
  for url in https://github.com https://api.github.com https://ghcr.io https://sonarcloud.io https://api.nuget.org/v3/index.json https://registry.npmjs.org; do
    code=$(curl -s -o /dev/null -m 8 -w '%{http_code}' "$url" 2>/dev/null) || true
    code=${code:-000}
    case "$code" in 2*|3*|401|403) r="OK ($code)";; *) r="FALLA ($code)";; esac
    echo "| $url | $r |"
  done
else
  echo "| (curl no disponible) | - |"
fi
