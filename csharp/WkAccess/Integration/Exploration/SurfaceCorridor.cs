using System;
using System.Collections.Generic;
using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

public sealed partial class SurfaceMap
{
    // Multi-goal A* on directed portal samples. Keep arrivals from different doors
    // distinct. An untested segment is a proposal, never permission to move.
    internal Corridor? Plan(int map, WorldPoint source, IReadOnlyList<WorldPoint> seats, JumpArc jump=default)
        => PlanCore(map,source,seats,jump,0);

    // Only the live caller can verify tentative connectors. Offline reachability
    // and previews must never treat them as links from the extracted mesh.
    internal Corridor? PlanLive(int map, WorldPoint source, IReadOnlyList<WorldPoint> seats, JumpArc jump, double radius)
        => radius>0 && WorldPoint.Finite(radius) ? PlanCore(map,source,seats,jump,radius) : null;

    private Corridor? PlanCore(int map, WorldPoint source, IReadOnlyList<WorldPoint> seats, JumpArc jump, double radius)
    {
        if (map <= 0 || !source.Valid || seats.Count==0) return null;
        var candidates=new List<(Package Mesh,int Root,int Shared,List<(int Face,WorldPoint At)>? Entries)>();
        bool covered=false;
        foreach (var package in _packages)
        {
            if (package.Map!=map) continue;
            int start=package.Locate(source,out int shared,out bool overMesh);
            covered |= overMesh;
            if (start>=0) candidates.Add((package,start,shared,null));
        }
        if (!covered && radius>0)
        {
            foreach (var package in _packages)
            {
                if (package.Map!=map) continue;
                var entries=package.Entries(source,radius);
                if (entries.Count!=0) candidates.Add((package,-1,-1,entries));
            }
        }
        var groups=new Dictionary<Package,List<(int Face,WorldPoint At)>>();
        foreach (var seat in seats)
        {
            if (!seat.Valid) continue;
            Package? selected=null;
            int dest=-1, shared=-1;
            foreach(var candidate in candidates)
            {
                int to=candidate.Mesh.Locate(seat,out var adjacent);
                if(to<0) continue;
                if(selected!=null) { selected=null; break; } // ambiguity concerns this seat only
                selected=candidate.Mesh;
                dest=to;
                shared=adjacent;
            }
            if(selected==null) continue;
            if(!groups.TryGetValue(selected,out var group)) groups[selected]=group=new();
            group.Add((dest,seat));
            if (shared>=0) group.Add((shared,seat));
        }
        var routes=new List<PortalSearch>();
        foreach(var item in candidates)
            if (groups.TryGetValue(item.Mesh,out var group))
                routes.Add(new PortalSearch(item.Mesh,item.Root,item.Shared,source,group,jump,radius,item.Entries));
        return routes.Count==0 ? null : new Corridor(routes);
    }

    // A streamed level can supply multiple independent navigation packages at
    // the starting location. Compare complete paths, never splice their faces.
    internal sealed class Corridor
    {
        private readonly List<PortalSearch> _routes;
        private PortalSearch? _best;
        internal Corridor(List<PortalSearch> routes) => _routes=routes;
        public WorldPoint[]? Proposal => _best?.Proposal;
        public int Expanded {get;private set;}
        public bool IsJump(int edge) => _best?.IsJump(edge)==true;
        public bool Reject(int edge,bool invalidStand=false)
        {
            if (_best?.Reject(edge,invalidStand)!=true) return false;
            _best=null;
            return true;
        }
        public bool Advance(int budget)
        {
            if (_best!=null) return true;
            while(budget>0)
            {
                PortalSearch? next=null;
                foreach(var search in _routes)
                    if (search.Pending && (next==null || search.LowerBound.CompareTo(next.LowerBound)<0)) next=search;
                if (next==null || next.Proposal!=null) { _best=next; return true; }
                int before=next.Expanded;
                next.Advance(budget);
                int used=next.Expanded-before;
                Expanded+=used;
                budget-=Math.Max(1,used);
            }
            return false;
        }
    }

    internal sealed class PortalSearch
    {
        private sealed class Node
        {
            public readonly int Face;
            public readonly WorldPoint At;
            public readonly bool Goal;
            public Node(int face,WorldPoint at,bool goal=false) => (Face,At,Goal)=(face,at,goal);
            public List<int>? Exits;
            public bool Launch;
            public int Parent=-1;
            public int Generation, Crossings;
            public double Cost=double.PositiveInfinity;
        }

        private readonly Package _mesh;
        private readonly int _roots;
        private readonly JumpArc _jump;
        private readonly double _radius;
        private readonly List<Node> _nodes=new();
        private readonly Dictionary<int,List<int>> _arcs=new();
        private readonly Dictionary<int,List<int>> _ends=new();
        private readonly HashSet<(int,int)> _closedLinks=new();
        private readonly HashSet<int> _closedPoints=new();
        private readonly HashSet<int> _refined=new();
        // Rank manual crossings first, then distance. A supported detour always
        // beats a shortcut requiring a jump, regardless of the detour's length.
        private readonly SortedSet<(int Crossings,double Rank,int Id)> _open=new();
        private readonly Dictionary<int,List<int>> _launches=new();
        private readonly HashSet<int> _boundaries=new();
        private int _generation;
        private readonly WorldPoint _centre;
        private readonly double _span;
        private readonly List<int> _path=new();
        public WorldPoint[]? Proposal {get;private set;}
        internal bool Pending => Proposal!=null || _open.Count!=0;
        internal (int Crossings,double Rank) LowerBound
        {
            get
            {
                if (Proposal==null) return (_open.Min.Crossings,_open.Min.Rank);
                var goal=_nodes[_path[_path.Count-1]];
                return (goal.Crossings,goal.Cost);
            }
        }
        public int Expanded {get;private set;}

        internal PortalSearch(Package mesh,int face,int shared,WorldPoint origin,List<(int Face,WorldPoint At)> goals,
            JumpArc jump,double radius,List<(int Face,WorldPoint At)>? entries)
        {
            _mesh=mesh;
            _jump=jump;
            _radius=radius;
            _nodes.Add(new Node(face,origin));
            if (shared>=0) _nodes.Add(new Node(shared,origin));
            _roots=_nodes.Count;
            _centre=goals[0].At;
            foreach(var goal in goals)
            {
                if (!_ends.TryGetValue(goal.Face,out var ends)) _ends[goal.Face]=ends=new List<int>();
                ends.Add(_nodes.Count);
                _nodes.Add(new Node(goal.Face,goal.At,true));
                _span=Math.Max(_span,goal.At.DistanceTo(_centre));
            }
            if (entries!=null)
            {
                // A synthetic root has no polygon. Every route from it must
                // begin with a measured connection, including its full length.
                var exits=_nodes[0].Exits=new List<int>();
                foreach (var entry in entries)
                {
                    exits.Add(_nodes.Count);
                    _nodes.Add(new Node(entry.Face,entry.At));
                }
            }
            Restart();
        }

        private void Restart()
        {
            Proposal=null;
            _path.Clear();
            _open.Clear();
            // A rejected sample only invalidates this attempt. Do not walk the
            // entire previously expanded map on a single game thread callback.
            ++_generation;
            for (int i=0;i<_roots;i++)
            {
                _nodes[i].Generation=_generation;
                _nodes[i].Cost=0;
                _open.Add((0,Estimate(_nodes[i]),i));
            }
        }

        private double Estimate(Node node) => node.Goal ? 0 : Math.Max(0,node.At.DistanceTo(_centre)-_span);

        private static WorldPoint Along(WorldPoint a,WorldPoint b,double t) =>
            new(a.X+(b.X-a.X)*t,a.Y+(b.Y-a.Y)*t,a.Z+(b.Z-a.Z)*t);

        private List<int> Links(int face)
        {
            if (_arcs.TryGetValue(face,out var existing)) return existing;
            var links=_arcs[face]=new List<int>();
            if (_ends.TryGetValue(face,out var ends)) links.AddRange(ends);
            AddPortals(face,links,false);
            return links;
        }

        private void AddPortals(int face,List<int> links,bool refine)
        {
            int n=_mesh.Sides(face);
            var centre=_mesh.Vertex(face,0);
            if (refine)
                for(int i=1;i<n;i++) centre=Along(centre,_mesh.Vertex(face,i),1d/(i+1));
            for(int i=0;i<n;++i)
            {
                var a=_mesh.Vertex(face,i);
                var b=_mesh.Vertex(face,(i+1)%n);
                // If a live obstacle divides an otherwise convex polygon, try passing it
                // on either side within the polygon, even for a same-polygon destination.
                if (refine && centre.DistanceTo(a)>.45) Add(face,Along(a,centre,.3));
                int next=_mesh.Neighbor(face,i);
                if (next<0 && _jump.Usable) _boundaries.Add(face);
                if (next<0 && !refine && _radius>0 &&
                    _mesh.SplitBorder(face,a,b,_radius,out int other,out var leave,out var enter))
                {
                    // Mandatory intermediate node. No exit into the next face
                    // is available if its own crossing failed the live check.
                    links.Add(_nodes.Count);
                    _nodes.Add(new Node(face,leave) { Exits=new List<int>{_nodes.Count+1} });
                    _nodes.Add(new Node(other,enter));
                }
                if(next<0 || !_mesh.Paired(face,next,a,b)) continue;
                if (!refine) Add(next,Along(a,b,.5));
                else if (a.DistanceTo(b)>.6)
                {
                    Add(next,Along(a,b,.22));
                    Add(next,Along(a,b,.78));
                }
            }
            void Add(int dest,WorldPoint at)
            {
                links.Add(_nodes.Count);
                _nodes.Add(new Node(dest,at));
            }
        }

        // Probe outward only from unpaired boundary edges. These are candidates,
        // not links between overlapping floors. UE must subsequently sweep the arc.
        private void AddJumps(int face,List<int> links)
        {
            if (!_jump.Usable) return;
            int count=_mesh.Sides(face);
            var inside=_mesh.Vertex(face,0);
            for (int i=1;i<count;++i) inside=Along(inside,_mesh.Vertex(face,i),1d/(i+1));
            for(int i=0;i<count;++i)
            {
                if (_mesh.Neighbor(face,i)>=0) continue;
                var a=_mesh.Vertex(face,i);
                var b=_mesh.Vertex(face,(i+1)%count);
                double width=a.HorizontalTo(b);
                if (width<_jump.Radius*2) continue;
                double dx=(a.Y-b.Y)/width,dy=(b.X-a.X)/width;
                if ((inside.X-a.X)*dx+(inside.Y-a.Y)*dy>0) {dx=-dx;dy=-dy;}
                int samples=width>_jump.FlatDistance*2 ? 3 : 1;
                for(int j=0;j<samples;++j)
                {
                    var mid=Along(a,b,(j+.5)/samples);
                    double margin=_jump.Radius*1.4;
                    var launch=new WorldPoint(mid.X-margin*dx,mid.Y-margin*dy,mid.Z);
                    if (_mesh.Locate(launch)!=face) continue;
                    int station=-1;
                    foreach(double portion in Reach)
                    {
                        double d=_jump.FlatDistance*portion;
                        foreach(double dz in Heights)
                        {
                            var land=new WorldPoint(launch.X+dx*d,launch.Y+dy*d,launch.Z+dz);
                            if (!_jump.Flight(launch,land,out _)) continue;
                            int other=_mesh.Locate(land);
                            if(other<0 || other==face) continue;
                            if (station<0)
                            {
                                station=_nodes.Count;
                                links.Add(station);
                                _nodes.Add(new Node(face,launch) { Exits=new List<int>(), Launch=true });
                            }
                            var exit=new Node(other,land);
                            _nodes[station].Exits!.Add(_nodes.Count);
                            _nodes.Add(exit);
                            break;
                        }
                    }
                }
            }
        }
        private static readonly double[] Reach={.90,.72,.54};
        private static readonly double[] Heights={0,.5,-.5,1,-1};
        public bool IsJump(int edge) => edge>0 && edge<_path.Count && _nodes[_path[edge-1]].Launch;

        // Reject just this segment for this search. Never write an obstacle into
        // the shared terrain or into a future journey. The graph stays finite.
        public bool Reject(int endpoint,bool invalidStand=false)
        {
            if (Proposal==null || endpoint<1 || endpoint>=_path.Count) return false;
            int origin=_path[endpoint-1],dest=_path[endpoint];
            if (invalidStand)
            {
                _closedPoints.Add(dest);
                if (_nodes[dest].Goal)
                {
                    bool available=false;
                    for (int i=_roots;i<_nodes.Count && _nodes[i].Goal;i++)
                    {
                        if (_nodes[i].At.DistanceTo(_nodes[dest].At)==0) _closedPoints.Add(i);
                        if (!_closedPoints.Contains(i)) available=true;
                    }
                    // Revalidating the final stand can invalidate both sides of
                    // a portal. With no other goals, avoid scanning the entire map.
                    if (!available)
                    {
                        Proposal=null;
                        _path.Clear();
                        _open.Clear();
                        return true;
                    }
                }
            }
            else _closedLinks.Add((origin,dest));
            int face=_nodes[origin].Face;
            if (_nodes[origin].Exits==null && _refined.Add(face)) AddPortals(face,Links(face),true);
            Restart();
            return true;
        }

        public bool Advance(int budget)
        {
            if (Proposal!=null) return true;
            while(budget-->0 && _open.Count>0)
            {
                var item=_open.Min;
                _open.Remove(item);
                // A negative ID is a deferred expansion from this same approach.
                // Generate ballistic candidates only after exhausting paths with
                // fewer manual actions. It is never a node on the proposed route.
                bool launches=item.Id<0;
                int id=launches ? ~item.Id : item.Id;
                var current=_nodes[id];
                if (current.Goal)
                {
                    for(int k=id;k>=0;k=_nodes[k].Parent) _path.Add(k);
                    _path.Reverse();
                    Proposal=_path.ConvertAll(k=>_nodes[k].At).ToArray();
                    return true;
                }
                Expanded++;
                List<int> links;
                if (launches)
                {
                    if (!_launches.TryGetValue(current.Face,out var stations))
                    {
                        _launches[current.Face]=stations=new List<int>();
                        AddJumps(current.Face,stations);
                    }
                    links=stations;
                }
                else if (current.Exits!=null)
                {
                    // A connector must use its own exit, never all the face's links.
                    links=current.Exits;
                }
                else
                {
                    links=Links(current.Face);
                    if (_boundaries.Contains(current.Face))
                        _open.Add((current.Crossings+1,item.Rank,~id));
                }
                foreach (int to in links)
                {
                    if (to==id || _closedPoints.Contains(to) || _closedLinks.Contains((id,to))) continue;
                    var next=_nodes[to];
                    double cost=current.Cost+current.At.DistanceTo(next.At);
                    int crossings=current.Crossings+(launches ? 1 : 0);
                    bool visited=next.Generation==_generation;
                    if (visited && (crossings>next.Crossings || crossings==next.Crossings && cost>=next.Cost)) continue;
                    double h=Estimate(next);
                    if (visited) _open.Remove((next.Crossings,next.Cost+h,to));
                    next.Generation=_generation;
                    next.Crossings=crossings;
                    next.Cost=cost;
                    next.Parent=id;
                    _open.Add((crossings,cost+h,to));
                }
            }
            return _open.Count==0;
        }
    }
}
