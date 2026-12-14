using System;
using System.Diagnostics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;

namespace StardewPerformanceManager
{
    /// <summary>
    /// Registro de fotogramas largos (picos de rendimiento) con contexto.
    /// Cada pico se registra como máximo cada 30 s para no inundar el log de SMAPI.
    /// El contexto incluye ubicación actual, si hay menú abierto, jugadores conectados y
    /// memoria gestionada: con varios picos repetidos en la misma ubicación se puede
    /// identificar al culpable (mod, máquina, granja saturada, etc.).
    /// </summary>
    internal sealed class SpikeLogger
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double _updateStartAtMs;
        private double _cooldownUntilMs;
        internal int SpikesLogged;

        internal SpikeLogger() { }

        internal void Enable()
        {
            var ev = ModEntry.Api.Events;
            ev.GameLoop.UpdateTicking += OnUpdateTicking;
            ev.GameLoop.UpdateTicked += OnUpdateTicked;
            ModEntry.Log.Log($"[Diagnóstico] Registro de picos activo (umbral {ModEntry.Instance.Config.SpikeThresholdMs} ms; 'perf_spike &lt;ms&gt;' para cambiarlo).", LogLevel.Info);
        }

        private void OnUpdateTicking(object sender, UpdateTickingEventArgs e)
        {
            _updateStartAtMs = _clock.Elapsed.TotalMilliseconds;
        }

        private void OnUpdateTicked(object sender, UpdateTickedEventArgs e)
        {
            try
            {
                double ms = _clock.Elapsed.TotalMilliseconds - _updateStartAtMs;
                double now = _clock.Elapsed.TotalMilliseconds;
                var config = ModEntry.Instance.Config;
                if (ms < config.SpikeThresholdMs || now < _cooldownUntilMs)
                    return;
                _cooldownUntilMs = now + 30000;
                SpikesLogged++;

                int players = 0;
                try
                {
                    foreach (var p in ModEntry.Api.Multiplayer.GetConnectedPlayers())
                        players++;
                }
                catch { /* solo informativo */ }

                string location = Game1.currentLocation != null ? Game1.currentLocation.NameOrUniqueName : "-";
                bool menuOpen = Game1.activeClickableMenu != null;
                double gcMb = GC.GetTotalMemory(false) / 1048576.0;
                ModEntry.Log.Log(
                    $"[Diagnóstico] Fotograma largo: {ms:0.0} ms de actualización · ubicación '{location}' · menú abierto: {(menuOpen ? "sí" : "no")} · jugadores conectados: {players} · memoria gestionada: {gcMb:0.0} MB",
                    LogLevel.Debug);
            }
            catch
            {
                // Diagnóstico: nunca debe romper el juego.
            }
        }
    }
}
