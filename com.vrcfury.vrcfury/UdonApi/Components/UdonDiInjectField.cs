using UnityEngine;
using VF.Component;

namespace com.vrcfury.udon.Components {
    [AddComponentMenu("")]
    internal class UdonDiInjectField : VRCFuryComponent {
        public string targetField;
        public bool matchAll;
        public string registeredName;
    }
}
