namespace SituationalAwareness.Core
{
	// Binary on purpose: a terminator phase is a SURFACE concept (crossing a line
	// on the ground), and in orbit there is only sunlit or in-shadow. The ring
	// dial still draws the shadow band, just not as a third named phase.
	public enum SaPhaseOrbit { Sunlit, Eclipse }

	/// <summary>
	/// Orbital illumination (design doc §5.1): feeds a vessel's live state to
	/// <see cref="OrbitShadow"/>, the single source of phase, countdown, lit
	/// fraction and dial angles, so they can never disagree.
	/// </summary>
	internal static class OrbitIllumination
	{
		/// <summary>Terminator band half-width for the "TERMINATOR" phase (design doc §5.1), degrees.</summary>
		public const double TerminatorBandDeg = 2.0;

		/// <summary>Below this the apsides wander with every tiny nudge and mean
		/// nothing: the dial leaves their ticks out.</summary>
		public const double MinEccentricityForApsides = 0.01;

		public static OrbitShadow Solve(Vessel v, CelestialBody body, CelestialBody star)
		{
			Vector3d antiSun = star == null || body == star ? Vector3d.zero : body.position - star.position;
			return OrbitShadow.Solve(v.GetWorldPos3D() - body.position, v.obt_velocity,
				body.gravParameter, body.Radius, antiSun);
		}
	}
}
