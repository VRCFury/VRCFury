using static VF.Localization.VFLocale;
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
        private const string TitleKey = "uploadDebugInfoMenuItem.title";
        private static string Title => Tr(TitleKey);
        private const string UploadUrl = "https://upload.vrcfury.com/";
        private static string UploadFailed => Tr("uploadDebugInfoMenuItem.uploadFailed");

        [VFInit]
        private static void InitHierarchyMenu() {
            MenuUtils.AddAvatarHierarchyCommand(
                TitleKey,
                avatar => {
                    _ = VRCFExceptionUtils.ErrorDialogBoundaryAsync(() => Run(avatar));
                }
            );
        }

        private static async Task Run(VFGameObject avatar) {
            if (EditorApplication.isPlayingOrWillChangePlaymode) {
                DialogUtils.DisplayDialog(Title, Tr("uploadDebugInfoMenuItem.exitPlayModeBefore"), Tr("common.uppercaseOk"));
                return;
            }

            if (!DialogUtils.DisplayDialog(
                Title,
                Tr("uploadDebugInfoMenuItem.thisWillSendInformation"),
                Tr("uploadDebugInfoMenuItem.continueAndUpload"),
                Tr("common.cancel")
            )) return;

            var archive = CreateArchive(avatar);
            if (archive == null) return;

            string message;
            try {
                var endpoint = new Uri(UploadUrl);
                if (endpoint.Scheme != Uri.UriSchemeHttps) throw new InvalidOperationException(Tr("uploadDebugInfoMenuItem.theDebugUploadEndpoint"));
                using var client = new HttpClient();
                using var file = File.OpenRead(archive);
                using var content = new StreamContent(file);
                content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
                using var response = await client.PostAsync(endpoint, content);
                message = response.IsSuccessStatusCode
                    ? Tr("uploadDebugInfoMenuItem.yourDebugInfoWas")
                    : await ReadUploadError(response.Content);
            } catch (Exception e) when (e is HttpRequestException || e is OperationCanceledException) {
                message = UploadFailed;
            } finally {
                File.Delete(archive);
            }

            await AsyncUtils.InMainThread(() => DialogUtils.DisplayDialog(Title, message, Tr("common.uppercaseOk")));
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
                if (!Directory.Exists(session.OutputDir)) throw new InvalidOperationException(Tr("uploadDebugInfoMenuItem.theTestBuildDid"));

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
