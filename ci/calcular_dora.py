#!/usr/bin/env python3

import argparse
import json
import os
import statistics
import subprocess
import sys
from datetime import datetime, timedelta, timezone

from monitor import ETIQUETA, api


def fecha(texto):
    return datetime.fromisoformat(texto.replace("Z", "+00:00"))


def horas(segundos):
    return None if segundos is None else round(segundos / 3600, 2)


def mediana(valores):
    return statistics.median(valores) if valores else None


def fechas_commits(anterior, sha):
    rango = [f"{anterior}..{sha}"] if anterior else ["-1", sha]
    salida = subprocess.run(["git", "log", "--format=%cI", *rango],
                            capture_output=True, text=True, check=True).stdout
    return [fecha(linea) for linea in salida.split()]


def calcular(despliegues, incidencias, desde, hasta, commits=fechas_commits):
    despliegues = sorted(despliegues, key=lambda d: d["fin"])
    anterior, tiempos, fallidos = None, [], set()
    recientes = [d for d in despliegues if d["fin"] >= desde]
    for d in despliegues:
        if not d["correcto"]:
            fallidos.add(d["id"])
            continue
        if d["fin"] >= desde:
            fechas = commits(anterior, d["sha"])
            if fechas:
                tiempos.append((d["fin"] - min(fechas)).total_seconds())
        anterior = d["sha"]
    for i in incidencias:
        previos = [d for d in despliegues if d["fin"] <= i["abierta"]]
        if previos:
            fallidos.add(previos[-1]["id"])
    correctos = [d for d in recientes if d["correcto"]]
    recuperacion = [(i["cerrada"] - i["abierta"]).total_seconds()
                    for i in incidencias if i["cerrada"] and i["abierta"] >= desde]
    dias = (hasta - desde).days
    return {
        "dias": dias,
        "despliegues": len(recientes),
        "despliegues_correctos": len(correctos),
        "frecuencia_por_semana": round(7 * len(correctos) / dias, 2),
        "tiempo_entrega_horas": horas(mediana(tiempos)),
        "tasa_fallos_porcentaje": round(100 * len([d for d in recientes if d["id"] in fallidos]) / len(recientes), 1) if recientes else None,
        "tiempo_recuperacion_horas": horas(mediana(recuperacion)),
    }


def paginas(ruta):
    pagina = 1
    while True:
        lote = api("GET", f"{ruta}&per_page=100&page={pagina}")
        yield from lote
        if len(lote) < 100:
            return
        pagina += 1


def leer_despliegues():
    for d in paginas("deployments?environment=production"):
        estados = api("GET", f"deployments/{d['id']}/statuses?per_page=100")
        finales = [e for e in estados if e["state"] in ("success", "failure", "error")]
        if finales:
            final = min(finales, key=lambda e: e["created_at"])
            yield {"id": d["id"], "sha": d["sha"], "fin": fecha(final["created_at"]),
                   "correcto": final["state"] == "success"}


def leer_incidencias():
    for i in paginas(f"issues?state=all&labels={ETIQUETA}"):
        if "pull_request" not in i and i.get("state_reason") != "not_planned":
            yield {"abierta": fecha(i["created_at"]),
                   "cerrada": fecha(i["closed_at"]) if i["closed_at"] else None}


def tabla(r):
    filas = [("Frecuencia de despliegue (correctos por semana)", r["frecuencia_por_semana"]),
             ("Tiempo desde el primer commit hasta producción (horas, mediana)", r["tiempo_entrega_horas"]),
             ("Tasa de fallos de los cambios (%)", r["tasa_fallos_porcentaje"]),
             ("Tiempo de recuperación (horas, mediana)", r["tiempo_recuperacion_horas"])]
    lineas = [f"### Métricas DORA de los últimos {r['dias']} días", "",
              f"Despliegues: {r['despliegues']} ({r['despliegues_correctos']} correctos)", "",
              "| Métrica | Valor |", "|---|---|"]
    lineas += [f"| {n} | {'sin datos' if v is None else v} |" for n, v in filas]
    return "\n".join(lineas) + "\n"


def main():
    ap = argparse.ArgumentParser(description="Calcula las métricas DORA.")
    ap.add_argument("--dias", type=int, default=30)
    args = ap.parse_args()
    hasta = datetime.now(timezone.utc)
    r = calcular(list(leer_despliegues()), list(leer_incidencias()),
                 hasta - timedelta(days=args.dias), hasta)
    texto = tabla(r)
    print(texto)
    with open("dora.json", "w", encoding="utf-8") as f:
        json.dump(r, f, indent=2)
    if os.environ.get("GITHUB_STEP_SUMMARY"):
        with open(os.environ["GITHUB_STEP_SUMMARY"], "a", encoding="utf-8") as f:
            f.write(texto)


if __name__ == "__main__":
    sys.exit(main())
