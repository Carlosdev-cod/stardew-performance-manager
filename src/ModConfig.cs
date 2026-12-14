using System;

namespace StardewPerformanceManager
{
    /// <summary>
    /// Configuración del mod (se genera/lee como <c>config.json</c> junto al manifiesto).
    /// Cada sistema puede activarse o desactivarse de forma independiente, según el proyecto.
    /// </summary>
    public class ModConfig
    {
        // ==========================================================
        // Módulo 1: monitor de FPS / rendimiento
        // ==========================================================

        /// <summary>Activar el contador de FPS en pantalla.</summary>
        public bool EnableFpsMonitor = true;

        /// <summary>Esquina donde se dibuja el monitor: TopLeft | TopRight | BottomLeft | BottomRight.</summary>
        public string MonitorPosition = "TopLeft";

        /// <summary>Margen horizontal en píxeles desde la esquina elegida.</summary>
        public int MonitorOffsetX = 8;

        /// <summary>Margen vertical en píxeles desde la esquina elegida.</summary>
        public int MonitorOffsetY = 8;

        /// <summary>Escala del texto del monitor (0.5 - 2.0).</summary>
        public float MonitorScale = 1f;

        /// <summary>Opacidad del fondo (0 = invisible, 1 = negro sólido).</summary>
        public float MonitorBackgroundOpacity = 0.60f;

        /// <summary>Frecuencia de recálculo de las estadísticas en ms (mínimo 250). El muestreo por fotograma no construye textos.</summary>
        public int MonitorUpdateMs = 500;

        /// <summary>Mostrar el tiempo medio de fotograma en ms.</summary>
        public bool MonitorShowFrameTime = true;

        /// <summary>Mostrar FPS mínimos/máximos recientes.</summary>
        public bool MonitorShowMinMax = true;

        /// <summary>Mostrar el tiempo medio de actualización del juego (Game.Update) en ms.</summary>
        public bool MonitorShowUpdateTime = false;

        /// <summary>Mostrar memoria (GC gestionada y, si el sistema lo permite, working set).</summary>
        public bool MonitorShowMemory = false;

        // ==========================================================
        // Módulo 2: corrección de duplicación en multijugador (máquinas)
        // ==========================================================

        /// <summary>Activar el protocolo de reclamación (claim) con el host para evitar la cosecha duplicada de máquinas.</summary>
        public bool EnableMachineDupeFix = true;

        /// <summary>
        /// Milisegundos que espera un cliente la confirmación del host antes de ejecutar la
        /// acción de todos modos (fail-open: nunca se bloquea una cosecha legítima si el host
        /// no responde).
        /// </summary>
        public int MachineClaimTimeoutMs = 1500;

        // ==========================================================
        // Módulo 3: guard del bug de cofre lleno (móvil)
        // ==========================================================

        /// <summary>Activar el guard de invariante en ItemGrabMenu (bug de duplicación con cofre lleno).</summary>
        public bool EnableChestCursorFix = true;

        // ==========================================================
        // Módulo 4: diagnóstico
        // ==========================================================

        /// <summary>Registrar en el registro de SMAPI los fotogramas largos (picos de rendimiento).</summary>
        public bool EnableDiagnostics = true;

        /// <summary>Umbral en ms a partir del cual se registra un pico.</summary>
        public int SpikeThresholdMs = 80;
    }
}
