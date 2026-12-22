#!/usr/bin/env python3

import os
import subprocess
import sys
import tempfile
import unittest

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import calcular_churn as cc


class PruebasChurn(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.raiz = self.tmp.name
        cc.git(self.raiz, "init", "-q")
        cc.git(self.raiz, "config", "user.email", "prueba@example.com")
        cc.git(self.raiz, "config", "user.name", "Prueba")
        self.base = self.confirmar("uno\ndos\n")

    def tearDown(self):
        self.tmp.cleanup()

    def confirmar(self, contenido):
        with open(os.path.join(self.raiz, "a.txt"), "w", encoding="utf-8") as f:
            f.write(contenido)
        cc.git(self.raiz, "add", "-A")
        cc.git(self.raiz, "commit", "-q", "-m", "prueba")
        return cc.git(self.raiz, "rev-parse", "HEAD").strip()

    def test_churn_de_un_cambio(self):
        self.confirmar("uno\ntres\ncuatro\n")
        datos = cc.churn_cambio(self.raiz, self.base)
        self.assertEqual((datos["añadidas"], datos["borradas"], datos["churn"]), (2, 1, 3))

    def test_churn_del_periodo_acumula_los_commits(self):
        self.confirmar("uno\n")
        datos = cc.churn_periodo(self.raiz, 30)
        self.assertEqual(datos["churn"], 3)
        self.assertEqual(datos["ficheros"][0]["cambios"], 2)

    def test_sin_base_no_hay_churn_de_cambio(self):
        for base in ("", cc.SHA_VACIO, "f" * 40):
            self.assertIsNone(cc.churn_cambio(self.raiz, base))


if __name__ == "__main__":
    unittest.main()
