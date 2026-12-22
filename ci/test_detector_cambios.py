#!/usr/bin/env python3

import os
import subprocess
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import detector_cambios as dc


def csproj(sdk="Microsoft.NET.Sdk", refs=(), packages=()):
    items = "".join(f'    <ProjectReference Include="{r}" />\n' for r in refs)
    items += "".join(f'    <PackageReference Include="{n}" Version="{v}" />\n' for n, v in packages)
    return (
        f'<Project Sdk="{sdk}">\n'
        "  <PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup>\n"
        f"  <ItemGroup>\n{items}  </ItemGroup>\n</Project>\n"
    )

BASE_FILES = {
    "src/Services/Booking/Booking.csproj": csproj(
        "Microsoft.NET.Sdk.Web",
        [r"..\..\Shared\Common\Common.csproj", r"..\..\Shared\Models\Models.csproj"],
    ),
    "src/Services/Booking/Program.cs": "// booking\n",
    "src/Services/Booking/Controllers/BookingsController.cs": "// controller\n",
    "src/Services/Identity/Identity.csproj": csproj(
        "Microsoft.NET.Sdk.Web", [r"..\..\Shared\Common\Common.csproj"]
    ),
    "src/Services/Identity/Program.cs": "// identity\n",
    "src/Services/Gateway/Gateway.csproj": csproj("Microsoft.NET.Sdk.Web"),
    "src/Services/Gateway/Program.cs": "// gateway\n",
    "src/Shared/Common/Common.csproj": csproj(),
    "src/Shared/Common/ApiResponse.cs": "// common\n",
    "src/Shared/Models/Models.csproj": csproj(),
    "src/Shared/Models/Space.cs": "// models\n",
    "docs/README.md": "docs\n",
    "frontend/web/package.json": "{}\n",
    "pruebas/Unitarias/Unitarias.csproj": csproj(
        packages=[("Microsoft.NET.Test.Sdk", "17.8.0"), ("xunit", "2.6.6")]
    ),
    "pruebas/Unitarias/PruebasRespuestaApi.cs": "// test\n",
    "ci/detector_cambios.py": "# stub\n",
}


class Repo:
    def __init__(self, root):
        self.root = root
        self.git("init", "-q", "-b", "main")
        self.git("config", "user.email", "test@example.com")
        self.git("config", "user.name", "Test")

    def git(self, *args):
        return subprocess.run(
            ["git", "-C", self.root, *args], check=True, capture_output=True, text=True
        ).stdout.strip()

    def commit(self, files):
        for rel, content in files.items():
            full = os.path.join(self.root, rel)
            os.makedirs(os.path.dirname(full), exist_ok=True)
            with open(full, "w", encoding="utf-8") as handle:
                handle.write(content)
        self.git("add", "-A")
        self.git("commit", "-q", "-m", "test")
        return self.git("rev-parse", "HEAD")


class DetectChangesTest(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.repo = Repo(self._tmp.name)
        self.base = self.repo.commit(BASE_FILES)

    def tearDown(self):
        self._tmp.cleanup()

    def run_with(self, files):
        head = self.repo.commit(files)
        return dc.analyse(self._tmp.name, self.base, head)

    @staticmethod
    def target_names(res):
        return {t["name"] for t in res["build_targets"]}

    # --- grafo ---------------------------------------------------------
    def test_grafo_con_rutas_windows(self):
        projects = dc.load_projects(self._tmp.name)
        _, dependents = dc.build_graph(projects)
        common = "src/Shared/Common/Common.csproj"
        self.assertEqual(
            {projects[p]["name"] for p in dependents[common]}, {"Booking", "Identity"}
        )

    def test_tipos_de_proyecto(self):
        kinds = {p["name"]: p["kind"] for p in dc.analyse(self._tmp.name, "", "HEAD")["projects"]}
        self.assertEqual(kinds["Booking"], "service")
        self.assertEqual(kinds["Common"], "library")

    def test_proyectos_de_prueba_fuera_del_grafo_de_compilacion(self):
        projects = dc.load_projects(self._tmp.name)
        self.assertNotIn("pruebas/Unitarias/Unitarias.csproj", projects)
        self.assertEqual(len(projects), 5)

    def test_cambios_en_pruebas_no_disparan_compilaciones(self):
        res = self.run_with({"pruebas/Unitarias/PruebasRespuestaApi.cs": "// v2\n"})
        self.assertEqual(res["mode"], "incremental")
        self.assertEqual(res["affected"], [])
        self.assertEqual(res["build_targets"], [])
        self.assertEqual(res["ignored_files"], ["pruebas/Unitarias/PruebasRespuestaApi.cs"])

    # --- cambios -------------------------------------------------------
    def test_cambio_en_un_servicio_solo_construye_ese_servicio(self):
        res = self.run_with({"src/Services/Booking/Controllers/BookingsController.cs": "// v2\n"})
        self.assertEqual(res["mode"], "incremental")
        self.assertEqual(res["affected"], ["Booking"])
        self.assertEqual(self.target_names(res), {"Booking"})

    def test_cambio_en_libreria_compartida_afecta_a_dependientes_no_a_otros(self):
        res = self.run_with({"src/Shared/Common/ApiResponse.cs": "// v2\n"})
        self.assertEqual(set(res["affected"]), {"Common", "Booking", "Identity"})
        # Common ya se compila dentro de Booking e Identity: no se duplica.
        self.assertEqual(self.target_names(res), {"Booking", "Identity"})
        self.assertNotIn("Gateway", res["affected"])

    def test_cambio_en_libreria_usada_por_un_solo_servicio(self):
        res = self.run_with({"src/Shared/Models/Space.cs": "// v2\n"})
        self.assertEqual(set(res["affected"]), {"Models", "Booking"})
        self.assertEqual(self.target_names(res), {"Booking"})

    def test_docs_y_frontend_no_disparan_build(self):
        res = self.run_with({"docs/README.md": "x\n", "frontend/web/package.json": '{"a":1}\n'})
        self.assertEqual(res["mode"], "incremental")
        self.assertEqual(res["build_targets"], [])
        self.assertEqual(len(res["ignored_files"]), 2)

    def test_cambio_en_ci_construye_todo(self):
        res = self.run_with({"ci/detector_cambios.py": "# nuevo\n"})
        self.assertEqual(res["mode"], "full")
        self.assertEqual(len(res["affected"]), 5)
        self.assertEqual(self.target_names(res), {"Booking", "Identity", "Gateway"})

    def test_global_json_construye_todo(self):
        res = self.run_with({"global.json": "{}\n"})
        self.assertEqual(res["mode"], "full")

    # --- dependencias --------------------------------------------------
    def test_anadir_paquete_nuget_se_detecta(self):
        res = self.run_with(
            {"src/Shared/Models/Models.csproj": csproj(packages=[("Newtonsoft.Json", "13.0.3")])}
        )
        self.assertEqual(len(res["dependency_changes"]), 1)
        change = res["dependency_changes"][0]
        self.assertEqual(change["project"], "Models")
        self.assertIn("Newtonsoft.Json 13.0.3", change["added"])
        self.assertEqual(set(res["affected"]), {"Models", "Booking"})
        self.assertNotIn("Identity", res["affected"])

    def test_cambio_de_version_se_detecta(self):
        self.base = self.repo.commit(
            {"src/Shared/Models/Models.csproj": csproj(packages=[("Newtonsoft.Json", "12.0.0")])}
        )
        res = self.run_with(
            {"src/Shared/Models/Models.csproj": csproj(packages=[("Newtonsoft.Json", "13.0.3")])}
        )
        self.assertEqual(res["dependency_changes"][0]["changed"], ["Newtonsoft.Json 12.0.0 -> 13.0.3"])

    # --- casos seguros -------------------------------------------------
    def test_sin_base_construye_todo(self):
        for base in ("", dc.ZERO_SHA):
            res = dc.analyse(self._tmp.name, base, "HEAD")
            self.assertEqual(res["mode"], "full", base)

    def test_base_inexistente_construye_todo(self):
        res = dc.analyse(self._tmp.name, "deadbeef" * 5, "HEAD")
        self.assertEqual(res["mode"], "full")

    def test_force_all(self):
        head = self.repo.commit({"docs/README.md": "otro\n"})
        res = dc.analyse(self._tmp.name, self.base, head, force_all=True)
        self.assertEqual(res["mode"], "full")

    # --- salidas -------------------------------------------------------
    def test_github_output_y_markdown(self):
        res = self.run_with({"src/Services/Booking/Program.cs": "// v2\n"})
        out = os.path.join(self._tmp.name, "gh_output.txt")
        dc.write_github_output(out, res)
        with open(out, encoding="utf-8") as handle:
            text = handle.read()
        self.assertIn("has_work=true", text)
        self.assertIn('"name":"Booking"', text)
        self.assertIn("Booking", dc.render_markdown(res))


if __name__ == "__main__":
    unittest.main()
