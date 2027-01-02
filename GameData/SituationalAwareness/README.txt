Situational Awareness
=====================

A Kerbal Space Program mod that adds an avionics-style telemetry panel: local
time, day/night phase, sun position, atmosphere, weather and position, in
amber monospace to sit comfortably next to the stock UI.


What it does
------------

- Local time with real timezones, harmonized with whatever clock the game is
  using (stock 6h days, Kronometer-modified days, RSS 24h). A vector day/night
  dial shows the current phase at a glance.
- Three modes, each with its own dial and data set, selected automatically
  from the vessel's situation: Surface (local time, sun elevation/azimuth),
  Orbit (eclipse/sunlit cycle, orbital period, countdown to the next
  transition) and Tidal Lock (day side/night side, terminator distance).
  Surface mode extends into suborbital flight with a configurable altitude
  threshold.
- Solar time: true apparent solar time at your exact position, optionally
  cyclable to the equation of time.
- Hull temperature: thermal-mass-weighted average across every part, colored
  by the single worst part's ratio to its own maximum. Catches a localized
  overheat even when the average stays cool, which is what you want during
  reentry. External temperature, pressure, solar flux and gravity round out
  the picture.
- Multi-star aware: resolves the relevant star for any body, including
  secondary stars, with dedicated handling for flying through a star's
  atmosphere or orbiting one directly. An option (off by default) gives the
  lit part of the dial the color of the local star; a config node,
  SA_STAR_COLOR { name = <internal body name>  color = #rrggbb }, sets that
  color by hand.
- CommNet signal strength as a stock-styled colored LED, and a Sol counter for
  the local calendar day.
- Weather (needs EVE volumetric clouds): icon plus state - clear, mostly
  clear, cloudy, fog, rain, snow, thunderstorm, dust storm - classified on
  what the clouds physically are (optical depth, particle rendering, fall
  speed, lightning), never on layer names, so it works with any volumetrics
  pack. Mostly clear is thin high cloud or a few scattered clouds; cloudy is
  real cloud decks above you. Without EVE there is simply no weather section.
  Per-body names and icons live in WeatherFlavor.cfg and are
  ModuleManager-patchable by planet packs.
- Weather forecast: a line under the state, about precipitation only. A
  vessel standing still gets exact times read from the cloud map at its own
  spot, six hours ahead ("rain in 40m", "ends in 14m", "stable for 6h+"). A
  vessel on the move gets the outlook for the area under it over the next
  hour, without times ("isolated showers", "scattered showers", "widespread
  rain", "stable for 1h+"); too fast it reads "signal lost", in the upper
  atmosphere "out of range". Beyond the map's six hours the cloud layers' own
  on/off clocks still speak ("dust storm risk in 1d 4h", "stable for 3d+").
  Where nothing can be said there is no line. EVE's weather is anchored to
  the save's universal time, so it is the same in every save and time warp
  advances it normally. Checked in game only against Kerbin's rain on
  JNSQ-Reborn so far.
- Science gate (Science/Career, on by default, switchable in Difficulty
  Settings): EXT TEMP, PRESSURE, live GRAVITY and WEATHER read "???" / UNKNOWN
  on a body until the matching experiment (thermometer, barometer, gravimeter,
  atmosphere analysis) has been credited there. Which experiment opens which
  readout is a config, ScienceGate.cfg.
- Weather Report (optional, off by default): when SA's weather does not match
  what you see, one press writes a local sample you can send to the author.
  Nothing is ever sent automatically. See below.
- Localization: English and Italian.
- Collapsible strip mode for a compact, always-visible readout (including
  weather icon and external temperature), and a toolbar button (stock toolbar
  or Blizzy's, via ToolbarControl). Double-click the title bar to
  collapse/expand. Panel and strip stay visible and draggable while the game
  is paused, behind the pause menu; F2 hides them.
- Cyclable units: C/K, kPa/atm, g/m.s^2, decimal/DMS coordinates, km/degrees.
  Click a value or its label to switch.
- Adjustable panel scale (set in Difficulty Settings, one value for every
  save), independent of the game's own UI scale.

Requirements
------------

- Kerbal Space Program 1.12.5
- ToolbarControl (https://github.com/linuxgurugamer/ToolbarControl)
- ModuleManager (https://github.com/sarbian/ModuleManager)

Optional:

- Environmental Visual Enhancements, volumetric clouds
  (https://github.com/LGhassen/EnvironmentalVisualEnhancements) - enables the
  weather section. Everything else works without it.

Installation
------------

The easiest way is CKAN (https://github.com/KSP-CKAN/CKAN): search for
"Situational Awareness" and install it, ToolbarControl comes along
automatically.

Manually: extract this archive's contents into your GameData folder, so you
end up with GameData/SituationalAwareness/.... Make sure ToolbarControl is
installed alongside it.


Weather Report
--------------

The weather classifier was tuned on one installation (the author's: JNSQ-
Reborn + GEP with EVE volumetric clouds). If what SA shows does not match what
you see out of the window, a report from your game is the most useful thing
you can send. It is entirely opt-in and nothing leaves your computer unless
you upload it yourself.

How to enable it

1. In game, open Difficulty Settings > Situational Awareness and tick "Enable
   weather report".
2. The next time you are in flight (or as soon as you apply the settings while
   flying) a disclaimer explains exactly what gets written. Press Accept to
   continue, or Decline to switch the option back off. Consent is remembered
   once for all your saves; declining stores nothing.
3. A small pencil button appears in the corner of the weather section. It only
   exists while the report is enabled and accepted. While the report is on,
   the weather section stays on screen even where SA has nothing to say (it
   then reads UNKNOWN, on an airless moon for instance), because "SA shows
   nothing here" is a report worth sending too.

How to report

1. When the sky disagrees with SA, click the pencil. The Weather Report window
   shows what SA currently reads.
2. Optionally type a note (planet pack, what you see), then press the label
   that matches the real sky: Clear, Cloud, Fog, Rain, Storm, Snow, Dust or
   Other. A short message at the top of the screen confirms the sample was
   written.
3. That is one sample. Report as many as you like, over as many sessions as
   you like; they all go to the same file.

Each sample records the raw values SA read from EVE's cloud layers, SA's own
classification, your vessel and camera position, altitude, universal time,
body, biome, sun elevation and solar flux, the cloud transmittance reported by
WeatherDrivenSolarPanel if installed, plus your label and note. Once per
session, at the first report, the plugin also writes the list of loaded
plugins (names and versions only). No personal information, account name, file
path or system detail is collected.

Where the files are

  GameData/SituationalAwareness/PluginData/WeatherReport/
      weather-report.csv   (and weather-report-2.csv, -3... after an
                            update changed the columns)
      installed-mods.txt

How to send them

Upload both files here, no account needed:
https://www.dropbox.com/request/9khup21i0c1xm1bk4w8o

This link is only for the Weather Report files. For bugs and any other problem
(logs, screenshots), use the general one in "Sending logs and screenshots"
below.

Dropbox will ask for a name and an email address before uploading. That is
Dropbox's own requirement, not the plugin's: a nickname is fine, and Dropbox
does not share the email address with the author. The author sees the name you
typed, the files, and nothing else. If you have several CSV files, upload them
all together with installed-mods.txt.

You can switch the report off at any time from the same settings page; SA
keeps working exactly as before. The files stay on your disk until you delete
them.


Future plans
------------

What is planned for the next releases is in the roadmap:
https://github.com/Rjoande/SituationalAwareness/blob/main/ROADMAP.md


Sending logs and screenshots
----------------------------

If a bug is hard to describe, files help more than words. Zip them and upload
the archive here, no account needed:
https://www.dropbox.com/request/3yix5g4b6kxagxwebn10

Name the zip SituationalAwareness_<issue number or forum nick>.zip (for
example SituationalAwareness_issue12.zip or
SituationalAwareness_forum-yournick.zip) and mention it in your issue or forum
post.

This link is for bugs and problems: a missing or broken panel, errors, wrong
times or readouts. If the only problem is that the weather SA shows does not
match the sky, send Weather Report samples through that section's own link
instead.

Useful files, in order of importance:

- KSP.log, in the KSP folder;
- Player.log:
    Windows: %USERPROFILE%\AppData\LocalLow\Squad\Kerbal Space Program\Player.log
    Linux:   ~/.config/unity3d/Squad/Kerbal Space Program/Player.log
    macOS:   ~/Library/Logs/Unity/Player.log
- screenshots (F1, saved in Screenshots/) with the SA panel in view;
- GameData/SituationalAwareness/PluginData/settings.cfg (SA's units, window
  position and panel scale);
- GameData/ModuleManager.ConfigCache, when the problem involves the weather,
  the science gate or a planet pack;
- the save (saves/<name>/persistent.sfs), if the bug depends on a specific
  vessel, body or situation: it also holds SA's per-save options.

Please reproduce the problem in a fresh game session first, then quit KSP
before zipping, so the logs are complete.

Privacy. Logs contain the paths of your KSP install, which on Windows usually
include your user name. Edit them out if you prefer; it does not affect the
diagnosis. Dropbox asks for a name and an email before uploading: a nickname
is fine. Files are deleted once the issue is closed.


License
-------

MIT. See LICENSE.txt.


Credits
-------

Author: Rjoande. Built with the help of Claude Code.

The weather reading reimplements a few formulas from Environmental Visual
Enhancements by LGhassen and contributors (MIT):
https://github.com/LGhassen/EnvironmentalVisualEnhancements
