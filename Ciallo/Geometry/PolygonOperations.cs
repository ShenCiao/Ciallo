using System.Collections.Immutable;
using System.Numerics;
using Clipper2Lib;

namespace Ciallo.Geometry;

internal static class PolygonOperations
{
    private const int Precision = 6;

    internal static PolyTreeD Combine(
        IEnumerable<ImmutableArray<Vector2>> operands,
        ClipType operation
    )
    {
        var tree = new PolyTreeD();
        bool first = true;
        foreach (var ring in operands)
        {
            var clip = new ClipperD(Precision);
            clip.AddSubject(Clipper.PolyTreeToPathsD(tree));
            clip.AddClip(new PathD(ring.Select(p => new PointD(p.X, p.Y))));
            tree = new();
            clip.Execute(first ? ClipType.Union : operation, FillRule.EvenOdd, tree);
            first = false;
        }
        return tree;
    }

    internal static IEnumerable<ImmutableArray<Vector2>> Boundaries(PolyTreeD tree) =>
        Clipper.PolyTreeToPathsD(tree).Select(p => Close(Points(p)));

    private static Vector2[] Points(PathD path) =>
        [.. path.Select(p => new Vector2((float)p.x, (float)p.y))];

    private static ImmutableArray<Vector2> Close(IReadOnlyList<Vector2> p) => [.. p, p[0]];

    internal static IEnumerable<ImmutableArray<Vector2>> Regions(PolyPathD parent)
    {
        for (int i = 0; i < parent.Count; i++)
        {
            var outer = parent[i];
            List<IReadOnlyList<Vector2>> contours = [Points(outer.Polygon!)];
            for (int j = 0; j < outer.Count; j++)
                contours.Add(Points(outer[j].Polygon!));
            yield return Close(contours.ConnectHoles());
            for (int j = 0; j < outer.Count; j++)
                foreach (var island in Regions(outer[j]))
                    yield return island;
        }
    }
}
