using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Inspector;
using VF.Localization;

namespace VF.Tests {
    internal class VRCFuryComponentHeaderTest : InspectorTestBase {
        [Test]
        public void OverlayFollowsHeaderBelowPrefabControls() {
            var owner = ScriptableObject.CreateInstance<Fields>();
            try {
                using var panel = new Panel(owner);
                panel.ApplyEditorTheme();
                panel.root.style.width = 500;
                panel.root.style.height = 200;
                var inspector = AddInspector(panel, "Toggle");
                var header = inspector.Q("ComponentHeader");
                var overlay = inspector.Q(className: "vrcfHeaderOverlay");
                var controls = new VisualElement();
                inspector.Insert(0, controls);
                foreach (var height in new[] { 24, 0 }) {
                    controls.style.height = height;
                    panel.Layout();
                    Assert.That(overlay.worldBound.yMin, Is.EqualTo(header.worldBound.yMin + 1));
                }
            } finally {
                Object.DestroyImmediate(owner);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void BadgePreservesTheNativeHeaderBorders(bool collapsed) {
            var owner = ScriptableObject.CreateInstance<Fields>();
            try {
                using var panel = new Panel(owner);
                panel.ApplyEditorTheme();
                panel.root.style.width = 400;
                panel.root.style.height = 200;
                var inspector = AddInspector(panel, "SPS Socket");
                var header = inspector.Q("ComponentHeader");
                header.style.height = collapsed ? 21 : 22;
                panel.Layout();

                var label = inspector.Query<Label>().ToList().Single(item => item.text == "VRCFury");
                var badge = label.parent;
                Assert.That(label.worldBound.yMin, Is.EqualTo(header.worldBound.yMin + 1));
                Assert.That(label.worldBound.yMax, Is.EqualTo(header.worldBound.yMax - (collapsed ? 0 : 1)));
                foreach (var end in badge.Children().Where(element => element != label)) {
                    Assert.That(label.worldBound.yMin, Is.EqualTo(end.worldBound.yMin));
                    Assert.That(label.worldBound.yMax, Is.EqualTo(end.worldBound.yMax));
                }
                header.style.height = collapsed ? 22 : 21;
                panel.Layout();
                Assert.That(label.worldBound.yMin, Is.EqualTo(header.worldBound.yMin + 1));
                Assert.That(label.worldBound.yMax, Is.EqualTo(header.worldBound.yMax - (collapsed ? 1 : 0)));
            } finally {
                Object.DestroyImmediate(owner);
            }
        }

        [TestCase(178)]
        [TestCase(200)]
        [TestCase(480)]
        public void HeaderKeepsClearOfInspectorButtonsAndSharesTheirHover(int width) {
            var owner = ScriptableObject.CreateInstance<Fields>();
            try {
                using var panel = new Panel(owner);
                panel.ApplyEditorTheme();
                panel.root.style.width = width;
                panel.root.style.height = 400;

                var inspectorRoot = AddInspector(panel, "A long localized component title that does not fit in a narrow inspector");
                panel.Pump();
                panel.Layout();

                var header = inspectorRoot.Q("ComponentHeader");
                var menu = inspectorRoot.Q<ToolbarMenu>("vrcfLanguageMenu");
                Assert.That(menu.worldBound.width, Is.GreaterThan(0));
                Assert.That(
                    menu.worldBound.xMax,
                    Is.LessThanOrEqualTo(header.worldBound.xMax - 64),
                    $"Native header {header.worldBound}, row {menu.parent.worldBound}, menu {menu.worldBound}"
                );
                Assert.That(menu.resolvedStyle.borderLeftWidth, Is.Zero);
                Assert.That(menu.resolvedStyle.borderRightWidth, Is.Zero);

                var row = menu.parent;
                var normal = row.resolvedStyle.backgroundColor;
                Assert.That(normal.a, Is.EqualTo(1));
                MovePointer(header, new Vector2(header.worldBound.xMax - 10, header.worldBound.center.y));
                panel.Layout();
                var hover = row.resolvedStyle.backgroundColor;
                Assert.That(hover.a, Is.EqualTo(1));
                Assert.That(hover, Is.Not.EqualTo(normal));
                Assert.That(menu.resolvedStyle.backgroundColor.a, Is.Zero);

                MovePointer(menu, menu.worldBound.center);
                panel.Layout();
                var menuHover = menu.resolvedStyle.backgroundColor;
                Assert.That(menuHover.a, Is.GreaterThan(0));
                Assert.That(menuHover.grayscale, Is.LessThan(hover.grayscale));
            } finally {
                Object.DestroyImmediate(owner);
            }
        }

        private static void MovePointer(VisualElement target, Vector2 position) {
            using var move = PointerMoveEvent.GetPooled(new Event {
                type = EventType.MouseMove,
                mousePosition = position
            });
            move.target = target;
            target.SendEvent(move);
        }

        [TestCase("de-DE")]
        [TestCase("ja-JP")]
        public void LanguageMenuShowsSupportedSystemDefaultAndCanSwitchLanguages(string systemCulture) {
            var previousCulture = CultureInfo.CurrentUICulture;
            var previousLanguage = VFLocale.LanguageOverride;
            var owner = ScriptableObject.CreateInstance<Fields>();
            try {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(systemCulture);
                var systemLanguage = VFLocale.SystemLanguage;
                VFLocale.SetLanguage("en");
                using var panel = new Panel(owner);
                var inspectorRoot = AddInspector(panel, "SPS Socket");

                var overlay = inspectorRoot.Q(className: "vrcfHeaderOverlay");
                var dropdown = overlay.Q<ToolbarMenu>("vrcfLanguageMenu");
                Assert.That(dropdown.text, Is.EqualTo("en"));
                var items = dropdown.menu.MenuItems();
                Assert.That(((DropdownMenuAction)items[0]).name, Is.EqualTo($"System Default ({systemLanguage})"));
                Assert.That(items[1], Is.TypeOf<DropdownMenuSeparator>());
                var choices = items.OfType<DropdownMenuAction>().ToArray();
                Assert.That(choices.Select(item => item.name), Does.Contain("English (en)"));

                choices.Single(item => item.name == "日本語 (ja)").Execute();
                Assert.That(dropdown.text, Is.EqualTo("ja"));
                Assert.That(VFLocale.LanguageOverride, Is.EqualTo("ja"));
                Assert.That(VFLocale.Tr("cleanupRedundantObjectReferences.result", 2),
                    Is.EqualTo("不要なオブジェクト参照のオーバーライドを 2 件元に戻しました。"));

                ((DropdownMenuAction)items[0]).Execute();
                Assert.That(dropdown.text, Is.EqualTo(systemLanguage));
                Assert.That(VFLocale.LanguageOverride, Is.Null);
                Assert.That(VFLocale.SelectedLanguage, Is.EqualTo(systemLanguage));
            } finally {
                CultureInfo.CurrentUICulture = previousCulture;
                VFLocale.SetLanguage(previousLanguage);
                Object.DestroyImmediate(owner);
            }
        }

        private static VisualElement AddInspector(Panel panel, string title) {
            var inspectorRoot = new VisualElement();
            inspectorRoot.Add(new VisualElement { name = "ComponentHeader", style = { height = 21 } });
            var inspector = new InspectorElement();
            inspector.Add(VRCFuryComponentHeader.CreateHeaderOverlay(title));
            inspectorRoot.Add(inspector);
            panel.root.Add(inspectorRoot);
            return inspectorRoot;
        }
    }
}
