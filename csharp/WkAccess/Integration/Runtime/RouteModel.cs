namespace WkAccess.Core.Input
{
    public enum RouteAction { First, Last, Previous, Next, Left, Right, Confirm, Back, Details, LookUp, LookDown, LookLeft, LookRight, Recenter, FaceTarget }
    public enum RouteProgress { Unknown, OnRoute, ClearlyOffRoute, VerifiedArrival }
}
namespace WkAccess.Core.Settings
{
    public enum VolumeGroup { ScanEnemy, ScanBuilding, ScanObject, NearTarget, Turn, Arrival, RouteStart, RouteFail, OffRoute }
}
