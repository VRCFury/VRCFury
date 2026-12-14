using VF.Utils;

namespace VF.Menu {
    internal static class TestCopyMenuItem {
        [VFInit]
        private static void InitHierarchyMenu() {
            MenuUtils.AddAvatarHierarchyCommand(
                "testCopyMenuItem.buildAnEditorTest",
                VRCFuryTestCopyMenuItem.BuildTestCopy
            );
        }
    }
}
