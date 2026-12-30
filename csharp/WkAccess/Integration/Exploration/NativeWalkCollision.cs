using System.Collections.Generic;
using b1;
using UnrealEngine.Engine;
using UnrealEngine.Runtime;

namespace WkAccess.Exploration;

internal sealed partial class NativeWalkQuery
{
    private sealed partial class Body
    {
        // A character may have an unnamed preset or override responses in combat. Read the
        // live capsule. UE object queries include triggers, so check the reverse response too.
        private readonly List<EObjectTypeQuery> _blockers = new();
        private ECollisionChannel _playerType;
        private static (ECollisionChannel Channel,EObjectTypeQuery Query)[]? _objectTypes;

        // Called on the game thread. Trace-only channels (camera, visibility, etc.) do not
        // represent geometry. Verify the round trip before passing a type to a native trace.
        private static (ECollisionChannel,EObjectTypeQuery)[] ReadTypes()
        {
            var types = new List<(ECollisionChannel,EObjectTypeQuery)>();
            for (int i=0; i<=(int)ECollisionChannel.ECC_GameTraceChannel18; ++i)
            {
                var channel = (ECollisionChannel)i;
                var query = UBGUFunctionLibCollisionChannel.ConvertToObjectType(channel);
                if ((uint)query <= (uint)EObjectTypeQuery.ObjectTypeQuery32 &&
                    UBGUFunctionLibCollisionChannel.ConvertToCollisionChannelByObjectType(query) == channel)
                    types.Add((channel,query));
            }
            return types.ToArray();
        }

        public bool CollisionReady()
        {
            if (!FThreading.IsInGameThread() || _capsule.IsDestroyed || !_capsule.IsQueryCollisionEnabled()) return false;
            // A failed conversion while loading must not permanently poison the type.
            if (_objectTypes == null || _objectTypes.Length == 0) _objectTypes = ReadTypes();
            var type = _capsule.GetCollisionObjectType();
            bool initial = _blockers.Count == 0;
            if (!initial && type != _playerType) return false;
            int count = 0;
            bool typed = false;
            foreach (var pair in _objectTypes)
            {
                if (pair.Channel == type) typed = true;
                if (_capsule.GetCollisionResponseToChannel(pair.Channel) != ECollisionResponseType.ECR_Block) continue;
                if (initial) _blockers.Add(pair.Query);
                else if (count >= _blockers.Count || _blockers[count] != pair.Query) return false;
                ++count;
            }
            _playerType = type;
            return typed && count > 0 && count == _blockers.Count;
        }

        // The first object may be an overlap volume. Never let it hide the supporting
        // floor or a wall behind it. A lost component cannot establish support or clearance.
        private bool Blocked(bool found, List<FHitResult>? hits, out FHitResult first)
        {
            first = default;
            if (hits == null || (found && hits.Count == 0))
            {
                first.StartPenetrating = true;
                return true;
            }
            bool blocked = false;
            foreach (var h in hits)
            {
                if (h.Component.Value is not UPrimitiveComponent {IsDestroyed:false} part ||
                    !(h.Time >= 0 && h.Time <= 1))
                {
                    first.StartPenetrating = true;
                    return true;
                }
                if (part.GetCollisionResponseToChannel(_playerType) != ECollisionResponseType.ECR_Block) continue;
                if (h.StartPenetrating) { first = h; return true; }
                if (blocked && h.Time >= first.Time) continue;
                first = h;
                blocked = true;
            }
            return blocked;
        }

        public bool Line(FVector a, FVector b, List<AActor> ignore, out FHitResult hit)
        {
            bool found = USystemLibrary.LineTraceMultiForObjects(Player, a, b, _blockers, false, ignore,
                EDrawDebugTrace.None, out var hits, true, default, default, 0);
            return Blocked(found,hits,out hit);
        }

        public bool Clear(FVector a, FVector b) => Clear(a,b,out _);

        private bool Clear(FVector a, FVector b, out FHitResult hit)
        {
            bool found = USystemLibrary.CapsuleTraceMultiForObjects(Player, a, b, Radius, Half, _blockers, false,
                Ignore, EDrawDebugTrace.None, out var hits, true, default, default, 0);
            return !Blocked(found,hits,out hit);
        }
    }
}
