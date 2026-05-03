using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace OldProject
{
    public enum TokenType
    {
        NUMBER_DEC, NUMBER_FLOAT, NUMBER_HEX, NUMBER_OCT,
        STRING, CHAR, PREPROCESSOR, COMMENT, KEYWORD,
        OPERATOR, DELIM, IDENT, ERROR, END_OF_FILE
    }

    public record Frag(string Lex, int Line, int Col);
    public record Token(TokenType Type, string Lexeme, int Line, int Col);

    public class LexerService
    {
        private static readonly string[] kTwoCharOps = { "<=", ">=", "<>", "+=", "-=", "*=", "/=", "\\=", "^=", "&=" };
        private static readonly string kOneCharOps = "+-*/\\^=<>";
        private static readonly string kDelims = "(),.:[];";
        private static readonly HashSet<string> kKeywords = new(StringComparer.OrdinalIgnoreCase)
        {
            "IF","THEN","ELSE","ELSEIF","END","ENDIF","SELECT","CASE","FOR","TO","NEXT",
            "STEP","WHILE","WEND","DO","LOOP","UNTIL","EXIT","TRY","CATCH","FINALLY",
            "DIM","AS","CONST","STATIC","NEW","CLASS","MODULE","STRUCTURE","PUBLIC","PRIVATE",
            "BOOLEAN","BYTE","INTEGER","LONG","SINGLE","DOUBLE","DECIMAL","STRING","CHAR"
        };
        private static readonly HashSet<string> kWordOperators = new(StringComparer.OrdinalIgnoreCase)
        {
            "AND","OR","NOT","XOR","MOD","ANDALSO","ORELSE","IS","LIKE"
        };

        private bool IsTypeSuffix(char c) => "%&@!#$".Contains(c);
        private bool IsHex(char c) => (c >= '0' && c <= '9') || (c >= 'A' && c <= 'F') || (c >= 'a' && c <= 'f');
        private bool IsOct(char c) => c >= '0' && c <= '7';

        public List<Token> AnalyzeFile(string filePath)
        {
            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException("Файл з кодом не знайдено", filePath);
            }
            return AnalyzeSource(File.ReadAllText(filePath));
        }

        public List<Token> AnalyzeSource(string src)
        {
            return SplitLexemes(src).Select(Classify).ToList();
        }

        public List<Frag> SplitLexemes(string src)
        {
            var outList = new List<Frag>();
            int i = 0, line = 1, col = 1;
            void Push(string s, int l, int c) { if (!string.IsNullOrEmpty(s)) outList.Add(new Frag(s, l, c)); }
            void Adv(char c)
            {
                if (c == '\n')
                {
                    line++;
                    col = 1;
                }
                else
                {
                    col++;
                }
                i++;
            }
            char Peek(int offset = 0) => i + offset < src.Length ? src[i + offset] : '\0';

            while (i < src.Length)
            {
                char c = src[i];
                if (char.IsWhiteSpace(c)) { Adv(c); continue; }

                if (c == '\'')
                {
                    int sl = line, sc = col;
                    string lex = "";
                    while (i < src.Length && src[i] != '\n' && src[i] != '\r') { lex += src[i]; Adv(src[i]); }
                    Push(lex, sl, sc);
                    continue;
                }
                if (c == '"')
                {
                    int sl = line, sc = col;
                    string lex = c.ToString(); Adv(c);
                    while (i < src.Length)
                    {
                        char d = src[i]; lex += d; Adv(d);
                        if (d == '"') break;
                        if (d == '\n') break;
                    }
                    Push(lex, sl, sc);
                    continue;
                }
                if (c == '#')
                {
                    int sl = line, sc = col;
                    string lex = "";
                    while (i < src.Length && src[i] != '\n') { lex += src[i]; Adv(src[i]); }
                    Push(lex, sl, sc);
                    continue;
                }
                if (c == '&' && (Peek(1) == 'H' || Peek(1) == 'h' || Peek(1) == 'O' || Peek(1) == 'o'))
                {
                    int sl = line, sc = col;
                    string lex = c.ToString() + Peek(1).ToString();
                    Adv(c); Adv(src[i]);

                    if (lex[1] == 'H' || lex[1] == 'h')
                    {
                        while (i < src.Length && IsHex(src[i])) { lex += src[i]; Adv(src[i]); }
                    }
                    else
                    {
                        while (i < src.Length && IsOct(src[i])) { lex += src[i]; Adv(src[i]); }
                    }
                    while (i < src.Length && IsTypeSuffix(src[i])) { lex += src[i]; Adv(src[i]); }
                    while (i < src.Length && !char.IsWhiteSpace(src[i]) && !kOneCharOps.Contains(src[i]) &&
                    !kDelims.Contains(src[i]))
                    {
                        lex += src[i]; Adv(src[i]);
                    }
                    Push(lex, sl, sc);
                    continue;
                }
                if (char.IsDigit(c))
                {
                    int sl = line, sc = col;
                    string lex = "";
                    while (i < src.Length && char.IsDigit(src[i])) { lex += src[i]; Adv(src[i]); }
                    if (i + 1 < src.Length && src[i] == '.' && char.IsDigit(src[i + 1]))
                    {
                        lex += src[i]; Adv(src[i]);
                        while (i < src.Length && char.IsDigit(src[i])) { lex += src[i]; Adv(src[i]); }
                    }
                    if (i < src.Length && (src[i] == 'E' || src[i] == 'e' || src[i] == 'D' || src[i] == 'd'))
                    {
                        lex += src[i]; Adv(src[i]);
                        if (i < src.Length && (src[i] == '+' || src[i] == '-')) { lex += src[i]; Adv(src[i]); }
                        while (i < src.Length && char.IsDigit(src[i])) { lex += src[i]; Adv(src[i]); }
                    }
                    while (i < src.Length && IsTypeSuffix(src[i])) { lex += src[i]; Adv(src[i]); }
                    Push(lex, sl, sc);
                    continue;
                }
                if (char.IsLetter(c) || c == '_')
                {
                    int sl = line, sc = col;
                    string lex = "";
                    while (i < src.Length && (char.IsLetterOrDigit(src[i]) || src[i] == '_')) { lex += src[i]; Adv(src[i]); }
                    if (i < src.Length && IsTypeSuffix(src[i])) { lex += src[i]; Adv(src[i]); }
                    Push(lex, sl, sc);
                    continue;
                }
                bool matchedTwo = false;
                foreach (var op in kTwoCharOps)
                {
                    if (i + 1 < src.Length && src[i] == op[0] && src[i + 1] == op[1])
                    {
                        Push(op, line, col);
                        Adv(src[i]); Adv(src[i]);
                        matchedTwo = true; break;
                    }
                }
                if (matchedTwo) continue;
                if (kOneCharOps.Contains(c) || kDelims.Contains(c))
                {
                    Push(c.ToString(), line, col);
                    Adv(c);
                    continue;
                }
                Push(c.ToString(), line, col);
                Adv(c);
            }
            return outList;
        }

        public Token Classify(Frag f)
        {
            string s = f.Lex;
            string u = s.ToUpperInvariant();
            if (s.StartsWith("'")) return new Token(TokenType.COMMENT, s, f.Line, f.Col);
            if (s.StartsWith("#")) return new Token(TokenType.PREPROCESSOR, s, f.Line, f.Col);
            if (s.StartsWith("\"") && s.EndsWith("\"") && s.Length >= 2)
                return new Token(s.Length == 3 ? TokenType.CHAR : TokenType.STRING, s, f.Line, f.Col);

            if (Regex.IsMatch(s, @"^&[Hh][0-9A-Fa-f]+[%&@!#$]?$")) return new Token(TokenType.NUMBER_HEX, s, f.Line, f.Col);
            if (Regex.IsMatch(s, @"^&[Oo][0-7]+[%&@!#$]?$")) return new Token(TokenType.NUMBER_OCT, s, f.Line, f.Col);
            if (s.StartsWith("&H", StringComparison.OrdinalIgnoreCase) || s.StartsWith("&O", StringComparison.OrdinalIgnoreCase))
                return new Token(TokenType.ERROR, s, f.Line, f.Col);

            if (kTwoCharOps.Contains(s)) return new Token(TokenType.OPERATOR, s, f.Line, f.Col);
            if (s.Length == 1 && kOneCharOps.Contains(s[0])) return new Token(TokenType.OPERATOR, s, f.Line, f.Col);
            if (s.Length == 1 && kDelims.Contains(s[0])) return new Token(TokenType.DELIM, s, f.Line, f.Col);

            if (Regex.IsMatch(s, @"^\d+[%&@!#$]?$")) return new Token(TokenType.NUMBER_DEC, s, f.Line, f.Col);
            if (Regex.IsMatch(s, @"^\d+\.\d+([EeDd][+-]?\d+)?[%&@!#$]?$")) return new Token(TokenType.NUMBER_FLOAT, s, f.Line, f.Col);
            if (Regex.IsMatch(s, @"^\d+[EeDd][+-]?\d+[%&@!#$]?$")) return new Token(TokenType.NUMBER_FLOAT, s, f.Line, f.Col);

            if (kWordOperators.Contains(u)) return new Token(TokenType.OPERATOR, s, f.Line, f.Col);
            if (kKeywords.Contains(u)) return new Token(TokenType.KEYWORD, s, f.Line, f.Col);

            if (Regex.IsMatch(s, @"^[A-Za-z_][A-Za-z0-9_]*[%&@!#$]?$")) return new Token(TokenType.IDENT, s, f.Line, f.Col);

            return new Token(TokenType.ERROR, s, f.Line, f.Col);
        }
    }
}