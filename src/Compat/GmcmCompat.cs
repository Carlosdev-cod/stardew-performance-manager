using System;
using System.Reflection;
using StardewModdingAPI;

namespace StardewPerformanceManager
{
    /// <summary>
    /// Integración opcional con Generic Mod Config Menu (GMCM) si está instalado.
    ///
    /// GMCM puede no estar disponible en SMAPI Android o puede cambiar de firma entre
    /// versiones, por lo que la integración es por reflexión y totalmente tolerante a fallos:
    /// si algo no encaja, se registra un aviso y la configuración sigue siendo gestionable
    /// mediante config.json y los comandos 'perf_*' de la consola de SMAPI.
    /// </summary>
    internal static class GmcmCompat
    {
        public static void TryRegister(ModEntry owner)
        {
            try
            {
                object api = ModEntry.Api.ModRegistry.GetApi("spacechase0.GenericModConfigMenu");
                if (api == null)
                {
                    ModEntry.Log.Log("[GMCM] Generic Mod Config Menu no detectado: usa config.json o los comandos 'perf_*'.", LogLevel.Info);
                    return;
                }

                var config = owner.Config;
                var flags = BindingFlags.Public | BindingFlags.Instance;

                // API clásica (RegisterModConfig) o nueva (Register): la que exista.
                MethodInfo register = api.GetType().GetMethod("RegisterModConfig", flags);
                object[] registerArgs =
                {
                    owner.ModManifest,
                    (Action)(() => ReloadConfig(owner)),
                    (Action)(() => SaveConfig(owner))
                };
                if (register != null)
                {
                    register.Invoke(api, registerArgs);
                }
                else
                {
                    MethodInfo regNew = api.GetType().GetMethod("Register", flags, new[] { typeof(IManifest), typeof(Action), typeof(Action) });
                    if (regNew == null)
                    {
                        ModEntry.Log.Log("[GMCM] API de GMCM no reconocida: usa config.json o los comandos 'perf_*'.", LogLevel.Info);
                        return;
                    }
                    regNew.Invoke(api, registerArgs);
                }

                AddBool(api, flags, owner, "Monitor de FPS", "Muestra el contador de FPS en pantalla.",
                    () => config.EnableFpsMonitor, v => config.EnableFpsMonitor = v);
                AddBool(api, flags, owner, "Corrección: duplicación en máquinas (MP)", "Protocolo de reclamación con el host para evitar cosechas duplicadas de máquinas.",
                    () => config.EnableMachineDupeFix, v => config.EnableMachineDupeFix = v);
                AddBool(api, flags, owner, "Corrección: cofre lleno (móvil)", "Guard de invariante contra la duplicación al manipular el inventario con un cofre lleno.",
                    () => config.EnableChestCursorFix, v => config.EnableChestCursorFix = v);
                AddBool(api, flags, owner, "Diagnóstico de picos", "Registra los fotogramas largos con contexto.",
                    () => config.EnableDiagnostics, v => config.EnableDiagnostics = v);
                AddBool(api, flags, owner, "Monitor: tiempo de fotograma", "Muestra los ms medios por fotograma.",
                    () => config.MonitorShowFrameTime, v => config.MonitorShowFrameTime = v);
                AddBool(api, flags, owner, "Monitor: FPS mín/máx", "Muestra los FPS mínimos y máximos recientes.",
                    () => config.MonitorShowMinMax, v => config.MonitorShowMinMax = v);
                AddBool(api, flags, owner, "Monitor: tiempo de update", "Muestra los ms medios de Game.Update.",
                    () => config.MonitorShowUpdateTime, v => config.MonitorShowUpdateTime = v);
                AddBool(api, flags, owner, "Monitor: memoria", "Muestra la memoria gestionada (GC) y, si está disponible, el working set.",
                    () => config.MonitorShowMemory, v => config.MonitorShowMemory = v);

                ModEntry.Log.Log("[GMCM] Configuración registrada en Generic Mod Config Menu.", LogLevel.Info);
            }
            catch (Exception ex)
            {
                ModEntry.Log.Log($"[GMCM] No se pudo integrar con GMCM ({ex.Message}). Usa config.json o los comandos 'perf_*'.", LogLevel.Info);
            }
        }

        private static void AddBool(object api, BindingFlags flags, ModEntry owner, string name, string tooltip, Func<bool> get, Action<bool> set)
        {
            try
            {
                MethodInfo m = api.GetType().GetMethod("RegisterBoolOption", flags);
                if (m == null)
                    return;
                m.Invoke(api, new object[] { owner.ModManifest, name, tooltip, get, set });
            }
            catch
            {
                // Firma distinta en alguna versión de GMCM: se omite esta opción en concreto.
            }
        }

        private static void ReloadConfig(ModEntry owner)
        {
            try
            {
                owner.Config = ModEntry.Api.ReadConfig<ModConfig>();
            }
            catch (Exception ex)
            {
                ModEntry.Log.Log($"[GMCM] No se pudo recargar config.json: {ex.Message}", LogLevel.Warn);
            }
        }

        private static void SaveConfig(ModEntry owner)
        {
            try
            {
                ModEntry.Api.WriteConfig(owner.Config);
            }
            catch (Exception ex)
            {
                ModEntry.Log.Log($"[GMCM] No se pudo guardar config.json: {ex.Message}", LogLevel.Warn);
            }
        }
    }
}
