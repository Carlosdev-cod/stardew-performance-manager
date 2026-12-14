using System;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;

namespace StardewPerformanceManager
{
    /// <summary>
    /// Monitor de rendimiento en pantalla: FPS, tiempo medio de fotograma, FPS mínimos/máximos
    /// recientes, tiempo medio de actualización (Game.Update) y memoria gestionada (opcional).
    ///
    /// Diseño de costo casi nulo por fotograma (requisito del proyecto):
    /// - el muestreo escribe en arrays circulares de tamaño fijo (sin asignaciones);
    /// - los textos y las mediciones de fuente se reconstruyen solo cada MonitorUpdateMs;
    /// - el overlay se dibuja con una única textura de 1x1 píxel y 2-5 cadenas.
    ///
    /// Se oculta automáticamente cuando hay un menú abierto (requisito: no aparece en los menús).
    /// </summary>
    internal sealed class FpsMonitorModule
    {
        private const int FrameSamples = 240;   // ~4 s de histórico a 60 Hz
        private const int UpdateSamples = 120;  // ~2 s de histórico de Game.Update

        private readonly double[] _frameMs = new double[FrameSamples];
        private readonly double[] _updateMs = new double[UpdateSamples];
        private int _framePos, _frameN;
        private int _updatePos, _updateN;

        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private double _lastFrameAtMs = -1;
        private double _updateStartAtMs;
        private double _nextComputeAtMs;

        // Resultados (recalculados solo por intervalo, nunca por fotograma)
        private string[] _lines = Array.Empty<string>();
        private float _lineHeight = 16f;
        private Vector2 _boxSize;
        private double _fps, _avgFrameMs, _minFps, _maxFps, _avgUpdateMs;
        private bool _drawErrorLogged;

        private Texture2D _whitePixel;
        private bool _hooked;

        // Benchmark (perf_bench)
        private double _benchUntilAtMs = -1;
        private double _benchSumMs, _benchMinMs = double.MaxValue, _benchMaxMs;
        private int _benchFrames;
        private long _benchStartGc;

        internal double CurrentFps => _fps;
        internal double AvgFrameMs => _avgFrameMs;
        internal double AvgUpdateMs => _avgUpdateMs;

        private static ModConfig Config => Instance.Config;
        private static ModEntry Instance => ModEntry.Instance;

        internal FpsMonitorModule() { }

        internal void Enable()
        {
            if (_hooked) return;
            _hooked = true;
            var ev = ModEntry.Api.Events;
            ev.GameLoop.UpdateTicking += OnUpdateTicking;
            ev.GameLoop.UpdateTicked += OnUpdateTicked;
            ev.Display.Rendered += OnRendered;
            ev.Display.RenderedHud += OnRenderedHud;
            ModEntry.Log.Log("Monitor de FPS activado ('perf_monitor off' para desactivarlo).", LogLevel.Info);
        }

        // ---------------------------------------------------------------
        // Muestreo
        // ---------------------------------------------------------------

        private void OnUpdateTicking(object sender, UpdateTickingEventArgs e)
        {
            _updateStartAtMs = _clock.Elapsed.TotalMilliseconds;
        }

        private void OnUpdateTicked(object sender, UpdateTickedEventArgs e)
        {
            double now = _clock.Elapsed.TotalMilliseconds;
            _updateMs[_updatePos] = now - _updateStartAtMs;
            _updatePos = (_updatePos + 1) % UpdateSamples;
            if (_updateN < UpdateSamples) _updateN++;
        }

        private void OnRendered(object sender, RenderedEventArgs e)
        {
            double now = _clock.Elapsed.TotalMilliseconds;
            if (_lastFrameAtMs >= 0)
            {
                double dt = now - _lastFrameAtMs;
                _frameMs[_framePos] = dt;
                _framePos = (_framePos + 1) % FrameSamples;
                if (_frameN < FrameSamples) _frameN++;

                if (_benchUntilAtMs > 0)
                {
                    if (now <= _benchUntilAtMs)
                    {
                        _benchSumMs += dt;
                        _benchFrames++;
                        if (dt < _benchMinMs) _benchMinMs = dt;
                        if (dt > _benchMaxMs) _benchMaxMs = dt;
                    }
                    else
                    {
                        FinishBenchmark();
                    }
                }
            }
            _lastFrameAtMs = now;
        }

        private void OnRenderedHud(object sender, RenderedHudEventArgs e)
        {
            try
            {
                if (!Config.EnableFpsMonitor || !Context.IsWorldReady || Game1.activeClickableMenu != null)
                    return;
                if (_frameN < 5)
                    return; // todavía no hay muestras suficientes

                double now = _clock.Elapsed.TotalMilliseconds;
                if (now >= _nextComputeAtMs)
                {
                    _nextComputeAtMs = now + Math.Max(250, Config.MonitorUpdateMs);
                    Recompute();
                }
                DrawOverlay(e.SpriteBatch);
            }
            catch (Exception ex)
            {
                if (_drawErrorLogged) return;
                _drawErrorLogged = true;
                ModEntry.Log.Log($"[Monitor] Se desactiva el overlay tras un error al dibujar: {ex.Message}", LogLevel.Warn);
                Config.EnableFpsMonitor = false;
            }
        }

        // ---------------------------------------------------------------
        // Cálculo (solo por intervalo)
        // ---------------------------------------------------------------

        private void Recompute()
        {
            int n = _frameN;
            double sum = 0, min = double.MaxValue, max = 0;
            for (int i = 0; i < n; i++)
            {
                double v = _frameMs[i];
                sum += v;
                if (v < min) min = v;
                if (v > max) max = v;
            }
            _avgFrameMs = sum / n;
            _fps = 1000.0 / _avgFrameMs;
            _minFps = max > 0 ? 1000.0 / max : 0;   // FPS mínimo = fotograma más lento
            _maxFps = min > 0 ? 1000.0 / min : 0;   // FPS máximo = fotograma más rápido

            double uSum = 0;
            for (int i = 0; i < _updateN; i++) uSum += _updateMs[i];
            _avgUpdateMs = _updateN > 0 ? uSum / _updateN : 0;

            var lines = new List<string>(5);
            lines.Add(string.Format("FPS {0:0.0}", _fps));
            if (Config.MonitorShowFrameTime)
                lines.Add(string.Format("Frame {0:0.0} ms", _avgFrameMs));
            if (Config.MonitorShowMinMax)
                lines.Add(string.Format("FPS min {0:0.0} / max {1:0.0}", _minFps, _maxFps));
            if (Config.MonitorShowUpdateTime)
                lines.Add(string.Format("Update {0:0.0} ms", _avgUpdateMs));
            if (Config.MonitorShowMemory)
            {
                double gcMb = GC.GetTotalMemory(false) / 1048576.0;
                string line = string.Format("GC {0:0.0} MB", gcMb);
                try
                {
                    double wsMb = Environment.WorkingSet / 1048576.0;
                    line = string.Format("GC {0:0.0} / WS {1:0.0} MB", gcMb, wsMb);
                }
                catch { /* WorkingSet puede no estar disponible en algunas plataformas */ }
                lines.Add(line);
            }
            _lines = lines.ToArray();

            var font = Game1.smallFont;
            if (font != null)
            {
                float scale = Clamp(Config.MonitorScale, 0.5f, 2f);
                float maxW = 0;
                foreach (string s in _lines)
                {
                    float w = font.MeasureString(s).X * scale;
                    if (w > maxW) maxW = w;
                }
                _lineHeight = font.LineSpacing * scale;
                _boxSize = new Vector2(maxW + 12f, _lines.Length * _lineHeight + 12f);
            }
        }

        // ---------------------------------------------------------------
        // Dibujo
        // ---------------------------------------------------------------

        private void DrawOverlay(SpriteBatch b)
        {
            if (_lines.Length == 0 || _boxSize == Vector2.Zero)
                return;

            if (_whitePixel == null)
            {
                _whitePixel = new Texture2D(b.GraphicsDevice, 1, 1);
                _whitePixel.SetData(new[] { Color.White });
            }

            Viewport vp = b.GraphicsDevice.Viewport;
            Vector2 pos = GetPosition(vp);
            var bg = new Rectangle((int)pos.X, (int)pos.Y, (int)_boxSize.X, (int)_boxSize.Y);
            b.Draw(_whitePixel, bg, Color.Black * Clamp(Config.MonitorBackgroundOpacity, 0f, 1f));

            float scale = Clamp(Config.MonitorScale, 0.5f, 2f);
            Vector2 text = pos + new Vector2(6f, 6f);
            for (int i = 0; i < _lines.Length; i++)
            {
                b.DrawString(Game1.smallFont, _lines[i], text + new Vector2(0f, i * _lineHeight), Color.White * 0.95f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }
        }

        private Vector2 GetPosition(Viewport vp)
        {
            int x = Config.MonitorOffsetX;
            int y = Config.MonitorOffsetY;
            switch ((Config.MonitorPosition ?? "TopLeft").ToLowerInvariant())
            {
                case "topright":
                    return new Vector2(vp.X + vp.Width - _boxSize.X - x, vp.Y + y);
                case "bottomleft":
                    return new Vector2(vp.X + x, vp.Y + vp.Height - _boxSize.Y - y);
                case "bottomright":
                    return new Vector2(vp.X + vp.Width - _boxSize.X - x, vp.Y + vp.Height - _boxSize.Y - y);
                default:
                    return new Vector2(vp.X + x, vp.Y + y);
            }
        }

        private static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);

        // ---------------------------------------------------------------
        // Benchmark
        // ---------------------------------------------------------------

        internal void RunBenchmark(string[] args)
        {
            int seconds = 30;
            if (args != null && args.Length > 0 && int.TryParse(args[0], out int s) && s >= 5 && s <= 600)
                seconds = s;

            _benchSumMs = 0;
            _benchMinMs = double.MaxValue;
            _benchMaxMs = 0;
            _benchFrames = 0;
            _benchStartGc = GC.GetTotalMemory(false);
            _benchUntilAtMs = _clock.Elapsed.TotalMilliseconds + seconds * 1000.0;
            ModEntry.Log.Log($"[Bench] Midiendo rendimiento durante {seconds} s... no abras menús durante la medición. El resumen se imprimirá al terminar.", LogLevel.Info);
        }

        private void FinishBenchmark()
        {
            _benchUntilAtMs = -1;
            long endGc = GC.GetTotalMemory(false);
            if (_benchFrames > 0)
            {
                double avg = _benchSumMs / _benchFrames;
                double fpsMin = _benchMaxMs > 0 ? 1000.0 / _benchMaxMs : 0;
                double fpsMax = _benchMinMs < double.MaxValue ? 1000.0 / _benchMinMs : 0;
                ModEntry.Log.Log(string.Format(
                    "[Bench] {0} fotogramas en {1:0.0} s | FPS medio {2:0.0} | fotograma medio {3:0.00} ms | FPS min {4:0.0} / max {5:0.0} | update medio {6:0.0} ms | memoria gestionada {7:0.0} -> {8:0.0} MB",
                    _benchFrames, _benchSumMs / 1000.0, 1000.0 / avg, avg, fpsMin, fpsMax, _avgUpdateMs,
                    _benchStartGc / 1048576.0, endGc / 1048576.0), LogLevel.Info);
            }
            else
            {
                ModEntry.Log.Log("[Bench] No se registraron fotogramas (¿se cerró el juego?).", LogLevel.Warn);
            }
        }
    }
}
