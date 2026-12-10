#pragma once
#include "ciallo_geometry.h"
#include <CGAL/Exact_predicates_exact_constructions_kernel.h>
#include <CGAL/Polygon_2.h>
#include <vector>

namespace ciallo {
using Kernel = CGAL::Exact_predicates_exact_constructions_kernel;
using Point = Kernel::Point_2;
using Polygon = CGAL::Polygon_2<Kernel>;
using Rings = std::vector<Polygon>;
CialloContours *contours(Rings rings);
CialloMesh *triangulate(Rings rings);
inline CialloPoint pack(const Point &p) {
    return {static_cast<float>(CGAL::to_double(p.x())), static_cast<float>(CGAL::to_double(p.y()))};
}
}
