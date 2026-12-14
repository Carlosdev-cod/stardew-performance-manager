# Stardew Performance Manager

Mod **no oficial** para Stardew Valley **Android** (SMAPI): corrige dos bugs conocidos de duplicación de objetos, añade un monitor de FPS en pantalla y herramientas de diagnóstico de rendimiento.

- **Juego:** Stardew Valley Android **1.6.15.3**
- **SMAPI:** Android **4.3.2.5** (NRTnarathip) — también compatible con SMAPI 4.x de PC
- **Sistema:** Android 12 · **Arquitectura:** ARM64 · **Multijugador:** cooperativo soportado
- **Idioma de logs/interfaz:** Español

> Estado de verificación honesto: compilado (net6.0, 0 errores) contra firmas verificadas del juego 1.6 y ensamblados reales de SMAPI; **pruebas en dispositivo pendientes**. Consulta `docs/DIAGNOSTICO.md` §11 para el detalle de qué está confirmado, qué es probable y qué falta probar, y `docs/PRUEBAS.md` para el protocolo de pruebas.

---

## Qué hace

| Módulo | Función | Tecnología |
| --- | --- | --- |
| **Corrección 1 — duplicación en máquinas (MP)** | Cuando dos jugadores tocan la misma máquina a la vez, solo uno recibe el producto: protocolo de reclamación con el host (primero gana) con fail-open por timeout. | Harmony (`Object.checkForAction`) + mensajería SMAPI |
| **Corrección 2 — duplicación con cofre lleno (móvil)** | Guard de invariante en el menú de cofre: si un clic crea unidades de la nada (bug de cofre lleno 1.6.15.3), retira exactamente el exceso y lo registra en el log. | Harmony (`ItemGrabMenu.receiveLeftClick/RightClick`) |
| **Monitor de FPS** | FPS, tiempo medio de fotograma (ms), FPS mín/máx recientes, tiempo de update y memoria (opcional); posición, tamaño, opacidad y métricas configurables; se oculta en los menús. | APIs públicas de SMAPI |
| **Diagnóstico** | Registro de fotogramas largos con contexto (ubicación, menú, jugadores, memoria) y benchmark comparativo. | APIs públicas de SMAPI |

Cada módulo se activa/desactiva de forma independiente en `config.json`.

## Instalación (Android)

1. Instala SMAPI Android siguiendo la guía oficial: <https://stardewvalleywiki.com/Modding:Installing_SMAPI_on_Android>.
2. Descomprime el zip del mod **dentro de la carpeta `StardewValley/Mods`** de tu dispositivo (creada por el SMAPI Launcher). Debe quedar: `StardewValley/Mods/StardewPerformanceManager/{StardewPerformanceManager.dll, Manifest.json}`.
3. Inicia el juego desde el SMAPI Launcher. En la consola verás: `Stardew Performance Manager cargado…`.

## Configuración (`config.json`, junto al manifiesto)

| Clave | Por defecto | Descripción |
| --- | --- | --- |
| `EnableFpsMonitor` | `true` | Mostrar el contador en pantalla |
| `MonitorPosition` | `TopLeft` | `TopLeft/TopRight/BottomLeft/BottomRight` |
| `MonitorOffsetX` / `MonitorOffsetY` | `8` | Margen desde la esquina (px) |
| `MonitorScale` | `1.0` | Escala del texto (0.5–2) |
| `MonitorBackgroundOpacity` | `0.60` | Opacidad del fondo (0–1) |
| `MonitorUpdateMs` | `500` | Frecuencia de recálculo (mín. 250 ms) |
| `MonitorShowFrameTime` | `true` | Ms medios por fotograma |
| `MonitorShowMinMax` | `true` | FPS mín/máx recientes |
| `MonitorShowUpdateTime` | `false` | Ms medios de `Game.Update` |
| `MonitorShowMemory` | `false` | Memoria GC (+ working set si disponible) |
| `EnableMachineDupeFix` | `true` | Corrección de duplicación en máquinas (MP) |
| `MachineClaimTimeoutMs` | `1500` | Fail-open: ms de espera al host antes de ejecutar igualmente |
| `EnableChestCursorFix` | `true` | Guard de cofre lleno (móvil) |
| `EnableDiagnostics` | `true` | Registro de picos de rendimiento |
| `SpikeThresholdMs` | `80` | Umbral de fotograma largo |

## Comandos de consola (SMAPI Launcher)

```
perf_help                 lista de comandos
perf_status               estado de módulos + estadísticas + duplicaciones evitadas
perf_monitor on|off      activar/desactivar el monitor (inmediato, se guarda)
perf_pos TopLeft|TopRight|BottomLeft|BottomRight
perf_scale 1.25          escala del texto
perf_opacity 0.5          opacidad del fondo
perf_bench 60             benchmark de 60 s con resumen FPS/fotograma/update/memoria
perf_spike 100            umbral (ms) de picos
perf_fixes machines on|off    corrección de máquinas (reinicia para aplicar)
perf_fixes chest on|off       guard de cofre (reinicia para aplicar)
```

## Compilar desde el código

1. Requisitos: SDK de .NET 6+ (`dotnet`).
2. Coloca en `libs/` (no se incluye en el repo) las DLL de tu instalación:
   - `Stardew Valley.dll` (juego real, extraído por el SMAPI Launcher de tu dispositivo),
   - `StardewModdingAPI.dll` y `SMAPI.Toolkit.CoreInterfaces.dll` (de tu instalación de SMAPI),
   - `0Harmony.dll` (incluido con SMAPI),
   - (MonoGame se descarga como paquete NuGet de solo referencia).
3. `cd src && dotnet build -c Release`
4. El zip instalable se arma con la carpeta `StardewPerformanceManager/` (`dll` + `Manifest.json`).

El binario publicado se compiló contra firmas del juego verificadas una a una con el código descompilado 1.6 (ver `docs/DIAGNOSTICO.md`).

## Limitaciones conocidas (versión 0.1.0)

- La ventana de carrera de la recogida con imán (debris) no está cerrada (fase 2).
- "Dos jugadores toman el mismo objeto de una mesa/mueble" (genérico) no está cubierto (fase 2).
- La causa raíz exacta del bug móvil del cofre no es inspeccionable sin el código del build móvil; la corrección funciona por invariante de conservación (probable, pendiente de prueba en dispositivo).
- El protocolo de máquinas añade una latencia de confirmación (normalmente <100 ms) en multijugador.

## Documentación

- `docs/DIAGNOSTICO.md` — diagnóstico técnico de los bugs, optimizaciones clasificadas por evidencia y arquitectura.
- `docs/PRUEBAS.md` — protocolo de pruebas comparativas en dispositivo.

## Licencia

MIT — ver `LICENSE`. Stardew Valley es propiedad de ConcernedApe; este mod no está afiliado ni respaldado por él ni por los autores de SMAPI o del port Android.
