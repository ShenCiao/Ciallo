using System.Numerics;
using Ciallo.Geometry;

namespace Ciallo.Rendering;

// One opaque core triangle per mesh face and one four-corner strip per boundary edge.
// Each join stores a screen-space miter in XY and a document-space inset limit in Z.
internal sealed class FillContourMesh
{
    internal readonly record struct Patch(Vector2 A, Vector2 B, Vector2 C, Vector3 JoinA, Vector3 JoinB, Vector3 JoinC, uint Flags);
    internal readonly Patch[] Patches;
    internal readonly PaintBounds Bounds;

    public FillContourMesh(PolygonMesh mesh, Matrix3x2 transform)
    {
        var points = mesh.Vertices.Select(p => Vector2.Transform(p, transform)).ToArray();
        var indices = mesh.Indices.ToArray();
        var faces = new List<int>();
        var boundary = new Dictionary<(int, int), int>();
        // Unite corners through shared edges, not just by vertex index: two filled regions
        // meeting at the tip of a self-intersection must have independent fringe joins.
        var parent = new int[indices.Length];
        for (int i = 0; i < parent.Length; i++) parent[i] = i;
        static int Next(int i) => i % 3 == 2 ? i - 2 : i + 1;
        int Fan(int i)
        {
            while (parent[i] != i) i = parent[i] = parent[parent[i]];
            return i;
        }
        var bounds = PaintBounds.Empty;
        for (int i = 0; i < indices.Length; i += 3)
        {
            var a = points[indices[i]]; var b = points[indices[i+1]]; var c = points[indices[i+2]];
            var turn = PickIntersections.Turn(a,b,c);
            if (turn == 0) continue; // A collapsed face has no fill or perimeter.
            if (turn < 0) (indices[i+1], indices[i+2]) = (indices[i+2], indices[i+1]);
            faces.Add(i);
            bounds = bounds.Include(a).Include(b).Include(c);
            for (int j = i; j < i+3; j++)
            {
                int k = Next(j), u = indices[j], v = indices[k];
                if (boundary.Remove((v,u), out int other))
                {
                    parent[Fan(j)] = Fan(Next(other));
                    parent[Fan(k)] = Fan(other);
                }
                else boundary.Add((u,v), j);
            }
        }
        Bounds = bounds;
        var normals = new Vector2[indices.Length];
        foreach (int j in boundary.Values)
        {
            int k = Next(j);
            var e = Vector2.Normalize(points[indices[k]] - points[indices[j]]);
            var normal = new Vector2(e.Y, -e.X);
            normals[Fan(j)] += normal; normals[Fan(k)] += normal;
        }
        for (int i = 0; i < normals.Length; i++)
        {
            var n = normals[i];
            float len = n.Length();
            // Straight edges shift 1.5 px on each side; cap the corner miter at 2 px.
            if (len > 0) normals[i] *= Math.Min(3f / (len*len), 2f / len);
        }
        // Cap the inset before a core triangle can turn inside out. Using projected
        // area loss (rather than shortest edge or altitude) allows displacement along
        // a sliver without unnecessarily narrowing an otherwise straight fringe.
        var limits = new float[indices.Length]; Array.Fill(limits, float.MaxValue);
        static double Cross(Vector2 a, Vector2 b) => (double)a.X*b.Y - (double)a.Y*b.X;
        static double Loss(Vector2 a, Vector2 b) => Math.Max(0, -Cross(a,b));
        foreach (int i in faces)
        {
            var a = points[indices[i]]; var b = points[indices[i+1]]; var c = points[indices[i+2]];
            int u = Fan(i), v = Fan(i+1), w = Fan(i+2);
            var da = -normals[u]; var db = -normals[v]; var dc = -normals[w];
            // For independent insets up to t, the signed double area can lose at
            // most linear*t + quadratic*t*t. Leave a small positive core at collapse.
            double linear = Loss(da,b-c) + Loss(db,c-a) + Loss(dc,a-b);
            double quadratic = Loss(da,db) + Loss(db,dc) + Loss(dc,da);
            if (linear == 0 && quadratic == 0) continue;
            double budget = .99 * PickIntersections.Turn(a,b,c);
            float tMax = (float)(2*budget / (linear + Math.Sqrt(linear*linear + 4*quadratic*budget)));
            limits[u] = Math.Min(limits[u],tMax); limits[v] = Math.Min(limits[v],tMax); limits[w] = Math.Min(limits[w],tMax);
        }
        Vector2 Point(int i) => points[indices[i]];
        Vector3 Join(int i)
        {
            int fan = Fan(i);
            return new(normals[fan], limits[fan]);
        }
        Patches = new Patch[faces.Count+boundary.Count]; int t = 0;
        foreach (int i in faces)
            Patches[t++] = new(Point(i),Point(i+1),Point(i+2),Join(i),Join(i+1),Join(i+2),0);
        foreach (int j in boundary.Values)
        {
            int k = Next(j);
            Patches[t++] = new(Point(j),Point(k),Point(k),Join(j),Join(k),default,FillPatch.Fringe);
        }
    }
}
