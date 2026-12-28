using System;
using UnityEngine;
using VF.Component;

namespace VF.Model {
    [AddComponentMenu("")]
    internal class VRCFuryDebugInfo : VRCFuryComponent {
        public string title;
        public string debugInfo;
        public bool warn;
        public AnimationSource[] animationSources;
        public PropertyChange[] propertyChanges;

        [Serializable]
        public struct PropertyChange {
            public GameObject owner;
            public string componentPath;
            public AnimationClip clip;
            public string change;
        }

        [Serializable]
        public struct AnimationSource {
            public string property;
            public string layer;
            public string componentPath;
            public GameObject owner;
            public RuntimeAnimatorController controller;
            public UnityEngine.Object state;
            public AnimationClip clip;
        }
    }
}
