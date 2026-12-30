using WkAccess.Core.Navigation;

namespace WkAccess.Core.Exploration;

public sealed partial class SurfaceMap
{
    // Only the vertical coordinate comes from the map. No XY snapping.
    internal double? TestFloor(int level, WorldPoint p)
    {
        foreach (var mesh in _packages)
        {
            if (mesh.Map != level) continue;
            int id = mesh.Locate(p);
            if (id < 0) continue;
            var a = mesh.Vertex(id,0);
            for (int i = 2; i < mesh.Sides(id); ++i)
            {
                var b = mesh.Vertex(id,i-1);
                var c = mesh.Vertex(id,i);
                double det = (b.X-a.X)*(c.Y-a.Y)-(c.X-a.X)*(b.Y-a.Y);
                if (Math.Abs(det)<1e-9) continue;
                double u = ((p.X-a.X)*(c.Y-a.Y)-(p.Y-a.Y)*(c.X-a.X))/det;
                double v = ((b.X-a.X)*(p.Y-a.Y)-(b.Y-a.Y)*(p.X-a.X))/det;
                if (u>=-1e-7 && v>=-1e-7 && u+v<=1.0000001)
                    return a.Z+u*(b.Z-a.Z)+v*(c.Z-a.Z);
            }
        }
        return null;
    }
}
