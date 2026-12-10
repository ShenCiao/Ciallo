using System.Numerics;

namespace Ciallo.Geometry;

internal static class PickIntersections
{
    internal static bool Disk(Bounds2D box, Vector2 center, float radius)
    {
        var closest = Vector2.Clamp(center, box.Min, box.Max);
        double x = (double)center.X - closest.X, y = (double)center.Y - closest.Y;
        return x * x + y * y <= (double)radius * radius;
    }

    // The swept disk is the convex hull of the two endpoint disks. Minimize
    // |p - (a + t d)|² - (ra + t dr)² over [0,1], not distance to the unweighted centerline.
    internal static bool SweptDisk(Vector2 p, Vector2 a, Vector2 b, float ra, float rb)
    {
        double x = (double)p.X - a.X, y = (double)p.Y - a.Y;
        if (x * x + y * y <= (double)ra * ra) return true;
        double bx = (double)p.X - b.X, by = (double)p.Y - b.Y;
        if (bx * bx + by * by <= (double)rb * rb) return true;
        double dx = (double)b.X - a.X, dy = (double)b.Y - a.Y, dr = (double)rb - ra;
        double k = dx * dx + dy * dy - dr * dr, n = x * dx + y * dy + ra * dr;
        if (n <= 0 || n >= k) return false; // Includes coincident centers and one disk containing the other.
        // Interior minimum at t=n/k. The cross-product form avoids subtracting squared lengths
        // along the segment, including for a very thin or zero-radius line.
        double cross = dx * y - dy * x, u = ra * dx + dr * x, v = ra * dy + dr * y;
        return cross * cross <= u * u + v * v;
    }

    internal static bool SweptDisk(Bounds2D box, Vector2 a, Vector2 b, float ra, float rb)
    {
        var va = new Vector2(ra); var vb = new Vector2(rb);
        if (!new Bounds2D(Vector2.Min(a - va, b - vb), Vector2.Max(a + va, b + vb)).Intersects(box)) return false;
        if (Disk(box, a, ra) || Disk(box, b, rb) || Segment(box, a, b)) return true;
        // While the closest feature of the box is a side, distance to it minus the
        // interpolated radius is linear in t. A hit must also occur at an interval end:
        // an endpoint disk, a center entering the box, or a transition to a corner.
        return SweptDisk(box.Min, a, b, ra, rb) || SweptDisk(box.Max, a, b, ra, rb)
            || SweptDisk(new Vector2(box.Min.X, box.Max.Y), a, b, ra, rb)
            || SweptDisk(new Vector2(box.Max.X, box.Min.Y), a, b, ra, rb);
    }

    private static bool Segment(Bounds2D box, Vector2 a, Vector2 b) =>
        new Bounds2D(Vector2.Min(a, b), Vector2.Max(a, b)).Intersects(box)
        && OnLeft(box, a, b) && OnLeft(box, b, a);

    // Does any point of the box lie in the closed left half-plane of the directed edge?
    private static bool OnLeft(Bounds2D box, Vector2 a, Vector2 b)
    {
        var support = new Vector2(b.Y >= a.Y ? box.Min.X : box.Max.X, b.X >= a.X ? box.Max.Y : box.Min.Y);
        return Turn(a, b, support) >= 0;
    }

    internal static double Turn(Vector2 a, Vector2 b, Vector2 p) =>
        ((double)b.X - a.X) * ((double)p.Y - a.Y) - ((double)b.Y - a.Y) * ((double)p.X - a.X);

    internal static bool Triangle(Bounds2D box, Vector2 a, Vector2 b, Vector2 c)
    {
        // Separating axes: the two box axes and the three triangle edge normals.
        if (!new Bounds2D(Vector2.Min(a, Vector2.Min(b, c)), Vector2.Max(a, Vector2.Max(b, c))).Intersects(box)) return false;
        double winding = Turn(a, b, c);
        if (winding < 0) (b, c) = (c, b);
        return winding != 0 && OnLeft(box, a, b) && OnLeft(box, b, c) && OnLeft(box, c, a);
    }
}
