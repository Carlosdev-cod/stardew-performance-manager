# Diagnóstico técnico y arquitectura — Stardew Performance Manager

> Versión del documento: 0.1.0 · Entorno objetivo: Stardew Valley Android 1.6.15.3 · SMAPI Android 4.3.2.5 · Android 12 · ARM64 · multijugador cooperativo.
>
> Estado de verificación global: **análisis de código y compilación realizados; pruebas en dispositivo PENDIENTES** (ver §11).

Fuentes consultadas:
- Código descompilado de Stardew Valley 1.6 (`Dannode36/StardewValleyDecompiled`, ramas `main`): `Object.cs`, `Debris.cs`, `ItemGrabMenu.cs`, `MenuWithInventory.cs`, `InventoryMenu.cs`, `IClickableMenu.cs`, `DayTimeMoneyBox.cs`, `Game1.cs`, `Farmer.cs`, `Item.cs`, `Netcode/NetBool.cs`.
- SMAPI oficial: instalador 4.5.2 (ensamblados y `StardewModdingAPI.xml` reales, usados para compilar y verificar firmas de eventos, `ICommandHelper.Add`, `IMultiplayerHelper.SendMessage`, `Multiplayer.ModMessageReceived`, `IModRegistry.GetApi`).
- Foro oficial: hilo del bug multijugador (7549) y hilo del bug de cofre lleno móvil (55464).
- Wiki de modding: Installing SMAPI on Android, Modder Guide.
- Port SMAPI Android (`NRTnarathip/SMAPI-Android-1.6`, `SMAPILoader`).

---

## 1. Causas identificadas de los dos bugs

### Bug 1 — Duplicación por interacciones simultáneas en multijugador

**Causa raíz confirmada por análisis de código.** El juego otorga los objetos de mundo "de una sola vez" (máquinas listas, objetos interactivos) **en la máquina del jugador que interactúa, sin ninguna validación de primera-reclamación por parte del host**.

En `Object.CheckForActionOnMachine` (código descompilado, líneas 4456–4497):

```csharp
Object objectThatWasHeld = heldObject.Value;
if (who.IsLocalPlayer)                       // solo en la máquina del jugador que toca
{
    heldObject.Value = null;                  // escritura de netfield (el último en escribir gana)
    if (!who.addItemToInventoryBool(objectThatWasHeld))  // ENTREGA LOCAL e inmediata
    { ... }
}
heldObject.Value = null;
readyForHarvest.Value = false;
```

Cuando dos clientes tocan la misma máquina en la misma ventana de sincronización (típicamente 100–300 ms):
1. Ambos ven `readyForHarvest = true` en su simulación local (el estado del host aún no les ha llegado).
2. Ambos ejecutan la entrega a su propio inventario (cada cliente es dueño de los netfields de su granjero).
3. Ambos escriben `heldObject.Value = null`; gana el último.
4. Resultado: **dos productos, una máquina**. Coincide con el reporte del foro y con el reporte clásico «dos jugadores recogen el producto de la misma máquina al mismo tiempo».

Modelo de autoridad observado (documentado también por la wiki de multijugador):
- El host es autoridad del estado del mundo (objetos, `readyForHarvest`, etc.).
- Cada peer es autoridad de los netfields de **su propio** granjero (inventario incluido).
- Las interacciones por "prompt" del mundo **no pasan por validación del host antes de concederse localmente**.

Debris con imán (`Debris.updateChunks`): el host elige al receptor (`player.Value`, netfield sincronizado) y solo la máquina del receptor ejecuta `Debris.collect` (líneas 753–791). Es más seguro, pero existe una **ventana de carrera por latencia** de la sincronización de `player.Value`: en el rango de 1–2 ticks las dos máquinas pueden tener vistas distintas del receptor. Esa ventana NO se corrige en esta versión (ver §10, fase 2).

### Bug 2 — Duplicación al manipular objetos con un cofre lleno (móvil 1.6.15.3, build 26177)

**Causa raíz móvil NO inspeccionable aquí** (no existe descompilación pública del build móvil 26177; el código móvil no es el mismo binario que el de PC). Lo confirmado:

- Reporte oficial del foro (hilo 55464): reproducido con cofre 100 % lleno; seleccionar el objeto del inventario, sostener un objeto del cofre y volver a tocar el objeto del inventario duplica la pila (x2, tope de 999, sin crash).
- Análisis del flujo de `ItemGrabMenu.receiveLeftClick` en PC (líneas 866–1047): todo el intercambio cursor/inventario/cofre conserva un **invariante**: el total de unidades de un ID entre `(cursor + inventario del jugador + cofre)` no cambia en un clic legítimo (gracias por el análisis de los casos: tomar del cofre, intercambiar, vender, apilar, organizar, llenar pilas).
- Hipótesis técnica razonada (probable, no probada): la capa táctil del port móvil re-expide o duplica parte del manejo del click sobre `ItemGrabMenu`/`MenuWithInventory.heldItem` cuando el cofre está lleno, de modo que el objeto devuelto al inventario se aplica dos veces (pila x2, capada a 999) o se reinserta además del intercambio.

La corrección implementada NO depende de conocer el mecanismo exacto móvil: es un **guard de invariante** (§3).

## 2. Clases y métodos implicados

| Bug | Clase | Miembro | Papel |
| --- | --- | --- | --- |
| 1 | `StardewValley.Object` | `checkForAction(Farmer who, bool justCheckingForActivity = false)` | Entrada de interacción; contiene `CheckForActionOnMachine` (cosecha de máquina) |
| 1 | `StardewValley.Object` | `readyForHarvest` (`NetBool`), `heldObject` (`NetRef<Object>`) | Estado de la máquina (sincronizado) |
| 1 | `StardewValley.Farmer` | `addItemToInventoryBool(Item, bool)` | Entrega local del objeto |
| 1 | `StardewValley.Debris` | `updateChunks`, `collect(Farmer, Chunk)`, `shouldControlThis` | Recogida con imán (autoridad del host; ventana de carrera) |
| 1 | `StardewValley.Game1` | `IsMultiplayer`, `IsMasterGame`, `MasterPlayer.UniqueMultiplayerID` | Contexto MP / identidad del host |
| 2 | `StardewValley.Menus.ItemGrabMenu` | `receiveLeftClick(int, int, bool)`, `receiveRightClick(int, int, bool)` | Entrada de click del menú cofre/inventario |
| 2 | `StardewValley.Menus.MenuWithInventory` | `heldItem` (propiedad), `inventory` (`InventoryMenu`) | Cursor del menú e inventario del jugador |
| 2 | `StardewValley.Menus.ItemGrabMenu` | `ItemsToGrabMenu` (`InventoryMenu`) | Lado del contenedor (cofre) |
| 2 | `StardewValley.Item` | `Stack`, `QualifiedItemId` | Cantidades por ID para el invariante |
| Monitor | `StardewValley.Game1` | `smallFont`, `activeClickableMenu` | Fuente y ocultación del overlay |

Todas las firmas anteriores fueron verificadas contra el código descompilado 1.6 antes de programar (regla 13/14 del encargo); el mod compila sin errores contra ensamblados de SMAPI reales y firmas del juego verificadas.

## 3. Evidencia (código + documentación)

- `Object.cs` líneas 4452–4524 (entrega local `who.IsLocalPlayer` sin validación del host) — **confirmado por análisis del código**.
- `Debris.cs` líneas 594–625 (`findBestPlayer`, `shouldControlThis`: el host o el dueño de la ubicación temporal controla el debris) y 753–793 (`player.Value.IsLocalPlayer` ejecuta la entrega) — **confirmado por análisis del código**.
- `ItemGrabMenu.cs` líneas 866–1047 y `MenuWithInventory.cs` (propiedad `heldItem`, campo `inventory`) — invariante de conservación verificado por análisis del código en todos los caminos del click.
- Foro oficial, hilo 7549 (multiplayer duplication glitch): «artefacto de cómo está programado por los retrasos entre las dos consolas» — coincide con el mecanismo de ventana de sincronización.
- Foro oficial, hilo 55464 (mobile full-chest dupe): pasos de reproducción y comportamiento x2/999 — coincide con la entrega doble del mismo stack.
- SMAPI `StardewModdingAPI.xml` 4.5.2: `IMultiplayerEvents.ModMessageReceived`, `ModMessageReceivedEventArgs.ReadAs<T>`, `IMultiplayerHelper.SendMessage<T>(T, string, string[], long[])`, `ICommandHelper.Add(string, string, Action<string, string[]>)` — verificados en el XML oficial y usados para compilar.

## 4. Optimizaciones investigadas (Parte 2 del encargo)

Hallazgo central: **Stardew Valley 1.6 ya incorpora gran parte de la optimización de bajo nivel** que un mod podría plantear (p. ej. el reloj del HUD construye texto con `StringBuilder` reutilizados en `DayTimeMoneyBox.draw`, líneas 381–478; no hay strings por fotograma). Las oportunidades restantes seguras son pocas y pequeñas; las grandes están o en el motor (MonoGame/xTile) o exigirían eliminar comportamientos legítimos, lo que las reglas del encargo prohíben.

Clasificación (según la evidencia):

| # | Optimización | Clasificación | Motivo |
| --- | --- | --- | --- |
| O1 | Monitor de FPS/rendimiento con muestreo de costo ~0 (arrays circulares, textos cada 500 ms) | **Confirmada y segura** | Solo APIs públicas de SMAPI; nada del juego se altera |
| O2 | Diagnóstico de picos (`perf_spike`) con contexto + benchmark A/B (`perf_bench`) | **Confirmada y segura** | Igual que O1; da la evidencia para decidir optimizaciones futuras |
| O3 | Cachear el texto del reloj del HUD | **No aplicable** | El juego ya lo hace con StringBuilders reutilizados (1.6) |
| O4 | Saltar actualización de partículas/`TemporaryAnimatedSprite` fuera de pantalla | **Experimental — no incluida** | Cambia fase/tiempo de animaciones visibles al volver; algunas son gameplay; ganancia pequeña |
| O5 | Limitar frecuencia de pathfinding de NPCs/animales fuera de pantalla | **No recomendable (por ahora)** | Cambia tiempos de llegada legítimos (mecánica) → viola reglas 6–7 del encargo |
| O6 | Reducir partículas de lluvia/nieve, calidad de luz | **Rechazada por diseño** | Es «conseguir FPS desactivando efectos», exactamente lo que el encargo prohíbe |
| O7 | Ajustes de frame pacing (vsync/fixed timestep) por consola | **Experimental — no incluida por defecto** | `Game1.graphics`/opciones del motor pueden no comportarse igual en el port; se deja documentada para pruebas manuales |
| O8 | Correcciones anti-duplicación (Bugs 1 y 2) | **Probable (pendiente de prueba en dispositivo)** | Reduce trabajo repetido de repetición/inconsistencia y, sobre todo, protege integridad de partidas |

Qué SÍ entrega esta versión: O1, O2, O8. El resto queda documentado con su clasificación para decisiones futuras (fase 2), cumpliendo la regla de no inflar «optimizaciones» que no puedan demostrarse.

## 5. Operaciones optimizables de forma segura

- Muestreo de rendimiento propio (eventos SMAPI `UpdateTicking/Ticked/Rendered/RenderedHud`) sin asignaciones por fotograma.
- Cálculo de estadísticas por intervalo (no por fotograma), incluida la medición del ancho de fuente.
- Los guards anti-duplicación solo trabajan en eventos discretos (clics/interacciones), nunca por fotograma.

## 6. Métodos que requieren Harmony

| Método | Módulo | Necesidad |
| --- | --- | --- |
| `Object.checkForAction` | MachineClaimFix (Bug 1) | No existe API pública para interceptar la interacción con máquinas |
| `ItemGrabMenu.receiveLeftClick` | ChestCursorFix (Bug 2) | No existe API pública para observar el estado cursor/inventario/cofre en un click |
| `ItemGrabMenu.receiveRightClick` | ChestCursorFix (Bug 2) | Ídem para click derecho |

El resto del mod usa exclusivamente APIs públicas de SMAPI (eventos, config, comandos, mensajes mod, registro de APIs).

## 7. Funciones implementadas con APIs públicas

- Monitor: `IGameLoopEvents.UpdateTicking/Ticked`, `IDisplayEvents.Rendered/RenderedHud`.
- Overlay: `RenderedHudEventArgs.SpriteBatch` + `Game1.smallFont` (acceso de solo lectura, sin Harmony).
- Mensajería del protocolo de reclamación: `IMultiplayerHelper.SendMessage` + `Multiplayer.ModMessageReceived` (con `ReadAs<T>`).
- Configuración: `ReadConfig/WriteConfig` (+ integración opcional con GMCM vía `IModRegistry.GetApi`, por reflexión y tolerante a fallos).
- Comandos de consola: `ICommandHelper.Add` (disponibles en el SMAPI Launcher de Android).

## 8. Conflictos posibles con otros mods

- **Mods de cofres/organización** (Chests Anywhere, Better Chests/Automate, "Organize"-style): comparten `ItemGrabMenu`; el guard es pasivo (no altera clicks; solo corrige estados anómalos con delta > 0), por lo que no cambia su comportamiento. Si otro mod crea items legítimamente dentro de un click con delta > 0 no contemplado, se activaría una corrección; el incidente queda registrado en el log de SMAPI para auditarlo (y el módulo se puede apagar).
- **Mods anti-dupe existentes**: si ya usas otro mod que patchea `checkForAction`/`ItemGrabMenu`, puede haber doble procesamiento; en ese caso desactiva uno de los dos (`perf_fixes machines off` / `perf_fixes chest off`).
- **Mods de UI/overlays** (UI Info Suite y similares): posible solape visual de esquinas → mover con `perf_pos`/`perf_scale`.
- **GMCM**: la integración es opcional y por reflexión; si su API difiere, se registra un aviso y no rompe nada.

## 9. Riesgos para el multijugador y mitigaciones

| Riesgo | Mitigación implementada |
| --- | --- |
| Pérdida de objetos si el protocolo de claim falla | **Fail-open**: timeout de `MachineClaimTimeoutMs` (1500 ms) ejecuta la acción igualmente; nunca se bloquea una cosecha legítima indefinidamente |
| Host sin el mod instalado | El cliente no recibe respuesta → fail-open (comportamiento vanilla). El mensaje solo se envía si el juego está en MP |
| Denegación injusta | La ventana de exclusión es de 2,5 s por máquina concreta (ubicación+tile+ID); cosechar otra máquina distinta nunca se ve afectado |
| Desincronización | El protocolo no toca netfields del juego: solo pospone/repite la llamada original `checkForAction`, que es la que el propio juego ya ejecutaría |
| Cliente actúa sobre máquina ya cosechada | Doble comprobación: el host deniega si ya hay claim reciente, y el cliente re-verifica `readyForHarvest` antes de ejecutar |
| Bug 2 en MP | El guard solo ajusta el inventario local del jugador que sufrió el duplicado (cada peer es dueño de su inventario); el cofre no se toca |
| División de estado | Ningún módulo escribe en archivos de guardado (regla 8 del encargo) |

## 10. Arquitectura del mod

```
ModEntry (orquestación + comandos perf_*)
├── ModConfig (config.json; recarga vía GMCM opcional)
├── FpsMonitorModule        [APIs públicas]      Monitor en pantalla + perf_bench
├── SpikeLogger            [APIs públicas]       Registro de picos con contexto
├── MachineClaimFix         [Harmony + mensajes]  Bug 1: claim host→cliente (fail-open)
├── ChestCursorFix          [Harmony]             Bug 2: invariante (cursor+inv+cofre)
└── GmcmCompat              [reflexión opcional]  Integración GMCM si está disponible
```

Flujo del protocolo de reclamación (Bug 1):

```
Cliente (toca máquina con salida) ──claim──▶ Host
                                              ¿reclamada en 2,5 s?
                                     no ──respuesta aprobada──▶ Cliente ejecuta checkForAction
                                     sí ──respuesta denegada──▶ Cliente descarta (duplicación evitada)
Cliente sin respuesta en 1500 ms ─────────────────────▶ fail-open: ejecuta igualmente
```

Cada módulo se activa/desactiva por `config.json` (o `perf_fixes … on|off` + reinicio).

Decisiones técnicas clave:
1. **Guard pasivo para Bug 2** (no intercepta el click): minimize interferencias; corrige solo el estado anómalo verificado.
2. **Fail-open en Bug 1**: la integridad de partidas y la no pérdida de objetos priman sobre la exclusividad perfecta (reglas 7/9/12 del encargo).
3. **Nada por fotograma**: todo el muestreo es O(1) en arrays fijos; textos/estadísticas solo cada 500 ms.
4. **Sin escritura de guardados**; sin dependencias de paquetes NuGet en el zip final; `MonoGame.Framework` solo como referencia de compilación.

## 11. Estado honesto de verificación

| Elemento | Estado |
| --- | --- |
| Firmas de API del juego y de SMAPI | Confirmado por análisis de fuentes (decomp 1.6 + XML oficial de SMAPI 4.5.2) |
| Compilación (net6.0, 0 errores/0 avisos) | Confirmada en este entorno, contra referencias reales de SMAPI/Harmony y firmas verificadas del juego |
| Enlazado en el juego real (tiempo de ejecución) | **Técnicamente probable, no probado en dispositivo** (se compilaron firmas verificadas una a una; el comportamiento de un port puede diferir) |
| Bug 1 corregido en MP real | Pendiente de prueba en dispositivo (protocolo en `docs/PRUEBAS.md`) |
| Bug 2 corregido en móvil real | Pendiente de prueba en dispositivo |
| Monitor de FPS en Android | Pendiente de prueba en dispositivo |
| Rendimiento del monitor | Confirmado por diseño (sin asignaciones por fotograma); medir con `perf_bench` |

Fase 2 (propuesta, no implementada): ventana de carrera de debris con imán; guard de "tomar objeto de mesa/mueble simultáneo"; protocolo de claim para recogidas por prompt genéricas; verificación en dispositivo de los O4/O7 si se decide activarlos.
