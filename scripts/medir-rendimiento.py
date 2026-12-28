#!/usr/bin/env python3
"""Banco repetible de solo lectura para la API local de Comicteca.

Mide, con calentamiento previo y un número fijo de peticiones, el listado
paginado (página 1 y página 2 con `porPagina=24`), el detalle de la primera
obra de la página 1 y `/health`. Exige que las páginas 1 y 2 sean distintas
para no medir dos veces la misma lista y no imprime recuentos de la colección
ni tamaños de respuesta.

El token se lee de `COMICTECA_TOKEN` o de `--token-file`; nunca se pasa por
argumento ni se muestra. El banco no escribe ni modifica datos.

Uso:
  COMICTECA_TOKEN=... scripts/medir-rendimiento.py --base-url http://localhost:5094
  scripts/medir-rendimiento.py --base-url http://localhost:5077 --token-file /ruta
  scripts/medir-rendimiento.py --autoprueba
"""

from __future__ import annotations

import argparse
import http.client
import json
import os
import statistics
import sys
import tempfile
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from typing import Callable
from urllib.parse import parse_qs, quote, urlsplit

RUTA_PAGINA_1 = "/api/mi-coleccion?pagina=1&porPagina=24"
RUTA_PAGINA_2 = "/api/mi-coleccion?pagina=2&porPagina=24"
RUTA_SALUD = "/health"


class ErrorMedicion(Exception):
    """Fallo controlado del banco; el mensaje nunca incluye el token."""


def normalizar_base(valor: str) -> str:
    partes = urlsplit(valor)
    if partes.scheme not in ("http", "https") or not partes.netloc or not partes.hostname:
        raise ErrorMedicion("la URL base tiene que ser http:// o https:// con host")
    if partes.path not in ("", "/") or partes.query or partes.fragment:
        raise ErrorMedicion("la URL base no puede llevar ruta, consulta ni fragmento")
    if partes.username or partes.password:
        raise ErrorMedicion("la URL base no puede llevar credenciales")
    return valor.rstrip("/")


def leer_token(ruta_token: str | None) -> str:
    if ruta_token:
        try:
            token = Path(ruta_token).read_text(encoding="utf-8").strip()
        except OSError as error:
            raise ErrorMedicion(f"no se pudo leer el archivo de token: {error.strerror}") from None
    else:
        token = os.environ.get("COMICTECA_TOKEN", "").strip()
    if not token:
        raise ErrorMedicion("falta el token: usa COMICTECA_TOKEN o --token-file")
    if any(caracter in token for caracter in "\r\n"):
        raise ErrorMedicion("el token no puede llevar saltos de línea")
    return token


def pedir(
    base: str,
    ruta: str,
    token: str | None,
    timeout: float,
) -> tuple[int, bytes, float, float]:
    partes = urlsplit(base)
    clase = http.client.HTTPSConnection if partes.scheme == "https" else http.client.HTTPConnection
    conexion = clase(partes.hostname, partes.port, timeout=timeout)
    cabeceras = {"Accept": "application/json", "User-Agent": "comicteca-medir-rendimiento/1"}
    if token:
        cabeceras["Authorization"] = f"Bearer {token}"
    inicio = time.perf_counter()
    try:
        conexion.request("GET", ruta, headers=cabeceras)
        respuesta = conexion.getresponse()
        ttfb = time.perf_counter()
        cuerpo = respuesta.read()
        total = time.perf_counter()
        return respuesta.status, cuerpo, (ttfb - inicio) * 1000, (total - inicio) * 1000
    except (OSError, http.client.HTTPException) as error:
        raise ErrorMedicion(f"fallo de red al pedir {ruta}: {type(error).__name__}") from None
    finally:
        conexion.close()


def exigir_estado(estado: int, ruta: str) -> None:
    if estado != 200:
        raise ErrorMedicion(f"{ruta} respondió {estado} y se esperaba 200")


def decodificar_pagina(cuerpo: bytes, etiqueta: str) -> list[tuple[str, str]]:
    try:
        datos = json.loads(cuerpo.decode("utf-8"))
    except (UnicodeDecodeError, json.JSONDecodeError):
        raise ErrorMedicion(f"{etiqueta}: la respuesta no es JSON válido") from None
    grupos = datos.get("grupos") if isinstance(datos, dict) else None
    if not isinstance(grupos, list):
        raise ErrorMedicion(f"{etiqueta}: la respuesta no trae la lista de grupos")
    identificadores: list[tuple[str, str]] = []
    for grupo in grupos:
        if (
            not isinstance(grupo, dict)
            or not isinstance(grupo.get("obraId"), str)
            or not isinstance(grupo.get("editorial"), str)
        ):
            raise ErrorMedicion(f"{etiqueta}: una obra no trae identificador y editorial")
        identificadores.append((grupo["obraId"], grupo["editorial"]))
    return identificadores


def validar_paginas(ids_uno: list[tuple[str, str]], ids_dos: list[tuple[str, str]]) -> None:
    if not ids_uno or not ids_dos:
        raise ErrorMedicion("algunas de las páginas 1 y 2 está vacía; el banco necesita dos páginas distintas")
    if ids_uno == ids_dos or sorted(ids_uno) == sorted(ids_dos):
        raise ErrorMedicion("las páginas 1 y 2 devuelven la misma lista; el banco necesita páginas distintas")


def validar_detalle(cuerpo: bytes, identificador: tuple[str, str]) -> None:
    try:
        datos = json.loads(cuerpo.decode("utf-8"))
    except (UnicodeDecodeError, json.JSONDecodeError):
        raise ErrorMedicion("detalle: la respuesta no es JSON válido") from None
    obra, editorial = identificador
    if not isinstance(datos, dict) or datos.get("obraId") != obra or datos.get("editorial") != editorial:
        raise ErrorMedicion("detalle: la respuesta no corresponde a la obra pedida")


def validar_salud(cuerpo: bytes) -> None:
    if cuerpo.decode("utf-8", errors="replace").strip() != "Healthy":
        raise ErrorMedicion("/health no respondió Healthy")


def medir_grupo(
    base: str,
    rutas: list[tuple[str, Callable[[bytes], None]]],
    token: str | None,
    calentamiento: int,
    peticiones: int,
    timeout: float,
) -> dict[str, list[tuple[float, float]]]:
    for vuelta in range(calentamiento):
        ruta, validador = rutas[vuelta % len(rutas)]
        estado, cuerpo, _, _ = pedir(base, ruta, token, timeout)
        exigir_estado(estado, ruta)
        validador(cuerpo)

    muestras: dict[str, list[tuple[float, float]]] = {ruta: [] for ruta, _ in rutas}
    for _ in range(peticiones):
        for ruta, validador in rutas:
            estado, cuerpo, ttfb, total = pedir(base, ruta, token, timeout)
            exigir_estado(estado, ruta)
            validador(cuerpo)
            muestras[ruta].append((ttfb, total))
    return muestras


def ejecutar_medicion(
    base_url: str,
    token: str,
    calentamiento: int,
    peticiones: int,
    timeout: float,
) -> dict[str, list[tuple[float, float]]]:
    base = normalizar_base(base_url)

    estado, cuerpo, _, _ = pedir(base, RUTA_PAGINA_1, token, timeout)
    exigir_estado(estado, RUTA_PAGINA_1)
    ids_uno = decodificar_pagina(cuerpo, "página 1")

    estado, cuerpo, _, _ = pedir(base, RUTA_PAGINA_2, token, timeout)
    exigir_estado(estado, RUTA_PAGINA_2)
    ids_dos = decodificar_pagina(cuerpo, "página 2")
    validar_paginas(ids_uno, ids_dos)

    identificador = ids_uno[0]
    ruta_detalle = f"/api/mi-coleccion/{identificador[0]}?editorial={quote(identificador[1], safe='')}"

    def validador_pagina(cuerpo_respuesta: bytes) -> None:
        decodificar_pagina(cuerpo_respuesta, "listado")

    resultados: dict[str, list[tuple[float, float]]] = {}
    resultados.update(
        medir_grupo(
            base,
            [(RUTA_PAGINA_1, validador_pagina), (RUTA_PAGINA_2, validador_pagina)],
            token,
            calentamiento,
            peticiones,
            timeout,
        )
    )
    resultados.update(
        medir_grupo(
            base,
            [(ruta_detalle, lambda cuerpo_respuesta: validar_detalle(cuerpo_respuesta, identificador))],
            token,
            calentamiento,
            peticiones,
            timeout,
        )
    )
    resultados.update(
        medir_grupo(
            base,
            [(RUTA_SALUD, validar_salud)],
            None,
            calentamiento,
            peticiones,
            timeout,
        )
    )
    return resultados


def formatear_rango(valores: list[float]) -> str:
    mediana = statistics.median(valores)
    return f"{min(valores):.0f}–{max(valores):.0f} ms (mediana {mediana:.0f} ms)"


def imprimir_resultados(resultados: dict[str, list[tuple[float, float]]]) -> None:
    etiquetas = {
        RUTA_PAGINA_1: "Listado página 1",
        RUTA_PAGINA_2: "Listado página 2",
        RUTA_SALUD: "/health",
    }
    print("Medición en caliente (el calentamiento no cuenta):")
    for ruta, muestras in resultados.items():
        etiqueta = etiquetas.get(ruta, "Detalle de una obra")
        ttfb = [muestra[0] for muestra in muestras]
        total = [muestra[1] for muestra in muestras]
        print(f"- {etiqueta}: total {formatear_rango(total)}; TTFB {formatear_rango(ttfb)}")


def autoprueba() -> None:
    ids_uno = [f"00000000-0000-0000-0000-{numero:012d}" for numero in range(1, 4)]
    ids_dos = [f"00000000-0000-0000-0000-{numero:012d}" for numero in range(101, 104)]
    token_esperado = "token-autoprueba"

    class Manejador(BaseHTTPRequestHandler):
        def log_message(self, formato: str, *argumentos: object) -> None:
            return

        def responder(self, estado: int, cuerpo: bytes, tipo: str) -> None:
            self.send_response(estado)
            self.send_header("Content-Type", tipo)
            self.send_header("Content-Length", str(len(cuerpo)))
            self.end_headers()
            self.wfile.write(cuerpo)

        def do_GET(self) -> None:
            ruta = urlsplit(self.path)
            if ruta.path == "/health":
                self.responder(200, b"Healthy", "text/plain")
                return
            if ruta.path == "/api/mi-coleccion":
                if self.headers.get("Authorization") != f"Bearer {token_esperado}":
                    self.responder(401, b"", "text/plain")
                    return
                consulta = parse_qs(ruta.query)
                if consulta.get("porPagina") != ["24"]:
                    self.responder(400, b"", "text/plain")
                    return
                pagina = consulta.get("pagina", [""])[0]
                identificadores = ids_uno if pagina == "1" else ids_dos if pagina == "2" else []
                cuerpo = json.dumps(
                    {"grupos": [{"obraId": valor, "editorial": "Editorial"} for valor in identificadores]}
                ).encode("utf-8")
                self.responder(200, cuerpo, "application/json")
                return
            if ruta.path.startswith("/api/mi-coleccion/"):
                identificador = ruta.path.removeprefix("/api/mi-coleccion/")
                editorial = parse_qs(ruta.query).get("editorial", [""])[0]
                if self.headers.get("Authorization") != f"Bearer {token_esperado}":
                    self.responder(401, b"", "text/plain")
                    return
                if identificador not in ids_uno + ids_dos or editorial != "Editorial":
                    self.responder(404, b"", "text/plain")
                    return
                cuerpo = json.dumps({"obraId": identificador, "editorial": editorial}).encode("utf-8")
                self.responder(200, cuerpo, "application/json")
                return
            self.responder(404, b"", "text/plain")

    servidor = ThreadingHTTPServer(("127.0.0.1", 0), Manejador)
    hilo = threading.Thread(target=servidor.serve_forever, daemon=True)
    hilo.start()
    try:
        base = f"http://127.0.0.1:{servidor.server_port}"
        resultados = ejecutar_medicion(base, token_esperado, calentamiento=1, peticiones=2, timeout=10)
        if len(resultados) != 4:
            raise AssertionError("la autoprueba no midió los cuatro objetivos")
        for muestras in resultados.values():
            if len(muestras) != 2:
                raise AssertionError("la autoprueba no respetó el número fijo de peticiones")
            for ttfb, total in muestras:
                if not (0 <= ttfb <= total):
                    raise AssertionError("la autoprueba obtuvo tiempos imposibles")

        try:
            ejecutar_medicion(base, "token-incorrecto", calentamiento=0, peticiones=1, timeout=10)
        except ErrorMedicion:
            pass
        else:
            raise AssertionError("la autoprueba aceptó un token incorrecto")

        for invalido in (
            (ids_uno, ids_uno),
            ([], ids_dos),
            (ids_uno, []),
        ):
            try:
                validar_paginas(*invalido)
            except ErrorMedicion:
                continue
            raise AssertionError("la autoprueba aceptó páginas no distintas")

        with tempfile.TemporaryDirectory() as carpeta:
            archivo = Path(carpeta) / "token"
            archivo.write_text(f"  {token_esperado}\n", encoding="utf-8")
            if leer_token(str(archivo)) != token_esperado:
                raise AssertionError("la autoprueba no leyó el token desde archivo")

        anterior = os.environ.pop("COMICTECA_TOKEN", None)
        try:
            try:
                leer_token(None)
            except ErrorMedicion:
                pass
            else:
                raise AssertionError("la autoprueba aceptó una llamada sin token")
        finally:
            if anterior is not None:
                os.environ["COMICTECA_TOKEN"] = anterior
    finally:
        servidor.shutdown()
        servidor.server_close()
        hilo.join(timeout=5)

    print("autoprueba correcta")


def main() -> int:
    parser = argparse.ArgumentParser(description="Mide en caliente la API local de Comicteca.")
    parser.add_argument("--base-url", help="origen de la API, por ejemplo http://localhost:5094")
    parser.add_argument("--token-file", help="archivo con el token; si falta se lee COMICTECA_TOKEN")
    parser.add_argument("--peticiones", type=int, default=10, help="peticiones medidas por objetivo (por defecto 10)")
    parser.add_argument("--calentamiento", type=int, default=2, help="peticiones previas por objetivo (por defecto 2)")
    parser.add_argument("--timeout", type=float, default=60, help="tiempo máximo por petición en segundos")
    parser.add_argument("--autoprueba", action="store_true", help="ejecuta la autoprueba local")
    args = parser.parse_args()

    if args.autoprueba:
        autoprueba()
        return 0
    if not args.base_url:
        parser.error("falta --base-url o --autoprueba")
    if args.peticiones < 1:
        parser.error("--peticiones tiene que ser al menos 1")
    if args.calentamiento < 0:
        parser.error("--calentamiento no puede ser negativo")
    if args.timeout <= 0:
        parser.error("--timeout tiene que ser positivo")

    try:
        token = leer_token(args.token_file)
        resultados = ejecutar_medicion(
            args.base_url,
            token,
            args.calentamiento,
            args.peticiones,
            args.timeout,
        )
    except ErrorMedicion as error:
        print(f"FALLO: {error}", file=sys.stderr)
        return 1

    imprimir_resultados(resultados)
    return 0


if __name__ == "__main__":
    sys.exit(main())
