using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Annotations;
using UnityEditor;
using UnityEngine;
using VF.Builder.Haptics;
using VF.Component;
using VF.Injector;
using VF.Utils;
using VRC.SDK3.Dynamics.Contact.Components;
using static VF.Inspector.VRCFuryHapticSocketEditor;
using BakeResult = VF.Inspector.VRCFuryHapticSocketEditor.BakeResult;
using DeformationNode = VF.Component.VRCFuryHapticSocket.DeformationNode;

namespace VF.Inspector {
    [VFService]
    internal class VRCFuryHapticSocketBaker {
        [VFAutowired] [CanBeNull] private readonly SpsAutoChannelGenerator autoChannelGenerator;
        [VFAutowired] private readonly SpsChannelsService channels;
        [VFAutowired] private readonly SpsSocketReceiverService socketReceivers;
        private int nextGroupId = 1;
        private readonly Dictionary<VFGameObject, VFGameObject> nonUniformRoots = new();

        public BakeResult Bake(VRCFuryHapticSocket socket, bool legacyPlugCompatibility = true,
            bool tpsDepthAnimationCompatibility = false, VFGameObject avatarRoot = null) {
            if (!BuildTargetUtils.IsDesktop()) return null;
            var closestBone = autoChannelGenerator?.GetClosestBone(socket.owner());
            var nodes = GetDeformationNodes(socket, closestBone);
            if (nodes.Length > 0) ValidateGuidedPath(socket);
            var localFrame = GetSocketTransformLocal(socket);
            var contacts = channels.Get(socket);
            var result = new BakeResult {
                channelContacts = contacts,
                nodes = nodes
            };
            var transform = socket.owner();
            var relocate = false;
            try {
                HapticUtils.AssertValidScale(transform);
            } catch (Exception) when (avatarRoot != null) {
                relocate = true;
            }

            var bakeRoot = GameObjects.Create("BakedSpsSocket", transform);
            bakeRoot.localPosition = localFrame.position;
            bakeRoot.localRotation = localFrame.rotation;

            if (relocate) {
                var target = bakeRoot;
                target.name = "SPS Socket Target";
                var root = nonUniformRoots.GetOrCreate(avatarRoot,
                    () => GameObjects.Create("Nonuniform SPS Sockets", avatarRoot));
                bakeRoot = GameObjects.Create("BakedSpsSocket", root);
                bakeRoot.worldPosition = target.worldPosition;
                bakeRoot.worldRotation = target.worldRotation;
                // Preserve socket-local units on a uniform, head-chop-safe reference.
                bakeRoot.worldScale = Vector3.one * transform.worldScale.x;
                VFConstraint.CreateParent(bakeRoot).AddSource(target, weight: 1);
            }

            var worldSpace = GameObjects.Create("WorldSpace", bakeRoot);
            ConstraintUtils.MakeWorldSpace(worldSpace);

            VRCFurySocketGizmo gizmo = null;
            if (EditorApplication.isPlaying) {
                gizmo = transform.AddComponent<VRCFurySocketGizmo>();
                gizmo.bakeRoot = bakeRoot;
                gizmo.data = VRCFuryHapticSocketGizmo.BuildGizmoData(socket, nodes);
            }

            var pathRoots = new VFGameObject[Math.Max(0, nodes.Length - 1)];
            if (nodes.Length > 0) {
                var rootSender = GameObjects.Create("Sender - Root", worldSpace);
                result.mainSender = rootSender;
                var group = nextGroupId++;
                if (group > HapticUtils.GroupCount)
                    throw new Exception($"SPS3 supports at most {HapticUtils.GroupCount} sockets per build.");
                for (var index = 0; index < nodes.Length; index++) {
                    var pathIndex = index;
                    var node = nodes[index];
                    var sender = rootSender;
                    var scaleReference = bakeRoot;
                    if (pathIndex > 0) {
                        sender = GameObjects.Create($"Sender - Path Stop {pathIndex}", worldSpace);
                        var target = GameObjects.Create("BakedSpsPath", node.source);
                        pathRoots[pathIndex - 1] = target;
                        scaleReference = target;
                        sender.worldPosition = target.worldPosition;
                        sender.worldRotation = target.worldRotation;
                        VFConstraint.CreateParent(sender).AddSource(target, 1);
                    }
                    var flagsX = SpsTags.SocketScaleFlagsX.None;
                    if (node.radiusOffset) flagsX |= SpsTags.SocketScaleFlagsX.RadiusOffset;
                    if (node.collapse) flagsX |= SpsTags.SocketScaleFlagsX.Collapse;
                    else if (node.twoWay) flagsX |= SpsTags.SocketScaleFlagsX.Twoway;
                    // WorldSpace keeps metadata scale independent of avatar/stop scaling.
                    sender.worldScale = HapticUtils.EncodeSocketScale(
                        group,
                        pathIndex,
                        flagsX,
                        node.radiusLimit * scaleReference.worldScale.x,
                        pathIndex == 0 && result.animatorHole ? SpsTags.SocketScaleFlagsZ.AnimatorHole : SpsTags.SocketScaleFlagsZ.None
                    );
                    if (node.radiusLimit > 0 && !float.IsPositiveInfinity(node.radiusLimit)) {
                        result.radiusOffsetLimits.Add((sender, scaleReference, node.radiusLimit));
                    }
                    contacts.OnAllSetsAvailable(sets => {
                        var variants = new Dictionary<string, VFGameObject>();
                        foreach (var set in sets) {
                            var channelTags = (pathIndex == 0
                                ? set.sender.Select(SpsTags.FormatSocket)
                                : set.sender.Select(SpsTags.FormatSocketPath)).ToList();
                            if (pathIndex == 0 && set.isPublic && legacyPlugCompatibility)
                                channelTags.AddRange(new[] { SpsTags.LegacySocket2, SpsTags.LegacySocket });
                            if (channelTags.Count == 0) continue;
                            if (channelTags.Count > 16) throw new Exception("SPS3 sender exceeds the 16 contact tag limit.");
                            var owner = variants.GetOrCreate(string.Join("\n", channelTags), () => {
                                var owner = sets.Count == 1 ? sender : GameObjects.Create(
                                    "Channel (" + string.Join(", ", set.sender) + ")", sender);
                                var contact = owner.AddComponent<VRCContactSender>();
                                contact.collisionTags = channelTags;
                                contact.radius = 0;
                                return owner;
                            });
                            set.Register(owner);
                        }
                    });
                }

                if (legacyPlugCompatibility) {
                    var legacyHole = IsLegacyLightHole(socket, nodes);
                    Vector3 legacyOffset;
                    if (socket.overrideLegacyOffset) {
                        legacyOffset = socket.legacyOffsetLocal;
                    } else {
                        legacyOffset = nodes[0].radiusOffset
                            ? Vector3.up * VRCFuryHapticSocketEditor.LegacyRadiusOffset
                            : Vector3.zero;
                    }
                    contacts.OnAllSetsAvailable(sets => {
                        var publicSets = sets.Where(s => s.isPublic).ToArray();
                        if (publicSets.Length == 0) return;
                        var legacyLights = GameObjects.Create("LegacyLights", bakeRoot);
                        result.legacyLights = legacyLights;
                        // Keep the offset in socket-local units while light spacing stays in meters.
                        legacyLights.localPosition = legacyOffset;
                        ConstraintUtils.MakeWorldSpace(legacyLights);
                        var main = GameObjects.Create("Light - Legacy Root", legacyLights);
                        var mainLight = main.AddComponent<Light>();
                        mainLight.type = LightType.Point;
                        mainLight.color = Color.black;
                        mainLight.range = legacyHole ? 0.4104f : 0.4204f;
                        mainLight.shadows = LightShadows.None;
                        mainLight.renderMode = LightRenderMode.ForceVertex;
                        if (gizmo != null && socket.overrideLegacyOffset) gizmo.legacyOffsetLight = mainLight;

                        var front = GameObjects.Create("Light - Legacy Front", legacyLights);
                        front.localPosition = Vector3.forward * 0.01f;
                        var frontLight = front.AddComponent<Light>();
                        frontLight.type = LightType.Point;
                        frontLight.color = Color.black;
                        frontLight.range = 0.4504f;
                        frontLight.shadows = LightShadows.None;
                        frontLight.renderMode = LightRenderMode.ForceVertex;
                        foreach (var set in publicSets) set.Register(legacyLights);
                    });

                    if (tpsDepthAnimationCompatibility) {
                        var frontPosition = Vector3.forward * 0.01f / worldSpace.worldScale.x;
                        var frontRadius = 0.001f / worldSpace.worldScale.x;
                        contacts.OnAllSetsAvailable(sets => {
                            var publicSets = sets.Where(s => s.isPublic).ToArray();
                            if (publicSets.Length == 0) return;
                            result.legacyFrontSender = HapticSenderFactory.AddSender(new HapticSenderFactory.SenderRequest {
                                obj = worldSpace, objName = "Sender - Legacy Front", pos = frontPosition,
                                radius = frontRadius, useWorldUnits = false, tags = new[] { SpsTags.LegacySocketFront }
                            });
                            foreach (var set in publicSets) set.Register(result.legacyFrontSender);
                        });
                    }
                }
            }

            var receiverSpace = worldSpace;
            if (nodes.FirstOrDefault().radiusOffset) {
                receiverSpace = GameObjects.Create("ReceiverSpace", bakeRoot);
                receiverSpace.localPosition = Vector3.up * LegacyRadiusOffset;
                ConstraintUtils.MakeWorldSpace(receiverSpace);
            }
            result.plugReceivers = socketReceivers.GetReceivers(socket, receiverSpace, socket.name, legacyPlugCompatibility);
            result.bakeRoot = bakeRoot;
            result.pathRoots = pathRoots;
            result.worldSpace = worldSpace;
            return result;
        }

        public VRCFurySocketGizmo.SocketGizmoData GetGizmoData(VRCFuryHapticSocket socket) {
            var closestBone = autoChannelGenerator?.GetClosestBone(socket.owner());
            return VRCFuryHapticSocketGizmo.BuildGizmoData(
                socket,
                GetDeformationNodes(socket, closestBone)
            );
        }

        internal static bool ShouldSupportOgbTouch(
            DeformationNode[] nodes,
            HumanBodyBones? closestBone
        ) => closestBone == HumanBodyBones.Hips && (nodes.Length == 0 || nodes.Any(node => node.collapse));

        internal bool ShouldAutoCollapse(VRCFuryHapticSocket socket) =>
            ShouldAutoCollapse(socket, autoChannelGenerator?.GetClosestBone(socket.owner()));

        private static bool ShouldAutoCollapse(VRCFuryHapticSocket socket, HumanBodyBones? closestBone) {
            if (closestBone is HumanBodyBones.Head or HumanBodyBones.Jaw) return true;
            if (closestBone != HumanBodyBones.Hips) return false;
            // Preserve the Auto deformation mode of existing Rubbing and Job sockets.
            var name = GetMenuName(socket).ToLower();
            return !name.Contains("rubbing") && !name.Contains("job");
        }

        internal static DeformationNode[] GetDeformationNodes(
            VRCFuryHapticSocket socket,
            HumanBodyBones? closestBone
        ) {
            var stops = socket.guidedPathStops;
            var type = socket.addLight;
            if (type == VRCFuryHapticSocket.AddLight.Auto) {
                type = stops.Count == 0 && ShouldAutoCollapse(socket, closestBone)
                    ? VRCFuryHapticSocket.AddLight.Hole
                    : VRCFuryHapticSocket.AddLight.Ring;
            }
            if (type == VRCFuryHapticSocket.AddLight.None) return Array.Empty<DeformationNode>();

            var nodes = new DeformationNode[1 + Math.Min(stops.Count, SpsTags.MaxUserPathStops)];
            for (var i = 0; i < nodes.Length; i++) {
                var stop = i == 0 ? null : stops[i - 1];
                var radiusOffset = stop?.useRadiusOffset ?? socket.useRadiusOffset;
                // Each authored stop describes collapse on the segment leading into it.
                nodes[i] = new DeformationNode {
                    source = stop?.transform,
                    collapse = i < stops.Count ? stops[i]?.shrink == true : type == VRCFuryHapticSocket.AddLight.Hole,
                    twoWay = stops.Count == 0 && type == VRCFuryHapticSocket.AddLight.Ring,
                    radiusOffset = radiusOffset,
                    radiusLimit = radiusOffset ? stop?.maxRadiusOffset ?? socket.maxRadiusOffset : 0
                };
            }
            return nodes;
        }

        private static void ValidateGuidedPath(VRCFuryHapticSocket socket) {
            for (var i = 0; i < socket.guidedPathStops.Count; i++) {
                var stop = socket.guidedPathStops[i];
                if (stop == null || stop.transform == null)
                    throw new Exception($"SPS guided path stop {i + 1} is missing its transform.");
                var source = stop.transform.asVf();
                if (source.GetComponentsInSelfAndChildren<VRCFuryHapticSocket>().Any())
                    throw new Exception("SPS guided path stops should not contain their own sockets. Invalid stop: "
                        + source.GetDebugPath());
            }
        }

    }
}
