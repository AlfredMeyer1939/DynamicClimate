# Dynamic Climate & Seasons — API for other mods

Dynamic Climate publishes its climate and snow state on a static class, `DynamicClimate.ClimateBoard`.
Your mod does **not** need a reference to Dynamic Climate: look the class up by name with reflection.
If Dynamic Climate is not installed, the lookup simply finds nothing and your mod carries on as usual.

Current version: **3** (`ClimateBoard.Version`). Fields are only ever added; existing ones keep their meaning.

## 1. Finding the board

```csharp
using System;
using System.Reflection;

static Type board;            // null = Dynamic Climate is not loaded
static FieldInfo fActive, fIsSnow, fFalling, fIntensity, fGround;

static bool FindBoard()
{
    foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
    {
        Type t = a.GetType("DynamicClimate.ClimateBoard", false);
        if (t == null) continue;
        board = t;
        fActive    = t.GetField("Active");
        fIsSnow    = t.GetField("PrecipitationIsSnow");
        fFalling   = t.GetField("SnowFalling");     // version 2
        fIntensity = t.GetField("SnowIntensity");   // version 2
        fGround    = t.GetField("GroundSnow");      // version 2
        return true;
    }
    return false;
}
```

Call `FindBoard()` once, for example in `OnLevelLoaded`. Cache the `FieldInfo`s; reading a static field
through a cached `FieldInfo` is cheap enough for once per frame.

Always check `Active` first. It is false while no city is loaded or when Dynamic Climate is switched off.

## 2. The question most weather mods need: "is it snowing here?"

```csharp
bool SnowNow(bool winterMap)
{
    if (winterMap) return true;                                  // your existing winter-map check
    if (board == null || !(bool)fActive.GetValue(null)) return false;
    return (bool)fIsSnow.GetValue(null);                        // cold enough: rain comes down as snow
}
```

`PrecipitationIsSnow` tells you that the game's rain is snow at the moment (on a winter map, or on any map
when Dynamic Climate's "Snow on any map" makes it cold enough). The amount still comes from the game:
`WeatherManager.m_currentRain` (Dynamic Climate copies it to `SnowIntensity` while it snows).

## 3. Fields

All static, all public. Temperatures in °C. Values are refreshed about once a second of game time on the
simulation thread, so a read from the main thread may see a value one update old, which is harmless.

### Calendar and climate (version 1)
| Field | Type | Meaning |
|---|---|---|
| `Active` | bool | A city is loaded and Dynamic Climate is running. Ignore everything else when false. |
| `Month` | int | 1 – 12 |
| `MonthProgress` | float | 0 – 1 inside the month |
| `YearPosition` | float | 0 – 12 (0 = 1 January) |
| `Season` | string | `spring`, `summer`, `autumn`, `winter`, `hot`, `wet`, `cool` |
| `CityId` / `CityName` | string | Real city whose climate is used (`tokyo`, `sapporo`, …) |
| `SouthernHemisphere`, `Tropical` | bool | |
| `Temperature` | float | Now, including warming |
| `NormalMax` / `NormalMin` | float | 1981–2010 mean daily max / min for this time of year |
| `Warming` / `WarmingNow` | float | Total warming / warming applied at this time of year |
| `Rain`, `Fog`, `Cloud` | float | 0 – 1, copied from the game's `WeatherManager` |
| `PrecipitationIsSnow` | bool | Rain would come down as snow now |
| `RainySeason`, `DrySeason`, `Tsuyu`, `TyphoonSeason`, `Heatwave` | bool | Special periods |

### Snow (version 2)
| Field | Type | Meaning |
|---|---|---|
| `WinterMap` | bool | The map theme is a winter one (the game's own snow) |
| `SnowFalling` | bool | Snow is coming down now (`PrecipitationIsSnow` and some rain) |
| `SnowIntensity` | float | 0 – 1, how hard it snows |
| `SnowFromClimate` | bool | The snow is made by Dynamic Climate on a map that is not a winter map |
| `SnowLying` | bool | It has been cold long enough for snow to stay on the ground (always true on winter maps) |
| `GroundSnow` | float | 0 = green, 1 = fully white: Dynamic Climate's snow cover on non-winter maps |
| `RoadSnow` | bool | Roads collect snow (Snowfall's road snow and snow ploughs) |
| `SnowBelow` | float | Below this temperature the precipitation turns to snow (player setting) |
| `FallingSnowDrawnBy`, `GroundSnowDrawnBy` | string | Who draws that part: `""` = Dynamic Climate, otherwise the mod name given to `Claim` |

### Today's weather (version 3)
Dynamic Climate decides a "weather day" that lasts a tenth of a day/night cycle or one calendar day,
whichever is longer: about 11 calendar days in the vanilla game, exactly one day with the Real Time mod.
Each one stands for one real day of the chosen city: rain or dry, and how warm or cool.
| Field | Type | Meaning |
|---|---|---|
| `TempAnomaly` | float | °C: how much warmer (+) or colder (−) than normal today is. Already included in `Temperature`. 0 when the player turns day-to-day weather off |
| `WetDay` | bool | Today is a rain (or snow) day. The game's rain follows it, fading in and out |

### For farming and other mods (version 3)
| Field | Type | Meaning |
|---|---|---|
| `RainRatioThisMonth` | float | Rain days so far this month against the city's normal share: 1 = normal, 0.5 = half as many, up to 5. Includes the player's rain setting, so a lower setting reads as drier. 1 until the first weather day of the month has ended |
| `RainRatioLastMonth` | float | The same for the whole previous month |
| `WeatherDaysThisMonth` | int | How many weather days `RainRatioThisMonth` is based on. In the vanilla game a month has only about 3, so the ratio moves in big steps (average it over a season if you need something smooth); with Real Time about 30 |
| `MinTempToday` | float | °C: the lowest temperature in the current weather day |
| `FrostToday` | bool | It went down to 0 °C or below in the current weather day (air temperature; ground frost can come a little earlier) |

### Events (raised on the simulation thread)
| Event | When |
|---|---|
| `SeasonChanged` | A new season starts |
| `NoticePosted` | Dynamic Climate posts a notice (chirp / screen) |
| `SnowChanged` (version 2) | `SnowFalling` or `SnowLying` changes |

Subscribe with `board.GetEvent("SnowChanged").AddEventHandler(null, (Action)MyHandler)` and remove the
handler when your mod unloads. Handlers run on the simulation thread: do not touch Unity objects there,
set a flag and act on it in your `Update`.

## 4. Drawing hand-off (version 2)

On a non-winter map Dynamic Climate draws snow in two ways:

- **falling snow**: it switches the game's rain particles to their snowflake look while it is cold;
- **white ground**: it blends the map's grass texture towards white by `GroundSnow`.

A mod that draws weather itself (for example volumetric clouds with their own precipitation) can take over
either part so that the two mods do not fight over the same thing:

```csharp
MethodInfo claim = board.GetMethod("Claim", new Type[] { typeof(string), typeof(string) });
bool mine = (bool)claim.Invoke(null, new object[] { "fallingSnow", "Volumetric Weather" });
```

| Part | After a successful `Claim`, Dynamic Climate … |
|---|---|
| `"fallingSnow"` | leaves the game's rain particles as the map theme has them (no snowflake switch). All snow fields keep being published, so you can draw the snow yourself from `SnowFalling` / `SnowIntensity`. |
| `"groundSnow"` | puts the map's own grass texture back once (if it had whitened it) and then stops touching `_TerrainGrassDiffuse` and the grass colour offsets. `GroundSnow` keeps being published. |

- `Claim` returns `false` if the part name is unknown or another mod already holds it.
- Release with `Release(part, sameModName)` when you stop drawing it (for example when your mod is
  disabled or the player turns your snow off). A claim stays across city loads until released.
- Road snow (the simulation: snow on roads, ploughs, slower traffic) is not part of the hand-off; it keeps
  following `RoadSnow`.

## 5. Things to keep in mind

- Dynamic Climate stays quiet while the **Climate Control** mod is present: `SnowFromClimate` and
  `GroundSnow` then stay at false / 0, and `TempAnomaly` / `WetDay` at 0 / false.
- When **Season mod by Ronya** is enabled, Dynamic Climate claims `"groundSnow"` for it
  (`GroundSnowDrawnBy` = `"Season mod by Ronya"`), so that mod alone colours the ground and the trees.
  Dynamic Climate then does not read or write the grass texture at all (weather and temperature stay with Dynamic Climate).
- `Season` for tropical cities follows each city's own wet and dry months (Bangkok and Nairobi differ).
- Questions or requests for more fields: please ask on the Workshop page.

---

# 日本語の要約

Dynamic Climate の状態は `DynamicClimate.ClimateBoard` という静的クラスで公開しています。
相手のModは Dynamic Climate を参照に加える必要がなく、名前でクラスを探して読むだけです（未導入なら何も起きません）。

- **雪が降っているか**: `PrecipitationIsSnow`（今の雨は雪として降る）と `SnowFalling`（実際に降っている）、強さは `SnowIntensity`。
- **積雪**: `SnowLying`（雪が残る寒さが続いた）、`GroundSnow`（地面の白さ 0〜1）、`RoadSnow`（道路の雪）。
- **通知**: `SnowChanged` は、降り始め・降り止み・積もり始め・解けたときに起こります。
- **その日の天気（版3）**: `TempAnomaly`（平年より何℃暑いか寒いか）と `WetDay`（雨の日か）。「昼夜の10分の1」と「日付で1日」の長いほうごとに、都市の観測記録をもとに決め直します（バニラは約11日ごと、Real Time では毎日）。
- **農業などのMod向け（版3）**: `RainRatioThisMonth` / `RainRatioLastMonth`（今月・先月の雨の日が平年の何倍か。1＝平年どおり）、`WeatherDaysThisMonth`（その元になった天気の日の数。バニラは1か月に約3回なので値は大きく動く。Real Time では約30回）、`MinTempToday`（その日の最低気温）、`FrostToday`（その日に0℃以下になったか）。
- **描画の引き継ぎ**: `Claim("fallingSnow", "Mod名")` を呼ぶと、Dynamic Climate は雨粒を雪の見た目に切り替えなくなります。相手のModが自分で雪を描けます。`"groundSnow"` も同じしくみで、地面の白さを相手に任せます。やめるときは `Release` を呼びます。
