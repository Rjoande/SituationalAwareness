using System;
using System.Collections.Generic;
using KSP.Localization;
using SituationalAwareness.Core;
using UnityEngine;
using UnityEngine.UI;

namespace SituationalAwareness.UI
{
	/// <summary>
	/// Vector dial in three variants (surface arc, orbit ring, tidal-lock
	/// horizon) plus the progress timeline, design doc §6.2/§6.3. Shapes are
	/// built once and toggled or repositioned per refresh, and are always drawn
	/// rather than set as glyphs a stock font may not have.
	/// </summary>
	internal static class SaDial
	{
		private const float Rad2Deg = 180f / Mathf.PI;
		// High, because each segment is an independent quad and the join discs
		// only hide so much: smaller segments shrink the remaining gaps, and this
		// is a tiny 2D UI mesh either way.
		private const int ArcSegments = 90;
		// The root star orbits nothing, so it has no configurable orbit colour of
		// its own and a fixed gold tone stands in. A secondary star really does
		// orbit the root Sun and keeps its own colour (see SaReadout.BodyIsSun).
		private static readonly Color StarDiscColor = new Color(1f, 0.8f, 0.2f, 1f);
		private const int OrbitSegments = 36;
		// 10 degrees each, like the orbit ring: half a turn, and one segment here
		// is one segment of the bar's daylight stretch.
		private const int SurfaceSegments = 18;
		// Divides evenly into quarters, so sunrise and sunset fall between two
		// segments, and matches the orbit ring.
		private const int TimelineSegments = 36;
		private const float SurfaceRadius = 45f;
		private static readonly Vector2 SurfaceCenter = new Vector2(0f, -25f);
		// Dark rim that detaches the sun from the arc under it.
		private const float SunHaloWidth = 1.2f;
		private static readonly List<Vector2> EmptyPoints = new List<Vector2>();

		public class Handle
		{
			// Surface (dial area centered on svg-like 110x70, horizon at y=-25)
			public GameObject surfaceGroup;
			// Track and fill are the continuous form, surfaceSegments the segmented
			// one: only one of the two is active (SaParams.SegmentedDial).
			public SaVectorLine surfaceTrack, surfaceFill, surfaceHorizon;
			public SaVectorSegments surfaceSegments;
			public SaVectorDot surfaceSunHalo, surfaceSun;

			// Orbit (ring centered at origin, radius 30)
			public GameObject orbitGroup;
			public SaVectorSegments orbitRing;
			public SaVectorDot orbitPlanet;
			public SaVectorLine orbitPeriapsisTick, orbitApoapsisTick;
			public Text orbitPeriapsisLabel, orbitApoapsisLabel;

			// Tidal lock (same area as surface, static horizon)
			public GameObject lockGroup;
			public SaVectorLine lockHorizon;
			public SaVectorDot lockSun;

			public Text phaseLabel;
			public Text subLabel;
			// Parent of phaseLabel/subLabel, exposed so SaWindow can stretch a
			// click-catcher over the whole area: SaWindow owns all click
			// behaviour, SaDial only builds visuals.
			public Transform labelsArea;

			// Timeline: continuous track or segmented bar, same rule as the arc.
			public GameObject timelineRoot;
			// Divider above the bar, built by SaWindow: hidden together with it.
			public GameObject timelineDivider;
			public GameObject timelineTrack;
			public SaVectorBar timelineBar;
			public Image timelineDayImage;
			public RectTransform timelineDay;
			public RectTransform timelineCursor;
			public Text timelineTickLeft, timelineTickMid, timelineTickRight;
		}

		private static Vector2 SurfaceP(float svgX, float svgY) => new Vector2(svgX - 55f, 35f - svgY);

		/// <summary>
		/// Builds the dial alone. The timeline is built separately by
		/// BuildTimeline, which the window calls AFTER the data rows so it lands
		/// at the bottom of the data column (design doc §6.3).
		/// </summary>
		public static Handle Build(Transform dialParent)
		{
			Handle h = new Handle();

			GameObject area = SaUi.Go("DialArea", dialParent);
			SaUi.Size(area, 106f, 64f);
			RectTransform areaRect = (RectTransform)area.transform;
			areaRect.pivot = new Vector2(0.5f, 0.5f);

			// --- surface arc ---
			h.surfaceGroup = SaUi.Go("Surface", areaRect);
			CenterRect(h.surfaceGroup);
			h.surfaceTrack = NewLine(h.surfaceGroup.transform, SaUi.PanelEdge, 5f, false);
			h.surfaceHorizon = NewLine(h.surfaceGroup.transform, SaUi.PanelEdge, 1.5f, true);
			h.surfaceFill = NewLine(h.surfaceGroup.transform, SaUi.Amber, 5f, false);
			h.surfaceSegments = NewArc(h.surfaceGroup.transform, SurfaceSegments, SurfaceCenter, SurfaceRadius, 4f);
			h.surfaceSunHalo = NewDot(h.surfaceGroup.transform, SaUi.Panel);
			h.surfaceSun = NewDot(h.surfaceGroup.transform, SaUi.Amber);
			SetPoints(h.surfaceTrack, ArcPoints(SurfaceCenter, SurfaceRadius, 180f, 0f));

			// --- orbit ring ---
			h.orbitGroup = SaUi.Go("Orbit", areaRect);
			CenterRect(h.orbitGroup);
			// Colour is set each refresh in UpdateOrbit, since default vs per-body
			// map colour depends on a setting: this one is a placeholder.
			h.orbitPlanet = NewDot(h.orbitGroup.transform, SaUi.OrbitPlanetDefault);
			h.orbitPlanet.SetPosition(Vector2.zero, 14f);
			// Amber in light, blue in shadow, white where the vessel is now.
			h.orbitRing = NewRing(h.orbitGroup.transform, OrbitSegments, 30f, 4f, 0.72f);
			h.orbitPeriapsisTick = NewLine(h.orbitGroup.transform, SaUi.TextDim, 1.5f, false);
			h.orbitApoapsisTick = NewLine(h.orbitGroup.transform, SaUi.TextDim, 1.5f, false);
			h.orbitPeriapsisLabel = NewApsisLabel(h.orbitGroup.transform, "#autoLOC_6003116");
			h.orbitApoapsisLabel = NewApsisLabel(h.orbitGroup.transform, "#autoLOC_6003115");

			// --- tidal lock ---
			h.lockGroup = SaUi.Go("TidalLock", areaRect);
			CenterRect(h.lockGroup);
			h.lockHorizon = NewLine(h.lockGroup.transform, SaUi.PanelEdge, 1.5f, true);
			SetPoints(h.lockHorizon, new List<Vector2> { SurfaceP(5f, 60f), SurfaceP(105f, 60f) });
			h.lockSun = NewDot(h.lockGroup.transform, SaUi.Amber);

			GameObject labels = SaUi.Go("Labels", dialParent);
			// Enough spacing that the phase label and the sub-line below it do not
			// read as one block.
			SaUi.Vertical(labels, 0, 8f);
			h.phaseLabel = SaUi.Label(labels.transform, "-", 12, SaUi.Text, TextAnchor.MiddleCenter);
			h.subLabel = SaUi.Label(labels.transform, "-", 10, SaUi.TextDim, TextAnchor.MiddleCenter);
			h.labelsArea = labels.transform;

			return h;
		}

		/// <summary>
		/// Mini-dial for the collapsed strip (design doc §6.7): a <see cref="Handle"/>
		/// reduced to what stays legible at icon size, so surface keeps only the
		/// track arc and sun dot, and orbit drops the central planet disc. One
		/// shared instance per window, one group active at a time.
		/// </summary>
		public class StripHandle
		{
			public GameObject surfaceGroup;
			public SaVectorLine surfaceTrack;
			public SaVectorSegments surfaceSegments;
			public SaVectorDot surfaceSunHalo, surfaceSun;

			public GameObject orbitGroup;
			public SaVectorSegments orbitRing;

			public GameObject lockGroup;
			public SaVectorLine lockHorizon;
			public SaVectorDot lockSun;
		}

		private const float StripSurfaceRadius = 11f;
		private const float StripSurfaceCenterY = -6f;
		// 20 degrees each: half the extended dial's count.
		private const int StripSurfaceSegments = 9;
		private const float StripOrbitRadius = 8.5f;
		// 30 degrees each, thinner and more widely spaced than in the extended
		// dial: at this size a finer ring runs together.
		private const int StripOrbitSegments = 12;
		private const float StripOrbitThickness = 2.5f;
		private const float StripOrbitFilledShare = 0.6f;

		public static StripHandle BuildStripIcon(Transform parent)
		{
			StripHandle h = new StripHandle();

			GameObject area = SaUi.Go("StripIcon", parent);
			SaUi.Size(area, 26f, 22f);
			RectTransform areaRect = (RectTransform)area.transform;
			areaRect.pivot = new Vector2(0.5f, 0.5f);

			Vector2 surfaceCenter = new Vector2(0f, StripSurfaceCenterY);

			h.surfaceGroup = SaUi.Go("Surface", areaRect);
			CenterRect(h.surfaceGroup);
			h.surfaceTrack = NewLine(h.surfaceGroup.transform, SaUi.PanelEdge, 3f, false);
			SetPoints(h.surfaceTrack, ArcPoints(surfaceCenter, StripSurfaceRadius, 180f, 0f));
			h.surfaceSegments = NewArc(h.surfaceGroup.transform, StripSurfaceSegments, surfaceCenter, StripSurfaceRadius, 3f);
			h.surfaceSunHalo = NewDot(h.surfaceGroup.transform, SaUi.Panel);
			h.surfaceSun = NewDot(h.surfaceGroup.transform, SaUi.Amber);

			h.orbitGroup = SaUi.Go("Orbit", areaRect);
			CenterRect(h.orbitGroup);
			h.orbitRing = NewRing(h.orbitGroup.transform, StripOrbitSegments, StripOrbitRadius,
				StripOrbitThickness, StripOrbitFilledShare);

			h.lockGroup = SaUi.Go("TidalLock", areaRect);
			CenterRect(h.lockGroup);
			h.lockHorizon = NewLine(h.lockGroup.transform, SaUi.PanelEdge, 2f, true);
			SetPoints(h.lockHorizon, new List<Vector2>
			{
				surfaceCenter + new Vector2(-StripSurfaceRadius, 0f),
				surfaceCenter + new Vector2(StripSurfaceRadius, 0f)
			});
			h.lockSun = NewDot(h.lockGroup.transform, SaUi.Amber);

			return h;
		}

		/// <summary>The same per-mode formulas as <see cref="Update"/>, at the
		/// strip's smaller radii: the same SaReadout fields are reused rather than
		/// re-derived, so the two views cannot disagree.</summary>
		public static void UpdateStripIcon(StripHandle h, SaReadout r)
		{
			h.surfaceGroup.SetActive(r.Mode == SaMode.Surface);
			h.orbitGroup.SetActive(r.Mode == SaMode.Orbit);
			h.lockGroup.SetActive(r.Mode == SaMode.TidalLock);

			switch (r.Mode)
			{
				case SaMode.Surface:
				{
					bool segmented = SaParams.SegmentedDial;
					h.surfaceSegments.gameObject.SetActive(segmented);
					h.surfaceTrack.gameObject.SetActive(!segmented);

					// Stellar dive: no discrete sun position makes sense when the
					// vessel is at or in the star itself, so the track ring turns
					// danger red instead — the strip has no separate fill element
					// to paint like the extended dial's full red arc.
					if (r.BodyIsStar)
					{
						h.surfaceTrack.color = SaUi.Danger;
						SetArcSegments(h.surfaceSegments, 1.0, SaUi.Danger);
						HideSun(h.surfaceSunHalo, h.surfaceSun);
						break;
					}
					h.surfaceTrack.color = SaUi.PanelEdge;
					// Near the pole the ring keeps its neutral colour — nothing is
					// hazardous here — and simply loses the sun dot, longitude
					// being unreliable there.
					if (r.NearPole)
					{
						SetArcSegments(h.surfaceSegments, -1.0, SaUi.Amber);
						HideSun(h.surfaceSunHalo, h.surfaceSun);
						break;
					}

					Vector2 center = new Vector2(0f, StripSurfaceCenterY);
					double hourAngle = SolarMath.HourAngleDeg(r.DayProgress01);
					bool isDay = Math.Abs(hourAngle) <= 90.0;
					double t = isDay ? Mathf.Clamp01((float)((hourAngle + 90.0) / 180.0)) : 0.0;
					SetArcSegments(h.surfaceSegments, isDay ? t : -1.0, Lit(r));
					if (isDay) ShowSun(h.surfaceSunHalo, h.surfaceSun, ArcPoint(center, StripSurfaceRadius, 180f - (float)t * 180f), 2.5f, Lit(r));
					else HideSun(h.surfaceSunHalo, h.surfaceSun);
					break;
				}
				case SaMode.Orbit:
				{
					SetOrbitRing(h.orbitRing, r);
					break;
				}
				default:
				{
					float elevRad = (float)(r.SunElevationDeg * Mathf.Deg2Rad);
					float y = Mathf.Clamp(StripSurfaceCenterY + Mathf.Sin(elevRad) * StripSurfaceRadius,
						StripSurfaceCenterY - StripSurfaceRadius, StripSurfaceCenterY + StripSurfaceRadius);
					h.lockSun.color = Lit(r);
					h.lockSun.SetPosition(new Vector2(0f, y), 3f);
					break;
				}
			}
		}

		/// <summary>Builds the progress timeline (design doc §6.3) in its own
		/// parent; call after the data rows so it lands at the bottom.</summary>
		public static void BuildTimeline(Handle h, Transform parent)
		{
			GameObject wrap = SaUi.Go("Timeline", parent);
			h.timelineRoot = wrap;
			VerticalLayoutGroup wrapGroup = SaUi.Vertical(wrap, 0, 2f);
			// The timeline sits directly in dataCol, which carries no horizontal
			// padding of its own (dividers must bleed to the true edges), so it
			// needs the same indent as every row or it renders flush against both
			// window edges. The top padding keeps it off the divider above.
			wrapGroup.padding = new RectOffset(12, 12, 4, 0);

			RectTransform track = SaUi.Bordered("Track", wrap.transform, SaUi.Inset, SaUi.PanelEdge);
			SaUi.Size(track.gameObject, -1f, 6f);
			h.timelineTrack = track.gameObject;

			Image day = SaUi.Panel_("Day", track, SaUi.AmberDim);
			h.timelineDayImage = day;
			RectTransform dayRect = day.rectTransform;
			dayRect.pivot = new Vector2(0f, 0.5f);
			dayRect.anchorMin = new Vector2(0f, 0f);
			dayRect.anchorMax = new Vector2(0f, 1f);
			dayRect.offsetMin = Vector2.zero;
			dayRect.offsetMax = Vector2.zero;
			h.timelineDay = dayRect;

			Image cursor = SaUi.Panel_("Cursor", track, SaUi.OrbitMarker);
			RectTransform cursorRect = cursor.rectTransform;
			cursorRect.pivot = new Vector2(0.5f, 0.5f);
			cursorRect.anchorMin = new Vector2(0f, 0f);
			cursorRect.anchorMax = new Vector2(0f, 1f);
			cursorRect.sizeDelta = new Vector2(2f, 4f);
			h.timelineCursor = cursorRect;

			// Same height as the track, so switching form moves nothing.
			GameObject barGo = SaUi.Go("Bar", wrap.transform);
			SaUi.Size(barGo, -1f, 6f);
			h.timelineBar = barGo.AddComponent<SaVectorBar>();
			h.timelineBar.Setup(TimelineSegments, 4f);
			h.timelineBar.raycastTarget = false;

			GameObject ticks = SaUi.Go("Ticks", wrap.transform);
			SaUi.Horizontal(ticks, 0, 0);
			h.timelineTickLeft = SaUi.Label(ticks.transform, "-", 9, SaUi.TextDim, TextAnchor.MiddleLeft);
			SaUi.Size(h.timelineTickLeft.gameObject, -1f, 12f, 1f);
			h.timelineTickMid = SaUi.Label(ticks.transform, "-", 9, SaUi.TextDim, TextAnchor.MiddleCenter);
			SaUi.Size(h.timelineTickMid.gameObject, -1f, 12f, 1f);
			h.timelineTickRight = SaUi.Label(ticks.transform, "-", 9, SaUi.TextDim, TextAnchor.MiddleRight);
			SaUi.Size(h.timelineTickRight.gameObject, -1f, 12f, 1f);
		}

		public static void Update(Handle h, SaReadout r, string phaseText, string subText,
			string tickLeft, string tickMid, string tickRight)
		{
			h.surfaceGroup.SetActive(r.Mode == SaMode.Surface);
			h.orbitGroup.SetActive(r.Mode == SaMode.Orbit);
			h.lockGroup.SetActive(r.Mode == SaMode.TidalLock);

			// An open trajectory has no cycle to lay out along the bar, which
			// would only repeat the ring's single colour.
			bool showTimeline = r.Mode != SaMode.Orbit || r.OrbitIsClosed;
			h.timelineRoot.SetActive(showTimeline);
			h.timelineDivider.SetActive(showTimeline);

			// Uppercased here rather than at each of the three call sites.
			h.phaseLabel.text = phaseText.ToUpperInvariant();
			h.subLabel.text = subText;
			h.timelineTickLeft.text = tickLeft;
			h.timelineTickMid.text = tickMid;
			h.timelineTickRight.text = tickRight;

			switch (r.Mode)
			{
				case SaMode.Surface:
					UpdateSurface(h, r);
					break;
				case SaMode.Orbit:
					UpdateOrbit(h, r);
					break;
				case SaMode.TidalLock:
					UpdateTidalLock(h, r);
					break;
			}
		}

		private static void UpdateSurface(Handle h, SaReadout r)
		{
			bool segmented = SaParams.SegmentedDial;
			h.surfaceSegments.gameObject.SetActive(segmented);
			h.surfaceTrack.gameObject.SetActive(!segmented);
			h.surfaceFill.gameObject.SetActive(!segmented);

			// Stellar dive: the vessel is at or in the star itself, with no
			// external light source to cast a day/night arc from. A FULL arc in
			// danger red says "surrounded by the star", where an empty one would
			// read as night, the opposite.
			if (r.BodyIsStar)
			{
				h.surfaceFill.color = SaUi.Danger;
				SetPoints(h.surfaceFill, ArcPoints(SurfaceCenter, SurfaceRadius, 180f, 0f));
				SetArcSegments(h.surfaceSegments, 1.0, SaUi.Danger);
				HideSun(h.surfaceSunHalo, h.surfaceSun);
				// No cursor to place: there is no day cycle to track a position
				// within. The day band itself is harmless left where it is.
				SetTimeline(h, r, 0.25f, 0.75f, null);
				return;
			}
			// Near the pole: not dangerous, unlike the stellar dive above, so an
			// empty arc as at night rather than a coloured full one. DayProgress01
			// comes from the same unstable longitude, leaving no trustworthy
			// position for a cursor either.
			if (r.NearPole)
			{
				h.surfaceFill.color = SaUi.Amber;
				SetPoints(h.surfaceFill, EmptyPoints);
				SetArcSegments(h.surfaceSegments, -1.0, SaUi.Amber);
				HideSun(h.surfaceSunHalo, h.surfaceSun);
				SetTimeline(h, r, 0.25f, 0.75f, null);
				return;
			}
			h.surfaceFill.color = Lit(r);

			double hourAngle = SolarMath.HourAngleDeg(r.DayProgress01);
			bool isDay = Math.Abs(hourAngle) <= 90.0;
			// Zero outside daylight, not just clamped: a clamped value would keep
			// the fill arc full all night and only empty it at the ±180 wrap
			// (midnight) instead of at dusk, where the daylight arc really ends.
			double t = isDay ? Mathf.Clamp01((float)((hourAngle + 90.0) / 180.0)) : 0.0;

			// No points at all when there is no arc to draw: a degenerate
			// 180..180 span is a single repeated point, and the round-join discs
			// would pile up there as a stray dot. Same guard as UpdateOrbit's
			// shadow arc.
			if (!segmented && isDay && t > 0.0)
			{
				SetPoints(h.surfaceFill, ArcPoints(SurfaceCenter, SurfaceRadius, 180f, 180f - (float)t * 180f));
			}
			else
			{
				SetPoints(h.surfaceFill, EmptyPoints);
			}
			SetArcSegments(h.surfaceSegments, isDay ? t : -1.0, Lit(r));
			if (isDay) ShowSun(h.surfaceSunHalo, h.surfaceSun, ArcPoint(SurfaceCenter, SurfaceRadius, 180f - (float)t * 180f), 4.5f, Lit(r));
			else HideSun(h.surfaceSunHalo, h.surfaceSun);

			SetTimeline(h, r, 0.25f, 0.75f, (float)r.DayProgress01);
		}

		/// <summary>Colour of the lit side: the panel's amber, or the local star's
		/// own when the option is on and it has one.</summary>
		private static Color Lit(SaReadout r) => r.HasStarTint ? r.StarTint : SaUi.Amber;

		/// <summary>The same for the bottom bar, darkened as AmberDim is to Amber.</summary>
		private static Color LitDim(SaReadout r)
		{
			if (!r.HasStarTint) return SaUi.AmberDim;
			Color dim = r.StarTint * 0.54f;
			dim.a = 1f;
			return dim;
		}

		/// <summary>Day arc in segments: elapsed ones lit, the rest off. A segment
		/// lights up when the sun is over its centre, so that neither colour shows
		/// on the wrong side of the sun. Negative = nothing lit (night).</summary>
		private static void SetArcSegments(SaVectorSegments arc, double elapsed01, Color lit)
		{
			int n = arc.Count;
			int last = elapsed01 < 0.0 ? -1 : Math.Min(n - 1, (int)(elapsed01 * n + 0.5) - 1);
			for (int i = 0; i < n; i++) arc.SetSegment(i, i <= last ? lit : SaUi.SegmentOff);
		}

		private static void ShowSun(SaVectorDot halo, SaVectorDot sun, Vector2 position, float radius, Color color)
		{
			halo.gameObject.SetActive(true);
			sun.gameObject.SetActive(true);
			halo.SetPosition(position, radius + SunHaloWidth);
			sun.color = color;
			sun.SetPosition(position, radius);
		}

		private static void HideSun(SaVectorDot halo, SaVectorDot sun)
		{
			halo.gameObject.SetActive(false);
			sun.gameObject.SetActive(false);
		}

		private static void UpdateOrbit(Handle h, SaReadout r)
		{
			// Planet disc: a neutral default, or the body's real map colour behind
			// an opt-in setting. No extra attenuation, since that colour is
			// already stored at half the configured icon brightness.
			h.orbitPlanet.color = SaParams.UseBodyMapColorForDial
				? (r.BodyIsSun ? StarDiscColor : r.BodyMapColorRaw)
				: SaUi.OrbitPlanetDefault;

			SetOrbitRing(h.orbitRing, r);

			// Half a period apart by definition, so always opposite on this dial.
			float periapsisDeg = -90f + (float)(r.OrbitClockPeriapsisRad * Rad2Deg);
			SetApsis(h.orbitPeriapsisTick, h.orbitPeriapsisLabel, r.OrbitShowApsides, periapsisDeg);
			SetApsis(h.orbitApoapsisTick, h.orbitApoapsisLabel, r.OrbitShowApsides, periapsisDeg + 180f);

			// Same clock as the ring, unrolled from the start of the eclipse. An
			// open trajectory has no period to unroll, and the bar is hidden.
			if (!r.OrbitIsClosed) return;
			double shadowFrac = r.OrbitClockShadowHalfRad / Math.PI;
			double cursorFrac = Wrap01((r.OrbitClockNowRad + r.OrbitClockShadowHalfRad) / (2.0 * Math.PI));
			SetTimeline(h, r, (float)shadowFrac, 1f, (float)cursorFrac);
		}

		/// <summary>
		/// The orbit ring, for both the dial and the strip: a clock of the orbit,
		/// one turn per period, with mid-eclipse at the bottom. That is what keeps
		/// the shadow band equal to the printed percentage and the pointer steady
		/// on an eccentric orbit. The segments at the shadow's edges take a blend
		/// of the two colours, so the band is not rounded to whole segments.
		/// </summary>
		private static void SetOrbitRing(SaVectorSegments ring, SaReadout r)
		{
			int n = ring.Count;
			if (!r.OrbitIsClosed)
			{
				Color whole = r.PhaseOrbit == SaPhaseOrbit.Eclipse ? SaUi.OrbitShadow : Lit(r);
				for (int i = 0; i < n; i++) ring.SetSegment(i, whole);
				ring.SetPointer(-1);
				return;
			}

			double pitch = 2.0 * Math.PI / n;
			int current = (int)Math.Round(Wrap01(r.OrbitClockNowRad / (2.0 * Math.PI)) * n) % n;
			for (int i = 0; i < n; i++)
			{
				ring.SetSegment(i, i == current
					? SaUi.OrbitMarker
					: Color.Lerp(Lit(r), SaUi.OrbitShadow, ShadowShare(i, n, pitch, r.OrbitClockShadowHalfRad)));
			}
			ring.SetPointer(current);
		}

		/// <summary>How much of one ring segment lies in shadow, 0 to 1. The
		/// bottom one is always full when there is an eclipse at all, however
		/// short: on a high orbit it would otherwise vanish.</summary>
		private static float ShadowShare(int index, int count, double pitch, double shadowHalfRad)
		{
			if (shadowHalfRad <= 0.0) return 0f;
			if (index == 0) return 1f;
			double fromBottom = Math.Min(index, count - index) * pitch;
			double covered = (shadowHalfRad - fromBottom) / pitch + 0.5;
			// The top segment is reached by the band from both sides at once.
			if (2 * index == count) covered *= 2.0;
			return Mathf.Clamp01((float)covered);
		}

		/// <summary>Tick outside the ring, name in the gap between ring and planet disc.</summary>
		private static void SetApsis(SaVectorLine tick, Text label, bool shown, float angleDeg)
		{
			tick.gameObject.SetActive(shown);
			label.gameObject.SetActive(shown);
			if (!shown) return;
			SetPoints(tick, new List<Vector2> { ArcPoint(Vector2.zero, 33.5f, angleDeg), ArcPoint(Vector2.zero, 37.5f, angleDeg) });
			label.rectTransform.anchoredPosition = ArcPoint(Vector2.zero, 21f, angleDeg);
		}

		private static void UpdateTidalLock(Handle h, SaReadout r)
		{
			float elevRad = (float)(r.SunElevationDeg * Mathf.Deg2Rad);
			float y = Mathf.Clamp(-25f + Mathf.Sin(elevRad) * 45f, -30f, 30f);
			h.lockSun.color = Lit(r);
			h.lockSun.SetPosition(new Vector2(0f, y), 5f);

			// Bar position from the same hour angle that drives the phase
			// classification (design doc §5.3): 0 at the subsolar point, 1 at the
			// antisolar one. Which side is east is the terminator row's job.
			float frac = Mathf.Clamp01((float)(Math.Abs(r.TidalLockHourAngleDeg) / 180.0));
			SetTimeline(h, r, 0f, 0.5f, frac);
		}

		/// <summary>Bottom bar: the lit stretch, the dark rest and the current
		/// position, null when there is none to show.</summary>
		private static void SetTimeline(Handle h, SaReadout r, float dayStart01, float dayEnd01, float? cursorOrNone)
		{
			dayStart01 = Mathf.Clamp01(dayStart01);
			dayEnd01 = Mathf.Clamp01(dayEnd01);

			bool segmented = SaParams.SegmentedDial;
			h.timelineBar.gameObject.SetActive(segmented);
			h.timelineTrack.SetActive(!segmented);
			if (segmented)
			{
				SetTimelineBar(h.timelineBar, dayStart01, dayEnd01, cursorOrNone, LitDim(r));
				return;
			}

			h.timelineDayImage.color = LitDim(r);
			h.timelineDay.anchorMin = new Vector2(dayStart01, 0f);
			h.timelineDay.anchorMax = new Vector2(dayEnd01, 1f);
			h.timelineDay.offsetMin = Vector2.zero;
			h.timelineDay.offsetMax = Vector2.zero;

			h.timelineCursor.gameObject.SetActive(cursorOrNone.HasValue);
			if (!cursorOrNone.HasValue) return;
			float cursor01 = Mathf.Clamp01(cursorOrNone.Value);
			h.timelineCursor.anchorMin = new Vector2(cursor01, 0f);
			h.timelineCursor.anchorMax = new Vector2(cursor01, 1f);
			h.timelineCursor.anchoredPosition = Vector2.zero;
		}

		/// <summary>Segments across a light boundary blend the two colours, as on
		/// the orbit ring. A dark stretch at the start always fills one segment,
		/// however short: a brief eclipse would otherwise vanish.</summary>
		private static void SetTimelineBar(SaVectorBar bar, float dayStart01, float dayEnd01, float? cursorOrNone, Color litColor)
		{
			int n = bar.Count;
			int current = cursorOrNone.HasValue ? Mathf.Min(n - 1, (int)(Mathf.Clamp01(cursorOrNone.Value) * n)) : -1;
			for (int i = 0; i < n; i++)
			{
				float lit = Mathf.Clamp01(Mathf.Min(i + 1, dayEnd01 * n) - Mathf.Max(i, dayStart01 * n));
				if (i == 0 && dayStart01 > 0f) lit = 0f;
				bar.SetSegment(i, i == current ? SaUi.OrbitMarker : Color.Lerp(SaUi.OrbitShadowDim, litColor, lit));
			}
			bar.SetPointer(current);
		}

		private static double Wrap01(double f)
		{
			f %= 1.0;
			if (f < 0.0) f += 1.0;
			return f;
		}

		/// <summary>
		/// Explicitly sets all four RectTransform fields to zero-size, centred on
		/// the parent. Go() leaves Unity's implicit anchors at the parent's
		/// bottom-left, and leaving even one field implicit silently breaks the
		/// local-space math these hand-drawn dials rely on.
		/// </summary>
		private static void CenterRect(GameObject go)
		{
			RectTransform rt = (RectTransform)go.transform;
			rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
			rt.pivot = new Vector2(0.5f, 0.5f);
			rt.sizeDelta = Vector2.zero;
			rt.anchoredPosition = Vector2.zero;
		}

		private static SaVectorLine NewLine(Transform parent, Color color, float thickness, bool dashed)
		{
			GameObject go = SaUi.Go("Line", parent);
			RectTransform rt = (RectTransform)go.transform;
			rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
			rt.pivot = new Vector2(0.5f, 0.5f);
			rt.sizeDelta = Vector2.zero;
			SaVectorLine line = go.AddComponent<SaVectorLine>();
			line.color = color;
			line.thickness = thickness;
			line.dashed = dashed;
			line.raycastTarget = false;
			return line;
		}

		private static SaVectorSegments NewRing(Transform parent, int count, float radius, float thickness, float filledShare)
		{
			SaVectorSegments ring = NewSegments(parent);
			ring.SetupRing(count, radius, thickness, filledShare);
			return ring;
		}

		/// <summary>Half circle from sunrise (left) over the top to sunset (right).</summary>
		private static SaVectorSegments NewArc(Transform parent, int count, Vector2 center, float radius, float thickness)
		{
			SaVectorSegments arc = NewSegments(parent);
			arc.SetupArc(count, center, radius, thickness, 180f, 0f);
			return arc;
		}

		private static SaVectorSegments NewSegments(Transform parent)
		{
			GameObject go = SaUi.Go("Segments", parent);
			CenterRect(go);
			SaVectorSegments segments = go.AddComponent<SaVectorSegments>();
			segments.raycastTarget = false;
			return segments;
		}

		private static SaVectorDot NewDot(Transform parent, Color color)
		{
			GameObject go = SaUi.Go("Dot", parent);
			RectTransform rt = (RectTransform)go.transform;
			rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
			rt.pivot = new Vector2(0.5f, 0.5f);
			rt.sizeDelta = Vector2.zero;
			SaVectorDot dot = go.AddComponent<SaVectorDot>();
			dot.color = color;
			dot.raycastTarget = false;
			return dot;
		}

		private static Text NewApsisLabel(Transform parent, string locKey)
		{
			Text label = SaUi.Label(parent, Localizer.Format(locKey), 8, SaUi.TextDim, TextAnchor.MiddleCenter);
			CenterRect(label.gameObject);
			return label;
		}

		private static void SetPoints(SaVectorLine line, List<Vector2> points) => line.SetPoints(points);

		private static Vector2 ArcPoint(Vector2 center, float radius, float angleDeg)
		{
			float rad = angleDeg * Mathf.Deg2Rad;
			return center + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * radius;
		}

		private static List<Vector2> ArcPoints(Vector2 center, float radius, float fromDeg, float toDeg)
		{
			List<Vector2> pts = new List<Vector2>(ArcSegments + 1);
			for (int i = 0; i <= ArcSegments; i++)
			{
				float a = Mathf.Lerp(fromDeg, toDeg, i / (float)ArcSegments);
				pts.Add(ArcPoint(center, radius, a));
			}
			return pts;
		}
	}
}
