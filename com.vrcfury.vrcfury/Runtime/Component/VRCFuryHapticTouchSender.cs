using UnityEngine;

namespace VF.Component {
    [AddComponentMenu("")]
    internal class VRCFuryHapticTouchSender : VRCFuryComponent {
        public float radius = 0.1f;
        [Min(0)] public float height;
    }
}
