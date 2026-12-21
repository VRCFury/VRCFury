using static VF.Localization.VFLocale;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace VF.Utils {
    internal static class BlendshapeUtils {
        public static void RenameBlendshapeCurves(
            IEnumerable<VFAvatarController> controllers,
            SkinnedMeshRenderer skin,
            IDictionary<string, string> renames
        ) {
            if (renames.Count == 0) return;
            var target = skin.owner();
            var properties = renames.ToDictionary(pair => "blendShape." + pair.Key, pair => "blendShape." + pair.Value);
            bool Matches(VFBinding binding) => binding.type == typeof(SkinnedMeshRenderer)
                && properties.ContainsKey(binding.propertyName) && binding.Targets(target);
            foreach (var controller in controllers) {
                foreach (var clip in controller.GetClips()) {
                    // Remove the old names first so a simultaneous rename can swap two shapes.
                    var curves = clip.curveEntries.Where(p => p.Value.curve.IsFloat && Matches(p.Key)).ToArray();
                    foreach (var (binding, _) in curves) clip.SetCurve(binding, null);
                    foreach (var (binding, entry) in curves)
                        clip.SetEntry(binding.WithPropertyName(properties[binding.propertyName]), entry);
                }
            }
        }

        public static void RenameBlendshapes(SkinnedMeshRenderer skin, IDictionary<string, string> renames) {
            if (renames.Count == 0) return;
            var originalMesh = skin.GetMeshForReading();
            if (originalMesh == null) return;
            var blendshapeCount = originalMesh.blendShapeCount;
            var weights = Enumerable.Range(0, blendshapeCount)
                .Select(skin.GetBlendShapeWeight)
                .ToArray();

            var mesh = skin.GetMutableMesh(Tr("blendshapeUtils.renamedBlendshapesForFace"), forceClone: true);
            mesh.ClearBlendShapes();
            var frames = new BlendshapeFrameBuffer(mesh.vertexCount);
            for (var index = 0; index < blendshapeCount; index++) {
                var originalName = originalMesh.GetBlendShapeName(index);
                var name = renames.TryGetValue(originalName, out var renamed) ? renamed : originalName;
                frames.CopyShape(originalMesh, index, mesh, name);
                skin.SetBlendShapeWeight(index, weights[index]);
            }
            mesh.Dirty();
        }

        internal class BlendshapeFrameBuffer {
            private readonly Vector3[] positions;
            private readonly Vector3[] normals;
            private readonly Vector3[] tangents;

            public BlendshapeFrameBuffer(int vertexCount) {
                positions = new Vector3[vertexCount];
                normals = new Vector3[vertexCount];
                tangents = new Vector3[vertexCount];
            }

            public void CopyShape(Mesh source, int index, Mesh destination, string name) {
                var count = source.GetBlendShapeFrameCount(index);
                for (var frame = 0; frame < count; frame++) {
                    source.GetBlendShapeFrameVertices(index, frame, positions, normals, tangents);
                    destination.AddBlendShapeFrame(
                        name,
                        source.GetBlendShapeFrameWeight(index, frame),
                        positions,
                        normals,
                        tangents
                    );
                }
            }
        }

    }
}
