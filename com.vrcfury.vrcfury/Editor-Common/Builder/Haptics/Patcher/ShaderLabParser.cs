using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace VF.Builder.Haptics.Patcher {
    /** Reads and rewrites ShaderLab source ranges without importing or compiling the shader. */
    internal static class ShaderLabParser {
        // Match comments and strings alongside the requested keyword. Match only the opening
        // delimiter of a block comment so SkipBlockComment can handle nesting.
        private const string ShaderLabString = @"""(?:\\.|[^""\\])*""";
        private const string ShaderLabTokenPrefix = @"/\*|//[^\r\n]*|" + ShaderLabString + "|";
        private const string ProgramHeaders = @"\b(?:CG|HLSL|GLSL)(?:PROGRAM|INCLUDE)\b";
        private const string ShaderLabBlockTokens =
            @"\b(?:Shader|Category|SubShader|Pass|Properties|PackageRequirements|UsePass|(?i:Fallback)|Name)\b|(?<program>"
            + ProgramHeaders + @")|[{}]";

        private static readonly Regex ShaderKeyword = new(@"\GShader\b", RegexOptions.Compiled);
        private static readonly Regex QuotedString = new(@"\G" + ShaderLabString, RegexOptions.Compiled);
        private static readonly Regex BlockTokens = new(ShaderLabTokenPrefix + ShaderLabBlockTokens, RegexOptions.Compiled);
        private static readonly Regex CgEnd = new(@"\G\bENDCG\b", RegexOptions.Compiled);
        private static readonly Regex HlslEnd = new(@"\G\bENDHLSL\b", RegexOptions.Compiled);
        private static readonly Regex GlslEnd = new(@"\G\bENDGLSL\b", RegexOptions.Compiled);
        private static readonly char[] BracesAndTrivia = { '{', '}', '/', '"' };
        private static readonly char[] ProgramEndAndTrivia = { 'E', '/', '"' };

        private enum CodeToken {
            Brace,
            ProgramEnd
        }

        /** Reads the shader declaration at the start of the source. */
        internal static (int nameStart, int nameLength, int brace)? ReadShaderDeclaration(string source) {
            var header = ShaderKeyword.Match(source, SkipShaderLabTrivia(source, 0));
            return header.Success ? ReadShaderDeclaration(source, header.Index + header.Length) : null;
        }

        /** Reads the quoted shader name and opening brace after the Shader keyword. */
        private static (int nameStart, int nameLength, int brace)? ReadShaderDeclaration(string source, int start) {
            var name = ReadShaderLabString(source, start);
            if (!name.Success) return null;
            var brace = SkipShaderLabTrivia(source, name.Index + name.Length);
            return brace < source.Length && source[brace] == '{' ? (name.Index + 1, name.Length - 2, brace) : null;
        }

        /** Reads shared HLSL and CG code in source order. The callback receives true for CGINCLUDE. */
        internal static void WithEachIncludeBlock(string content, Action<string, bool> withInclude) {
            if (!content.Contains("INCLUDE")) return;
            foreach (var block in ReadBlocks(content)) {
                if (block.kind == "CGINCLUDE" || block.kind == "HLSLINCLUDE") {
                    withInclude(content.Substring(block.bodyStart, block.bodyEnd - block.bodyStart), block.kind == "CGINCLUDE");
                }
            }
        }
        
        /**
         * Rewrites CGPROGRAM and HLSLPROGRAM bodies at the current level while preserving their delimiters
         * and the surrounding ShaderLab. The callback receives true for CGPROGRAM.
         */
        internal static string WithEachProgram(string content, Func<string, bool, string> withProgram) {
            StringBuilder output = null;
            var copiedThrough = 0;
            foreach (var block in ReadBlocks(content)) {
                if (block.depth != 0 || block.kind != "CGPROGRAM" && block.kind != "HLSLPROGRAM") continue;
                output ??= new StringBuilder(content.Length);
                output.Append(content, copiedThrough, block.bodyStart - copiedThrough);
                var program = content.Substring(block.bodyStart, block.bodyEnd - block.bodyStart);
                output.Append(withProgram(program, block.kind == "CGPROGRAM"));
                copiedThrough = block.bodyEnd;
            }
            return output?.Append(content, copiedThrough, content.Length - copiedThrough).ToString() ?? content;
        }

        /**
         * Yields complete blocks with their original source ranges. Depth counts enclosing subshaders and passes,
         * skipping the enclosing Shader and Category declarations. Siblings are yielded in source order.
         * A program body is read as one block so its braces and keywords stay out of ShaderLab parsing.
         */
        internal static IEnumerable<(string kind, int start, int bodyStart, int bodyEnd, int end, int depth)>
            ReadBlocks(string source) {
            var openings = new Stack<(string kind, int start, int bodyStart)>();
            var depth = 0;
            var next = 0;
            while (FindShaderLabMarker(source, BlockTokens, next) is { } token) {
                next = token.Index + token.Length;
                if (token.Groups["program"].Success) {
                    var (endMarker, endPattern) = source[token.Index] switch {
                        'C' => ("ENDCG", CgEnd),
                        'G' => ("ENDGLSL", GlslEnd),
                        _ => ("ENDHLSL", HlslEnd)
                    };
                    var closing = FindProgramEnd(source, next, endMarker, endPattern);
                    yield return (token.Value, token.Index, next, closing, closing + endMarker.Length, depth);
                    next = closing + endMarker.Length;
                } else if (source[token.Index] == '}') {
                    if (openings.Count == 0) throw new Exception(Tr("shaderLabParser.unexpectedClosingBracket"));
                    var opening = openings.Pop();
                    if (opening.kind == "Shader" || opening.kind == "Category") continue;
                    depth--;
                    yield return (opening.kind, opening.start, opening.bodyStart, token.Index, next, depth);
                } else if (source[token.Index] == '{') {
                    // Tags, Stencil, and similar blocks contain no embedded programs.
                    next = FindClosingBrace(source, token.Index) + 1;
                } else {
                    var kind = token.Value;
                    if (kind.Equals("Fallback", StringComparison.OrdinalIgnoreCase)) kind = "Fallback";
                    if (kind == "UsePass" || kind == "Fallback" || kind == "Name") {
                        var argument = ReadShaderLabString(source, next);
                        if (argument.Success) {
                            next = argument.Index + argument.Length;
                            yield return (kind, token.Index, argument.Index + 1, next - 1, next, depth);
                        }
                        continue;
                    }
                    var brace = kind == "Shader"
                        ? ReadShaderDeclaration(source, next)?.brace ?? source.Length
                        : SkipShaderLabTrivia(source, next);
                    if (brace == source.Length || source[brace] != '{') continue;
                    next = brace + 1;
                    if (kind == "Properties" || kind == "PackageRequirements") {
                        var end = FindClosingBrace(source, brace);
                        yield return (kind, token.Index, next, end, end + 1, depth);
                        next = end + 1;
                        continue;
                    }
                    openings.Push((kind, token.Index, next));
                    if (kind != "Shader" && kind != "Category") depth++;
                }
            }
            if (openings.Count > 0) throw new Exception(Tr("shaderLabParser.failedToFindMatching"));
        }

        /** Reads a quoted argument after optional ShaderLab whitespace and comments. */
        private static Match ReadShaderLabString(string source, int start) {
            return QuotedString.Match(source, SkipShaderLabTrivia(source, start));
        }

        /** Advances past whitespace and any comments between parts of a ShaderLab declaration. */
        private static int SkipShaderLabTrivia(string source, int start) {
            while (start < source.Length) {
                if (char.IsWhiteSpace(source[start])) {
                    start++;
                    continue;
                }
                if (source[start] != '/' || start + 1 == source.Length) break;
                if (source[start + 1] == '*') {
                    start = SkipBlockComment(source, start);
                } else if (source[start + 1] == '/') {
                    var newline = source.IndexOf('\n', start + 2);
                    start = newline < 0 ? source.Length : newline + 1;
                } else {
                    break;
                }
            }
            return start;
        }

        /** Finds the next token outside comments and quoted strings, or returns null. */
        private static Match FindShaderLabMarker(string source, Regex pattern, int start) {
            while (true) {
                var match = pattern.Match(source, start);
                if (!match.Success) return null;
                var first = source[match.Index];
                if (first != '/' && first != '"') return match;
                // Search again after the entire comment or string, which can contain fake markers.
                start = first == '/' && source[match.Index + 1] == '*'
                    ? SkipBlockComment(source, match.Index)
                    : match.Index + match.Length;
            }
        }

        /**
         * Advances from an opening block comment through its matching close, or to the end of the source.
         * Locked Goo shaders can wrap a whole disabled pass in a comment even when the pass contains comments.
         */
        private static int SkipBlockComment(string source, int start) {
            var depth = 1;
            for (var i = start + 2; i + 1 < source.Length; i++) {
                if (source[i] == '/' && source[i + 1] == '*') {
                    depth++;
                    i++;
                } else if (source[i] == '*' && source[i + 1] == '/') {
                    if (--depth == 0) return i + 2;
                    i++;
                }
            }
            return source.Length;
        }

        /** Rewrites pass bodies and lets the caller process the surrounding subshader text separately. */
        internal static string WithEachPass(string content, Func<string, string> withPass, Func<string, string> withRest) {
            return WithEachBlock(content, "Pass", withPass, withRest);
        }

        /** Rewrites each subshader body in a shader. A null callback result removes that subshader. */
        internal static string WithEachSubShader(string content, Func<string, string> withSubShader) {
            return WithEachBlock(content, "SubShader", withSubShader);
        }

        /**
         * Rewrites the bodies of named ShaderLab blocks. A null result from withBlock removes the whole block.
         * If withRest is supplied, placeholders protect the rewritten bodies while it processes the rest.
         */
        private static string WithEachBlock(
            string content,
            string blockName,
            Func<string, string> withBlock,
            Func<string, string> withRest = null
        ) {
            var output = new StringBuilder(content.Length);
            var lastBlockEnd = 0;
            var processedBlocks = new List<string>();
            foreach (var block in ReadBlocks(content)) {
                if (block.depth != 0 || block.kind != blockName) continue;
                var newBlock = withBlock(content.Substring(block.bodyStart, block.bodyEnd - block.bodyStart));
                if (newBlock == null) {
                    output.Append(content, lastBlockEnd, block.start - lastBlockEnd);
                    lastBlockEnd = block.end;
                    continue;
                }
                output.Append(content, lastBlockEnd, block.bodyStart - lastBlockEnd);
                output.Append($"\n__BLOCK_{processedBlocks.Count}__\n");
                processedBlocks.Add(newBlock);
                lastBlockEnd = block.bodyEnd;
            }

            var result = output.Append(content, lastBlockEnd, content.Length - lastBlockEnd).ToString();
            if (withRest != null) result = withRest(result);
            for (var i = 0; i < processedBlocks.Count; i++) {
                result = result.Replace($"__BLOCK_{i}__", processedBlocks[i]);
            }

            return result;
        }

        /** Finds the closing brace of a block that contains no embedded program delimiters. */
        internal static int FindClosingBrace(string str, int start) {
            var depth = 0;
            while ((start = FindCodeCharacter(str, start, CodeToken.Brace)) >= 0) {
                if (str[start] == '{') depth++;
                else if (--depth == 0) return start;
                start++;
            }
            throw new Exception(Tr("shaderLabParser.failedToFindMatching"));
        }

        /** Reads through HLSL without allocating a regex match for every comment or string. */
        private static int FindProgramEnd(string source, int start, string marker, Regex endPattern) {
            while ((start = FindCodeCharacter(source, start, CodeToken.ProgramEnd)) >= 0) {
                if (string.CompareOrdinal(source, start, marker, 0, marker.Length) == 0
                    && endPattern.IsMatch(source, start)) return start;
                start++;
            }
            throw new Exception(Tr("shaderLabParser.failedToFindEnd", marker));
        }

        /** Finds the next candidate character outside comments and strings. */
        private static int FindCodeCharacter(string source, int start, CodeToken token) {
            var candidates = token == CodeToken.Brace ? BracesAndTrivia : ProgramEndAndTrivia;
            while ((start = source.IndexOfAny(candidates, start)) >= 0) {
                if (source[start] == '"') {
                    var end = source.IndexOf('"', start + 1);
                    if (end >= 0 && source.IndexOf('\\', start + 1, end - start - 1) < 0) {
                        start = end + 1;
                    } else {
                        var quoted = QuotedString.Match(source, start);
                        start += quoted.Success ? quoted.Length : 1;
                    }
                } else if (source[start] == '/') {
                    start++;
                    if (start < source.Length && source[start] == '*') start = SkipBlockComment(source, start - 1);
                    else if (start < source.Length && source[start] == '/') {
                        while (start < source.Length && source[start] != '\r' && source[start] != '\n') start++;
                    }
                } else {
                    return start;
                }
            }
            return -1;
        }
    }
}
