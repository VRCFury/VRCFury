using System.Linq;
using NUnit.Framework;
using UnityEngine;
using VF.Builder;
using VF.Model;
using VF.Service;
using VF.Utils;
using VF.Utils.Controller;
using VRC.SDK3.Avatars.Components;

namespace VF.Tests {
    internal class AvatarBindingStateServiceTest {
        [Test]
        public void ReportsMaterialSwapAndPropertyAfterApplyingTheClip() {
            var root = new GameObject("Avatar");
            var original = new Material(Shader.Find("Unlit/Color")) { name = "Original" };
            var replacement = new Material(original) { name = "Replacement" };
            try {
                var injector = VRCFuryInjectorBuilder.GetInjector(root.AddComponent<VRCAvatarDescriptor>());
                var renderer = GameObjects.Create("Prop", root).AddComponent<MeshRenderer>();
                renderer.sharedMaterial = original;
                var clip = VFClip.Create("Swap");
                clip.SetCurve(renderer, "material._Color.r", 0f);
                clip.SetCurve(renderer, "m_Materials.Array.data[0]", replacement);
                injector.GetService<AvatarBindingStateService>().ApplyClip(clip, "Swap");
                var report = injector.GetService<AnimationBindingReportService>();
                report.CollectAnimationSources();
                report.AttachDebugComponents();

                var changes = renderer.owner().GetComponent<VRCFuryDebugInfo>().propertyChanges;
                Assert.That(changes, Has.Length.EqualTo(2));
                Assert.That(changes.Any(c => c.change.Contains("material._Color.r   1 → 0")), Is.True);
                Assert.That(changes.Any(c => c.change.Contains("Original") && c.change.Contains("Replacement")), Is.True);
            } finally {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(original);
                Object.DestroyImmediate(replacement);
            }
        }

        [Test]
        public void ReportsOnlyChangesEvenWithoutAnimatorLayers() {
            var root = new GameObject("Avatar");
            try {
                var avatar = root.AddComponent<VRCAvatarDescriptor>();
                var injector = VRCFuryInjectorBuilder.GetInjector(avatar);
                var obj = new GameObject("Prop");
                obj.transform.parent = root.transform;
                var clip = VFClip.Create("Hide");
                clip.SetEnabled(obj, false);
                var bindingState = injector.GetService<AvatarBindingStateService>();
                BuildScope.Run("First", root, () => bindingState.ApplyClip(clip, "First"));
                bindingState.ApplyClip(clip, "No change");
                var report = injector.GetService<AnimationBindingReportService>();
                report.CollectAnimationSources();
                report.AttachDebugComponents();
                var change = obj.asVf().GetComponent<VRCFuryDebugInfo>().propertyChanges.Single();
                Assert.That(change.componentPath, Is.EqualTo("First"));
                Assert.That(change.owner, Is.EqualTo(root));
                Assert.That(change.change, Does.StartWith("GameObject / m_IsActive"));
                Assert.That(change.change, Does.Contain("1 → 0"));
            } finally {
                Object.DestroyImmediate(root);
            }
        }
    }
}
