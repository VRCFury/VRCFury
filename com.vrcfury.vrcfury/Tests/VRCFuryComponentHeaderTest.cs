using System.Globalization;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VF.Inspector;
using VF.Localization;

namespace VF.Tests {
    internal class VRCFuryComponentHeaderTest : InspectorTestBase {
        [TestCase(200)]
        [TestCase(480)]
        public void HeaderKeepsClearOfInspectorButtonsAndSharesTheirHover(int width) {
            var owner = ScriptableObject.CreateInstance<Fields>();
            try {
                using var panel = new Panel(owner);
                typeof(Editor).Assembly.GetType("UnityEditor.UIElements.UIElementsEditorUtility")
                    .GetMethod("AddDefaultEditorStyleSheets", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { panel.root });
                panel.root.style.width = width;
                panel.root.style.height = 400;

                var inspectorRoot = AddInspector(panel, "A long localized component title that does not fit in a narrow inspector");
                panel.Pump();
                Layout(panel);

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
                Layout(panel);
                var hover = row.resolvedStyle.backgroundColor;
                Assert.That(hover.a, Is.EqualTo(1));
                Assert.That(hover, Is.Not.EqualTo(normal));
                Assert.That(menu.resolvedStyle.backgroundColor.a, Is.Zero);

                MovePointer(menu, menu.worldBound.center);
                Layout(panel);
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

        private static void Layout(Panel panel) {
            panel.panel.GetType().GetMethod("ValidateLayout", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Invoke(panel.panel, null);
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
                var systemCode = systemLanguage == "ja" ? "jp" : systemLanguage;
                VFLocale.SetLanguage("en");
                using var panel = new Panel(owner);
                var inspectorRoot = AddInspector(panel, "SPS Socket");

                var overlay = inspectorRoot.Q(className: "vrcfHeaderOverlay");
                var dropdown = overlay.Q<ToolbarMenu>("vrcfLanguageMenu");
                Assert.That(dropdown.text, Is.EqualTo("en"));
                var items = dropdown.menu.MenuItems();
                Assert.That(((DropdownMenuAction)items[0]).name, Is.EqualTo($"System Default ({systemCode})"));
                Assert.That(items[1], Is.TypeOf<DropdownMenuSeparator>());
                var choices = items.OfType<DropdownMenuAction>().ToArray();
                Assert.That(choices.Select(item => item.name), Does.Contain("English (en)"));

                choices.Single(item => item.name == "日本語 (jp)").Execute();
                Assert.That(dropdown.text, Is.EqualTo("jp"));
                Assert.That(VFLocale.LanguageOverride, Is.EqualTo("ja"));
                Assert.That(VFLocale.Tr("cleanupRedundantObjectReferences.result", 2),
                    Is.EqualTo("不要なオブジェクト参照のオーバーライドを 2 件元に戻しました。"));

                ((DropdownMenuAction)items[0]).Execute();
                Assert.That(dropdown.text, Is.EqualTo(systemCode));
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
