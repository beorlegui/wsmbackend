#!/usr/bin/env python3

import argparse
import json
import subprocess
import sys
from collections import defaultdict

SHA_VACIO = "0" * 40


def git(raiz, *args):
    return subprocess.run(
        ["git", "-C", raiz, "-c", "core.quotepath=false", *args],
        capture_output=True, text=True, check=True,
    ).stdout


def sumar(salida):
    ficheros = defaultdict(lambda: {"añadidas": 0, "borradas": 0, "cambios": 0})
    for linea in salida.splitlines():
        partes = linea.split("\t")
        if len(partes) != 3 or partes[0] == "-":
            continue
        dato = ficheros[partes[2]]
        dato["añadidas"] += int(partes[0])
        dato["borradas"] += int(partes[1])
        dato["cambios"] += 1
    detalle = sorted(
        ({"fichero": f, **d} for f, d in ficheros.items()),
        key=lambda d: (-(d["añadidas"] + d["borradas"]), d["fichero"]),
    )
    añadidas = sum(d["añadidas"] for d in detalle)
    borradas = sum(d["borradas"] for d in detalle)
    return {"añadidas": añadidas, "borradas": borradas,
            "churn": añadidas + borradas, "ficheros": detalle}


def churn_periodo(raiz, dias):
    return sumar(git(raiz, "log", f"--since={dias}.days", "--no-merges",
                     "-M", "--numstat", "--format="))


def churn_cambio(raiz, base):
    if not base or base == SHA_VACIO:
        return None
    try:
        return sumar(git(raiz, "diff", "-M", "--numstat", f"{base}...HEAD"))
    except subprocess.CalledProcessError:
        return None


def tabla(titulo, datos):
    lineas = [f"### {titulo}", "",
              f"Añadidas: {datos['añadidas']} | Borradas: {datos['borradas']} | Churn: {datos['churn']}",
              "", "| Fichero | Añadidas | Borradas | Cambios |", "|---|---|---|---|"]
    lineas += [f"| {d['fichero']} | {d['añadidas']} | {d['borradas']} | {d['cambios']} |"
               for d in datos["ficheros"][:10]]
    return "\n".join(lineas) + "\n"


def main():
    ap = argparse.ArgumentParser(description="Calcula el code churn del repositorio.")
    ap.add_argument("--raiz", default=".")
    ap.add_argument("--base", default="")
    ap.add_argument("--dias", type=int, default=30)
    ap.add_argument("--json")
    ap.add_argument("--resumen")
    args = ap.parse_args()

    resultado = {"dias": args.dias, "periodo": churn_periodo(args.raiz, args.dias),
                 "cambio": churn_cambio(args.raiz, args.base)}
    texto = ""
    if resultado["cambio"]:
        texto += tabla("Churn de este cambio", resultado["cambio"]) + "\n"
    texto += tabla(f"Churn de los últimos {args.dias} días", resultado["periodo"])
    print(texto)
    if args.json:
        with open(args.json, "w", encoding="utf-8") as f:
            json.dump(resultado, f, indent=2, ensure_ascii=False)
    if args.resumen:
        with open(args.resumen, "a", encoding="utf-8") as f:
            f.write(texto)


if __name__ == "__main__":
    sys.exit(main())
