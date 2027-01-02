using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SituationalAwareness.UI
{
	/// <summary>
	/// Draws a polyline through local-space points as a triangle strip in
	/// OnPopulateMesh: pure UGUI, no external asset. Dials are drawn this way and
	/// never with Unicode glyphs, which a stock font may not render (design doc §6.2).
	/// </summary>
	internal class SaVectorLine : MaskableGraphic
	{
		private readonly List<Vector2> points = new List<Vector2>();
		public float thickness = 3f;
		public bool dashed;
		public float dashLength = 4f;
		public float gapLength = 3f;

		public void SetPoints(IList<Vector2> newPoints)
		{
			points.Clear();
			points.AddRange((IEnumerable<Vector2>)newPoints);
			SetVerticesDirty();
		}

		protected override void OnPopulateMesh(VertexHelper vh)
		{
			vh.Clear();
			if (points.Count < 2) return;

			if (!dashed)
			{
				for (int i = 0; i < points.Count - 1; i++)
				{
					AddSegment(vh, points[i], points[i + 1]);
				}
                // Round joins at interior vertices: each segment is its own quad
                // extruded along its own direction, so on a curved polyline the
                // quads do not share an edge and a wedge gap opens at every
                // vertex, letting whatever is underneath show through as dots. A
                // small disc closes it regardless of turn direction.
                for (int i = 1; i < points.Count - 1; i++)
                {
					AddJoin(vh, points[i]);
				}
				return;
			}

			float carry = 0f;
			for (int i = 0; i < points.Count - 1; i++)
			{
				Vector2 a = points[i];
				Vector2 b = points[i + 1];
				Vector2 seg = b - a;
				float segLen = seg.magnitude;
				if (segLen < 1e-4f) continue;
				Vector2 dir = seg / segLen;
				float pos = -carry;
				bool draw = carry < dashLength;
				while (pos < segLen)
				{
					float next = Mathf.Min(pos + (draw ? dashLength - Mathf.Max(0f, carry) : gapLength), segLen);
					if (draw && next > 0f)
					{
						AddSegment(vh, a + dir * Mathf.Max(pos, 0f), a + dir * next);
					}
					pos = next;
					draw = !draw;
					carry = 0f;
				}
				carry = draw ? 0f : segLen - pos + gapLength;
			}
		}

		private void AddSegment(VertexHelper vh, Vector2 a, Vector2 b)
		{
			Vector2 dir = b - a;
			if (dir.sqrMagnitude < 1e-6f) return;
			dir.Normalize();
			Vector2 normal = new Vector2(-dir.y, dir.x) * (thickness * 0.5f);

			UIVertex v0 = UIVertex.simpleVert; v0.color = color; v0.position = a - normal;
			UIVertex v1 = UIVertex.simpleVert; v1.color = color; v1.position = a + normal;
			UIVertex v2 = UIVertex.simpleVert; v2.color = color; v2.position = b + normal;
			UIVertex v3 = UIVertex.simpleVert; v3.color = color; v3.position = b - normal;

			int idx = vh.currentVertCount;
			vh.AddVert(v0); vh.AddVert(v1); vh.AddVert(v2); vh.AddVert(v3);
			vh.AddTriangle(idx, idx + 1, idx + 2);
			vh.AddTriangle(idx, idx + 2, idx + 3);
		}

		/// <summary>Small filled disc (fan, same pattern as SaVectorDot) covering a segment joint's gap.</summary>
		private void AddJoin(VertexHelper vh, Vector2 center)
		{
			const int JoinSegments = 8;
			float r = thickness * 0.5f;

			int idx = vh.currentVertCount;
			UIVertex mid = UIVertex.simpleVert; mid.color = color; mid.position = center;
			vh.AddVert(mid);
			for (int i = 0; i <= JoinSegments; i++)
			{
				float ang = i * Mathf.PI * 2f / JoinSegments;
				UIVertex v = UIVertex.simpleVert;
				v.color = color;
				v.position = center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * r;
				vh.AddVert(v);
				if (i > 0) vh.AddTriangle(idx, idx + i, idx + i + 1);
			}
		}
	}

	/// <summary>
	/// Row of separate segments, one colour each, with one of them optionally
	/// drawn larger as a pointer. Nothing overlaps, so no colour can show
	/// through another's joints. Subclasses only place the segments.
	/// </summary>
	internal abstract class SaSegmentGraphic : MaskableGraphic
	{
		protected const float DefaultFilledShare = 0.72f;
		protected const float PointerScale = 1.35f;

		private Color32[] colors = new Color32[0];
		private int pointer = -1;

		public int Count => colors.Length;

		protected void SetCount(int count)
		{
			colors = new Color32[count];
			SetVerticesDirty();
		}

		public void SetSegment(int index, Color32 segmentColor)
		{
			Color32 old = colors[index];
			if (old.r == segmentColor.r && old.g == segmentColor.g && old.b == segmentColor.b && old.a == segmentColor.a) return;
			colors[index] = segmentColor;
			SetVerticesDirty();
		}

		/// <summary>Segment drawn larger; -1 for none.</summary>
		public void SetPointer(int index)
		{
			if (pointer == index) return;
			pointer = index;
			SetVerticesDirty();
		}

		protected override void OnPopulateMesh(VertexHelper vh)
		{
			vh.Clear();
			for (int i = 0; i < colors.Length; i++)
			{
				AddSegment(vh, i, i == pointer, colors[i]);
			}
		}

		protected abstract void AddSegment(VertexHelper vh, int index, bool isPointer, Color32 segmentColor);
	}

	/// <summary>Segments along a circle: a closed ring whose segment 0 is centred
	/// at the bottom, running counterclockwise, or an open arc between two angles.</summary>
	internal class SaVectorSegments : SaSegmentGraphic
	{
		private const int StepsPerSegment = 3;

		private Vector2 center;
		private float radius;
		private float thickness;
		private float filledShare = DefaultFilledShare;
		private float firstRad;
		// Signed: negative runs clockwise.
		private float pitchRad;

		/// <summary><paramref name="ringFilledShare"/>: how much of its step a
		/// segment fills, the rest being the gap to the next one.</summary>
		public void SetupRing(int count, float ringRadius, float ringThickness, float ringFilledShare = DefaultFilledShare)
		{
			filledShare = ringFilledShare;
			Setup(count, Vector2.zero, ringRadius, ringThickness, -Mathf.PI * 0.5f, Mathf.PI * 2f / count);
		}

		/// <summary>The arc's ends fall on segment boundaries, not on centres.</summary>
		public void SetupArc(int count, Vector2 arcCenter, float arcRadius, float arcThickness, float fromDeg, float toDeg)
		{
			float pitch = (toDeg - fromDeg) * Mathf.Deg2Rad / count;
			Setup(count, arcCenter, arcRadius, arcThickness, fromDeg * Mathf.Deg2Rad + 0.5f * pitch, pitch);
		}

		private void Setup(int count, Vector2 newCenter, float newRadius, float newThickness, float first, float pitch)
		{
			center = newCenter;
			radius = newRadius;
			thickness = newThickness;
			firstRad = first;
			pitchRad = pitch;
			SetCount(count);
		}

		protected override void AddSegment(VertexHelper vh, int index, bool isPointer, Color32 segmentColor)
		{
			float scale = isPointer ? PointerScale : 1f;
			float middle = firstRad + index * pitchRad;
			float half = 0.5f * Mathf.Abs(pitchRad) * filledShare * scale;
			float inner = radius - 0.5f * thickness * scale;
			float outer = radius + 0.5f * thickness * scale;

			int idx = vh.currentVertCount;
			UIVertex v = UIVertex.simpleVert;
			v.color = segmentColor;
			for (int i = 0; i <= StepsPerSegment; i++)
			{
				float ang = middle - half + 2f * half * i / StepsPerSegment;
				Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
				v.position = center + dir * inner;
				vh.AddVert(v);
				v.position = center + dir * outer;
				vh.AddVert(v);
				if (i == 0) continue;
				int k = idx + 2 * i;
				vh.AddTriangle(k - 2, k - 1, k + 1);
				vh.AddTriangle(k - 2, k + 1, k);
			}
		}
	}

	/// <summary>Segments left to right across the object's own rect, so the bar
	/// follows whatever width the layout gives it.</summary>
	internal class SaVectorBar : SaSegmentGraphic
	{
		// Less than PointerScale: the pointer grows mostly in height, or it would
		// close the gaps beside it.
		private const float PointerWidthScale = 1.15f;

		private float thickness;

		public void Setup(int count, float barThickness)
		{
			thickness = barThickness;
			SetCount(count);
		}

		protected override void AddSegment(VertexHelper vh, int index, bool isPointer, Color32 segmentColor)
		{
			Rect rect = rectTransform.rect;
			float pitch = rect.width / Count;
			float middle = rect.xMin + (index + 0.5f) * pitch;
			float halfW = 0.5f * pitch * DefaultFilledShare * (isPointer ? PointerWidthScale : 1f);
			float halfH = 0.5f * thickness * (isPointer ? PointerScale : 1f);
			float y = rect.center.y;

			int idx = vh.currentVertCount;
			UIVertex v = UIVertex.simpleVert;
			v.color = segmentColor;
			v.position = new Vector2(middle - halfW, y - halfH); vh.AddVert(v);
			v.position = new Vector2(middle - halfW, y + halfH); vh.AddVert(v);
			v.position = new Vector2(middle + halfW, y + halfH); vh.AddVert(v);
			v.position = new Vector2(middle + halfW, y - halfH); vh.AddVert(v);
			vh.AddTriangle(idx, idx + 1, idx + 2);
			vh.AddTriangle(idx, idx + 2, idx + 3);
		}
	}

	/// <summary>Filled circle marker (sun/vessel dot) as a triangle fan, same no-asset approach as SaVectorLine.</summary>
	internal class SaVectorDot : MaskableGraphic
	{
		public Vector2 center;
		public float radius = 4f;
		private const int Segments = 20;

		public void SetPosition(Vector2 newCenter, float newRadius)
		{
			center = newCenter;
			radius = newRadius;
			SetVerticesDirty();
		}

		protected override void OnPopulateMesh(VertexHelper vh)
		{
			vh.Clear();
			if (radius <= 0f) return;

			UIVertex mid = UIVertex.simpleVert; mid.color = color; mid.position = center;
			vh.AddVert(mid);
			for (int i = 0; i <= Segments; i++)
			{
				float ang = i * Mathf.PI * 2f / Segments;
				UIVertex v = UIVertex.simpleVert;
				v.color = color;
				v.position = center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * radius;
				vh.AddVert(v);
				if (i > 0) vh.AddTriangle(0, i, i + 1);
			}
		}
	}
}
