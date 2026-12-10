using System;
using System.Collections.Generic;
using UnityEngine;
using VF.Model;

namespace VF.Component {
    [AddComponentMenu("VRCFury/SPS Socket (VRCFury)")]
    internal class VRCFuryHapticSocket : VRCFuryComponent {
        public enum AddLight {
            None,
            Hole,
            Ring,
            Auto,
            RingOneWay
        }

        [Obsolete]
        public enum EnableTouchZone {
            Auto,
            On,
            Off
        }

        public enum LegacySocketType {
            Hole,
            Ring
        }

#if UNITY_EDITOR
        [Serializable]
        internal struct DeformationNode {
            public Transform source;
            public bool collapse;
            public bool twoWay;
            public bool radiusOffset;
            public float radiusLimit;
        }
#endif

        public AddLight addLight = AddLight.Auto;
        public new string name;
        public string oscId;
        [Obsolete, HideInInspector] public EnableTouchZone enableHandTouchZone2 = EnableTouchZone.Auto;
        [Obsolete, HideInInspector] public float length;
        [Obsolete, HideInInspector] public bool unitsInMeters = true;
        public bool addMenuItem = true;
        public GuidTexture2d menuIcon;
        public string menuGlobalParameter;
        public bool enableAuto = true;
        public Vector3 position;
        public Vector3 rotation;
        
        public List<DepthActionNew> depthActions2 = new List<DepthActionNew>();
        public List<PlugEntryRadiusAction> plugEntryRadiusActions = new List<PlugEntryRadiusAction>();
        public State activeActions = new State();
        [Obsolete, HideInInspector] public bool useHipAvoidance = true;
        [Obsolete, HideInInspector] public bool useSharedTag = true;
        [Obsolete("Configure Legacy Compatibility in SPS Options instead."), HideInInspector]
        public bool useLights = true;
        public bool overrideLegacySocketType = false;
        public LegacySocketType legacySocketType = LegacySocketType.Hole;
        public bool useRadiusOffset = false;
        [Min(0)] public float maxRadiusOffset = 0;
        public bool overrideLegacyOffset = false;
        [Obsolete] public Vector3 legacyOffset = Vector3.zero;
        public Vector3 legacyOffsetLocal = Vector3.zero;
        [SerializeField] private bool offsetsInLocalUnits;
        [Obsolete, HideInInspector] public List<string> tags = new List<string>();
        public SpsChannelSettings channelSettings = new();
        [SerializeField] private bool tagsUpgradedToChannels;
        [Serializable]
        public class GuidedPathStop {
            public Transform transform;
            public bool useRadiusOffset;
            [Min(0)] public float maxRadiusOffset;
            public bool shrink = false;
            public bool customizeTangentIn = false;
            public bool customizeTangentOut = false;
            [Obsolete] public Vector3 tangentIn = Vector3.zero;
            [Obsolete] public Vector3 tangentOut = Vector3.zero;
            public Vector3 tangentInLocal = Vector3.zero;
            public Vector3 tangentOutLocal = Vector3.zero;
        }
        public List<GuidedPathStop> guidedPathStops = new List<GuidedPathStop>();

        public bool enablePlugLengthParameter;
        public string plugLengthParameterName;
        public bool enablePlugWidthParameter;
        public string plugWidthParameterName;
        public bool IsValidPlugLength => enablePlugLengthParameter &&
                                         !string.IsNullOrWhiteSpace(plugLengthParameterName);
        public bool IsValidPlugWidth => enablePlugWidthParameter &&
                                         !string.IsNullOrWhiteSpace(plugWidthParameterName);
        
        [Obsolete] public bool enableDepthAnimations = false;
        [Obsolete] public List<DepthAction> depthActions = new List<DepthAction>();
        [Obsolete] public bool enableActiveAnimation = false;
        
        [Serializable]
        [Obsolete]
        public class DepthAction {
            [Obsolete] public State state;
            [Obsolete] public float startDistance = 0;
            [Obsolete] public float endDistance = -0.25f;
            [Obsolete] public bool enableSelf;
            [Obsolete] public float smoothingSeconds = 0.25f;
            [Obsolete] public float minDepth;
            [Obsolete] public float maxDepth;
            [Obsolete] public float smoothing;
        }

        public enum DepthActionUnits {
            Meters,
            Plugs,
            Local
        }

        private void Reset() {
            offsetsInLocalUnits = true;
            tagsUpgradedToChannels = true;
        }

        [Serializable]
        public class DepthActionNew {
            public State actionSet = new State();
            public Vector2 range = new Vector2(-0.25f, 0);
            public DepthActionUnits units = DepthActionUnits.Local;
            public bool enableSelf = true;
            public bool enableOthers = true;
            public bool allowHole = true;
            public bool allowRing = true;
            public float smoothingSeconds = 0;
            public bool reverseClip = false;
            // Socket-local plug radius for full clip weight; zero disables weighting.
            public float plugRadiusForFullWeight = 0;
            public float plugRadiusForZeroWeight = 0;
        }

        [Serializable]
        public class PlugEntryRadiusAction : DepthActionNew {
            public PlugEntryRadiusAction() {
                range = new Vector2(0, 0.1f);
            }
        }

        public override bool Upgrade(int fromVersion) {
            var changed = false;
#pragma warning disable 0612
            if (fromVersion < 1) {
                if (name.Contains("D P S")) {
                    name = "";
                }
            }
            if (fromVersion < 2) {
                foreach (var a in depthActions) {
                    a.smoothing = 0;
                }
            }
            if (fromVersion < 3) {
                foreach (var a in depthActions) {
                    if (a.maxDepth <= a.minDepth) a.maxDepth = 0.25f;
                    a.startDistance = -a.minDepth;
                    a.endDistance = -a.maxDepth;
                }
            }
            if (fromVersion < 4) {
                foreach (var a in depthActions) {
                    a.smoothing = (float)Math.Pow(a.smoothing, 0.2);
                }
            }
            if (fromVersion < 5) {
                foreach (var a in depthActions) {
                    a.smoothingSeconds = UpgradeFromLegacySmoothing(a.smoothing);
                }
            }
            if (fromVersion < 6) {
                enableDepthAnimations = depthActions.Count > 0;
            }
            if (fromVersion < 7) {
                enableActiveAnimation = activeActions.actions.Count > 0;
            }
            if (fromVersion < 8) {
                if (enableDepthAnimations) {
                    foreach (var a in depthActions) {
                        depthActions2.Add(new DepthActionNew() {
                            actionSet = a.state,
                            enableSelf = a.enableSelf,
                            range = new Vector2(
                                Math.Min(a.startDistance, a.endDistance),
                                Math.Max(a.startDistance, a.endDistance)
                            ),
                            smoothingSeconds = a.smoothingSeconds,
                            units = unitsInMeters ? DepthActionUnits.Meters : DepthActionUnits.Local,
                            reverseClip = a.startDistance < a.endDistance
                        });
                    }
                }
                depthActions.Clear();
                if (!enableActiveAnimation) {
                    activeActions.actions.Clear();
                }
            }
            if (!tagsUpgradedToChannels) {
                tagsUpgradedToChannels = true;
                channelSettings.useSharedTag = useSharedTag;
                channelSettings.useHipAvoidance = useHipAvoidance;
                foreach (var tag in tags) channelSettings.channels.Add(new SpsChannelSettings.Channel { id = tag });
                changed = true;
            }
            if (!offsetsInLocalUnits) {
                var previousWorldScale = transform.lossyScale.x;
                legacyOffsetLocal = legacyOffset / previousWorldScale;

                foreach (var stop in guidedPathStops) {
                    if (stop == null) continue;
                    if (stop.transform == null) {
                        stop.tangentInLocal = stop.tangentIn;
                        stop.tangentOutLocal = stop.tangentOut;
                        continue;
                    }

                    var stopWorldScale = stop.transform.lossyScale.x;
                    stop.tangentInLocal = stop.tangentIn / stopWorldScale;
                    stop.tangentOutLocal = stop.tangentOut / previousWorldScale;
                    previousWorldScale = stopWorldScale;
                }
                offsetsInLocalUnits = true;
                changed = true;
            }
#pragma warning restore 0612
            return changed;
        }

        public static float UpgradeFromLegacySmoothing(float oldSmoothingVal) {
            if (oldSmoothingVal == 0) return 0;
            return GetFramesRequired((float)(1 - Math.Pow(oldSmoothingVal, 0.1)), true) / 60f;
        }
        public static int GetFramesRequired(float fractionPerFrame, bool useAcceleration) {
            var targetFraction = 0.9f; // Let's say 90% is enough to be considered "done"
            float target = useAcceleration ? 0 : 1;
            float position = 0;
            for (var frame = 1; frame < 1000; frame++) {
                target += (1 - target) * fractionPerFrame;
                position += (target - position) * fractionPerFrame;
                if (position >= targetFraction) return frame;
            }
            return 1000;
        }

        public override int GetLatestVersion() {
            return 8;
        }
    }
}
