#if UNITY_EDITOR
using System;
using UnityEngine;
using DeformationNode = VF.Component.VRCFuryHapticSocket.DeformationNode;

namespace VF.Component {
    [AddComponentMenu("")]
    internal class VRCFurySocketGizmo : VRCFuryPlayComponent {
        [Serializable]
        public class SocketGizmoData {
            public DeformationNode[] nodes = Array.Empty<DeformationNode>();
            public string name;
            public bool entranceRadiusOffset;
        }

        public SocketGizmoData data = new SocketGizmoData();
        public GameObject bakeRoot;
        public Light legacyOffsetLight;
        public bool IsVisible => bakeRoot != null && bakeRoot.activeInHierarchy;

        private bool wasVisible;

        private void Update() {
            var visible = IsVisible;
            if (visible && !wasVisible) {
                try { EnableSceneGizmos?.Invoke(); } catch (Exception) {}
            }
            wasVisible = visible;
        }

        public static Action EnableSceneGizmos;
    }
}
#endif
