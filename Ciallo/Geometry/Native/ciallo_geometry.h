#pragma once
#include <stdint.h>

#if defined(_WIN32)
# ifdef CIALLO_GEOMETRY_BUILD
#  define CIALLO_API __declspec(dllexport)
# else
#  define CIALLO_API __declspec(dllimport)
# endif
#else
# define CIALLO_API __attribute__((visibility("default")))
#endif
#ifdef __cplusplus
extern "C" {
#endif

typedef struct { float x, y; } CialloPoint;
typedef struct { int32_t from, to; } CialloConstraint;
typedef struct CialloCdt CialloCdt;
// Arrays are borrowed from this immutable mesh until ciallo_cdt_free.
typedef struct {
    const double *xy;
    const int32_t *triangles, *opposites;
    const uint8_t *constrained, *frame;
    int32_t vertex_count, halfedge_count;
} CialloGraph;

CIALLO_API CialloCdt *ciallo_cdt_build(const CialloPoint *points, int32_t point_count,
    const CialloConstraint *edges, int32_t edge_count, const int32_t *frame, int32_t frame_count);
CIALLO_API void ciallo_cdt_free(CialloCdt *mesh);
CIALLO_API void ciallo_cdt_graph(const CialloCdt *mesh, CialloGraph *graph);
// Finite triangle index, -1 outside (including dimension < 2), -2 on constraint.
CIALLO_API int32_t ciallo_cdt_locate(const CialloCdt *mesh, float x, float y);
typedef struct CialloMesh CialloMesh;
typedef struct CialloArrangement CialloArrangement;
typedef struct { const CialloPoint *points; int32_t count; int64_t source; } CialloStroke;
typedef struct {
    const CialloPoint *vertices;
    const int32_t *indices;
    int32_t vertex_count, index_count;
} CialloTriangles;
CIALLO_API CialloMesh *ciallo_polygon_fill(const CialloPoint *points, int32_t count);
CIALLO_API void ciallo_mesh_read(const CialloMesh *mesh, CialloTriangles *out);
CIALLO_API void ciallo_mesh_free(CialloMesh *mesh);
// Face numbers belong to one published revision: 0 is exterior; -1 is on a stroke.
CIALLO_API CialloArrangement *ciallo_arr_create(void);
// Upsert by source id. An empty path removes it. Returns the number of nondegenerate sources.
CIALLO_API int32_t ciallo_arr_apply(CialloArrangement *map, const CialloStroke *strokes, int32_t count);
CIALLO_API void ciallo_arr_free(CialloArrangement *map);
CIALLO_API int32_t ciallo_arr_locate(CialloArrangement *map, float x, float y);
CIALLO_API void ciallo_arr_locate_many(CialloArrangement *map, const CialloPoint *seeds, int32_t count, int32_t *ids);
CIALLO_API int32_t ciallo_arr_index_faces(CialloArrangement *map);
CIALLO_API CialloMesh *ciallo_arr_face_mesh(const CialloArrangement *map, int32_t face);
typedef struct CialloHits CialloHits;
CIALLO_API CialloHits *ciallo_arr_path_faces(CialloArrangement *map, const CialloPoint *path, int32_t count);
CIALLO_API const int32_t *ciallo_hits_faces(const CialloHits *hits, int32_t *count);
CIALLO_API CialloHits *ciallo_arr_sources(const CialloArrangement *map);
CIALLO_API CialloHits *ciallo_arr_crossings(CialloArrangement *map, const CialloPoint *path, int32_t count);
CIALLO_API const int64_t *ciallo_hits_sources(const CialloHits *hits, int32_t *count);
CIALLO_API void ciallo_hits_free(CialloHits *hits);
typedef struct { int64_t source; float query_t, source_t; CialloPoint position; } CialloIntersection;
typedef struct { int64_t source; float from_t, to_t; } CialloInterval;
typedef struct { double start_length, end_length; int32_t start_dangling, end_dangling; } CialloEndpoints;
CIALLO_API CialloHits *ciallo_arr_intersections(CialloArrangement *map, const CialloPoint *path, int32_t count);
CIALLO_API CialloHits *ciallo_arr_intervals(CialloArrangement *map, const CialloPoint *path, int32_t count);
CIALLO_API const CialloIntersection *ciallo_hits_intersections(const CialloHits *hits, int32_t *count);
CIALLO_API const CialloInterval *ciallo_hits_intervals(const CialloHits *hits, int32_t *count);
CIALLO_API int32_t ciallo_arr_endpoints(CialloArrangement *map, int64_t source, CialloEndpoints *out);
typedef struct CialloContours CialloContours;
typedef struct {
    const CialloPoint *points;
    const int32_t *ring_sizes, *polygon_sizes;
    int32_t polygon_count;
} CialloContourView;
CIALLO_API CialloContours *ciallo_arr_contours(const CialloArrangement *map, int32_t face);
CIALLO_API void ciallo_contours_read(const CialloContours *contours, CialloContourView *out);
CIALLO_API void ciallo_contours_free(CialloContours *contours);
#ifdef __cplusplus
}
#endif
