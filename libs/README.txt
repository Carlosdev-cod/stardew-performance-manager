# DLLs de referencia para compilar (NO se incluyen en el repo)

Coloca aquí los ensamblados reales de TU instalación para compilar el mod:

- `Stardew Valley.dll` — el ensamblado del juego (en Android, el SMAPI Launcher
  de NRTnarathip extrae/genera las DLL del juego; en PC está en la carpeta del juego).
- `StardewModdingAPI.dll` — de tu instalación de SMAPI.
- `SMAPI.Toolkit.CoreInterfaces.dll` — de tu instalación de SMAPI (define `IManifest`).
- `0Harmony.dll` — de tu instalación de SMAPI (HarmonyX).

MonoGame.Framework se resuelve como paquete NuGet de solo referencia (no se distribuye).

Alternativa solo para compilar sin el juego: un ensamblado de firmas mínimo
equivalente a un "reference assembly" — ver `scripts/` del proyecto original.
