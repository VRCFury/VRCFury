using NUnit.Framework;
using UnityEngine;
using VF.Builder.Haptics;

namespace VF.Tests {
    internal class SpsAutoRiggerTest {
        [TestCase(true)]
        [TestCase(false)]
        public void PreservesBoundRootAndReplacesMissingRoot(bool bound) {
            var owner = new GameObject("Renderer");
            var mesh = SkinningTestMeshes.SingleInfluenceTriangle(new[] {
                new Vector3(.01f, 0, -.1f),
                new Vector3(0, .01f, .1f),
                new Vector3(-.01f, 0, .2f)
            }, indicesOnly: bound);
            var skin = owner.AddComponent<SkinnedMeshRenderer>();
            try {
                var bone = new GameObject("Original bone").transform;
                bone.SetParent(owner.transform, false);
                var originalBindPose = Matrix4x4.Translate(Vector3.right * .01f);
                mesh.bindposes = new[] { originalBindPose };
                skin.sharedMesh = mesh;
                skin.bones = new[] { bound ? bone : null };

                SpsAutoRigger.AutoRig(skin, owner, .2f, .01f, null, null);

                var bakedMesh = skin.sharedMesh;
                var weight = bakedMesh.boneWeights[0];
                var root = skin.bones[weight.boneIndex0];
                Assert.That(weight.weight0, Is.EqualTo(1));
                if (bound) {
                    Assert.That(root, Is.SameAs(bone));
                    Assert.That(bakedMesh.bindposes[weight.boneIndex0], Is.EqualTo(originalBindPose));
                } else {
                    Assert.That(root, Is.Not.Null);
                    Assert.That(root.parent, Is.EqualTo(owner.transform));
                }
            } finally {
                if (skin.sharedMesh != null && skin.sharedMesh != mesh) Object.DestroyImmediate(skin.sharedMesh);
                Object.DestroyImmediate(owner);
                Object.DestroyImmediate(mesh);
            }
        }
    }
}
