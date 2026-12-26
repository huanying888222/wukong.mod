using System.Buffers;

namespace WkAccess.RouteFollowCheck
{
    public sealed class RouteSpec
    {
        public string Map { get; set; } = "";
        public string Note { get; set; } = "合成路线";
        public FVector From { get; set; }
        public FVector To { get; set; }
        public List<FVector> Points { get; set; } = new();
        public List<FVector> Relays { get; set; } = new();
        public bool OneWay { get; set; }

        public RouteSpec(string map, FVector from, FVector to, params FVector[] points)
        {
            Map = map;
            From = from;
            To = to;
            Points = new List<FVector>(points);
        }
    }

    public sealed class NarrowSpec
    {
        public string Map { get; set; } = "";
        public string Label { get; set; } = "";
        public bool Silent { get; set; }
        public float? GoalAboveZ { get; set; }
        public List<FVector> Points { get; set; } = new();

        public NarrowSpec(string map, string label, bool silent, params FVector[] points)
        {
            Map = map;
            Label = label;
            Silent = silent;
            Points = new List<FVector>(points);
        }
    }

    public static class FixtureJson
    {
        public static byte[] Routes(params RouteSpec[] routes)
        {
            var buffer = new ArrayBufferWriter<byte>();
            using (var w = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = false }))
            {
                w.WriteStartArray();
                foreach (var r in routes)
                {
                    w.WriteStartObject();
                    WriteString(w, "map", r.Map);
                    WriteString(w, "note", r.Note);
                    if (r.OneWay) w.WriteBoolean("oneway", true);
                    WritePoint(w, "from", r.From);
                    WritePoint(w, "to", r.To);
                    if (r.Points.Count > 0)
                    {
                        w.WritePropertyName("points");
                        WritePointArray(w, r.Points);
                    }
                    if (r.Relays.Count > 0)
                    {
                        w.WritePropertyName("relays");
                        WritePointArray(w, r.Relays);
                    }
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            return buffer.WrittenSpan.ToArray();
        }

        public static byte[] Narrow(params NarrowSpec[] lines)
        {
            var buffer = new ArrayBufferWriter<byte>();
            using (var w = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = false }))
            {
                w.WriteStartArray();
                foreach (var line in lines)
                {
                    w.WriteStartObject();
                    WriteString(w, "map", line.Map);
                    if (line.Label.Length > 0) WriteString(w, "label", line.Label);
                    if (line.Silent) w.WriteBoolean("silent", true);
                    if (line.GoalAboveZ.HasValue) w.WriteNumber("activeGoalAboveZ", line.GoalAboveZ.Value);
                    w.WritePropertyName("line");
                    WritePointArray(w, line.Points);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            return buffer.WrittenSpan.ToArray();
        }

        static void WriteString(Utf8JsonWriter w, string name, string value)
        {
            if (value.Length == 0) return;
            w.WriteString(name, value);
        }

        static void WritePoint(Utf8JsonWriter w, string name, FVector p)
        {
            w.WritePropertyName(name);
            w.WriteStartObject();
            w.WriteNumber("x", p.X);
            w.WriteNumber("y", p.Y);
            w.WriteNumber("z", p.Z);
            w.WriteEndObject();
        }

        static void WritePointArray(Utf8JsonWriter w, IEnumerable<FVector> points)
        {
            w.WriteStartArray();
            foreach (var p in points)
            {
                w.WriteStartObject();
                w.WriteNumber("x", p.X);
                w.WriteNumber("y", p.Y);
                w.WriteNumber("z", p.Z);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
    }
}
