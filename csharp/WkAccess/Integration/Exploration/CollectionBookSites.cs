using System;
using System.Collections.Generic;
using System.Linq;
using WkAccess.Core.Interface;

namespace WkAccess.Core.Exploration;

public sealed partial class CollectionBook
{
    private readonly Dictionary<string,CollectionSource[]> _surveySources=new();

    private bool IsDetailed(CollectionItem item) => _facts.Surveyed &&
        item.Kind is CollectionKind.Material or CollectionKind.Trinket or CollectionKind.Wine or CollectionKind.Soak;

    // Chapter, area and discovery filters only narrow what is shown. They never
    // establish that all of an item's sites in other chapters have been cleared.
    private bool? Finished(CollectionItem item) => IsDetailed(item) && item.Kind == CollectionKind.Material
        ? _facts.MaterialComplete(item, SurveySources(item)) : _facts.Inspect(item).Done;

    private string Near(int map,string id)
    {
        if (!_facts.Surveyed || CollectionEvidence.Place(map,id) is not { Name.Length:>0 } place) return "";
        return string.Format(_text["collect.near"],place.Name);
    }

    private string ContainerLine(CollectionItem row,string title,CollectState fact)
    {
        string area=Near(row.Anchor.MapId,row.Id);
        string? guard=null;
        if (CollectionEvidence.Guardians.TryGetValue(row.Id,out var boss))
        {
            var dead=_facts.Killed(boss.Map,boss.Code);
            guard=string.Format(_text[dead switch
            {
                true=>"collect.guardian.dead",false=>"collect.guardian.alive",null=>"collect.guardian.unknown"
            }],boss.Name);
        }
        string state=guard==null
            ? _text[fact.Done switch {true=>"collect.chest.open", false=>"collect.chest.closed",null=>"story.unknown"}]
            : _text[fact.Done switch {true=>"collect.chest.done",false=>"collect.chest.pending",null=>"collect.chest.unknown"}];
        var metres=_facts.Distance(row.Anchor.MapId,row.Id);
        return FocusReader.Join(title,area,guard,state,
            double.IsInfinity(metres) ? null : string.Format(_text["collect.airDistance"],metres));
    }

    private string StockLabel(CollectionItem row,string title,CollectState state)
    {
        if (row.RequiresCopies && state.Count is long n)
            return string.Format(_text[n<row.Cap ? "collect.copyCount" : "collect.copyFull"],title,n,Math.Max(0,row.Cap-n));
        if (row.Kind==CollectionKind.Chest && _facts.Surveyed) return ContainerLine(row,title,state);
        string caption=_text[Finished(row) switch {true=>"story.complete",false=>"story.incomplete",null=>"story.unknown"}];
        string count=state.Count.HasValue ? string.Format(_text["collect.count"],state.Count.Value) :
            row.Kind is CollectionKind.Meditation or CollectionKind.Chest or CollectionKind.Transformation or CollectionKind.Harvest ?
                "" : _text["collect.unknownStock"];
        return FocusReader.Join(title,caption,count,
            _facts.HasPendingDrop(row) && state.Done==true ? _text["collect.spiritDuplicate"] : null);
    }

    private CollectionSource Store(CollectionEvidence e)
    {
        int shop=e.Number;
        string id=FormattableString.Invariant($"store:{shop}:{e.Code}");
        string name=_text[shop switch {2501=>"collect.store.monkey",2503=>"collect.store.stone",_=>"collect.store.temple"}];
        var area=CollectionEvidence.Maps[e.Map];
        if (shop is 2501 or 2503)
        {
            var key=shop==2503 ? "c2-collect-stone-man" :
                _facts.CurrentMap==31 || _facts.Quests.ContainsKey(1313005) ||
                _facts.Quests.TryGetValue(3014005,out bool scroll) && scroll
                    ? "c4-collect-shops" : "c1-collect-monkey";
            var npc=StoryCatalog.Default.Stations.First(s=>s.Id==key);
            var activation=e.Stage switch
            {
                2501=>"collect.store.first", 250102=>"collect.store.clear2", 250103=>"collect.store.clear3",
                250104=>"collect.store.clear4",250105=>"collect.store.clear5",_=>null
            };
            string location=CollectionEvidence.Maps[npc.MapId].Name;
            return new CollectionSource(null,new StoryStation(id,CollectionEvidence.Maps[npc.MapId].Code,name,npc.Objective!),
                FocusReader.Join(location,activation==null ? null : _text[activation]),e);
        }
        var known=CollectionEvidence.Shrines[e.Map].FirstOrDefault(p=>_facts.Shrines.Contains(p.Number));
        var target=new StoryStation(id,area.Code,"collect",e.Map,known?.Number??0,
            FocusReader.Join(name,known?.Name),"",anchorOnly:true);
        return new CollectionSource(null,target,area.Name,e);
    }

    private CollectionSource[] SurveySources(CollectionItem row)
    {
        if (_surveySources.TryGetValue(row.Key,out var cached)) return cached;
        var candidates=new List<CollectionSource>();
        foreach (var e in CollectionEvidence.Sources[row.Key])
        {
            var map=CollectionEvidence.Maps[e.Map];
            if (e.Kind==EvidenceKind.Store)
            {
                candidates.Add(Store(e));
                continue;
            }
            if (e.Kind==EvidenceKind.Chest)
            {
                if (_catalog.Find("collection:Chest:"+e.Identity) is { } chest)
                    candidates.Add(new CollectionSource(chest,chest.Anchor,chest.Region,e));
                continue;
            }
            var kind=e.Kind switch {EvidenceKind.Jar=>ObjectiveKind.Destructible,
                EvidenceKind.TaskUnit=>ObjectiveKind.Unit,_=>ObjectiveKind.Scene};
            var objective=new MapObjective(kind,e.Map,e.Identity,e.Kind==EvidenceKind.Jar?_text["collect.jar"]:e.Name,
                sourceBattleId:e.Kind==EvidenceKind.Actor ? e.Code : 0);
            candidates.Add(new CollectionSource(null,new StoryStation(map.Code,map.Name,objective),map.Name,e));
        }
        // Keep conditional source notes and garden or vine locations from the base catalog.
        candidates.AddRange(_catalog.Sources(row));
        if (row.Anchor.Objective!=null && candidates.Count==0)
            candidates.Add(new CollectionSource(row.Kind==CollectionKind.Wine || row.Cap==1 ? row : null,row.Anchor,row.Region));

        var result=new List<CollectionSource>();
        var seen=new HashSet<(int,string)>();
        foreach (var s in candidates)
        {
            var dest=s.Target;
            string id=s.Evidence?.Kind==EvidenceKind.Store ? dest.Id : dest.Objective?.Identity ?? dest.Id;
            if (seen.Add((dest.MapId,id))) result.Add(s);
        }
        return _surveySources[row.Key]=result.OrderBy(s=>_facts.SourceStatus(s) switch {false=>0,null=>1,true=>2})
            .ThenBy(s=>!s.Target.CanRoute).ThenBy(s=>s.Target.MapId!=_facts.CurrentMap)
            .ThenBy(s=>_facts.Distance(s.Target.MapId,s.Target.Objective?.Identity??s.Target.Id))
            .ThenBy(s=>s.Target.Chapter).ThenBy(s=>s.Target.MapId).ToArray();
    }

    private string SiteLine(CollectionSource source)
    {
        var target=source.Target;
        var e=source.Evidence;
        bool? status=_facts.SourceStatus(source);
        string label=_text[status switch {true=>"collect.source.done",false=>"collect.source.pending",null=>"collect.source.uncertain"}];
        string? detail=null;
        if (e?.Kind==EvidenceKind.Store)
        {
            if (_facts.Stock.TryGetValue((e.Number,e.Code),out int remaining))
                label=remaining==0 ? _text["collect.store.done"] : string.Format(_text["collect.store.pending"],remaining);
        }
        else if (source.Item is { Kind:CollectionKind.Chest } chest)
            label=ContainerLine(chest,"",_facts.Inspect(chest));
        else
        {
            if (status is bool done)
                label=e?.Kind switch
                {
                    EvidenceKind.Jar=>_text[done?"collect.jar.done":"collect.jar.pending"],
                    EvidenceKind.Actor=>_text[done?"collect.enemy.done":"collect.enemy.pending"],
                    _ when source.Item?.Kind==CollectionKind.Harvest=>_text[done?"collect.vine.done":"collect.vine.pending"],
                    _=>label
                };
            if (target.Objective is { } objective) detail=Near(target.MapId,objective.Identity);
        }
        string header=string.Format(_text["collect.sources.line"],Selected!.Name,target.Chapter,source.Region,
            e?.Kind==EvidenceKind.Store ? target.Name : target.Objective?.Name ?? target.Name,
            _index[(int)Page.Source]+1,_sources.Length);
        return FocusReader.Join(header,detail,label,e is {Kind:EvidenceKind.Actor or EvidenceKind.Chest,Stage:1}
            ? _text["collect.source.conditional"] : null,
            e?.Kind==EvidenceKind.Jar && status!=true ? _text["collect.source.manual"] : null);
    }
}
