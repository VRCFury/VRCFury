using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using VF.Utils;

namespace VF.Builder.Haptics.Patcher {
    /** Resolves include paths and caches expanded source for a single shader bake. */
    internal sealed class ShaderIncludeResolver {
        private const string ImplicitCgIncludes = "#include \"HLSLSupport.cginc\"\n#include \"UnityShaderVariables.cginc\"\n";

        // One resolver is shared across the shaders patched during a bake.
        private readonly Dictionary<string, IncludeContent> includeFiles = new();
        private readonly Dictionary<string, string> flattenedSpsFiles = new();
        private readonly Dictionary<string, (string source, HashSet<string> visited)> flattenedProgramHeaders = new();

        private static string ResolveIncludePath(string path, string filePath, bool includeLibraryFiles) {
            if (File.Exists(path)) return path;
            if (path.StartsWith("/")) path = path.Substring(1);
            if (filePath != null) {
                var relativePath = path;
                var directory = VRCFuryAssetDatabase.GetDirectoryName(filePath);
                while (relativePath.StartsWith("..")) {
                    directory = VRCFuryAssetDatabase.GetDirectoryName(directory);
                    relativePath = relativePath.Substring(3);
                }
                var resolved = Path.Combine(directory, relativePath);
                if (File.Exists(resolved)) return resolved;
            }
            if (!includeLibraryFiles || path.Contains("..")) return null;

            var editorPath = EditorApplication.applicationContentsPath;
            var libraryPath = Path.Combine(editorPath, "CGIncludes", path);
            if (File.Exists(libraryPath)) return libraryPath;
            // Moved to a new folder near Unity 6.4.
            libraryPath = Path.Combine(editorPath, "Resources", "CGIncludes", path);
            return File.Exists(libraryPath) ? libraryPath : null;
        }

        /** Reads a file and expands its includes, sharing the result across this bake. */
        internal string ReadExpandedFile(string path) => flattenedSpsFiles.GetOrCreate(
            path,
            () => ReadAndFlattenContent(ReadIncludeFile(path), firstPath: path)
        );

        private sealed class IncludeContent {
            public readonly string source;
            public readonly List<(int start, int end, string path)> includes = new();

            public IncludeContent(string source, bool includeLibraryFiles) {
                this.source = source;
                foreach (var match in HlslParser.FindIncludes(source)) {
                    var path = ResolveIncludePath(match.Groups[2].Value, null, includeLibraryFiles);
                    if (path != null) includes.Add((match.Index, match.Index + match.Length, path));
                }
            }
        }

        /** Expands shared and built-in headers before the program, preserving include order. */
        internal string FlattenProgram(string program, bool isCgProgram, string sharedIncludes, bool isSurfaceShader) {
            var implicitIncludes = isCgProgram ? ImplicitCgIncludes : "";
            if (isCgProgram && isSurfaceShader) {
                // A surface program may start with an include that follows the header's trailing whitespace.
                var source = implicitIncludes + "#include \"Lighting.cginc\"\n" + sharedIncludes + "\n" + program;
                return ReadAndFlattenContent(source, includeFiles, includeLibraryFiles: true);
            }
            if (implicitIncludes.Length == 0 && sharedIncludes.Length == 0) {
                return ReadAndFlattenContent(program, includeFiles, includeLibraryFiles: true);
            }

            var includeHeader = implicitIncludes + sharedIncludes + "\n";
            var header = flattenedProgramHeaders.GetOrCreate(includeHeader, () => {
                var visited = new HashSet<string>();
                var source = ReadAndFlattenContent(
                    includeHeader,
                    includeFiles,
                    includeLibraryFiles: true,
                    visited: visited
                );
                return (source, visited);
            });
            return header.source + ReadAndFlattenContent(
                program,
                includeFiles,
                includeLibraryFiles: true,
                visited: new HashSet<string>(header.visited)
            );
        }

        private static string ReadAndFlattenContent(
            string content,
            Dictionary<string, IncludeContent> includeFiles = null,
            bool includeLibraryFiles = false,
            string firstPath = null,
            HashSet<string> visited = null
        ) {
            visited ??= new HashSet<string>();
            if (firstPath != null) visited.Add(firstPath);
            // Share parsed includes across the passes of this shader. Each program still tracks
            // which files it has already expanded, since its include order can differ.
            includeFiles ??= new Dictionary<string, IncludeContent>();
            var output = new StringBuilder(content.Length);

            void AppendWithIncludes(IncludeContent program) {
                var previousEnd = 0;
                foreach (var (start, end, path) in program.includes) {
                    output.Append(program.source, previousEnd, start - previousEnd).Append('\n');
                    if (visited.Add(path)) {
                        if (!includeFiles.TryGetValue(path, out var resolved)) {
                            includeFiles[path] = resolved = new IncludeContent(ReadIncludeFile(path), includeLibraryFiles);
                        }
                        AppendWithIncludes(resolved);
                    }
                    output.Append('\n');
                    previousEnd = end;
                }
                output.Append(program.source, previousEnd, program.source.Length - previousEnd);
            }

            AppendWithIncludes(new IncludeContent(content, includeLibraryFiles));
            return output.ToString();
        }

        /** Reads an include file and makes its relative include paths usable from the generated shader. */
        private static string ReadIncludeFile(string path) {
            return ResolveIncludes(File.ReadAllText(path), path);
        }

        /** Resolves relative include paths and normalizes line endings before parsing the shader text. */
        internal static string ResolveIncludes(string content, string path) {
            StringBuilder rewritten = null;
            var copiedThrough = 0;
            foreach (var match in HlslParser.FindIncludes(content)) {
                var resolved = ResolveIncludePath(match.Groups[2].Value, path, false);
                if (resolved == null) continue;
                if (resolved.Contains("'")) {
                    throw new Exception(
                        "A unity bug prevents SPS from including shaders stored in a folder with a ' in the name. " +
                        "Please rename the folder to remove the quote symbol: " + resolved);
                }
                rewritten ??= new StringBuilder(content.Length);
                rewritten.Append(content, copiedThrough, match.Index - copiedThrough)
                    .Append('\n').Append(match.Groups[1].Value).Append(resolved).Append(match.Groups[3].Value).Append('\n');
                copiedThrough = match.Index + match.Length;
            }
            if (rewritten != null) {
                content = rewritten.Append(content, copiedThrough, content.Length - copiedThrough).ToString();
            }
            content = content.Replace("\r", "");
            return content;
        }
    }
}
