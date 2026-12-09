using NUnit.Framework;
using UnityEngine;
using VF.Utils;

namespace VF.Tests {
    internal class RendererExtensionsTest {
        [Test]
        public void MeshRendererWithoutFilterHasNoAssignedMesh() {
            var go = new GameObject("Renderer");
            try {
                var renderer = go.AddComponent<MeshRenderer>();
                Assert.That(renderer.GetAssignedMesh(), Is.Null);
                Assert.That(renderer.GetMeshForReading(), Is.Null);
            } finally {
                Object.DestroyImmediate(go);
            }
        }
    }
}
