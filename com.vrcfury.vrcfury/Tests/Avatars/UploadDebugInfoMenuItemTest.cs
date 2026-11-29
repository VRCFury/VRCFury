using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using VF.Builder;
using VF.Menu;
using VF.Model;
using VF.Model.Feature;
using VF.Model.StateAction;
using VF.Utils;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using Object = UnityEngine.Object;

namespace VF.Tests {
    internal class UploadDebugInfoMenuItemTest {
        [Test]
        public void ArchivesTheTestBuildWithBackupsAndRestoresTheDebugSetting() {
            const string setting = "com.vrcfury.createDebugCopy";
            var previousSetting = SessionState.GetBool(setting, false);
            var root = new GameObject("Zip" + Guid.NewGuid().ToString("N").Substring(0, 12));
            var buildFolder = TmpFilePackage.GetPath() + "/Builds/" + root.name;
            var menu = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
            var parameters = ScriptableObject.CreateInstance<VRCExpressionParameters>();
            string archive = null;
            try {
                SessionState.SetBool(setting, false);
                var avatar = root.AddComponent<VRCAvatarDescriptor>();
                avatar.customizeAnimationLayers = true;
                avatar.baseAnimationLayers = new[] {
                    new VRCAvatarDescriptor.CustomAnimLayer { type = VRCAvatarDescriptor.AnimLayerType.FX },
                    new VRCAvatarDescriptor.CustomAnimLayer { type = VRCAvatarDescriptor.AnimLayerType.Action }
                };
                avatar.specialAnimationLayers = Array.Empty<VRCAvatarDescriptor.CustomAnimLayer>();
                parameters.parameters = Array.Empty<VRCExpressionParameters.Parameter>();
                VRCAvatarUtils.SetAvatarMenu(avatar, menu);
                VRCAvatarUtils.SetAvatarParams(avatar, parameters);
                var marker = new GameObject("Marker");
                marker.transform.SetParent(root.transform, false);
                var toggle = new Toggle { name = "Show Marker" };
                toggle.state.actions.Add(new ObjectToggleAction { obj = marker });
                root.AddComponent<VRCFury>().content = toggle;

                archive = UploadDebugInfoMenuItem.CreateArchive(root);

                Assert.That(DebugCopyMenuItem.Get(), Is.False);
                Assert.That(avatar.expressionsMenu, Is.SameAs(menu));
                Assert.That(avatar.expressionParameters, Is.SameAs(parameters));
                Assert.That(GameObject.Find(root.name + "(Clone)"), Is.Null);
                Assert.That(archive, Is.Not.Null);
                using var zip = ZipFile.OpenRead(archive);
                var names = zip.Entries.Select(entry => entry.FullName).ToArray();
                var archiveRoot = root.name + "/";
                Assert.That(names, Does.Contain(archiveRoot + "_ work_log.txt"));
                Assert.That(names, Does.Contain(archiveRoot + "Backups/Start/Parameters.asset"));
                Assert.That(names, Does.Contain(archiveRoot + "Backups/BeforeVrcf/Menu.asset"));
                Assert.That(names, Does.Contain(archiveRoot + "Backups/AfterVrcf/FX.controller"));
                Assert.That(names, Does.Contain(archiveRoot + "Backups/End/FX.controller.meta"));
                Assert.That(names, Has.None.EndsWith(".prefab").And.None.EndsWith(".unity"));
            } finally {
                SessionState.SetBool(setting, previousSetting);
                if (archive != null) File.Delete(archive);
                AssetDatabase.DeleteAsset(buildFolder);
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(menu);
                Object.DestroyImmediate(parameters);
            }
        }
    }
}
