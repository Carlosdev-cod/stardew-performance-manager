# Protocolo de pruebas (Parte 6 del encargo)

Este documento define las pruebas comparativas que el mod necesita **en dispositivo** antes de dar por confirmada cualquier corrección u optimización. El propio mod incluye las herramientas de medición: el monitor de FPS y el comando `perf_bench`, que imprime en la consola de SMAPI un resumen de FPS/fotograma/update/memoria.

## A. Preparación

1. Copia de seguridad de la carpeta de partidas antes de cada bloque.
2. Mismo dispositivo, mismo guardado de prueba, mismas condiciones (ubicación, hora del juego, nº de animales/máquinas).
3. Registro de SMAPI activado (`SMAPI-latest.txt`) para conservar los mensajes `[Máquinas]`/`[Cofres]`/`[Diagnóstico]`.
4. Cada medición se repite 3 veces; se anota la mediana.

## B. Bloques de medición de rendimiento

Ejecutar `perf_bench 60` (60 s) sin abrir menús, en cada bloque:

| Bloque | Configuración | Objetivo |
| --- | --- | --- |
| B0 | Sin el mod (SMAPI vacío) | Línea base |
| B1 | Mod instalado, monitor ON, correcciones OFF | Coste del monitor (debe ser ≈ 0) |
| B2 | Mod completo (correcciones ON) | Coste de los guards |
| B3 | B2 + varios mods cargados (p. ej. Content Patcher + 2–3 mods de contenido) | Interacciones |
| B4 | B2 en zona con muchos NPC (p. ej. día de mercado / pueblo) | NPCs/animaciones |
| B5 | B2 en granja con muchas máquinas y objetos | Máquinas/objetos |
| B6 | B2 en partida multijugador 2+ jugadores | MP |

Comparar: FPS medio, fotograma medio (ms), FPS mínimos, update medio (ms), memoria GC inicial/final. Anomalías: picos registrados por el diagnóstico (`perf_spike`).

## C. Pruebas de corrección de duplicación

### C1 — Máquinas en multijugador (Bug 1)

1. Partida MP con host y cliente A (ambos con el mod) y una máquina con salida lista (p. ej. barril de maduración).
2. Ambos jugadores rodean la máquina y la tocan **a la vez** (contar «3, 2, 1»).
3. Resultado esperado con el mod: solo un jugador recibe el producto; en el log del host/cliente aparece `[Máquinas] Duplicación evitada` o `[Máquinas] acción diferida descartada`.
4. Repetir 10 veces; verificar que **nunca** ambos reciben; verificar que quien recibe, recibe exactamente 1 pila correcta.
5. Repetir con el cliente A tocando 1 s después (sin carrera): debe recibir con normalidad (comprobar el coste de latencia percibido).
6. Host SIN el mod + cliente CON el mod: confirmar fail-open (cosecha normal, aviso de timeout como máximo).
7. Repetir con 3 jugadores.

### C2 — Cofre lleno (Bug 2)

Reproducir el paso a paso del hilo 55464 en Android 1.6.15.3:

1. Llenar un cofre completamente.
2. Tener el objeto a duplicar en el inventario.
3. Tocar/seleccionar el objeto a duplicar.
4. Sostener un objeto del cofre lleno (el «sacrificio»).
5. Volver a tocar el objeto a duplicar.

Resultado esperado con el mod: la pila del inventario **no aumenta**; en el log aparece `[Cofres] Duplicación detectada y corregida …`. Repetir 5 veces; verificar que nunca queda el doble y que nunca desaparece el objeto (invariante de conservación). Verificar también el límite 999 (objeto con pila alta: la corrección debe retirar el exceso exacto).

### C3 — Regresión (no perder objetos)

1. 20 interacciones normales de cofre: guardar, sacar, intercambiar, apilar, click derecho, «organizar», «llenar pilas», cerrar con objeto en el cursor.
2. Verificar que los totales por ID se conservan exactamente (el guard no debe disparar correcciones en operaciones legítimas; si dispara alguna, reportar el mensaje exacto del log).
3. Vender al cubo de envío y a la papelera: totales solo deben disminuir (esto es legítimo y no debe corregirse).

## D. Estabilidad

1. 30 min de juego continuo con el mod completo: sin crashes, sin crecimiento sostenido de memoria (comparar GC al inicio y al final con `perf_status`).
2. Guardar y salir durante una acción diferida pendiente (Bug 1): sin corrupción.
3. MP con cliente que se desconecta a mitad de protocolo: sin bloqueos (fail-open).

## E. Informe

Plantilla mínima por prueba: bloque, configuración del mod, resultado (números), mensajes relevantes del log, y veredicto (correcto / incorrecto con evidencia). Con esos informes se actualiza la tabla §11 de `DIAGNOSTICO.md`.
