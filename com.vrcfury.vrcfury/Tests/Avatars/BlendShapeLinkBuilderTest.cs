using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VF.Builder;
using VF.Feature;
using VF.Feature.Base;
using VF.Model;
using VF.Model.Feature;
using VF.Service;
using VF.Utils;
using VRC.SDK3.Avatars.Components;

namespace VF.Tests {
    internal class BlendShapeLinkBuilderTest {
        [Test]
        public void ReportsOnlyChangedWeightsUnderTheLinkOwner() {
            var root = new GameObject("Avatar");
            var baseMesh = new Mesh();
            var linkedMesh = new Mesh();
            try {
                var injector = VRCFuryInjectorBuilder.GetInjector(root.AddComponent<VRCAvatarDescriptor>());
                var baseSkin = CreateSkin(root, "Base", baseMesh, "Smile", "Blink");
                var linked = CreateSkin(root, "Linked", linkedMesh, "Smile", "Blink");
                baseSkin.SetBlendShapeWeight(0, 75);
                linked.SetBlendShapeWeight(0, 25);
                var model = new BlendShapeLink {
                    baseObj = baseSkin.name,
                    linkSkins = { new BlendShapeLink.LinkSkin { renderer = linked } }
                };
                var builder = (BlendShapeLinkBuilder)FeatureFinder.GetBuilder(model, root, injector);
                BuildScope.Run("Link", root, builder.Apply);
                var report = injector.GetService<AnimationBindingReportService>();
                report.CollectAnimationSources();
                report.AttachDebugComponents();

                Assert.That(linked.GetBlendShapeWeight(0), Is.EqualTo(75));
                var change = linked.owner().GetComponent<VRCFuryDebugInfo>().propertyChanges.Single();
                Assert.That(change.owner, Is.EqualTo(root));
                Assert.That(change.componentPath, Is.EqualTo("Link"));
                Assert.That(change.change, Is.EqualTo("Smile   25 → 75"));
            } finally {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(baseMesh);
                Object.DestroyImmediate(linkedMesh);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MatchesExactNamesBeforeUnambiguousLooseNames(bool exactMatch) {
            var root = new GameObject("Avatar");
            var baseMesh = new Mesh();
            var linkedMesh = new Mesh();
            try {
                var baseSkin = CreateSkin(
                    root,
                    "Base",
                    baseMesh,
                    "Direct",
                    "Blink Left",
                    "Smile"
                );
                var linkedSkin = CreateSkin(
                    root,
                    "Linked",
                    linkedMesh,
                    "Direct",
                    "d irect",
                    "blinkLEFT",
                    "SMILE",
                    "s mile"
                );
                var model = new BlendShapeLink {
                    baseObj = baseSkin.name,
                    exactMatch = exactMatch,
                    linkSkins = {
                        new BlendShapeLink.LinkSkin { renderer = linkedSkin }
                    }
                };
                var models = new[] { model };
                var linked = BlendShapeLinkBuilder.GetLinkedBlendshapes(root, models, linkedSkin);
                Assert.That(linked.Contains("Direct"), Is.True);
                Assert.That(linked.Contains("d irect"), Is.False);
                Assert.That(linked.Contains("blinkLEFT"), Is.EqualTo(!exactMatch));
                Assert.That(linked.Contains("SMILE"), Is.False);
                Assert.That(linked.Contains("s mile"), Is.False);
            } finally {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(baseMesh);
                Object.DestroyImmediate(linkedMesh);
            }
        }

        private static SkinnedMeshRenderer CreateSkin(
            GameObject root,
            string name,
            Mesh mesh,
            params string[] shapes
        ) {
            var skin = new GameObject(name).AddComponent<SkinnedMeshRenderer>();
            skin.transform.SetParent(root.transform);
            mesh.vertices = new[] { Vector3.zero };
            var delta = new[] { Vector3.right };
            foreach (var shape in shapes) mesh.AddBlendShapeFrame(shape, 100, delta, null, null);
            skin.sharedMesh = mesh;
            return skin;
        }
    }
}
