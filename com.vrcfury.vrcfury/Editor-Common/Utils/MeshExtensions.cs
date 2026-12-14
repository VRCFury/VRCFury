using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace VF.Utils {
    internal static class MeshExtensions {
        public static bool HasSkinningData(this Mesh mesh) {
            // A single influence per vertex can be stored as an index with an implicit weight of one.
            return mesh != null && mesh.bindposeCount > 0 && mesh.HasVertexAttribute(VertexAttribute.BlendIndices);
        }

        public static void ForceReadable(this Mesh mesh) {
            if (mesh.isReadable) return;
            using var so = new SerializedObject(mesh);
            var sp = so.FindProperty("m_IsReadable");
            sp.boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
