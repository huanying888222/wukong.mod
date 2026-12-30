using System;
using System.Collections.Generic;
using WkAccess.Core.Exploration;
using WkAccess.Core.Interface;

namespace WkAccess.Core.Navigation;

public sealed class DirectionText
{
    private readonly IReadOnlyDictionary<string, string> _text;
    private readonly string[] _compass, _relative;

    public DirectionText(IReadOnlyDictionary<string, string> text)
    {
        _text = text;
        _compass = Sectors("navigation.compass");
        _relative = Sectors("navigation.relative");
    }

    private string[] Sectors(string key)
    {
        var words = _text[key].Split('|');
        if (words.Length != 8 || Array.Exists(words, string.IsNullOrWhiteSpace))
            throw new ArgumentException(key);
        return words;
    }

    private string Sector(double? degrees, string[] words) =>
        degrees is double angle && WorldPoint.Finite(angle)
            ? words[(int)Math.Floor(((angle % 360 + 360 + 22.5) % 360) / 45)]
            : _text["navigation.unknown"];

    public string Facing(double actorYaw) => Sector(actorYaw, _compass);

    public string Relative(WorldPoint player, WorldPoint next, double cameraYaw) =>
        Sector(player.BearingTo(next, cameraYaw), _relative);

    public string? Direct(WorldPoint player, WorldPoint target, double cameraYaw) =>
        player.BearingTo(target, cameraYaw) is double angle && WorldPoint.Finite(angle) &&
        WorldPoint.Finite(player.DistanceTo(target))
            ? string.Format(_text["route.direct"], Sector(angle, _relative), player.DistanceTo(target)) : null;

    // Sonar follows the adjacent checked sample. ToNext can be several samples away at a bend.
    public string? Heading(RouteFollower? route, WorldPoint feet, double cameraYaw)
    {
        if (route is not { NextSample: WorldPoint sample, Replan: false, UnsafeStep: false } ||
            feet.BearingTo(sample, cameraYaw) is not double bearing) return null;
        double distance = feet.DistanceTo(sample);
        return WorldPoint.Finite(distance)
            ? string.Format(_text["route.heading"], Sector(bearing, _relative), distance) : null;
    }

    public string? Progress(RouteFollower? route, string target, WorldPoint player, double cameraYaw,
        WorldPoint? destination = null, bool leg = false)
    {
        if (route is not { Next: WorldPoint next, ToNext: double to, Remaining: double left }) return null;
        string turn = route.NextTurn() is { } bend
            ? string.Format(_text[bend.Cue == RouteCue.Left ? "route.turnLeft" : "route.turnRight"], bend.Distance)
            : "";
        if (destination is WorldPoint goal && goal.Valid)
            target = string.Format(_text["route.direction"], target, Target(player, goal));
        return string.Format(_text["route.status"], target, Relative(player, route.NextSample ?? next, cameraYaw),
            to, left, turn, string.Format(_text[leg ? "route.statusLeg" : "route.statusTotal"], route.Total));
    }

    // A second interrupting Tolk request in the same frame would cut off the first.
    internal string? RouteNotice(RouteFollower route, WorldPoint feet, double yaw, bool leg,
        string? newTarget, bool jump, string? edge = null)
    {
        string? action = null;
        if (jump && route.JumpLanding is WorldPoint landing)
            action = string.Format(_text["route.jumpHere"], Relative(feet, landing, yaw), feet.DistanceTo(landing));
        else if (jump && route.ToJump is double distance)
            action = string.Format(_text["route.jumpSoon"], distance);
        string? length = newTarget == null ? null :
            string.Format(_text[leg ? "route.legLength" : "route.totalLength"], newTarget, route.Total);
        if (edge == null && action == null && length == null) return null;
        return FocusReader.JoinFields(_text["speech.fieldSeparator"], edge, action, length);
    }

    public string Target(WorldPoint player, WorldPoint target, string? distance = null)
    {
        double height = target.Z - player.Z;
        if (!player.Valid || !target.Valid || !WorldPoint.Finite(height)) return _text["navigation.unknown"];
        double? bearing = player.BearingTo(target, 0);
        double metres = Math.Round(Math.Abs(height), 1, MidpointRounding.AwayFromZero);
        string? compass = bearing.HasValue || metres == 0 ? Sector(bearing, _compass) : null;
        string? vertical = metres == 0 ? null :
            string.Format(_text[height > 0 ? "navigation.above" : "navigation.below"], metres);
        return FocusReader.JoinFields(_text["speech.fieldSeparator"], compass, distance, vertical);
    }

    internal string Slope(Grade grade) => _text[grade == Grade.Up ? "navigation.uphill" : "navigation.downhill"];
}
