using System;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;
using WkAccess.Core.Exploration;

namespace WkAccess.Exploration;

internal sealed partial class NativeWalkQuery
{
    private sealed partial class Body
    {
        public string StepFailure { get; private set; } = "";
        public WalkBlock StepBlock { get; private set; }

        public bool TryStep(Pose previous, FVector seed, out Pose pose, bool survey = false, bool split = false)
        {
            StepBlock = WalkBlock.None;
            StepFailure = "未探到可走地面";
            if (!Floor(seed, Step, Ignore, out pose, survey)) return false;
            StepFailure = "角色站位缺少原生支撑";
            if (!Supported(pose.Centre)) return false;
            double rise = Math.Abs(pose.Floor.Z - previous.Floor.Z);
            StepFailure = "地面高差超过跨步上限";
            if (!(rise <= Step)) return false;
            if (Clear(previous.Centre, pose.Centre, out var hit)) return true;
            StepFailure = "胶囊初始重叠或碰撞未确认";
            if (hit.StartPenetrating || !hit.BlockingHit) return false;
            StepFailure = "跨步高度或导航通行条件未通过";
            if (rise > Math.Min(Step,30) || !NavClear(previous.Floor,pose.Floor)) return false;
            if (rise < 1)
            {
                StepBlock = WalkBlock.Capsule;
                StepFailure = "角色胶囊通行受阻";
                return false;
            }
            // CharacterMovement.StepUp uses a full up/across/down envelope.
            double top = Math.Max(previous.Centre.Z,pose.Centre.Z) + Skin;
            var a = previous.Centre + Up(top-previous.Centre.Z);
            var b = pose.Centre + Up(top-pose.Centre.Z);
            StepFailure = "跨阶起点上方受阻";
            if (Clear(previous.Centre,a,out hit))
            {
                StepFailure = "跨阶水平通行受阻";
                if (Clear(a,b,out hit))
                {
                    StepFailure = "跨阶终点下降受阻";
                    if (Clear(b,pose.Centre,out hit)) return true;
                    if (split && TryLandingContact(previous, b, hit, ref pose)) return true;
                }
            }
            if (!hit.StartPenetrating && hit.BlockingHit) StepBlock = WalkBlock.Riser;
            return false;
        }

        private bool Mild(FVector from, FVector to)
        {
            double rise = Math.Abs(to.Z - from.Z);
            return rise <= Math.Min(25,Step) && (rise <= 5 || rise <= .65 * FVector.Dist(from,to));
        }

        // At a seam the capsule can touch walkable ground slightly before the
        // centre-line estimate. Only a split step may remeasure that contact.
        // Keep the measured ground and XY. Never move or shrink the actual pawn.
        private bool TryLandingContact(Pose previous, FVector from, FHitResult hit, ref Pose pose)
        {
            if (!(hit.Time > 0 && hit.Time <= 1) || !Walkable(hit) ||
                UnsafeFloor(pose.Site) || UnsafeFloor(TerrainMesh(hit))) return false;
            var at = from + (pose.Centre-from)*hit.Time;
            double error = at.Z - pose.Centre.Z;
            var sphere = at - Up(Half-Radius);
            var p = new FVector(hit.ImpactPoint.X, hit.ImpactPoint.Y, hit.ImpactPoint.Z);
            if (!(error >= 0 && error <= Drift && p.Z < sphere.Z &&
                  FVector.Dist2D(p,sphere) < Radius && Math.Abs(FVector.Dist(p,sphere)-Radius) <= Drift))
                return false;

            var centre = at + Up(Skin);
            if (!Mild(previous.Centre,centre) || !Mild(previous.Floor,pose.Floor) ||
                !Floor(p,Step,Ignore,out var contact,true) || UnsafeFloor(contact.Site) ||
                !(FVector.Dist(p,contact.Floor) <= Drift) || !Mild(contact.Floor,pose.Floor) ||
                !NavClear(pose.Floor,contact.Floor) || !Supported(centre)) return false;
            var adjusted = new Pose(pose.Floor,centre,pose.Site);
            if (!SupportedFootprint(this,adjusted)) return false;

            double top = Math.Max(previous.Centre.Z,centre.Z) + Skin;
            if (top-previous.Centre.Z > Step) return false;
            var a = previous.Centre + Up(top-previous.Centre.Z);
            var b = centre + Up(top-centre.Z);
            if (!Clear(previous.Centre,a) || !Clear(a,b) || !Clear(b,centre)) return false;
            pose = adjusted;
            return true;
        }

        // Sampling the same corridor at a different phase can put both ends
        // below a low crest. Split only one confirmed sweep obstruction. Neither
        // half gets permission to rely on a previous frame or to split again.
        public bool TrySafeStep(Pose previous, FVector seed, out Pose pose, bool survey = false)
        {
            if (CheckedStride(previous, seed, out pose, survey, false)) return true;
            if (StepBlock == WalkBlock.None || FVector.Dist2D(previous.Floor,pose.Floor) <= 2*Drift)
                return false;
            var middle = previous.Floor + (pose.Floor - previous.Floor) * .5;
            var end = pose.Floor;
            string original = StepFailure;
            if (!CheckedStride(previous, middle, out var half, true, true) ||
                !CheckedStride(half, end, out pose, true, true))
            {
                StepFailure = original + "，分步复核 " + StepFailure;
                return false;
            }
            if (FVector.Dist(pose.Floor,end) <= Drift) return true;
            StepBlock = WalkBlock.None;
            StepFailure = "分步终点地面发生变化";
            return false;
        }

        private bool CheckedStride(Pose previous, FVector seed, out Pose pose, bool survey, bool split)
        {
            bool clear = TryStep(previous, seed, out pose, survey, split);
            var block = StepBlock;
            if (!clear && block == WalkBlock.None) return false;
            string obstruction = StepFailure;
            StepBlock = WalkBlock.None;
            var delta = pose.Floor - previous.Floor;
            double length = FVector.Dist2D(previous.Floor, pose.Floor);
            StepFailure = "近乎垂直的高差";
            if (length < .01) return clear && Math.Abs(delta.Z) <= Drift;
            if (split)
            {
                StepFailure = "分步坡度、地形或导航通行条件未通过";
                if (UnsafeFloor(pose.Site) || !Mild(previous.Floor,pose.Floor) ||
                    !NavClear(previous.Floor,pose.Floor)) return false;
            }
            // Do not turn missing support into a retryable collision. Both the
            // original footprint and the two half-strides need their own banks.
            var side = new FVector(-delta.Y, delta.X, 0) * (Radius / length);
            var mid = previous.Floor + delta * .5;
            StepFailure = "中点缺少连续支撑";
            if (!Floor(mid, Step, Ignore, out var centre, split || !clear) ||
                UnsafeFloor(centre.Site) ||
                !(Math.Abs(centre.Floor.Z - pose.Floor.Z) <= Step &&
                  Math.Abs(centre.Floor.Z - previous.Floor.Z) <= Step) ||
                !Bank(centre.Floor, side) || !Bank(pose.Floor, side)) return false;
            if (clear) return true;
            StepBlock = block;
            StepFailure = obstruction;
            return false;
        }

        private bool Bank(FVector p, FVector side)
        {
            StepFailure = "左侧支撑未确认";
            if (!Floor(p - side, Step, Ignore, out var left)) return false;
            StepFailure = "右侧支撑未确认";
            if (!Floor(p + side, Step, Ignore, out var right)) return false;
            double across = Math.Abs(left.Floor.Z - right.Floor.Z);
            if (across <= Step) return true;
            StepFailure = $"两侧高差{across:0.#}厘米，超过{Step:0.#}厘米";
            return false;
        }
    }
}
