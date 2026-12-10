#include "polygons.h"
#include <CGAL/Arr_polyline_traits_2.h>
#include <CGAL/Arr_batched_point_location.h>
#include <CGAL/Arr_segment_traits_2.h>
#include <CGAL/Arr_walk_along_line_point_location.h>
#include <CGAL/Arrangement_with_history_2.h>
#include <map>
#include <set>
#include <cmath>
#include <tuple>
#include <CGAL/Intersections_2/Segment_2_Segment_2.h>
#include <memory>

namespace {
using namespace ciallo;
using Traits = CGAL::Arr_polyline_traits_2<CGAL::Arr_segment_traits_2<Kernel>>;
using Arr = CGAL::Arrangement_with_history_2<Traits>;
using Face = Arr::Face_const_handle;

Polygon boundary(Arr::Ccb_halfedge_const_circulator start) {
    Polygon ring;
    auto e = start;
    do {
        // A halfedge can contain several segments; traverse them in halfedge direction.
        const auto &line = e->curve();
        auto first = line.points_begin(), last = std::prev(line.points_end());
        if (e->source()->point() == *first) {
            for (auto p = first; p != last; ++p) ring.push_back(*p);
        } else {
            for (auto p = last; p != first; --p) ring.push_back(*p);
        }
    } while (++e != start);
    return ring;
}
}

struct Source {
    Arr::Curve_handle curve;
    std::vector<Point> samples; // Original indices, including stationary samples.
    uint64_t stops_revision = 0;
    std::vector<double> stops; // Calculated lazily for Trim, not for snapping or fill.
};
struct CialloArrangement {
    uint64_t revision = 0;
    Arr arr;
    CGAL::Arr_walk_along_line_point_location<Arr> locator{arr};
    std::vector<Face> faces;
    std::map<Face, int32_t> ids;
    std::map<const Traits::Curve_2 *, int64_t> sources;
    std::map<int64_t, Source> by_id;
};

namespace {
void remove_source(CialloArrangement &m, int64_t id) {
    auto src = m.by_id.find(id);
    if (src == m.by_id.end()) return; // empty/stationary strokes never induce a curve
    auto curve = src->second.curve;
    std::set<Point> joints;
    for (auto it=m.arr.induced_edges_begin(curve); it!=m.arr.induced_edges_end(curve); ++it) {
        Arr::Halfedge_const_handle edge=*it;
        joints.insert(edge->source()->point()); joints.insert(edge->target()->point());
    }
    m.sources.erase(&*curve);
    CGAL::remove_curve(m.arr, curve);
    m.by_id.erase(src);
    // Removing a crossing can leave artificial degree-two splits in its neighbours.
    // Re-locate by exact point: remove_curve/merge_edge invalidate vertex handles.
    for (const auto &p : joints) {
        auto location=m.locator.locate(p);
        auto v=std::get_if<Arr::Vertex_const_handle>(&location);
        if (!v || (*v)->degree()!=2) continue;
        auto e=(*v)->incident_halfedges(); Arr::Halfedge_const_handle a=e, b=++e;
        if (a!=b->twin() && m.arr.are_mergeable(a,b))
            m.arr.merge_edge(m.arr.non_const_handle(a),m.arr.non_const_handle(b));
    }
}
int32_t face_id(CialloArrangement &m, Face f) {
    auto [it,added]=m.ids.try_emplace(f,static_cast<int32_t>(m.faces.size()));
    if (added) m.faces.push_back(f);
    return it->second;
}
}
CialloArrangement *ciallo_arr_create() {
    auto m=std::make_unique<CialloArrangement>();
    face_id(*m,m->arr.unbounded_face());
    return m.release();
}
int32_t ciallo_arr_apply(CialloArrangement *m,const CialloStroke *strokes,int32_t count) {
    ++m->revision;
    m->ids.clear(); m->faces.clear();
    std::vector<Point> points;
    for (int i=0; i<count; ++i) {
        const auto &s=strokes[i];
        remove_source(*m,s.source);
        points.clear();
        for (int j=0; j<s.count; ++j) {
            Point p(s.points[j].x,s.points[j].y);
            if (points.empty() || points.back()!=p) points.push_back(p);
        }
        if (points.size()<2) continue;
        auto curve=Traits{}.construct_curve_2_object()(points.begin(),points.end());
        auto handle=CGAL::insert(m->arr,curve);
        m->sources.emplace(&*handle,s.source);
        auto &src=m->by_id[s.source]; src.curve=handle;
        src.samples.reserve(s.count);
        for (int j=0;j<s.count;++j) src.samples.emplace_back(s.points[j].x,s.points[j].y);
    }
    face_id(*m,m->arr.unbounded_face());
    return static_cast<int32_t>(m->by_id.size());
}
void ciallo_arr_free(CialloArrangement *m) { delete m; }
int32_t ciallo_arr_index_faces(CialloArrangement *m) {
    for (auto f=m->arr.faces_begin(); f!=m->arr.faces_end(); ++f) face_id(*m,f);
    return static_cast<int32_t>(m->faces.size());
}
int32_t ciallo_arr_locate(CialloArrangement *m, float x, float y) {
    auto hit=m->locator.locate(Point(x,y));
    auto face=std::get_if<Face>(&hit);
    return face ? face_id(*m,*face) : -1;
}
void ciallo_arr_locate_many(CialloArrangement *m,const CialloPoint *seeds,int32_t count,int32_t *ids) {
    std::map<Point,int32_t> lookup;
    std::vector<Point> unique;
    for (int i=0;i<count;++i) {
        Point p(seeds[i].x,seeds[i].y);
        if (lookup.try_emplace(p,-1).second) unique.push_back(p);
    }
    using Result=std::pair<Point,decltype(m->locator)::Result_type>;
    std::vector<Result> hits;
    CGAL::locate(m->arr,unique.begin(),unique.end(),std::back_inserter(hits));
    for (const auto &[p,hit] : hits)
        if (auto f=std::get_if<Face>(&hit)) lookup.at(p)=face_id(*m,*f);
    for (int i=0;i<count;++i) ids[i]=lookup.at(Point(seeds[i].x,seeds[i].y));
}
static Rings face_rings(const CialloArrangement *m, int32_t id) {
    auto f = m->faces.at(id);
    Rings rings;
    if (!f->is_unbounded()) rings.push_back(boundary(f->outer_ccb()));
    for (auto h = f->holes_begin(); h != f->holes_end(); ++h) rings.push_back(boundary(*h));
    return rings;
}
CialloMesh *ciallo_arr_face_mesh(const CialloArrangement *m, int32_t id) {
    return triangulate(face_rings(m,id));
}
CialloContours *ciallo_arr_contours(const CialloArrangement *m, int32_t id) {
    return contours(face_rings(m,id));
}

struct CialloHits {
    std::vector<int32_t> faces;
    std::vector<int64_t> sources;
    std::vector<CialloIntersection> intersections;
    std::vector<CialloInterval> intervals;
};
CialloHits *ciallo_arr_sources(const CialloArrangement *m) {
    auto hits=std::make_unique<CialloHits>();
    hits->sources.reserve(m->by_id.size());
    for (const auto &[id,src] : m->by_id) hits->sources.push_back(id);
    return hits.release();
}
namespace {
using ZoneHit = std::variant<Arr::Vertex_handle, Arr::Halfedge_handle, Arr::Face_handle>;
template<class Visitor> void visit_zone(CialloArrangement &m, const CialloPoint *path, int32_t count, Visitor visit) {
    std::vector<Point> points;
    for (int i=0;i<count;++i) {
        Point p(path[i].x,path[i].y);
        if (points.empty() || points.back()!=p) points.push_back(p);
    }
    if (points.empty()) return;
    if (points.size()==1) {
        auto hit=m.locator.locate(points.front());
        if (auto f=std::get_if<Face>(&hit)) visit(ZoneHit(m.arr.non_const_handle(*f)));
        return;
    }
    Traits traits;
    auto query=traits.construct_curve_2_object()(points.begin(),points.end());
    std::vector<std::variant<Point,Traits::X_monotone_curve_2>> pieces;
    traits.make_x_monotone_2_object()(query,std::back_inserter(pieces));
    std::vector<ZoneHit> zone;
    for (const auto &piece : pieces) {
        auto line=std::get_if<Traits::X_monotone_curve_2>(&piece);
        if (!line) continue;
        zone.clear();
        CGAL::zone(m.arr,*line,std::back_inserter(zone),m.locator);
        for (const auto &hit : zone) visit(hit);
    }
}
}
CialloHits *ciallo_arr_path_faces(CialloArrangement *m,const CialloPoint *path,int32_t count) {
    std::set<int32_t> ids;
    visit_zone(*m,path,count,[&](const ZoneHit &hit) {
        if (auto f=std::get_if<Arr::Face_handle>(&hit)) ids.insert(face_id(*m,*f));
    });
    auto hits=std::make_unique<CialloHits>();
    hits->faces.assign(ids.begin(),ids.end());
    return hits.release();
}
const int32_t *ciallo_hits_faces(const CialloHits *hits,int32_t *count) {
    *count=static_cast<int32_t>(hits->faces.size()); return hits->faces.data();
}
CialloHits *ciallo_arr_crossings(CialloArrangement *m, const CialloPoint *path, int32_t count) {
    std::set<int64_t> unique;
    auto add_sources = [&](Arr::Halfedge_const_handle e) {
        for (auto it=m->arr.originating_curves_begin(e); it!=m->arr.originating_curves_end(e); ++it)
            unique.insert(m->sources.at(&*it));
    };
    visit_zone(*m,path,count,[&](const ZoneHit &hit) {
        if (auto edge=std::get_if<Arr::Halfedge_handle>(&hit)) add_sources(*edge);
        else if (auto v=std::get_if<Arr::Vertex_handle>(&hit)) {
            auto first=(*v)->incident_halfedges(), e=first;
            do { add_sources(e); } while (++e!=first);
        }
    });
    auto hits=std::make_unique<CialloHits>();
    hits->sources.assign(unique.begin(),unique.end());
    return hits.release();
}
const int64_t *ciallo_hits_sources(const CialloHits *hits, int32_t *count) {
    *count = static_cast<int32_t>(hits->sources.size());
    return hits->sources.data();
}
void ciallo_hits_free(CialloHits *hits) { delete hits; }

namespace {
using Segment = Kernel::Segment_2;
double fraction(const Segment &s, const Point &p) {
    auto dx = s.target().x() - s.source().x();
    return CGAL::to_double(dx != 0 ? (p.x()-s.source().x())/dx : (p.y()-s.source().y())/(s.target().y()-s.source().y()));
}
// Preserve the caller's polyline parameter (original segment index + fraction).
template<class F> void segments(const std::vector<Point> &line, F f) {
    for (size_t i=0; i+1<line.size(); ++i)
        if (line[i] != line[i+1]) f(static_cast<int>(i), Segment(line[i],line[i+1]));
}
template<class F> void overlap(const Segment &a, const Segment &b, F f) {
    auto hit = CGAL::intersection(a,b);
    if (!hit) return;
    if (auto p = std::get_if<Point>(&*hit)) f(*p,*p);
    else { const auto &s = std::get<Segment>(*hit); f(s.source(),s.target()); }
}
const std::vector<double> &trim_stops(CialloArrangement &m, Source &src) {
    auto &stops = src.stops;
    if (src.stops_revision == m.revision) return stops;
    src.stops_revision = m.revision;
    auto &line = src.samples;
    stops = {0, static_cast<double>(line.size()-1)};
    auto note = [&](const Point &p) {
        segments(line,[&](int i, const Segment &s) { if (s.has_on(p)) stops.push_back(i+fraction(s,p)); });
    };
    for (auto it=m.arr.induced_edges_begin(src.curve); it!=m.arr.induced_edges_end(src.curve); ++it) {
        Arr::Halfedge_const_handle edge = *it;
        if (edge->source()->degree()!=2) note(edge->source()->point());
        if (edge->target()->degree()!=2) note(edge->target()->point());
    }
    // A retraced subsegment may have degree two even at the ends of its overlap.
    std::vector<std::pair<int,Segment>> parts;
    segments(line,[&](int i, Segment s) { parts.emplace_back(i,s); });
    for (size_t i=0; i<parts.size(); ++i) for (size_t j=i+1; j<parts.size(); ++j) {
        const auto &[a,s]=parts[i]; const auto &[b,t]=parts[j];
        overlap(s,t,[&](const Point &p, const Point &q) {
            if (j==i+1 && p==q) return;
            for (const auto *v : {&p,&q}) { stops.push_back(a+fraction(s,*v)); stops.push_back(b+fraction(t,*v)); }
        });
    }
    std::sort(stops.begin(), stops.end()); stops.erase(std::unique(stops.begin(),stops.end()),stops.end());
    return stops;
}
template<class F> void trace(CialloArrangement &m, const CialloPoint *path, int32_t count, F f) {
    std::unique_ptr<CialloHits> candidates(ciallo_arr_crossings(&m,path,count));
    std::vector<Point> query;
    for (int i=0; i<count; ++i) query.emplace_back(path[i].x,path[i].y);
    for (auto id : candidates->sources) {
        auto &src = m.by_id.at(id);
        segments(query,[&](int k, const Segment &a) {
            segments(src.samples,[&](int i, const Segment &b) {
                if (!CGAL::do_overlap(a.bbox(),b.bbox())) return;
                overlap(a,b,[&](const Point &p, const Point &q) { f(id,src,k,a,i,b,p,q); });
            });
        });
    }
}
}
CialloHits *ciallo_arr_intersections(CialloArrangement *m, const CialloPoint *path, int32_t count) {
    auto result=std::make_unique<CialloHits>();
    std::set<std::tuple<int64_t,float,float>> seen;
    trace(*m,path,count,[&](int64_t id, Source &,int k,const Segment &a,int i,const Segment &b,const Point &p,const Point &q){
        for (const auto *v : {&p,&q}) {
            float qt=static_cast<float>(k+fraction(a,*v)), st=static_cast<float>(i+fraction(b,*v));
            if (seen.emplace(id,qt,st).second) result->intersections.push_back({id,qt,st,pack(*v)});
        }
    });
    return result.release();
}
CialloHits *ciallo_arr_intervals(CialloArrangement *m, const CialloPoint *path, int32_t count) {
    auto result=std::make_unique<CialloHits>();
    std::set<std::tuple<int64_t,float,float>> spans;
    trace(*m,path,count,[&](int64_t id, Source &src,int,const Segment &,int i,const Segment &b,const Point &p,const Point &q){
        double a=i+fraction(b,p), z=i+fraction(b,q); if (z<a) std::swap(a,z);
        const auto &stops=trim_stops(*m,src);
        for (size_t j=1; j<stops.size(); ++j)
            if (a<=stops[j] && z>=stops[j-1]) spans.emplace(id,static_cast<float>(stops[j-1]),static_cast<float>(stops[j]));
    });
    for (auto [id,a,b] : spans) result->intervals.push_back({id,a,b});
    return result.release();
}
const CialloIntersection *ciallo_hits_intersections(const CialloHits *hits,int32_t *count) {
    *count=static_cast<int32_t>(hits->intersections.size()); return hits->intersections.data();
}
const CialloInterval *ciallo_hits_intervals(const CialloHits *hits,int32_t *count) {
    *count=static_cast<int32_t>(hits->intervals.size()); return hits->intervals.data();
}
int32_t ciallo_arr_endpoints(CialloArrangement *m,int64_t id,CialloEndpoints *out) {
    auto it=m->by_id.find(id); if (it==m->by_id.end()) return 0;
    const auto &src=it->second;
    auto degree=[&](const Point &p) {
        auto loc=m->locator.locate(p);
        auto v=std::get_if<Arr::Vertex_const_handle>(&loc);
        return v ? static_cast<int>((*v)->degree()) : 2;
    };
    const auto &line=src.samples;
    int start=degree(line.front()),end=degree(line.back());
    std::set<Point> junctions;
    for (auto e=m->arr.induced_edges_begin(src.curve); e!=m->arr.induced_edges_end(src.curve); ++e) {
        Arr::Halfedge_const_handle h=*e;
        if(h->source()->degree()>2) junctions.insert(h->source()->point());
        if(h->target()->degree()>2) junctions.insert(h->target()->point());
    }
    double total=0,first=std::numeric_limits<double>::infinity(),last=0;
    segments(line,[&](int,const Segment &s){
        double len=std::sqrt(CGAL::to_double(s.squared_length()));
        for(const auto &p:junctions) if(s.has_on(p)) {
            double pos=total+len*fraction(s,p); first=std::min(first,pos); last=std::max(last,pos);
        }
        total+=len;
    });
    *out={start>2 ? 0 : std::min(first,total),end>2 ? 0 : total-last,start==1,end==1};
    return 1;
}
