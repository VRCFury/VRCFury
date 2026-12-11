using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using VF.Builder;
using VF.Utils;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace VF.Tests {
    internal class MenuSplitterTest {
        [Test]
        public void PaginationReportsEachControlOnItsFinalPage() {
            var limit = VRCExpressionsMenu.MAX_CONTROLS;
            if (limit > 1000) limit = 8;
            var names = Enumerable.Range(1, limit * 2).Select(index => $"Control {index}").ToArray();
            var root = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
            var changes = new List<string>();
            try {
                root.controls.AddRange(names.Select(name => new VRCExpressionsMenu.Control { name = name }));
                MenuSplitter.SplitMenus(new MenuManager(root, () => 0, changes.Add), null);

                var page = root;
                foreach (var change in changes) {
                    var reported = Regex.Matches(change, "\"(Control [0-9]+)\"")
                        .Cast<Match>().Select(match => match.Groups[1].Value);
                    var controls = page.controls.Where(control => control.subMenu == null).Select(control => control.name);
                    Assert.That(reported, Is.EqualTo(controls));
                    page = page.controls.Last().subMenu;
                }
                Assert.That(changes.Count, Is.GreaterThanOrEqualTo(3));
                Assert.That(page, Is.Null);
            } finally {
                var menus = new List<VRCExpressionsMenu>();
                root.ForEachMenu((menu, _) => menus.Add(menu), dirtyAll: false);
                foreach (var menu in menus) Object.DestroyImmediate(menu);
            }
        }
    }
}
