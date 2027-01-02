![Situational Awareness](https://rjoande.github.io/headers/situational-awareness.jpg)

[![CKAN](https://img.shields.io/badge/CKAN-indexed-3fa34d?labelColor=1b2130)](https://github.com/KSP-CKAN/CKAN-meta/tree/master/SituationalAwareness)
[![Version](https://img.shields.io/github/v/release/Rjoande/SituationalAwareness?include_prereleases&label=version&labelColor=1b2130&color=f2a541)](https://github.com/Rjoande/SituationalAwareness/releases)

A Kerbal Space Program mod that adds an avionics-style telemetry panel: local time, day/night phase, sun position, atmosphere, and position.

## What it does

- **Local time with real timezones**, harmonized with whatever clock the game itself is using (stock 6h days, Kronometer-modified days, RSS 24h). A vector day/night dial shows the current phase at a glance.
- **Three modes, each with its own dial and data set**: *Surface* (local time, day/night dial, sun elevation/azimuth), *Orbit* (eclipse/sunlit cycle, orbital period, countdown to the next transition), and *Tidal Lock* (day-side/night-side, terminator distance) selected automatically from the vessel's actual situation, including a suborbital/atmospheric extension of Surface mode with a configurable altitude threshold.
- **Solar time**: true apparent solar time at your exact position (not timezone-quantized like local time), optionally cyclable to the equation of
  time (the real gap between apparent and mean solar time, expressed on that body's own local time scale).
- **Hull temperature**: thermal-mass-weighted average across every part (the temperature the vessel would settle at if perfectly conductive), colored by the single worst part's ratio to its own max temperature. Catches a localized overheat even when the average stays cool, exactly the readout you want during reentry when the external-temperature row goes uninformative. External temperature, pressure, solar flux, and both live-sensed and fixed-reference gravity round out the environmental picture.
- **Multi-star aware**: correctly resolves the relevant star for any body, including secondary stars in multi-star systems, with dedicated handling for the edge cases that come with it, like flying through a star's own atmosphere or orbiting a star directly (no eclipse geometry applies there). An option in Difficulty Settings (off by default) gives the lit part of the dial the color of the local star, such as red around a red dwarf; if a star comes out wrong, a `SA_STAR_COLOR { name = <internal body name>  color = #rrggbb }` node in any config sets its color.
- **CommNet signal strength** as a stock-styled colored LED, and a Sol counter for the local calendar day.
- **Weather** (needs [EVE volumetric clouds](https://github.com/LGhassen/EnvironmentalVisualEnhancements)): a weather section under the dial — icon plus state — reading the sky as CLEAR / MOSTLY CLEAR / CLOUDY / FOG / RAIN / SNOW / THUNDERSTORM / DUST STORM (MOSTLY CLEAR is thin high cloud or a few scattered clouds, CLOUDY is real cloud decks above you). It classifies on what the clouds physically *are* — optical depth, EVE's own particle-render gate, particle fall speed and count, whether the layer can produce lightning — never on layer names, so it works with any volumetrics pack instead of only the ones it was written against. Without EVE installed there is simply no section. Per-body names and icons come from `WeatherFlavor.cfg` (Eve's rain is EXPLODIUM RAIN, a gas giant's electrified deck is a CONVECTIVE STORM; the night sky shows the moons that body actually has), and both are ModuleManager-patchable by planet packs.
- **Weather forecast**: a line under the state, about precipitation only. A vessel **standing still** gets exact times, read from the cloud map at its own spot for the next six hours: "rain in 40m", "rain imminent", "ends in 14m", "improving", "stable for 6h+". A vessel **on the move** gets the outlook for the area under it (a zone about 5° across) over the next hour, with no times: "isolated showers", "scattered showers", "widespread rain", "stable for 1h+". Too fast for an area to mean anything, the line reads "signal lost"; in the upper atmosphere, "out of range". Where a body's weather systems switch on and off on a schedule, their clocks still speak beyond the map's six hours: "dust storm risk in 1d 4h", "stable for 3d+". Where nothing can be said there is no line. Note that EVE's weather is anchored to the save's universal time, not to local time or the body's day: it is the same in every save, and time warp advances it like everything else. So far the forecast has been checked in game only against Kerbin's rain on JNSQ-Reborn.
- **Science gate** (Science/Career, on by default, switchable in Difficulty Settings): the panel does not show a number you have not measured yet. EXT TEMP, PRESSURE, live GRAVITY and WEATHER read "???" / UNKNOWN on a body until the matching experiment — thermometer, barometer, gravimeter, atmosphere analysis (or Bluedog's orbital weather observation) — has been credited there, in any situation or biome. Which experiment opens which readout is a config (`ScienceGate.cfg`), so a pack with its own instruments can patch it.
- **Weather Report** (optional, off by default): when SA's weather does not match what you see, one press writes a local sample you can send to the author, so the classifier can be tuned on real skies. See [Weather Report](#weather-report) below — nothing is ever sent automatically.
- **Localization**: English and Italian.
- **Collapsible strip mode** for a compact, always-visible readout — including the weather icon and external temperature when there is one to show — and a toolbar button (stock toolbar or Blizzy's, via ToolbarControl) to open/close the panel. Double click on the titlebar to collapse/expand. Panel and strip stay visible, and draggable, while the game is paused (behind the pause menu); F2 hides them with the rest of the interface.
- **Cyclable units** everywhere it makes sense: °C/K, kPa/atm, g/m·s², decimal/DMS coordinates, km/degrees for terminator distance. Click the value or label to switch.
- **Adjustable panel scale** (set in Difficulty Settings, but global: one value for every save), independent of the game's own UI Scale.

## Requirements

- Kerbal Space Program 1.12.5
- [ToolbarControl](https://github.com/linuxgurugamer/ToolbarControl)
- [ModuleManager](https://github.com/sarbian/ModuleManager)

Optional:

- [Environmental Visual Enhancements](https://github.com/LGhassen/EnvironmentalVisualEnhancements) (volumetric clouds) — enables the weather section. Everything else works without it.

## Installation

The easiest way is [CKAN](https://github.com/KSP-CKAN/CKAN): search for *Situational Awareness* and install it, ToolbarControl comes along automatically.

Manually: copy the `GameData/SituationalAwareness` folder of a release into your game's `GameData` folder, so you end up with `GameData/SituationalAwareness/...`.
Make sure ToolbarControl is installed alongside it.

## Weather Report

The weather classifier was tuned on one installation (the author's, JNSQ-Reborn + GEP with EVE volumetric clouds). If what SA shows does not match what you see out of the window, a report from your game is the most useful thing you can send. It is entirely opt-in and nothing leaves your computer unless you upload it yourself.

**How to enable it**

1. In game, open *Difficulty Settings → Situational Awareness* and tick **Enable weather report**.
2. The next time you are in flight (or as soon as you apply the settings while flying) a disclaimer appears, explaining exactly what gets written. Press **Accept** to continue, or **Decline** to switch the option back off. Consent is remembered once for all your saves; declining stores nothing, so ticking the option again shows the disclaimer again.
3. A small ✎ button appears in the corner of the weather section. It only exists while the report is enabled and accepted, so you can always tell at a glance whether the report is active. While the report is on, the weather section stays on screen even where SA has nothing to say (it then reads UNKNOWN, on an airless moon for instance), because "SA shows nothing here" is a report worth sending too.

**How to report**

1. When the sky disagrees with SA, click ✎. The Weather Report window shows what SA currently reads.
2. Optionally type a note (planet pack, what you see, anything useful), then press the label that matches the real sky: Clear, Cloud, Fog, Rain, Storm, Snow, Dust or Other. A short message at the top of the screen confirms the sample was written.
3. That is one sample. Report as many as you like, over as many sessions as you like; they all go to the same file.

Each sample records the raw values SA read from EVE's cloud layers, SA's own classification, your vessel and camera position, altitude, universal time, body, biome, sun elevation and solar flux, the cloud transmittance reported by WeatherDrivenSolarPanel if installed, plus your label and note. Once per session, at the first report, the plugin also writes the list of loaded plugins (names and versions only), because the same sample means different things under different visual packs. No personal information, account name, file path or system detail is collected.

**Where the files are**

```
GameData/SituationalAwareness/PluginData/WeatherReport/
    weather-report.csv        (and weather-report-2.csv, -3… after an update changed the columns)
    installed-mods.txt
```

**How to send them**

Upload both files here — no account needed:

**https://www.dropbox.com/request/9khup21i0c1xm1bk4w8o**

This link is only for the Weather Report files. For bugs and any other problem (logs, screenshots), use the general one in [Sending logs and screenshots](#sending-logs-and-screenshots).

Dropbox will ask for a name and an email address before uploading. That is Dropbox's own requirement, not the plugin's: a nickname is fine, and Dropbox does not share the email address with the author — it is only used to send you an upload confirmation. The author sees the name you typed, the files, and nothing else. If you have several CSV files, upload them all together with `installed-mods.txt`, so they stay grouped.

You can switch the report off at any time from the same settings page; SA keeps working exactly as before, only the ✎ button goes away (and the weather section hides itself again where there is no weather to show). The files stay on your disk until you delete them.

## Future plans

What is planned for the next releases is in the [roadmap](ROADMAP.md).

## Sending logs and screenshots

If a bug is hard to describe, files help more than words. Zip them and upload the archive here — no account needed:

**https://www.dropbox.com/request/3yix5g4b6kxagxwebn10**

Name the zip `SituationalAwareness_<issue number or forum nick>.zip` (for example `SituationalAwareness_issue12.zip` or `SituationalAwareness_forum-yournick.zip`) and mention it in your issue or forum post.

This link is for bugs and problems: a missing or broken panel, errors, wrong times or readouts. If the only problem is that the weather SA shows does not match the sky, send [Weather Report](#weather-report) samples through that section's own link instead.

Useful files, in order of importance:

- `KSP.log`, in the KSP folder;
- `Player.log`:
  - Windows: `%USERPROFILE%\AppData\LocalLow\Squad\Kerbal Space Program\Player.log`
  - Linux: `~/.config/unity3d/Squad/Kerbal Space Program/Player.log`
  - macOS: `~/Library/Logs/Unity/Player.log`
- screenshots (F1, saved in `Screenshots/`) with the SA panel in view;
- `GameData/SituationalAwareness/PluginData/settings.cfg` (SA's units, window position and panel scale);
- `GameData/ModuleManager.ConfigCache`, when the problem involves the weather, the science gate or a planet pack;
- the save (`saves/<name>/persistent.sfs`), if the bug depends on a specific vessel, body or situation: it also holds SA's per-save options.

Please reproduce the problem in a fresh game session first, then quit KSP before zipping, so the logs are complete.

**Privacy.** Logs contain the paths of your KSP install, which on Windows usually include your user name. Edit them out if you prefer; it does not affect the diagnosis. Dropbox asks for a name and an email before uploading: a nickname is fine. Files are deleted once the issue is closed.

## License

The mod is released under the [MIT](LICENSE) license, icons included. The screenshots in `docs/images`, which are not part of the package, are licensed under CC BY-SA 4.0 (see [`docs/images/LICENSE.txt`](docs/images/LICENSE.txt)); only the mod's panel is covered, not the game graphics.

Kerbal Space Program, the Kerbals and all related characters, names, marks and settings belong to their respective owners. They appear here as fan content and are not covered by this license. This project is not affiliated with or endorsed by the owners of Kerbal Space Program.

## Credits

Author: Rjoande. Built with the help of Claude Code.

The weather reading reimplements a few formulas from [Environmental Visual Enhancements](https://github.com/LGhassen/EnvironmentalVisualEnhancements) by LGhassen and contributors (MIT).