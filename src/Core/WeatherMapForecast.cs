using System;
using System.Collections.Generic;

namespace SituationalAwareness.Core
{
	/// <summary>What falls on one fixed point at one instant, as the cloud map
	/// sampler reports it.</summary>
	internal struct SaPrecipSample
	{
		public SaPrecipClass Class;
		/// <summary>The state the classifier would show for it (Rain,
		/// Thunderstorm, Snow, DustStorm). Meaningful only when Class is not None.</summary>
		public SaWeatherState State;
	}

	/// <summary>A stretch of the coming hours with one kind of weather: dry
	/// (Class None) or one precipitation class.</summary>
	internal struct WeatherSegment
	{
		public double StartUT;
		public double EndUT;
		public SaPrecipClass Class;
		/// <summary>State at the segment's first instant: an arrival is named
		/// after how it begins.</summary>
		public SaWeatherState OnsetState;
		/// <summary>An isolated shower too short to be announced as an event.</summary>
		public bool IsEpisode;
	}

	/// <summary>
	/// The forecast for a vessel standing still, from the cloud map itself: EVE's
	/// maps drift as a pure function of universal time, so sampling the vessel's
	/// spot at future UTs says exactly when precipitation starts and stops there.
	///
	/// Pure: the sampler arrives as a delegate, so nothing here knows about EVE.
	/// Every search point sits on a grid anchored to absolute UT, which makes the
	/// timeline a function of position and grid cell alone: rebuilding it later
	/// finds the same event at the same UT, and the countdown never jitters.
	/// </summary>
	internal static class WeatherMapForecast
	{
		/// <summary>How far ahead the map is searched.</summary>
		internal const double HorizonSec = 21600.0;

		/// <summary>Grid cell, and the unit every search point is a multiple of.
		/// A new timeline is due whenever the current UT enters a new cell.</summary>
		internal const double CellSec = 30.0;

		// The first hour is searched cell by cell, so a passing shower is not
		// missed where it matters; the rest every fourth cell, where a rain map
		// texel takes longer than that to cross the vessel anyway.
		private const double FineSpanSec = 3600.0;
		private const int CoarseCells = 4;

		/// <summary>Precipitation shorter than this is a passing episode, and a
		/// dry spell shorter than this does not split an event.</summary>
		private const double MinEventSec = 120.0;

		/// <summary>An episode only counts when it is this close.</summary>
		private const double EpisodeWithinSec = 3600.0;

		/// <summary>Below this the countdown gives way to "imminent".</summary>
		private const double ImminentSec = 60.0;

		/// <summary>The grid cell a UT falls in: the timeline's cache key.</summary>
		internal static double CellOf(double ut) => Math.Floor(ut / CellSec);

		/// <summary>
		/// Fills <paramref name="timeline"/> with the segments from the start of
		/// the current grid cell to the horizon, already merged and marked.
		/// </summary>
		internal static void BuildTimeline(Func<double, SaPrecipSample> sample, double ut, List<WeatherSegment> timeline)
		{
			timeline.Clear();
			double start = CellOf(ut) * CellSec;
			double end = start + HorizonSec;
			double fineEnd = start + FineSpanSec;
			double coarseStep = CellSec * CoarseCells;

			SaPrecipSample first = sample(start);
			timeline.Add(new WeatherSegment { StartUT = start, Class = first.Class, OnsetState = first.State });

			double prevT = start;
			SaPrecipSample prev = first;
			double t = start;
			while (t < end)
			{
				// Coarse points sit on absolute multiples of the coarse step, so
				// they do not move as the fine span slides forward.
				double next = t < fineEnd
					? t + CellSec
					: Math.Floor(t / coarseStep + 1.0) * coarseStep;
				if (next > end) next = end;
				SaPrecipSample s = sample(next);
				Refine(sample, prevT, prev, next, s, timeline);
				prevT = next;
				prev = s;
				t = next;
			}

			MergeAndMark(timeline, end);
		}

		/// <summary>
		/// Records every class change between two samples. A span wider than one
		/// cell is first walked cell by cell; inside a cell the change is pinned
		/// to the second by bisection, on integer seconds so the result depends
		/// on the cell alone.
		/// </summary>
		private static void Refine(Func<double, SaPrecipSample> sample, double a, SaPrecipSample sa,
			double b, SaPrecipSample sb, List<WeatherSegment> timeline)
		{
			if (sa.Class == sb.Class) return;

			if (b - a > CellSec)
			{
				double prevT = a;
				SaPrecipSample prev = sa;
				for (double t = a + CellSec; t < b; t += CellSec)
				{
					SaPrecipSample s = sample(t);
					Refine(sample, prevT, prev, t, s, timeline);
					prevT = t;
					prev = s;
				}
				Refine(sample, prevT, prev, b, sb, timeline);
				return;
			}

			double lo = a;
			double hi = b;
			SaPrecipSample atHi = sb;
			while (hi - lo > 1.0)
			{
				double mid = Math.Floor((lo + hi) / 2.0);
				SaPrecipSample s = sample(mid);
				if (s.Class == sa.Class) lo = mid;
				else { hi = mid; atHi = s; }
			}

			// End times are filled in once the whole list exists.
			timeline.Add(new WeatherSegment { StartUT = hi, Class = atHi.Class, OnsetState = atHi.State });

			// The bisection may have stopped on a third class in between.
			if (atHi.Class != sb.Class) Refine(sample, hi, atHi, b, sb, timeline);
		}

		/// <summary>
		/// Turns raw segments into events: short dry spells between precipitation
		/// disappear, neighbours of one class become one, and what is left of the
		/// short showers is either folded into the event it touches or marked as
		/// an episode. The first and last segments are never "short": the first
		/// began before the timeline did and the last runs past it.
		/// </summary>
		private static void MergeAndMark(List<WeatherSegment> timeline, double end)
		{
			// Each segment ends where the next begins, the last at the horizon.
			for (int i = 0; i < timeline.Count; i++)
			{
				WeatherSegment s = timeline[i];
				s.EndUT = i + 1 < timeline.Count ? timeline[i + 1].StartUT : end;
				timeline[i] = s;
			}

			// 1. A dry spell under the minimum, with precipitation on both sides.
			for (int i = 1; i < timeline.Count - 1; i++)
			{
				WeatherSegment gap = timeline[i];
				if (gap.Class != SaPrecipClass.None || gap.EndUT - gap.StartUT >= MinEventSec) continue;
				if (timeline[i - 1].Class == SaPrecipClass.None || timeline[i + 1].Class == SaPrecipClass.None) continue;
				WeatherSegment before = timeline[i - 1];
				before.EndUT = gap.EndUT;
				timeline[i - 1] = before;
				timeline.RemoveAt(i);
				i--;
			}
			MergeSameClass(timeline);

			// 2. A short shower touching another kind of precipitation is part
			// of that event.
			for (int i = 1; i < timeline.Count - 1; i++)
			{
				WeatherSegment s = timeline[i];
				if (s.Class == SaPrecipClass.None || s.EndUT - s.StartUT >= MinEventSec) continue;
				if (timeline[i - 1].Class != SaPrecipClass.None)
				{
					WeatherSegment before = timeline[i - 1];
					before.EndUT = s.EndUT;
					timeline[i - 1] = before;
					timeline.RemoveAt(i);
					i--;
				}
				else if (timeline[i + 1].Class != SaPrecipClass.None)
				{
					WeatherSegment after = timeline[i + 1];
					after.StartUT = s.StartUT;
					timeline[i + 1] = after;
					timeline.RemoveAt(i);
					i--;
				}
			}
			MergeSameClass(timeline);

			// 3. What is still short stands alone between two dry spells.
			for (int i = 1; i < timeline.Count - 1; i++)
			{
				WeatherSegment s = timeline[i];
				if (s.Class == SaPrecipClass.None || s.EndUT - s.StartUT >= MinEventSec) continue;
				s.IsEpisode = true;
				timeline[i] = s;
			}
		}

		private static void MergeSameClass(List<WeatherSegment> timeline)
		{
			for (int i = 1; i < timeline.Count; i++)
			{
				if (timeline[i].Class != timeline[i - 1].Class) continue;
				WeatherSegment before = timeline[i - 1];
				before.EndUT = timeline[i].EndUT;
				timeline[i - 1] = before;
				timeline.RemoveAt(i);
				i--;
			}
		}

		/// <summary>
		/// The sentence for this instant. <paramref name="falling"/> is the
		/// precipitation class the panel is SHOWING (None for any sky-only state,
		/// fog, or a dry thunderstorm): the sentence follows the label, so the
		/// few seconds the label lags the sky read as "imminent" / "improving".
		/// </summary>
		internal static SaWeatherForecast Describe(List<WeatherSegment> timeline, SaPrecipClass falling, double ut)
		{
			if (timeline == null || timeline.Count == 0) return default(SaWeatherForecast);

			int now = 0;
			while (now < timeline.Count - 1 && timeline[now].EndUT <= ut) now++;
			WeatherSegment current = timeline[now];

			if (falling == SaPrecipClass.None)
			{
				for (int i = now; i < timeline.Count; i++)
				{
					WeatherSegment s = timeline[i];
					if (s.Class == SaPrecipClass.None) continue;
					double wait = Math.Max(0.0, s.StartUT - ut);
					if (s.IsEpisode)
					{
						// Further off, an episode is not worth unsettling the
						// line for: keep looking past it.
						if (wait > EpisodeWithinSec) continue;
						return new SaWeatherForecast { Kind = SaForecastKind.Unsettled };
					}
					return wait < ImminentSec
						? new SaWeatherForecast { Kind = SaForecastKind.Imminent, State = s.OnsetState }
						: new SaWeatherForecast { Kind = SaForecastKind.Arrives, State = s.OnsetState, Seconds = wait };
				}
				return new SaWeatherForecast { Kind = SaForecastKind.Stable, Seconds = HorizonSec };
			}

			// Something is shown as falling. If the map already says dry, the
			// label is about to follow.
			if (current.Class == SaPrecipClass.None) return new SaWeatherForecast { Kind = SaForecastKind.Improving };
			if (now == timeline.Count - 1) return new SaWeatherForecast { Kind = SaForecastKind.Lasts, Seconds = HorizonSec };

			double left = Math.Max(0.0, current.EndUT - ut);
			WeatherSegment next = timeline[now + 1];
			if (next.Class != SaPrecipClass.None)
			{
				// Another kind takes over with no dry spell: name what arrives.
				return left < ImminentSec
					? new SaWeatherForecast { Kind = SaForecastKind.Imminent, State = next.OnsetState }
					: new SaWeatherForecast { Kind = SaForecastKind.Arrives, State = next.OnsetState, Seconds = left };
			}
			return left < ImminentSec
				? new SaWeatherForecast { Kind = SaForecastKind.Improving }
				: new SaWeatherForecast { Kind = SaForecastKind.EndsIn, Seconds = left };
		}

		/// <summary>
		/// The map sees six hours, the layers' clocks three days. Where the map
		/// finds nothing to say inside its horizon, a clock sentence that reaches
		/// further replaces it: but only one the map cannot contradict.
		/// </summary>
		internal static SaWeatherForecast Combine(SaWeatherForecast map, SaWeatherForecast clock)
		{
			if (map.Kind == SaForecastKind.Stable)
			{
				if (clock.Kind == SaForecastKind.Stable) return clock;
				if (clock.Kind == SaForecastKind.Risk && clock.Seconds > HorizonSec) return clock;
			}
			else if (map.Kind == SaForecastKind.Lasts)
			{
				if (clock.Kind == SaForecastKind.Ends && clock.Seconds > HorizonSec) return clock;
			}
			return map;
		}
	}
}
