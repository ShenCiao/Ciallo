#include "../ciallo_geometry.h"
#include <algorithm>
#include <cstdlib>

int main() {
    const CialloPoint square[] = {{0,0}, {4,0}, {4,4}, {0,4}};
    const CialloConstraint diagonals[] = {{0,2}, {1,3}};
    const int32_t frame[] = {0,1,2,3};
    auto mesh = ciallo_cdt_build(square,4,diagonals,2,frame,4);
    CialloGraph g;
    ciallo_cdt_graph(mesh,&g);
    if (g.vertex_count != 5 || g.halfedge_count != 12 || std::count(g.frame,g.frame+5,1) != 4 ||
        ciallo_cdt_locate(mesh,2,2) != -2 || ciallo_cdt_locate(mesh,1,1) != -2 ||
        ciallo_cdt_locate(mesh,5,1) != -1 || ciallo_cdt_locate(mesh,1,2) < 0) return EXIT_FAILURE;
    for (int h=0; h<g.halfedge_count; ++h) {
        int other = g.opposites[h];
        if (other >= 0 && (other >= g.halfedge_count || g.opposites[other] != h || !g.constrained[h])) return EXIT_FAILURE;
    }
    ciallo_cdt_free(mesh);
    return EXIT_SUCCESS;
}
