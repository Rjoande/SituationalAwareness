namespace SituationalAwareness.Core
{
	/// <summary>
	/// Weather states SA can report. Deliberately a short list. The sky itself
	/// has three levels, and the middle one is a different KIND of cloud rather
	/// than a finer coverage step: MostlyClear is a sky with only thin veils (or
	/// very little of anything) in it, Cloudy one with real cloud decks.
	/// </summary>
	internal enum SaWeatherState
	{
		/// <summary>No EVE volumetric clouds installed, or nothing to report
		/// (vacuum, wrong scene). The section hides rather than lying.</summary>
		Unknown,
		Clear,
		/// <summary>High thin cloud, or a few scattered clouds: the sky is not
		/// empty, but nothing in it blocks the sun for long.</summary>
		MostlyClear,
		Cloudy,
		Fog,
		Rain,
		Snow,
		Thunderstorm,
		DustStorm
	}

	/// <summary>
	/// How much the current weather should worry a pilot. Drives the small alert
	/// badge on the weather icon: the icons stay a single neutral colour, so
	/// severity is carried by one dedicated mark, not by recolouring the glyph.
	/// </summary>
	internal enum SaWeatherSeverity
	{
		None,
		/// <summary>Reduced visibility, or something falling.</summary>
		Caution,
		/// <summary>Actively hostile: lightning, or dust thick enough to matter.</summary>
		Warning
	}

	/// <summary>
	/// What a layer can drop on you, independent of whether it is doing so
	/// right now. Coarser than SaWeatherState on purpose: a thunderstorm is
	/// rain with lightning, and for "will it rain later" the lightning is
	/// beside the point.
	/// </summary>
	internal enum SaPrecipClass
	{
		None,
		Liquid,
		Snow,
		Dust
	}

	internal static class SaWeatherStates
	{
		/// <summary>Which windowed layers count as "the same weather" when
		/// forecasting.</summary>
		internal static SaPrecipClass PrecipClassOf(SaWeatherState state)
		{
			switch (state)
			{
				case SaWeatherState.Rain:
				case SaWeatherState.Thunderstorm:
					return SaPrecipClass.Liquid;
				case SaWeatherState.Snow:
					return SaPrecipClass.Snow;
				case SaWeatherState.DustStorm:
					return SaPrecipClass.Dust;
				default:
					return SaPrecipClass.None;
			}
		}

		/// <summary>The plain state a class names when nothing more specific is
		/// known: a forecast, not an observation.</summary>
		internal static SaWeatherState StateOf(SaPrecipClass cls)
		{
			switch (cls)
			{
				case SaPrecipClass.Liquid: return SaWeatherState.Rain;
				case SaPrecipClass.Snow: return SaWeatherState.Snow;
				case SaPrecipClass.Dust: return SaWeatherState.DustStorm;
				default: return SaWeatherState.Unknown;
			}
		}

		/// <summary>
		/// The three states that only describe the sky, with nothing reaching the
		/// vessel. They share two rules: they are not worth a section on an
		/// airless body, and they are the ones whose icon may change at night.
		/// </summary>
		internal static bool IsSkyOnly(SaWeatherState state)
		{
			return state == SaWeatherState.Clear
				|| state == SaWeatherState.MostlyClear
				|| state == SaWeatherState.Cloudy;
		}

		/// <summary>The sky-only states are deliberately unmarked: a badge that
		/// shows up in ordinary weather stops meaning anything.</summary>
		internal static SaWeatherSeverity SeverityOf(SaWeatherState state)
		{
			switch (state)
			{
				case SaWeatherState.Fog:
				case SaWeatherState.Rain:
				case SaWeatherState.Snow:
					return SaWeatherSeverity.Caution;
				case SaWeatherState.Thunderstorm:
				case SaWeatherState.DustStorm:
					return SaWeatherSeverity.Warning;
				default:
					return SaWeatherSeverity.None;
			}
		}
	}

	/// <summary>
	/// One weather classification, plus the raw quantities behind it so the UI
	/// (and the survey companion, through SaExtensionPoint) can show or record
	/// WHY the state came out the way it did.
	/// </summary>
	internal struct SaWeatherReadout
	{
		/// <summary>The state SA shows, after WeatherClassifier's hysteresis.</summary>
		public SaWeatherState State;
		/// <summary>The call on this very sample, before any hysteresis. What a
		/// companion should record: a filter tuned for a calm panel is not what a
		/// threshold study wants.</summary>
		public SaWeatherState RawState;
		public SaWeatherForecast Forecast;
		/// <summary>Optical depth of everything overhead: coverage x cloud-type
		/// density x the layer thickness still above the vessel, summed over the
		/// active non-FX layers. Drives the clear / mostly clear / cloudy call.</summary>
		public double SkyOpticalDepth;
		/// <summary>EVE's own particle-field render gate at the vessel, 0..1:
		/// whether EVE is drawing precipitation particles here, and how densely.
		/// 0 when nothing is falling.</summary>
		public double PrecipIntensity01;
		/// <summary>Name of the layer that decided the state, for diagnostics only:
		/// a layer name is never a classification criterion.</summary>
		public string DominantLayer;
	}

	/// <summary>
	/// Which forecast sentence applies. Three sources feed it: the layers' clocks
	/// (WeatherForecaster), which are exact about when a weather system switches
	/// but say nothing of where its clouds are; the cloud map sampled at the
	/// vessel's own spot (WeatherMapForecast), exact about both but only for a
	/// vessel standing still; and the same map sampled over the zone a moving
	/// vessel is crossing (WeatherAreaForecast), which gives odds, not times.
	/// </summary>
	internal enum SaForecastKind
	{
		/// <summary>No precipitation layer on this body, or nothing worth a line.</summary>
		None,

		// --- From the clocks: bounds, valid anywhere on the body ---------------

		/// <summary>What is falling now ends no later than Seconds from now:
		/// its layers all close, with nothing of the same class opening first.</summary>
		Ends,
		/// <summary>A dormant layer able to produce State opens in Seconds, and
		/// nothing open now can. "Risk", because whether its coverage lands on the
		/// vessel is not knowable from the clock.</summary>
		Risk,
		/// <summary>Nothing can fall for Seconds: the horizon of whichever source
		/// said so (no window opening, or no rain on the map).</summary>
		Stable,
		/// <summary>One kind of weather is open and closes in Seconds with no
		/// reopening before: exposure bounded, outcome not.</summary>
		Possible,

		// --- From the map: exact, for a vessel standing still -------------------

		/// <summary>Precipitation beginning as State reaches the vessel in Seconds.</summary>
		Arrives,
		/// <summary>The same, less than a minute away.</summary>
		Imminent,
		/// <summary>What is falling stops in Seconds, with nothing falling after.</summary>
		EndsIn,
		/// <summary>The same, less than a minute away.</summary>
		Improving,
		/// <summary>What is falling outlasts the map's horizon (Seconds).</summary>
		Lasts,
		/// <summary>A shower too short to announce passes within the hour.</summary>
		Unsettled,

		// --- From the map: the zone under a moving vessel, no times -------------
		// State is the plain state of the class that reaches most of the zone.

		/// <summary>Precipitation reaches under a tenth of the zone within the hour.</summary>
		AreaIsolated,
		/// <summary>It reaches between a tenth and four tenths of it.</summary>
		AreaScattered,
		/// <summary>It reaches more than four tenths of it.</summary>
		AreaWidespread,

		// --- No forecast can be given, on a body that would have one ------------

		/// <summary>The vessel crosses a zone too fast for the zone to mean anything.</summary>
		SignalLost,
		/// <summary>The vessel is in the upper atmosphere.</summary>
		OutOfRange
	}

	internal struct SaWeatherForecast
	{
		public SaForecastKind Kind;
		/// <summary>Risk/Possible: the plain state the window can produce.
		/// Arrives/Imminent: the state the event begins as. Unused otherwise.</summary>
		public SaWeatherState State;
		/// <summary>Time to the event, in UT seconds; for Stable and Lasts, the
		/// horizon. Unused by the kinds that carry no time.</summary>
		public double Seconds;
	}
}
