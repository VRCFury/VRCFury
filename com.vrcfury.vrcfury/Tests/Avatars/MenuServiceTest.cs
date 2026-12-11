using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using VF.Builder;
using VF.Component;
using VF.Model;
using VF.Model.Feature;
using VF.Service;
using VF.Utils;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
using Object = UnityEngine.Object;
using Control = VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu.Control;

namespace VF.Tests {
    internal class MenuServiceTest {
        [Test]
        public void BuildRecordsMenuChangesOnlyInTheMenuChangesSection() {
            var root = new GameObject("MenuLog" + Guid.NewGuid().ToString("N").Substring(0, 8));
            var original = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
            var source = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
            var originalPacked = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
            var imported = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
            var authoredMore = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
            var importedParams = ScriptableObject.CreateInstance<VRCExpressionParameters>();
            string outputDir = null;
            try {
                root.AddComponent<Animator>();
                var avatar = root.AddComponent<VRCAvatarDescriptor>();
                avatar.customExpressions = true;
                avatar.expressionsMenu = original;
                original.controls.Add(new Control { name = "Source", type = Control.ControlType.SubMenu, subMenu = source });
                original.controls.Add(new Control { name = "Packed", type = Control.ControlType.SubMenu, subMenu = originalPacked });
                originalPacked.controls.Add(new Control { name = "More", type = Control.ControlType.SubMenu, subMenu = authoredMore });
                source.controls.Add(new Control {
                    name = "Move Me",
                    type = Control.ControlType.Button,
                    icon = Texture2D.whiteTexture
                });
                source.controls.Add(new Control { name = "Remove Me", type = Control.ControlType.Button });
                imported.name = "Imported menu";
                imported.controls.Add(new Control { name = "More", type = Control.ControlType.SubMenu, subMenu = authoredMore });
                var limit = VRCExpressionsMenu.MAX_CONTROLS;
                if (limit > 1000) limit = 8;
                for (var i = 0; i < limit; i++) {
                    imported.controls.Add(new Control { name = $"Imported {i}", type = Control.ControlType.Button });
                }
                imported.controls[0].parameter = new Control.Parameter { name = "DiscardedParam" };
                imported.controls[1].parameter = new Control.Parameter { name = "ImportedParam" };
                imported.controls[2].parameter = new Control.Parameter { name = "ImportedParam" };
                importedParams.parameters = new[] {
                    new VRCExpressionParameters.Parameter { name = "ImportedParam", valueType = VRCExpressionParameters.ValueType.Bool },
                    new VRCExpressionParameters.Parameter { name = "DiscardedParam", valueType = VRCExpressionParameters.ValueType.Bool }
                };

                root.AddComponent<VRCFury>().content = new FullController {
                    menus = { new FullController.MenuEntry { menu = imported, prefix = "Packed" } },
                    prms = { new FullController.ParamsEntry { parameters = importedParams } }
                };
                root.AddComponent<VRCFury>().content = new Toggle { name = "Packed/Added" };
                root.AddComponent<VRCFury>().content = new MoveMenuItem { fromPath = "Source/Move Me", toPath = "Source/Move Me" };
                root.AddComponent<VRCFury>().content = new MoveMenuItem { fromPath = "Source/Move Me", toPath = "Packed/Moved" };
                root.AddComponent<VRCFury>().content = new MoveMenuItem { fromPath = "Source/Remove Me", toPath = "" };
                root.AddComponent<VRCFury>().content = new SetIcon { path = "Packed/Moved", icon = Texture2D.grayTexture };
                root.AddComponent<VRCFury>().content = new SetIcon { path = "Source/Move Me", icon = Texture2D.whiteTexture };
                root.AddComponent<VRCFury>().content = new SetIcon { path = "Source/Move Me", icon = Texture2D.blackTexture };
                root.AddComponent<VRCFury>().content = new ReorderMenuItem { path = "Packed/Moved", position = 2 };
                root.AddComponent<VRCFury>().content = new OverrideMenuSettings { nextText = "More" };
                root.AddComponent<VRCFury>().content = new SpsOptions { menuIcon = Texture2D.whiteTexture };
                var socket = GameObjects.Create("Socket Object", root).AddComponent<VRCFuryHapticSocket>();
                socket.name = "Socket Menu";
                socket.addLight = VRCFuryHapticSocket.AddLight.None;

                var injector = VRCFuryInjectorBuilder.GetInjector(avatar);
                outputDir = injector.GetService<SaveAssetsService>().Session.OutputDir;
                VRCFuryBuilder.RunMain(root);
                injector.GetService<WorkLogService>().Write(outputDir);

                var lines = File.ReadAllLines(Directory.GetFiles(outputDir, "*.txt").Single());
                var start = Array.IndexOf(lines, "Menu Changes:");
                Assert.That(start, Is.GreaterThanOrEqualTo(0));
                var changes = lines.Skip(start + 1).TakeWhile(line => line.Length > 0).ToArray();
                var merge = changes.Single(line => line.Contains("Merged menu") && line.Contains("Imported menu"));
                var mergedControls = changes.Skip(Array.IndexOf(changes, merge) + 1).TakeWhile(line => line.StartsWith("  - "));
                var rewrite = changes.Single(line => line.Contains("Rewrote parameter ImportedParam"));
                var add = changes.Single(line => line.Contains("Added Toggle Packed/Added"));
                var sourceIcon = changes.Single(line => line.Contains("Changed icon of Source/Move Me"));
                var move = changes.Single(line => line.Contains("Moved Source/Move Me to Packed/Moved"));
                var icon = changes.Single(line => line.Contains("Changed icon of Packed/Moved"));
                var removal = changes.Single(line => line.Contains("Removed Source/Remove Me"));
                var reorder = changes.Single(line => line.Contains("Reordered Packed/Moved"));
                var split = changes.Single(line => line.Contains("Split Packed page 1 because"));

                Assert.That(merge, Does.Contain("FullControllerBuilder").And.Contain(root.name));
                var expectedControls = Enumerable.Range(0, limit).Select(i => $"  - Imported {i}");
                Assert.That(mergedControls, Is.EqualTo(expectedControls));
                Assert.That(rewrite, Does.Contain("on controls imported from").And.Contain("Imported menu"));
                Assert.That(changes, Has.None.Contains("Rewrote parameter DiscardedParam"));
                Assert.That(changes, Has.None.StartsWith("* Skipped "));
                Assert.That(add, Does.Contain("ToggleBuilder").And.Contain(root.name));
                var socketToggle = changes.Single(line => line.Contains("Added Toggle SPS/Socket Menu"));
                Assert.That(
                    socketToggle,
                    Does.Contain($"BakeHapticSocketsService.Apply on {root.name} → SPS Socket on {root.name}/Socket Object")
                );
                var spsIcon = changes.Single(line => line.Contains("Changed icon of SPS to"));
                Assert.That(spsIcon, Does.Contain("SpsOptionsService.MoveMenus").And.Contain("setting the SPS menu icon"));
                var autoToggle = changes.Single(line => line.Contains("Added Toggle SPS/<b>Auto"));
                Assert.That(autoToggle, Does.EndWith($"(BakeHapticSocketsService.Apply on {root.name})"));
                var legacyToggle = changes.Single(line => line.Contains("Added Toggle SPS/<b>Legacy Mode"));
                Assert.That(legacyToggle, Does.EndWith($"(SpsOptionsService.MoveMenus on {root.name})"));
                Assert.That(move, Does.Contain($"Move or Rename Menu Item #2 on {root.name}"));
                Assert.That(removal, Does.Contain($"Move or Rename Menu Item #3 on {root.name}"));
                Assert.That(sourceIcon, Does.Contain($"Override Menu Icon #3 on {root.name}"));
                Assert.That(
                    icon,
                    Does.Contain($"Override Menu Icon #1 on {root.name}")
                        .And.Contain("after processing the move rule from Source/Move Me to Packed/Moved")
                );
                Assert.That(reorder, Does.Contain($"Reorder Menu Item on {root.name}"));
                Assert.That(
                    split,
                    Does.Contain($"exceeded the {limit}-control limit")
                        .And.Contain("Added \"More\" linking to page 2")
                        .And.Contain($"Override Menu Settings on {root.name}")
                );
                Assert.That(
                    new[] { sourceIcon, move, icon, removal, reorder, split }.Select(line => Array.IndexOf(changes, line)),
                    Is.Ordered
                );

                var packed = avatar.expressionsMenu.controls.Single(control => control.name == "Packed").subMenu;
                Assert.That(packed.controls.Count(control => control.name == "More"), Is.EqualTo(2));
                Assert.That(packed.controls.First(control => control.name == "More").parameter.name, Is.Empty);
                Assert.That(packed.controls.Single(control => control.name == "Imported 0").parameter.name, Does.EndWith("_ImportedParam"));

                avatar.expressionsMenu.ForEachMenu(
                    (menu, _) => Assert.That(lines, Does.Not.Contain(menu.GetPathAndName() + ":")),
                    dirtyAll: false
                );
                Assert.That(source.controls.Select(control => control.name), Is.EqualTo(new[] { "Move Me", "Remove Me" }));
            } finally {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(original);
                Object.DestroyImmediate(source);
                Object.DestroyImmediate(originalPacked);
                Object.DestroyImmediate(imported);
                Object.DestroyImmediate(authoredMore);
                Object.DestroyImmediate(importedParams);
                if (outputDir != null) AssetDatabase.DeleteAsset(outputDir);
            }
        }
    }
}
