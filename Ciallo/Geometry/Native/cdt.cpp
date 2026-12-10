#include "ciallo_geometry.h"
#include <CGAL/Constrained_Delaunay_triangulation_2.h>
#include <CGAL/Constrained_triangulation_plus_2.h>
#include <CGAL/Exact_predicates_exact_constructions_kernel.h>
#include <CGAL/Triangulation_face_base_with_info_2.h>
#include <CGAL/Triangulation_vertex_base_with_info_2.h>
#include <algorithm>
#include <memory>
#include <vector>

namespace {
using Kernel = CGAL::Exact_predicates_exact_constructions_kernel;
struct Vertex { int32_t id{}; bool frame{}, constrained{}; };
using Vb = CGAL::Triangulation_vertex_base_with_info_2<Vertex, Kernel>;
using Fb = CGAL::Triangulation_face_base_with_info_2<int32_t, Kernel, CGAL::Constrained_triangulation_face_base_2<Kernel>>;
using Tds = CGAL::Triangulation_data_structure_2<Vb, Fb>;
using Cdt = CGAL::Constrained_triangulation_plus_2<CGAL::Constrained_Delaunay_triangulation_2<Kernel, Tds, CGAL::Exact_intersections_tag>>;
}

struct CialloCdt {
    Cdt cdt;
    std::vector<double> xy;
    std::vector<int32_t> triangles, opposites;
    std::vector<uint8_t> constrained, frame;

    void index() {
        for (auto v = cdt.finite_vertices_begin(); v != cdt.finite_vertices_end(); ++v) {
            v->info().id = static_cast<int32_t>(frame.size());
            xy.push_back(CGAL::to_double(v->point().x()));
            xy.push_back(CGAL::to_double(v->point().y()));
            frame.push_back(v->info().frame);
        }
        if (cdt.dimension() < 2) return;
        int32_t count = 0;
        for (auto f = cdt.finite_faces_begin(); f != cdt.finite_faces_end(); ++f) f->info() = count++;
        for (auto f = cdt.finite_faces_begin(); f != cdt.finite_faces_end(); ++f) {
            for (int i = 0; i < 3; ++i) {
                // Our halfedge starts at vertex i. CGAL numbers an edge by its opposite vertex.
                int edge = (i + 2) % 3;
                auto n = f->neighbor(edge);
                triangles.push_back(f->vertex(i)->info().id);
                opposites.push_back(cdt.is_infinite(n) ? -1 : 3 * n->info() + (n->index(f) + 1) % 3);
                constrained.push_back(f->is_constrained(edge));
                if (constrained.back()) {
                    f->vertex(i)->info().constrained = true;
                    f->vertex((i + 1) % 3)->info().constrained = true;
                }
            }
        }
    }
};

CialloCdt *ciallo_cdt_build(const CialloPoint *points, int32_t point_count, const CialloConstraint *edges,
    int32_t edge_count, const int32_t *frame, int32_t frame_count) {
    auto mesh = std::make_unique<CialloCdt>();
    std::vector<Kernel::Point_2> vertices;
    std::vector<std::pair<int, int>> segments;
    vertices.reserve(point_count);
    for (int i = 0; i < point_count; ++i) vertices.emplace_back(points[i].x, points[i].y);
    segments.reserve(edge_count);
    for (int i = 0; i < edge_count; ++i) segments.emplace_back(edges[i].from, edges[i].to);
    mesh->cdt.insert_constraints(vertices.begin(), vertices.end(), segments.begin(), segments.end());
    for (int i = 0; i < frame_count; ++i) mesh->cdt.insert(vertices[frame[i]])->info().frame = true;
    mesh->index();
    return mesh.release();
}
void ciallo_cdt_free(CialloCdt *mesh) { delete mesh; }
void ciallo_cdt_graph(const CialloCdt *m, CialloGraph *out) {
    *out = {m->xy.data(), m->triangles.data(), m->opposites.data(), m->constrained.data(), m->frame.data(),
        static_cast<int32_t>(m->frame.size()), static_cast<int32_t>(m->triangles.size())};
}
int32_t ciallo_cdt_locate(const CialloCdt *m, float x, float y) {
    const auto &cdt = m->cdt;
    if (cdt.dimension() < 2) return -1;
    Cdt::Locate_type type;
    int i;
    auto f = cdt.locate(Kernel::Point_2(x, y), type, i);
    if (type == Cdt::FACE) return f->info();
    auto lower_finite_id = [&](int id, Cdt::Face_handle face) {
        return cdt.is_infinite(face) ? id : (id < 0 ? face->info() : std::min(id, face->info()));
    };
    if (type == Cdt::EDGE) return f->is_constrained(i) ? -2 : lower_finite_id(lower_finite_id(-1, f), f->neighbor(i));
    if (type != Cdt::VERTEX) return -1;
    auto v = f->vertex(i);
    if (v->info().constrained) return -2;
    int id = -1;
    auto first = cdt.incident_faces(v), face = first;
    do { id = lower_finite_id(id, face); } while (++face != first);
    return id;
}
