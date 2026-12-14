using System;
using System.Collections.Generic;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;

namespace StardewPerformanceManager
{
    /// <summary>
    /// Guard del BUG 2 (duplicación al manipular objetos con un cofre lleno — móvil 1.6.15.3).
    ///
    /// Reporte (foro): con un cofre completamente lleno, seleccionar un objeto del inventario
    /// y tocarlo mientras se sostiene un objeto sacado del cofre duplica la pila del objeto del
    /// inventario (normalmente x2, respetando el límite de 999) sin errores ni cierres.
    ///
    /// En PC el flujo de ItemGrabMenu conserva un invariante: el total de unidades de un mismo
    /// ID entre (objeto en el cursor) + (inventario del jugador) + (cofre) nunca aumenta en un
    /// clic. La causa exacta del port móvil no es inspeccionable aquí (no hay código
    /// descompilado del build móvil 26177), así que la corrección es un guard de invariante:
    /// fotografía el total por ID antes del clic y lo verifica después; si aumentó, se
    /// retiró exactamente el exceso del inventario y se registra el incidente.
    ///
    /// El guard es pasivo (no altera el clic, solo corrige el estado anómalo posterior) y solo
    /// se activa cuando hay un objeto sostenido en el cursor, por lo que su coste por clic es
    /// una pasada de conteo (clics: eventos poco frecuentes, nunca por fotograma).
    /// </summary>
    internal sealed class ChestCursorFix
    {
        internal static int DupesPrevented;
        private static bool _loggedError;
        private static bool _armed;
        private static string _id;
        private static int _beforeHeld;
        private static int _beforeInventory;
        private static int _beforeChest;

        internal ChestCursorFix() { }

        internal void Enable(Harmony harmony)
        {
            var left = AccessTools.Method(typeof(ItemGrabMenu), nameof(ItemGrabMenu.receiveLeftClick));
            var right = AccessTools.Method(typeof(ItemGrabMenu), nameof(ItemGrabMenu.receiveRightClick));
            var pre = new HarmonyMethod(typeof(ChestCursorFix), nameof(Prefix_Click));
            var post = new HarmonyMethod(typeof(ChestCursorFix), nameof(Postfix_Click));
            if (left != null)
                harmony.Patch(left, prefix: pre, postfix: post);
            if (right != null)
                harmony.Patch(right, prefix: pre, postfix: post);
            if (left == null && right == null)
            {
                ModEntry.Log.Log("[Cofres] No se encontró ItemGrabMenu.receiveLeftClick/receiveRightClick: guard NO instalado.", LogLevel.Error);
                return;
            }
            ModEntry.Log.Log("[Cofres] Guard de invariante instalado (ItemGrabMenu.receiveLeftClick + receiveRightClick).", LogLevel.Debug);
        }

        /// <summary>Antes del clic: si hay objeto sostenido, fotografía los totales por ID.</summary>
        private static void Prefix_Click(ItemGrabMenu __instance)
        {
            _armed = false;
            try
            {
                Item held = __instance.heldItem;
                if (held == null || __instance.ItemsToGrabMenu == null || __instance.inventory == null)
                    return;
                _id = held.QualifiedItemId;
                _beforeHeld = held.Stack;
                _beforeInventory = CountStacks(__instance.inventory.actualInventory, _id);
                _beforeChest = CountStacks(__instance.ItemsToGrabMenu.actualInventory, _id);
                _armed = true;
            }
            catch (Exception ex)
            {
                _armed = false;
                LogOnce(ex);
            }
        }

        /// <summary>Después del clic: verifica el invariante y retira el exceso si se rompió.</summary>
        private static void Postfix_Click(ItemGrabMenu __instance)
        {
            if (!_armed)
                return;
            _armed = false;
            try
            {
                if (__instance.inventory == null || __instance.ItemsToGrabMenu == null)
                    return;
                Item held = __instance.heldItem;
                int afterHeld = held != null && held.QualifiedItemId == _id ? held.Stack : 0;
                int afterInventory = CountStacks(__instance.inventory.actualInventory, _id);
                int afterChest = CountStacks(__instance.ItemsToGrabMenu.actualInventory, _id);

                int before = _beforeHeld + _beforeInventory + _beforeChest;
                int after = afterHeld + afterInventory + afterChest;
                int delta = after - before;
                if (delta <= 0)
                    return; // invariante intacto (clic normal, intercambio, venta, etc.)

                int removed = RemoveExcess(__instance, _id, delta);
                DupesPrevented++;
                ModEntry.Log.Log(
                    $"[Cofres] Duplicación detectada y corregida: {_id} +{delta} unidades (retiradas {removed}). " +
                    $"Antes: cursor={_beforeHeld} inv={_beforeInventory} cofre={_beforeChest} · Después: cursor={afterHeld} inv={afterInventory} cofre={afterChest}. " +
                    "Si ves este mensaje repetidamente en tu dispositivo, ayuda a mejorar el mod registrándolo en el repositorio.",
                    LogLevel.Warn);
            }
            catch (Exception ex)
            {
                LogOnce(ex);
            }
        }

        private static int CountStacks(IList<Item> list, string id)
        {
            if (list == null)
                return 0;
            int total = 0;
            for (int i = 0; i < list.Count; i++)
            {
                Item it = list[i];
                if (it != null && it.QualifiedItemId == id)
                    total += it.Stack;
            }
            return total;
        }

        /// <summary>Retira el exceso (delta) del inventario del jugador primero y del cursor después.</summary>
        private static int RemoveExcess(ItemGrabMenu menu, string id, int amount)
        {
            int remaining = amount;
            IList<Item> inv = menu.inventory.actualInventory;
            if (inv != null)
            {
                for (int i = 0; i < inv.Count && remaining > 0; i++)
                {
                    Item it = inv[i];
                    if (it == null || it.QualifiedItemId != id || it.Stack <= 0)
                        continue;
                    int take = Math.Min(remaining, it.Stack);
                    it.Stack -= take;
                    remaining -= take;
                    if (it.Stack <= 0)
                        inv[i] = null;
                }
            }
            if (remaining > 0)
            {
                Item held = menu.heldItem;
                if (held != null && held.QualifiedItemId == id && held.Stack > 0)
                {
                    int take = Math.Min(remaining, held.Stack);
                    held.Stack -= take;
                    remaining -= take;
                }
            }
            return amount - remaining;
        }

        private static void LogOnce(Exception ex)
        {
            if (_loggedError) return;
            _loggedError = true;
            ModEntry.Log.Log($"[Cofres] Error interno del guard (se registra solo una vez; el juego sigue funcionando): {ex}", LogLevel.Error);
        }
    }
}
