using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace VF.Tests {
    internal static class SkinningTestMeshes {
        public static Mesh SingleInfluenceTriangle(Vector3[] vertices, bool indicesOnly = true) {
            var mesh = new Mesh();
            if (indicesOnly) {
                mesh.SetVertexBufferParams(
                    vertices.Length,
                    new VertexAttributeDescriptor(VertexAttribute.Position, dimension: 3, stream: 0),
                    new VertexAttributeDescriptor(VertexAttribute.BlendIndices, VertexAttributeFormat.UInt32, 1, 1)
                );
                mesh.SetVertexBufferData(vertices, 0, 0, vertices.Length, stream: 0);
                mesh.SetVertexBufferData(new uint[vertices.Length], 0, 0, vertices.Length, stream: 1);
            } else {
                mesh.vertices = vertices;
                mesh.boneWeights = Enumerable.Repeat(new BoneWeight { weight0 = 1 }, vertices.Length).ToArray();
            }
            mesh.triangles = new[] { 0, 1, 2 };
            mesh.bindposes = new[] { Matrix4x4.identity };
            return mesh;
        }
    }
}
