using System;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using VF.Builder;
using VF.Exceptions;
using VF.Service;
using VF.Utils;
using VRC.SDK3.Avatars.Components;

namespace VF.Menu {
    internal static class UploadDebugInfoMenuItem {
        private const string Title = "Upload Debug Info to VRCFury Devs";
        private const string UploadUrl = "https://upload.vrcfury.com/";
        private const string UploadFailed = "Could not upload your debug information.";

        [VFInit]
        private static void InitHierarchyMenu() {
            MenuUtils.AddAvatarHierarchyCommand(Title, avatar => {
                _ = VRCFExceptionUtils.ErrorDialogBoundaryAsync(() => Run(avatar));
            });
        }

        private static async Task Run(VFGameObject avatar) {
            if (EditorApplication.isPlayingOrWillChangePlaymode) {
                DialogUtils.DisplayDialog(Title, "Exit Play Mode before uploading avatar debug info.", "OK");
                return;
            }

            if (!DialogUtils.DisplayDialog(
                Title,
                "This will send information about your avatar to VRCFury developers. " +
                "The upload is private and will only be used to investigate issues you've reported.\n\n"
                + "Includes: Animations, menus, parameters, build logs, other VRCFury-modified build assets, object and asset names.\n\n"
                + "Does not include: VRChat sign-in details, prefabs, scenes, and unrelated project files.",
                "Continue and Upload",
                "Cancel"
            )) return;

            var archive = CreateArchive(avatar);
            if (archive == null) return;

            string message;
            try {
                var endpoint = new Uri(UploadUrl);
                if (endpoint.Scheme != Uri.UriSchemeHttps) throw new InvalidOperationException("The debug upload endpoint must use HTTPS.");
                using var client = new HttpClient();
                using var file = File.OpenRead(archive);
                using var content = new StreamContent(file);
                content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
                using var response = await client.PostAsync(endpoint, content);
                message = response.IsSuccessStatusCode
                    ? "Your debug info was uploaded."
                    : await ReadUploadError(response.Content);
            } catch (Exception e) when (e is HttpRequestException || e is OperationCanceledException) {
                message = UploadFailed;
            } finally {
                File.Delete(archive);
            }

            await AsyncUtils.InMainThread(() => DialogUtils.DisplayDialog(Title, message, "OK"));
        }

        private static async Task<string> ReadUploadError(HttpContent content) {
            if (!string.Equals(content?.Headers.ContentType?.MediaType, "application/json", StringComparison.OrdinalIgnoreCase)) {
                return UploadFailed;
            }

            try {
                var response = JObject.Parse(await content.ReadAsStringAsync());
                if (response["error"] is JValue { Value: string message } && message.Length <= 400 && !string.IsNullOrWhiteSpace(message)) {
                    return message;
                }
            } catch (JsonException) {
                // A gateway can return an invalid or incomplete error response.
            }
            return UploadFailed;
        }

        internal static string CreateArchive(VFGameObject avatar) {
            var clone = DebugCopyMenuItem.WithDebugCopies(() => VRCFuryTestCopyMenuItem.CreateBuiltClone(avatar));
            if (clone == null) return null;

            try {
                var descriptor = clone.GetComponent<VRCAvatarDescriptor>();
                var session = VRCFuryInjectorBuilder.GetInjector(descriptor).GetService<SaveAssetsService>().Session;
                if (!Directory.Exists(session.OutputDir)) throw new InvalidOperationException("The test build did not produce a debug folder.");

                var archive = Path.GetFullPath(FileUtil.GetUniqueTempPathInProject() + ".zip");
                try {
                    ZipFile.CreateFromDirectory(
                        session.OutputDir,
                        archive,
                        CompressionLevel.Fastest,
                        includeBaseDirectory: true
                    );
                } catch {
                    if (File.Exists(archive)) File.Delete(archive);
                    throw;
                }
                return archive;
            } finally {
                clone.Destroy();
            }
        }
    }
}
