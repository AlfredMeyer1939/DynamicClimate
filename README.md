# Dynamic Climate & Seasons

A Cities: Skylines (CS1) mod: real seasons, 15 real climates, day-to-day weather, snow on any map, pollution-driven global warming and air conditioning. Works alongside Season mod by Ronya (it leaves the ground and tree colours to that mod).

- Steam Workshop: https://steamcommunity.com/sharedfiles/filedetails/?id=3857004498
- This mod was created with AI assistance.

## For modders

Other mods can read the climate (season, temperature, snow and more) without a reference to this mod. See [API.md](API.md).

## Building

Requirements: Windows, .NET Framework 3.5 (`csc.exe` v3.5, C# 3), Cities: Skylines, and the [Harmony](https://steamcommunity.com/sharedfiles/filedetails/?id=2040656402) Workshop mod.

```powershell
.\build.ps1 -SteamLibrary 'D:\SteamLibrary'            # build and install into the local Mods folder
.\build.ps1 -SteamLibrary 'D:\SteamLibrary' -NoInstall # build only (output in bin\)
```

## Files

| Path | What it is |
|---|---|
| `Source/` | The mod's C# source |
| `lib/CitiesHarmony.API.dll` | CitiesHarmony.API 2.2.0 by boformer (MIT), shipped with the mod |
| `API.md` | Guide for other mods |
| `THIRD-PARTY-NOTICES.txt` | Licence of CitiesHarmony.API |

## Licence

MIT. See [LICENSE](LICENSE). CitiesHarmony.API is by boformer under the MIT License (see THIRD-PARTY-NOTICES.txt).

Climate normals: 1981-2010 normals from national weather services (Japan Meteorological Agency, Meteo-France, NOAA NCEI, Roshydromet, India Meteorological Department, Thai Meteorological Department, Bureau of Meteorology, MET Norway, Aeronautica Militare, INMET, China Meteorological Administration, Kenya Meteorological Department). Day-to-day weather: the same stations' daily records (NOAA GHCN-Daily and Global Summary of the Day). Latitude factors: NASA GISTEMP v4. The full list is in the mod's options.
