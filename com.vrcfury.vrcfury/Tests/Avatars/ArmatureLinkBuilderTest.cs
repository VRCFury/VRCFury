namespace VF.Tests {
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using NUnit.Framework;
    using UnityEditor;
    using UnityEditor.UIElements;
    using UnityEngine;
    using UnityEngine.UIElements;
    using VF.Builder;
    using VF.Feature;
    using VF.Inspector;
    using VF.Model;
    using VF.Model.Feature;
    using VF.Service;
    using VF.Utils;
    using Object = UnityEngine.Object;

    internal class ArmatureLinkBuilderTest : ObjectReferenceTestBase {
        [Test]
        public void LinkFromAndAutomaticSettingsApplyTogether() {
            var root = new GameObject("Avatar");
            var panelOwner = ScriptableObject.CreateInstance<PanelSettings>();
            IPanel panel = null;
            VRCFury component = null;
            try {
                var prop = new GameObject("Prop");
                prop.transform.SetParent(root.transform);
                var clothing = new GameObject("Clothing bone");
                clothing.transform.SetParent(root.transform);
                root.AddComponent<SkinnedMeshRenderer>().rootBone = clothing.transform;
                component = root.AddComponent<VRCFury>();

                using var serialized = new SerializedObject(component);
                var content = serialized.FindProperty(nameof(VRCFury.content));
                content.managedReferenceValue = new ArmatureLink { skinRewriteScalingFactor = 9 };
                ArmatureLinkBuilder.SetLinkFrom(content, clothing);
                Assert.That(serialized.ApplyModifiedPropertiesWithoutUndo(), Is.True);
                var link = (ArmatureLink)component.content;
                Assert.That(link.propBone, Is.SameAs(clothing));
                Assert.That(link.recursive && link.alignPosition && link.alignRotation && link.alignScale, Is.True);
                Assert.That(link.skinRewriteScalingFactor, Is.EqualTo(1));

                content.FindPropertyRelative(nameof(ArmatureLink.skinRewriteScalingFactor)).floatValue = 9;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                var gui = ArmatureLinkBuilder.Editor(content, link, null);
                var panelType = typeof(VisualElement).Assembly.GetType("UnityEngine.UIElements.Panel");
                panel = (IPanel)panelType.GetMethod("CreateEditorPanel", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { panelOwner });
                panel.visualTree.Add(gui);
                Undo.IncrementCurrentGroup();
                gui.Q<ObjectField>("LinkFrom").value = prop;
                link = (ArmatureLink)component.content;
                Assert.That(link.propBone, Is.SameAs(prop));
                Assert.That(link.recursive || link.alignPosition || link.alignRotation || link.alignScale, Is.False);
                Assert.That(link.skinRewriteScalingFactor, Is.EqualTo(1));

                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                link = (ArmatureLink)component.content;
                Assert.That(link.propBone, Is.SameAs(clothing));
                Assert.That(link.skinRewriteScalingFactor, Is.EqualTo(9));
            } finally {
                (panel as IDisposable)?.Dispose();
                if (component != null) Undo.ClearUndo(component);
                Object.DestroyImmediate(panelOwner);
                Object.DestroyImmediate(root);
            }
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void ArmatureShowsOffsetsForAllTargetsWhenRequestedOrAlreadyUsed(bool showOffset, bool existingOffset) {
            var owner = ScriptableObject.CreateInstance<Fields>();
            try {
                owner.targets.Add(new ObjectReference());
                owner.targets.Add(new ObjectReference { offset = existingOffset ? "Child" : "" });
                using (var serialized = new SerializedObject(owner)) {
                    var gui = ArmatureLinkBuilder.LinkTargetsEditor(serialized.FindProperty("targets"), showOffset);
                    var list = gui.Q<ListView>();
                    for (var i = 0; i < 2; i++) {
                        var row = list.makeItem();
                        list.bindItem(row, i);
                        Assert.That(row.Query<Label>().ToList().Any(label => label.text == "Offset Path"),
                            Is.EqualTo(showOffset || existingOffset));
                        list.unbindItem(row, i);
                    }
                }
            } finally {
                Object.DestroyImmediate(owner);
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(3)]
        public void ArmatureTargetsOnlyUseAListForMultipleOrMissingEntries(int count) {
            var owner = ScriptableObject.CreateInstance<Fields>();
            try {
                for (var i = 0; i < count; i++) owner.targets.Add(new ObjectReference());
                using (var serialized = new SerializedObject(owner)) {
                    var gui = ArmatureLinkBuilder.LinkTargetsEditor(serialized.FindProperty("targets"));
                    var list = gui.Q<ListView>();
                    Assert.That(list == null, Is.EqualTo(count == 1));
                    if (count == 1) {
                        Assert.That(gui.Query<PopupField<string>>().ToList()
                            .Count(field => field.choices.Contains("Object Reference")), Is.EqualTo(1));
                    } else {
                        var row = list.makeItem();
                        for (var i = 0; i < count; i++) {
                            list.bindItem(row, i);
                            Assert.That(row.Query<Label>().ToList()
                                .Where(label => label.text.StartsWith("Fallback #")).Select(label => label.text),
                                Is.EqualTo(i == 0 ? new string[0] : new[] { $"Fallback #{i}" }));
                            list.unbindItem(row, i);
                        }
                    }
                }
            } finally {
                Object.DestroyImmediate(owner);
            }
        }

        [Test]
        public void BoneOffsetsAndArmatureLinkShareTheCachedResolver() {
            var root = new GameObject("Avatar");
            var target = new GameObject("Target");
            var prop = new GameObject("Prop");
            target.transform.SetParent(root.transform);
            prop.transform.SetParent(root.transform);
            Avatar rig = null;
            try {
                var (humanoid, _, hips) = HumanoidTestRig.Create(root);
                rig = humanoid;
                target.transform.SetParent(hips, false);
                root.AddComponent<Animator>().avatar = rig;
                var bones = VRCFArmatureCache.GetPerFrame(root);
                var reference = new ObjectReference { offset = "Target" };
                var paths = VRCFObjectPathCache.GetPerFrame(root);
                Assert.That((GameObject)reference.Resolve(root, paths, bones), Is.SameAs(target));
                var model = new ArmatureLink { propBone = prop };
                model.linkTo.Clear();
                model.linkTo.Add(reference);
                var links = ArmatureLinkService.GetLinks(model, root, paths, bones);
                Assert.That((GameObject)links.mergeBones.Single().Item2, Is.SameAs(target));
            } finally {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(rig);
            }
        }
    }
}
