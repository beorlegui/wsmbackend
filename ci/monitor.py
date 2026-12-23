#!/usr/bin/env python3

import base64
import json
import os
import sys
import time
import urllib.parse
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


def jira(metodo, ruta, datos=None):
    clave = f"{os.environ['JIRA_EMAIL']}:{os.environ['JIRA_TOKEN']}".encode()
    peticion = urllib.request.Request(
        f"{os.environ['JIRA_URL'].rstrip('/')}/rest/api/{ruta}",
        method=metodo,
        data=json.dumps(datos).encode() if datos is not None else None,
        headers={"Authorization": "Basic " + base64.b64encode(clave).decode(),
                 "Accept": "application/json",
                 "Content-Type": "application/json"},
    )
    with urllib.request.urlopen(peticion, timeout=20) as r:
        cuerpo = r.read()
        return json.loads(cuerpo) if cuerpo else None


def gestionar_jira(fallos, proyecto, llamar=jira):
    consulta = urllib.parse.quote(f'project = "{proyecto}" AND labels = {ETIQUETA} AND statusCategory != Done')
    abiertos = llamar("GET", f"3/search/jql?jql={consulta}&fields=summary")["issues"]
    abiertos = [t["key"] for t in abiertos if t["fields"]["summary"] == TITULO]
    if fallos and not abiertos:
        tipos = llamar("GET", f"3/project/{proyecto}")["issueTypes"]
        tipo = next(t["id"] for t in tipos if t.get("hierarchyLevel", 0) == 0 and not t["subtask"])
        ticket = llamar("POST", "2/issue", {"fields": {
            "project": {"key": proyecto}, "summary": TITULO, "labels": [ETIQUETA],
            "issuetype": {"id": tipo}, "description": "Rutas que fallan: " + ", ".join(fallos)}})
        return f"{ticket['key']} abierto"
    if not fallos and abiertos:
        for clave in abiertos:
            pasos = llamar("GET", f"3/issue/{clave}/transitions")["transitions"]
            paso = next(p["id"] for p in pasos if p["to"]["statusCategory"]["key"] == "done")
            llamar("POST", f"2/issue/{clave}/comment", {"body": "El servicio vuelve a responder."})
            llamar("POST", f"3/issue/{clave}/transitions", {"transition": {"id": paso}})
        return ", ".join(abiertos) + " cerrado"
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
    if os.environ.get("JIRA_URL"):
        try:
            print("Jira:", gestionar_jira(fallos, os.environ["JIRA_PROYECTO"]))
        except OSError as error:
            print(f"::warning::No se ha podido actualizar Jira: {error}")


if __name__ == "__main__":
    sys.exit(main())
