using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEditor;
using UnityEngine;
using VF.Builder.Haptics;
using VF.Component;
using VF.Injector;
using VF.Utils;
using DeformationNode = VF.Component.VRCFuryHapticSocket.DeformationNode;

namespace VF.Inspector {
    [CustomEditor(typeof(VRCFurySocketGizmo), true)]
    internal class VRCFuryHapticPlaySocketEditor : UnityEditor.Editor {
        private void OnSceneGUI() {
            if (!(target is VRCFurySocketGizmo gizmo) || !gizmo.IsVisible || gizmo.data?.nodes == null) return;
            VRCFuryHapticSocketGizmo.DrawEditableStops(gizmo.data.nodes.Skip(1).Select(node => node.source));
        }

        [VFInit]
        private static void Init() {
            VRCFurySocketGizmo.EnableSceneGizmos = () => {
                var sv = EditorWindowFinder.GetWindows<SceneView>().FirstOrDefault();
                if (sv != null) sv.drawGizmos = true;
            };
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected | GizmoType.Pickable)]
        static void DrawGizmo2(VRCFurySocketGizmo gizmo, GizmoType gizmoType) {
            if (!gizmo.IsVisible || gizmo.data == null) return;
            (DeformationNode node, Vector3 position, Quaternion rotation)? legacy = null;
            var light = gizmo.legacyOffsetLight;
            if (light != null && light.isActiveAndEnabled) {
                var hole = DpsUtils.GetLegacyDpsLightType(light) == DpsUtils.LegacyDpsLightType.Hole;
                legacy = (
                    new DeformationNode { collapse = hole, twoWay = !hole },
                    light.transform.position,
                    light.transform.rotation
                );
            }
            var bakeTransform = gizmo.bakeRoot.transform;
            VRCFuryHapticSocketGizmo.DrawGizmo(
                gizmo.owner(),
                gizmo.data,
                bakeTransform.position,
                bakeTransform.rotation,
                legacy
            );
        }
    }

    internal static class VRCFuryHapticSocketGizmo {
        internal static void DrawEditableStops(IEnumerable<Transform> stops) {
            foreach (var stop in stops.Take(SpsTags.MaxUserPathStops).Where(stop => stop != null).Distinct()) {
                VRCFuryGizmoUtils.DrawTransformHandle(stop, Tr("vrcFuryHapticSocketGizmo.transformSpsPathNode"));
            }
        }

        internal static Vector3 GetDefaultTangentOut(TransformData start, TransformData end) {
            var distance = Vector3.Distance(start.position, end.position) * 0.5f;
            return start.position - start.TransformDirection(Vector3.forward) * distance;
        }

        internal static Vector3 GetDefaultTangentIn(TransformData start, TransformData end) {
            var distance = Vector3.Distance(start.position, end.position) * 0.5f;
            return end.position + end.TransformDirection(Vector3.forward) * distance;
        }

        static void DrawRadiusOffsetPlane(Vector3 worldPos, Quaternion worldRot) {
            var worldUp = worldRot * Vector3.up;
            var worldRight = worldRot * Vector3.right * 0.02f;
            var worldForward = worldRot * Vector3.forward * 0.02f;
            var a = worldPos - worldRight - worldForward;
            var b = worldPos + worldRight - worldForward;
            var c = worldPos + worldRight + worldForward;
            var d = worldPos - worldRight + worldForward;
            var color = new Color(1f, 0.8f, 0.2f);
            VRCFuryGizmoUtils.DrawLine(a, b, color);
            VRCFuryGizmoUtils.DrawLine(b, c, color);
            VRCFuryGizmoUtils.DrawLine(c, d, color);
            VRCFuryGizmoUtils.DrawLine(d, a, color);
            VRCFuryGizmoUtils.DrawArrow(worldPos, worldPos + worldUp * 0.02f, color);
        }

        static string GetSocketText(
            DeformationNode? node,
            string name,
            string system,
            string title = null
        ) {
            var text = title ?? Tr("vrcFuryHapticSocketGizmo.spsSocket");
            var isSps3 = system == "SPS3";
            if (!string.IsNullOrWhiteSpace(name)) text += $" '{name}'";
            if (!BuildTargetUtils.IsDesktop()) {
                text += Tr("vrcFuryHapticSocketGizmo.deformationDisabledThisIs");
            } else if (!node.HasValue) {
                text += Tr("vrcFuryHapticSocketGizmo.deformationDisabled");
            } else if (node.Value.collapse || !node.Value.twoWay) {
                var plugLabel = isSps3 ? Tr("vrcFuryHapticSocketGizmo.sps3Plug") : Tr("vrcFuryHapticSocketGizmo.plug");
                text += node.Value.collapse
                    ? Tr("vrcFuryHapticSocketGizmo.holeFollowsOrangeArrow", plugLabel)
                    : Tr("vrcFuryHapticSocketGizmo.oneWayRingFollows", plugLabel);
            } else {
                text += isSps3
                    ? Tr("vrcFuryHapticSocketGizmo.ringSps3PlugEnters")
                    : Tr("vrcFuryHapticSocketGizmo.ringEntersEitherDirection", system);
            }
            return text;
        }

        static void DrawSocketGizmo(
            Vector3 worldPos,
            Quaternion worldRot,
            DeformationNode? node,
            Color primaryColor,
            Color secondaryColor,
            Color? ringArrowColor = null,
            bool drawCross = false
        ) {
            var markerColor = primaryColor;
            if (!BuildTargetUtils.IsDesktop() || !node.HasValue) {
                markerColor = Color.red;
            }

            var worldForward = worldRot * Vector3.forward;
            if (drawCross) {
                var right = worldRot * Vector3.right * 0.02f;
                var up = worldRot * Vector3.up * 0.02f;
                VRCFuryGizmoUtils.DrawLine(worldPos - right, worldPos + right, markerColor);
                VRCFuryGizmoUtils.DrawLine(worldPos - up, worldPos + up, markerColor);
            } else {
                VRCFuryGizmoUtils.DrawDisc(worldPos, worldForward, 0.02f, markerColor);
                VRCFuryGizmoUtils.DrawDisc(worldPos, worldForward, 0.04f, markerColor);
            }
            if (node.HasValue && !node.Value.collapse && !node.Value.twoWay) {
                VRCFuryGizmoUtils.DrawArrow(
                    worldPos + worldForward * 0.05f,
                    worldPos + worldForward * -0.05f,
                    primaryColor
                );
            } else if (node.HasValue && !node.Value.collapse && node.Value.twoWay) {
                VRCFuryGizmoUtils.DrawArrow(
                    worldPos,
                    worldPos + worldForward * -0.05f,
                    ringArrowColor ?? primaryColor
                );
                VRCFuryGizmoUtils.DrawArrow(
                    worldPos,
                    worldPos + worldForward * 0.05f,
                    secondaryColor
                );
            } else {
                VRCFuryGizmoUtils.DrawArrow(
                    worldPos + worldForward * 0.1f,
                    worldPos,
                    primaryColor
                );
            }

            Gizmos.color = Color.clear;
            Gizmos.DrawSphere(worldPos, 0.04f);
        }

        static void DrawGizmo(
            Vector3 worldPos,
            Quaternion worldRot,
            DeformationNode? node,
            Color primaryColor,
            Color secondaryColor,
            bool drawCross
        ) {
            if (node?.radiusOffset == true) {
                DrawRadiusOffsetPlane(worldPos, worldRot);
                worldPos += worldRot * (Vector3.up * VRCFuryHapticSocketEditor.GizmoRadiusOffset);
            }
            DrawSocketGizmo(worldPos, worldRot, node, primaryColor, secondaryColor, drawCross: drawCross);
        }

        internal static VRCFurySocketGizmo.SocketGizmoData BuildGizmoData(
            VRCFuryHapticSocket socket,
            DeformationNode[] nodes
        ) => new VRCFurySocketGizmo.SocketGizmoData {
            nodes = nodes,
            name = VRCFuryHapticSocketEditor.GetMenuName(socket)
        };

        internal static void DrawGizmo(
            VFGameObject owner,
            VRCFurySocketGizmo.SocketGizmoData data,
            Vector3 worldStart,
            Quaternion worldRotation,
            (DeformationNode node, Vector3 position, Quaternion rotation)? legacy
        ) {
            var socket = owner.GetComponent<VRCFuryHapticSocket>();
            var selected = owner.IsSelected();
            var drawCross = selected && !Tools.hidden && socket != null
                && !PrefabUtility.IsPartOfPrefabInstance(socket)
                && (socket.plugEntryRadiusActions.Count > 0 || socket.depthActions2.Any(action =>
                    action.units != VRCFuryHapticSocket.DepthActionUnits.Plugs));
            var nodes = data.nodes ?? Array.Empty<DeformationNode>();
            var terminal = nodes.LastOrDefault();
            var lastStopIndex = Array.FindLastIndex(nodes, node => node.source != null);
            if (selected && socket != null) {
                var depths = socket.depthActions2
                    .Where(action => action.units != VRCFuryHapticSocket.DepthActionUnits.Plugs)
                    .SelectMany(action => {
                        var scale = action.units == VRCFuryHapticSocket.DepthActionUnits.Local
                            ? Mathf.Abs(owner.worldScale.x) : 1;
                        return new[] { action.range.x * scale, action.range.y * scale };
                    })
                    .Where(depth => !float.IsNaN(depth) && !float.IsInfinity(depth))
                    .ToArray();
                if (depths.Length > 0) {
                    var path = new DepthActionSlider.SocketDepthPath(socket, worldStart, worldRotation, nodes: nodes);
                    var points = path.RangePoints(Mathf.Min(0, depths.Min()), Mathf.Max(0, depths.Max()));
                    VRCFuryGizmoUtils.WithHandles(() => {
                        Handles.color = new Color(0.5f, 0.5f, 0.5f, 0.5f);
                        Handles.DrawAAPolyLine(points);
                    });
                }
            }
            var system = legacy.HasValue ? "SPS3" : "SPS";
            if (lastStopIndex > 0) {
                var entrance = nodes[0];
                // The arrows along a guided path point toward the exit, where we show the terminal collapse.
                entrance.collapse = false;
                DrawGizmo(
                    worldStart,
                    worldRotation,
                    entrance,
                    new Color(1f, 0.5f, 0),
                    Color.white,
                    drawCross
                );
                if (selected) {
                    VRCFuryGizmoUtils.DrawText(
                        worldStart,
                        "\n" + GetSocketText(entrance, data.name, system),
                        Color.gray,
                        true,
                        true
                    );
                }
                var previousTransformWorld = new TransformData(
                    worldStart + (entrance.radiusOffset
                        ? worldRotation * (Vector3.up * VRCFuryHapticSocketEditor.GizmoRadiusOffset)
                        : Vector3.zero),
                    worldRotation
                );
                for (var i = 1; i <= lastStopIndex; i++) {
                    var stop = nodes[i];
                    if (stop.source == null) continue;
                    TransformData stopTransformWorld = stop.source;
                    var stopPosition = stopTransformWorld.position;
                    if (stop.radiusOffset) {
                        stopTransformWorld = stopTransformWorld.WithPosition(stopPosition
                            + stopTransformWorld.TransformDirection(Vector3.up) * VRCFuryHapticSocketEditor.GizmoRadiusOffset);
                    }
                    stop.collapse = i == lastStopIndex && terminal.collapse;
                    var previousOut = GetDefaultTangentOut(previousTransformWorld, stopTransformWorld);
                    var currentIn = GetDefaultTangentIn(previousTransformWorld, stopTransformWorld);
                    Handles.DrawBezier(
                        previousTransformWorld.position,
                        stopTransformWorld.position,
                        previousOut,
                        currentIn,
                        new Color(1f, 0.5f, 0),
                        null,
                        2f
                    );
                    DrawGizmo(
                        stopPosition,
                        stopTransformWorld.rotation,
                        stop,
                        new Color(1f, 0.5f, 0),
                        Color.white,
                        drawCross
                    );
                    previousTransformWorld = stopTransformWorld;
                }
            } else {
                DeformationNode? marker = nodes.Length > 0 ? nodes[0] : null;
                DrawGizmo(
                    worldStart,
                    worldRotation,
                    marker,
                    new Color(1f, 0.5f, 0),
                    Color.white,
                    drawCross
                );
                if (selected) {
                    VRCFuryGizmoUtils.DrawText(
                        worldStart,
                        "\n" + GetSocketText(marker, data.name, system),
                        Color.gray,
                        true,
                        true
                    );
                }
            }

            if (legacy.HasValue) {
                var (legacyNode, legacyOrigin, legacyRotation) = legacy.Value;
                DrawSocketGizmo(
                    legacyOrigin,
                    legacyRotation,
                    legacyNode,
                    Color.gray,
                    Color.gray,
                    new Color(1f, 0.5f, 0),
                    drawCross
                );
                if (selected) {
                    VRCFuryGizmoUtils.DrawText(
                        legacyOrigin,
                        "\n" + GetSocketText(
                            legacyNode,
                            "",
                            "SPS1/SPS2",
                            Tr("vrcFuryHapticSocketGizmo.legacySocketOverride")
                        ),
                        Color.gray,
                        true,
                        true
                    );
                }
            }
        }

        internal static void DrawEditableLegacyOffset(VRCFuryHapticSocket socket) {
            if (socket == null) return;
            if (!socket.overrideLegacyOffset) return;
            if (Tools.hidden || EditorUtility.IsPersistent(socket)) return;
            if (Tools.current != Tool.Move && Tools.current != Tool.Transform) return;

            var owner = socket.owner();
            var socketTransformWorld = new TransformData(owner)
                                       * VRCFuryHapticSocketEditor.GetSocketTransformLocal(socket);

            EditorGUI.BeginChangeCheck();
            var offsetWorld = socketTransformWorld.TransformPoint(socket.legacyOffsetLocal);
            var handleRotation = Tools.pivotRotation == PivotRotation.Local
                ? socketTransformWorld.rotation
                : Quaternion.identity;
            var newOffsetWorld = Handles.PositionHandle(offsetWorld, handleRotation);
            if (EditorGUI.EndChangeCheck()) {
                Undo.RecordObject(socket, Tr("vrcFuryHapticSocketGizmo.moveSpsLegacyLight"));
                socket.legacyOffsetLocal = socketTransformWorld.InverseTransformPoint(newOffsetWorld);
                socket.Dirty();
            }
        }

        private class GizmoCache {
            public long version = -1;
            public Matrix4x4 transform;
            public VRCFurySocketGizmo.SocketGizmoData data;
            public TransformData localFrame;
            public (DeformationNode node, Vector3 offset)? legacyPreview;
        }

        private static readonly ConditionalWeakTable<VRCFuryHapticSocket, GizmoCache> gizmoCache =
            new ConditionalWeakTable<VRCFuryHapticSocket, GizmoCache>();

        internal static (
            VRCFurySocketGizmo.SocketGizmoData data,
            TransformData localFrame,
            (DeformationNode node, Vector3 offset)? legacyPreview
        ) GetEditorPreview(VRCFuryHapticSocket socket) {
            var cache = gizmoCache.GetOrCreateValue(socket);
            var transform = socket.transform.localToWorldMatrix;
            if (cache.version == EditorChanges.NonTransformVersion && cache.transform == transform)
                return (cache.data, cache.localFrame, cache.legacyPreview);

            var copy = VRCFuryComponentEditor.CreateUpgradedClone(socket, out var cloneObject);
            try {
                var baker = VRCFuryPerFrameInjector.GetPerFrameInjector(socket.owner())
                    .GetService<VRCFuryHapticSocketBaker>();
                cache.data = baker.GetGizmoData(copy);
                cache.localFrame = VRCFuryHapticSocketEditor.GetSocketTransformLocal(copy);
                cache.legacyPreview = null;
                if (copy.overrideLegacyOffset && cache.data.nodes.Length > 0) {
                    var hole = VRCFuryHapticSocketEditor.IsLegacyLightHole(copy, cache.data.nodes);
                    var legacyNode = new DeformationNode { collapse = hole, twoWay = !hole };
                    cache.legacyPreview = (legacyNode, copy.legacyOffsetLocal);
                }
            } finally {
                UnityEngine.Object.DestroyImmediate(cloneObject);
            }
            cache.version = EditorChanges.NonTransformVersion;
            cache.transform = transform;
            return (cache.data, cache.localFrame, cache.legacyPreview);
        }

        [DrawGizmo(GizmoType.Selected | GizmoType.NonSelected | GizmoType.Pickable)]
        static void DrawGizmo2(VRCFuryHapticSocket socket, GizmoType gizmoType) {
            var owner = socket.owner();
            var (data, localFrame, preview) = GetEditorPreview(socket);
            var worldStart = owner.TransformPoint(localFrame.position);
            var worldRotation = owner.worldRotation * localFrame.rotation;
            (DeformationNode node, Vector3 position, Quaternion rotation)? legacy = null;
            if (!EditorApplication.isPlaying && preview.HasValue) {
                var (node, offset) = preview.Value;
                legacy = (node, owner.TransformPoint(localFrame.TransformPoint(offset)), worldRotation);
            }
            DrawGizmo(owner, data, worldStart, worldRotation, legacy);
        }
    }
}
