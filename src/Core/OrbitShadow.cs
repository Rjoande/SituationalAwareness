using System;

namespace SituationalAwareness.Core
{
	/// <summary>
	/// Shadow crossings of one Keplerian orbit, in TIME rather than in angle: the
	/// body casts a cylindrical shadow away from its star, and the entry and exit
	/// points are found on the real ellipse, the star's inclination to the orbit
	/// plane included. Pure math on world-axis state vectors (r and v relative to
	/// the body): never mix in Orbit.GetOrbitNormal, whose axes are swapped.
	/// </summary>
	internal struct OrbitShadow
	{
		/// <summary>False on a hyperbolic or degenerate trajectory: no period, so
		/// no lit fraction and no clock angles. Phase and countdown still hold.</summary>
		public bool Closed;
		public bool InShadow;
		/// <summary>The orbit crosses the shadow at some point of its period or,
		/// on a hyperbola, now or later: a crossing left behind never returns.</summary>
		public bool HasEclipse;
		/// <summary>Infinite when no crossing lies ahead.</summary>
		public double TimeToTransitionSec;
		/// <summary>Share of the PERIOD spent in light.</summary>
		public double LitFraction01;
		public double Eccentricity;

		// Clock angles: one turn = one period, growing with time, 0 = mid-eclipse
		// (or, with no eclipse, the point closest to the shadow axis).
		public double ClockNowRad;
		public double ClockShadowHalfRad;
		public double ClockPeriapsisRad;

		private const double TwoPi = 2.0 * Math.PI;
		private const double HalfPi = 0.5 * Math.PI;
		private const int ScanSteps = 36;
		private const double ScanStepRad = Math.PI / ScanSteps;

		/// <summary>The orbit as Depth needs it. Angles are in-plane, measured from
		/// the shadow axis projected on the orbit plane.</summary>
		private struct Shape
		{
			public double Ecc;
			public double PeriapsisRad;
			public double SemiLatusInRadii;
			public double AxisInPlaneSq;

			/// <summary>Positive inside the shadow cylinder, for angles within a
			/// quarter turn of the axis (the half of the orbit behind the body).</summary>
			public double Depth(double theta)
			{
				double c = Math.Cos(theta);
				return 1.0 + Ecc * Math.Cos(theta - PeriapsisRad)
					- SemiLatusInRadii * Math.Sqrt(Math.Max(0.0, 1.0 - AxisInPlaneSq * c * c));
			}

			public bool AboveGround(double theta)
			{
				return SemiLatusInRadii >= 1.0 + Ecc * Math.Cos(theta - PeriapsisRad);
			}

			public double MeanAnomaly(double theta)
			{
				double half = 0.5 * (theta - PeriapsisRad);
				if (Ecc > 1.0)
				{
					// Hyperbolic: F from tanh(F/2). Only for angles inside the
					// asymptotes, which every point of the trajectory is.
					double t = Math.Sqrt((Ecc - 1.0) / (Ecc + 1.0)) * Math.Tan(half);
					double f = Math.Log((1.0 + t) / (1.0 - t));
					return Ecc * Math.Sinh(f) - f;
				}
				double e = 2.0 * Math.Atan2(Math.Sqrt(1.0 - Ecc) * Math.Sin(half), Math.Sqrt(1.0 + Ecc) * Math.Cos(half));
				return e - Ecc * Math.Sin(e);
			}
		}

		/// <summary>
		/// antiSun points from the star to the body, any length; zero means the body
		/// IS the star, which shadows nothing. Constant cost and no allocation: it
		/// runs every rendered frame.
		/// </summary>
		public static OrbitShadow Solve(Vector3d r, Vector3d v, double mu, double radius, Vector3d antiSun)
		{
			OrbitShadow s = default;
			s.TimeToTransitionSec = double.PositiveInfinity;
			s.LitFraction01 = 1.0;

			Vector3d h = Vector3d.Cross(r, v);
			double hSq = h.sqrMagnitude;
			double rMag = r.magnitude;
			if (hSq < 1e-12 || rMag < 1.0 || mu <= 0.0) return s;

			Vector3d normal = h / Math.Sqrt(hSq);
			bool aroundStar = antiSun.sqrMagnitude < 1e-12;
			Vector3d axis = aroundStar ? r / rMag : antiSun.normalized;
			Vector3d inPlane = axis - Vector3d.Dot(axis, normal) * normal;
			double axisInPlaneSq = inPlane.sqrMagnitude;
			// Star square on the orbit plane: every direction is as good as another.
			Vector3d e1 = axisInPlaneSq > 1e-12 ? inPlane / Math.Sqrt(axisInPlaneSq) : r / rMag;
			Vector3d e2 = Vector3d.Cross(normal, e1);

			Vector3d ecc = Vector3d.Cross(v, h) / mu - r / rMag;
			Shape o;
			o.Ecc = ecc.magnitude;
			o.PeriapsisRad = Math.Atan2(Vector3d.Dot(ecc, e2), Vector3d.Dot(ecc, e1));
			o.SemiLatusInRadii = hSq / mu / Math.Max(radius, 1.0);
			o.AxisInPlaneSq = axisInPlaneSq;
			s.Eccentricity = o.Ecc;

			double now = Math.Atan2(Vector3d.Dot(r, e2), Vector3d.Dot(r, e1));
			s.InShadow = !aroundStar && Math.Abs(now) < HalfPi && o.Depth(now) > 0.0;

			double invA = 2.0 / rMag - v.sqrMagnitude / mu;
			if (invA < 0.0 && o.Ecc > 1.0)
			{
				if (!aroundStar) SolveHyperbolic(ref s, o, now, Math.Sqrt(-mu * invA * invA * invA));
				return s;
			}
			if (invA <= 0.0 || o.Ecc >= 1.0) return s;
			s.Closed = true;

			double meanNow = o.MeanAnomaly(now);
			if (aroundStar)
			{
				s.ClockNowRad = WrapToPi(meanNow);
				return s;
			}

			double seed = s.InShadow ? now : DeepestPoint(o);
			double middle;
			if (s.InShadow || o.Depth(seed) > 0.0)
			{
				double meanIn = o.MeanAnomaly(Edge(o, seed, -1.0));
				double meanOut = o.MeanAnomaly(Edge(o, seed, 1.0));
				double span = WrapTo2Pi(meanOut - meanIn);
				double meanMotion = Math.Sqrt(mu * invA * invA * invA);

				s.HasEclipse = true;
				s.LitFraction01 = 1.0 - span / TwoPi;
				s.ClockShadowHalfRad = 0.5 * span;
				s.TimeToTransitionSec = WrapTo2Pi((s.InShadow ? meanOut : meanIn) - meanNow) / meanMotion;
				middle = meanIn + 0.5 * span;
			}
			else
			{
				middle = o.MeanAnomaly(seed);
			}
			s.ClockNowRad = WrapToPi(meanNow - middle);
			s.ClockPeriapsisRad = WrapToPi(-middle);
			return s;
		}

		/// <summary>Countdown on a hyperbola: the anomaly only grows, so nothing
		/// wraps and an entry already behind is no event.</summary>
		private static void SolveHyperbolic(ref OrbitShadow s, Shape o, double now, double meanMotion)
		{
			double seed = s.InShadow ? now : DeepestPoint(o);
			if (!s.InShadow && o.Depth(seed) <= 0.0) return;

			double edge = Edge(o, seed, s.InShadow ? 1.0 : -1.0);
			double ahead = o.MeanAnomaly(edge) - o.MeanAnomaly(now);
			if (!s.InShadow && ahead <= 0.0) return;

			s.HasEclipse = true;
			s.TimeToTransitionSec = Math.Max(0.0, ahead) / meanMotion;
		}

		/// <summary>
		/// Best candidate for being in shadow. Below-ground points of a suborbital
		/// arc are skipped, or they would win. The refinement matters on high
		/// orbits, where the shadow is far narrower than a scan step.
		/// </summary>
		private static double DeepestPoint(Shape o)
		{
			double best = 0.0;
			double bestDepth = o.AboveGround(0.0) ? o.Depth(0.0) : double.NegativeInfinity;
			for (int i = 0; i <= ScanSteps; i++)
			{
				double theta = -HalfPi + i * ScanStepRad;
				if (!o.AboveGround(theta)) continue;
				double depth = o.Depth(theta);
				if (depth > bestDepth)
				{
					bestDepth = depth;
					best = theta;
				}
			}
			if (bestDepth > 0.0) return best;

			double lo = Math.Max(-HalfPi, best - ScanStepRad);
			double hi = Math.Min(HalfPi, best + ScanStepRad);
			for (int i = 0; i < 40; i++)
			{
				double a = lo + (hi - lo) / 3.0;
				double b = hi - (hi - lo) / 3.0;
				if (o.Depth(a) < o.Depth(b)) lo = a; else hi = b;
			}
			double refined = 0.5 * (lo + hi);
			return o.Depth(refined) > bestDepth ? refined : best;
		}

		/// <summary>Shadow edge from a point inside it, walking in one direction.</summary>
		private static double Edge(Shape o, double inside, double direction)
		{
			double limit = direction * HalfPi;
			while (true)
			{
				double outside = inside + direction * ScanStepRad;
				bool last = (limit - outside) * direction <= 0.0;
				if (last) outside = limit;
				if (o.Depth(outside) <= 0.0)
				{
					for (int i = 0; i < 45; i++)
					{
						double mid = 0.5 * (inside + outside);
						if (o.Depth(mid) > 0.0) inside = mid; else outside = mid;
					}
					return 0.5 * (inside + outside);
				}
				if (last) return limit;
				inside = outside;
			}
		}

		private static double WrapTo2Pi(double x)
		{
			x %= TwoPi;
			return x < 0.0 ? x + TwoPi : x;
		}

		private static double WrapToPi(double x)
		{
			x = WrapTo2Pi(x);
			return x > Math.PI ? x - TwoPi : x;
		}
	}
}
