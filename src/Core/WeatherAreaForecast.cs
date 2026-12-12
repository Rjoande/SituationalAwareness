using System;
using System.Collections.Generic;

namespace SituationalAwareness.Core
{
	/// <summary>
	/// The forecast for a vessel on the move: no times, but a statement about
	/// the ground it is over. The body is cut into fixed zones about five
	/// degrees of arc across, and the cloud map is sampled over the whole zone
	/// for the coming hour; the share of the zone that gets precipitation at
	/// least once IS the chance of meeting some at a random spot in it, so the
	/// sentence is read straight off that share.
	///
	/// Pure: the sampler arrives as a delegate, so nothing here knows about EVE.
	/// Zones, sample points and sampling times are all fixed (the times sit on
	/// a grid anchored to absolute UT), so the same zone gives the same answer
	/// to anyone crossing it in the same five minutes.
	/// </summary>
	internal static class WeatherAreaForecast
	{
		/// <summary>Zone size, in degrees of arc, in both directions.</summary>
		private const double ZoneDeg = 5.0;

		/// <summary>Band index of the polar caps: everything past the last full
		/// band is one zone, a disc as wide as any other zone.</summary>
		private const int CapBand = 18;

		/// <summary>How far past a zone's edge the vessel must go before the
		/// forecast switches zone, in degrees of arc: a rover driving along an
		/// edge would otherwise flip the sentence at every wobble.</summary>
		private const double EdgeMarginDeg = 0.25;

		/// <summary>Sample points per side of a zone, about one every two texels
		/// of a 2048-wide rain map. Coarser grids start missing whole cells.</summary>
		private const int GridSide = 14;

		/// <summary>How far ahead the zone is searched.</summary>
		internal const double HorizonSec = 3600.0;

		/// <summary>A new evaluation is due whenever the UT enters a new cell.</summary>
		internal const double CellSec = 300.0;

		// A rain cell takes over ten minutes to cross a point, so sampling the
		// hour more finely than this finds nothing more.
		private const double StepSec = 600.0;
		private const int Steps = 7;

		/// <summary>Share of the zone below which showers are isolated (one
		/// chance in ten at most), and from which rain is widespread.</summary>
		private const double ScatteredShare = 0.10;
		private const double WidespreadShare = 0.40;

		/// <summary>A zone crossed faster than this is left before its forecast
		/// can mean anything.</summary>
		private const double MinCrossingSec = 120.0;

		private static bool[] hitLiquid = new bool[0];
		private static bool[] hitSnow = new bool[0];
		private static bool[] hitDust = new bool[0];
		private static SaPrecipClass[] buffer = new SaPrecipClass[0];

		/// <summary>The grid cell a UT falls in: the evaluation's cache key.</summary>
		internal static double CellOf(double ut) => Math.Floor(ut / CellSec);

		/// <summary>Horizontal surface speed above which a vessel crosses a zone
		/// of this body in less than the minimum time.</summary>
		internal static double TooFastSpeed(double bodyRadius)
		{
			return bodyRadius * ZoneDeg * Math.PI / 180.0 / MinCrossingSec;
		}

		// --- Zones ----------------------------------------------------------
		// Bands five degrees tall, centred on the multiples of five so that
		// the equator runs through the middle of one (a launch site on it is
		// not on a seam). Each band is cut into as many wedges as keep them
		// five degrees of arc wide, so they widen in longitude towards the
		// poles; wedge 0 is centred on longitude 0.

		private static int WedgesIn(int band)
		{
			double centre = band * ZoneDeg * Math.PI / 180.0;
			return Math.Max(1, (int)Math.Round(360.0 / ZoneDeg * Math.Cos(centre)));
		}

		private static double Wrap180(double deg)
		{
			deg %= 360.0;
			if (deg > 180.0) deg -= 360.0;
			else if (deg < -180.0) deg += 360.0;
			return deg;
		}

		internal static void ZoneOf(double lat, double lon, out int band, out int wedge)
		{
			band = Math.Max(-CapBand, Math.Min(CapBand, (int)Math.Round(lat / ZoneDeg)));
			wedge = 0;
			if (Math.Abs(band) == CapBand) return;
			int count = WedgesIn(band);
			wedge = (((int)Math.Round(Wrap180(lon) / (360.0 / count))) % count + count) % count;
		}

		/// <summary>True while the position is inside the zone or within the
		/// edge margin around it.</summary>
		internal static bool Contains(int band, int wedge, double lat, double lon)
		{
			double half = ZoneDeg / 2.0;
			if (band == CapBand) return lat >= 90.0 - half - EdgeMarginDeg;
			if (band == -CapBand) return lat <= -90.0 + half + EdgeMarginDeg;
			if (Math.Abs(lat - band * ZoneDeg) > half + EdgeMarginDeg) return false;

			double width = 360.0 / WedgesIn(band);
			// The margin is an arc; in longitude it is wider the higher the latitude.
			double cos = Math.Max(0.01, Math.Cos(lat * Math.PI / 180.0));
			return Math.Abs(Wrap180(lon - wedge * width)) <= width / 2.0 + EdgeMarginDeg / cos;
		}

		/// <summary>
		/// The zone's sample points, with the weight each carries towards the
		/// share: a wedge is sampled on a regular latitude/longitude grid, whose
		/// rows cover less ground the nearer the pole they are; a cap on a
		/// sunflower pattern, where every point covers the same.
		/// </summary>
		internal static void FillPoints(int band, int wedge, List<double> lats, List<double> lons, List<double> weights)
		{
			lats.Clear();
			lons.Clear();
			weights.Clear();

			if (Math.Abs(band) == CapBand)
			{
				int count = GridSide * GridSide;
				const double GoldenAngleDeg = 137.50776405;
				for (int i = 0; i < count; i++)
				{
					double fromPole = ZoneDeg / 2.0 * Math.Sqrt((i + 0.5) / count);
					lats.Add(band > 0 ? 90.0 - fromPole : -90.0 + fromPole);
					lons.Add(Wrap180(i * GoldenAngleDeg));
					weights.Add(1.0);
				}
				return;
			}

			double width = 360.0 / WedgesIn(band);
			double south = band * ZoneDeg - ZoneDeg / 2.0;
			double west = wedge * width - width / 2.0;
			for (int i = 0; i < GridSide; i++)
			{
				double lat = south + (i + 0.5) * ZoneDeg / GridSide;
				double weight = Math.Cos(lat * Math.PI / 180.0);
				for (int j = 0; j < GridSide; j++)
				{
					lats.Add(lat);
					lons.Add(Wrap180(west + (j + 0.5) * width / GridSide));
					weights.Add(weight);
				}
			}
		}

		// --- The share ------------------------------------------------------

		/// <summary>
		/// Samples every point of the zone over the hour that starts with the
		/// grid cell and returns the weighted share of them that precipitation
		/// reaches at least once, and which class reaches the most.
		/// <paramref name="sampleAll"/> fills one class per point for a UT.
		/// </summary>
		internal static void Evaluate(Action<double, SaPrecipClass[]> sampleAll, List<double> weights, double cell,
			out double share, out SaPrecipClass dominant)
		{
			int count = weights.Count;
			if (buffer.Length < count)
			{
				buffer = new SaPrecipClass[count];
				hitLiquid = new bool[count];
				hitSnow = new bool[count];
				hitDust = new bool[count];
			}
			for (int i = 0; i < count; i++)
			{
				hitLiquid[i] = false;
				hitSnow[i] = false;
				hitDust[i] = false;
			}

			double start = cell * CellSec;
			for (int step = 0; step < Steps; step++)
			{
				sampleAll(start + step * StepSec, buffer);
				for (int i = 0; i < count; i++)
				{
					switch (buffer[i])
					{
						case SaPrecipClass.Liquid: hitLiquid[i] = true; break;
						case SaPrecipClass.Snow: hitSnow[i] = true; break;
						case SaPrecipClass.Dust: hitDust[i] = true; break;
					}
				}
			}

			double total = 0.0, any = 0.0, liquid = 0.0, snow = 0.0, dust = 0.0;
			for (int i = 0; i < count; i++)
			{
				double w = weights[i];
				total += w;
				if (hitLiquid[i]) liquid += w;
				if (hitSnow[i]) snow += w;
				if (hitDust[i]) dust += w;
				if (hitLiquid[i] || hitSnow[i] || hitDust[i]) any += w;
			}

			share = total > 0.0 ? any / total : 0.0;
			dominant = SaPrecipClass.None;
			if (any <= 0.0) return;
			dominant = SaPrecipClass.Liquid;
			if (snow > liquid) dominant = SaPrecipClass.Snow;
			if (dust > Math.Max(liquid, snow)) dominant = SaPrecipClass.Dust;
		}

		/// <summary>
		/// The sentence for a share. <paramref name="falling"/> is the class the
		/// panel is showing as falling on the vessel (None otherwise): a zone the
		/// grid found dry is never called stable under a rain label, the vessel
		/// itself being the proof that something is about.
		/// </summary>
		internal static SaWeatherForecast Describe(double share, SaPrecipClass dominant, SaPrecipClass falling)
		{
			if (share <= 0.0 || dominant == SaPrecipClass.None)
			{
				if (falling == SaPrecipClass.None)
				{
					return new SaWeatherForecast { Kind = SaForecastKind.Stable, Seconds = HorizonSec };
				}
				return new SaWeatherForecast { Kind = SaForecastKind.AreaIsolated, State = SaWeatherStates.StateOf(falling) };
			}

			SaForecastKind kind = share < ScatteredShare ? SaForecastKind.AreaIsolated
				: share < WidespreadShare ? SaForecastKind.AreaScattered
				: SaForecastKind.AreaWidespread;
			return new SaWeatherForecast { Kind = kind, State = SaWeatherStates.StateOf(dominant) };
		}

		/// <summary>
		/// The zone is known for an hour, the layers' clocks for three days.
		/// Where the zone is dry, a clock sentence that reaches further replaces
		/// "stable for 1h+": but only one the map cannot contradict.
		/// </summary>
		internal static SaWeatherForecast Combine(SaWeatherForecast area, SaWeatherForecast clock)
		{
			if (area.Kind != SaForecastKind.Stable) return area;
			if (clock.Kind == SaForecastKind.Stable) return clock;
			if (clock.Kind == SaForecastKind.Risk && clock.Seconds > HorizonSec) return clock;
			return area;
		}
	}
}
