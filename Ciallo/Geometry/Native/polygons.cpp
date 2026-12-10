#include "polygons.h"
#include <CGAL/Polygon_repair/repair.h>
#include <CGAL/Delaunay_mesh_face_base_2.h>
#include <CGAL/mark_domain_in_triangulation.h>
#include <map>
#include <memory>

struct CialloMesh {
    std::vector<CialloPoint> vertices;
    std::vector<int32_t> indices;
};

struct CialloContours {
    std::vector<CialloPoint> points;
    std::vector<int32_t> ring_sizes, polygon_sizes;
};
namespace ciallo {
static CGAL::Multipolygon_with_holes_2<Kernel> repair(Rings rings) {
    CGAL::Multipolygon_with_holes_2<Kernel> input;
    for (auto &ring : rings) if (ring.size() >= 3) input.add_polygon(std::move(ring));
    if (input.number_of_polygons_with_holes() == 0) return {};
    return CGAL::Polygon_repair::repair(input, CGAL::Polygon_repair::Even_odd_rule{});
}
CialloContours *contours(Rings rings) {
    auto out = std::make_unique<CialloContours>();
    auto repaired = repair(std::move(rings));
    auto add = [&](const Polygon &p) {
        out->ring_sizes.push_back(static_cast<int32_t>(p.size()));
        for (auto &v : p) out->points.push_back(pack(v));
    };
    for (const auto &poly : repaired.polygons_with_holes()) {
        out->polygon_sizes.push_back(static_cast<int32_t>(1 + poly.number_of_holes()));
        add(poly.outer_boundary());
        for (const auto &h : poly.holes()) add(h);
    }
    return out.release();
}
CialloMesh *triangulate(Rings rings) {
    auto result = std::make_unique<CialloMesh>();
    auto repaired = repair(std::move(rings));
    using Tds = CGAL::Triangulation_data_structure_2<CGAL::Triangulation_vertex_base_2<Kernel>, CGAL::Delaunay_mesh_face_base_2<Kernel>>;
    using Cdt = CGAL::Constrained_Delaunay_triangulation_2<Kernel, Tds, CGAL::Exact_intersections_tag>;
    Cdt cdt;
    auto constrain = [&](const Polygon &ring) { cdt.insert_constraint(ring.begin(), ring.end(), true); };
    for (const auto &poly : repaired.polygons_with_holes()) {
        constrain(poly.outer_boundary());
        for (const auto &hole : poly.holes()) constrain(hole);
    }
    if (cdt.dimension() < 2) return result.release();
    CGAL::mark_domain_in_triangulation(cdt);
    std::map<Cdt::Vertex_handle, int32_t> ids;
    for (auto face : cdt.finite_face_handles()) {
        if (!face->is_in_domain()) continue;
        for (int i = 0; i < 3; ++i) {
            auto v = face->vertex(i);
            auto [it, inserted] = ids.try_emplace(v, static_cast<int32_t>(ids.size()));
            if (inserted) result->vertices.push_back(pack(v->point()));
            result->indices.push_back(it->second);
        }
    }
    return result.release();
}
}

CialloMesh *ciallo_polygon_fill(const CialloPoint *points, int32_t count) {
    ciallo::Rings rings(1);
    auto &r = rings.front().container();
    for (int i = 0; i < count; ++i) {
        ciallo::Point p(points[i].x, points[i].y);
        if (r.empty() || r.back() != p) r.push_back(p);
    }
    if (r.size() > 1 && r.front() == r.back()) r.pop_back();
    return ciallo::triangulate(std::move(rings));
}
void ciallo_mesh_read(const CialloMesh *m, CialloTriangles *out) {
    *out = {m->vertices.data(), m->indices.data(), static_cast<int32_t>(m->vertices.size()), static_cast<int32_t>(m->indices.size())};
}
void ciallo_mesh_free(CialloMesh *m) { delete m; }

void ciallo_contours_read(const CialloContours *c, CialloContourView *out) {
    *out = {c->points.data(), c->ring_sizes.data(), c->polygon_sizes.data(), static_cast<int32_t>(c->polygon_sizes.size())};
}
void ciallo_contours_free(CialloContours *c) { delete c; }
