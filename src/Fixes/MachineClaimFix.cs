using System;
using System.Collections.Generic;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using SObject = StardewValley.Object;

namespace StardewPerformanceManager
{
    /// <summary>
    /// Corrección del BUG 1 (duplicación en multijugador al interactuar a la vez).
    ///
    /// Causa confirmada por análisis del código (Object.cs, CheckForActionOnMachine):
    /// la entrega del objeto la ejecuta la máquina del jugador local (who.IsLocalPlayer)
    /// sin ninguna validación de "primera reclamación" por parte del host. Dos clientes que
    /// tocan la misma máquina en la misma ventana de sincronización reciben ambos el producto
    /// (cada uno modifica heldObject/readyForHarvest y se queda con el objeto).
    ///
    /// Corrección implementada (protocolo de reclamación con el host):
    /// - Cliente: al tocar una máquina con salida lista, NO ejecuta la acción todavía; envía
    ///   una solicitud de reclamación al host y espera la confirmación (suelen ser <100 ms).
    /// - Host: la primera solicitud gana; las siguientes dentro de la ventana (2,5 s) se
    ///   deniegan. El host también registra sus propias interacciones.
    /// - Al confirmarse, el cliente re-ejecuta la acción; si la máquina ya no tiene salida
    ///   (alguien la cosechó antes), la acción se descarta: no hay duplicación.
    /// - Fail-open: si el host no responde en MachineClaimTimeoutMs, la acción se ejecuta
    ///   de todos modos (nunca se bloquea una cosecha legítima; en ese caso se comporta como
    ///   el juego original). Esto también cubre el caso de que el host no tenga el mod.
    ///
    /// Solo interfiene en multijugador con objetos "listos para cosechar"; en partida
    /// individual el coste es una comparación booleana por interacción.
    /// </summary>
    internal sealed class MachineClaimFix
    {
        public const string MessageType = "SPM.MachineClaim";
        private const int LedgerWindowMs = 2500;   // ventana de exclusión por máquina
        private const int LedgerPurgeMs = 60000;    // antigüedad máxima de una entrada del registro

        internal static int DupesPrevented;
        internal static int DeferredActions;
        private static bool _loggedError;
        private static bool _bypassNext;

        // Registro de reclamaciones (solo el host) y solicitudes pendientes (solo clientes).
        private static readonly Dictionary<string, long> _ledger = new Dictionary<string, long>();
        private static readonly List<PendingClaim> _pending = new List<PendingClaim>();
        private static long _lastPurgeAt;

        private sealed class PendingClaim
        {
            public SObject Obj;
            public Farmer Who;
            public string Key;
            public string RequestId;
            public long SentAt;
        }

        internal MachineClaimFix() { }

        internal void Enable(Harmony harmony)
        {
            var target = AccessTools.Method(typeof(SObject), nameof(SObject.checkForAction));
            if (target == null)
            {
                ModEntry.Log.Log("[Máquinas] No se encontró Object.checkForAction: corrección NO instalada.", LogLevel.Error);
                return;
            }
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(MachineClaimFix), nameof(Prefix_CheckForAction)));
            ModEntry.Api.Events.Multiplayer.ModMessageReceived += OnModMessageReceived;
            ModEntry.Api.Events.GameLoop.UpdateTicked += OnUpdateTicked;
            ModEntry.Log.Log("[Máquinas] Guard anti-duplicación instalado (Object.checkForAction + protocolo de reclamación con el host).", LogLevel.Debug);
        }

        /// <summary>Armonía: se ejecuta antes de Object.checkForAction. Devolver false omite el método original.</summary>
        private static bool Prefix_CheckForAction(SObject __instance, Farmer who, bool justCheckingForActivity)
        {
            try
            {
                if (_bypassNext)
                {
                    _bypassNext = false;
                    return true; // re-ejecución autorizada por el host: dejar pasar
                }

                var config = ModEntry.Instance.Config;
                if (!config.EnableMachineDupeFix || !Game1.IsMultiplayer || !who.IsLocalPlayer || justCheckingForActivity)
                    return true;
                if (!(bool)__instance.readyForHarvest)
                    return true; // no es una máquina con salida lista: no hay nada que reclamar

                string key = BuildKey(__instance);
                long now = Environment.TickCount64;

                if (Context.IsMainPlayer)
                {
                    // El host ejecuta su propia acción y registra la reclamación para que
                    // las solicitudes de los clientes que lleguen después sean denegadas.
                    if (_ledger.TryGetValue(key, out long claimedAt) && now - claimedAt < LedgerWindowMs)
                    {
                        DupesPrevented++;
                        ModEntry.Log.Log($"[Máquinas] Interacción bloqueada en el host: '{key}' ya fue reclamada hace {now - claimedAt} ms.", LogLevel.Trace);
                        return false;
                    }
                    _ledger[key] = now;
                    return true;
                }

                // Cliente: pedir confirmación al host antes de ejecutar la cosecha.
                var pending = new PendingClaim
                {
                    Obj = __instance,
                    Who = who,
                    Key = key,
                    RequestId = Guid.NewGuid().ToString("N"),
                    SentAt = now
                };
                _pending.Add(pending);
                DeferredActions++;
                ModEntry.Api.Multiplayer.SendMessage(
                    new MachineClaimMessage { RequestId = pending.RequestId, Key = key, IsResponse = false },
                    MessageType,
                    new[] { ModEntry.ModId },
                    new[] { Game1.MasterPlayer.UniqueMultiplayerID }
                );
                return false; // se ejecutará cuando llegue la respuesta (o fail-open por timeout)
            }
            catch (Exception ex)
            {
                LogOnce(ex);
                return true; // fail-open: ante error interno, comportamiento original
            }
        }

        private static void OnModMessageReceived(object sender, ModMessageReceivedEventArgs e)
        {
            try
            {
                if (e.Type != MessageType || e.FromModID != ModEntry.ModId)
                    return;
                var msg = e.ReadAs<MachineClaimMessage>();
                if (msg == null || msg.RequestId == null)
                    return;
                long now = Environment.TickCount64;

                if (!msg.IsResponse)
                {
                    // El host decide la reclamación: la primera gana.
                    if (!Context.IsMainPlayer)
                        return;
                    bool approved;
                    if (_ledger.TryGetValue(msg.Key, out long claimedAt) && now - claimedAt < LedgerWindowMs)
                    {
                        approved = false;
                        DupesPrevented++;
                        ModEntry.Log.Log($"[Máquinas] Duplicación evitada (host): '{msg.Key}' reclamada hace {now - claimedAt} ms por otro jugador.", LogLevel.Debug);
                    }
                    else
                    {
                        approved = true;
                        _ledger[msg.Key] = now;
                    }
                    ModEntry.Api.Multiplayer.SendMessage(
                        new MachineClaimMessage { RequestId = msg.RequestId, Key = msg.Key, IsResponse = true, Approved = approved },
                        MessageType,
                        new[] { ModEntry.ModId },
                        new[] { e.FromPlayerID }
                    );
                    return;
                }

                // Cliente: respuesta del host a una solicitud propia.
                for (int i = 0; i < _pending.Count; i++)
                {
                    if (_pending[i].RequestId != msg.RequestId)
                        continue;
                    PendingClaim p = _pending[i];
                    _pending.RemoveAt(i);
                    if (!msg.Approved)
                    {
                        DupesPrevented++;
                        ModEntry.Log.Log($"[Máquinas] El host denegó la interacción con '{p.Key}': otro jugador la reclamó antes (duplicación evitada).", LogLevel.Debug);
                        break;
                    }
                    ExecuteDeferred(p, "confirmada por el host");
                    break;
                }
            }
            catch (Exception ex)
            {
                LogOnce(ex);
            }
        }

        private static void OnUpdateTicked(object sender, UpdateTickedEventArgs e)
        {
            try
            {
                long now = Environment.TickCount64;

                // Fail-open de solicitudes sin respuesta.
                if (_pending.Count > 0)
                {
                    int timeout = ModEntry.Instance.Config.MachineClaimTimeoutMs;
                    for (int i = _pending.Count - 1; i >= 0; i--)
                    {
                        PendingClaim p = _pending[i];
                        if (now - p.SentAt < timeout)
                            continue;
                        _pending.RemoveAt(i);
                        ModEntry.Log.Log($"[Máquinas] Timeout ({timeout} ms) esperando al host para '{p.Key}'; se ejecuta sin confirmación (fail-open).", LogLevel.Warn);
                        ExecuteDeferred(p, "timeout fail-open");
                    }
                }

                // Purga del registro del host.
                if (_ledger.Count > 0 && now - _lastPurgeAt > 5000)
                {
                    _lastPurgeAt = now;
                    List<string> expired = null;
                    foreach (var kv in _ledger)
                    {
                        if (now - kv.Value > LedgerPurgeMs)
                            (expired ??= new List<string>()).Add(kv.Key);
                    }
                    if (expired != null)
                        foreach (string k in expired)
                            _ledger.Remove(k);
                }
            }
            catch (Exception ex)
            {
                LogOnce(ex);
            }
        }

        private static void ExecuteDeferred(PendingClaim p, string reason)
        {
            try
            {
                if (p.Obj == null || !(bool)p.Obj.readyForHarvest)
                {
                    // La máquina ya no tiene salida: la cosechó el otro jugador. Descartar.
                    ModEntry.Log.Log($"[Máquinas] Acción diferida descartada ({reason}): '{p.Key}' ya no está lista para cosechar. Duplicación evitada.", LogLevel.Trace);
                    DupesPrevented++;
                    return;
                }
                ModEntry.Log.Log($"[Máquinas] Ejecutando acción diferida ({reason}): '{p.Key}'.", LogLevel.Trace);
                _bypassNext = true;
                try
                {
                    p.Obj.checkForAction(p.Who, false);
                }
                finally
                {
                    _bypassNext = false;
                }
            }
            catch (Exception ex)
            {
                LogOnce(ex);
            }
        }

        private static string BuildKey(SObject obj)
        {
            string loc = obj.Location != null ? obj.Location.NameOrUniqueName : (Game1.currentLocation != null ? Game1.currentLocation.NameOrUniqueName : "-");
            Vector2 tile = obj.TileLocation;
            return string.Format("{0}|{1:0},{2:0}|{3}", loc, tile.X, tile.Y, obj.QualifiedItemId);
        }

        private static void LogOnce(Exception ex)
        {
            if (_loggedError) return;
            _loggedError = true;
            ModEntry.Log.Log($"[Máquinas] Error interno (se registra solo una vez; el juego sigue funcionando): {ex}", LogLevel.Error);
        }
    }

    /// <summary>Mensaje de red del protocolo de reclamación (se serializa como JSON a través de SMAPI).</summary>
    public class MachineClaimMessage
    {
        public string RequestId { get; set; }
        public string Key { get; set; }
        public bool IsResponse { get; set; }
        public bool Approved { get; set; }
    }
}
