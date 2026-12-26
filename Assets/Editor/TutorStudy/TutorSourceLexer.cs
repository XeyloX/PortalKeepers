using System;
using System.Collections.Generic;

namespace TutorStudy
{
    // Portable, bounded C# lexer used by TutorSourceIndex. Only identifiers and
    // punctuation are retained; literals/comments are skipped without storing
    // their text. No Roslyn or UnityEngine dependency.
    internal enum SourceTokenKind { Identifier, Punctuation }

    internal struct SourceToken
    {
        public SourceTokenKind Kind;
        public string Text;
        public int Line, Column, Offset;
    }

    internal sealed class SourceLexResult
    {
        public readonly List<SourceToken> Tokens = new List<SourceToken>();
        public bool Unterminated, Truncated;
        public int LineCount, OpenBraces, CloseBraces, OpenParens, CloseParens, OpenBrackets, CloseBrackets;
    }

    internal static class TutorSourceLexer
    {
        public const int MaxTokens = 120000;

        public static SourceLexResult Lex(string source)
        {
            var result = new SourceLexResult();
            if(string.IsNullOrEmpty(source)) return result;
            result.LineCount = 1;
            for(int k = 0; k < source.Length; k++) if(source[k] == '\n') result.LineCount++;
            int n = source.Length, i = 0, line = 1, lineStart = 0;
            bool lineHasLexeme = false;
            var tokens = result.Tokens;
            while(i < n)
            {
                char c = source[i];
                if(c == '\r') { i++; continue; }
                if(c == '\n') { line++; i++; lineStart = i; lineHasLexeme = false; continue; }
                if(char.IsWhiteSpace(c)) { i++; continue; }
                if(c == '#' && !lineHasLexeme)
                {
                    // Preprocessor directives are skipped; both branches of
                    // conditional compilation are parsed as ordinary text.
                    while(i < n && source[i] != '\n')
                    {
                        if(source[i] == '\\' && i + 1 < n && (source[i + 1] == '\r' || source[i + 1] == '\n'))
                        {
                            i++;
                            if(source[i] == '\r' && i + 1 < n && source[i + 1] == '\n') i++;
                            if(i + 1 < n) i++;
                            continue;
                        }
                        i++;
                    }
                    if(i < n && source[i] == '\n') { i++; line++; lineStart = i; }
                    lineHasLexeme = false;
                    continue;
                }
                if(c == '/' && i + 1 < n && source[i + 1] == '/')
                {
                    while(i < n && source[i] != '\n') i++;
                    continue;
                }
                if(c == '/' && i + 1 < n && source[i + 1] == '*')
                {
                    i += 2;
                    bool closed = false;
                    while(i < n)
                    {
                        if(source[i] == '*' && i + 1 < n && source[i + 1] == '/') { i += 2; closed = true; break; }
                        if(source[i] == '\n') { line++; i++; lineStart = i; }
                        else i++;
                    }
                    if(!closed) result.Unterminated = true;
                    continue;
                }
                if(c == '\'')
                {
                    i++;
                    while(i < n)
                    {
                        char ch = source[i];
                        if(ch == '\\' && i + 1 < n) { i += 2; continue; }
                        if(ch == '\'') { i++; break; }
                        if(ch == '\n') { result.Unterminated = true; break; }
                        i++;
                    }
                    if(i > n) i = n;
                    continue;
                }
                if(TryStringPrefix(source, i, out int quoteIndex, out bool verbatim, out bool interpolated))
                {
                    SkipStringLiteral(source, ref i, ref line, ref lineStart, quoteIndex, verbatim, interpolated, result);
                    lineHasLexeme = true;
                    continue;
                }
                if(c == '@' && i + 1 < n && IsIdentifierStart(source[i + 1]))
                {
                    int start = i + 1;
                    i += 2;
                    while(i < n && IsIdentifierPart(source[i])) i++;
                    if(tokens.Count >= MaxTokens) { result.Truncated = true; break; }
                    tokens.Add(new SourceToken { Kind = SourceTokenKind.Identifier, Text = source.Substring(start, i - start), Line = line, Column = start - lineStart + 1, Offset = start });
                    lineHasLexeme = true;
                    continue;
                }
                if(IsIdentifierStart(c))
                {
                    int start = i;
                    i++;
                    while(i < n && IsIdentifierPart(source[i])) i++;
                    if(tokens.Count >= MaxTokens) { result.Truncated = true; break; }
                    tokens.Add(new SourceToken { Kind = SourceTokenKind.Identifier, Text = source.Substring(start, i - start), Line = line, Column = start - lineStart + 1, Offset = start });
                    lineHasLexeme = true;
                    continue;
                }
                if(c >= '0' && c <= '9')
                {
                    // Numbers are not semantically needed; skip without storing.
                    i++;
                    while(i < n && (char.IsLetterOrDigit(source[i]) || source[i] == '_' || (source[i] == '.' && i + 1 < n && source[i + 1] >= '0' && source[i + 1] <= '9'))) i++;
                    lineHasLexeme = true;
                    continue;
                }
                char next = i + 1 < n ? source[i + 1] : '\0';
                string text;
                if(c == '=' && next == '>') { text = "=>"; i += 2; }
                else if(c == ':' && next == ':') { text = "::"; i += 2; }
                else { text = c.ToString(); i++; }
                if(text == "{") result.OpenBraces++;
                else if(text == "}") result.CloseBraces++;
                else if(text == "(") result.OpenParens++;
                else if(text == ")") result.CloseParens++;
                else if(text == "[") result.OpenBrackets++;
                else if(text == "]") result.CloseBrackets++;
                if(tokens.Count >= MaxTokens) { result.Truncated = true; break; }
                tokens.Add(new SourceToken { Kind = SourceTokenKind.Punctuation, Text = text, Line = line, Column = i - lineStart, Offset = i });
                lineHasLexeme = true;
            }
            return result;
        }

        private static bool TryStringPrefix(string source, int i, out int quoteIndex, out bool verbatim, out bool interpolated)
        {
            quoteIndex = i;
            verbatim = false;
            interpolated = false;
            int n = source.Length, q = i, prefixes = 0;
            while(q < n && prefixes < 8 && (source[q] == '$' || source[q] == '@'))
            {
                if(source[q] == '@') verbatim = true;
                else interpolated = true;
                prefixes++;
                q++;
            }
            if(q < n && source[q] == '"') { quoteIndex = q; return true; }
            if(source[i] == '"') { quoteIndex = i; return true; }
            return false;
        }

        private static bool SkipStringLiteral(string source, ref int i, ref int line, ref int lineStart,
            int quoteIndex, bool verbatim, bool interpolated, SourceLexResult result)
        {
            int n = source.Length;
            int quotes = verbatim ? 1 : 0;
            if(!verbatim) while(quoteIndex + quotes < n && source[quoteIndex + quotes] == '"') quotes++;
            if(!verbatim && quotes >= 3)
            {
                i = quoteIndex + quotes;
                while(i < n)
                {
                    if(source[i] == '"')
                    {
                        int run = 0;
                        while(i + run < n && source[i + run] == '"') run++;
                        if(run >= quotes) { i += run; return true; }
                        i += run;
                        continue;
                    }
                    if(source[i] == '\n') { line++; lineStart = i + 1; }
                    i++;
                }
                result.Unterminated = true;
                return false;
            }
            i = quoteIndex + 1;
            while(i < n)
            {
                char ch = source[i];
                if(interpolated && ch == '{')
                {
                    if(i + 1 < n && source[i + 1] == '{') { i += 2; continue; }
                    i++;
                    if(!SkipInterpolationHole(source, ref i, ref line, ref lineStart, result)) return false;
                    continue;
                }
                if(interpolated && ch == '}' && i + 1 < n && source[i + 1] == '}') { i += 2; continue; }
                if(verbatim && ch == '"')
                {
                    if(i + 1 < n && source[i + 1] == '"') { i += 2; continue; }
                    i++;
                    return true;
                }
                if(!verbatim && ch == '\\')
                {
                    if(i + 1 < n)
                    {
                        if(source[i + 1] == '\n') { line++; lineStart = i + 2; }
                        i += 2;
                    }
                    else i++;
                    continue;
                }
                if(!verbatim && ch == '"') { i++; return true; }
                if(ch == '\n')
                {
                    if(verbatim) { line++; lineStart = i + 1; i++; continue; }
                    result.Unterminated = true;
                    return false;
                }
                i++;
            }
            result.Unterminated = true;
            return false;
        }

        private static bool SkipInterpolationHole(string source, ref int i, ref int line, ref int lineStart, SourceLexResult result)
        {
            int n = source.Length, depth = 1;
            while(i < n)
            {
                char ch = source[i];
                if(ch == '\n') { line++; i++; lineStart = i; continue; }
                if(ch == '/' && i + 1 < n && source[i + 1] == '/') { while(i < n && source[i] != '\n') i++; continue; }
                if(ch == '/' && i + 1 < n && source[i + 1] == '*')
                {
                    i += 2; bool closed = false;
                    while(i < n)
                    {
                        if(source[i] == '*' && i + 1 < n && source[i + 1] == '/') { i += 2; closed = true; break; }
                        if(source[i] == '\n') { line++; i++; lineStart = i; } else i++;
                    }
                    if(!closed) { result.Unterminated = true; return false; }
                    continue;
                }
                if(ch == '\'')
                {
                    i++;
                    while(i < n)
                    {
                        if(source[i] == '\\' && i + 1 < n) { i += 2; continue; }
                        if(source[i] == '\'') { i++; break; }
                        if(source[i] == '\n') { result.Unterminated = true; break; }
                        i++;
                    }
                    continue;
                }
                if(TryStringPrefix(source, i, out int q, out bool verbatim, out bool interpolated))
                {
                    SkipStringLiteral(source, ref i, ref line, ref lineStart, q, verbatim, interpolated, result);
                    continue;
                }
                if(ch == '{') depth++;
                else if(ch == '}')
                {
                    depth--;
                    if(depth == 0) { i++; return true; }
                }
                i++;
            }
            result.Unterminated = true;
            return false;
        }

        private static bool IsIdentifierStart(char c) => c == '_' || char.IsLetter(c);
        private static bool IsIdentifierPart(char c) => c == '_' || char.IsLetterOrDigit(c);
    }
}
