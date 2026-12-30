using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

// Test control. Compare the production portal planner with a simple, independent
// search that remembers only one entry per face and never proposes a jump.
public sealed partial class SurfaceMap
{
    public Search? Begin(int map, WorldPoint start, WorldPoint goal)
    {
        if (map <= 0 || !start.Valid || !goal.Valid) return null;
        Search? result = null;
        foreach (var p in _packages)
        {
            if (p.Map != map) continue;
            int from = p.Locate(start), to = p.Locate(goal);
            if (from < 0 || to < 0) continue;
            if (result != null) return null; // Overlapping loaded variants cannot be identified by XY.
            result = new Search(p, start, goal, from, to);
        }
        return result;
    }

    // Search is incrementally advanced by the caller on the game thread.
    public sealed class Search
    {
        private readonly Package _mesh;
        private readonly WorldPoint _end;
        private readonly int _to;
        private readonly Dictionary<int, (double Cost, int Prev, WorldPoint Entry)> _best = new();
        private readonly SortedSet<(double Rank, int Id)> _pending = new();
        public WorldPoint[]? Proposal { get; private set; }
        public int Expanded { get; private set; }
        internal Search(Package mesh, WorldPoint start, WorldPoint end, int from, int to)
        {
            _mesh=mesh; _end=end; _to=to;
            _best.Add(from,(0,-1,start));
            _pending.Add((start.DistanceTo(end),from));
        }
        public bool Advance(int budget)
        {
            if (Proposal != null) return true;
            while (budget-- > 0 && _pending.Count>0)
            {
                var next=_pending.Min;
                _pending.Remove(next);
                int id=next.Id;
                var step=_best[id];
                if (id==_to)
                {
                    var points=new List<WorldPoint> { _end };
                    while (id>=0)
                    {
                        var link=_best[id];
                        if (link.Entry.DistanceTo(points[points.Count-1])>.001) points.Add(link.Entry);
                        id=link.Prev;
                    }
                    points.Reverse();
                    Proposal=points.ToArray();
                    return true;
                }
                ++Expanded;
                int n=_mesh.Sides(id);
                for (int i=0; i<n; ++i)
                {
                    int to=_mesh.Neighbor(id,i);
                    if (to<0 || to==step.Prev) continue;
                    WorldPoint a=_mesh.Vertex(id,i), b=_mesh.Vertex(id,(i+1)%n);
                    if (!_mesh.Paired(id,to,a,b)) continue;
                    var entry=new WorldPoint((a.X+b.X)/2,(a.Y+b.Y)/2,(a.Z+b.Z)/2);
                    double cost=step.Cost+step.Entry.DistanceTo(entry);
                    if (_best.TryGetValue(to,out var previous))
                    {
                        if (cost>=previous.Cost) continue;
                        _pending.Remove((previous.Cost+previous.Entry.DistanceTo(_end),to));
                    }
                    _best[to]=(cost,id,entry);
                    _pending.Add((cost+entry.DistanceTo(_end),to));
                }
            }
            return _pending.Count==0;
        }
    }
}
