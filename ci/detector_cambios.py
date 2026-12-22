#!/usr/bin/env python3

from __future__ import annotations

import argparse
import json
import os
import posixpath
import subprocess
import sys
import xml.etree.ElementTree as ET

ZERO_SHA = "0" * 40
SKIP_DIRS = {".git", "node_modules", "bin", "obj"}

GLOBAL_BASENAMES = {
    "directory.build.props",
    "directory.build.targets",
    "directory.packages.props",
    "global.json",
    "nuget.config",
}
GLOBAL_PREFIXES = ("ci/",)
GLOBAL_FILES = {".github/workflows/ci.yml"}


# --------------------------------------------------------------------------
# Utilidades
# --------------------------------------------------------------------------
def run_git(root: str, *args: str) -> str:
    proc = subprocess.run(
        ["git", "-C", root, "-c", "core.quotepath=false", *args],
        capture_output=True,
        text=True,
    )
    if proc.returncode != 0:
        raise RuntimeError(proc.stderr.strip() or f"git {args[0]} fallo")
    return proc.stdout


def local_name(tag: str) -> str:
    return tag.rsplit("}", 1)[-1]


def parse_csproj_text(text: str, rel_path: str) -> dict:
    """Lee un .csproj y devuelve nombre, tipo, referencias y paquetes."""
    tree = ET.fromstring(text.lstrip("\ufeff"))
    base_dir = posixpath.dirname(rel_path)
    refs: set[str] = set()
    packages: dict[str, str] = {}
    for el in tree.iter():
        name = local_name(el.tag)
        if name == "ProjectReference" and el.get("Include"):
            include = el.get("Include").replace("\\", "/")  # rutas estilo Windows
            refs.add(posixpath.normpath(posixpath.join(base_dir, include)))
        elif name == "PackageReference" and el.get("Include"):
            version = el.get("Version")
            if version is None:
                for child in el:
                    if local_name(child.tag) == "Version":
                        version = (child.text or "").strip()
            packages[el.get("Include")] = version or ""
    sdk = tree.get("Sdk", "")
    if "Microsoft.NET.Test.Sdk" in packages:
        kind = "test"
    elif sdk.endswith(".Web"):
        kind = "service"
    else:
        kind = "library"
    return {
        "name": posixpath.splitext(posixpath.basename(rel_path))[0],
        "path": rel_path,
        "dir": base_dir,
        "kind": kind,
        "refs": refs,
        "packages": packages,
    }


def load_projects(root: str) -> dict[str, dict]:
    projects: dict[str, dict] = {}
    for dirpath, dirnames, filenames in os.walk(root):
        dirnames[:] = [d for d in dirnames if d not in SKIP_DIRS]
        for filename in filenames:
            if not filename.endswith(".csproj"):
                continue
            full = os.path.join(dirpath, filename)
            rel = os.path.relpath(full, root).replace(os.sep, "/")
            with open(full, encoding="utf-8-sig") as handle:
                info = parse_csproj_text(handle.read(), rel)
            # Los proyectos de test se ejecutan en sus propios workflows y no
            # forman parte del grafo de builds de la aplicacion.
            if info["kind"] == "test":
                continue
            projects[rel] = info
    return projects


def build_graph(projects: dict[str, dict]):
    deps = {p: set() for p in projects}  # p depende de ...
    dependents = {p: set() for p in projects}  # ... p es usado por
    for path, info in projects.items():
        for ref in info["refs"]:
            if ref in projects:
                deps[path].add(ref)
                dependents[ref].add(path)
    return deps, dependents


def closure(start, edges) -> set[str]:
    seen: set[str] = set()
    stack = list(start)
    while stack:
        node = stack.pop()
        for nxt in edges.get(node, ()):
            if nxt not in seen:
                seen.add(nxt)
                stack.append(nxt)
    return seen


def owner_of(path: str, projects: dict[str, dict]):
    """Proyecto cuya carpeta contiene el fichero (el mas especifico)."""
    best = None
    for key, info in projects.items():
        folder = info["dir"]
        if folder == "" or path.startswith(folder + "/"):
            if best is None or len(folder) > len(projects[best]["dir"]):
                best = key
    return best


def is_global(path: str) -> bool:
    return (
        posixpath.basename(path).lower() in GLOBAL_BASENAMES
        or path.startswith(GLOBAL_PREFIXES)
        or path in GLOBAL_FILES
    )


# --------------------------------------------------------------------------
# Git
# --------------------------------------------------------------------------
def changed_files(root: str, base: str, head: str):
    if not base or base == ZERO_SHA:
        raise RuntimeError(
            "no hay commit base (primer push, rama nueva o ejecucion manual)"
        )
    merge_base = run_git(root, "merge-base", base, head).strip()
    out = run_git(root, "diff", "--name-only", "--no-renames", merge_base, head)
    return [line for line in out.splitlines() if line.strip()], merge_base


def dependency_changes(root: str, files, merge_base: str, head: str) -> list[dict]:
    """Compara los .csproj tocados: que paquetes/referencias se han añadido o quitado."""
    changes = []
    for path in files:
        if not path.endswith(".csproj"):
            continue
        old = new = None
        try:
            old = parse_csproj_text(run_git(root, "show", f"{merge_base}:{path}"), path)
        except (RuntimeError, ET.ParseError):
            pass
        try:
            new = parse_csproj_text(run_git(root, "show", f"{head}:{path}"), path)
        except (RuntimeError, ET.ParseError):
            pass
        if old is None and new is None:
            continue
        old_pk = old["packages"] if old else {}
        new_pk = new["packages"] if new else {}
        old_rf = old["refs"] if old else set()
        new_rf = new["refs"] if new else set()
        entry = {
            "project": (new or old)["name"],
            "note": "proyecto nuevo" if old is None else ("proyecto eliminado" if new is None else ""),
            "added": sorted(f"{n} {v}".strip() for n, v in new_pk.items() if n not in old_pk),
            "removed": sorted(f"{n} {v}".strip() for n, v in old_pk.items() if n not in new_pk),
            "changed": sorted(
                f"{n} {old_pk[n]} -> {new_pk[n]}"
                for n in new_pk
                if n in old_pk and old_pk[n] != new_pk[n]
            ),
            "refs_added": sorted(posixpath.basename(r) for r in new_rf - old_rf),
            "refs_removed": sorted(posixpath.basename(r) for r in old_rf - new_rf),
        }
        if any(entry[k] for k in ("added", "removed", "changed", "refs_added", "refs_removed", "note")):
            changes.append(entry)
    return changes


# --------------------------------------------------------------------------
# Analisis
# --------------------------------------------------------------------------
def analyse(root: str, base: str, head: str, force_all: bool = False) -> dict:
    projects = load_projects(root)
    deps, dependents = build_graph(projects)

    files: list[str] = []
    merge_base = None
    full_reason = None

    if force_all:
        full_reason = "ejecucion forzada (--all)"
    else:
        try:
            files, merge_base = changed_files(root, base, head)
        except RuntimeError as err:
            full_reason = f"no se pudo calcular el diff ({err}); se construye todo por seguridad"

    if full_reason is None:
        globals_hit = [f for f in files if is_global(f)]
        if globals_hit:
            full_reason = "cambio global que afecta a todo: " + ", ".join(globals_hit[:3])

    direct: set[str] = set()
    ignored: list[str] = []
    reasons: dict[str, str] = {}

    if full_reason is not None:
        mode = "full"
        affected = set(projects)
        for p in affected:
            reasons[p] = full_reason
        reason = full_reason
    else:
        mode = "incremental"
        for f in files:
            owner = owner_of(f, projects)
            if owner:
                direct.add(owner)
            else:
                ignored.append(f)
        affected = direct | closure(direct, dependents)
        for p in affected:
            if p in direct:
                reasons[p] = "cambio directo"
            else:
                causes = sorted(projects[d]["name"] for d in (direct & closure({p}, deps)))
                reasons[p] = "depende de " + ", ".join(causes)
        reason = f"{len(files)} fichero(s) cambiado(s)"

    # Solo se construyen los afectados que no son dependencia de otro afectado.
    targets = sorted((p for p in affected if not (dependents[p] & affected)), key=lambda p: projects[p]["name"])

    rows = []
    for path in sorted(projects, key=lambda p: projects[p]["name"]):
        info = projects[path]
        if path in targets:
            status = "build"
        elif path in affected:
            status = "covered"
        else:
            status = "skip"
        rows.append(
            {
                "name": info["name"],
                "kind": info["kind"],
                "status": status,
                "reason": reasons.get(path, ""),
            }
        )

    dep_changes = []
    if merge_base:
        dep_changes = dependency_changes(root, files, merge_base, head)

    return {
        "mode": mode,
        "reason": reason,
        "base": base,
        "head": head,
        "changed_files": files,
        "ignored_files": ignored,
        "projects": rows,
        "affected": sorted(projects[p]["name"] for p in affected),
        "build_targets": [
            {"name": projects[p]["name"], "project": p, "kind": projects[p]["kind"]}
            for p in targets
        ],
        "dependency_changes": dep_changes,
    }


# --------------------------------------------------------------------------
# Salidas
# --------------------------------------------------------------------------
STATUS_TEXT = {
    "build": "Se construye",
    "covered": "Se compila dentro de otro build",
    "skip": "Sin cambios: no se construye",
}


def render_markdown(r: dict) -> str:
    short = lambda s: (s or "")[:7] or "-"
    lines = ["## Deteccion de cambios", ""]
    lines.append(f"- **Modo:** {'COMPLETO' if r['mode'] == 'full' else 'INCREMENTAL'}")
    if r["reason"]:
        lines.append(f"- **Motivo:** {r['reason']}")
    lines.append(f"- **Commits:** `{short(r['base'])}` -> `{short(r['head'])}`")
    lines.append(
        f"- **Proyectos en el repo:** {len(r['projects'])} | "
        f"**afectados:** {len(r['affected'])} | "
        f"**builds a lanzar:** {len(r['build_targets'])}"
    )
    lines += ["", "| Proyecto | Tipo | Estado | Motivo |", "|---|---|---|---|"]
    for p in r["projects"]:
        lines.append(f"| {p['name']} | {p['kind']} | {STATUS_TEXT[p['status']]} | {p['reason']} |")
    if r["changed_files"]:
        lines += ["", "### Ficheros cambiados"]
        lines += [f"- `{f}`" for f in r["changed_files"][:25]]
        if len(r["changed_files"]) > 25:
            lines.append(f"- ... y {len(r['changed_files']) - 25} mas")
    if r["ignored_files"]:
        lines += ["", "### Ficheros fuera de proyectos .NET (no disparan build)"]
        lines += [f"- `{f}`" for f in r["ignored_files"][:25]]
    if r["dependency_changes"]:
        lines += ["", "### Cambios en dependencias"]
        for c in r["dependency_changes"]:
            lines.append(f"- **{c['project']}** {c['note']}".rstrip())
            for label, key in (
                ("paquete añadido", "added"),
                ("paquete eliminado", "removed"),
                ("version cambiada", "changed"),
                ("referencia añadida", "refs_added"),
                ("referencia eliminada", "refs_removed"),
            ):
                for item in c[key]:
                    lines.append(f"  - {label}: `{item}`")
    return "\n".join(lines) + "\n"


def write_github_output(path: str, r: dict) -> None:
    matrix = {"include": [{"name": t["name"], "project": t["project"]} for t in r["build_targets"]]}
    with open(path, "a", encoding="utf-8") as out:
        out.write(f"mode={r['mode']}\n")
        out.write(f"has_work={'true' if r['build_targets'] else 'false'}\n")
        out.write(f"matrix={json.dumps(matrix, separators=(',', ':'))}\n")
        out.write(f"affected={json.dumps(r['affected'], separators=(',', ':'))}\n")


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description="Detecta que proyectos .NET hay que construir.")
    ap.add_argument("--root", default=".", help="raiz del repositorio")
    ap.add_argument("--base", default="", help="commit base (push: github.event.before)")
    ap.add_argument("--head", default="HEAD", help="commit final")
    ap.add_argument("--all", action="store_true", help="forzar build de todo")
    ap.add_argument("--github-output", help="fichero $GITHUB_OUTPUT")
    ap.add_argument("--summary", help="fichero $GITHUB_STEP_SUMMARY")
    ap.add_argument("--json-out", help="guardar el resultado completo en JSON")
    args = ap.parse_args(argv)

    result = analyse(os.path.abspath(args.root), args.base, args.head, args.all)
    markdown = render_markdown(result)
    print(markdown)

    if args.github_output:
        write_github_output(args.github_output, result)
    if args.summary:
        with open(args.summary, "a", encoding="utf-8") as out:
            out.write(markdown)
    if args.json_out:
        with open(args.json_out, "w", encoding="utf-8") as out:
            json.dump(result, out, indent=2, ensure_ascii=False)
    return 0


if __name__ == "__main__":
    sys.exit(main())
