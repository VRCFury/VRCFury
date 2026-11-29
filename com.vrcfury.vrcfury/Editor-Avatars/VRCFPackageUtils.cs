using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using VF.Upgradeable;
using VF.Utils;

namespace VF {
    internal static class VRCFPackageUtils {
        [VFInit]
        private static void SendToComponents() {
            VrcfUpgradeableMonoBehaviour.currentVrcfVersion = Version;
        }

        public static string Version => GetVersionFromGuid("da4518ec79a04334b86a18805f1b8d24");

        private static readonly Dictionary<string, string> versionCache
            = new Dictionary<string, string>();

        private static string GetVersionFromGuid(string guid) {
            return GetVersionFromPath(AssetDatabase.GUIDToAssetPath(guid));
        }
        
        public static string GetVersionFromId(string id) {
            return GetVersionFromPath($"Packages/{id}/package.json");
        }

        public static IEnumerable<string> GetInstalledPackageVersions() {
            var packages = new SortedDictionary<string, string>(StringComparer.Ordinal);
            // The lock file lists resolved packages, including dependencies outside Packages.
            const string lockPath = "Packages/packages-lock.json";
            try {
                if (File.Exists(lockPath)
                    && JObject.Parse(File.ReadAllText(lockPath))["dependencies"] is JObject dependencies) {
                    foreach (var (name, entry) in dependencies) {
                        if (entry is not JObject package) continue;
                        var source = (string)package["source"];
                        var version = (string)package["version"];
                        if ((source == "embedded" || source == "local") && version?.StartsWith("file:", StringComparison.Ordinal) == true) {
                            var folder = Path.Combine("Packages", version.Substring("file:".Length));
                            version = LoadVersion(Path.Combine(folder, "package.json"));
                        } else if (source == "git") {
                            // A git dependency's version field contains a URL, which can contain credentials.
                            version = (string)package["hash"];
                        }
                        packages[name] = version;
                    }
                }
            } catch (Exception) {
                // Package diagnostics should never fail the build.
            }
            return packages.Select(pair => $"{pair.Key} {(string.IsNullOrEmpty(pair.Value) ? "???" : pair.Value)}");
        }

        private static string GetVersionFromPath(string path) {
            if (versionCache.TryGetValue(path, out var cached)) {
                return cached;
            }
            versionCache[path] = LoadVersion(path);
            return versionCache[path];
        }

        private static string LoadVersion(string packageJsonPath) {
            try {
                if (!string.IsNullOrEmpty(packageJsonPath)) {
                    var text = File.ReadAllText(packageJsonPath);
                    return JsonUtility.FromJson<PackageManifestData>(text)?.version ?? "???";
                }
            } catch (Exception) {
                // ignored
            }
            return "???";
        }

        private class PackageManifestData {
            public string version;
        }
    }
}
