using UnityEditor;

namespace VF.Menu {
    internal static class CompressorMenuItem {
        private const string EditorPref = "com.vrcfury.parameterCompressor";

        public enum Value {
            Compress,
            Ask,
            Fail
        }

        public static Value Get() {
            var i = EditorPrefs.GetInt(EditorPref, 0);
            if (i == 1) return Value.Ask;
            if (i == 2) return Value.Fail;
            return Value.Compress;
        }
        private static bool ValidateChoice(string path, Value value) {
            MenuItems.SetChecked(path, Get() == value);
            return true;
        }

        [MenuItem(MenuItems.compressHeader, priority = MenuItems.compressHeaderPriority)]
        private static void Header() {}

        [MenuItem(MenuItems.compressHeader, true)]
        private static bool HeaderEnabled() => false;

        [MenuItem(MenuItems.compressCompress, priority = MenuItems.compressCompressPriority)]
        private static void CompressCompress() {
            EditorPrefs.SetInt(EditorPref, 0);
        }
        [MenuItem(MenuItems.compressAsk, priority = MenuItems.compressAskPriority)]
        private static void CompressAsk() {
            EditorPrefs.SetInt(EditorPref, 1);
        }
        [MenuItem(MenuItems.compressFail, priority = MenuItems.compressFailPriority)]
        private static void CompressFail() {
            EditorPrefs.SetInt(EditorPref, 2);
        }

        [MenuItem(MenuItems.compressCompress, true)]
        private static bool ValidateCompressCompress() => ValidateChoice(MenuItems.compressCompress, Value.Compress);

        [MenuItem(MenuItems.compressAsk, true)]
        private static bool ValidateCompressAsk() => ValidateChoice(MenuItems.compressAsk, Value.Ask);

        [MenuItem(MenuItems.compressFail, true)]
        private static bool ValidateCompressFail() => ValidateChoice(MenuItems.compressFail, Value.Fail);
    }
}
