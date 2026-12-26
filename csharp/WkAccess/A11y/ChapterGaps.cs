using System.Text.RegularExpressions;

namespace WkAccess.A11y;

// The two catalogs are independent. Only a fresh native start may open a lead-in.
// A mid-scene gap or tail always needs both edges of the same live caption.
internal sealed class ChapterGaps
{
    private const int MaxDrift = 100;
    private readonly Dictionary<int,List<Gap>> _entries = new();
    private readonly string _folder;
    private readonly bool _edges;
    private ChapterGaps(string folder, bool edges) { _folder = folder; _edges = edges; }
    internal bool Available => _entries.Count != 0;
    internal bool Contains(int id) => _entries.ContainsKey(id);

    internal ChapterDescriptions.Line? FindRecording(int[] owners,string digest)
    {
        foreach (int id in owners)
            if (_entries.TryGetValue(id,out var gaps))
                foreach (var gap in gaps)
                    foreach (var line in gap.Lines)
                        if (line.Hash==digest) return line;
        return null;
    }

    internal sealed class Gap
    {
        internal readonly ChapterGaps Catalog;
        internal readonly string Asset, Anchor;
        internal readonly int Length, Show, Hide, Next;
        internal readonly (int Show, int Hide, int Next)? Observed;
        internal Gap? RateVariant;
        internal bool LeadIn => Hide == 0;
        internal bool Tail => Next == Length;
        internal readonly List<ChapterDescriptions.Line> Lines = new();

        internal Gap(ChapterGaps catalog, int id, string asset, int length, string anchor, int show, int hide, int next)
        {
            Catalog=catalog;
            Asset=asset; Length=length; Anchor=anchor; Show=show; Hide=hide; Next=next;
            // Build 21393610, first gourd encounter. The live caption ended 332 ms
            // before the voice marker. Keep both measured edges as one pair.
            if (!catalog._edges && id==10210051 && length==63650 && show==26732 && hide==34653 && next==50164 &&
                asset=="/Game/00Main/Maps/HFS01/Sequence/InGameCinematic/quest/LS_hfs_quest_yuanshoucheng_01.LS_hfs_quest_yuanshoucheng_01")
                Observed=(26767,34321,49459);
        }
    }

    internal static ChapterGaps Load(string folder, bool edges = false)
    {
        var result = new ChapterGaps(folder,edges);
        var file = new FileInfo(Path.Combine(folder, edges ? "chapter-edges.tsv" : "chapter-gaps.tsv"));
        if (!file.Exists) return result;
        if (file.Length > 1024*1024) throw new InvalidDataException("Oversized gap catalog");
        var rows = File.ReadAllLines(file.FullName);
        string format = edges ? "WKAD-EDGES1" : "WKAD-GAPS1";
        if (rows.Length < 2 || rows.Length > 4097 || rows[0] != format+"\t21393610\tzh-Hans")
            throw new InvalidDataException("Unsupported gap catalog");
        foreach (var row in rows.Skip(1))
        {
            var r=row.Split('\t');
            bool head = edges && r[0]=="head";
            bool tail = edges && r[0]=="tail";
            if (r.Length!=14 || (edges ? !head && !tail && r[0]!="gap" : r[0]!="start") ||
                !int.TryParse(r[1],out int id) || id<10000000 ||
                !Regex.IsMatch(r[2],@"^/Game/00Main/Maps/[\w/.-]{1,450}\z") || r[2].Contains("..") ||
                !int.TryParse(r[3],out int length) || length<=0 || length>3600000 ||
                !int.TryParse(r[4],out int start) || !int.TryParse(r[5],out int latest) ||
                !int.TryParse(r[6],out int duration) || duration<=0 || duration>20000 ||
                !Regex.IsMatch(r[7],@"^[a-f0-9]{64}\z") ||
                (head ? r[9].Length!=0 : !Regex.IsMatch(r[9],@"^[\u3400-\u9fff0-9]{1,16}\z")) ||
                !int.TryParse(r[10],out int show) || !int.TryParse(r[11],out int hide) ||
                !int.TryParse(r[12],out int next) || (head ? show!=0 || hide!=0 : show<0 || show>=hide) ||
                hide>=next || (tail ? next!=length : next>=length) ||
                start<hide+440 || latest<start || latest>next-440-duration || latest-start>600)
                throw new InvalidDataException("Invalid gap cue");
            DescriptionBank.CheckText(r[8]);
            if (r[13].Length>0)
            {
                DescriptionBank.CheckText(r[13]);
                if (!r[13].EndsWith("。",StringComparison.Ordinal) || r[13].Length<3 ||
                    !r[8].StartsWith(r[13].Substring(0,r[13].Length-1)+"，",StringComparison.Ordinal))
                    throw new InvalidDataException("Unsafe reader substitute");
            }
            if (!result._entries.TryGetValue(id,out var gaps))
                result._entries.Add(id,gaps=new List<Gap>());
            var previous=gaps.LastOrDefault();
            if (previous!=null && (previous.Asset!=r[2] || previous.Length!=length))
                throw new InvalidDataException("Conflicting gap resource");
            if (previous==null || previous.Hide!=hide)
            {
                if (previous!=null && (previous.Next>show || (!previous.LeadIn && show-previous.Show<=2*MaxDrift)))
                    throw new InvalidDataException("Overlapping gap anchors");
                gaps.Add(previous=new Gap(result,id,r[2],length,r[9],show,hide,next));
            }
            if (previous.Show!=show || previous.Next!=next || previous.Anchor!=r[9] ||
                (previous.Lines.LastOrDefault() is { } line && line.Latest+line.Duration+200>start))
                throw new InvalidDataException("Conflicting gap cues");
            previous.Lines.Add(new ChapterDescriptions.Line(start,latest,duration,r[7],r[8],r[13].Length==0 ? null : r[13]));
        }
        if (edges)
        {
            result.BindSharedShots();
            result.BindShortEncounters();
            result.BindLandings();
            result.BindPoolOpening();
            result.BindTowerCaptions();
            result.BindSnowAttack();
            result.BindAshFieldCaptions();
            result.BindPineCaption();
        }
        else result.BindGateScene();
        result.BindRateVariants();
        return result;
    }

    // Build 21393610. The tower edits share two character animations,
    // but have different lead-ins. Shift only the reviewed caption gaps.
    private void BindTowerCaptions()
    {
        const string root="/Game/00Main/Maps/PSD01/Sequence/InGameCinematic/LS_psd_cpt020_seq020";
        string PathFor(string suffix) => root+suffix+".LS_psd_cpt020_seq020"+suffix;
        if (!_entries.TryGetValue(40240011,out var source)) return;
        var shared=new List<Gap>();
        foreach (var gap in source)
        {
            if (gap.Asset!=PathFor("") || gap.Length!=40750 || gap.Lines.Count!=1) continue;
            var line=gap.Lines[0];
            bool verified=(gap.Show,gap.Hide,gap.Next,line.Start,line.Latest,line.Duration) switch
            {
                (15423,19986,23988,21550,21900,1406) =>
                    line.Hash=="027c6dd44659b0966f8350c2f3ed8e6b1a5bceffdc8f9e215de11f9562ab0ce8",
                (23988,27318,30547,28100,28430,1119) =>
                    line.Hash=="abde70ec759e435f09488918c01b594cb4d03dea8c7d38dd12d55e0f16858583",
                _ => false
            };
            if (verified) shared.Add(gap);
        }
        if (shared.Count!=2) return;
        Bind(40240012,"B",37867,-2967);
        Bind(40240013,"C",41633,850);

        void Bind(int id,string suffix,int length,int shift)
        {
            if (_entries.ContainsKey(id)) return;
            var edits=new List<Gap>();
            foreach (var gap in shared)
            {
                var copy=new Gap(this,id,PathFor(suffix),length,gap.Anchor,
                    gap.Show+shift,gap.Hide+shift,gap.Next+shift);
                var line=gap.Lines[0];
                copy.Lines.Add(new ChapterDescriptions.Line(line.Start+shift,line.Latest+shift,
                    line.Duration,line.Hash,line.Text,line.ReaderText));
                edits.Add(copy);
            }
            _entries.Add(id,edits);
        }
    }

    // The side entrance rejoins the same attack shot. Use its own voice
    // event for the caption edges and the shot offset for the cue.
    private void BindSnowAttack()
    {
        const int id=30103102;
        const string root="/Game/00Main/Maps/LYS/Sequence/InGameCinematic/LS_lys_cpt030_seq010";
        if (_entries.ContainsKey(id) || !_entries.TryGetValue(30103101,out var source)) return;
        var gap=source.FirstOrDefault(g=>g.Asset==root+".LS_lys_cpt030_seq010" &&
            g.Length==16933 && g.Show==1426 && g.Hide==9470 && g.Next==12937);
        if (gap==null || gap.Lines.Count!=1) return;
        var line=gap.Lines[0];
        if (line.Start!=10070 || line.Latest!=10430 || line.Duration!=1466 ||
            line.Hash!="095404bf44138fa068d1c5660942e0fb26b562358090d812d0bb3c042cd7f90e") return;
        var copy=new Gap(this,id,root+"B.LS_lys_cpt030_seq010B",23383,gap.Anchor,8368,16388,19859);
        copy.Lines.Add(new ChapterDescriptions.Line(17037,17397,line.Duration,line.Hash,line.Text,line.ReaderText));
        _entries.Add(id,new List<Gap>{copy});
    }

    // Build 21393610. Only the middle shots of the shorter gate scene
    // match. Its own voice event has a different caption end.
    private void BindGateScene()
    {
        const int target=20110131;
        const string root="/Game/00Main/Maps/HFM02/Sequence/InGameCinematic/LS_HFM02_Cpt100_Seq010_";
        const string path=root+"C.LS_HFM02_Cpt100_Seq010_C";
        if (_entries.ContainsKey(target) || !_entries.TryGetValue(20110121,out var source)) return;
        var gap=source.FirstOrDefault(g=>g.Asset==root+"B.LS_HFM02_Cpt100_Seq010_B" &&
            g.Length==76367 && g.Show==17119 && g.Hide==19007 && g.Next==47882);
        if (gap==null || gap.Lines.Count!=4) return;
        var shared=new Gap(this,target,path,59350,gap.Anchor,17117,18612,47903);
        foreach (var line in gap.Lines)
        {
            bool verified=(line.Start,line.Latest,line.Duration) switch
            {
                (20380,20922,2219) => line.Hash=="7103a08402df67a3c211a0d4ec33731b7ce62b3c518ea69370639b618d9b280b",
                (30760,31302,2829) => line.Hash=="06fa5873cb5edcf47449f8ccee9f134967302023a4e09a93c48437c015cbdbd8",
                (39160,39702,1699) => line.Hash=="2a536693bea266ee9bed42c54158e7a589d5e7ff2e1a7fb6955fad1f7797e620",
                (43410,43952,1409) => line.Hash=="c77f4a91ae61dc81b15478048335f5b98df78d4600aa3a59e7034efdfeb859f5",
                _ => false
            };
            if (!verified) return;
            shared.Lines.Add(line);
        }
        _entries.Add(target,new List<Gap>{shared});
    }

    // These four 21393610 sequences share the opening shots and audio. Their
    // later shots can diverge. Never inherit the full source timeline.
    private void BindSharedShots()
    {
        const int length = 73650;
        const string root = "/Game/00Main/Maps/BYS/Sequence/InGameCinematic/";
        const string source = root + "LS_bys_cpt050_seq015.LS_bys_cpt050_seq015";
        if (!_entries.TryGetValue(90005015,out var gaps)) return;
        var head = gaps[0];
        if (!head.LeadIn || head.Asset!=source || head.Length!=length || head.Next!=35699 ||
            head.Lines.Count<2) return;
        var slide = head.Lines[0];
        var crown = head.Lines[1];
        if (slide.Start!=15682 || slide.Duration!=2159 ||
            slide.Hash!="4fd8a21f9ef0bbb79baae3c98994cf67ac6de917e1b07af86253771f217db703" ||
            crown.Start!=22112 || crown.Duration!=2229 ||
            crown.Hash!="0388ccfe69a7d50e20855dad32ab3c313f44d0f7abec6c539b52d3ef0da5c791") return;

        Add(90005016,"LS_bys_cpt050_seq016");
        Add(90005017,"LS_bys_cpt050_seq017");
        Add(90005018,"LS_bys_cpt050_seq018");

        void Add(int id,string name)
        {
            if (_entries.ContainsKey(id)) return;
            var gap = new Gap(this,id,root+name+"."+name,length,"",0,0,29200);
            foreach (var line in new[]{slide,crown})
                gap.Lines.Add(new ChapterDescriptions.Line(line.Start,line.Start+370,line.Duration,
                    line.Hash,line.Text,line.ReaderText));
            _entries.Add(id,new List<Gap>{gap});
        }
    }

    // Build 21393610. The rhino and mantis openings use these exact
    // sections. The deer cut trims 550 ms from a separate edit with
    // the same rise animation. Only describe the shared movement.
    private void BindLandings()
    {
        const string root = "/Game/00Main/Maps/BYS/Sequence/InGameCinematic/";
        if (!_entries.TryGetValue(90003011,out var source)) return;
        var head = source[0];
        if (!head.LeadIn || head.Length!=49850 || head.Next!=17950 ||
            head.Asset!=root+"LS_bys_cpt030_seq011.LS_bys_cpt030_seq011") return;
        var line = head.Lines.FirstOrDefault(x=>x.Start==2489);
        if (line==null || line.Latest!=2854 || line.Duration!=1496 ||
            line.Hash!="e2c793db8fa5855eebe1bff39573369c803f0a82ec96cbf65bf173cc8a5ba383") return;

        Add(90008000,"xiniu");
        Add(90008001,"xuelu");
        Add(90008002,"tanglang");

        void Add(int id,string suffix)
        {
            if (_entries.ContainsKey(id)) return;
            string name = "LS_bys_xiayun_"+suffix;
            var gap = new Gap(this,id,root+name+"."+name,7233,"",0,0,6400);
            gap.Lines.Add(new ChapterDescriptions.Line(2722,3087,line.Duration,
                line.Hash,line.Text,line.ReaderText));
            _entries.Add(id,new List<Gap>{gap});
        }
    }

    // Build 21393610. The short edits skip the descent. Thirteen cut pairs
    // differ by 4050 ms and four by 3716-3717 ms. Only the shots below
    // share the camera and staging. Do not copy the title or the first shot.
    private void BindShortEncounters()
    {
        Bind(90003011,49850,17950,90003010,45800,13900,"030",4050,
            (11180,2779,"d333aef2a1d916be9eb7b96401bb1618052cb2e2e1dabb9d7712a10d6f42d620"));
        Bind(90006032,39717,38500,90006030,35417,26500,"040",3717,
            (9160,2939,"2f415173756484d1d2e3f1daa17dbae764a755a4a2d40fa5a9274917210545a7"),
            (20110,2879,"b815397884680242dc4d899d729e14f587e595a1489233e07cad78fe61f98981"),
            (27060,1439,"5a6adddf3f5149ddbf78dd44b10b55a76285866bf81612c55a914730147f2401"));

        void Bind(int source,int length,int limit,int target,int targetLength,int targetLimit,
                  string chapter,int trim,params (int Start,int Duration,string Hash)[] shots)
        {
            const string root = "/Game/00Main/Maps/BYS/Sequence/InGameCinematic/";
            string name = "LS_bys_cpt"+chapter+"_seq01";
            string Asset(int edit) => root+name+edit+"."+name+edit;
            if (_entries.ContainsKey(target) || !_entries.TryGetValue(source,out var gaps)) return;
            var head = gaps[0];
            if (!head.LeadIn || head.Asset!=Asset(1) || head.Length!=length || head.Next!=limit) return;
            var gap = new Gap(this,target,Asset(0),targetLength,"",0,0,targetLimit);
            foreach (var shot in shots)
            {
                var line = head.Lines.FirstOrDefault(x=>x.Start==shot.Start);
                if (line==null || line.Hash!=shot.Hash || line.Duration!=shot.Duration ||
                    line.Latest!=shot.Start+370 || line.Latest-trim+line.Duration+440>targetLimit) return;
                gap.Lines.Add(new ChapterDescriptions.Line(line.Start-trim,line.Latest-trim,
                    line.Duration,line.Hash,line.Text,line.ReaderText));
            }
            var edits=new List<Gap>{gap};
            _entries.Add(target,edits);

            // The charge uses the same shot, but the short edit has its own
            // voice event. Its caption edges do not follow the camera trim.
            if (source!=90003011 || gaps.Count!=2) return;
            var tail=gaps[1];
            if (!tail.Tail || tail.Anchor!="呆子别碰" || tail.Show!=18211 || tail.Hide!=19457 ||
                tail.Lines.Count!=1) return;
            var charge=tail.Lines[0];
            if (charge.Start!=24280 || charge.Latest!=24700 || charge.Duration!=1496 ||
                charge.Hash!="fc5f528e27da4361d4a6d47e80c3613b89981b9af9a8c6b8e271f43a9f737ad1") return;
            var shortTail=new Gap(this,target,gap.Asset,targetLength,tail.Anchor,14162,15479,targetLength);
            shortTail.Lines.Add(new ChapterDescriptions.Line(20230,20650,charge.Duration,
                charge.Hash,charge.Text,charge.ReaderText));
            edits.Add(shortTail);
        }
    }

    // Build 21393610. Both edits use the same opening camera, character
    // animation and sound. Later sections have different actor bindings.
    private void BindPoolOpening()
    {
        const string source="/Game/00Main/Maps/HYS01/Sequence/InGameCinematic/LS_hys_cpt070_seq020.LS_hys_cpt070_seq020";
        const string target="/Game/00Main/Maps/BossRush/HYS_yyy/Sequence/LS_hys_cpt070_seq020_br.LS_hys_cpt070_seq020_br";
        if (_entries.ContainsKey(50907201) || !_entries.TryGetValue(50107201,out var gaps)) return;
        var head=gaps[0];
        if (!head.LeadIn || head.Asset!=source || head.Length!=61217 ||
            head.Next!=7316 || head.Lines.Count!=1) return;
        var line=head.Lines[0];
        if (line.Start!=4466 || line.Latest!=4783 || line.Duration!=1169 ||
            line.Hash!="aea8b38c43cd4a78401d2e05eb317f5064ac802ce35bc89f74573c19bf876e63") return;
        var opening=new Gap(this,50907201,target,61217,"",0,0,7234);
        opening.Lines.Add(line);
        _entries.Add(50907201,new List<Gap>{opening});
    }

    // Build 21393610. The two movie graphs point to the same sequence,
    // but their transforms and endings differ. Require both caption edges
    // in the current instance. Do not inherit an opening or ending.
    private void BindAshFieldCaptions()
    {
        const string path="/Game/00Main/Maps/HYS01/Sequence/InGameCinematic/LS_hys_cpt100_seq010.LS_hys_cpt100_seq010";
        if (_entries.ContainsKey(50110005) || !_entries.TryGetValue(50110101,out var source)) return;
        var selected=new List<Gap>();
        foreach (var gap in source)
        {
            if (gap.Asset!=path || gap.Length!=212350 || gap.Lines.Count!=1) continue;
            var line=gap.Lines[0];
            bool verified=(gap.Show,gap.Hide,gap.Next,line.Start,line.Latest,line.Duration) switch
            {
                (116390,118982,123629,119985,120410,1939) =>
                    line.Hash=="b0f255bf1bcbec813e75267ad65e41cf2ee96d64d6758941c3b79b08d8e28fcb",
                (133528,139361,143279,140862,140994,1096) =>
                    line.Hash=="33e39405bcbb813cb6a9806550cb7cf74ad79b62df5590237699efbda26fac1c",
                _ => false
            };
            if (!verified) continue;
            var copy=new Gap(this,50110005,path,gap.Length,gap.Anchor,gap.Show,gap.Hide,gap.Next);
            copy.Lines.Add(line);
            selected.Add(copy);
        }
        if (selected.Count>0) _entries.Add(50110005,selected);
    }

    // The last caption crosses a slowdown. Only the slower player clock
    // leaves room for the second line. Preserve the older one-line timing.
    private void BindPineCaption()
    {
        const string path="/Game/00Main/Maps/LYS/Sequence/InGameCinematic/LS_lys_cpt010_seq035.LS_lys_cpt010_seq035";
        if (!_entries.TryGetValue(30101351,out var entries)) return;
        var tail=entries.Last();
        if (tail.Asset!=path || tail.Length!=26883 || !tail.Tail || tail.Show!=13056 ||
            tail.Hide!=19144 || tail.Lines.Count!=2) return;
        var pine=tail.Lines[0];
        if (pine.Start!=20370 || pine.Latest!=20580 || pine.Duration!=2216 ||
            pine.Hash!="a7283432b7e5742d6087db1438444fc6068a6917eea471f1a3f9a4db6c9dce5a") return;
        var normal=new Gap(this,30101351,path,tail.Length,tail.Anchor,13056,19263,tail.Length);
        normal.Lines.Add(new ChapterDescriptions.Line(20796,21006,pine.Duration,pine.Hash,pine.Text,pine.ReaderText));
        tail.RateVariant=normal;
    }

    // Build 21393610. Audio markers use elapsed time. For these specific
    // shots the sequence player slows down before or during a caption.
    // Keep the original route and pair. Never extrapolate across a branch.
    private void BindRateVariants()
    {
        Bind(10113201,"HFS01","LS_hfs_cpt130_seq020",151233,900,
             (27064,30257,56751), (122406,128081,151233));
        Bind(30103302,"LYS","LS_lys_cpt030_seq030_new",164933,969,(85808,92389,132120));
        Bind(30103401,"LYS","LS_lys_cpt030_seq040",168333,1661,
             (118816,121067,127202), (127202,128096,140716));
        Bind(40103101,"PSD01","LS_psd_cpt030_seq010",303650,267,
             (39991,42372,51035), (240257,242498,259678),
             (261832,266754,279987), (292829,294584,303650));
        Bind(90003020,"BYS","LS_bys_cpt030_seq020",71517,929,(60988,65770,71517));
        Bind(90007010,"BYS","LS_bys_cpt070_seq010",162383,2309,
             (59348,69242,96739), (110549,117159,123567), (136745,140327,162383));
        Bind(50107201,"HYS01","LS_hys_cpt070_seq020",61217,469,(28097,30128,61217));
        Bind(50110101,"HYS01","LS_hys_cpt100_seq010",212350,5273,(175104,177259,212350));

        void Bind(int id,string map,string name,int length,int offset,
                  params (int Show,int Hide,int Next)[] pairs)
        {
            if (!_entries.TryGetValue(id,out var gaps)) return;
            string path=$"/Game/00Main/Maps/{map}/Sequence/InGameCinematic/{name}.{name}";
            foreach (var gap in gaps)
            {
                if (gap.Asset!=path || gap.Length!=length || gap.Tail!=_edges ||
                    !pairs.Contains((gap.Show,gap.Hide,gap.Next))) continue;
                // The pool caption and first line precede a second slowdown.
                // Apply the later offset only to the two reviewed windows.
                bool pool=id==50107201;
                if (pool && (gap.Lines.Count!=3 ||
                    (gap.Lines[0].Start,gap.Lines[0].Latest)!=(33910,34195) ||
                    (gap.Lines[1].Start,gap.Lines[1].Latest)!=(50530,50775) ||
                    (gap.Lines[2].Start,gap.Lines[2].Latest)!=(55410,55485))) continue;
                bool crossing=id==50110101;
                bool beforeRamp=id==90007010 && gap.Show==59348;
                // This caption begins at normal speed and ends inside the ramp.
                // The first cue is still slowed. Later cues have a fixed offset.
                if (crossing && (gap.Lines.Count!=3 || gap.Lines[0].Start!=178654 ||
                    gap.Lines[0].Latest!=178792 || gap.Lines[0].Duration!=1719 ||
                    gap.Lines[0].Hash!="979bbf71cab5c40fcca76b3c40fa2c2ef12d6c79b1c0ca6dd5a6ceb191063a4f"))
                    continue;
                var variant=new Gap(this,id,path,length,gap.Anchor,
                    crossing || beforeRamp ? gap.Show : gap.Show-offset,
                    crossing ? 176609 : beforeRamp ? 69158 : gap.Hide-offset,
                    gap.Tail ? length : gap.Next-offset);
                foreach (var line in gap.Lines)
                {
                    bool slowed=crossing && line==gap.Lines[0];
                    int lineOffset=pool && line!=gap.Lines[0] ? 3106 : offset;
                    int start=slowed ? 176830 : line.Start-lineOffset;
                    int latest=slowed ? 176913 : line.Latest-lineOffset;
                    // The checked slow window starts 1.41 s after caption hide.
                    // No other line uses this smaller player-time separation.
                    if ((!slowed && start<variant.Hide+440) || latest+line.Duration+440>variant.Next ||
                        (variant.Lines.LastOrDefault() is { } prev && prev.Latest+prev.Duration+200>start))
                        break;
                    variant.Lines.Add(new ChapterDescriptions.Line(start,latest,line.Duration,
                        line.Hash,line.Text,line.ReaderText));
                }
                if (variant.Lines.Count==gap.Lines.Count) gap.RateVariant=variant;
            }
        }
    }

    // Reject the optional catalog as a unit on conflict. Leave prior narration intact.
    internal void CheckAgainst(ChapterGaps? prior, ChapterDescriptions? fixedTracks)
    {
        foreach (var entry in _entries)
        {
            if (fixedTracks?.Contains("start",entry.Key)==true)
                throw new InvalidDataException("Edge overlaps fixed track");
            if (prior==null || !prior._entries.TryGetValue(entry.Key,out var existing)) continue;
            foreach (var edge in entry.Value)
                if (existing[0].Asset!=edge.Asset || existing[0].Length!=edge.Length ||
                    (edge.LeadIn ? edge.Next>existing[0].Show : !edge.Tail || edge.Show<existing.Last().Next))
                    throw new InvalidDataException("Edge conflicts with gap catalog");
        }
    }

    internal ChapterDescriptions.Playback? Begin(int id,string asset,int length,int ms)
    {
        if (ms<0 || ms>300 || !_entries.TryGetValue(id,out var list)) return null;
        var head=list[0];
        return head.LeadIn && head.Asset==asset && head.Length==length
            ? new ChapterDescriptions.Playback(_folder,head.Lines) : null;
    }

    internal Gap? Match(int id,string asset,int length,string anchor,int ms,int consumed)
    {
        if (!_entries.TryGetValue(id,out var gaps)) return null;
        return gaps.FirstOrDefault(g=>!g.LeadIn && g.Asset==asset && g.Length==length && g.Anchor==anchor &&
            g.Hide>consumed && (Math.Abs(ms-g.Show)<=MaxDrift ||
                (g.RateVariant is { } rate && Math.Abs(ms-rate.Show)<=MaxDrift) ||
                (g.Observed is { } live && Math.Abs(ms-live.Show)<=MaxDrift)));
    }

    internal ChapterDescriptions.Playback? Open(Gap gap,int shownAt,int hiddenAt)
    {
        if (gap.LeadIn || shownAt<0 || shownAt>=hiddenAt) return null;
        bool Aligned(int show,int hide) => Math.Abs(shownAt-show)<=MaxDrift &&
            Math.Abs(hiddenAt-hide)<=MaxDrift && Math.Abs((hiddenAt-hide)-(shownAt-show))<=80;
        // Match returns the original gap so both pairs share its consumed
        // marker. Select cue positions only after validating both live edges.
        // The 90007010 caption begins before the ramp. Its two possible
        // end positions differ by 84 ms. If both fit, compare caption spans.
        int SpanError(Gap g) => Math.Abs((hiddenAt-g.Hide)-(shownAt-g.Show));
        if (gap.RateVariant is { } rate && Aligned(rate.Show,rate.Hide))
        {
            bool original=Aligned(gap.Show,gap.Hide);
            // Equal evidence for two different clocks can move a cue by
            // over two seconds. Wait for the next caption in that case.
            if (original && SpanError(rate)==SpanError(gap)) return null;
            if (!original || SpanError(rate)<SpanError(gap)) gap=rate;
        }
        int shift=hiddenAt-gap.Hide, next=gap.Next;
        bool intersect=_edges;
        if (!Aligned(gap.Show,gap.Hide))
        {
            if (gap.Observed is not { } live || !Aligned(live.Show,live.Hide)) return null;
            // Correct only residual drift. Moving the picture by the full subtitle
            // difference could describe the sparks before they become visible.
            shift=hiddenAt-live.Hide;
            next=live.Next;
            intersect=true;
        }
        var lines=new List<ChapterDescriptions.Line>();
        foreach (var row in gap.Lines)
        {
            // Align to the actual end of the caption. Keep the earlier deadline
            // if this end was late, so a correction cannot eat into the next line.
            int start=row.Start+shift;
            int latest=Math.Min(row.Latest+shift,next-440-row.Duration);
            if (intersect)
            {
                start=Math.Max(start,row.Start);
                latest=Math.Min(latest,row.Latest);
            }
            if (latest>=start)
                lines.Add(new ChapterDescriptions.Line(start,latest,row.Duration,row.Hash,row.Text,row.ReaderText));
        }
        return lines.Count==0 ? null : new ChapterDescriptions.Playback(_folder,lines);
    }
}
