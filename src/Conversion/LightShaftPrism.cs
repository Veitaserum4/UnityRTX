using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityRemix
{
    /// <summary>
    /// A light shaft mesh that is one straight prism or tube: two flat ends of as many corners, a
    /// side edge from each corner of one to the other's. Its ends need not be square to it nor
    /// parallel (a window's shaft starts on the wall and ends on the floor), which a fit to the
    /// mesh's bounds gets wrong: the corner furthest from the floor is not where the light comes in.
    /// Found from the corners alone and checked against every one of them.
    /// </summary>
    internal sealed class LightShaftPrism
    {
        /// <summary>The caps' centres, square to the axis and past the ends' furthest corners.</summary>
        public Vector3 near, far;
        /// <summary>Unit directions across it, and its half extents along them at both caps.</summary>
        public Vector3 u, v;
        public Vector2 nearHalf, farHalf;
        /// <summary>The planes of its ends.</summary>
        public Vector3 nearPoint, nearNormal, farPoint, farNormal;
        public bool round;
        /// <summary>The ends' mean brightness (1 without vertex colours).</summary>
        public float nearBright = 1f, farBright = 1f;
        /// <summary>Nothing tells its ends apart (as bright, about as wide): the upper one is the near one.</summary>
        public bool alike;
        // How far its furthest corner lies from this shape, in parts of its mean half width.
        private float error;

        private const int MaxCorners = 64;
        // How far a corner may lie from the fitted shape, in parts of its half width. A window's shaft
        // that widens unevenly to the floor is no exact taper, but one with its ends where they are
        // is closer than the mesh's bounds.
        private const float Exact = 0.08f, Close = 0.6f;

        /// <summary>The prism these triangles are, or null.</summary>
        public static LightShaftPrism Find(Vector3[] vertices, float[] brightness, IList<int> triangles)
        {
            if (vertices == null || vertices.Length < 6 || triangles == null)
                return null;
            var corners = new List<Vector3>();
            var shade = new List<float>();
            var weld = Weld(vertices, brightness, corners, shade);
            if (weld == null || corners.Count < 6 || (corners.Count & 1) != 0)
                return null;
            float lo = 1f, hi = 0f;
            foreach (float s in shade)
            {
                lo = Mathf.Min(lo, s);
                hi = Mathf.Max(hi, s);
            }
            var first = new List<int>();
            var second = new List<int>();
            bool fades = hi - lo > 0.25f * hi && hi > 0.02f;
            if (fades)
            {
                for (int i = 0; i < corners.Count; i++)
                    (shade[i] >= (lo + hi) * 0.5f ? first : second).Add(i);
            }
            else if (!OpenEnds(weld, triangles, corners.Count, first, second))
                return null;
            if (first.Count != second.Count || first.Count < 4 || first.Count + second.Count != corners.Count)
                return null;
            if (!fades)
            {
                // The narrower end is the near one (a lamp's), unless they are about as wide.
                float a = Spread(corners, first), b = Spread(corners, second);
                if (a > b)
                    (first, second) = (second, first);
            }
            var prism = Fit(corners, first, second);
            if (prism == null || prism.round && prism.error > Exact)
                return null;
            if (!fades && first.Count == 4 && prism.error > Exact)
            {
                // Four-sided, and not a taper between its open ends: a box open along its sides
                // instead. The pair of opposite faces it is nearest to one between.
                int[] a = first.ToArray(), b = second.ToArray();
                for (int k = 0; k < 2; k++)
                {
                    var one = new List<int> { a[k], a[k + 1], b[k + 1], b[k] };
                    var two = new List<int> { a[(k + 3) % 4], a[k + 2], b[k + 2], b[(k + 3) % 4] };
                    if (Spread(corners, one) > Spread(corners, two))
                        (one, two) = (two, one);
                    var other = Fit(corners, one, two);
                    if (other == null || other.error >= prism.error)
                        continue;
                    prism = other;
                    first = one;
                    second = two;
                }
            }
            // As thin as a sheet: as a volume that thin it would hardly glow seen face on.
            if (prism.error > Close || Thin(prism.nearHalf) && Thin(prism.farHalf))
                return null;
            prism.alike = !fades && Spread(corners, second) < 1.3f * Spread(corners, first);
            prism.nearBright = Mean(shade, first);
            prism.farBright = Mean(shade, second);
            return prism;
        }

        private static bool Thin(Vector2 half) => Mathf.Min(half.x, half.y) < 0.1f * Mathf.Max(half.x, half.y);

        /// <summary>The same prism from its other end.</summary>
        public LightShaftPrism Reversed() => new LightShaftPrism
        {
            near = far, far = near, u = u, v = v, nearHalf = farHalf, farHalf = nearHalf,
            nearPoint = farPoint, nearNormal = farNormal, farPoint = nearPoint, farNormal = nearNormal,
            round = round, nearBright = farBright, farBright = nearBright, alike = alike, error = error
        };

        // Each vertex's corner: those in one place (a face each) are one. Null with too many for a prism.
        private static int[] Weld(Vector3[] vertices, float[] brightness, List<Vector3> corners, List<float> shade)
        {
            Vector3 min = vertices[0], max = vertices[0];
            foreach (var p in vertices)
            {
                min = Vector3.Min(min, p);
                max = Vector3.Max(max, p);
            }
            float near = 1e-3f * (max - min).magnitude;
            var weld = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                int at = -1;
                for (int c = 0; c < corners.Count && at < 0; c++)
                    if ((corners[c] - vertices[i]).sqrMagnitude <= near * near)
                        at = c;
                if (at < 0)
                {
                    if (corners.Count == MaxCorners)
                        return null;
                    at = corners.Count;
                    corners.Add(vertices[i]);
                    shade.Add(brightness != null ? brightness[i] : 1f);
                }
                weld[i] = at;
            }
            return weld;
        }

        // The corners of the two ends left open: the loops of edges only one triangle has.
        private static bool OpenEnds(int[] weld, IList<int> triangles, int corners, List<int> first, List<int> second)
        {
            var seen = new HashSet<(int, int, int)>(); // a face drawn from both sides is one
            var edges = new Dictionary<(int, int), int>();
            for (int i = 0; i + 2 < triangles.Count; i += 3)
            {
                int a = weld[triangles[i]], b = weld[triangles[i + 1]], c = weld[triangles[i + 2]];
                if (a > b) (a, b) = (b, a);
                if (b > c) (b, c) = (c, b);
                if (a > b) (a, b) = (b, a);
                if (a == b || b == c || !seen.Add((a, b, c)))
                    continue;
                foreach (var edge in new[] { (a, b), (b, c), (a, c) })
                    edges[edge] = edges.TryGetValue(edge, out int count) ? count + 1 : 1;
            }
            var group = new int[corners];
            for (int i = 0; i < corners; i++)
                group[i] = i;
            int Root(int i)
            {
                while (group[i] != i)
                    i = group[i];
                return i;
            }
            var open = new bool[corners];
            foreach (var edge in edges)
            {
                if (edge.Value != 1)
                    continue;
                open[edge.Key.Item1] = open[edge.Key.Item2] = true;
                group[Root(edge.Key.Item1)] = Root(edge.Key.Item2);
            }
            int one = -1, two = -1;
            for (int i = 0; i < corners; i++)
            {
                if (!open[i])
                    return false;
                int root = Root(i);
                if (one < 0 || root == one)
                {
                    one = root;
                    first.Add(i);
                }
                else if (two < 0 || root == two)
                {
                    two = root;
                    second.Add(i);
                }
                else
                    return false;
            }
            return two >= 0;
        }

        private static Vector3 Centre(List<Vector3> corners, List<int> end)
        {
            var sum = Vector3.zero;
            foreach (int i in end)
                sum += corners[i];
            return sum / end.Count;
        }

        private static float Mean(List<float> shade, List<int> end)
        {
            float sum = 0;
            foreach (int i in end)
                sum += shade[i];
            return sum / end.Count;
        }

        private static float Spread(List<Vector3> corners, List<int> end)
        {
            var centre = Centre(corners, end);
            float sum = 0;
            foreach (int i in end)
                sum += (corners[i] - centre).magnitude;
            return sum / end.Count;
        }

        // The plane an end lies in, and its corners in order around it (about `along`). False when
        // it is not flat, or flat as a line.
        private static bool End(List<Vector3> corners, List<int> end, Vector3 along, out Vector3 centre, out Vector3 normal)
        {
            centre = Centre(corners, end);
            normal = Vector3.zero;
            float size = 0;
            foreach (int i in end)
            {
                var a = corners[i] - centre;
                size = Mathf.Max(size, a.magnitude);
                foreach (int j in end)
                {
                    var cross = Vector3.Cross(a, corners[j] - centre);
                    if (cross.sqrMagnitude > normal.sqrMagnitude)
                        normal = cross;
                }
            }
            if (normal.magnitude <= 1e-3f * size * size)
                return false;
            normal = normal.normalized;
            foreach (int i in end)
                if (Mathf.Abs(Vector3.Dot(corners[i] - centre, normal)) > 0.03f * size)
                    return false;
            if (Mathf.Abs(Vector3.Dot(normal, along)) < 0.1f)
                return false; // (nearly) along the shaft: not an end of it
            var x = Vector3.Cross(along, Mathf.Abs(along.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            var y = Vector3.Cross(along, x);
            var middle = centre;
            float Angle(int i) => Mathf.Atan2(Vector3.Dot(corners[i] - middle, y), Vector3.Dot(corners[i] - middle, x));
            end.Sort((a, b) => Angle(a).CompareTo(Angle(b)));
            return true;
        }

        // The prism between two ends, whose corners are put in order: each side edge joins the two
        // at one place in the lists.
        private static LightShaftPrism Fit(List<Vector3> corners, List<int> nearEnd, List<int> farEnd)
        {
            int n = nearEnd.Count;
            var along = Centre(corners, farEnd) - Centre(corners, nearEnd);
            if (along.magnitude <= 1e-4f)
                return null;
            along = along.normalized;
            if (!End(corners, nearEnd, along, out var nearPoint, out var nearNormal) ||
                !End(corners, farEnd, along, out var farPoint, out var farNormal))
                return null;
            // Each corner's side edge goes to the far corner the same way round: of the n ways to
            // pair them, the one that twists the sides least.
            int turn = 0;
            float least = float.MaxValue;
            for (int k = 0; k < n; k++)
            {
                float twist = 0;
                for (int i = 0; i < n; i++)
                {
                    var side = corners[farEnd[(i + k) % n]] - corners[nearEnd[i]];
                    twist += (side - Vector3.Dot(side, along) * along).sqrMagnitude;
                }
                if (twist < least)
                {
                    least = twist;
                    turn = k;
                }
            }
            var paired = new int[n];
            for (int i = 0; i < n; i++)
                paired[i] = farEnd[(i + turn) % n];
            for (int i = 0; i < n; i++)
                farEnd[i] = paired[i];
            // The axis: what the sides go along on average, which for two slanting toward each
            // other is the line halfway between them, whatever angles the ends are cut at.
            var axis = Vector3.zero;
            var from = new Vector3[n];
            var side_ = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                from[i] = corners[nearEnd[i]];
                side_[i] = (corners[farEnd[i]] - from[i]).normalized;
                axis += side_[i];
            }
            axis = axis.normalized;
            float start = float.MaxValue, end = float.MinValue, nearest = float.MinValue, furthest = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                if (Vector3.Dot(side_[i], axis) < 0.2f)
                    return null;
                float a = Vector3.Dot(from[i], axis), b = Vector3.Dot(corners[farEnd[i]], axis);
                start = Mathf.Min(start, a);
                nearest = Mathf.Max(nearest, a);
                end = Mathf.Max(end, b);
                furthest = Mathf.Min(furthest, b);
            }
            // Where the side edges (carried on) cross the plane square to the axis at `at`.
            Vector3[] Section(float at)
            {
                var section = new Vector3[n];
                for (int i = 0; i < n; i++)
                    section[i] = from[i] + side_[i] * ((at - Vector3.Dot(from[i], axis)) / Vector3.Dot(side_[i], axis));
                return section;
            }
            Vector3 Middle(Vector3[] section)
            {
                var sum = Vector3.zero;
                foreach (var p in section)
                    sum += p;
                return sum / n;
            }
            // Its shape is taken between the ends, where the sides are whole, and carried on to the caps.
            float at0 = (start + nearest) * 0.5f, at1 = (end + furthest) * 0.5f;
            if (at1 - at0 <= 1e-4f)
                return null;
            var section0 = Section(at0);
            var section1 = Section(at1);
            Vector3 middle0 = Middle(section0), middle1 = Middle(section1);
            var wide = (section1[0] - middle1).sqrMagnitude > (section0[0] - middle0).sqrMagnitude ? section1 : section0;
            // Across: the way two opposite sides of the section go (a box's), or any for a round one.
            var u = n == 4 ? (wide[1] - wide[0]).normalized - (wide[3] - wide[2]).normalized : wide[1] - wide[0];
            u -= Vector3.Dot(u, axis) * axis;
            if (u.magnitude <= 1e-5f)
                return null;
            u = u.normalized;
            var v = Vector3.Cross(axis, u);
            bool round = n >= 6;
            Vector2 Half(Vector3[] section, Vector3 middle)
            {
                float x = 0, y = 0;
                foreach (var p in section)
                {
                    float a = Vector3.Dot(p - middle, u), b = Vector3.Dot(p - middle, v);
                    x += round ? a * a : Mathf.Abs(a);
                    y += round ? b * b : Mathf.Abs(b);
                }
                // Corners around an ellipse: their mean square out along an axis is half its own.
                return round ? new Vector2(Mathf.Sqrt(2 * x / n), Mathf.Sqrt(2 * y / n)) : new Vector2(x / n, y / n);
            }
            Vector2 half0 = Half(section0, middle0), half1 = Half(section1, middle1);
            if (Mathf.Min(half0.x, half0.y) <= 1e-5f && Mathf.Min(half1.x, half1.y) <= 1e-5f)
                return null;
            // How far each corner lies from where the fitted shape has one.
            float error = 0, width = Mathf.Max(half0.x + half0.y, half1.x + half1.y) * 0.5f;
            for (int i = 0; i < 2 * n; i++)
            {
                var d = (i < n ? from[i] : corners[farEnd[i - n]]) - middle0;
                float z = Vector3.Dot(d, axis) / (at1 - at0);
                var half = half0 + (half1 - half0) * z;
                d -= axis * Vector3.Dot(d, axis);
                float x = Mathf.Abs(Vector3.Dot(d, u)), y = Mathf.Abs(Vector3.Dot(d, v));
                if (!round)
                    error = Mathf.Max(error, Mathf.Max(Mathf.Abs(x - half.x), Mathf.Abs(y - half.y)) / width);
                else if (half.x <= 0 || half.y <= 0)
                    return null;
                else
                    error = Mathf.Max(error, Mathf.Abs(new Vector2(x / half.x, y / half.y).magnitude - 1f) * Mathf.Min(half.x, half.y) / width);
            }
            // The caps past the ends' furthest corners, the taper carried on to them but not past
            // the point the sides meet at.
            Vector2 Carried(float at) =>
                Vector2.Max(half0 + (half1 - half0) * ((at - at0) / (at1 - at0)), 0.01f * Vector2.Max(half0, half1));
            return new LightShaftPrism
            {
                near = middle0 + axis * (start - at0), far = middle0 + axis * (end - at0), u = u, v = v,
                nearHalf = Carried(start), farHalf = Carried(end),
                nearPoint = nearPoint, nearNormal = nearNormal, farPoint = farPoint, farNormal = farNormal, round = round, error = error
            };
        }
    }
}
