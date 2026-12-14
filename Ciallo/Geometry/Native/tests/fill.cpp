#include "../ciallo_geometry.h"
#include <cstdlib>
#include <iterator>

int main() {
    // A self-crossing star followed by the same walk in reverse, with a
    // midpoint on the return edge. Every split constraint cancels in pairs.
    const CialloPoint walk[] = {
        {0,50}, {22,-45}, {-39,31}, {49,-11}, {-49,-11}, {39,31}, {-22,-45},
        {0,50}, {-22,-45}, {39,31}, {-49,-11}, {0,-11}, {49,-11}, {-39,31}, {22,-45}
    };
    auto filled = [&](int count) {
        auto mesh = ciallo_polygon_fill(walk, count);
        CialloTriangles triangles;
        ciallo_mesh_read(mesh, &triangles);
        ciallo_mesh_free(mesh);
        return triangles.index_count != 0;
    };
    return filled(7) && !filled(std::size(walk)) ? EXIT_SUCCESS : EXIT_FAILURE;
}
