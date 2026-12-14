using static VF.Localization.VFLocale;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace VF.Builder.Haptics.Patcher {
    /** Reads the HLSL declarations and preprocessor directives used by the SPS program rewriter. */
    internal static class HlslParser {
        private const int MaxCachedPatterns = 256;
        private static readonly Dictionary<string, Regex> RegexCache = new();
        private static readonly Regex IncludeRegex = GetRegex(@"\G(?:^|\n)(\s*#(?:include|include_with_pragmas)\s"")([^""]+)("")");
        private static readonly Regex ShaderTargetRegex = new(@"(#pragma[ \t]+target[ \t]+)([0-9.]+)", RegexOptions.Compiled);
        private static readonly Regex SemanticFieldRegex = new(@"([^\s:;]+)[\s]+([^\s:;]+)[\s]*:[\s]*([^\s:;]+)", RegexOptions.Compiled);

        private static Regex GetRegex(string pattern) {
            lock (RegexCache) {
                if (RegexCache.TryGetValue(pattern, out var regex)) return regex;
                // These patterns can include user-defined function and struct names.
                if (RegexCache.Count >= MaxCachedPatterns) RegexCache.Clear();
                return RegexCache[pattern] = new Regex(pattern, RegexOptions.Compiled);
            }
        }

        /** Finds the first named pragma and captures its first argument and the rest of its line. */
        internal static Match FindPragma(string source, string name) {
            return GetRegex(@"(#pragma[ \t]+" + Regex.Escape(name) + @"[ \t]+)([^\s]+)([^\n]*)").Match(source);
        }

        /** Finds shader target directives and their numeric arguments. */
        internal static MatchCollection FindShaderTargets(string source) {
            return ShaderTargetRegex.Matches(source);
        }

        /** Returns the text inside the named struct's braces, or null if the struct is missing. */
        internal static string FindStructBody(string source, string typeName) {
            var declaration = GetRegex(@"struct\s+" + Regex.Escape(typeName) + @"\s*{").Match(source);
            if (!declaration.Success) return null;
            var start = declaration.Index + declaration.Length;
            var end = ShaderLabParser.FindClosingBrace(source, start - 1);
            return source.Substring(start, end - start);
        }

        /** Removes block and line comments from a struct before reading its fields. */
        internal static string RemoveComments(string source) {
            return Regex.Replace(source, @"(//[^\n]*)|(/\*.*?\*/)", "", RegexOptions.Singleline);
        }

        /** Reads the type, name, and semantic of each field with a semantic annotation. */
        internal static IEnumerable<(string type, string name, string semantic)> FindSemanticFields(string source) {
            foreach (Match field in SemanticFieldRegex.Matches(source)) {
                yield return (field.Groups[1].Value, field.Groups[2].Value, field.Groups[3].Value);
            }
        }

        /** Finds the parameter list, return type, and return semantic of each matching function definition. */
        internal static (string paramList, string returnTypeName, string returnSemantic)[] FindFunctionCandidates(
            string program,
            string functionName
        ) {
            var output = new List<(string,string,string)>();
            var nameMatches = GetRegex(@"\b" + Regex.Escape(functionName) + @"\s*\(")
                .Matches(program)
                .Cast<Match>();
            foreach (var nameMatch in nameMatches) {
                if (nameMatch.Index == 0 || !Char.IsWhiteSpace(program[nameMatch.Index - 1])) continue;
                var openParen = program.IndexOf('(', nameMatch.Index);
                var depth = 1;
                var closeParen = -1;
                var inLineComment = false;
                var inBlockComment = false;
                var inString = false;
                for (var i = openParen + 1; i < program.Length; i++) {
                    var c = program[i];
                    var next = i + 1 < program.Length ? program[i + 1] : '\0';
                    if (inLineComment) {
                        if (c == '\n') inLineComment = false;
                        continue;
                    }
                    if (inBlockComment) {
                        if (c == '*' && next == '/') {
                            inBlockComment = false;
                            i++;
                        }
                        continue;
                    }
                    if (inString) {
                        if (c == '\\') {
                            i++;
                        } else if (c == '"') {
                            inString = false;
                        }
                        continue;
                    }
                    if (c == '/' && next == '/') {
                        inLineComment = true;
                        i++;
                    } else if (c == '/' && next == '*') {
                        inBlockComment = true;
                        i++;
                    } else if (c == '"') {
                        inString = true;
                    } else if (c == '(') {
                        depth++;
                    } else if (c == ')' && --depth == 0) {
                        closeParen = i;
                        break;
                    }
                }
                if (closeParen < 0) continue;

                var afterParams = closeParen + 1;
                while (afterParams < program.Length && Char.IsWhiteSpace(program[afterParams])) afterParams++;
                var returnSemantic = "";
                if (afterParams < program.Length && program[afterParams] == ':') {
                    afterParams++;
                    while (afterParams < program.Length && Char.IsWhiteSpace(program[afterParams])) afterParams++;
                    var semanticStart = afterParams;
                    while (afterParams < program.Length
                           && !Char.IsWhiteSpace(program[afterParams])
                           && program[afterParams] != '{') {
                        afterParams++;
                    }
                    returnSemantic = program.Substring(semanticStart, afterParams - semanticStart);
                    while (afterParams < program.Length && Char.IsWhiteSpace(program[afterParams])) afterParams++;
                }
                if (afterParams >= program.Length || program[afterParams] != '{') continue;

                var typeEnd = nameMatch.Index;
                while (typeEnd > 0 && Char.IsWhiteSpace(program[typeEnd - 1])) typeEnd--;
                var typeStart = typeEnd - 1;
                var templateDepth = 0;
                for (; typeStart >= 0; typeStart--) {
                    var c = program[typeStart];
                    if (c == '>') templateDepth++;
                    if (c == '<') templateDepth--;
                    if (templateDepth == 0 && Char.IsWhiteSpace(c)) break;
                }
                typeStart++;
                if (typeStart >= typeEnd) continue;
                var returnTypeName = program.Substring(typeStart, typeEnd - typeStart);
                var paramList = program.Substring(openParen + 1, closeParen - openParen - 1);
                output.Add((paramList, returnTypeName, returnSemantic));
            }
            return output.ToArray();
        }

        /** Parses parameters while retaining commas and preprocessor directives in source order. */
        internal static (List<string> parts, Dictionary<string, Match> parameters) ParseParameters(string paramList) {
            const string paramPattern = @"^(?<modifier>.*?)(?<type>\S+)\s+(?<name>[^\s:\[=]+)(?<array>(?:\[[^\]]*\])*)"
                                        + @"(?:\s*:\s*(?<semantic>[^\s=]+))?(?:\s*=\s*(?<default>.*))?$";
            var withoutComments = Regex.Replace(paramList, @"/\*.*?\*/", "", RegexOptions.Singleline);
            withoutComments = Regex.Replace(withoutComments, @"//[^\n]*", "");
            var parts = new List<string>();
            var pendingParam = "";
            void FlushParam() {
                var normalized = Regex.Replace(pendingParam, @"\s+", " ").Trim();
                normalized = Regex.Replace(normalized, @"\s*([<,\[])\s*", "$1");
                normalized = Regex.Replace(normalized, @"\s*([>\]])", "$1");
                if (normalized.Length > 0) parts.Add(normalized);
                pendingParam = "";
            }
            var nestedDepth = 0;
            foreach (var line in withoutComments.Split('\n')) {
                if (line.TrimStart().StartsWith("#")) {
                    FlushParam();
                    parts.Add(line.Trim());
                    continue;
                }
                pendingParam += " ";
                foreach (var c in line) {
                    if (c == '<' || c == '[' || c == '(' || c == '{') nestedDepth++;
                    if (c == '>' || c == ']' || c == ')' || c == '}') nestedDepth--;
                    if (c == ',' && nestedDepth == 0) {
                        FlushParam();
                        parts.Add(",");
                    } else {
                        pendingParam += c;
                    }
                }
            }
            FlushParam();

            var parsedParamMatches = new Dictionary<string, Match>();
            foreach (var part in parts.Where(part => !part.StartsWith("#") && part != ",")) {
                var match = Regex.Match(part, paramPattern);
                if (!match.Success) throw new Exception(Tr("hlslParser.failedToParseVertex", part));
                parsedParamMatches[part] = match;
            }
            return (parts, parsedParamMatches);
        }

        /** Finds include and include_with_pragmas directives and their original source ranges. */
        internal static IEnumerable<Match> FindIncludes(string source) {
            var next = 0;
            while (true) {
                var marker = source.IndexOf("#include", next, StringComparison.Ordinal);
                if (marker < 0) yield break;
                next = marker + "#include".Length;

                // Start at the earliest line break matching the directive's leading whitespace.
                // Searching for the literal first avoids running the regex on unrelated lines.
                var anchor = marker;
                while (anchor > 0 && char.IsWhiteSpace(source[anchor - 1])) anchor--;
                if (anchor > 0) {
                    anchor = source.IndexOf('\n', anchor, marker - anchor);
                    if (anchor < 0) continue;
                }

                var match = IncludeRegex.Match(source, anchor);
                if (!match.Success) continue;
                yield return match;
                next = match.Index + match.Length;
            }
        }
    }
}
