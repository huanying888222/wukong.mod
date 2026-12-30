using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

// Read-only, local Recast topology. A result is a proposed corridor, never clearance.
public sealed partial class SurfaceMap : IDisposable
{
    public const string FileName = "surface-21393610.wkm";
    private readonly MemoryMappedFile _file;
    private readonly MemoryMappedViewAccessor _data;
    private readonly List<Package> _packages = new();
    public int PackageCount => _packages.Count;
    public SurfaceMap(string path)
    {
        _file = MemoryMappedFile.CreateFromFile(path, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
        try
        {
            _data = _file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            if (_data.ReadInt64(0) != 0x3146525553414b57 || _data.ReadInt32(8) != 21393610)
                throw new InvalidDataException("Wrong surface build");
            int count = _data.ReadInt32(12);
            if (count is < 1 or > 1024) throw new InvalidDataException();
            long offset = 16;
            for (int i = 0; i < count; ++i) _packages.Add(new Package(_data, ref offset));
            if (offset != new FileInfo(path).Length) throw new InvalidDataException("Surface index length");
        }
        catch { _data?.Dispose(); _file.Dispose(); throw; }
    }

    public void Dispose() { _data.Dispose(); _file.Dispose(); }

    // Sample triangle interiors near the live anchor. The game must still project and
    // sweep the capsule, test the cone and line of sight, and select this exact actor.
    public IReadOnlyList<WorldPoint> Approaches(int map, WorldPoint floor, double radius, double step,
        WorldPoint from, double facingRadians=0, double halfConeDegrees=180)
    {
        if (map<=0 || !floor.Valid || !from.Valid || !(radius>0 && radius<=8 && step>0 && step<=8))
            return Array.Empty<WorldPoint>();
        var seats=new List<WorldPoint>();
        foreach (var p in _packages)
            if (p.Map==map) p.Collect(floor,radius,step,seats);
        // A wall or the back of a chest may be closest to the player. Rank the
        // interaction side before the candidate cap. Final 3D checks remain in game.
        double fx=Math.Cos(facingRadians), fy=Math.Sin(facingRadians);
        double boundary=Math.Cos(halfConeDegrees*Math.PI/180);
        bool Front(WorldPoint seat) => halfConeDegrees>=180 ||
            (seat.X-floor.X)*fx+(seat.Y-floor.Y)*fy>=floor.HorizontalTo(seat)*boundary;
        seats.Sort((a,b)=>
        {
            int side=Front(b).CompareTo(Front(a));
            return side!=0 ? side : a.DistanceTo(from).CompareTo(b.DistanceTo(from));
        });
        var result=new List<WorldPoint>();
        foreach (var seat in seats)
        {
            if (result.Exists(x=>x.DistanceTo(seat)<.15)) continue;
            result.Add(seat);
            if (result.Count==16) break;
        }
        return result;
    }

    internal sealed class Package
    {
        private readonly MemoryMappedViewAccessor _data;
        private readonly long _grid, _refs, _faces;
        private readonly int _cells, _count, _indices;
        internal readonly int Map;
        internal Package(MemoryMappedViewAccessor data, ref long offset)
        {
            _data = data;
            Map = data.ReadInt32(offset);
            _cells = data.ReadInt32(offset+4);
            _indices = data.ReadInt32(offset+8);
            _count = data.ReadInt32(offset+12);
            if (Map <= 0 || _cells <= 0 || _indices < _count || _count <= 0) throw new InvalidDataException();
            _grid = offset + 16;
            _refs = _grid + 16L * _cells;
            _faces = _refs + 4L * _indices;
            offset = _faces + 100L * _count;
            if (offset > data.Capacity) throw new InvalidDataException();
        }

        private long At(int id) => id >= 0 && id < _count ? _faces + 100L * id : throw new InvalidDataException();
        internal int Sides(int id) => _data.ReadInt32(At(id)) is >= 3 and <= 6 and var n ? n : throw new InvalidDataException();
        internal int Neighbor(int id, int side) => _data.ReadInt32(At(id) + 16L * (side + 1));
        internal WorldPoint Vertex(int id, int side)
        {
            long at = At(id) + 4 + 16L * side;
            var p = new WorldPoint(_data.ReadSingle(at), _data.ReadSingle(at+4), _data.ReadSingle(at+8));
            return p.Valid ? p : throw new InvalidDataException();
        }
        internal bool Paired(int id, int next, WorldPoint a, WorldPoint b)
        {
            int n = Sides(next);
            for (int i = 0; i < n; ++i)
                if (Neighbor(next,i) == id && Vertex(next,i).DistanceTo(b) == 0 &&
                    Vertex(next,(i+1)%n).DistanceTo(a) == 0) return true;
            return false;
        }
        private (int First, int Length) Cell(double x, double y)
        {
            int lo = 0, hi = _cells - 1;
            while (lo <= hi)
            {
                int mid = lo + (hi-lo)/2;
                long at = _grid + mid*16L;
                int order = x.CompareTo((double)_data.ReadInt32(at));
                if (order == 0) order = y.CompareTo((double)_data.ReadInt32(at+4));
                if (order < 0) { hi=mid-1; continue; }
                if (order > 0) { lo=mid+1; continue; }
                int first = _data.ReadInt32(at+8), length = _data.ReadInt32(at+12);
                if (first < 0 || length is < 1 or > 4096 || first > _indices-length) throw new InvalidDataException();
                return (first,length);
            }
            return default;
        }

        internal void Collect(WorldPoint centre, double radius, double step, List<WorldPoint> seats, bool entrances=false)
        {
            double gx=Math.Floor(centre.X/8), gy=Math.Floor(centre.Y/8);
            var used=new HashSet<int>();
            for (int x=-1;x<=1;++x)
            for (int y=-1;y<=1;++y)
            {
                var (first,length)=Cell(gx+x,gy+y);
                for (int k=first;k<first+length;++k)
                {
                    int id=_data.ReadInt32(_refs+k*4L);
                    if (!used.Add(id)) continue;
                    int n=Sides(id);
                    var a=Vertex(id,0);
                    var b=Vertex(id,1);
                    for (int j=2;j<n;++j)
                    {
                        var c=Vertex(id,j);
                        var mid=new WorldPoint((a.X+b.X+c.X)/3,(a.Y+b.Y+c.Y)/3,(a.Z+b.Z+c.Z)/3);
                        if (Test(mid))
                        {
                            seats.Add(mid);
                            if (!entrances) { b=c; continue; }
                        }
                        // A large triangle can intersect the interaction sphere only at an edge.
                        // Different connectors to a single entry face may have different obstacles.
                        Edge(a,b,mid); Edge(b,c,mid); Edge(c,a,mid);
                        b=c;
                    }
                }
            }
            bool Test(WorldPoint point) => point.Valid && Math.Abs(point.Z-centre.Z)<=step &&
                point.DistanceTo(centre)<=radius;
            void Edge(WorldPoint a,WorldPoint b,WorldPoint mid)
            {
                double dx=b.X-a.X,dy=b.Y-a.Y,den=dx*dx+dy*dy;
                if (!(den>1e-8)) return;
                double t=Math.Max(0,Math.Min(1,((centre.X-a.X)*dx+(centre.Y-a.Y)*dy)/den));
                var inside=new WorldPoint(.9*(a.X+t*dx)+.1*mid.X,.9*(a.Y+t*dy)+.1*mid.Y,
                    .9*(a.Z+t*(b.Z-a.Z))+.1*mid.Z);
                if (Test(inside)) seats.Add(inside);
            }
        }

        // A dynamic floor may be present in UE but absent from the extracted
        // mesh. Keep the real origin and offer separate, rejectable entry edges.
        // Never use this to resolve ambiguous floors or an existing projection.
        internal List<(int Face,WorldPoint At)> Entries(WorldPoint source, double radius)
        {
            var points = new List<WorldPoint>();
            Collect(source, 8, 8, points, entrances:true);
            points.Sort((a,b) => a.DistanceTo(source).CompareTo(b.DistanceTo(source)));
            var entries = new List<(int Face,WorldPoint At)>();
            var seen = new Dictionary<int,int>();
            foreach (var p in points)
            {
                double d = source.DistanceTo(p);
                if (d <= .02 || Math.Abs(p.Z-source.Z) > .65*d) continue;
                int face = Locate(p, out int shared);
                if (face < 0 || shared >= 0) continue;
                if (!seen.TryGetValue(face,out int count) && seen.Count>=12) continue;
                if (count>=3 || count>0 && entries.Exists(e=>e.Face==face && e.At.DistanceTo(p)<radius)) continue;
                int sides = Sides(face);
                for (int i=0; i<sides; i++)
                {
                    if (Neighbor(face,i) >= 0) continue;
                    seen[face]=count+1;
                    entries.Add((face,p));
                    break;
                }
                if (entries.Count == 36) break;
            }
            return entries;
        }

        // A tile border can be subdivided differently on the two sides. Only
        // propose a split, opposing pair with neither side already linked.
        // Endpoints sit inside the respective faces, making the crossing itself
        // a separate edge for the live nav ray, floor and capsule sweeps.
        internal bool SplitBorder(int face, WorldPoint a, WorldPoint b, double radius,
            out int other, out WorldPoint leave, out WorldPoint enter)
        {
            other = -1;
            leave = enter = default;
            const double plane = .001, height = .02, inset = .08;
            bool vertical = Math.Abs(a.X-b.X) <= plane;
            if (!vertical && Math.Abs(a.Y-b.Y) > plane) return false;
            double Axis(WorldPoint p) => vertical ? p.Y : p.X;
            double Across(WorldPoint p) => vertical ? p.X : p.Y;
            double width = Math.Max(.7, 2*radius);
            double u = Axis(a), v = Axis(b);
            if (Math.Abs(u-v) < width) return false;
            double mid = (u+v)/2, line = (Across(a)+Across(b))/2;
            WorldPoint At(double s, double z, double side) => vertical
                ? new WorldPoint(line+side,s,z) : new WorldPoint(s,line+side,z);
            double z = (a.Z+b.Z)/2;
            int negative = Locate(At(mid,z,-inset),out int firstShared);
            int positive = Locate(At(mid,z,inset),out int secondShared);
            if (negative < 0 || positive < 0 || negative == positive || firstShared >= 0 || secondShared >= 0 ||
                (negative != face && positive != face)) return false;
            double inside = negative == face ? -inset : inset;
            other = negative == face ? positive : negative;
            int count = Sides(other);
            for (int i=0; i<count; i++)
            {
                if (Neighbor(other,i) >= 0) continue;
                var c = Vertex(other,i);
                var d = Vertex(other,(i+1)%count);
                double w = Axis(c), x = Axis(d);
                if ((u-v)*(w-x) >= 0 || Math.Abs(Across(c)-line) > plane || Math.Abs(Across(d)-line) > plane ||
                    Math.Abs(Across(c)-Across(d)) > plane) continue;
                if (Math.Abs(u-x) <= plane && Math.Abs(v-w) <= plane) continue;
                double lo = Math.Max(Math.Min(u,v),Math.Min(w,x));
                double hi = Math.Min(Math.Max(u,v),Math.Max(w,x));
                if (hi-lo < width || mid < lo || mid > hi) continue;
                double Here(double s) => a.Z+(b.Z-a.Z)*(s-u)/(v-u);
                double There(double s) => c.Z+(d.Z-c.Z)*(s-w)/(x-w);
                if (Math.Abs(Here(lo)-There(lo)) > height || Math.Abs(Here(hi)-There(hi)) > height) continue;
                double centre = (lo+hi)/2;
                leave = At(centre,Here(centre),inside);
                enter = At(centre,There(centre),-inside);
                return Locate(leave,out firstShared)==face && firstShared<0 &&
                    Locate(enter,out secondShared)==other && secondShared<0;
            }
            return false;
        }

        // Project vertically inside a convex polygon. Never snap across a wall to the nearest centroid.
        internal int Locate(WorldPoint p) => Locate(p,out _);

        internal int Locate(WorldPoint p,out int shared) => Locate(p,out shared,out _);

        internal int Locate(WorldPoint p,out int shared,out bool covered)
        {
            covered=false;
            shared=-1;
            var (first,length)=Cell(Math.Floor(p.X/8),Math.Floor(p.Y/8));
            if (length>0)
            {
                int best=-1, runner=-1;
                double error=.36, other=double.PositiveInfinity, third=double.PositiveInfinity;
                for (int k=first; k<first+length; ++k)
                {
                    int id = _data.ReadInt32(_refs+k*4L);
                    int n = Sides(id);
                    WorldPoint a=Vertex(id,0), b=Vertex(id,1);
                    for (int j=2; j<n; ++j)
                    {
                        var c=Vertex(id,j);
                        double det=(b.X-a.X)*(c.Y-a.Y)-(c.X-a.X)*(b.Y-a.Y);
                        if (Math.Abs(det)>1e-9)
                        {
                            double u=((p.X-a.X)*(c.Y-a.Y)-(p.Y-a.Y)*(c.X-a.X))/det;
                            double v=((b.X-a.X)*(p.Y-a.Y)-(b.Y-a.Y)*(p.X-a.X))/det;
                            if (u>=-1e-7 && v>=-1e-7 && u+v<=1.0000001)
                            {
                                covered=true;
                                double dz=Math.Abs(p.Z-(a.Z+u*(b.Z-a.Z)+v*(c.Z-a.Z)));
                                if (dz<error)
                                {
                                    if (best>=0) { third=other; other=error; runner=best; }
                                    best=id;
                                    error=dz;
                                }
                                else if (dz<other) { third=other; other=dz; runner=id; }
                                else third=Math.Min(third,dz);
                                break;
                            }
                        }
                        b=c;
                    }
                }
                if (best<0 || other-error>.05) return best;
                // A pawn exactly on a reciprocal portal belongs to both faces. Equal
                // projections alone cannot distinguish stacked floors or wall seams.
                if (third-error<=.05 || other-error>1e-6 || !SharedEdge(best,runner,p)) return -1;
                shared=runner;
                return best;
            }
            return -1;
        }

        private bool SharedEdge(int face,int other,WorldPoint p)
        {
            int sides=Sides(face);
            for (int i=0;i<sides;i++)
            {
                if (Neighbor(face,i)!=other) continue;
                var a=Vertex(face,i);
                var b=Vertex(face,(i+1)%sides);
                double dx=b.X-a.X,dy=b.Y-a.Y,length2=dx*dx+dy*dy;
                if (length2<=1e-12) continue;
                double t=((p.X-a.X)*dx+(p.Y-a.Y)*dy)/length2;
                if (t<0 || t>1 || Math.Abs(p.X-a.X-t*dx)>1e-6 || Math.Abs(p.Y-a.Y-t*dy)>1e-6)
                    continue;
                if (Paired(face,other,a,b)) return true;
            }
            return false;
        }
    }
}
