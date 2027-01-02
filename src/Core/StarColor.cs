using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace SituationalAwareness.Core
{
	/// <summary>
	/// Panel colour of a star, for the optional tint of the dial and bottom bar.
	///
	/// The light a star casts is no guide: packs leave it white even for a red
	/// dwarf. The star's own disc material is, so the most saturated of rim
	/// colour, emission and light wins, with the lens flare as a last resort. If
	/// all of them are neutral the answer is "no tint" rather than white, white
	/// in a pack mostly meaning "not specified".
	///
	/// A config node overrides the rule, for a star it reads wrongly:
	///
	/// <code>
	/// SA_STAR_COLOR
	/// {
	///     name = Grannus    // CelestialBody.bodyName (internal id)
	///     color = #ff4c00   // used exactly as written
	/// }
	/// </code>
	/// </summary>
	internal static class StarColor
	{
		internal const string NodeName = "SA_STAR_COLOR";

		private const float MinSaturation = 0.10f;
		// Hues this close to the panel's amber stay on it exactly, so an ordinary
		// yellow star changes nothing.
		private const float YellowMinDeg = 35f, YellowMaxDeg = 50f;
		// Between these two the colour counts as cold and stays pale: a full blue
		// would be mistaken for the shadow colour.
		private const float ColdMinDeg = 70f, ColdMaxDeg = 300f;
		private const float ColdMinSaturation = 0.25f, ColdMaxSaturation = 0.45f;

		// null = no tint for that star.
		private static readonly Dictionary<string, Color?> Cache = new Dictionary<string, Color?>();
		private static Dictionary<string, Color> overrides;

		/// <summary>False when the star has no colour of its own to show, or is
		/// yellow enough for the panel's amber to stand for it.</summary>
		internal static bool TryGet(CelestialBody star, out Color tint)
		{
			tint = default;
			if (star == null) return false;
			if (!Cache.TryGetValue(star.bodyName, out Color? cached))
			{
				cached = Resolve(star);
				Cache[star.bodyName] = cached;
			}
			if (!cached.HasValue) return false;
			tint = cached.Value;
			return true;
		}

		private static Color? Resolve(CelestialBody star)
		{
			if (overrides == null) LoadOverrides();
			if (overrides.TryGetValue(star.bodyName, out Color fixedColor))
			{
				Debug.Log("[SA] Star color: " + star.bodyName + " -> #" + ColorUtility.ToHtmlStringRGB(fixedColor) + " (" + NodeName + ")");
				return fixedColor;
			}

			Color? rim = null, emission = null, light = null, flare = null;
			try
			{
				ReadMaterial(star, out rim, out emission);
				ReadKopernicusLight(star, out light, out flare);
			}
			catch (Exception e)
			{
				Debug.LogWarning("[SA] Star color: cannot read " + star.bodyName + ": " + e.Message);
			}
			Color? result = Choose(rim, emission, light, flare);
			Debug.Log("[SA] Star color: " + star.bodyName + " rim " + Describe(rim) + ", emission " + Describe(emission)
				+ ", light " + Describe(light) + ", flare " + Describe(flare) + " -> " + (result.HasValue ? Describe(result) : "amber"));
			return result;
		}

		private static void ReadMaterial(CelestialBody star, out Color? rim, out Color? emission)
		{
			rim = null;
			emission = null;
			// The disc's own renderer only: the coronas are children with theirs.
			Renderer disc = star.scaledBody != null ? star.scaledBody.GetComponent<Renderer>() : null;
			Material material = disc != null ? disc.sharedMaterial : null;
			if (material == null) return;
			if (material.HasProperty("_RimColor")) rim = material.GetColor("_RimColor");
			if (material.HasProperty("_EmitColor0")) emission = material.GetColor("_EmitColor0");
		}

		/// <summary>Found by type name, so that Kopernicus stays optional.</summary>
		private static void ReadKopernicusLight(CelestialBody star, out Color? light, out Color? flare)
		{
			light = null;
			flare = null;
			if (star.scaledBody == null) return;
			foreach (MonoBehaviour component in star.scaledBody.GetComponentsInChildren<MonoBehaviour>(true))
			{
				if (component == null || component.GetType().Name != "LightShifter") continue;
				light = ReadColorField(component, "sunlightColor");
				flare = ReadColorField(component, "sunLensFlareColor");
				return;
			}
		}

		private static Color? ReadColorField(object source, string name)
		{
			FieldInfo field = source.GetType().GetField(name, BindingFlags.Public | BindingFlags.Instance);
			return field != null && field.FieldType == typeof(Color) ? (Color?)field.GetValue(source) : null;
		}

		/// <summary>The rule itself, free of any game object.</summary>
		internal static Color? Choose(Color? rim, Color? emission, Color? light, Color? flare)
		{
			float bestHue = 0f, bestSaturation = 0f;
			Consider(rim, ref bestHue, ref bestSaturation);
			Consider(emission, ref bestHue, ref bestSaturation);
			Consider(light, ref bestHue, ref bestSaturation);
			if (bestSaturation < MinSaturation)
			{
				bestSaturation = 0f;
				Consider(flare, ref bestHue, ref bestSaturation);
			}
			if (bestSaturation < MinSaturation) return null;
			return ToPanelColor(bestHue * 360f, bestSaturation);
		}

		private static void Consider(Color? candidate, ref float bestHue, ref float bestSaturation)
		{
			if (!candidate.HasValue) return;
			// Saturation does not depend on brightness, so a dark colour needs no
			// scaling first; black comes out at zero.
			Color.RGBToHSV(candidate.Value, out float hue, out float saturation, out float _);
			if (saturation <= bestSaturation) return;
			bestHue = hue;
			bestSaturation = saturation;
		}

		/// <summary>Raw star colours are pale, so only the hue is kept.</summary>
		private static Color? ToPanelColor(float hueDeg, float saturation)
		{
			if (hueDeg >= YellowMinDeg && hueDeg <= YellowMaxDeg) return null;
			bool cold = hueDeg > ColdMinDeg && hueDeg < ColdMaxDeg;
			float s = cold ? Mathf.Clamp(saturation, ColdMinSaturation, ColdMaxSaturation) : 1f;
			return Color.HSVToRGB(hueDeg / 360f, s, 1f);
		}

		private static void LoadOverrides()
		{
			overrides = new Dictionary<string, Color>();
			if (GameDatabase.Instance == null) return;
			foreach (ConfigNode node in GameDatabase.Instance.GetConfigNodes(NodeName))
			{
				string body = node.GetValue("name");
				string raw = node.GetValue("color");
				if (string.IsNullOrEmpty(body) || string.IsNullOrEmpty(raw)) continue;
				string hex = raw.Trim();
				if (!hex.StartsWith("#")) hex = "#" + hex;
				if (!ColorUtility.TryParseHtmlString(hex, out Color color))
				{
					Debug.LogWarning("[SA] " + NodeName + " for " + body + " has an unreadable color '" + raw + "' (expected #rrggbb), entry skipped.");
					continue;
				}
				color.a = 1f;
				overrides[body] = color;
			}
		}

		private static string Describe(Color? color)
		{
			return color.HasValue
				? "#" + ColorUtility.ToHtmlStringRGB(color.Value)
				: "none";
		}

		/// <summary>Dropped on scene changes, so a mid-session ModuleManager reload
		/// is picked up.</summary>
		internal static void Reset()
		{
			overrides = null;
			Cache.Clear();
		}
	}
}
