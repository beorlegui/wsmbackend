#!/usr/bin/env python3

import os
import sys
import unittest
from datetime import datetime, timedelta, timezone
from unittest import mock

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import calcular_dora as dora
import monitor

T = datetime(2026, 1, 10, tzinfo=timezone.utc)


def h(n):
    return T + timedelta(hours=n)


class PruebasDora(unittest.TestCase):
    def test_cuatro_metricas(self):
        despliegues = [
            {"id": 1, "sha": "a", "fin": h(0), "correcto": True},
            {"id": 2, "sha": "b", "fin": h(5), "correcto": False},
            {"id": 3, "sha": "c", "fin": h(10), "correcto": True},
            {"id": 4, "sha": "d", "fin": h(20), "correcto": True},
        ]
        incidencias = [{"abierta": h(11), "cerrada": h(13)}]
        r = dora.calcular(despliegues, incidencias, h(-24), h(24),
                          commits=lambda anterior, sha: [{"a": h(-1), "c": h(6), "d": h(18)}[sha]])
        self.assertEqual(r["frecuencia_por_semana"], 10.5)
        self.assertEqual(r["tiempo_entrega_horas"], 2)
        self.assertEqual(r["tasa_fallos_porcentaje"], 50.0)
        self.assertEqual(r["tiempo_recuperacion_horas"], 2)

    def test_sin_datos(self):
        r = dora.calcular([], [], h(-24), h(0))
        self.assertIsNone(r["tasa_fallos_porcentaje"])
        self.assertIn("sin datos", dora.tabla(r))

    def test_primer_despliegue_cuenta_todos_los_commits(self):
        with mock.patch.object(dora.subprocess, "run") as run:
            run.return_value.stdout = f"{h(3).isoformat()}\n{h(1).isoformat()}\n"
            self.assertEqual(dora.fechas_commits(None, "b"), [h(3), h(1)])
            self.assertEqual(run.call_args.args[0][-1], "b")
            self.assertNotIn("-1", run.call_args.args[0])
            dora.fechas_commits("a", "b")
            self.assertEqual(run.call_args.args[0][-1], "a..b")


class PruebasMonitor(unittest.TestCase):
    def ejecutar(self, fallos, abiertas):
        llamadas = []

        def falsa(metodo, ruta, datos=None):
            llamadas.append(metodo)
            return abiertas if metodo == "GET" else {}

        return monitor.gestionar(fallos, falsa), llamadas

    def test_abre_una_sola_incidencia(self):
        self.assertEqual(self.ejecutar(["health"], [])[0], "abierta")
        abierta = [{"number": 1, "title": monitor.TITULO}]
        self.assertEqual(self.ejecutar(["health"], abierta), ("sin cambios", ["GET"]))

    def test_cierra_al_recuperarse(self):
        abierta = [{"number": 1, "title": monitor.TITULO}]
        self.assertEqual(self.ejecutar([], abierta), ("cerrada", ["GET", "POST", "PATCH"]))

    def ejecutar_jira(self, fallos, abiertos):
        llamadas = []

        def falsa(metodo, ruta, datos=None):
            llamadas.append((metodo, ruta.split("?")[0], datos))
            if "search" in ruta:
                return {"issues": abiertos}
            if "project" in ruta:
                return {"issueTypes": [{"id": "1", "subtask": True, "hierarchyLevel": -1},
                                       {"id": "2", "subtask": False, "hierarchyLevel": 0}]}
            if metodo == "GET":
                return {"transitions": [{"id": "11", "to": {"statusCategory": {"key": "new"}}},
                                        {"id": "31", "to": {"statusCategory": {"key": "done"}}}]}
            return {"key": "WSM-1"}

        return monitor.gestionar_jira(fallos, "WSM", falsa), llamadas

    def test_jira_abre_un_solo_ticket(self):
        resultado, llamadas = self.ejecutar_jira(["health"], [])
        self.assertEqual(resultado, "WSM-1 abierto")
        self.assertEqual(llamadas[-1][2]["fields"]["issuetype"], {"id": "2"})
        abierto = [{"key": "WSM-1", "fields": {"summary": monitor.TITULO}}]
        self.assertEqual(self.ejecutar_jira(["health"], abierto)[0], "sin cambios")

    def test_jira_cierra_al_recuperarse(self):
        abierto = [{"key": "WSM-1", "fields": {"summary": monitor.TITULO}}]
        resultado, llamadas = self.ejecutar_jira([], abierto)
        self.assertEqual(resultado, "WSM-1 cerrado")
        self.assertEqual(llamadas[-1][2], {"transition": {"id": "31"}})

    def test_detecta_un_despliegue_en_curso(self):
        def con_estado(estado):
            return lambda metodo, ruta: [{"id": 1}] if "environment" in ruta else [{"state": estado}]

        self.assertTrue(monitor.desplegando(con_estado("in_progress")))
        self.assertFalse(monitor.desplegando(con_estado("success")))
        self.assertFalse(monitor.desplegando(lambda metodo, ruta: []))


if __name__ == "__main__":
    unittest.main()
