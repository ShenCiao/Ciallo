#pragma once
#include "ciallo_geometry.h"
#include <CGAL/Exact_predicates_exact_constructions_kernel.h>
#include <utility>
#include <vector>

namespace ciallo {
using Kernel = CGAL::Exact_predicates_exact_constructions_kernel;
using Point = Kernel::Point_2;
using BoundaryEdge = std::pair<Point, Point>;
CialloMesh *triangulate_face(const std::vector<BoundaryEdge> &edges);
inline CialloPoint pack(const Point &p) {
    return {static_cast<float>(CGAL::to_double(p.x())), static_cast<float>(CGAL::to_double(p.y()))};
}
}
