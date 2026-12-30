using System;
using System.Collections.Generic;
using System.Reflection;
using b1;
using b1.Plugins.GSInput;
using b1.UI;
using B1UI;
using B1UI.GSUI;
using UnrealEngine.Runtime;
using UnrealEngine.UMG;
using WkAccess.Core.Exploration;
using WkAccess.Core.Interface;
using WkAccess.Core.Runtime;
using WkAccess.Speech;

using static WkAccess.Exploration.WorldTargetReaderData;

namespace WkAccess.Exploration;

/// <summary>Observe the native map only. Never click symbols, switch pins, focus an entry or start teleportation.</summary>
internal sealed class AtlasReader : IDisposable
{
    private readonly RouteContext _reader;
    private readonly RuntimeDiagnostics _errors;
    private AtlasState? _speech;
    private UIMap? _page;
    private object? _visit;
    private bool _disposed, _allowed;
    private static readonly MethodInfo? AreaConfig = typeof(GameDBRuntime).GetMethod("GetMapAreaConfigDescBySpriteId",
        new[] { typeof(int), typeof(int) });
    private static readonly MethodInfo? AreaDesc = typeof(GameDBRuntime).GetMethod("GetFUStRebirthAreaDesc",
        new[] { typeof(int) });
    private static readonly MethodInfo? AtlasConfig = typeof(GameDBRuntime).GetMethod("GetMapAtlasConfigDesc",
        new[] { typeof(int) });

    public AtlasReader(RouteContext reader, RuntimeDiagnostics errors) => (_reader, _errors) = (reader, errors);

    private static bool Shown(object? widget) => A11yMod.NativeUI.StartupWidgets.Visible(widget);

    private static string Area(DS_IBPC_GeoInfoData? geo, int sprite, int area)
    {
        if (area <= 0 || sprite <= 0 || geo?.GetAreaPointGeoInfoList() is not { } areas) return "";
        foreach (var item in areas)
        {
            if (item == null || item.MapSpriteId != sprite || item.AreaId != area ||
                (int)item.GeoAreaState is not (1 or 2)) continue;
            var config = AreaConfig?.Invoke(null, new object[] { sprite, area });
            if (Value(config, "RebirthPointAreaId") is not int id || id <= 0) return "";
            return Word(Value(AreaDesc?.Invoke(null, new object[] { id }), "Name") as string);
        }
        return "";
    }

    private static (List<int>? Saved, int[]? Displayed) Pins(DSMapWidget map, DS_IBPC_GeoInfoData? geo, int sprite)
    {
        // PinCount spans all maps. ShowPinCount applies to this sprite. The placement preview uses ID 9999999.
        if (geo?.GetCustomGeoInfoList() is not { } saved || saved.Count != map.PinCount.Value) return default;
        var ids = new List<int>();
        foreach (var point in saved)
        {
            if (point == null) return default;
            if (point.MapId == sprite) ids.Add(point.Id);
        }
        if (ids.Count != map.ShowPinCount.Value) return default;
        var displayed = new int[ids.Count];
        for (int i = 0; i < ids.Count; i++)
        {
            if (!map.TryGetCustomSymbol(i, out var pin) || pin == null || pin.MapSymbolType.Value != EMapSymbolType.Pin)
                return default;
            displayed[i] = pin.Id.Value;
        }
        return (ids, displayed);
    }

    private static AtlasMarker? Marker(DSMapSymbol? symbol)
    {
        if (symbol == null || !symbol.IsVisable.Value || symbol.Id.Value == 9999999) return null;
        var kind = symbol.MapSymbolType.Value switch
        {
            EMapSymbolType.RebirthPoint => AtlasSymbol.Shrine,
            EMapSymbolType.Npc => AtlasSymbol.Npc,
            EMapSymbolType.Player => AtlasSymbol.Player,
            EMapSymbolType.Pin => AtlasSymbol.Pin,
            _ => AtlasSymbol.Other
        };
        bool named = symbol.GetCanShowDesc();
        int id = symbol.Id.Value;
        return new AtlasMarker(kind, id, named, named ? symbol.Name.Value?.ToString() : null,
            named && kind == AtlasSymbol.Shrine ? RegionReader.Point(id) : null);
    }

    private static AtlasFrame? Read(UIMap page)
    {
        if (A11yMod.NativeUI.StartupWidgets.Field(page, "DataStore") is not DSMap data || A11yMod.NativeUI.StartupWidgets.Field(page, "MapWidgetDStore") is not DSMapWidget map ||
            data.Teleporting.Value || data.WorkingMapSprite.Value <= 0 ||
            data.WorkingMapSprite.Value != map.MapSpriteId.Value || Shown(A11yMod.NativeUI.StartupWidgets.Field(page, "NoneMapRoot"))) return null;
        int sprite = data.WorkingMapSprite.Value;
        var geo = A11yMod.NativeUI.StartupWidgets.Field(page, "GeoInfoData") as DS_IBPC_GeoInfoData;
        var location = A11yMod.NativeUI.StartupWidgets.Field(page, "MapAreaData") as DS_IBPC_MapAreaData;
        int atlasId = data.SubTabData.ActiveTab.Value?.Id.Value ?? 0;
        string atlas = atlasId > 0 ? Word(Value(AtlasConfig?.Invoke(null, new object[] { atlasId }), "AtlasName") as string) : "";
        string player = Area(geo, location?.CurrentSpriteId?.Value ?? 0, location?.CurrentAreaId?.Value ?? 0);
        string area = Area(geo, sprite, map.SelectedAreaId.Value);
        // A transition can leave an old label on the widget. Both the disclosed ID and displayed name must agree.
        bool disclosed = A11yMod.NativeUI.StartupWidgets.Field(page, "TxtNameArea") is UTextBlock title && Shown(title) &&
            area.Length > 0 && area == FocusReader.Plain(title.GetText());
        var mode = AtlasMode.Browse;
        int index = -1;
        DSMapSymbol? symbol = null;
        if (data.EnterPinMode.Value)
        {
            mode = AtlasMode.PlacePin;
            if (A11yMod.NativeUI.StartupWidgets.Field(page, "MapPinTypeArray") is Array types && page.GetFocusWidgetBtn() is { } button && Shown(button))
                index = Array.IndexOf(types, button);
        }
        else if (data.EnterFocusPinMode.Value)
        {
            mode = AtlasMode.BrowsePins;
            if (map.TryGetCustomSymbol(data.FocusPinIdx.Value, out symbol)) index = data.FocusPinIdx.Value;
        }
        else if (data.ShowRebirthPointGroupList.Value)
        {
            if (data.FocusRebirthPointId.Value > 0)
                symbol = map.GetMapSymbol(DSMapSymbol.CalGuid(EMapSymbolType.RebirthPoint, data.FocusRebirthPointId.Value));
        }
        else if (map.GetMapSymbol(map.MapFocusGuid.Value) is { } focus && focus.IsFocused.Value) symbol = focus;
        var pins = Pins(map, geo, sprite);
        return new AtlasFrame(sprite, atlas, player, area, disclosed, Marker(symbol), mode, index, pins.Saved, pins.Displayed);
    }

    public void Tick(bool canRead)
    {
        if (_disposed || !FThreading.IsInGameThread()) return;
        if (!canRead)
        {
            if (_allowed) Clear();
            return;
        }
        _allowed = true;
        Refresh(false, false);
    }

    private bool Refresh(bool repeat, bool walk)
    {
        if (_disposed || !_allowed || !FThreading.IsInGameThread()) return false;
        try
        {
            if (!_reader.Ready || _reader.Labels is not { } labels || !UGSE_InputFuncLib.IsAppActive() ||
                GSG.UIMgr?.GetStackTopUIPage() is not UIMap page || !page.IsShowing.Value ||
                !page.IsActiveShowing() || !Shown(page.GetRootUserWidget()))
            {
                if (_page != null) Close();
                return false;
            }
            if (!ReferenceEquals(page, _page))
            {
                Close();
                _page = page;
                _visit = _reader.Stations?.Visit;
                _speech = new AtlasState(labels, _reader.Post);
            }
            if (Read(page) is not { } frame)
            {
                _speech!.Clear();
                return false;
            }
            // A single key edge has one result. Navigation never emits a cursor description first.
            return walk ? _speech!.Navigate(frame, _reader.Stations, _visit) : _speech!.Update(frame, repeat);
        }
        catch (Exception error) { _errors.Fault("atlas.read", error); Close(); return false; }
    }

    public bool Describe() => Refresh(true, false);
    public bool Navigate() => Refresh(false, true);

    private void Close()
    {
        _speech?.Clear();
        _speech = null;
        _visit = null;
        _page = null;
    }

    public void Clear()
    {
        Close();
        _allowed = false;
    }

    public void Dispose()
    {
        _disposed = true;
        Clear();
    }
}
