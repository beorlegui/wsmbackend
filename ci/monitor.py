#!/usr/bin/env python3

import json
import os
import sys
import time
import urllib.request

ETIQUETA = "incidencia"
TITULO = "[monitor] El servicio no responde"
RUTAS = ["health", "health/booking", "health/space", "health/identity", "health/audit"]


def responde(url):
    try:
        with urllib.request.urlopen(url, timeout=10) as r:
            return r.status == 200
    except OSError:
        return False


def comprobar(base, intentos=3, espera=10):
    fallos = list(RUTAS)
    for intento in range(intentos):
        fallos = [r for r in fallos if not responde(f"{base}/{r}")]
        if not fallos:
            break
        if intento < intentos - 1:
            time.sleep(espera)
    return fallos


def api(metodo, ruta, datos=None):
    peticion = urllib.request.Request(
        f"https://api.github.com/repos/{os.environ['GITHUB_REPOSITORY']}/{ruta}",
        method=metodo,
        data=json.dumps(datos).encode() if datos is not None else None,
        headers={"Authorization": f"Bearer {os.environ['GITHUB_TOKEN']}",
                 "Accept": "application/vnd.github+json"},
    )
    with urllib.request.urlopen(peticion, timeout=20) as r:
        return json.load(r)


def gestionar(fallos, llamar=api):
    abiertas = [i for i in llamar("GET", f"issues?state=open&labels={ETIQUETA}&per_page=100")
                if i["title"] == TITULO]
    if fallos and not abiertas:
        llamar("POST", "issues", {"title": TITULO, "labels": [ETIQUETA],
                                  "body": "Rutas que fallan: " + ", ".join(fallos)})
        return "abierta"
    if not fallos and abiertas:
        for issue in abiertas:
            llamar("POST", f"issues/{issue['number']}/comments", {"body": "El servicio vuelve a responder."})
            llamar("PATCH", f"issues/{issue['number']}", {"state": "closed"})
        return "cerrada"
    return "sin cambios"


def desplegando(llamar=api):
    ultimos = llamar("GET", "deployments?environment=production&per_page=1")
    if not ultimos:
        return False
    estados = llamar("GET", f"deployments/{ultimos[0]['id']}/statuses?per_page=1")
    return not estados or estados[0]["state"] in ("waiting", "queued", "pending", "in_progress")


def main():
    if desplegando():
        print("Hay un despliegue en curso, no se comprueba nada")
        return
    fallos = comprobar(os.environ.get("URL_BASE", "http://localhost:5000"))
    print("Rutas que fallan:", ", ".join(fallos) or "ninguna")
    print("Incidencia:", gestionar(fallos))


if __name__ == "__main__":
    sys.exit(main())
