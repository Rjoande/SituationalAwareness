using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace SituationalAwareness.Core
{
	/// <summary>
	/// Turns EVE's raw cloud layers into one weather state.
	///
	/// Classifies on FUNCTIONAL properties only, never on layer names: fall speed,
	/// particle count and optical density mean the same thing in any EVE
	/// volumetrics pack, whereas a name table silently mis-categorises every pack
	/// it has not been updated for. Holds no EVE types itself; EveWeatherReader
	/// does.
	/// </summary>
	internal static class WeatherClassifier
	{
		// --- Thresholds -----------------------------------------------------
		// Every number below is tuned empirically and sits at a genuinely fuzzy
		// boundary; none of them is a physical constant.

		/// <summary>
		/// What a layer could add to the sky at full coverage (density x
		/// thickness), below which it is a veil rather than a deck: a cirrus sheet
		/// reaches about 0.75, a low rain cloud starts a little above 2 and a
		/// cumulus deck runs to 60. The cut sits just under the thinnest deck
		/// measured, so it is the first number to revisit on a pack whose low
		/// cloud is thinner.
		/// </summary>
		private const double VeilMaxLayerDepth = 2.0;

		/// <summary>Optical depth (coverage x density x thickness overhead) that
		/// the DECKS alone must reach for the sky to read as cloudy. Veils never
		/// count towards it, however much of the sky they cover: a full cirrus
		/// sheet is still a sky the sun shines through.</summary>
		private const double CloudyOpticalDepth = 0.3;

		/// <summary>Optical depth of everything overhead, veils included, above
		/// which the sky is no longer plainly clear. Catches both a veil worth
		/// noticing and a deck too scattered to be called cloudy.</summary>
		private const double MostlyClearOpticalDepth = 0.1;

		/// <summary>Coverage AT the vessel above which we are inside a layer
		/// rather than under it.</summary>
		private const float FogCoverageHere = 0.15f;

		/// <summary>...and coverage overhead must be essentially nothing for it to
		/// be fog. This half matters more than the first: a thick layer that
		/// surrounds you AND continues above you is overcast, not fog, and without
		/// it a body with permanent haze reports fog forever.</summary>
		private const float FogCoverageSky = 0.05f;

		/// <summary>Particle fields smaller than this are scenery, not weather:
		/// real precipitation runs 50k-800k particles, an ambient haze a few
		/// hundred. Set below EVE's own 10000 default, so a config that never sets
		/// a count still counts as real weather.</summary>
		internal const float MinWeatherParticleCount = 5000f;

		/// <summary>Fall speed separating liquid from everything that drifts:
		/// rain is 12-25 and hail 32, while snow and dust sit at 0.3-0.8.</summary>
		internal const float LiquidFallSpeed = 5f;

		/// <summary>Interpolated lightning frequency, on a layer that really has a
		/// lightning config, above which precipitation is a thunderstorm. Mostly
		/// decides how far into the thunder cloud type you must be: a plain rain
		/// type sits an order of magnitude below it. Also used by the dry-lightning
		/// path.</summary>
		private const float ThunderstormLightning = 0.25f;

		/// <summary>
		/// Optical depth contributed by layers that can produce lightning, above
		/// which the sky is a thunderstorm even with nothing falling: a gas giant's
		/// permanent electrical deck has no rain layer to detect.
		///
		/// Weighting by optical depth rather than raw coverage is what makes this
		/// separable — ordinary skies score 0 here and a gas giant's score in the
		/// thousands, so anything from 5 to 100 behaves the same.
		/// </summary>
		private const double DryLightningOpticalDepth = 10.0;

		/// <summary>EVE's particle gate is 0..1 and EVE draws particles for any
		/// value above zero, so this sits where the first drops become visible:
		/// an order of magnitude higher and the panel keeps saying "cloudy" for
		/// minutes of game time under rain the player is already watching.</summary>
		internal const float PrecipitatingIntensity = 0.002f;

		// Weather changes on the scale of minutes, while sampling every layer
		// costs two CPU texture samples each, so the 10 Hz readout reuses a cached
		// classification rather than recomputing one per tick.
		private const double RefreshIntervalSec = 1.0;

		// --- Display hysteresis ---------------------------------------------
		// A vessel crossing a front, or parked on a clear/cloudy boundary, sees
		// the raw classification flip every few samples, so the shown state only
		// follows once the raw one has held. 30 s for the fuzzy calls, but 5 s
		// when precipitation starts or stops: EVE's particle gate is crisp and the
		// player can see the drops, so half a minute of CLEAR under visible rain
		// would read as a bug.
		private const double HoldPrecipSec = 5.0;
		private const double HoldOtherSec = 30.0;

		/// <summary>Horizon of the layers' clocks: three calendar days.
		/// Transitions past it are not worth a line, and "no change" past it is
		/// worth exactly one.</summary>
		private const int HorizonDays = 3;

		// --- Standing still -------------------------------------------------
		// The map forecast is exact for one fixed spot, so it is given only to
		// a vessel standing still: surface speed (vertical included, so a
		// parachute descent is movement) under the lower bound for a while,
		// until it exceeds the upper one. The gap between the two keeps a rover
		// crawling at walking pace from blinking the sentence on and off.
		private const double StationaryBelowSpeed = 1.0;
		private const double MovingAboveSpeed = 2.0;
		private const double StationaryDwellSec = 10.0;

		/// <summary>The shorter wait for a vessel that has not moved since it was
		/// first seen: sitting on the pad after a scene load is the common case,
		/// and it only needs long enough for the physics to settle.</summary>
		private const double StationaryDwellAtLoadSec = 2.0;

		/// <summary>Consecutive checks in which the sampler's "now" contradicts
		/// the live reading before the map forecast is set aside. The two use the
		/// same formula, so a lasting disagreement means the future sampler has
		/// lost track of EVE and its answers cannot be trusted.</summary>
		private const int MapMismatchLimit = 3;

		// --- On the move ----------------------------------------------------
		// A moving vessel gets the zone under it (WeatherAreaForecast), judged
		// at ground level: precipitation only exists near the ground, and the
		// question a pilot has is what is down there. Two situations get a
		// stock phrase instead, on bodies where a forecast exists at all.

		/// <summary>Once too fast for a zone to mean anything, the vessel must
		/// slow to this fraction of the limit before the forecast returns.</summary>
		private const double TooFastReleaseFactor = 0.9;

		/// <summary>Once in the upper atmosphere, the vessel must drop this far
		/// below the boundary before the forecast returns.</summary>
		private const double HighAltitudeReleaseM = 500.0;

		/// <summary>Ground level moving this much under the vessel redoes the
		/// zone: the rain shell is only a couple of kilometres deep, so the
		/// height it is cut at matters.</summary>
		private const double AreaAltitudeToleranceM = 500.0;

		/// <summary>At most one zone evaluation per real second when only the
		/// clock asks for it: under high time warp the five-minute cells go by
		/// several times a second.</summary>
		private const float AreaMinRealIntervalSec = 1f;

		private static bool? available;
		private static double lastSampleUT = double.NegativeInfinity;
		private static Vessel lastVessel;
		private static CelestialBody lastBody;
		private static bool lastBodyAirless;
		private static SaWeatherReadout cached;

		private static SaWeatherState shownState = SaWeatherState.Unknown;
		private static SaWeatherState candidateState = SaWeatherState.Unknown;
		private static double candidateSinceUT;
		private static List<EveLayerWindow> windows;

		private static bool stationary;
		private static bool hasMoved;
		private static double slowSinceUT = double.NaN;
		private static readonly List<WeatherSegment> Timeline = new List<WeatherSegment>();
		private static double timelineCell = double.NaN;
		private static bool mapUsable;
		private static int mapMismatches;
		private static bool mapWarned;
		private static Func<double, SaPrecipSample> mapSampler;

		private static bool? bodyHasPrecipitation;
		private static bool tooFast;
		private static bool tooHigh;
		private static bool zoneKnown;
		private static int zoneBand;
		private static int zoneWedge;
		private static double areaCell = double.NaN;
		private static double areaAltitude = double.NaN;
		private static float areaRealTime = float.NegativeInfinity;
		private static bool areaUsable;
		private static double areaShare;
		private static SaPrecipClass areaClass;
		private static SaForecastKind areaLoggedKind;
		private static readonly List<double> AreaLats = new List<double>();
		private static readonly List<double> AreaLons = new List<double>();
		private static readonly List<double> AreaWeights = new List<double>();
		private static Action<double, SaPrecipClass[]> areaSampler;

		/// <summary>EVE volumetrics present at all. Checked once; keeps every
		/// EVE type out of the code path on installs without it.</summary>
		internal static bool Available
		{
			get
			{
				if (available == null)
				{
					available = AssemblyLoader.loadedAssemblies.Any(a => a.name == "Atmosphere")
						&& AssemblyLoader.loadedAssemblies.Any(a => a.name == "EVEManager");
				}
				return available.Value;
			}
		}

		/// <summary>
		/// Current weather for this vessel, or an Unknown readout when there is
		/// nothing meaningful to say (no EVE, vacuum).
		///
		/// On an airless body EVE can still put a plume or a dust field in the
		/// way, and standing in one is weather worth showing; a sky-only state
		/// there is not, since a decorative layer or a ring overhead must not
		/// paint "clear" on every airless moon. Those are therefore reported as
		/// Unknown, so the section appears on entering a plume and goes away on
		/// leaving it.
		/// </summary>
		internal static SaWeatherReadout Classify(Vessel vessel, double ut)
		{
			if (!Available || vessel == null || vessel.mainBody == null)
			{
				return default(SaWeatherReadout);
			}

			bool sameContext = vessel == lastVessel && vessel.mainBody == lastBody;
			if (sameContext && ut - lastSampleUT >= 0.0 && ut - lastSampleUT < RefreshIntervalSec)
			{
				return cached;
			}
			// Keyed on vessel AND body: everything cached here is per body, so the
			// same craft arriving at another one must not keep reporting the
			// previous body's layers and time windows.
			if (!sameContext)
			{
				EveWeatherReader.ClearCaches();
				windows = null;
				shownState = SaWeatherState.Unknown;
				candidateState = SaWeatherState.Unknown;
				ResetForecast();
			}

			lastVessel = vessel;
			lastBody = vessel.mainBody;
			lastBodyAirless = !vessel.mainBody.atmosphere;
			lastSampleUT = ut;
			cached = Build(vessel, ut);
			cached.RawState = cached.State;
			cached.State = Filter(cached.State, ut);
			cached.Forecast = BuildForecast(vessel, cached.State, ut);
			if (lastBodyAirless && SaWeatherStates.IsSkyOnly(cached.State))
			{
				// Hidden, but the hysteresis above keeps tracking the real state,
				// so re-entering the plume is judged against Clear rather than
				// against a fresh Unknown.
				cached.State = SaWeatherState.Unknown;
				cached.Forecast = default(SaWeatherForecast);
			}
			return cached;
		}

		/// <summary>
		/// The hysteresis itself. Unknown passes straight through in both
		/// directions: leaving the atmosphere is not a flicker, and the first
		/// real reading after a scene load should not wait half a minute.
		/// Measured in UT, so under time warp a real change shows up after
		/// the same amount of game time rather than the same number of frames.
		/// </summary>
		private static SaWeatherState Filter(SaWeatherState raw, double ut)
		{
			if (raw == SaWeatherState.Unknown || shownState == SaWeatherState.Unknown)
			{
				shownState = raw;
				candidateState = raw;
				return shownState;
			}
			if (raw == shownState)
			{
				candidateState = raw;
				return shownState;
			}
			if (raw != candidateState)
			{
				candidateState = raw;
				candidateSinceUT = ut;
				return shownState;
			}
			bool precipInvolved = SaWeatherStates.PrecipClassOf(raw) != SaPrecipClass.None
				|| SaWeatherStates.PrecipClassOf(shownState) != SaPrecipClass.None;
			// On an airless body fog IS the weather, so entering it gets the quick
			// hold like precipitation: the plume is visible and the section should
			// not lag behind it. Leaving keeps the slow hold, so flying along the
			// edge of one does not blink the section on and off.
			bool enteringAirlessFog = lastBodyAirless && raw == SaWeatherState.Fog;
			double hold = precipInvolved || enteringAirlessFog ? HoldPrecipSec : HoldOtherSec;
			if (ut - candidateSinceUT >= hold) shownState = raw;
			return shownState;
		}

		/// <summary>
		/// The forecast sentence. The layers' clocks always get their say: their
		/// windows are static per body, read once, and what they promise holds
		/// anywhere on it. The cloud map then takes over wherever it has
		/// something to say inside its horizon: sampled at the vessel's own spot
		/// when it stands still, which gives exact times, and over the zone it
		/// is crossing when it moves, which gives odds. Too fast or too high for
		/// either, the line says so.
		/// </summary>
		private static SaWeatherForecast BuildForecast(Vessel vessel, SaWeatherState shown, double ut)
		{
			if (shown == SaWeatherState.Unknown) return default(SaWeatherForecast);
			if (windows == null) windows = EveWeatherReader.ReadWindows(vessel);
			double day = KSPUtil.dateTimeFormatter != null && KSPUtil.dateTimeFormatter.Day > 0
				? KSPUtil.dateTimeFormatter.Day
				: 21600.0;
			SaWeatherForecast clock = WeatherForecaster.Forecast(windows, shown, ut, HorizonDays * day);

			UpdateStationary(vessel, ut);
			bool fast = UpdateTooFast(vessel);
			bool high = UpdateTooHigh(vessel);
			if (fast || high)
			{
				if (bodyHasPrecipitation == null)
				{
					bodyHasPrecipitation = EveWeatherReader.HasPrecipitationLayers(vessel);
				}
				if (bodyHasPrecipitation.Value)
				{
					// Speed first: a re-entry is both, and reads as a blackout.
					timelineCell = double.NaN;
					areaCell = double.NaN;
					return new SaWeatherForecast { Kind = fast ? SaForecastKind.SignalLost : SaForecastKind.OutOfRange };
				}
			}

			if (!stationary)
			{
				timelineCell = double.NaN;
				return BuildAreaForecast(vessel, shown, ut, clock);
			}

			// One timeline per grid cell: the search is anchored to absolute UT,
			// so rebuilding it inside the same cell would find the same thing.
			double cell = WeatherMapForecast.CellOf(ut);
			if (cell != timelineCell)
			{
				timelineCell = cell;
				RebuildTimeline(vessel, ut);
			}
			if (!mapUsable || mapMismatches >= MapMismatchLimit) return clock;

			SaWeatherForecast map = WeatherMapForecast.Describe(Timeline, FallingClass(shown), ut);
			return WeatherMapForecast.Combine(map, clock);
		}

		private static void UpdateStationary(Vessel vessel, double ut)
		{
			double speed = vessel.srfSpeed;
			if (speed > MovingAboveSpeed)
			{
				stationary = false;
				hasMoved = true;
				slowSinceUT = double.NaN;
				return;
			}
			if (speed >= StationaryBelowSpeed)
			{
				// Between the bounds nothing changes, but it does not count
				// towards the wait either.
				if (!stationary) slowSinceUT = double.NaN;
				return;
			}
			if (stationary) return;
			if (double.IsNaN(slowSinceUT) || ut < slowSinceUT) slowSinceUT = ut;
			double dwell = hasMoved ? StationaryDwellSec : StationaryDwellAtLoadSec;
			if (ut - slowSinceUT >= dwell) stationary = true;
		}

		private static void RebuildTimeline(Vessel vessel, double ut)
		{
			mapUsable = EveWeatherReader.PrepareForecast(vessel);
			if (!mapUsable) return;
			try
			{
				// Created here rather than in a field initialiser: this body
				// only ever runs with EVE loaded.
				if (mapSampler == null) mapSampler = EveWeatherReader.SampleForecast;
				WeatherMapForecast.BuildTimeline(mapSampler, ut, Timeline);
				CompareWithLive(ut);
			}
			catch (Exception e)
			{
				mapUsable = false;
				WarnMapFailed(e);
			}
		}

		/// <summary>
		/// The self-check: asks the sampler prepared at the vessel's own spot
		/// what is falling right now and compares it with the live reading.
		/// </summary>
		private static void CompareWithLive(double ut)
		{
			SaPrecipClass live = cached.PrecipIntensity01 > 0.0
				? SaWeatherStates.PrecipClassOf(cached.RawState)
				: SaPrecipClass.None;
			SaPrecipClass sampled = mapSampler(ut).Class;
			mapMismatches = sampled == live ? 0 : mapMismatches + 1;
			if (mapMismatches == MapMismatchLimit && !mapWarned)
			{
				mapWarned = true;
				Debug.LogWarning("[SA] Map forecast disagrees with the live weather reading at UT "
					+ ut.ToString("0") + " (live " + live + ", sampled " + sampled
					+ "): using the layers' clocks until they agree again.");
			}
		}

		private static void WarnMapFailed(Exception e)
		{
			if (mapWarned) return;
			mapWarned = true;
			Debug.LogWarning("[SA] Map forecast failed, using the layers' clocks: " + e.Message);
		}

		private static bool UpdateTooFast(Vessel vessel)
		{
			double limit = WeatherAreaForecast.TooFastSpeed(vessel.mainBody.Radius);
			double speed = vessel.horizontalSrfSpeed;
			if (speed > limit) tooFast = true;
			else if (speed < limit * TooFastReleaseFactor) tooFast = false;
			return tooFast;
		}

		/// <summary>
		/// Upper atmosphere, by the altitude the game itself uses to tell flying
		/// low from flying high. By altitude alone: the game calls a suborbital
		/// vessel "in space" at any height, and it is the height that matters
		/// here. Never on the ground, and never on an airless body, where that
		/// altitude is a placeholder.
		/// </summary>
		private static bool UpdateTooHigh(Vessel vessel)
		{
			CelestialBody body = vessel.mainBody;
			bool onGround = vessel.situation == Vessel.Situations.LANDED
				|| vessel.situation == Vessel.Situations.SPLASHED
				|| vessel.situation == Vessel.Situations.PRELAUNCH;
			if (!body.atmosphere || body.scienceValues == null || onGround)
			{
				tooHigh = false;
				return false;
			}
			double boundary = body.scienceValues.flyingAltitudeThreshold;
			if (vessel.altitude >= boundary) tooHigh = true;
			else if (vessel.altitude < boundary - HighAltitudeReleaseM) tooHigh = false;
			return tooHigh;
		}

		/// <summary>
		/// The sentence for a moving vessel: the zone under it, evaluated once
		/// per zone and per five-minute cell and kept until one of the two
		/// changes. Falls back to the layers' clocks when the map cannot be
		/// sampled or has lost track of EVE.
		/// </summary>
		private static SaWeatherForecast BuildAreaForecast(Vessel vessel, SaWeatherState shown, double ut,
			SaWeatherForecast clock)
		{
			double lat = vessel.latitude;
			double lon = vessel.longitude;
			bool newZone = !zoneKnown || !WeatherAreaForecast.Contains(zoneBand, zoneWedge, lat, lon);
			if (newZone)
			{
				WeatherAreaForecast.ZoneOf(lat, lon, out zoneBand, out zoneWedge);
				zoneKnown = true;
			}

			// Ground level under the vessel; over water, the surface.
			double ground = vessel.terrainAltitude;
			if (vessel.mainBody.ocean && ground < 0.0) ground = 0.0;
			double cell = WeatherAreaForecast.CellOf(ut);
			bool due = cell != areaCell || Math.Abs(ground - areaAltitude) > AreaAltitudeToleranceM;
			if (newZone || (due && Time.realtimeSinceStartup - areaRealTime >= AreaMinRealIntervalSec))
			{
				areaCell = cell;
				areaAltitude = ground;
				areaRealTime = Time.realtimeSinceStartup;
				RebuildArea(vessel, ut);
			}
			if (!areaUsable || mapMismatches >= MapMismatchLimit) return clock;

			SaWeatherForecast area = WeatherAreaForecast.Describe(areaShare, areaClass, FallingClass(shown));
			return WeatherAreaForecast.Combine(area, clock);
		}

		private static void RebuildArea(Vessel vessel, double ut)
		{
			areaUsable = false;
			WeatherAreaForecast.FillPoints(zoneBand, zoneWedge, AreaLats, AreaLons, AreaWeights);
			if (!EveWeatherReader.PrepareArea(vessel, AreaLats, AreaLons, areaAltitude)) return;
			try
			{
				// Created here rather than in field initialisers: this body
				// only ever runs with EVE loaded.
				if (areaSampler == null) areaSampler = EveWeatherReader.SampleArea;
				if (mapSampler == null) mapSampler = EveWeatherReader.SampleForecast;
				WeatherAreaForecast.Evaluate(areaSampler, AreaWeights, areaCell, out areaShare, out areaClass);
				areaUsable = true;
				if (EveWeatherReader.PrepareForecast(vessel)) CompareWithLive(ut);

				// One line whenever the zone's call changes: the only way to
				// check the sentence on screen against the map afterwards.
				SaForecastKind kind = WeatherAreaForecast.Describe(areaShare, areaClass, SaPrecipClass.None).Kind;
				if (kind != areaLoggedKind)
				{
					areaLoggedKind = kind;
					Debug.Log("[SA] Area forecast: zone " + zoneBand + "/" + zoneWedge
						+ ", UT " + (areaCell * WeatherAreaForecast.CellSec).ToString("0", CultureInfo.InvariantCulture)
						+ ", ground " + areaAltitude.ToString("0", CultureInfo.InvariantCulture)
						+ " m, share " + areaShare.ToString("0.000", CultureInfo.InvariantCulture)
						+ " " + areaClass + " -> " + kind);
				}
			}
			catch (Exception e)
			{
				areaUsable = false;
				WarnMapFailed(e);
			}
		}

		/// <summary>
		/// The precipitation class the forecast should treat as "falling now".
		/// A thunderstorm with nothing falling (a gas giant's electrified deck)
		/// is a sky state as far as the forecast goes: there is no precipitation
		/// for it to end.
		/// </summary>
		private static SaPrecipClass FallingClass(SaWeatherState shown)
		{
			if (shown == cached.RawState && cached.PrecipIntensity01 <= 0.0) return SaPrecipClass.None;
			return SaWeatherStates.PrecipClassOf(shown);
		}

		private static void ResetForecast()
		{
			stationary = false;
			hasMoved = false;
			slowSinceUT = double.NaN;
			Timeline.Clear();
			timelineCell = double.NaN;
			mapUsable = false;
			mapMismatches = 0;
			mapWarned = false;
			bodyHasPrecipitation = null;
			tooFast = false;
			tooHigh = false;
			zoneKnown = false;
			areaCell = double.NaN;
			areaAltitude = double.NaN;
			areaRealTime = float.NegativeInfinity;
			areaUsable = false;
			areaLoggedKind = SaForecastKind.None;
		}

		private static SaWeatherReadout Build(Vessel vessel, double ut)
		{
			List<EveLayerReading> layers = EveWeatherReader.Read(vessel, ut);
			SaWeatherReadout result = new SaWeatherReadout { State = SaWeatherState.Clear };
			if (layers.Count == 0) return result;

			// --- 1. Precipitation: EVE's own particle gate decides, so SA
			// agrees with what the player can actually see falling.
			EveLayerReading precip = default(EveLayerReading);
			bool precipitating = false;
			foreach (EveLayerReading layer in layers)
			{
				if (layer.PrecipIntensity <= PrecipitatingIntensity) continue;
				if (layer.ParticleCount < MinWeatherParticleCount) continue;
				if (!precipitating || layer.PrecipIntensity > precip.PrecipIntensity)
				{
					precip = layer;
					precipitating = true;
				}
			}

			// --- 2. Sky opacity, for the clear/cloudy call. FX-only layers
			// render no volume, so they contribute nothing here even though
			// they may well be the precipitation above. Only what is still
			// ABOVE the vessel counts: an aircraft over a cloud deck is under a
			// clear sky.
			double opticalDepth = 0.0;
			double deckOpticalDepth = 0.0;
			double lightningOpticalDepth = 0.0;
			string thickest = null;
			string thickestElectrified = null;
			double thickestContribution = 0.0;
			double thickestElectrifiedContribution = 0.0;
			foreach (EveLayerReading layer in layers)
			{
				if (layer.FxOnly) continue;
				double layerDepth = (double)layer.Density * layer.ThicknessM;
				double contribution = layer.CoverageSky * layerDepth * layer.SkyFraction;
				if (contribution <= 0.0) continue;
				opticalDepth += contribution;
				if (layerDepth >= VeilMaxLayerDepth) deckOpticalDepth += contribution;
				if (contribution > thickestContribution)
				{
					thickestContribution = contribution;
					thickest = layer.Name;
				}
				if (layer.HasLightning && layer.LightningFrequency >= ThunderstormLightning)
				{
					lightningOpticalDepth += contribution;
					if (contribution > thickestElectrifiedContribution)
					{
						thickestElectrifiedContribution = contribution;
						thickestElectrified = layer.Name;
					}
				}
			}
			result.SkyOpticalDepth = opticalDepth;

			if (precipitating)
			{
				result.PrecipIntensity01 = precip.PrecipIntensity;
				result.DominantLayer = precip.Name;
				result.State = PrecipitationState(precip, vessel.mainBody);
				return result;
			}

			// --- 3. Electrical sky with nothing falling: a gas giant's permanent
			// storm deck. Only reachable once precipitation has been ruled out,
			// and only at an optical depth no ordinary weather reaches.
			if (lightningOpticalDepth >= DryLightningOpticalDepth)
			{
				result.State = SaWeatherState.Thunderstorm;
				result.DominantLayer = thickestElectrified;
				return result;
			}

			// --- 4. Fog: inside a layer rather than under one. After precipitation
			// (rain you are standing in is rain) and before cloudiness (the sky
			// above is irrelevant once you cannot see through the air around you).
			//
			// The "nothing overhead" half of the rule guards against permanent
			// haze and is skipped on airless bodies: a geyser plume is a tall
			// column, so from inside it there is always more plume above and the
			// rule could never fire, leaving such a body no reachable state.
			bool airless = !vessel.mainBody.atmosphere;
			EveLayerReading fog = layers
				.Where(l => !l.FxOnly && l.CoverageHere >= FogCoverageHere
					&& (airless || l.CoverageSky <= FogCoverageSky))
				.OrderByDescending(l => l.CoverageHere)
				.FirstOrDefault();
			if (fog.Name != null)
			{
				result.State = SaWeatherState.Fog;
				result.DominantLayer = fog.Name;
				return result;
			}

			// --- 5. The sky alone. Decks decide cloudy; anything short of that,
			// veils included, is at most a sky that is not quite empty.
			result.DominantLayer = thickest;
			if (deckOpticalDepth >= CloudyOpticalDepth) result.State = SaWeatherState.Cloudy;
			else if (opticalDepth >= MostlyClearOpticalDepth) result.State = SaWeatherState.MostlyClear;
			else result.State = SaWeatherState.Clear;
			return result;
		}

		/// <summary>
		/// What kind of precipitation this is, from the particle field's own
		/// physics rather than from any name: fast-falling particles are liquid,
		/// slow-drifting ones are snow on a body that has water and dust on one
		/// that does not. Lightning promotes it to a thunderstorm, but only when
		/// the layer really carries a lightning config.
		/// </summary>
		private static SaWeatherState PrecipitationState(EveLayerReading layer, CelestialBody body)
		{
			return PrecipitationState(layer.FallSpeed, layer.HasLightning, layer.LightningFrequency, body);
		}

		/// <summary>The same call on bare numbers, shared with the forecast
		/// sampler so a predicted event is named exactly as it will be shown.</summary>
		internal static SaWeatherState PrecipitationState(float fallSpeed, bool hasLightning, float lightningFrequency,
			CelestialBody body)
		{
			if (fallSpeed >= LiquidFallSpeed)
			{
				bool thunder = hasLightning && lightningFrequency >= ThunderstormLightning;
				return thunder ? SaWeatherState.Thunderstorm : SaWeatherState.Rain;
			}
			// Slow particles: snow where there is water to freeze, dust where
			// there is not. Body-level and crude, but it is the only distinction
			// EVE itself makes available without reading particle textures.
			return body.ocean ? SaWeatherState.Snow : SaWeatherState.DustStorm;
		}

		/// <summary>Called when the flight scene tears down: the cached EVE layer
		/// objects do not survive it.</summary>
		internal static void Reset()
		{
			lastVessel = null;
			lastBody = null;
			lastBodyAirless = false;
			lastSampleUT = double.NegativeInfinity;
			cached = default(SaWeatherReadout);
			shownState = SaWeatherState.Unknown;
			candidateState = SaWeatherState.Unknown;
			windows = null;
			ResetForecast();
			if (Available) EveWeatherReader.ClearCaches();
		}
	}
}
