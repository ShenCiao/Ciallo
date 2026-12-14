#include "polygons.h"
#include <CGAL/Constrained_Delaunay_triangulation_2.h>
#include <CGAL/Constrained_triangulation_plus_2.h>
#include <CGAL/Delaunay_mesh_face_base_2.h>
#include <CGAL/Triangulation_face_base_with_info_2.h>
#include <CGAL/Triangulation_vertex_base_with_info_2.h>
#include <CGAL/mark_domain_in_triangulation.h>
#include <memory>

struct CialloMesh {
    std::vector<CialloPoint> vertices;
    std::vector<int32_t> indices;
};

namespace {
using namespace ciallo;
struct Vertex { int32_t index = -1; };
struct Visit { bool seen = false; };
using Vb = CGAL::Triangulation_vertex_base_with_info_2<Vertex, Kernel>;
using Fb = CGAL::Triangulation_face_base_with_info_2<Visit, Kernel, CGAL::Delaunay_mesh_face_base_2<Kernel>>;
using Tds = CGAL::Triangulation_data_structure_2<Vb, Fb>;
using Cdt = CGAL::Constrained_Delaunay_triangulation_2<Kernel, Tds, CGAL::Exact_intersections_tag>;
using RingCdt = CGAL::Constrained_triangulation_plus_2<Cdt>;

// A split edge can belong to multiple segments of the input walk. Crossing a
// retraced bridge, even one split by other segments, must not toggle coverage.
void mark_ring(RingCdt &cdt) {
    std::vector<Cdt::Face_handle> pending{cdt.infinite_face()};
    pending.back()->info().seen = true;
    while (!pending.empty()) {
        auto f = pending.back();
        pending.pop_back();
        for (int i = 0; i < 3; ++i) {
            auto next = f->neighbor(i);
            if (next->info().seen) continue;
            bool toggle = f->is_constrained(i) &&
                cdt.number_of_enclosing_constraints(f->vertex(cdt.cw(i)), f->vertex(cdt.ccw(i))) % 2 != 0;
            next->set_in_domain(f->is_in_domain() != toggle);
            next->info().seen = true;
            pending.push_back(next);
        }
    }
}

CialloMesh *filled_mesh(Cdt &cdt) {
    auto mesh = std::make_unique<CialloMesh>();
    // Shared indices let both antialiasing and picking cancel interior edges.
    auto index = [&](Cdt::Vertex_handle v) {
        auto &id = v->info().index;
        if (id == -1) {
            id = static_cast<int32_t>(mesh->vertices.size());
            mesh->vertices.push_back(pack(v->point()));
        }
        return id;
    };
    for (auto face : cdt.finite_face_handles()) {
        if (!face->is_in_domain()) continue;
        int32_t a = index(face->vertex(0)), b = index(face->vertex(1)), c = index(face->vertex(2));
        // Exact faces are CCW; keep only faces that survive conversion to float.
        auto p = mesh->vertices[a], q = mesh->vertices[b], r = mesh->vertices[c];
        if ((double(q.x) - p.x) * (double(r.y) - p.y) <= (double(q.y) - p.y) * (double(r.x) - p.x)) continue;
        mesh->indices.insert(mesh->indices.end(), {a, b, c});
    }
    return mesh.release();
}
}

CialloMesh *ciallo::triangulate_face(const std::vector<BoundaryEdge> &edges) {
    Cdt cdt;
    cdt.insert_constraints(edges.begin(), edges.end());
    if (cdt.dimension() < 2) return new CialloMesh;
    CGAL::mark_domain_in_triangulation(cdt);
    return filled_mesh(cdt);
}

CialloMesh *ciallo_polygon_fill(const CialloPoint *points, int32_t count) {
    std::vector<ciallo::Point> vertices;
    std::vector<std::pair<int32_t, int32_t>> edges;
    vertices.reserve(count);
    edges.reserve(count);
    for (int32_t i = 0; i < count; ++i) {
        vertices.emplace_back(points[i].x, points[i].y);
        edges.emplace_back(i == 0 ? count - 1 : i - 1, i);
    }
    RingCdt cdt;
    cdt.insert_constraints(vertices.begin(), vertices.end(), edges.begin(), edges.end());
    if (cdt.dimension() < 2) return new CialloMesh;
    mark_ring(cdt);
    return filled_mesh(cdt);
}

void ciallo_mesh_read(const CialloMesh *m, CialloTriangles *out) {
    *out = {m->vertices.data(), m->indices.data(), static_cast<int32_t>(m->vertices.size()), static_cast<int32_t>(m->indices.size())};
}
void ciallo_mesh_free(CialloMesh *m) { delete m; }
