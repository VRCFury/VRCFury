#if VRCSDK_NEEDS_OVERLAPPING_CONTACT_RECEIVER_FIX
using System.Collections;
using System.Reflection;
using VF.Utils;
using VRC.Dynamics;

namespace VF.Hooks.VrcsdkFixes {
    /**
     * When a receiver is disabled and reenabled before the next dynamics tick, the old SDK
     * keeps its existing overlaps but allocates an empty native collision list. Copy the
     * accepted overlaps into that list so the receiver can keep reporting them.
     * https://feedback.vrchat.com/feature-requests/p/overlapping-on-load-receivers-are-still-broken
     */
    internal static class FixOverlappingContactReceiverHook {
        private abstract class Reflection : ReflectionHelper {
            public static readonly FieldInfo CollisionRecords = typeof(ContactReceiver).VFField("collisionRecords");
            public static readonly FieldInfo RecordShape = typeof(ContactReceiver)
                .GetNestedType("CollisionRecord", BindingFlags.NonPublic)
                ?.VFField("shape");
            public static readonly HarmonyUtils.PatchObj Patch = HarmonyUtils.Patch(
                typeof(FixOverlappingContactReceiverHook),
                nameof(RestoreOverlaps),
                typeof(ContactReceiver).FullName,
                "OnReenableInCollisionScene"
            );
        }

        [VFInit]
        private static void Init() {
            if (ReflectionHelper.IsReady<Reflection>()) Reflection.Patch.apply();
        }

        private static void RestoreOverlaps(ContactReceiver __instance) {
            var manager = __instance.manager;
            var id = __instance.receiverId;
            if (manager == null || id == CollisionScene.Shape.NullId) return;

            var receivers = manager.receiverData;
            var data = receivers[id];
            data.collisions.Clear();
            foreach (var record in (IEnumerable)Reflection.CollisionRecords.GetValue(__instance)) {
                var shape = (CollisionScene.Shape)Reflection.RecordShape.GetValue(record);
                if (shape != null && shape.id != CollisionScene.Shape.NullId) {
                    data.collisions.Add(shape.id);
                }
            }
            receivers[id] = data;
        }
    }
}
#endif
