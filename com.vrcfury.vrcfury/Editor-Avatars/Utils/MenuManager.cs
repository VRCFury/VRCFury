using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using VF.Utils.Controller;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace VF.Utils {

    internal class MenuManager {
        private readonly VRCExpressionsMenu rootMenu;
        private readonly Func<int> currentMenuSortPosition;
        private readonly Action<string> recordChange;
        private readonly Dictionary<VRCExpressionsMenu.Control, int> sortPositions
            = new Dictionary<VRCExpressionsMenu.Control, int>();
        private int overrideMenuSortPosition = -1;
        private readonly Dictionary<string, string> normalizedNames = new();

        public MenuManager(
            VRCExpressionsMenu menu,
            Func<int> currentMenuSortPosition,
            Action<string> recordChange = null
        ) {
            rootMenu = menu;
            this.currentMenuSortPosition = currentMenuSortPosition;
            this.recordChange = recordChange;
        }

        public void LogChange(string message, IReadOnlyList<string> details = null) {
            if (recordChange == null) return;
            var source = BuildScope.CurrentDescription;
            if (!string.IsNullOrEmpty(source)) message += $" ({source})";
            message = SingleLine(message);
            if (details?.Count > 0) message += "\n  - " + string.Join("\n  - ", details.Select(SingleLine));
            recordChange(message);

            static string SingleLine(string text) => text.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
        }

        public void OverrideSortPosition(int serviceId, Action with) {
            var previous = overrideMenuSortPosition;
            overrideMenuSortPosition = serviceId;
            try {
                with();
            } finally {
                overrideMenuSortPosition = previous;
            }
        }

        public VRCExpressionsMenu GetRaw() {
            return rootMenu;
        }

        private VRCExpressionsMenu.Control NewControl() {
            var control = new VRCExpressionsMenu.Control();
            sortPositions[control] = overrideMenuSortPosition >= 0 ? overrideMenuSortPosition : currentMenuSortPosition();
            return control;
        }

        public static IList<string> SplitPath(string path) {
            if (string.IsNullOrWhiteSpace(path))
                return new string[] { };
            return Regex.Split(path, @"(?<!\\)/")
                .Select(s => s.Replace("\\/", "/"))
                .ToArray();
        }

        public static string FormatPath(IEnumerable<string> path) => string.Join("/", path.Select(EscapeName));

        private static string EscapeName(string name) => name?.Replace("/", "\\/");

        private VRCExpressionsMenu.Control NewMenuItem(
            string path,
            VRCExpressionsMenu.Control.ControlType type,
            Texture2D icon
        ) {
            var split = SplitPath(path);
            if (split.Count == 0) split = new[] { "" };
            var control = NewControl();
            control.name = split[split.Count-1];
            control.type = type;
            control.icon = icon;
            var submenu = GetSubmenu(Slice(split, split.Count - 1));
            submenu.controls.Add(control);
            var iconDetail = icon != null ? Tr("menuManager.withIcon", icon.GetPathAndName()) : "";
            LogChange(Tr("menuManager.added", type.GetControlTypeLabel(), path, iconDetail));
            return control;
        }

        /**
         * Returns true when the target exists, including when its icon already matches.
         */
        public bool TrySetIcon(string path, Texture2D icon) {
            var (parentMenu, controlName) = FindItem(path);
            if (!parentMenu) return false;

            var controls = FindControlsWithName(parentMenu, controlName);
            if (controls.Length == 0) return false;

            var changed = false;
            foreach (var control in controls) {
                if (control.icon != icon) {
                    changed = true;
                    control.icon = icon;
                }
            }
            if (changed) {
                var message = icon != null
                    ? Tr("menuManager.changedIconOfTo", path, icon.GetPathAndName())
                    : Tr("menuManager.clearedIconOf", path);
                LogChange(message);
            }
            return true;
        }

        public bool Move(string from, string to) {
            var (fromMenu, fromName) = FindItem(from);
            if (!fromMenu) return false;
            var fromControls = FindControlsWithName(fromMenu, fromName);
            if (fromControls.Length == 0) return false;
            if (from == to && !string.IsNullOrWhiteSpace(to)) {
                if (fromControls.All(control => control.name == fromName)) return true;
                foreach (var control in fromControls) control.name = fromName;
                LogChange(Tr("menuManager.setTheMenuItem", from, fromName));
                return true;
            }
            fromMenu.controls.RemoveAll(c => fromControls.Contains(c));

            if (string.IsNullOrWhiteSpace(to)) {
                LogChange(Tr(
                    "menuManager.removed",
                    from,
                    fromControls.Length
                ));
                return true;
            }

            var toPath = SplitPath(to);
            var prefix = Slice(toPath, toPath.Count - 1);
            var toMenu = GetSubmenu(prefix);
            var toName = toPath.Last();
            foreach (var control in fromControls) control.name = toName;
            var mergedControls = MergeControls(
                toMenu,
                fromControls,
                preserveSubmenuLinks: true
            );
            LogChange(Tr("menuManager.movedTo", from, to), mergedControls);
            return true;
        }
        
        public bool Reorder(string path, int position) {
            var (fromMenu, fromName) = FindItem(path);
            if (!fromMenu) return false;
            var controls = FindControlsWithName(fromMenu, fromName);
            if (controls.Length == 0) return false;
            var originalPositions = controls.Select(control => fromMenu.controls.IndexOf(control)).ToArray();
            var requestedPosition = position;
            fromMenu.controls.RemoveAll(c => controls.Contains(c));

            if (position < 0) position = fromMenu.controls.Count + position;
            position = VrcfMath.Clamp(position, 0, fromMenu.controls.Count);

            fromMenu.controls.InsertRange(position, controls);
            if (!originalPositions.SequenceEqual(Enumerable.Range(position, controls.Length))) {
                LogChange(Tr(
                    "menuManager.reorderedFromIndexTo",
                    path,
                    string.Join(", ", originalPositions),
                    position,
                    requestedPosition
                ));
            }
            return true;
        }

        private (VRCExpressionsMenu menu, string name) FindItem(string rawPath) {
            var path = SplitPath(rawPath);
            var prefix = Slice(path, Math.Max(0, path.Count - 1));
            return (GetSubmenu(prefix, createIfMissing: false), path.LastOrDefault() ?? "");
        }

        private VRCExpressionsMenu.Control[] FindControlsWithName(
            VRCExpressionsMenu menu,
            string name,
            Func<VRCExpressionsMenu.Control,bool> predicate = null
        ) {
            var candidates = predicate == null ? menu.controls : menu.controls.Where(c => predicate(c));
            var exact = candidates.Where(c => c.name == name).ToArray();
            if (exact.Length > 0 || menu.controls.Count == 0) return exact;

            var wanted = Normalize(name);
            if (string.IsNullOrWhiteSpace(wanted)) return exact;
            var normalized = candidates.Where(c => Normalize(c.name) == wanted).ToArray();
            if (normalized.Length > 0) return normalized;

            return candidates.Where(c => c.name != null && (c.name.Contains("<") || c.name.Contains("`"))
                && Regex.Replace(c.name, @"<.*?>", "`").Split('`').Any(part => Normalize(part) == wanted)).ToArray();
        }

        private string Normalize(string name) {
            if (string.IsNullOrEmpty(name)) return "";
            return normalizedNames.GetOrCreate(
                name,
                static label => label.ToLower().RemoveHtmlTags().Replace("\n", " ").Replace("\\n", " ").NormalizeSpaces()
            );
        }

        public VRCExpressionsMenu GetSubmenu(string path) {
            return GetSubmenu(SplitPath(path));
        }

        /**
         * Gets the VRC menu for the path specified, recursively creating if it doesn't exist.
         */
        private VRCExpressionsMenu GetSubmenu(IList<string> path, bool createIfMissing = true) {
            var current = GetRaw();
            for (var i = 0; i < path.Count; i++) {
                var folderName = path[i];
                var dupIndex = folderName.IndexOf(".dup.");
                var offset = 0;
                if (dupIndex >= 0) {
                    offset = Int32.Parse(folderName.Substring(dupIndex + 5));
                    folderName = folderName.Substring(0, dupIndex);
                }
                var folderControls = FindControlsWithName(current, folderName, c => c.type == VRCExpressionsMenu.Control.ControlType.SubMenu);
                var folderControl = offset < folderControls.Length ? folderControls[offset] : null;
                if (folderControl == null) {
                    if (!createIfMissing) return null;
                    folderControl = NewControl();
                    folderControl.name = folderName;
                    folderControl.type = VRCExpressionsMenu.Control.ControlType.SubMenu;
                    current.controls.Add(folderControl);
                }
                var folder = folderControl.subMenu;
                if (folder == null) {
                    if (!createIfMissing) return null;
                    folder = VrcfObjectFactory.Create<VRCExpressionsMenu>();
                    folderControl.subMenu = folder;
                    LogChange(Tr("menuManager.createdSubmenu", FormatPath(path.Take(i + 1))));
                }
                current = folder;
            }
            return current;
        }
        public void NewMenuButton(string path, VFAParam param = null, float value = 1, Texture2D icon = null) {
            var control = NewMenuItem(path, VRCExpressionsMenu.Control.ControlType.Button, icon);
            control.parameter = new VRCExpressionsMenu.Control.Parameter {
                name = param ?? ""
            };
            control.value = value;
        }
        public void NewMenuToggle(string path, VFAParam param, float value = 1, Texture2D icon = null) {
            var control = NewMenuItem(path, VRCExpressionsMenu.Control.ControlType.Toggle, icon);
            control.parameter = new VRCExpressionsMenu.Control.Parameter {
                name = param
            };
            control.value = value;
        }
        public void NewMenuSlider(string path, VFAParam param, Texture2D icon = null) {
            var control = NewMenuItem(path, VRCExpressionsMenu.Control.ControlType.RadialPuppet, icon);
            var menuParam = new VRCExpressionsMenu.Control.Parameter {
                name = param
            };
            control.subParameters = new[]{menuParam};
        }
        public void NewMenuPuppet(string path, VFAParam x, VFAParam y, Texture2D icon = null) {
            var control = NewMenuItem(path, VRCExpressionsMenu.Control.ControlType.TwoAxisPuppet, icon);
            var menuParamX = new VRCExpressionsMenu.Control.Parameter();
            menuParamX.name = x ?? "";
            var menuParamY = new VRCExpressionsMenu.Control.Parameter();
            menuParamY.name = y ?? "";
            control.subParameters = new[]{menuParamX, menuParamY};
        }

        public void MergeMenu(VRCExpressionsMenu from) {
            MergeMenu(Array.Empty<string>(), from);
        }

        public void MergeMenu(
            IList<string> prefix,
            VRCExpressionsMenu from,
            bool preserveSubmenuLinks = false,
            Func<string, string> rewriteParameter = null
        ) {
            var destination = GetSubmenu(prefix);
            var mergedControls = MergeControls(
                destination,
                from.controls,
                preserveSubmenuLinks,
                from,
                rewriteParameter
            );
            if (mergedControls?.Count > 0 && !preserveSubmenuLinks) {
                var source = from.GetPathAndName();
                var summary = prefix.Count == 0
                    ? Tr("menuManager.mergedMenu", source)
                    : Tr("menuManager.mergedMenuInto", source, FormatPath(prefix));
                LogChange(summary, mergedControls);
            }
        }

        private List<string> MergeControls(
            VRCExpressionsMenu destination,
            IEnumerable<VRCExpressionsMenu.Control> controls,
            bool preserveSubmenuLinks,
            VRCExpressionsMenu sourceRoot = null,
            Func<string, string> rewriteParameter = null
        ) {
            if (preserveSubmenuLinks && sourceRoot == destination) return null;
            var mergedControls = recordChange != null ? new List<string>() : null;
            var combined = new HashSet<(VRCExpressionsMenu, VRCExpressionsMenu)>();
            if (sourceRoot != null) combined.Add((sourceRoot, destination));
            var seen = new Dictionary<VRCExpressionsMenu, VRCExpressionsMenu>();
            if (!preserveSubmenuLinks) seen.Add(sourceRoot, destination);
            Merge(controls, destination, "", combineDuplicateNames: preserveSubmenuLinks);
            return mergedControls;

            void Merge(
                IEnumerable<VRCExpressionsMenu.Control> sourceControls,
                VRCExpressionsMenu to,
                string path,
                bool combineDuplicateNames = false
            ) {
                var submenuCount = new Dictionary<string, int>();
                foreach (var control in sourceControls.ToArray()) {
                    var controlName = control.name ?? "";
                    var name = string.IsNullOrWhiteSpace(controlName) ? Tr("menuManager.unnamedControl") : EscapeName(controlName);
                    var itemPath = string.IsNullOrEmpty(path) ? name : $"{path}/{name}";
                    if (control.type != VRCExpressionsMenu.Control.ControlType.SubMenu || control.subMenu == null) {
                        to.controls.Add(preserveSubmenuLinks ? control : CloneControl(control));
                        if (!combineDuplicateNames) mergedControls?.Add(itemPath);
                        continue;
                    }
                    // An alias still occupies its position among same-name submenu controls.
                    var index = combineDuplicateNames ? 0
                        : submenuCount.TryGetValue(controlName, out var count) ? count + 1 : 0;
                    submenuCount[controlName] = index;
                    if (!preserveSubmenuLinks && seen.TryGetValue(control.subMenu, out var previous)) {
                        var copy = CloneControl(control);
                        copy.subMenu = previous;
                        to.controls.Add(copy);
                        mergedControls?.Add(itemPath);
                        continue;
                    }
                    var folder = FindControlsWithName(
                        to,
                        controlName,
                        c => c.type == VRCExpressionsMenu.Control.ControlType.SubMenu
                    ).ElementAtOrDefault(index);
                    var addedLink = folder == null || folder.subMenu == null;
                    if (folder == null) {
                        folder = preserveSubmenuLinks ? control : CloneControl(control);
                        if (!preserveSubmenuLinks) folder.subMenu = null;
                        to.controls.Add(folder);
                    }
                    if (folder.subMenu == null) {
                        folder.subMenu = preserveSubmenuLinks ? control.subMenu : VrcfObjectFactory.Create<VRCExpressionsMenu>();
                    }
                    var child = folder.subMenu;
                    if (preserveSubmenuLinks) {
                        if (control.subMenu == child || !combined.Add((control.subMenu, child))) {
                            if (addedLink && !combineDuplicateNames) mergedControls?.Add(itemPath);
                            continue;
                        }
                    } else {
                        seen.Add(control.subMenu, child);
                    }
                    var detailIndex = mergedControls?.Count ?? 0;
                    mergedControls?.Add(itemPath);
                    Merge(control.subMenu.controls, child, itemPath);
                    if (!addedLink && mergedControls?.Count == detailIndex + 1) {
                        mergedControls.RemoveAt(detailIndex);
                    }
                }
            }

            VRCExpressionsMenu.Control CloneControl(VRCExpressionsMenu.Control from) {
                var control = NewControl();
                UnitySerializationUtils.CloneSerializable(from, control);
                control.name ??= "";
                if (rewriteParameter == null) return control;

                Rewrite(control.parameter);
                foreach (var parameter in control.subParameters ?? Array.Empty<VRCExpressionsMenu.Control.Parameter>()) {
                    Rewrite(parameter);
                }
                return control;

                void Rewrite(VRCExpressionsMenu.Control.Parameter parameter) {
                    if (parameter?.name != null) parameter.name = rewriteParameter(parameter.name);
                }
            }
        }

        public static IList<string> Slice(IEnumerable<string> arr, int count) {
            return new ArraySegment<string>(arr.ToArray(), 0, count).ToArray();
        }

        public void SortMenu() {
            rootMenu.ForEachMenu((menu, path) => {
                // Do not use .Sort, because it's unstable and will not maintain order if you return 0
                // .OrderBy is a stable sort.
                var oldOrder = menu.controls;
                menu.controls = oldOrder.OrderBy(a => a, Comparer<VRCExpressionsMenu.Control>.Create((a,b) => {
                    sortPositions.TryGetValue(a, out var aPos);
                    sortPositions.TryGetValue(b, out var bPos);
                    return aPos - bPos;
                })).ToList();
                if (!menu.controls.SequenceEqual(oldOrder)) {
                    var menuPath = path.Count == 0 ? Tr("menuManager.theRootMenu") : FormatPath(path);
                    LogChange(Tr(
                        "menuManager.sortedByComponentBuild",
                        menuPath,
                        string.Join(", ", menu.controls.Select(control => control.name))
                    ));
                }
            });
        }

    }

}
