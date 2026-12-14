using System;
using HarmonyLib;
using StardewModdingAPI;
using StardewModdingAPI.Events;

namespace StardewPerformanceManager
{
    /// <summary>
    /// Punto de entrada del mod. Orquesta los módulos (monitor, correcciones de bugs,
    /// diagnóstico) y registra los comandos de consola <c>perf_*</c>.
    /// Cada módulo se activa o desactiva de forma independiente mediante config.json.
    /// </summary>
    public class ModEntry : Mod
    {
        internal static ModEntry Instance;
        internal static IModHelper Api;
        internal static IMonitor Log;
        internal static string ModId;

        internal ModConfig Config;
        private Harmony _harmony;
        private FpsMonitorModule _monitor;
        private MachineClaimFix _machineFix;
        private ChestCursorFix _chestFix;
        private SpikeLogger _spikes;

        public override void Entry(IModHelper helper)
        {
            Instance = this;
            Api = helper;
            Log = Monitor;
            ModId = ModManifest.UniqueID;
            Config = helper.ReadConfig<ModConfig>();
            _harmony = new Harmony(ModManifest.UniqueID);

            _monitor = new FpsMonitorModule();
            _spikes = new SpikeLogger();

            // Bug 1 — duplicación en multijugador al cosechar la misma máquina.
            if (Config.EnableMachineDupeFix)
            {
                _machineFix = new MachineClaimFix();
                _machineFix.Enable(_harmony);
            }
            else
            {
                Monitor.Log("[Máquinas] Corrección anti-duplicación desactivada en config.json (EnableMachineDupeFix=false).", LogLevel.Info);
            }

            // Bug 2 — duplicación al manipular el inventario con un cofre lleno (móvil).
            if (Config.EnableChestCursorFix)
            {
                _chestFix = new ChestCursorFix();
                _chestFix.Enable(_harmony);
            }
            else
            {
                Monitor.Log("[Cofres] Guard de invariante desactivado en config.json (EnableChestCursorFix=false).", LogLevel.Info);
            }

            if (Config.EnableFpsMonitor)
                _monitor.Enable();

            if (Config.EnableDiagnostics)
                _spikes.Enable();

            RegisterCommands();
            helper.Events.GameLoop.GameLaunched += OnGameLaunched;
        }

        private void OnGameLaunched(object sender, GameLaunchedEventArgs e)
        {
            GmcmCompat.TryRegister(this);
            Monitor.Log("Stardew Performance Manager cargado. Escribe 'perf_help' en la consola de SMAPI para ver los comandos disponibles.", LogLevel.Info);
        }

        // ---------------------------------------------------------------
        // Comandos de consola (funcionan en el SMAPI Launcher de Android)
        // ---------------------------------------------------------------

        private void RegisterCommands()
        {
            var c = Api.ConsoleCommands;
            c.Add("perf_help", "Lista los comandos del mod.", (name, args) => PrintHelp());
            c.Add("perf_status", "Muestra el estado de los módulos y las estadísticas actuales.", (name, args) => PrintStatus());
            c.Add("perf_monitor", "Activa o desactiva el monitor de FPS (on|off).", (name, args) => ToggleMonitor(args));
            c.Add("perf_pos", "Posición del monitor: TopLeft|TopRight|BottomLeft|BottomRight.", (name, args) => SetPosition(args));
            c.Add("perf_scale", "Escala del texto del monitor (0.5-2).", (name, args) => SetScale(args));
            c.Add("perf_opacity", "Opacidad del fondo del monitor (0-1).", (name, args) => SetOpacity(args));
            c.Add("perf_bench", "Benchmark de N segundos (5-600, por defecto 30): imprime FPS/frame/update/memoria.", (name, args) => _monitor.RunBenchmark(args));
            c.Add("perf_spike", "Umbral en ms para registrar fotogramas largos (por defecto 80).", (name, args) => SetSpikeThreshold(args));
            c.Add("perf_fixes", "Activa/desactiva correcciones (machines|chest + on|off). Requiere reiniciar el juego para aplicar el cambio.", (name, args) => ToggleFix(args));
        }

        private void PrintHelp()
        {
            string[] help =
            {
                "perf_status                 — estado de los módulos y estadísticas actuales",
                "perf_monitor on|off         — activa/desactiva el monitor de FPS (efecto inmediato)",
                "perf_pos <esquina>          — TopLeft|TopRight|BottomLeft|BottomRight",
                "perf_scale <0.5-2>          — escala del texto del monitor",
                "perf_opacity <0-1>          — opacidad del fondo del monitor",
                "perf_bench [segundos]       — mide y resume FPS/fotograma/update/memoria (mín. 5 s)",
                "perf_spike <ms>             — umbral para registrar fotogramas largos",
                "perf_fixes machines on|off  — corrección anti-duplicación de máquinas (reinicia para aplicar)",
                "perf_fixes chest on|off     — guard de cofre lleno (reinicia para aplicar)"
            };
            foreach (string h in help)
                Monitor.Log(h, LogLevel.Info);
        }

        private void PrintStatus()
        {
            var cfg = Config;
            Monitor.Log($"Módulos: monitor={OnOff(cfg.EnableFpsMonitor)} (pos={cfg.MonitorPosition}) · máquinas={OnOff(cfg.EnableMachineDupeFix)} · cofres={OnOff(cfg.EnableChestCursorFix)} · diagnóstico={OnOff(cfg.EnableDiagnostics)}", LogLevel.Info);
            Monitor.Log($"Monitor: FPS {_monitor.CurrentFps:0.0} · fotograma {_monitor.AvgFrameMs:0.0} ms · update {_monitor.AvgUpdateMs:0.0} ms", LogLevel.Info);
            Monitor.Log($"Correcciones: duplicaciones evitadas — máquinas {MachineClaimFix.DupesPrevented}, cofres {ChestCursorFix.DupesPrevented} · acciones diferidas {MachineClaimFix.DeferredActions} · picos registrados {_spikes.SpikesLogged}", LogLevel.Info);
        }

        private static string OnOff(bool b) => b ? "ON" : "OFF";

        private void ToggleMonitor(string[] args)
        {
            if (args == null || args.Length == 0 || (args[0].ToLowerInvariant() != "on" && args[0].ToLowerInvariant() != "off"))
            {
                Monitor.Log("Uso: perf_monitor on|off", LogLevel.Info);
                return;
            }
            bool on = args[0].ToLowerInvariant() == "on";
            Config.EnableFpsMonitor = on;
            Api.WriteConfig(Config);
            if (on) _monitor.Enable();
            Monitor.Log($"Monitor de FPS: {OnOff(on)} (guardado en config.json).", LogLevel.Info);
        }

        private void SetPosition(string[] args)
        {
            string p = args != null && args.Length > 0 ? args[0] : "";
            string norm = p.ToLowerInvariant();
            if (norm != "topleft" && norm != "topright" && norm != "bottomleft" && norm != "bottomright")
            {
                Monitor.Log("Uso: perf_pos TopLeft|TopRight|BottomLeft|BottomRight", LogLevel.Info);
                return;
            }
            Config.MonitorPosition = norm;
            Api.WriteConfig(Config);
            Monitor.Log($"Posición del monitor: {norm} (guardado).", LogLevel.Info);
        }

        private void SetScale(string[] args)
        {
            if (args == null || args.Length == 0 || !float.TryParse(args[0], out float v))
            {
                Monitor.Log("Uso: perf_scale 0.5-2 (ej.: perf_scale 1.25)", LogLevel.Info);
                return;
            }
            Config.MonitorScale = Math.Clamp(v, 0.5f, 2f);
            Api.WriteConfig(Config);
            Monitor.Log($"Escala del monitor: {Config.MonitorScale:0.00} (guardado).", LogLevel.Info);
        }

        private void SetOpacity(string[] args)
        {
            if (args == null || args.Length == 0 || !float.TryParse(args[0], out float v))
            {
                Monitor.Log("Uso: perf_opacity 0-1 (ej.: perf_opacity 0.5)", LogLevel.Info);
                return;
            }
            Config.MonitorBackgroundOpacity = Math.Clamp(v, 0f, 1f);
            Api.WriteConfig(Config);
            Monitor.Log($"Opacidad del fondo: {Config.MonitorBackgroundOpacity:0.00} (guardada).", LogLevel.Info);
        }

        private void SetSpikeThreshold(string[] args)
        {
            if (args == null || args.Length == 0 || !int.TryParse(args[0], out int v) || v < 10)
            {
                Monitor.Log("Uso: perf_spike <ms> (mínimo 10, ej.: perf_spike 100)", LogLevel.Info);
                return;
            }
            Config.SpikeThresholdMs = v;
            Api.WriteConfig(Config);
            Monitor.Log($"Umbral de picos: {v} ms (guardado).", LogLevel.Info);
        }

        private void ToggleFix(string[] args)
        {
            if (args == null || args.Length < 2)
            {
                Monitor.Log("Uso: perf_fixes machines on|off   o   perf_fixes chest on|off (reinicia el juego para aplicarlo).", LogLevel.Info);
                return;
            }
            string which = args[0].ToLowerInvariant();
            string state = args[1].ToLowerInvariant();
            if ((which != "machines" && which != "chest") || (state != "on" && state != "off"))
            {
                Monitor.Log("Uso: perf_fixes machines on|off   o   perf_fixes chest on|off", LogLevel.Info);
                return;
            }
            if (which == "machines") Config.EnableMachineDupeFix = state == "on";
            else Config.EnableChestCursorFix = state == "on";
            Api.WriteConfig(Config);
            Monitor.Log($"Corrección '{which}': {state}. Reinicia el juego para aplicar el cambio.", LogLevel.Info);
        }
    }
}
