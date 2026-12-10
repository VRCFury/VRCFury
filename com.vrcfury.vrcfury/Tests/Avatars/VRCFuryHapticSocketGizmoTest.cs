using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using VF.Builder.Haptics;
using VF.Component;
using VF.Inspector;
using VF.Utils;
using Object = UnityEngine.Object;

namespace VF.Tests {
    internal class VRCFuryHapticSocketGizmoTest {
        [TestCase(false)]
        [TestCase(true)]
        public void GizmoNodesCarryTheEntranceRadiusOffsetWhenDeformationIsEnabled(bool radiusOffset) {
            var obj = new GameObject("Socket");
            try {
                var socket = obj.AddComponent<VRCFuryHapticSocket>();
                socket.addLight = VRCFuryHapticSocket.AddLight.None;
                socket.useRadiusOffset = radiusOffset;
                var (data, _, _) = VRCFuryHapticSocketGizmo.GetEditorPreview(socket);
                Assert.That(data.nodes, Is.Empty);

                socket.addLight = VRCFuryHapticSocket.AddLight.Hole;
                EditorChanges.Changed();
                var (enabled, _, _) = VRCFuryHapticSocketGizmo.GetEditorPreview(socket);
                Assert.That(enabled.nodes[0].radiusOffset, Is.EqualTo(radiusOffset));
            } finally {
                Object.DestroyImmediate(obj);
            }
        }

        [Test]
        public void CachedDataObservesEditsAndKeepsLiveStopReferences() {
            var obj = new GameObject("Socket");
            var stop = new GameObject("Stop");
            try {
                var socket = obj.AddComponent<VRCFuryHapticSocket>();
                socket.addLight = VRCFuryHapticSocket.AddLight.Hole;
                socket.guidedPathStops.Add(new VRCFuryHapticSocket.GuidedPathStop { transform = stop.transform });
                var (data, _, legacyPreview) = VRCFuryHapticSocketGizmo.GetEditorPreview(socket);
                Assert.That(legacyPreview, Is.Null);
                Assert.That(data.nodes[1].collapse, Is.True);
                Assert.That(data.nodes[1].radiusOffset, Is.False);
                var playGizmo = obj.AddComponent<VRCFurySocketGizmo>();
                playGizmo.data = data;
                playGizmo.bakeRoot = stop;
                Assert.That(playGizmo.IsVisible, Is.True);
                stop.SetActive(false);
                Assert.That(playGizmo.IsVisible, Is.False);
                stop.SetActive(true);
                using var serialized = new SerializedObject(playGizmo);
                var serializedStop = serialized.FindProperty("data").FindPropertyRelative("nodes").GetArrayElementAtIndex(1);
                Assert.That(serializedStop.FindPropertyRelative("source").objectReferenceValue, Is.EqualTo(stop.transform));
                for (var i = 0; i < 100; i++) {
                    Assert.That(VRCFuryHapticSocketGizmo.GetEditorPreview(socket).data, Is.SameAs(data));
                }
                stop.transform.position = Vector3.forward;
                EditorChanges.Changed(transformsOnly: true);
                Assert.That(VRCFuryHapticSocketGizmo.GetEditorPreview(socket).data, Is.SameAs(data),
                    "Stop transforms are read live and must not clone/upgrade the socket again");
                Assert.That(data.nodes[1].source.position, Is.EqualTo(Vector3.forward));

                socket.position = Vector3.right;
                socket.addLight = VRCFuryHapticSocket.AddLight.Ring;
                socket.overrideLegacyOffset = true;
                socket.guidedPathStops[0].useRadiusOffset = true;
                EditorChanges.Changed();
                var (changed, changedFrame, changedLegacy) = VRCFuryHapticSocketGizmo.GetEditorPreview(socket);
                Assert.That(changed, Is.Not.SameAs(data));
                Assert.That(changedFrame.position, Is.EqualTo(Vector3.right));
                Assert.That(changed.nodes[1].collapse, Is.False);
                Assert.That(changedLegacy?.node.collapse, Is.True);
                Assert.That(changed.nodes[1].radiusOffset, Is.True);

                socket.addLight = VRCFuryHapticSocket.AddLight.None;
                socket.overrideLegacySocketType = true;
                EditorChanges.Changed();
                var (disabled, _, disabledLegacy) = VRCFuryHapticSocketGizmo.GetEditorPreview(socket);
                Assert.That(disabled.nodes, Is.Empty);
                Assert.That(disabledLegacy, Is.Null);
            } finally {
                Object.DestroyImmediate(obj);
                Object.DestroyImmediate(stop);
            }
        }

        [Test]
        public void LegacyPrefabIsUpgradedWithoutChangingItAndRefreshesWhenScaled() {
            var path = "Assets/VRCFuryHapticSocketGizmoTest-" + Guid.NewGuid().ToString("N") + ".prefab";
            var obj = new GameObject("Legacy socket");
            GameObject instance = null;
            try {
                var socket = obj.AddComponent<VRCFuryHapticSocket>();
                socket.Version = 0;
                socket.name = "D P S old socket";
                socket.overrideLegacyOffset = true;
#pragma warning disable 0612
                socket.legacyOffset = Vector3.forward * 0.2f;
#pragma warning restore 0612
                using var serialized = new SerializedObject(socket);
                serialized.FindProperty("offsetsInLocalUnits").boolValue = false;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                obj.transform.localScale = Vector3.one * 2;
                var prefab = PrefabUtility.SaveAsPrefabAsset(obj, path);
                instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                var original = instance.GetComponent<VRCFuryHapticSocket>();
                var before = EditorJsonUtility.ToJson(original);
                var (data, _, legacyPreview) = VRCFuryHapticSocketGizmo.GetEditorPreview(original);
                Assert.That(data.name, Is.EqualTo(HapticUtils.GetFallbackId(original.owner())));
                Assert.That(legacyPreview?.offset.z, Is.EqualTo(0.1f).Within(0.00001f));
                Assert.That(VRCFuryHapticSocketGizmo.GetEditorPreview(original).data, Is.SameAs(data));
                Assert.That(EditorJsonUtility.ToJson(original), Is.EqualTo(before));
                Assert.That(PrefabUtility.HasPrefabInstanceAnyOverrides(instance, false), Is.False);

                instance.transform.localScale = Vector3.one * 4;
                var scaled = VRCFuryHapticSocketGizmo.GetEditorPreview(original);
                Assert.That(scaled.legacyPreview?.offset.z, Is.EqualTo(0.05f).Within(0.00001f));
                Assert.That(original.Version, Is.EqualTo(0));
                Assert.That(original.name, Is.EqualTo("D P S old socket"));
            } finally {
                if (instance != null) Object.DestroyImmediate(instance);
                Object.DestroyImmediate(obj);
                AssetDatabase.DeleteAsset(path);
            }
        }
    }
}
